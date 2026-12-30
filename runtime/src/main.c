#include <stdint.h>
#include <stddef.h>
#include <stdio.h>
#include <psxgpu.h>
#include <psxgte.h>
#include "engine_hal.h"
#include "engine_types.h"
#include "math_fix.h"
#include "physics.h"
#include "camera.h"
#include "audio_spu.h"
#include "ps1_scratchpad.h"

/*
 * Demo do runtime PS1: um cubo de 6 faces coloridas, posicionado pela física Q16.16
 * (cai de 5 m e para no chão) e girando em Y. Renderizado pela HAL (GTE + OT + DrawOTag).
 * Imprime marcadores TTY lidos pela esteira (tools/verify/verify.py emulator).
 */

/* ========================================================================== */
/* Limites Canônicos de Memória e Pilha (SCEE Dev Guide v2.9 Capítulo 1)      */
/* ========================================================================== */
__attribute__((used)) unsigned long _ramsize   = 0x00200000; /* 2 MB de Main RAM (EDO DRAM) */
__attribute__((used)) unsigned long _stacksize = 0x00004000; /* 16 KB de Stack de Usuário */

#define TRACE(tag) printf("PS1ENGINE:" tag "\n")

/* P19: do sdk/src/ps1_kernel_context.s (os protótipos também estão no ps1_kernel.h, que não entra aqui: os nomes dele,
 * OpenEvent, SetRCnt, FlushCache, batem com os do psxapi.h do SDK) */
int32_t Ps1Kernel_SafeFlushCache(void);
void    Ps1Kernel_ContextSwitch(uint32_t *salvar, const uint32_t *restaurar);

/* Cubo de 0,5 m de lado (512 unidades GTE), centrado na origem do modelo. */
static const SVECTOR s_cube_vertices[8] = {
    { -256, -256, -256, 0 }, {  256, -256, -256, 0 }, {  256,  256, -256, 0 }, { -256,  256, -256, 0 },
    { -256, -256,  256, 0 }, {  256, -256,  256, 0 }, {  256,  256,  256, 0 }, { -256,  256,  256, 0 },
};
static const uint8_t s_cube_quads[6][4] = {
    { 0, 1, 3, 2 }, /* frente  (z-) */
    { 5, 4, 6, 7 }, /* trás    (z+) */
    { 4, 0, 7, 3 }, /* esquerda(x-) */
    { 1, 5, 2, 6 }, /* direita (x+) */
    { 4, 5, 0, 1 }, /* topo    (y-) */
    { 3, 2, 7, 6 }, /* base    (y+) */
};
static const uint32_t s_cube_colors[6] = {
    0x0000C0E0, 0x00E0A040, 0x0040C040, 0x00C04040, 0x00E0E0E0, 0x00606060,
};
static const HalMeshF4 s_cube_mesh = { s_cube_vertices, s_cube_quads, s_cube_colors, 6, 8 };

typedef struct {
    PhysicsBody    player_body;
    CollisionPlane floor_plane;
    OrbitCamera    camera;
    Transform3D    cube_transform;
    SVECTOR        cube_rotation;
    uint32_t       frame_count;
} EngineGameState;

static EngineGameState g_game;

/* Sonda de framebuffer: lê da VRAM o buffer recém-desenhado e conta pixels fora da cor de fundo. */
#define PROBE_ROWS 16
static uint16_t s_probe_rows[320 * PROBE_ROWS] __attribute__((aligned(4)));

static void ProbeFramebuffer(uint32_t frame) {
    const DRAWENV *env = HAL_GetLastDrawEnv();
    if (env == NULL) {
        return;
    }
    const uint16_t bg = (uint16_t)((20 >> 3) | ((24 >> 3) << 5) | ((30 >> 3) << 10));
    uint16_t colors[6] = { 0 };
    uint32_t counts[6] = { 0 };
    uint32_t total = 0, differs = 0, other = 0;
    DrawSync(0);
    for (int y = 0; y < env->clip.h; y += PROBE_ROWS) {
        RECT r = { env->clip.x, (short)(env->clip.y + y), env->clip.w, PROBE_ROWS };
        StoreImage(&r, (uint32_t *)s_probe_rows);
        DrawSync(0);
        for (int i = 0; i < 320 * PROBE_ROWS; i++) {
            uint16_t c = (uint16_t)(s_probe_rows[i] & 0x7FFF);
            int k;
            total++;
            if (c != bg) differs++;
            for (k = 0; k < 6 && counts[k] != 0 && colors[k] != c; k++) { }
            if (k < 6) { colors[k] = c; counts[k]++; } else { other++; }
        }
    }
    /* "desenhados" = pixels fora da cor dominante (o fundo); a cor de limpeza pode ser arredondada pela GPU */
    {
        uint32_t dominant = 0;
        for (int k = 0; k < 6; k++) { if (counts[k] > dominant) dominant = counts[k]; }
        differs = total - dominant;
    }
    printf("PS1ENGINE:FB_PROBE frame=%u pixels=%u desenhados=%u\n", (unsigned)frame, (unsigned)total, (unsigned)differs);
    for (int k = 0; k < 6 && counts[k] != 0; k++) {
        printf("PS1ENGINE:FB_COLOR bgr555=0x%04X pixels=%u\n", (unsigned)colors[k], (unsigned)counts[k]);
    }
    printf("PS1ENGINE:FB_COLOR outras=%u\n", (unsigned)other);
}

