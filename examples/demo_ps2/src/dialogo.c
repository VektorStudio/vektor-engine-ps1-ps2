#include "dialogo.h"

#include <stdio.h>
#include <string.h>

typedef struct {
    char nome[48];
    char texto[DIALOGO_TEXTO];
    int velocidade, numero;
} Fala;

static Fala s_fila[DIALOGO_FILA];
static int s_ini, s_n, s_proximo_numero = 1;
static int (*s_largura)(const char *);
/* a fala aberta: as linhas todas (quebradas), a página e as letras já mostradas dela */
static char s_linhas[64][DIALOGO_LINHA_MAX];
static int s_n_linhas, s_pagina, s_letras, s_aberta;
static char s_legenda[DIALOGO_LINHA_MAX];
static int s_legenda_quadros;

static int LarguraPadrao(const char *s) { return (int)strlen(s) * 10; }

static int s_trava; /* depois da conversa: o movimento travado até soltar (Dialogo_Entrada) */

void Dialogo_Iniciar(int (*largura)(const char *))
{
    s_trava = 0;
    s_largura = largura ? largura : LarguraPadrao;
    s_ini = s_n = 0;
    s_proximo_numero = 1;
    s_aberta = 0;
    s_legenda[0] = 0;
    s_legenda_quadros = 0;
}

/* quebra o texto em linhas de até DIALOGO_LARGURA pixels, sem cortar palavras (uma palavra maior que a linha vai sozinha);
 * o \n força a linha nova */
static int Quebrar(const char *t, char linhas[][DIALOGO_LINHA_MAX], int max)
{
    int n = 0;
    char atual[DIALOGO_LINHA_MAX] = "";
    const char *p = t;
    while (*p && n < max) {
        if (*p == '\n') {
            snprintf(linhas[n++], DIALOGO_LINHA_MAX, "%s", atual);
            atual[0] = 0;
            p++;
            continue;
        }
        if (*p == ' ') {
            p++;
            continue;
        }
        const char *f = p;
        while (*f && *f != ' ' && *f != '\n') f++;
        char palavra[DIALOGO_LINHA_MAX];
        int lp = (int)(f - p) < DIALOGO_LINHA_MAX - 1 ? (int)(f - p) : DIALOGO_LINHA_MAX - 1;
        memcpy(palavra, p, (size_t)lp);
        palavra[lp] = 0;
        char tenta[DIALOGO_LINHA_MAX * 2];
        snprintf(tenta, sizeof tenta, "%s%s%s", atual, atual[0] ? " " : "", palavra);
        if (atual[0] && (s_largura(tenta) > DIALOGO_LARGURA || strlen(tenta) >= DIALOGO_LINHA_MAX)) {
            snprintf(linhas[n++], DIALOGO_LINHA_MAX, "%s", atual);
            snprintf(atual, sizeof atual, "%s", palavra);
        } else {
            size_t lt = strlen(tenta) < sizeof atual - 1 ? strlen(tenta) : sizeof atual - 1;
            memcpy(atual, tenta, lt);
            atual[lt] = 0;
        }
        p = f;
    }
    if (atual[0] && n < max) snprintf(linhas[n++], DIALOGO_LINHA_MAX, "%s", atual);
    return n;
}

int Dialogo_Paginas(const char *texto)
{
    static char l[64][DIALOGO_LINHA_MAX];
    if (!s_largura) s_largura = LarguraPadrao;
    int n = Quebrar(texto, l, 64);
    return (n + DIALOGO_LINHAS - 1) / DIALOGO_LINHAS;
}

static void Abrir(void)
{
    if (s_n == 0) {
        s_aberta = 0;
        return;
    }
    s_n_linhas = Quebrar(s_fila[s_ini].texto, s_linhas, 64);
    s_pagina = 0;
    s_letras = 0;
    s_aberta = 1;
}

