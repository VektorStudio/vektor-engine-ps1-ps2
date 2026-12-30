/*
 * O jogo 2D do PS2 (item 51e): o laço de 60 quadros por segundo com a regra do núcleo 2D (nucleo2d.c, a mesma do PS1),
 * o desenho do tela2d_ps2.c e o Lua do scripts/jogo.lua (script2d.c). No começo roda os autotestes e grava o registro
 * em host:ps2engine.log (como a engine 3D):
 *   PS2ENGINE:2DMAPA ... 2DSAVE        os testes do núcleo (os mesmos do PS1)
 *   PS2ENGINE:2DVRAM                   os atlas e a fonte na VRAM do GS
 *   PS2ENGINE:2DSOM                    os sons carregados no SPU2 pelo audsrv
 *   PS2ENGINE:2DCARTAO                 o save gravado no cartão e lido de volta
 *   PS2ENGINE:LUATEST / FPSTEST        o Lua e a conta do FPS
 *   PS2ENGINE:2DROBO <fase>            o robô joga cada fase (sem desenhar)
 *   PS2ENGINE:2DTELA <fase>            cada fase desenhada e a tela lida de volta (as cores que aparecem)
 *   PS2ENGINE:2DJOGO                   600 quadros jogados e desenhados, com o tempo pelo relógio do EE
 *   PS2ENGINE:RESUMO                   o total de falhas (o gate espera esta linha)
 * Depois, o jogo (o título, as fases) e o quadro(n) do jogo.lua; a rodada do FPS do gate junta o teste/percurso2d.lua.
 */
#include <tamtypes.h>
#include <kernel.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <fcntl.h>
#include <unistd.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <sbv_patches.h>
#include <libpad.h>
#include <timer.h>
#include "tela2d.h"
#include "script.h"
#include "fps.h"
#include "controle.h"
#include "video2d.h"

#define ARQ_LOG "host:ps2engine.log"
#define LOG_MAX 65536
static char s_log[LOG_MAX];
static int s_log_n, s_falhas;

static void Log(const char *fmt, ...) __attribute__((format(printf, 1, 2)));
static void Log(const char *fmt, ...)
{
    char linha[256];
    va_list ap;
    va_start(ap, fmt);
    int n = vsnprintf(linha, sizeof linha - 1, fmt, ap);
    va_end(ap);
    if (n < 0) return;
    if (n > (int)sizeof linha - 2) n = (int)sizeof linha - 2;
    printf("%s\n", linha);
    if (strstr(linha, " FAIL")) s_falhas++;
    linha[n++] = '\n';
    if (s_log_n + n > LOG_MAX) return;
    memcpy(s_log + s_log_n, linha, (size_t)n);
    s_log_n += n;
    /* o arquivo inteiro a cada linha: no Play! o host: só chega ao disco quando fecha */
    int fd = open(ARQ_LOG, O_WRONLY | O_CREAT | O_TRUNC);
    if (fd >= 0) {
        write(fd, s_log, (size_t)s_log_n);
        close(fd);
    }
}

static void LogNucleo(const char *linha) { Log("PS2ENGINE:%s", linha); }

/* ---------- o controle (o mesmo jeito da engine 3D: o SIO2MAN e o PADMAN da ROM e o libpad) ---------- */

static char s_padBuf[256] __attribute__((aligned(64)));
static ControleEstado s_ctrl;

static int IniciarControle(void)
{
    if (SifLoadModule("rom0:SIO2MAN", 0, NULL) < 0 || SifLoadModule("rom0:PADMAN", 0, NULL) < 0) return 0;
    padInit(0);
    return padPortOpen(0, 0, s_padBuf) != 0;
}

static unsigned int Botoes(void)
{
    if (!Controle_Passo(&s_ctrl)) return 0;
    u32 p = s_ctrl.botoes;
    unsigned int b = 0;
    if (p & PAD_LEFT) b |= N2B_ESQ;
    if (p & PAD_RIGHT) b |= N2B_DIR;
    if (p & PAD_UP) b |= N2B_CIMA;
    if (p & PAD_DOWN) b |= N2B_BAIXO;
    if (p & PAD_CROSS) b |= N2B_A;
    if (p & (PAD_SQUARE | PAD_CIRCLE)) b |= N2B_B;
    if (p & PAD_START) b |= N2B_START;
    if (p & PAD_SELECT) b |= N2B_SELECT;
    return b;
}

