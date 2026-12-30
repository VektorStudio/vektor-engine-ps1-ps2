#include <stddef.h>
#include <stdint.h>
#include <psxgpu.h>
#include <psxgte.h>
#include "sony_compat.h"
#include "ps1_opt.h"
#include "engine_hal.h"
#include "engine_types.h"

/*
 * Backend de vídeo do PS1 (runtime).
 * Antes (bug R-08) este arquivo só avançava um ponteiro: nenhuma primitiva era escrita e
 * HAL_EndFrame estava vazio, então nada chegava à GPU. Agora cada quadro monta POLY_F4
 * projetados pela GTE numa Ordering Table e a envia por DMA com DrawOTag.
 */

/* Cor de fundo (limpeza do buffer pela GPU via isbg). */
#define HAL_BG_R 20
#define HAL_BG_G 24
#define HAL_BG_B 30

/* Distância da câmera fixa até a origem, em unidades GTE (1 m = 1024). */
#define HAL_CAMERA_DISTANCE 3072

static DISPENV  s_disp[2];
static DRAWENV  s_draw[2];
static uint32_t s_ot[2][HAL_OT_LENGTH] __attribute__((aligned(4)));
static uint8_t  s_prim_pool[2][HAL_PRIM_POOL_SIZE] __attribute__((aligned(4)));
static uint32_t s_prim_offset[2];
static int      s_active;
static int      s_last_drawn = -1;
static uint32_t s_bad_index; /* P06: quads descartados por índice de vértice fora da malha */

uint32_t HAL_GetBadIndexCount(void) { return s_bad_index; }

int HAL_Init(void) {
    ResetGraph(0);

    /* Buffer 0 desenha em (0,240) enquanto exibe (0,0); o buffer 1 faz o inverso. */
    SetDefDispEnv(&s_disp[0], 0, 0, 320, 240);
    SetDefDrawEnv(&s_draw[0], 0, 240, 320, 240);
    SetDefDispEnv(&s_disp[1], 0, 240, 320, 240);
    SetDefDrawEnv(&s_draw[1], 0, 0, 320, 240);
    for (int i = 0; i < 2; ++i) {
        s_draw[i].isbg = 1;
        setRGB0(&s_draw[i], HAL_BG_R, HAL_BG_G, HAL_BG_B);
        s_prim_offset[i] = 0;
    }
    s_active = 0;
    s_last_drawn = -1;

    PutDispEnv(&s_disp[0]);
    PutDrawEnv(&s_draw[0]);
    SetDispMask(1);

    InitGeom();
    SetGeomOffset(160, 120);
    SetGeomScreen(256);
    return 0;
}

void HAL_BeginFrame(void) {
    ClearOTagR(s_ot[s_active], HAL_OT_LENGTH);
    s_prim_offset[s_active] = 0;
}

void HAL_EndFrame(void) {
    DrawSync(0);
    VSync(0);

    PutDispEnv(&s_disp[s_active]);
    PutDrawEnv(&s_draw[s_active]);
    DrawOTag(s_ot[s_active] + (HAL_OT_LENGTH - 1));

    s_last_drawn = s_active;
    s_active ^= 1;
}

static void BuildModelView(const Transform3D *tf, MATRIX *out) {
    for (int r = 0; r < 3; ++r) {
        for (int c = 0; c < 3; ++c) {
            out->m[r][c] = (int16_t)tf->rotation.m[r][c];
        }
    }
    /* Posição em Q16.16 metros -> unidades GTE (1 m = 1024 = 2^10): desloca 16 - 10 = 6 bits. */
    out->t[0] = tf->position.x >> 6;
    out->t[1] = -(tf->position.y >> 6);          /* Y da física cresce para cima; na tela, para baixo */
    out->t[2] = (tf->position.z >> 6) + HAL_CAMERA_DISTANCE;
}

int HAL_RenderMeshF4(const HalMeshF4 *mesh, const Transform3D *tf) {
    if (mesh == NULL || tf == NULL || mesh->vertices == NULL || mesh->quads == NULL || mesh->colors == NULL) {
        return 0;
    }

    MATRIX mv;
    BuildModelView(tf, &mv);
    SetRotMatrix(&mv);
    SetTransMatrix(&mv);

    int submitted = 0;
    uint32_t *ot = s_ot[s_active];
    for (uint16_t i = 0; i < mesh->quad_count; ++i) {
        if (s_prim_offset[s_active] + sizeof(POLY_F4) > HAL_PRIM_POOL_SIZE) {
            break; /* pool cheio: o restante do quadro é descartado, nunca escrito fora do buffer */
        }
        /* P06 (13/11/2026): um índice corrompido leria fora do vetor de vértices e projetaria lixo: o quad sai e conta */
        if (mesh->quads[i][0] >= mesh->vertex_count || mesh->quads[i][1] >= mesh->vertex_count ||
            mesh->quads[i][2] >= mesh->vertex_count || mesh->quads[i][3] >= mesh->vertex_count) {
            s_bad_index++;
            continue;
        }
        POLY_F4 *poly = (POLY_F4 *)&s_prim_pool[s_active][s_prim_offset[s_active]];
        long nclip, otz, flg;
        RotTransPers4(
            &mesh->vertices[mesh->quads[i][0]], &mesh->vertices[mesh->quads[i][1]],
            &mesh->vertices[mesh->quads[i][2]], &mesh->vertices[mesh->quads[i][3]],
            (long *)&poly->x0, (long *)&poly->x1, (long *)&poly->x2, (long *)&poly->x3,
            &nclip, &otz, &flg);
        (void)flg;

        /* Back-face culling pela instrução NCLIP da GTE (sinal da área em espaço de tela) */
        if (nclip <= 0 || otz <= 0 || otz >= HAL_OT_LENGTH) {
            continue;
        }

        setPolyF4(poly);
        setRGB0(poly, (uint8_t)(mesh->colors[i] & 0xFF), (uint8_t)((mesh->colors[i] >> 8) & 0xFF),
                (uint8_t)((mesh->colors[i] >> 16) & 0xFF));
        addPrim(ot + otz, poly);
        s_prim_offset[s_active] += sizeof(POLY_F4);
        submitted++;
    }
    return submitted;
}

uint32_t HAL_GetAllocatedPrimitives(void) {
    return s_prim_offset[s_active];
}

uint32_t HAL_GetFreeMemory(void) {
    return HAL_PRIM_POOL_SIZE - s_prim_offset[s_active];
}

const DRAWENV *HAL_GetLastDrawEnv(void) {
    return (s_last_drawn < 0) ? NULL : &s_draw[s_last_drawn];
}