int Dialogo_Falar(const char *nome, const char *texto, int velocidade)
{
    if (!s_largura) s_largura = LarguraPadrao;
    if (s_n >= DIALOGO_FILA) return 0;
    Fala *f = &s_fila[(s_ini + s_n) % DIALOGO_FILA];
    snprintf(f->nome, sizeof f->nome, "%s", nome ? nome : "");
    snprintf(f->texto, sizeof f->texto, "%s", texto ? texto : "");
    f->velocidade = velocidade > 0 ? velocidade : 1;
    f->numero = s_proximo_numero++;
    s_n++;
    if (!s_aberta) Abrir();
    return f->numero;
}

int Dialogo_Aberto(void) { return s_aberta; }

/* as letras (UTF-8: cada letra é 1 byte de início + os de continuação 10xxxxxx) da página atual */
static int LetrasPagina(void)
{
    int total = 0;
    for (int i = s_pagina * DIALOGO_LINHAS; i < s_n_linhas && i < (s_pagina + 1) * DIALOGO_LINHAS; i++)
        for (const unsigned char *c = (const unsigned char *)s_linhas[i]; *c; c++) total += (*c & 0xC0) != 0x80;
    return total;
}

static int s_ritmo = 1, s_meio;
void Dialogo_Ritmo(int ritmo) { s_ritmo = ritmo < 0 ? 0 : (ritmo > 2 ? 2 : ritmo); }

int Dialogo_Quadro(int x_novo)
{
    if (s_legenda_quadros > 0 && --s_legenda_quadros == 0) s_legenda[0] = 0;
    if (!s_aberta) return 0;
    int total = LetrasPagina();
    if (s_letras < total) {
        int passo = s_fila[s_ini].velocidade;
        if (s_ritmo == 2) passo *= 2;
        else if (s_ritmo == 0 && (s_meio ^= 1) == 0) passo = 0; /* lento: as letras de um quadro sim, outro não */
        s_letras += passo;
        if (x_novo) s_letras = total; /* o X completa a página */
        if (s_letras > total) s_letras = total;
        return 0;
    }
    if (!x_novo) return 0;
    /* completa e X: a próxima página, a próxima fala ou o fim */
    if ((s_pagina + 1) * DIALOGO_LINHAS < s_n_linhas) {
        s_pagina++;
        s_letras = 0;
        return 0;
    }
    int fechou = s_fila[s_ini].numero;
    s_ini = (s_ini + 1) % DIALOGO_FILA;
    s_n--;
    Abrir();
    return fechou;
}

void Dialogo_Legenda(const char *texto, int quadros)
{
    snprintf(s_legenda, sizeof s_legenda, "%s", texto ? texto : "");
    s_legenda_quadros = s_legenda[0] ? (quadros > 0 ? quadros : 1) : 0;
}

int Dialogo_Linhas(const char **nome, char linhas[DIALOGO_LINHAS][DIALOGO_LINHA_MAX], int *completa, const char **legenda)
{
    *legenda = s_legenda[0] ? s_legenda : 0;
    *completa = 0;
    *nome = 0;
    if (!s_aberta) return 0;
    *nome = s_fila[s_ini].nome;
    int resta = s_letras, n = 0;
    for (int i = s_pagina * DIALOGO_LINHAS; i < s_n_linhas && i < (s_pagina + 1) * DIALOGO_LINHAS; i++, n++) {
        /* copia até as letras que já apareceram (uma letra UTF-8 vai inteira) */
        const unsigned char *c = (const unsigned char *)s_linhas[i];
        int b = 0;
        while (c[b] && resta > 0) {
            b++;
            while ((c[b] & 0xC0) == 0x80) b++;
            resta--;
        }
        memcpy(linhas[n], s_linhas[i], (size_t)b);
        linhas[n][b] = 0;
    }
    *completa = s_letras >= LetrasPagina();
    return n;
}

u32 Dialogo_Entrada(u32 botoes, int conversando, u32 movimento)
{
    if (conversando) {
        s_trava = 1;
        return 0;
    }
    if (s_trava) {
        if (botoes & movimento) return botoes & ~movimento;
        s_trava = 0;
    }
    return botoes;
}

