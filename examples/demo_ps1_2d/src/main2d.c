/*
 * O jogo 2D do PS1 (item 51d): o laço de 60 quadros por segundo com a regra do núcleo 2D (nucleo2d.c) e o desenho do
 * tela2d_ps1.c. Com -DPS1_SELFTEST_2D (o gate "emulator"), antes do jogo roda os autotestes e escreve no TTY:
 *   PS1ENGINE:2DMAPA ... 2DSAVE        os testes do núcleo (os mesmos do PS2)
 *   PS1ENGINE:2DTEXTURA / 2DSOM        a VRAM e a RAM do SPU lidas de volta iguais às do jogo
 *   PS1ENGINE:2DCARTAO                 o save gravado no cartão e lido de volta
 *   PS1ENGINE:2DROBO <fase>            o robô joga cada fase do jogo (sem desenhar)
 *   PS1ENGINE:2DTELA <fase>            cada fase desenhada e a tela lida de volta (as cores que aparecem)
 *   PS1ENGINE:2DJOGO                   600 quadros jogados e desenhados, com o tempo medido pelo VSync
 *   PS1ENGINE:2DRESUMO                 o total de falhas
 */
#include <stdint.h>
#include <stdio.h>
#include <psxgpu.h>
#include <psxapi.h>
#include "tela2d.h"
#include "video2d.h"

static N2Mundo s_m;

#ifdef PS1_SELFTEST_2D
static int s_falhas;

static void Log(const char *linha)
{
    printf("PS1ENGINE:%s\n", linha);
    if (linha[0] && (linha[0] != ' '))
    {
        const char *p = linha;
        while (*p && *p != ' ') p++;
        if (p[0] == ' ' && p[1] == 'F' && p[2] == 'A' && p[3] == 'I' && p[4] == 'L') s_falhas++;
    }
}

static int Cores(int fase)
{
    static unsigned short linha[T2_TELA_W];
    unsigned short vistas[64];
    int n = 0, y, x, k;
    (void)fase;
    for (y = 4; y < T2_TELA_H; y += 8) /* 30 linhas: o céu do espaço tem poucas estrelas */
    {
        T2_LerLinha(y, linha);
        for (x = 0; x < T2_TELA_W; x++)
        {
            for (k = 0; k < n && vistas[k] != linha[x]; k++) {}
            if (k == n && n < 64) vistas[n++] = linha[x];
        }
    }
    return n;
}

static void AutoTestes(void)
{
    int f, a, q, ok;
    char resumo[160];
    unsigned char d[N2_SAVE_BYTES], lido[N2_SAVE_BYTES];
    N2_AutoTeste(Log); /* as falhas são contadas pelo Log */

    ok = 1;
    for (a = 0; a < g_Atlas2dCount; a++) ok &= T2_ConferirAtlas(a);
    printf("PS1ENGINE:2DTEXTURA %s %d atlas na VRAM iguais aos do jogo\n", ok ? "OK" : "FAIL", g_Atlas2dCount);
    if (!ok) s_falhas++;

    ok = 1;
    for (a = 0; a < N2S_N; a++) ok &= T2_ConferirSom(a);
    printf("PS1ENGINE:2DSOM %s %d sons na RAM do SPU iguais aos do jogo\n", ok ? "OK" : "FAIL", N2S_N);
    if (!ok) s_falhas++;

    for (q = 0; q < N2_SAVE_BYTES; q++) d[q] = (unsigned char)(q * 7 + 3);
    ok = C2_Salvar(d, N2_SAVE_BYTES) && C2_Carregar(lido, N2_SAVE_BYTES);
    for (q = 0; ok && q < N2_SAVE_BYTES; q++) ok = d[q] == lido[q];
    printf("PS1ENGINE:2DCARTAO %s %d bytes gravados e lidos de volta (bu00:%s)\n", ok ? "OK" : "FAIL", N2_SAVE_BYTES, g_Save2dNome);
    if (!ok) s_falhas++;

    for (f = 0; f < g_Jogo2d.nfases; f++)
    {
        s_m.tela_w = T2_TELA_W;
        s_m.tela_h = T2_TELA_H;
        ok = N2_RoboFase(&s_m, &g_Jogo2d, f, 1500, resumo, sizeof(resumo));
        printf("PS1ENGINE:2DROBO %s %s %s\n", g_Jogo2d.fases[f].nome, ok ? "OK" : "FAIL", resumo);
        if (!ok) s_falhas++;
    }

    for (f = 0; f < g_Jogo2d.nfases; f++)
    {
        int cores, prims, faltou;
        N2_Iniciar(&s_m, &g_Jogo2d, T2_TELA_W, T2_TELA_H);
        s_m.sem_save = 1;
        N2_Fase(&s_m, f);
        for (q = 0; q < 30; q++)
        {
            T2_Comecar();
            N2_Quadro(&s_m, q > 5 ? N2B_DIR : 0);
            N2_Desenhar(&s_m);
            T2_Terminar();
        }
        prims = T2_Primitivos();
        faltou = T2_Faltou();
        cores = Cores(f);
        ok = cores >= 4 && !faltou;
        printf("PS1ENGINE:2DTELA %s %s cores=%d primitivos=%d\n", g_Jogo2d.fases[f].nome, ok ? "OK" : "FAIL", cores, prims);
        if (!ok) s_falhas++;
    }

    /* jogado e desenhado: a 1ª fase com o controle fingido (direita e o pulo de vez em quando) */
    {
        int v0, v1, x0 = 0, x1 = 0, i;
        N2_Iniciar(&s_m, &g_Jogo2d, T2_TELA_W, T2_TELA_H);
        s_m.sem_save = 1;
        N2_Fase(&s_m, 0);
        for (i = 0; i < s_m.nobj; i++)
            if (s_m.obj[i].tipo == N2O_JOGADOR) x0 = s_m.obj[i].x >> N2_FX;
        v0 = VSync(-1);
        for (q = 0; q < 600; q++)
        {
            T2_Comecar();
            N2_Quadro(&s_m, N2B_DIR | ((q % 50) < 18 ? N2B_A : 0));
            N2_Desenhar(&s_m);
            T2_Terminar();
        }
        v1 = VSync(-1);
        for (i = 0; i < s_m.nobj; i++)
            if (s_m.obj[i].tipo == N2O_JOGADOR) x1 = s_m.obj[i].x >> N2_FX;
        ok = (v1 - v0) <= 600 + 60 && x1 - x0 > 64;
        printf("PS1ENGINE:2DJOGO %s 600 quadros em %d VSyncs, andou %d px, %d primitivos no ultimo\n", ok ? "OK" : "FAIL",
               v1 - v0, x1 - x0, T2_Primitivos());
        if (!ok) s_falhas++;
    }
    printf("PS1ENGINE:2DRESUMO %s falhas=%d\n", s_falhas ? "FAIL" : "OK", s_falhas);
}
#endif

int main(void)
{
    T2_Iniciar();
    printf("PS1ENGINE:BOOT_OK modelo 2D (%d fases, %d sprites, %d atlas)\n", g_Jogo2d.nfases, g_Jogo2d.nsprites, g_Atlas2dCount);
    Video2d_Abertura(); /* DT-451: o vídeo da marca da engine, como na abertura do jogo 3D */
#ifdef PS1_SELFTEST_2D
    AutoTestes();
#endif
    N2_Iniciar(&s_m, &g_Jogo2d, T2_TELA_W, T2_TELA_H);
    for (;;)
    {
        T2_Comecar();
        N2_Quadro(&s_m, T2_Botoes());
        N2_Desenhar(&s_m);
        T2_Terminar();
    }
    return 0;
}
