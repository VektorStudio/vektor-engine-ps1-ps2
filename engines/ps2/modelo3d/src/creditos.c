#include "creditos.h"

#include <stdio.h>
#include <string.h>

static char s_linha[CREDITOS_LINHAS][CREDITOS_CHARS];
static int s_n, s_vel, s_h, s_sobe, s_ativos, s_altura = 448;

void Creditos_Altura(int h) { s_altura = h > 0 ? h : 448; }

void Creditos_Iniciar(const char *const *linhas, int n, int vel, int h)
{
    if (n > CREDITOS_LINHAS) n = CREDITOS_LINHAS;
    if (n < 0) n = 0;
    for (int i = 0; i < n; i++) {
        const char *l = linhas[i] ? linhas[i] : "";
        size_t t = strlen(l);
        if (t > CREDITOS_CHARS - 1) t = CREDITOS_CHARS - 1;
        memcpy(s_linha[i], l, t);
        s_linha[i][t] = 0;
    }
    s_n = n;
    s_vel = vel < 1 ? 1 : (vel > 8 ? 8 : vel);
    s_h = h > 0 ? h : s_altura;
    s_sobe = 0;
    s_ativos = n > 0;
}

void Creditos_Parar(void) { s_ativos = 0; }
int Creditos_Ativos(void) { return s_ativos; }
int Creditos_Quantas(void) { return s_n; }

int Creditos_Linha(int i, const char **texto, int *y, int *titulo)
{
    if (i < 0 || i >= s_n) return 0;
    *titulo = s_linha[i][0] == '#';
    *texto = s_linha[i] + (*titulo ? 1 : 0);
    if (*titulo && **texto == ' ') (*texto)++;
    *y = s_h + i * CREDITOS_ALTURA - s_sobe;
    return 1;
}

int Creditos_Quadro(void)
{
    if (!s_ativos) return 0;
    s_sobe += s_vel;
    /* acabou quando a última linha (com a altura dela) passou do topo */
    if (s_h + (s_n - 1) * CREDITOS_ALTURA - s_sobe + CREDITOS_ALTURA <= 0) {
        s_ativos = 0;
        return 1;
    }
    return 0;
}

int Creditos_Teste(char *msg, int max)
{
    static const char *const l[] = { "# Direcao", "", "Fulano de Tal" };
    int erros = 0;
    Creditos_Iniciar(l, 3, 4, 448);
    const char *t;
    int y, tit;
    /* no começo: a 1ª em 448 (logo abaixo da tela), a 3ª em 496 */
    if (!Creditos_Linha(0, &t, &y, &tit) || y != 448 || !tit || strcmp(t, "Direcao") != 0) erros++;
    if (!Creditos_Linha(2, &t, &y, &tit) || y != 496 || tit) erros++;
    int quadros = 0, acabou = 0;
    for (int k = 0; k < 1000 && !acabou; k++) {
        acabou = Creditos_Quadro();
        quadros++;
        if (quadros == 50 && Creditos_Linha(0, &t, &y, &tit) && y != 448 - 200) erros++;
    }
    /* acaba quando 496 + 24 - 4 * q <= 0: q = 130 */
    if (!acabou || quadros != 130 || Creditos_Ativos()) erros++;
    snprintf(msg, (size_t)max, "3 linhas a 4 px por quadro: o titulo sem o #, em 248 no quadro 50, acabaram no quadro %d (esperado 130)%s", quadros,
             erros ? " ERRADO" : "");
    Creditos_Parar();
    s_n = 0;
    return erros == 0;
}

#ifndef CREDITOS_SO_LOGICA
/* ------------------------------------------------------------------ o desenho */
#include "texto.h"
#include <stdlib.h>
#include <malloc.h>
#include <kernel.h>
#include <dma.h>
#include <gif_tags.h>
#include <gs_gp.h>