int Dialogo_Teste(char *msg, int max)
{
    int (*antes)(const char *) = s_largura;
    Dialogo_Iniciar(antes);
    int erros = 0;
    /* a quebra: um texto de 40 palavras de 9 letras ("palavra01" ...) com a largura de cada linha < 560 */
    char longo[DIALOGO_TEXTO] = "";
    for (int i = 0; i < 40; i++) {
        size_t l = strlen(longo);
        snprintf(longo + l, sizeof longo - l, "%spalavra%02d", i ? " " : "", i);
    }
    static char l[64][DIALOGO_LINHA_MAX];
    int nl = Quebrar(longo, l, 64), maior = 0, palavras = 0;
    for (int i = 0; i < nl; i++) {
        int w = s_largura(l[i]);
        if (w > maior) maior = w;
        for (const char *c = l[i]; *c; c++) palavras += *c == 'p';
    }
    int paginas = Dialogo_Paginas(longo);
    erros += maior > DIALOGO_LARGURA || palavras != 40 || nl < 2 || paginas != (nl + 2) / 3;
    /* a máquina de escrever: "Ação já!" tem 8 letras (12 bytes não): na velocidade 1, 3 quadros = "Açã" */
    Dialogo_Falar("Velho", "Ação já!", 1);
    int f2 = Dialogo_Falar("Velho", longo, 2);
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa;
    for (int q = 0; q < 3; q++) Dialogo_Quadro(0);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += strcmp(li[0], "A\xc3\xa7\xc3\xa3") != 0 || completa || strcmp(nome, "Velho") != 0;
    char tres[DIALOGO_LINHA_MAX];
    memcpy(tres, li[0], sizeof tres);
    /* o X completa; outro X passa para a 2ª fala (a 1ª fecha) */
    erros += Dialogo_Quadro(1) != 0;
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += !completa || strcmp(li[0], "Ação já!") != 0;
    int fechou1 = Dialogo_Quadro(1);
    erros += fechou1 != 1 || !Dialogo_Aberto();
    /* a 2ª: X em cada página (completa e passa) até fechar */
    int fechou2 = 0, voltas = 0;
    while (Dialogo_Aberto() && voltas++ < 100) {
        Dialogo_Quadro(1);
        int f = Dialogo_Quadro(1);
        if (f) fechou2 = f;
    }
    erros += fechou2 != f2 || Dialogo_Aberto();
    /* a legenda some no tempo */
    Dialogo_Legenda("— Quem está aí?", 3);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    int tinha = leg != 0;
    for (int q = 0; q < 3; q++) Dialogo_Quadro(0);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += !tinha || leg != 0;
    Dialogo_Iniciar(antes);
    /* (a mensagem sem os acentos: o registro de algumas rodadas perde os bytes fora do ASCII) */
    int letras_tres = 0;
    for (const unsigned char *c = (const unsigned char *)tres; *c; c++) letras_tres += (*c & 0xC0) != 0x80;
    snprintf(msg, (size_t)max, "40 palavras em %d linhas (a maior com %d px de %d) e %d paginas; a fala acentuada letra a letra (3 quadros: %d letras, %d bytes), o X completa e passa; 2 falas na fila fechadas (%d e %d); a legenda sumiu no tempo",
             nl, maior, DIALOGO_LARGURA, paginas, letras_tres, (int)strlen(tres), fechou1, fechou2);
    return erros == 0;
}

#ifndef DIALOGO_SO_LOGICA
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

#define CAIXA_X0 30
#define CAIXA_ALTURA 100