/* os botões do controle como o tela_video.c pede (PAD_START e PAD_CROSS pulam o vídeo da engine) */
static u32 BotoesVideo(void) { return Controle_Passo(&s_ctrl) ? s_ctrl.botoes : 0; }

/* ---------- os autotestes ---------- */

static N2Mundo s_m;
static unsigned int s_faixa[T2_GS_W * 8] __attribute__((aligned(64)));

static int CoresNaTela(void)
{
    static unsigned short vistas[64];
    int n = 0;
    for (int y = 8; y < T2_GS_H; y += 16) { /* 28 linhas: o céu do espaço tem poucas estrelas */
        T2_LerTela(s_faixa, y, 1);
        for (int x = 0; x < T2_GS_W; x++) {
            unsigned int px = s_faixa[x];
            unsigned short k = (unsigned short)((((px >> 4) & 15) << 8) | (((px >> 12) & 15) << 4) | ((px >> 20) & 15));
            int i;
            for (i = 0; i < n && vistas[i] != k; i++) {}
            if (i == n && n < 64) vistas[n++] = k;
        }
    }
    return n;
}

/* a foto da tela mostrada em host:ps2tela.ppm (P6 640x448), como a engine 3D: o gate abre e guarda a imagem */
static void Foto(void)
{
    static unsigned char linha[T2_GS_W * 3];
    int fd = open("host:ps2tela.ppm", O_WRONLY | O_CREAT | O_TRUNC);
    if (fd < 0) return;
    char cab[32];
    int n = snprintf(cab, sizeof cab, "P6\n%d %d\n255\n", T2_GS_W, T2_GS_H);
    write(fd, cab, (size_t)n);
    for (int y = 0; y < T2_GS_H; y += 8) {
        T2_LerTela(s_faixa, y, 8);
        for (int l = 0; l < 8; l++) {
            for (int x = 0; x < T2_GS_W; x++) {
                unsigned int px = s_faixa[l * T2_GS_W + x]; /* bytes R, G, B, A */
                linha[x * 3] = (unsigned char)(px & 0xFF);
                linha[x * 3 + 1] = (unsigned char)((px >> 8) & 0xFF);
                linha[x * 3 + 2] = (unsigned char)((px >> 16) & 0xFF);
            }
            write(fd, linha, sizeof linha);
        }
    }
    close(fd);
}

static void Quadro(unsigned int botoes)
{
    N2_Quadro(&s_m, botoes);
    T2_Comecar();
    N2_Desenhar(&s_m);
    T2_Terminar();
}