static qword_t *AD(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

qword_t *Creditos_Desenhar(qword_t *q, int largura, int altura)
{
    if (!s_ativos) return q;
    int ox = 2048 - largura / 2, oy = 2048 - altura / 2, k = 0;
    qword_t *tag = q++;
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), k++;
    q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM), k++;
    q = AD(q, GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ), k++;
    q = AD(q, GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2), k++;
    /* passa 1 pixel da borda e o recorte do GS corta, como o Fade (a regra 12 do LESSONS_LEARNED) */
    q = AD(q, GS_SET_XYZ((ox + largura + 1) << 4, (oy + altura + 1) << 4, 0), GS_REG_XYZ2), k++;
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1), k++;
    tag->dw[0] = GIF_SET_TAG(k, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    for (int i = 0; i < s_n; i++) {
        const char *t;
        int y, tit;
        Creditos_Linha(i, &t, &y, &tit);
        if (y < -CREDITOS_ALTURA || y > altura || !t[0]) continue;
        int x = (largura - Texto_Largura(t)) / 2;
        q = tit ? Texto_Desenhar(q, x, y, t, 128, 110, 40) : Texto_Desenhar(q, x, y, t, 120, 120, 120);
    }
    return q;
}

int Creditos_TesteTela(const framebuffer_t *tela, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    static qword_t pac[2048] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    int n = 0;
    /* um cinza 200 na tela toda (os créditos o cobrem de preto) */
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), n++;
    q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM), n++;
    q = AD(q, GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ), n++;
    q = AD(q, GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2), n++;
    q = AD(q, GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2), n++;
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    /* o título em y = 200 e o nome em 248: começa em h e sobe h - 200 */
    static const char *const l[] = { "# Direcao", "", "Fulano de Tal" };
    Creditos_Iniciar(l, 3, 1, h);
    s_sobe = h - 200;
    q = Creditos_Desenhar(q, w, h);
    Creditos_Parar();
    s_n = 0;
    q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, 1, GS_REG_FINISH);
    *(volatile u64 *)0x12001000 = 2;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    int voltas = 0;
    while (!(*(volatile u64 *)0x12001000 & 2) && ++voltas < 20000000)
        ;
    *(volatile u64 *)0x12001000 = 2;
    u32 *li = (u32 *)memalign(64, (size_t)w * 80 * 4);
    if (!li) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    /* as linhas 196..275: o título (amarelo) em cima, o nome (claro) embaixo, o resto preto */
    ler(tela, li, 0, 196, w, 80);
    int amarelos = 0, claros_cima = 0, claros_baixo = 0, cinzas = 0;
    for (int y = 0; y < 80; y++)
        for (int x = 0; x < w; x++) {
            u32 c = li[y * w + x];
            int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
            if (x < 80) {
                cinzas += r > 150; /* a borda da tela (longe do texto): o cinza 200 do fundo não pode sobrar */
                continue;
            }
            if (r > b + 40 && g > b + 30) amarelos += y < 26;
            else if (r > 150 && g > 150 && b > 150) {
                if (y >= 48) claros_baixo++;
                else claros_cima++;
            }
        }
    free(li);
    int ok = voltas < 20000000 && amarelos > 50 && claros_baixo > 50 && cinzas == 0;
    snprintf(msg, (size_t)max, "o titulo com %d pixels amarelos em y = 200, o nome com %d claros em y = 248, %d do cinza do fundo na borda (esperado 0)", amarelos,
             claros_baixo, cinzas);
    (void)claros_cima;
    return ok;
}
#endif

/* os avisos de terceiros (item 37): o que o ELF leva de código de outros, com a licença (as mesmas linhas do
 * Ps2Avisos.Linhas do Studio, que também grava o AVISOS.TXT do disco); o jogo põe nos créditos pelo ps2.creditos_avisos() */
const char *const g_CreditosAvisos[] = {
    "# Componentes de terceiros",
    "ps2sdk (ps2dev) e a libmpeg dele",
    "  Academic Free License 2.0",
    "newlib e libgcc (o toolchain ps2dev)",
    "  BSD e a GCC Runtime Library Exception",
    "Lua 5 (Lua.org, PUC-Rio): licenca MIT",
    "libogg, libvorbis e libtheora",
    "  (Xiph.Org Foundation): BSD-3-Clause",
    "orwf (formatos RenderWare): licenca MIT",
};
const int g_CreditosAvisosN = (int)(sizeof g_CreditosAvisos / sizeof g_CreditosAvisos[0]);