qword_t *Dialogo_Desenhar(qword_t *q, int largura, int altura)
{
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa, n = Dialogo_Linhas(&nome, li, &completa, &leg);
    int y0 = altura - CAIXA_ALTURA - 18;
    if (s_aberta) {
        /* a caixa: um azul bem escuro meio transparente, (Cs - Cd) * As + Cd com As = 100 de 128 */
        int ox = 2048 - largura / 2, oy = 2048 - altura / 2, k = 0;
        qword_t *tag = q++;
        q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), k++;
        q = AD(q, GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1), k++;
        q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM), k++;
        q = AD(q, GS_SET_RGBAQ(8, 10, 30, 100, 0x3F800000), GS_REG_RGBAQ), k++;
        q = AD(q, GS_SET_XYZ((ox + CAIXA_X0) << 4, (oy + y0) << 4, 0), GS_REG_XYZ2), k++;
        q = AD(q, GS_SET_XYZ((ox + largura - CAIXA_X0) << 4, (oy + y0 + CAIXA_ALTURA) << 4, 0), GS_REG_XYZ2), k++;
        q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1), k++;
        tag->dw[0] = GIF_SET_TAG(k, 0, 0, 0, GIF_FLG_PACKED, 1);
        tag->dw[1] = GIF_REG_AD;
        if (nome && nome[0]) q = Texto_Desenhar(q, CAIXA_X0 + 20, y0 + 6, nome, 128, 120, 40);
        for (int i = 0; i < n; i++) q = Texto_Desenhar(q, CAIXA_X0 + 20, y0 + 26 + 22 * i, li[i], 120, 120, 120);
        if (completa) q = Texto_Desenhar(q, largura - CAIXA_X0 - 30, y0 + CAIXA_ALTURA - 24, ">", 128, 120, 40);
    }
    if (leg) {
        /* a legenda no meio, acima da caixa, com uma sombra; maior que a linha, quebra em até 3 (a última fica no lugar
         * de sempre e as outras sobem) */
        char ll[3][DIALOGO_LINHA_MAX];
        int nl = s_largura ? Quebrar(leg, ll, 3) : 0;
        if (nl <= 0) {
            snprintf(ll[0], DIALOGO_LINHA_MAX, "%s", leg);
            nl = 1;
        }
        for (int i = 0; i < nl; i++) {
            int w = Texto_Largura(ll[i]), x = (largura - w) / 2, y = y0 - 30 - 22 * (nl - 1 - i);
            q = Texto_Desenhar(q, x + 2, y + 2, ll[i], 0, 0, 0);
            q = Texto_Desenhar(q, x, y, ll[i], 128, 128, 128);
        }
    }
    return q;
}

int Dialogo_TesteTela(const framebuffer_t *tela, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    static qword_t pac[2048] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    int n = 0;
    /* um fundo cinza 200 embaixo; a caixa com o nome e uma linha por cima */
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), n++;
    q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM), n++;
    q = AD(q, GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ), n++;
    q = AD(q, GS_SET_XYZ(ox << 4, (oy + h - 160) << 4, 0), GS_REG_XYZ2), n++;
    q = AD(q, GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2), n++;
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    int (*antes)(const char *) = s_largura;
    Dialogo_Iniciar(Texto_Largura);
    Dialogo_Falar("Velho", "Cuidado com o porão.", 100);
    Dialogo_Quadro(0);
    q = Dialogo_Desenhar(q, w, h);
    Dialogo_Iniciar(antes);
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
    int y0 = h - CAIXA_ALTURA - 18;
    u32 *l = (u32 *)memalign(64, (size_t)w * 32 * 4);
    if (!l) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    /* as linhas do nome: os pixels amarelos (o nome) e, na mesma faixa, a caixa escura e o cinza fora dela */
    ler(tela, l, 0, y0 + 2, w, 32);
    int amarelos = 0;
    for (int i = 0; i < w * 32; i++) {
        u32 c = l[i];
        int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
        amarelos += r > b + 40 && g > b + 30; /* o nome: o vermelho e o verde bem acima do azul */
    }
    int caixa = (int)(l[28 * w + 320] & 0xFF), fora = (int)(l[28 * w + 10] & 0xFF);
    free(l);
    snprintf(msg, (size_t)max, "a caixa do dialogo sobre o cinza 200: dentro %d (escura), fora %d; o nome com %d pixels amarelos", caixa, fora, amarelos);
    return caixa < 80 && abs(fora - 200) <= 12 && amarelos > 20;
}
#endif