static void AutoTestes(int atlas, int vram, int sons)
{
    char msg[200], resumo[200];
    unsigned char d[N2_SAVE_BYTES], lido[N2_SAVE_BYTES];
    int ok;

    N2_AutoTeste(LogNucleo);
    Log("PS2ENGINE:2DVRAM %s %d de %d atlas e a fonte na VRAM do GS (%d KB das texturas)", atlas == g_Atlas2dCount ? "OK" : "FAIL",
        atlas, g_Atlas2dCount, vram / 1024);
    Log("PS2ENGINE:2DSOM %s %d de %d sons carregados no SPU2 pelo audsrv", sons == N2S_N ? "OK" : "FAIL", sons < 0 ? 0 : sons, N2S_N);
    for (int i = 0; i < N2_SAVE_BYTES; i++) d[i] = (unsigned char)(i * 7 + 3);
    ok = C2_Salvar(d, N2_SAVE_BYTES) && C2_Carregar(lido, N2_SAVE_BYTES) && memcmp(d, lido, N2_SAVE_BYTES) == 0;
    Log("PS2ENGINE:2DCARTAO %s %d bytes gravados e lidos de volta (/PS2ENGINE/JOGO2D)", ok ? "OK" : "FAIL", N2_SAVE_BYTES);
    ok = Script_Teste(msg, sizeof msg);
    Log("PS2ENGINE:LUATEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Fps_Teste(msg, sizeof msg);
    Log("PS2ENGINE:FPSTEST %s %s", ok ? "OK" : "FAIL", msg);

    for (int f = 0; f < g_Jogo2d.nfases; f++) {
        s_m.tela_w = T2_TELA_W;
        s_m.tela_h = T2_TELA_H;
        ok = N2_RoboFase(&s_m, &g_Jogo2d, f, 1500, resumo, sizeof resumo);
        Log("PS2ENGINE:2DROBO %s %s %s", g_Jogo2d.fases[f].nome, ok ? "OK" : "FAIL", resumo);
    }
    for (int f = 0; f < g_Jogo2d.nfases; f++) {
        N2_Iniciar(&s_m, &g_Jogo2d, T2_TELA_W, T2_TELA_H);
        s_m.sem_save = 1;
        N2_Fase(&s_m, f);
        for (int q = 0; q < 30; q++) Quadro(q > 5 ? N2B_DIR : 0);
        int cores = CoresNaTela();
        ok = cores >= 4 && !T2_Faltou();
        Log("PS2ENGINE:2DTELA %s %s cores=%d qwords=%d", g_Jogo2d.fases[f].nome, ok ? "OK" : "FAIL", cores, T2_Qwords());
        if (f == 0) Foto(); /* a 1ª fase, com o mapa, os objetos e o HUD */
    }
    {
        int x0 = 0, x1 = 0;
        N2_Iniciar(&s_m, &g_Jogo2d, T2_TELA_W, T2_TELA_H);
        s_m.sem_save = 1;
        N2_Fase(&s_m, 0);
        for (int i = 0; i < s_m.nobj; i++)
            if (s_m.obj[i].tipo == N2O_JOGADOR) x0 = s_m.obj[i].x >> N2_FX;
        u32 t0 = cpu_ticks();
        for (int q = 0; q < 600; q++) Quadro(N2B_DIR | ((q % 50) < 18 ? N2B_A : 0));
        u32 us = (cpu_ticks() - t0) / 295u;
        for (int i = 0; i < s_m.nobj; i++)
            if (s_m.obj[i].tipo == N2O_JOGADOR) x1 = s_m.obj[i].x >> N2_FX;
        int fps10 = us ? (int)(6000000000ull / us) : 0;
        ok = fps10 >= 580 && x1 - x0 > 64;
        Log("PS2ENGINE:2DJOGO %s 600 quadros em %u ms (%d.%d fps), andou %d px, %d qwords no ultimo", ok ? "OK" : "FAIL",
            us / 1000u, fps10 / 10, fps10 % 10, x1 - x0, T2_Qwords());
    }
    Log("PS2ENGINE:RESUMO %s falhas=%d (modelo 2D)", s_falhas ? "FAIL" : "OK", s_falhas);
}

int main(int argc, char *argv[])
{
    (void)argc;
    (void)argv;
    SifInitRpc(0);
    /* a BIOS de um PS2 de verdade não carrega módulo do IOP da memória do EE sem o remendo (o som vai dentro do ELF) */
    sbv_patch_enable_lmb();
    sbv_patch_disable_prefix_check();
    Log("PS2ENGINE:BOOT_OK modelo 2D, ps2sdk (%d fases, %d sprites, %d atlas)", g_Jogo2d.nfases, g_Jogo2d.nsprites, g_Atlas2dCount);
    int vram = 0;
    int atlas = T2_Iniciar(Log, &vram);
    int pad = IniciarControle();
    if (!pad) Log("PS2ENGINE:PADTEST FAIL os modulos do controle ou o padPortOpen");
    int sons = T2_Sons();
    Video2d_Abertura(pad ? BotoesVideo : 0, Log); /* DT-451: o vídeo da marca da engine, como na abertura do jogo 3D */
    AutoTestes(atlas, vram, sons);

    N2_Iniciar(&s_m, &g_Jogo2d, T2_TELA_W, T2_TELA_H);
    Script_Iniciar(&s_m, Log);
    for (int n = 0;; n++) {
        unsigned int b = Botoes() | Script_Quadro(n);
        N2_Quadro(&s_m, b);
        T2_Comecar();
        N2_Desenhar(&s_m);
        {
            char t[32];
            int r, g, bl;
            if (Fps_Mostrando() && Fps_Texto(t, sizeof t, &r, &g, &bl)) T2_TextoGs(500, 12, t, r, g, bl);
        }
        T2_Terminar();
        Fps_Quadro(cpu_ticks());
    }
    return 0;
}