static void InitGameScene(void) {
    g_game.frame_count = 0;

    /* Corpo físico com raio de 1 m a 5 m de altura; chão horizontal em Y = 0 */
    Physics_InitBody(&g_game.player_body, 0, TO_FIX16(5), 0, TO_FIX16(1));
    g_game.floor_plane.normal.x = 0;
    g_game.floor_plane.normal.y = TO_FIX16(1);
    g_game.floor_plane.normal.z = 0;
    g_game.floor_plane.distance = 0;

    Camera_Init(&g_game.camera, TO_FIX16(6));

    g_game.cube_transform.scale = TO_FIX16(1);
    g_game.cube_rotation.vx = 512;  /* ~45° em X para mostrar o topo */
    g_game.cube_rotation.vy = 0;
    g_game.cube_rotation.vz = 0;
}

static void UpdateFixed30Hz(void) {
    Physics_IntegrateEuler(&g_game.player_body, FIXED_TIMESTEP_30);
    Physics_CollideWithFloorPlane(&g_game.player_body, &g_game.floor_plane);

    /* Cubo segue a física; Y deslocado 1 m para baixo para centralizar a queda na tela */
    g_game.cube_transform.position = g_game.player_body.position;
    g_game.cube_transform.position.y -= TO_FIX16(1);

    g_game.cube_rotation.vy = (int16_t)(g_game.cube_rotation.vy + 32);
    MATRIX rot;
    RotMatrix(&g_game.cube_rotation, &rot);
    for (int r = 0; r < 3; ++r) {
        for (int c = 0; c < 3; ++c) {
            g_game.cube_transform.rotation.m[r][c] = rot.m[r][c];
        }
    }

    Camera_SetTarget(&g_game.camera, g_game.player_body.position);
    Camera_UpdateOrbit(&g_game.camera, 1, 0);
    SpuAudio_UpdateFrame();
    g_game.frame_count++;
}

int main(void) {
    TRACE("INIT_BEGIN");
    if (HAL_Init() != 0) {
        TRACE("HAL_INIT_FAIL");
        return -1;
    }
    Ps1Scratchpad_Reset();
    SpuAudio_Init();
    InitGameScene();
    TRACE("BOOT_OK");
    {
        /* SENO (P27, 13/11/2026): o Fix12_Sin/Cos do math_fix.h igual ao isin/icos do SDK nos 4096 ângulos; e a câmera da
         * HAL girando 1 grau por vez muda de posição a cada passo (a tabela de antes andava de 10 em 10 graus: 9 passos
         * em cada 10 repetiam a posição). */
        int diferentes = 0, repetidos = 0;
        for (uint32_t a = 0; a < 4096u; a++)
            if (Fix12_Sin(a) != isin((int)a) || Fix12_Cos(a) != icos((int)a)) diferentes++;
        OrbitCamera cam;
        Camera_Init(&cam, TO_FIX16(6));
        Camera_UpdateOrbit(&cam, 0, 0);
        Vec3Fix antes = cam.position;
        for (int passo = 0; passo < 360; passo++) {
            Camera_UpdateOrbit(&cam, 1, 0);
            if (cam.position.x == antes.x && cam.position.z == antes.z) repetidos++;
            antes = cam.position;
        }
        printf(diferentes == 0 && repetidos == 0 ? "PS1ENGINE:SENO OK 4096 angulos iguais ao isin/icos; a camera mudou de posicao nos 360 passos de 1 grau\n"
                                                : "PS1ENGINE:SENO FAIL %d angulos diferentes do isin/icos; %d de 360 passos repetiram a posicao\n",
               diferentes, repetidos);
    }
    {
        /* HALINDICE (P06, 13/11/2026): o cubo com um índice corrompido (200, a malha tem 8 vértices): o quad ruim sai e
         * conta, os outros 5 seguem; nada é lido fora do vetor de vértices. O quadro é limpo de novo no laço. */
        static const uint8_t ruins[6][4] = { { 0, 1, 3, 2 }, { 5, 4, 6, 200 }, { 4, 0, 7, 3 }, { 1, 5, 2, 6 }, { 4, 5, 0, 1 }, { 3, 2, 7, 6 } };
        static const HalMeshF4 ruim = { s_cube_vertices, ruins, s_cube_colors, 6, 8 };
        uint32_t antes = HAL_GetBadIndexCount();
        HAL_BeginFrame();
        UpdateFixed30Hz();
        int n_ruim = HAL_RenderMeshF4(&ruim, &g_game.cube_transform);
        int n_bom = HAL_RenderMeshF4(&s_cube_mesh, &g_game.cube_transform);
        uint32_t contados = HAL_GetBadIndexCount() - antes;
        int ok = contados == 1u && n_ruim <= n_bom && n_bom - n_ruim <= 1;
        printf(ok ? "PS1ENGINE:HALINDICE OK o quad com o indice 200 (de 8 vertices) saiu e contou %u; %d de %d quads desenhados\n"
                  : "PS1ENGINE:HALINDICE FAIL contados %u, desenhados %d com o indice ruim e %d sem\n",
               (unsigned)contados, n_ruim, n_bom);
    }
    {
        /* KCTX (P19, 13/11/2026): o flush do cache volta com o DMA da GPU parado (antes esperava os bits de habilitação
         * do DPCR, e o canal 2 fica sempre habilitado: o laço nunca saía); e o ContextSwitch de ida e volta guarda e
         * devolve o HI/LO. A ida salva com HI/LO conhecidos; o HI/LO é zerado; a volta restaura do mesmo bloco, com o
         * $ra trocado para o rótulo 1 (senão voltaria para depois da ida). Tudo num asm só: nada mexe no HI/LO no meio. */
        static uint32_t regs[36] __attribute__((aligned(4)));
        uint32_t hi_volta, lo_volta;
        DrawSync(0);
        int32_t flush = Ps1Kernel_SafeFlushCache();
        __asm__ volatile(".set push\n\t.set noreorder\n\t"
                         "mthi %2\n\tmtlo %3\n\t"
                         "move $a0, %4\n\tjal Ps1Kernel_ContextSwitch\n\tmove $a1, $zero\n\t"
                         "lui $t0, %%hi(1f)\n\taddiu $t0, $t0, %%lo(1f)\n\tsw $t0, 124(%4)\n\t"
                         "mthi $zero\n\tmtlo $zero\n\t"
                         "move $a0, $zero\n\tjal Ps1Kernel_ContextSwitch\n\tmove $a1, %4\n"
                         "1:\n\tmfhi %0\n\tmflo %1\n\t"
                         ".set pop"
                         : "=&r"(hi_volta), "=&r"(lo_volta)
                         : "r"(0x12345678u), "r"(0x0BADF00Du), "r"(regs)
                         : "$4", "$5", "$8", "$9", "$31", "hi", "lo", "memory");
        int ok = flush == 0 && regs[32] == 0x12345678u && regs[33] == 0x0BADF00Du && hi_volta == 0x12345678u &&
                 lo_volta == 0x0BADF00Du && regs[29] != 0u;
        printf(ok ? "PS1ENGINE:KCTX OK o flush voltou (%d) com o DMA parado; o ContextSwitch salvou HI=0x%08X LO=0x%08X e devolveu HI=0x%08X LO=0x%08X\n"
                  : "PS1ENGINE:KCTX FAIL flush %d; salvos HI=0x%08X LO=0x%08X; devolvidos HI=0x%08X LO=0x%08X\n",
               (int)flush, (unsigned)regs[32], (unsigned)regs[33], (unsigned)hi_volta, (unsigned)lo_volta);
    }

    while (1) {
        HAL_BeginFrame();
        UpdateFixed30Hz();
        HAL_RenderMeshF4(&s_cube_mesh, &g_game.cube_transform);
        HAL_EndFrame();

        if (g_game.frame_count == 120u) {
            ProbeFramebuffer(g_game.frame_count);
        }
        if ((g_game.frame_count % 60u) == 0u) {
            printf("PS1ENGINE:FRAME %u\n", (unsigned)g_game.frame_count);
        }
    }
    return 0;
}
