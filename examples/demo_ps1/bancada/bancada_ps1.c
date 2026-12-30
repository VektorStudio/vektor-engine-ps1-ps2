/*
 * Bancada de diagnóstico do PS1/PSone (P76): o programa (BANCADA.EXE). A tela de 320 x 240 em pt-BR, com a fonte PT Sans
 * Bold 11 da própria bancada (BC15: os acentos de verdade; o atlas vem no EXE, não no CD), as faixas e os painéis, a barra
 * de progresso com o tempo que falta, a criancinha 3D dando joinha (o sinal de que não travou), o bipe ao começar e a tela
 * final. O menu dos modos, a fila (CÍRCULO pula, SELECT cancela salvando o parcial), as perguntas, o laudo do P75 e o
 * relatório no cartão (P78).
 *
 * Build de teste (make BANCADA_TESTE=1): o roteiro do gate aperta os botões sozinho.
 */
#include "bancada_ps1.h"
#include "vibra.h"
#include "fonte_bancada_ps1.h"
#include <psxspu.h>

#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <psxapi.h>
#include <psxetc.h>
#include <psxgpu.h>
#include <psxcd.h>

FilaPs1 g_F;

void Bancada_Log(const char *fmt, ...)
{
    char linha[300];
    va_list ap;
    va_start(ap, fmt);
    int pos = 0;
    linha[0] = 0;
    bancada_texto_anexarv(linha, sizeof linha, &pos, fmt, ap);
    va_end(ap);
    printf("%s\n", linha);
}

const char *Sonda_Nome(int s)
{
    static const char *const n[SONDAS] = { "Identificação", "Controle e vibração", "Cartão", "RAM (2 MB)", "Scratchpad (1 KB)", "VRAM (1 MB)", "Leitor de CD",
                                           "Relógio e região", "GTE", "SPU", "Vídeo (guiado)", "Áudio do CD (guiado)", "Tampa do leitor (guiada)",
                                           "Leitor quente (15 min)" };
    return s >= 0 && s < SONDAS ? n[s] : "?";
}
const char *Sonda_NomeEstado(int e)
{
    static const char *const n[] = { "-", "na fila", "rodando", "feita", "pulada", "cancelada", "ainda não disponível", "fora do modo Rápido" };
    return e >= 0 && e <= SONDA_FORA_DO_MODO ? n[e] : "?";
}
const char *Modo_Nome(int m)
{
    static const char *const n[MODOS] = { "Rápido", "Checkup geral", "Geral + deriva", "Escolher" };
    return m >= 0 && m < MODOS ? n[m] : "?";
}
/* o leitor quente (BC29) não é escolhido sozinho: entra só no modo "Geral + deriva" (Fila_Montar) */
static int Disponivel(int s) { return s >= 0 && s < SONDAS && s != SONDA_GTE && s != SONDA_DERIVA; }
/* o Rápido (BC9): as memórias inteiras (RAM, scratchpad e VRAM) e o leitor nas 3 zonas, como o Geral; fora dele só as
 * guiadas (vibração, vídeo) e o relógio do VSync */
static int NoRapido(int s) { return s <= SONDA_SCRATCH || s == SONDA_VRAM || s == SONDA_LEITOR; }
static uint32_t Estimado(int s, int modo)
{
    /* ... RELOGIO, GTE, SPU (DT-471: a memória e as duas perguntas), VIDEO */
    static const uint32_t r[SONDAS] = { 50, 3000, 3000, 15000, 20, 3000, 30000, 0, 0, 0, 0, 0, 0, 0 },
                          g[SONDAS] = { 50, 45000, 3000, 15000, 20, 3000, 50000, 1200, 0, 6000, 15000, 12000, 15000, 920000 };
    return modo == MODO_RAPIDO ? r[s] : g[s];
}

/* ------------------------------------------------------------------ vídeo */

#define OTLEN 8
#define POOL 49152
static DISPENV s_disp[2];
static DRAWENV s_draw[2];
static uint32_t s_ot[2][OTLEN];
static uint8_t s_pool[2][POOL];
static uint8_t *s_pri;
static int s_buf;
static uint32_t s_quadro; /* os quadros mostrados: o relógio das animações (BC15) */
static void Bipe_Quadro(void);

static void Video_Iniciar(void)
{
    ResetGraph(0);
    SetDefDispEnv(&s_disp[0], 0, 0, 320, 240);
    SetDefDrawEnv(&s_draw[0], 0, 240, 320, 240);
    SetDefDispEnv(&s_disp[1], 0, 240, 320, 240);
    SetDefDrawEnv(&s_draw[1], 0, 0, 320, 240);
    for (int i = 0; i < 2; i++) {
        s_draw[i].isbg = 1;
        setRGB0(&s_draw[i], 14, 20, 38); /* o fundo azul-noite da bancada (BC15) */
    }
    PutDispEnv(&s_disp[0]);
    PutDrawEnv(&s_draw[0]);
    SetDispMask(1);
}

static void Quadro_Comecar(void)
{
    ClearOTagR(s_ot[s_buf], OTLEN);
    s_pri = s_pool[s_buf];
}

static void Quadro_Fim(void)
{
    DrawSync(0);
    VSync(0);
    PutDispEnv(&s_disp[s_buf]);
    PutDrawEnv(&s_draw[s_buf]);
    DrawOTag(&s_ot[s_buf][OTLEN - 1]);
    s_buf ^= 1;
    s_quadro++;
    Bipe_Quadro();
    Sonda_SpuQuadro(); /* o tom do teste de som (DT-471): para sozinho em ~1 s, mesmo com a sessão cancelada */
}

static int Cabe(int bytes) { return s_pri + bytes < s_pool[s_buf] + POOL; }

static void Caixa(int x, int y, int w, int h, int r, int g, int b, int camada)
{
    if (!Cabe(sizeof(TILE))) return;
    TILE *t = (TILE *)s_pri;
    setTile(t);
    setXY0(t, x, y);
    setWH(t, w, h);
    setRGB0(t, r, g, b);
    addPrim(&s_ot[s_buf][camada], t);
    s_pri += sizeof(TILE);
}

/* ------------------------------------------------------------------ o texto (BC15: a PT Sans Bold 11, com os acentos)
 * O atlas de 4 bits fica na VRAM em (960, 0) e a paleta em (960, 64): a faixa das fontes, fora da VRAM que a sonda testa
 * (x de 320 a 959). Cada letra é um SPRT com a textura; a cor do texto multiplica a da fonte (128 = branco). */

#define FONTE_X 960
#define FONTE_Y 0
#define CLUT_X 960
#define CLUT_Y 64

static void Fonte_Iniciar(void)
{
    RECT r = { FONTE_X, FONTE_Y, (short)(g_BFonteLargura / 4), (short)g_BFonteAltura };
    LoadImage(&r, (const uint32_t *)g_BFonteTex);
    /* a paleta: 0 transparente (0x0000), 1..15 do cinza ao branco (o índice 15 é a cor cheia) */
    static uint16_t clut[16] __attribute__((aligned(4)));
    for (int i = 0; i < 16; i++) {
        int v = i == 0 ? 0 : 8 + i * 23 / 15;
        if (v > 31) v = 31;
        clut[i] = i == 0 ? 0 : (uint16_t)(v | (v << 5) | (v << 10));
    }
    RECT rc = { CLUT_X, CLUT_Y, 16, 1 };
    LoadImage(&rc, (const uint32_t *)clut);
    DrawSync(0);
}

/* o próximo código Unicode de um texto UTF-8 (só até 2 bytes: o ASCII e os acentos do português) */
static int Codigo(const unsigned char **p)
{
    unsigned c = **p;
    if (c < 0x80) {
        (*p)++;
        return (int)c;
    }
    if ((c & 0xE0) == 0xC0 && (*p)[1]) {
        unsigned d = (*p)[1];
        *p += 2;
        return (int)(((c & 0x1F) << 6) | (d & 0x3F));
    }
    (*p)++;
    while ((**p & 0xC0) == 0x80) (*p)++;
    return '?';
}

static const BLetra *Achar(int codigo)
{
    int lo = 0, hi = g_BFonteLetrasN - 1;
    while (lo <= hi) {
        int m = (lo + hi) / 2;
        if (g_BFonteLetras[m].codigo == codigo) return &g_BFonteLetras[m];
        if (g_BFonteLetras[m].codigo < codigo) lo = m + 1;
        else hi = m - 1;
    }
    return codigo == '?' ? 0 : Achar('?');
}

/* a largura de uma linha de texto (para centralizar) */
static int Largura(const char *s)
{
    int w = 0;
    const unsigned char *p = (const unsigned char *)s;
    while (*p && *p != '\n') {
        const BLetra *l = Achar(Codigo(&p));
        if (l) w += l->avanco;
    }
    return w;
}

/* uma ou mais linhas (com \n) na cor dada (128 = branco), na camada 0 (a da frente); devolve o y da linha seguinte */
static int EscreverCor(int x, int y, int r, int g, int b, const char *fmt, ...) __attribute__((format(printf, 6, 7)));
static int EscreverCor(int x, int y, int r, int g, int b, const char *fmt, ...)
{
    char t[400];
    va_list ap;
    va_start(ap, fmt);
    int pos = 0;
    t[0] = 0;
    bancada_texto_anexarv(t, sizeof t, &pos, fmt, ap);
    va_end(ap);
    const unsigned char *p = (const unsigned char *)t;
    int pen = x, desenhou = 0;
    while (*p) {
        if (*p == '\n') {
            p++;
            pen = x;
            y += g_BFonteLinha;
            continue;
        }
        const BLetra *l = Achar(Codigo(&p));
        if (!l) continue;
        if (l->w > 0 && l->h > 0 && pen + l->avanco <= 316 && Cabe(sizeof(SPRT) + 16)) {
            SPRT *s = (SPRT *)s_pri;
            setSprt(s);
            setXY0(s, pen + l->xoff, y + g_BFonteAscent + l->yoff);
            setWH(s, l->w, l->h);
            setUV0(s, l->u, l->v);
            setClut(s, CLUT_X, CLUT_Y);
            setRGB0(s, r, g, b);
            addPrim(&s_ot[s_buf][0], s);
            s_pri += sizeof(SPRT);
            desenhou = 1;
        }
        pen += l->avanco;
    }
    /* a página de textura da fonte, posta por último na lista = desenhada antes das letras desta chamada */
    if (desenhou && Cabe(sizeof(DR_TPAGE))) {
        DR_TPAGE *tp = (DR_TPAGE *)s_pri;
        setDrawTPage(tp, 0, 1, getTPage(0, 0, FONTE_X, FONTE_Y));
        addPrim(&s_ot[s_buf][0], tp);
        s_pri += sizeof(DR_TPAGE);
    }
    return y + g_BFonteLinha;
}

/* as cores da bancada (BC15): o texto claro, o destaque âmbar, o verde do "feito", o vermelho do erro e o cinza */
#define COR_TEXTO 116, 120, 128
#define COR_DESTAQUE 128, 98, 40
#define COR_OK 60, 122, 74
#define COR_ERRO 128, 52, 52
#define COR_SUAVE 76, 84, 100
#define Escrever(x, y, ...) EscreverCor(x, y, COR_TEXTO, __VA_ARGS__)

/* a faixa de cima e a de baixo, com 8 linhas de folga na borda: a TV (e o DuckStation) cortam umas 8 linhas em cima e
 * embaixo da imagem de 240 (o overscan; visto nas fotos do BC15) */
#define TOPO 34    /* a 1ª linha livre abaixo da faixa de cima */
#define RODAPE 206 /* o começo da faixa de baixo */

static void Cabecalho(const char *titulo)
{
    Caixa(0, 0, 320, 30, 26, 48, 88, 6);
    Caixa(0, 30, 320, 2, 240, 170, 60, 6);
    EscreverCor(10, 10, 128, 128, 128, "%s", titulo);
}

/* o complemento à direita da faixa de cima (o modo, o tempo) */
static void CabecalhoDireita(int r, int g, int b, const char *s)
{
    EscreverCor(310 - Largura(s), 10, r, g, b, "%s", s);
}

static void Rodape(const char *dicas)
{
    Caixa(0, RODAPE, 320, 240 - RODAPE, 20, 28, 48, 6);
    Caixa(0, RODAPE, 320, 1, 40, 54, 84, 6);
    EscreverCor(10, RODAPE + 3, COR_SUAVE, "%s", dicas);
}

/* ------------------------------------------------------------------ a criança 3D (BC15)
 * Uma criancinha de blocos de frente para a tela, respirando (o peito sobe e desce), piscando, virando a cabeça devagar para
 * olhar os lados, dando pulinhos e fazendo o gesto de pensar (a mão no queixo): o sinal de que a bancada não travou. O
 * modelo fica no mínimo de propósito (16 blocos, até 3 faces visíveis cada) para não pesar na CPU nem na GPU durante as
 * sondas; as animações são só contas de seno e cosseno em tabela sobre esses blocos. É uma forma simples desenhada aqui, sem arte de ninguém. Tudo em inteiros
 * na CPU (seno em tabela, ponto fixo de 12 bits), sem a GTE e sem textura: só quadriláteros chapados no quadro (x < 320),
 * longe da VRAM que a sonda testa e de qualquer medida do relatório. */

static const short s_seno[65] = { 0,    101,  201,  301,  401,  501,  601,  700,  799,  897,  995,  1092, 1189, 1285, 1380, 1474, 1567,
                                  1660, 1751, 1842, 1931, 2019, 2106, 2191, 2276, 2359, 2440, 2520, 2598, 2675, 2751, 2824, 2896, 2967,
                                  3035, 3102, 3166, 3229, 3290, 3349, 3406, 3461, 3513, 3564, 3612, 3659, 3703, 3745, 3784, 3822, 3857,
                                  3889, 3920, 3948, 3973, 3996, 4017, 4036, 4052, 4065, 4076, 4085, 4091, 4095, 4096 };

/* seno de a (256 = uma volta), em 1/4096 */
static int Seno(int a)
{
    a &= 255;
    if (a < 64) return s_seno[a];
    if (a < 128) return s_seno[128 - a];
    if (a < 192) return -s_seno[a - 128];
    return -s_seno[256 - a];
}
static int Cosseno(int a) { return Seno(a + 64); }

/* um bloco: o centro e as meias medidas (em 1/16 de unidade), a cor e a parte do corpo (que diz como ele se mexe) */
typedef struct {
    short cx, cy, cz, hx, hy, hz;
    unsigned char r, g, b, parte;
} Bloco;

/* as partes: as pernas e os sapatos só acompanham o pulo; o peito cresce ao respirar; o resto sobe com o peito; os braços
 * giram no ombro (o antebraço direito no cotovelo); a cabeça e os olhos giram no pescoço; os olhos piscam */
enum { P_PERNA, P_PEITO, P_BRACO_E, P_BRACO_D, P_ANTEBRACO_D, P_OLHO, P_CABECA };
#define PELE 250, 205, 170

static const Bloco s_crianca[] = {
    { -48, 110, 0, 26, 82, 30, 60, 90, 170, 0 },    /* perna esquerda (calça azul), de 28 a 192: o tênis fica embaixo */
    { 48, 110, 0, 26, 82, 30, 60, 90, 170, 0 },     /* perna direita */
    { -48, 14, -8, 30, 14, 40, 190, 55, 50, 0 },    /* sapatos: um bloco por pé, mais largo e comprido que a perna */
    { 48, 14, -8, 30, 14, 40, 190, 55, 50, 0 },
    { 0, 288, 0, 80, 96, 48, 240, 140, 60, P_PEITO }, /* tronco (camiseta laranja): respira */
    { 0, 472, 0, 72, 72, 72, PELE, P_CABECA },        /* cabeça */
    { 0, 552, 0, 78, 20, 78, 110, 70, 40, P_CABECA }, /* cabelo */
    { -79, 474, 4, 7, 17, 11, 235, 180, 145, P_CABECA }, /* orelhas, nos lados da cabeça, um tom mais escuro que a pele */
    { 79, 474, 4, 7, 17, 11, 235, 180, 145, P_CABECA },
    { -26, 482, -74, 10, 12, 4, 40, 40, 60, P_OLHO },   /* olhos */
    { 26, 482, -74, 10, 12, 4, 40, 40, 60, P_OLHO },
    { 0, 446, -74, 20, 4, 4, 200, 90, 90, P_CABECA },   /* sorriso */
    { -104, 288, 0, 22, 88, 22, PELE, P_BRACO_E },      /* braço esquerdo, para baixo, do ombro (376) até a mão (200) */
    { 104, 332, 0, 22, 44, 22, PELE, P_BRACO_D },       /* braço direito, igual, em duas peças: do ombro ao cotovelo (288) */
    { 104, 244, 0, 22, 44, 22, PELE, P_ANTEBRACO_D },   /* e do cotovelo até a mão */
};

typedef struct {
    int z;
    short x[4], y[4];
    unsigned char r, g, b;
} Face;

/* gira (x, y, z) em torno da origem, ângulos em 1/256 de volta: primeiro em x (p > 0: o que aponta para baixo vai para a
 * frente; a cara olha para cima), depois em z (r > 0: o que aponta para baixo vai para a direita da tela), depois em y (g) */
static void Girar(int *x, int *y, int *z, int p, int r, int g)
{
    int cp = Cosseno(p), sp = Seno(p), cr = Cosseno(r), sr = Seno(r), cg = Cosseno(g), sg = Seno(g);
    int y1 = (*y * cp - *z * sp) / 4096, z1 = (*y * sp + *z * cp) / 4096;
    int x2 = (*x * cr - y1 * sr) / 4096, y2 = (*x * sr + y1 * cr) / 4096;
    *x = (x2 * cg + z1 * sg) / 4096;
    *z = (-x2 * sg + z1 * cg) / 4096;
    *y = y2;
}

/* de 0 a 4096 ao longo de dur quadros, começando e terminando devagar: (1 - cos) / 2 */
static int Suave(int t, int dur)
{
    if (t <= 0) return 0;
    if (t >= dur) return 4096;
    return (4096 - Cosseno(t * 128 / dur)) / 2;
}

/* a pose do quadro, em 1/256 de volta (e o pulo em 1/16 de unidade) */
typedef struct {
    int pulo, braco_e, bd_p, bd_r, ab_p, ab_r, cab_g, cab_p, cab_r;
} Pose;

/* A rotina, num ciclo de 17 s (1020 quadros):
 * - 0 a 9 s, parada: respira, pisca e vira a cabeça devagar para olhar um lado, depois o outro;
 * - 9 a 11 s, dois pulinhos: abaixa, pula com os braços abertos para cima, cai dobrando um pouco;
 * - 12 a 17 s, pensando: leva a mão direita ao queixo, inclina a cabeça e olha para cima de lado, balança a cabeça de
 *   leve ("hum..."), e volta à pose de pé. */
static void Crianca_Pose(uint32_t quadro, Pose *o)
{
    enum { ANG = 20, VIRA = 60 };
    static const short marcas[] = { 0, 60, 120, 210, 270, 300, 360, 450, 510, 540 };
    static const signed char alvo[] = { 0, 0, -ANG, -ANG, 0, 0, ANG, ANG, 0, 0 };
    int t = (int)(quadro % 1020u);
    *o = (Pose){ 0, 0, 0, 0, 0, 0, 0, 0, 0 };
    if (t < 540) { /* parada, olhando os lados */
        for (int i = 0; i < 9; i++) {
            if (t < marcas[i + 1]) {
                o->cab_g = alvo[i] + (alvo[i + 1] - alvo[i]) * Suave(t - marcas[i], VIRA) / 4096;
                break;
            }
        }
    } else if (t < 660) { /* dois pulinhos de 1 s */
        int u = (t - 540) % 60, ar = 0;
        if (u < 12) o->pulo = -10 * Seno(u * 64 / 12) / 4096;                 /* abaixa para tomar impulso */
        else if (u < 48) { ar = Seno((u - 12) * 128 / 36); o->pulo = 72 * ar / 4096; } /* no ar */
        else o->pulo = -10 * Seno((u - 48) * 128 / 12) / 4096;                 /* cai dobrando e levanta */
        o->braco_e = -60 * ar / 4096; /* os braços abrem para cima no ar */
        o->bd_r = o->ab_r = 60 * ar / 4096;
    } else if (t >= 720) { /* pensando */
        int e = t < 960 ? Suave(t - 720, 60) : 4096 - Suave(t - 960, 60);
        o->bd_p = 40 * e / 4096;   /* o braço vai para a frente e para dentro (o cotovelo sobe) */
        o->bd_r = -18 * e / 4096;
        o->ab_p = 125 * e / 4096;  /* o antebraço sobe até a mão ficar no queixo */
        o->ab_r = 29 * e / 4096;
        o->cab_g = -10 * e / 4096; /* a cabeça olha para cima, de lado, um pouco inclinada */
        o->cab_p = 6 * e / 4096;
        o->cab_r = -5 * e / 4096;
        if (t >= 780 && t < 960) o->cab_p += 3 * Seno((t - 780) * 4) / 4096; /* "hum...": balança de leve */
    }
}

static void Crianca(int cx, int cy, int escala, uint32_t quadro)
{
    /* o corpo de frente (os dois olhos do mesmo tamanho); a respiração: um ciclo a cada ~2,1 s; a piscada a cada 2,5 s; o
     * resto vem da rotina (Crianca_Pose) */
    Pose ps;
    Crianca_Pose(quadro, &ps);
    const int ct = Cosseno(-8), st = Seno(-8); /* a câmera um pouco de cima */
    int resp = Seno((int)(quadro * 2u)) ; /* -4096..4096 */
    static Face f[sizeof s_crianca / sizeof s_crianca[0] * 3];
    int nf = 0;
    static const signed char nrm[6][3] = { { 0, 1, 0 }, { 0, -1, 0 }, { 0, 0, -1 }, { 0, 0, 1 }, { -1, 0, 0 }, { 1, 0, 0 } };
    static const signed char vtx[6][4][3] = { { { -1, 1, -1 }, { 1, 1, -1 }, { -1, 1, 1 }, { 1, 1, 1 } },
                                              { { -1, -1, 1 }, { 1, -1, 1 }, { -1, -1, -1 }, { 1, -1, -1 } },
                                              { { -1, 1, -1 }, { 1, 1, -1 }, { -1, -1, -1 }, { 1, -1, -1 } },
                                              { { 1, 1, 1 }, { -1, 1, 1 }, { 1, -1, 1 }, { -1, -1, 1 } },
                                              { { -1, 1, 1 }, { -1, 1, -1 }, { -1, -1, 1 }, { -1, -1, -1 } },
                                              { { 1, 1, -1 }, { 1, 1, 1 }, { 1, -1, -1 }, { 1, -1, 1 } } };
    for (unsigned k = 0; k < sizeof s_crianca / sizeof s_crianca[0]; k++) {
        const Bloco *b = &s_crianca[k];
        int hx = b->hx, hy = b->hy, hz = b->hz, py = b->cy;
        /* a junta da peça (o pivô), para onde ela vai (o destino) e os giros */
        int jx = 0, jy = 0, jz = 0, gp = 0, gr = 0, gg = 0, sobe = ps.pulo;
        if (b->parte == P_PEITO) { /* o peito: uns 8% mais alto e 12% mais fundo ao inspirar */
            hy += hy * resp / 4096 / 12;
            hz += hz * resp / 4096 / 8;
            py += b->hy * resp / 4096 / 12;
        } else if (b->parte != P_PERNA) {
            sobe += 2 * (96 * resp / 4096 / 12); /* o que fica acima do peito sobe com ele */
        }
        if (b->parte == P_OLHO && (quadro % 150u) < 6u) hy = 2; /* a piscada: o olho vira um risco por 6 quadros */
        int dx, dy, dz;
        switch (b->parte) {
        case P_BRACO_E: jx = -104; jy = 376; gr = ps.braco_e; break;
        case P_BRACO_D: jx = 104; jy = 376; gp = ps.bd_p; gr = ps.bd_r; break;
        case P_ANTEBRACO_D: jx = 104; jy = 288; gp = ps.ab_p; gr = ps.ab_r; break;
        case P_OLHO:
        case P_CABECA: jy = 400; gp = ps.cab_p; gr = ps.cab_r; gg = ps.cab_g; break;
        default: break;
        }
        dx = jx; dy = jy; dz = jz;
        if (b->parte == P_ANTEBRACO_D) { /* o cotovelo vai junto com o braço */
            int ex = 0, ey = -88, ez = 0;
            Girar(&ex, &ey, &ez, ps.bd_p, ps.bd_r, 0);
            dx = 104 + ex; dy = 376 + ey; dz = ez;
        }
        dy += sobe;
        for (int fc = 0; fc < 6; fc++) {
            /* a normal girada (em 1/4096): os giros da peça, depois a câmera de cima (em torno do x) */
            int nx = nrm[fc][0], ny = nrm[fc][1], nz = nrm[fc][2];
            int n1x = nx * 4096, n1y = ny * 4096, n1z = nz * 4096;
            Girar(&n1x, &n1y, &n1z, gp, gr, gg);
            int n2y = (n1y * ct - n1z * st) / 4096, n2z = (n1y * st + n1z * ct) / 4096;
            /* o centro da face, girado do mesmo jeito */
            int x1 = b->cx + nx * hx - jx, y1 = py + ny * hy - jy, z1 = b->cz + nz * hz - jz;
            Girar(&x1, &y1, &z1, gp, gr, gg);
            x1 += dx; y1 += dy - 300; z1 += dz;
            int y2 = (y1 * ct - z1 * st) / 4096, z2 = (y1 * st + z1 * ct) / 4096;
            /* visível se a normal aponta para a câmera (em z = -1600): o produto com o vetor da câmera até a face < 0 */
            if (n1x / 64 * x1 + n2y / 64 * y2 + n2z / 64 * (z2 + 1600) >= 0) continue;
            /* a luz usa a normal sem o giro da cabeça para os lados: o rosto não escurece quando ela olha para o lado */
            int rnx = nx * 4096, lny = ny * 4096, lnz = nz * 4096;
            Girar(&rnx, &lny, &lnz, gp, gr, 0);
            int rny = (lny * ct - lnz * st) / 4096, fnz = (lny * st + lnz * ct) / 4096;
            Face *o = &f[nf];
            int zsoma = 0;
            for (int v = 0; v < 4; v++) {
                int xa = b->cx + vtx[fc][v][0] * hx - jx, vy = py + vtx[fc][v][1] * hy - jy, za = b->cz + vtx[fc][v][2] * hz - jz;
                Girar(&xa, &vy, &za, gp, gr, gg);
                xa += dx; vy += dy - 300; za += dz;
                int yb = (vy * ct - za * st) / 4096, zb = (vy * st + za * ct) / 4096;
                int d = zb + 1600;
                if (d < 200) d = 200;
                o->x[v] = (short)(cx + xa * escala / d);
                o->y[v] = (short)(cy - yb * escala / d);
                zsoma += zb;
            }
            o->z = zsoma;
            /* os olhos e a boca colados na cara: sempre na frente dela (com a cabeça virada, a média da profundidade do olho
             * do lado de lá passava a da cara, e o olho sumia) */
            if (b->parte >= P_OLHO && b->cz <= -70) o->z -= 4 * 200;
            /* a luz: de cima, da esquerda e da frente (em 1/4096); 40% de ambiente */
            int luz = (rnx * -1500 + rny * 3000 + fnz * -2400) / 4096;
            if (luz < 0) luz = 0;
            int l = 1600 + luz * 2496 / 4096; /* 0,4 a 1,0 */
            o->r = (unsigned char)(b->r * l / 4096);
            o->g = (unsigned char)(b->g * l / 4096);
            o->b = (unsigned char)(b->b * l / 4096);
            nf++;
        }
    }
    /* do mais perto para o mais longe na lista (o addPrim põe na frente: o último posto é o primeiro desenhado) */
    for (int i = 1; i < nf; i++) {
        Face t = f[i];
        int j = i - 1;
        while (j >= 0 && f[j].z > t.z) {
            f[j + 1] = f[j];
            j--;
        }
        f[j + 1] = t;
    }
    for (int i = 0; i < nf; i++) {
        if (!Cabe(sizeof(POLY_F4))) return;
        POLY_F4 *q = (POLY_F4 *)s_pri;
        setPolyF4(q);
        setXY4(q, f[i].x[0], f[i].y[0], f[i].x[1], f[i].y[1], f[i].x[2], f[i].y[2], f[i].x[3], f[i].y[3]);
        setRGB0(q, f[i].r, f[i].g, f[i].b);
        addPrim(&s_ot[s_buf][3], q);
        s_pri += sizeof(POLY_F4);
    }
}

/* ------------------------------------------------------------------ o bipe (BC15)
 * Um bipe curto ao começar a análise: uma onda quadrada num bloco de ADPCM do próprio SPU (filtro 0, deslocamento 1, os
 * nibbles +7 e -7: 28 amostras por bloco, metade em cima e metade embaixo), que se repete (flags 7: começo e fim do laço).
 * Fica na RAM do SPU em 0x1010 (depois dos 4 KB do começo) e toca na voz 23. A sonda do som (DT-471, sondas_ps1.c) testa a
 * memória do SPU de 0x1040 em diante, sem tocar neste bloco, e usa ele mesmo para o tom da esquerda e da direita (voz 22). */

#define BIPE_ADDR 0x1010
#define BIPE_VOZ 23
static int s_bipe_quadros;

static void Bipe_Iniciar(void)
{
    SpuInit();
    static uint8_t bloco[16] __attribute__((aligned(4)));
    bloco[0] = 0x01; /* filtro 0, deslocamento 1: amostra = nibble << 11 */
    bloco[1] = 0x07; /* começo do laço, fim do laço, repetir */
    for (int i = 0; i < 14; i++) bloco[2 + i] = i < 7 ? 0x77 : 0x99; /* 14 amostras +7, 14 amostras -7 */
    SpuSetTransferStartAddr(BIPE_ADDR);
    SpuWrite((const uint32_t *)bloco, sizeof bloco);
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
}

static void Bipe(int quadros)
{
    SpuSetVoiceStartAddr(BIPE_VOZ, BIPE_ADDR);
    SpuSetVoiceVolume(BIPE_VOZ, 0x1400, 0x1400);
    SpuSetVoicePitch(BIPE_VOZ, 0x0800); /* 22.050 amostras por segundo: o período de 28 dá ~790 Hz */
    SpuSetVoiceADSR(BIPE_VOZ, 0, 0, 0, 8, 15);
    SpuSetKey(1, 1u << BIPE_VOZ);
    s_bipe_quadros = quadros;
}

static void Bipe_Quadro(void)
{
    if (s_bipe_quadros > 0 && --s_bipe_quadros == 0) SpuSetKey(0, 1u << BIPE_VOZ);
}

/* ------------------------------------------------------------------ o controle */

static uint8_t s_pad[2][34];

static uint32_t Botoes(void)
{
    if (s_pad[0][0] != 0) return 0;
    return (uint32_t)(~((uint32_t)s_pad[0][2] | ((uint32_t)s_pad[0][3] << 8)) & 0xFFFFu);
}

/* ------------------------------------------------------------------ a fila */

enum { T_MENU, T_ESCOLHER, T_FILA, T_PLACA, T_SERIE, T_RESULTADO, T_FIM, T_FERRAMENTAS };

/* ------------------------------------------------------------------ o menu Ferramentas (BC25)
 * Os programas que estão no disco da bancada (o FERRAM.TXT, montado por tools/bancada/ferramentas_ps1.py a partir das
 * ferramentas do usuário): o disco de serviço do controle analógico da Sony, o psxtest, o RetroRegen sem modificar...
 * Abrir um deles troca a bancada por ele (o LoadExec da BIOS carrega o programa por cima): para voltar, reinicie o
 * console. Antes, a bancada para o desenho, o leitor e o controle, desliga as interrupções dela (StopCallback, como o
 * SDK pede antes de abrir outro programa) e devolve o leitor à BIOS (_96_init). */
#define FERR_MAX 12
static char s_ferr_txt[4096];
static char *s_ferr_arq[FERR_MAX], *s_ferr_nome[FERR_MAX], *s_ferr_desc[FERR_MAX];
static int s_ferr_n, s_ferr_lido, s_ferr_conf;

static void Ferramentas_Carregar(void)
{
    s_ferr_n = 0;
    s_ferr_lido = 1;
    if (!Ferramentas_Ler(s_ferr_txt, sizeof s_ferr_txt)) return;
    char *p = s_ferr_txt;
    while (*p && s_ferr_n < FERR_MAX) {
        char *fim = p;
        while (*fim && *fim != '\n') fim++;
        char prox = *fim;
        *fim = 0;
        char *a = p, *b = strchr(a, '|'), *c = b ? strchr(b + 1, '|') : NULL;
        if (b && c && b - a > 0 && b - a <= 12) {
            *b = 0;
            *c = 0;
            s_ferr_arq[s_ferr_n] = a;
            s_ferr_nome[s_ferr_n] = b + 1;
            s_ferr_desc[s_ferr_n] = c + 1;
            s_ferr_n++;
        }
        p = prox ? fim + 1 : fim;
    }
}

static void Ferramenta_Abrir(const char *arquivo)
{
    char caminho[32];
    snprintf(caminho, sizeof caminho, "cdrom:\\%s;1", arquivo);
    Bancada_Log("PS1ENGINE:BANCADA FERRAMENTA abrindo %s (a bancada sai: para voltar, reinicie o console)", caminho);
    DrawSync(0);
    CdControlB(CdlPause, 0, 0);
    StopPAD();
    StopCallback();
    EnterCriticalSection();
    _96_init(); /* o leitor de volta ao driver da BIOS, que o LoadExec usa */
    ExitCriticalSection();
    /* LoadExec da BIOS (A(51h)): o arquivo, a base da pilha (a mesma do SYSTEM.CNF da bancada) e o deslocamento. O SDK
     * declara os dois últimos como argc/argv, mas a BIOS os recebe nos mesmos registradores (a1, a2) */
    LoadExec(caminho, (int)0x801FFFF0, (const char **)0);
    /* só chega aqui se o LoadExec falhar (o arquivo não abriu): a bancada não volta sozinha */
    for (;;) {
    }
}
static int s_tela = T_MENU, s_cursor, s_escolha[SONDAS], s_aba, s_salvou, s_ct_mouse;
static char s_resumo[200];
static uint32_t s_sonda_t0;

static void Fila_Montar(int modo)
{
    memset(&g_F, 0, sizeof g_F);
    g_F.modo = modo;
    g_F.atual = -1;
    for (int s = 0; s < SONDAS; s++) {
        if (s == SONDA_DERIVA) { /* BC29: só no "Geral + deriva" (no gate, também no Geral, com a espera de 20 s) */
#ifdef BANCADA_TESTE
            int com_deriva = modo == MODO_DERIVA || modo == MODO_GERAL;
#else
            int com_deriva = modo == MODO_DERIVA;
#endif
            if (com_deriva) {
                g_F.estado[s] = SONDA_NA_FILA;
                g_F.ms_estimado[s] = Estimado(s, MODO_GERAL);
            }
            continue;
        }
        if (modo == MODO_ESCOLHER && !s_escolha[s]) continue;
        if (modo == MODO_RAPIDO && !NoRapido(s)) {
            g_F.estado[s] = SONDA_FORA_DO_MODO;
            continue;
        }
        g_F.estado[s] = Disponivel(s) ? SONDA_NA_FILA : SONDA_NAO_DISPONIVEL;
        g_F.ms_estimado[s] = Disponivel(s) ? Estimado(s, modo == MODO_RAPIDO ? MODO_RAPIDO : MODO_GERAL) : 0;
    }
    Sondas_Reiniciar();
    s_ct_mouse = 0;
    char placa[16], serie[16];
    int familia = g_M.familia;
    memcpy(placa, g_M.placa, sizeof placa);
    memcpy(serie, g_M.serie, sizeof serie);
    memset(&g_M, 0, sizeof g_M);
    g_M.familia = familia;
    g_M.familia_provavel = -1;
    memcpy(g_M.placa, placa, sizeof placa);
    memcpy(g_M.serie, serie, sizeof serie);
    Bancada_Log("PS1ENGINE:BANCADA FILA modo=%s", Modo_Nome(modo));
}

static int Fila_Passo(uint32_t novos)
{
    FilaPs1 *f = &g_F;
    /* BC30: quando o teste dos botões pede o SELECT, ele não cancela a fila */
    if ((novos & BT_SELECT) && !(f->atual == SONDA_CONTROLE && Sonda_ControleQuerSelect())) {
        for (int s = 0; s < SONDAS; s++)
            if (f->estado[s] == SONDA_NA_FILA || f->estado[s] == SONDA_RODANDO) f->estado[s] = SONDA_CANCELADA;
        f->cancelada = 1;
        f->atual = -1;
        Bancada_Log("PS1ENGINE:BANCADA CANCELADA pelo SELECT: o parcial sera salvo");
        return 1;
    }
    if (f->atual < 0) {
        for (int s = 0; s < SONDAS && f->atual < 0; s++)
            if (f->estado[s] == SONDA_NA_FILA) f->atual = s;
        if (f->atual < 0) return 1;
        f->estado[f->atual] = SONDA_RODANDO;
        s_sonda_t0 = Relogio_Agora();
        Sonda_Msg("%s...", Sonda_Nome(f->atual));
        Bancada_Log("PS1ENGINE:BANCADA SONDA %s comecou", Sonda_Nome(f->atual));
        return 0;
    }
    int com_pergunta = f->atual == SONDA_CONTROLE || f->atual == SONDA_LEITOR || f->atual == SONDA_VIDEO || f->atual == SONDA_SPU ||
                       f->atual == SONDA_CDA || f->atual == SONDA_TAMPA;
    if ((novos & BT_CIRCULO) && !com_pergunta) {
        f->estado[f->atual] = SONDA_PULADA;
        f->atual = -1;
        return 0;
    }
    int modo = f->modo == MODO_RAPIDO ? MODO_RAPIDO : MODO_GERAL, fim = 1;
    switch (f->atual) {
    case SONDA_IDENT: Sonda_Ident(); break;
    case SONDA_CONTROLE:
        /* BC25c: no Geral, depois do controle da porta 1, o mouse da porta 2 (se estiver ligado) */
        if (!s_ct_mouse) {
            fim = Sonda_Controle(modo, novos, s_pad[0]);
            if (fim && modo == MODO_GERAL) {
                s_ct_mouse = 1;
                fim = 0;
            }
        } else {
            fim = Sonda_Mouse(s_pad[1]);
            if (fim) s_ct_mouse = 0;
        }
        break;
    case SONDA_CARTAO: fim = Sonda_Cartao(modo); break;
    case SONDA_RAM: fim = Sonda_Ram(modo); break;
    case SONDA_SCRATCH: fim = Sonda_Scratch(modo); break;
    case SONDA_VRAM: fim = Sonda_Vram(modo); break;
    case SONDA_LEITOR: fim = Sonda_Leitor(modo, novos); break;
    case SONDA_RELOGIO: fim = Sonda_Relogio(modo); break;
    case SONDA_VIDEO: fim = Sonda_Video(novos); break;
    case SONDA_SPU: fim = Sonda_Spu(modo, novos); break;
    case SONDA_CDA: fim = Sonda_CdAudio(modo, novos); break;
    case SONDA_TAMPA: fim = Sonda_Tampa(novos); break;
    case SONDA_DERIVA: fim = Sonda_Deriva(); break;
    default: break;
    }
    if (fim) {
        f->ms_medido[f->atual] = Relogio_Us(Relogio_Agora() - s_sonda_t0) / 1000u;
        f->estado[f->atual] = SONDA_FEITA;
        f->atual = -1;
    }
    return 0;
}

static void Desenhar_Video(void)
{
    if (g_VideoTela == 1) {
        static const uint8_t cor[8][3] = { { 255, 255, 255 }, { 255, 255, 0 }, { 0, 255, 255 }, { 0, 255, 0 }, { 255, 0, 255 }, { 255, 0, 0 }, { 0, 0, 255 }, { 0, 0, 0 } };
        for (int i = 0; i < 8; i++) Caixa(i * 40, 0, 40, 170, cor[i][0], cor[i][1], cor[i][2], 4);
    } else if (g_VideoTela == 2) {
        Caixa(0, 0, 320, 170, 0, 0, 0, 5);
        for (int x = 0; x <= 320; x += 16) Caixa(x == 320 ? 319 : x, 0, 1, 170, 255, 255, 255, 4);
        for (int y = 0; y <= 168; y += 16) Caixa(0, y, 320, 1, 255, 255, 255, 4);
    } else if (g_VideoTela == 3) {
        /* BC13, o PLUGE: preto de fundo e 4 faixas só um pouco acima do preto (8, 16, 24 e 32 de 255), e uma escada de
         * cinzas em baixo (o brilho e o contraste da TV) */
        Caixa(0, 0, 320, 170, 0, 0, 0, 5);
        for (int i = 0; i < 4; i++) Caixa(40 + i * 64, 20, 40, 90, (uint8_t)(8 + i * 8), (uint8_t)(8 + i * 8), (uint8_t)(8 + i * 8), 4);
        for (int i = 0; i < 16; i++) Caixa(i * 20, 130, 20, 36, (uint8_t)(i * 17), (uint8_t)(i * 17), (uint8_t)(i * 17), 4);
    } else if (g_VideoTela == 4) {
        /* BC13, a borda: uma moldura branca de 2 pixels na beira da tela inteira (320 x 240) e marcas a cada 16 pixels */
        Caixa(0, 0, 320, 240, 0, 0, 0, 5);
        Caixa(0, 0, 320, 2, 255, 255, 255, 4);
        Caixa(0, 238, 320, 2, 255, 255, 255, 4);
        Caixa(0, 0, 2, 240, 255, 255, 255, 4);
        Caixa(318, 0, 2, 240, 255, 255, 255, 4);
        for (int x = 16; x < 320; x += 16) Caixa(x, 2, 1, 6, 200, 200, 200, 4);
        for (int y = 16; y < 240; y += 16) Caixa(2, y, 6, 1, 200, 200, 200, 4);
    } else {
        /* BC13, a nitidez: listras de 1 pixel (branco e preto alternados) à esquerda e de 2 pixels à direita */
        Caixa(0, 0, 320, 170, 0, 0, 0, 5);
        for (int x = 0; x < 160; x += 2) Caixa(x, 10, 1, 150, 255, 255, 255, 4);
        for (int x = 164; x < 320; x += 4) Caixa(x, 10, 2, 150, 255, 255, 255, 4);
    }
    Caixa(0, 172, 320, 68, 14, 20, 38, 6);
    EscreverCor(10, 176, COR_DESTAQUE, "%s", Sonda_Mensagem()); /* 2 linhas até 206: dentro da área que a TV mostra */
}

static void Desenhar_Fila(void)
{
    if (g_VideoTela) {
        Desenhar_Video();
        return;
    }
    /* BC15: o tempo que falta (as estimativas de cada sonda menos o que a rodando já gastou) e a barra pelo tempo */
    uint32_t rest = 0, gasto = 0;
    int feitas = 0, total = 0;
    for (int s = 0; s < SONDAS; s++) {
        int e = g_F.estado[s];
        if (e == SONDA_FORA || e == SONDA_FORA_DO_MODO || e == SONDA_NAO_DISPONIVEL) continue;
        total++;
        if (e == SONDA_NA_FILA) rest += g_F.ms_estimado[s];
        else if (e == SONDA_RODANDO) {
            uint32_t ja = Relogio_Us(Relogio_Agora() - s_sonda_t0) / 1000u;
            gasto += ja;
            if (g_F.ms_estimado[s] > ja) rest += g_F.ms_estimado[s] - ja;
        } else {
            gasto += g_F.ms_medido[s];
            feitas++;
        }
    }
    Cabecalho("Diagnóstico em andamento");
    CabecalhoDireita(COR_DESTAQUE, Modo_Nome(g_F.modo));
    uint32_t s_rest = rest / 1000u;
    EscreverCor(10, TOPO, COR_SUAVE, "Faltam cerca de %u min %02u s   (%d de %d)", (unsigned)(s_rest / 60u), (unsigned)(s_rest % 60u), feitas, total);
    int mil = gasto + rest ? (int)((uint64_t)gasto * 1000u / (gasto + rest)) : 0;
    Caixa(10, TOPO + 17, 300, 8, 40, 54, 84, 6);
    Caixa(11, TOPO + 18, 298 * mil / 1000, 6, 70, 190, 110, 5);
    int y = TOPO + 29;
    /* BC25c: com 12 sondas a lista não cabe inteira acima do rodapé: mostra 9 linhas, rolando com a sonda que roda */
    int vis[SONDAS], nv = 0, atual_i = 0;
    for (int s = 0; s < SONDAS; s++) {
        int e = g_F.estado[s];
        /* as fora do modo e as que esta versão ainda não tem (GTE) não entram na lista: o relatório diz quais são */
        if (e == SONDA_FORA || e == SONDA_FORA_DO_MODO || e == SONDA_NAO_DISPONIVEL) continue;
        if (e == SONDA_RODANDO) atual_i = nv;
        vis[nv++] = s;
    }
    enum { FILA_LINHAS = 9 };
    int ini = atual_i - FILA_LINHAS / 2;
    if (ini > nv - FILA_LINHAS) ini = nv - FILA_LINHAS;
    if (ini < 0) ini = 0;
    for (int k = ini; k < nv && k < ini + FILA_LINHAS; k++) {
        int s = vis[k], e = g_F.estado[s];
        if (e == SONDA_RODANDO) Caixa(6, y, 208, 14, 40, 66, 112, 6);
        /* o quadradinho do estado: verde feita, âmbar rodando, cinza na fila ou pulada */
        Caixa(12, y + 4, 7, 7, e == SONDA_FEITA ? 70 : (e == SONDA_RODANDO ? 240 : 70), e == SONDA_FEITA ? 190 : (e == SONDA_RODANDO ? 180 : 84),
              e == SONDA_FEITA ? 110 : (e == SONDA_RODANDO ? 60 : 110), 5);
        if (e == SONDA_RODANDO) EscreverCor(24, y - 1, COR_DESTAQUE, "%s", Sonda_Nome(s));
        else if (e == SONDA_FEITA) EscreverCor(24, y - 1, COR_TEXTO, "%s", Sonda_Nome(s));
        else EscreverCor(24, y - 1, COR_SUAVE, "%s", Sonda_Nome(s));
        y += 14;
    }
    /* a criancinha no canto: viva enquanto a fila anda */
    Crianca(268, 140, 230, s_quadro);
    const char *msg = Sonda_Mensagem();
    if (msg[0]) {
        int nl = 1;
        for (int i = 0; msg[i]; i++)
            if (msg[i] == '\n') nl++;
        /* a caixa da mensagem fica logo acima do rodapé (por cima da lista, se for preciso: a pergunta tem prioridade) */
        int my = RODAPE - 3 - nl * g_BFonteLinha - 4;
        Caixa(4, my, 312, nl * g_BFonteLinha + 4, 52, 44, 20, 6);
        Caixa(4, my, 3, nl * g_BFonteLinha + 4, 240, 180, 60, 5);
        EscreverCor(12, my + 1, COR_DESTAQUE, "%s", msg);
    }
    Rodape("CÍRCULO: pula a sonda   SELECT: cancela e salva");
}

/* ------------------------------------------------------------------ a placa e a série */

static const char *const s_placas[] = { "PU-18", "PU-22", "PU-23", "PM-41", "Não sei" };
static char s_dig[12];
static int s_dig_pos;

static int Digitar(uint32_t novos)
{
    static const char letras[] = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    int n = (int)sizeof letras - 1;
    /* a posição vazia fica vazia até cima/baixo escreverem uma letra: sem digitar, a série sai "não informada", e não "0"
     * (achado M13, 13/11) */
    const char *ac = s_dig[s_dig_pos] ? strchr(letras, s_dig[s_dig_pos]) : NULL;
    int i = ac ? (int)(ac - letras) : -1;
    if (novos & BT_CIMA) s_dig[s_dig_pos] = letras[(i + 1) % n];
    if (novos & BT_BAIXO) s_dig[s_dig_pos] = letras[i < 0 ? n - 1 : (i + n - 1) % n];
    if ((novos & BT_DIREITA) && s_dig_pos < 10 && s_dig[s_dig_pos]) s_dig_pos++;
    if ((novos & BT_ESQUERDA) && s_dig_pos > 0) s_dig_pos--;
    if (novos & BT_TRIANGULO) {
        s_dig[s_dig_pos] = 0;
        if (s_dig_pos > 0) s_dig_pos--;
    }
    return (novos & BT_X) != 0;
}

/* ------------------------------------------------------------------ o roteiro do gate */

#ifdef BANCADA_TESTE
static int s_roteiro;
static uint32_t s_rq;
static int s_apagou;
static uint32_t Roteiro(void)
{
    s_rq++;
    switch (s_tela) {
    case T_MENU:
        if (s_roteiro == 0) return BT_X;
        /* o caso positivo do C2 (o baixo 10 da revisão final): antes da 3ª sessão o "técnico" apaga a mais antiga (a 0001);
         * a 3ª tem de sair 0003, e não regravar a 0002 */
        if (s_roteiro == 2 && !s_apagou) {
            s_apagou = 1;
            Bancada_Log("PS1ENGINE:BANCADA ROTEIRO apagou a sessao 0001 do cartao (como o tecnico): %s", Cartao_Apagar("BABANCADA-0001") ? "ok" : "falhou");
        }
        if (s_roteiro == 1 || s_roteiro == 2) return s_cursor != MODO_GERAL ? BT_BAIXO : BT_X;
        if (s_roteiro == 3) {
            /* BC25: depois das sessões, o menu Ferramentas abre o programa de prova (o último da lista) pelo LoadExec */
            Bancada_Log("PS1ENGINE:BANCADA FIM roteiro do gate completo (as sessoes); agora o menu Ferramentas");
            s_roteiro = 4;
            return BT_TRIANGULO;
        }
        return 0;
    case T_FERRAMENTAS:
        if (!s_ferr_n) return 0;
        if (s_cursor != s_ferr_n - 1) return BT_BAIXO;
        return (s_rq % 20 == 0) ? BT_X : 0; /* X escolhe e, na volta seguinte, X abre */
    case T_FILA:
        if (s_roteiro == 2 && g_F.atual == SONDA_RAM && g_M.ram_kb_testados >= 256) return BT_SELECT;
        return 0;
    case T_PLACA: return BT_X;
    case T_SERIE:
        if (!s_dig[0]) memcpy(s_dig, "0000001", 8);
        return BT_X;
    case T_RESULTADO:
        if (s_rq % 30 == 0) {
            s_roteiro++;
            return BT_START;
        }
        return 0;
    case T_FIM: /* BC15: a tela final; o X volta ao menu (a próxima sessão do roteiro) */
        if (s_rq % 30 == 0) {
            s_roteiro++;
            return BT_X;
        }
        return 0;
    }
    return 0;
}
#endif

/* ------------------------------------------------------------------ main */

int main(void)
{
    Relogio_Iniciar();
    Video_Iniciar();
    Fonte_Iniciar(); /* BC15: a PT Sans na faixa das fontes da VRAM */
    Bipe_Iniciar();  /* BC15: o bipe na RAM do SPU (a SPU não é medida pela bancada do PS1) */
    InitPAD(s_pad[0], 34, s_pad[1], 34);
    Vibra_Iniciar(s_pad[0]);
    StartPAD();
    ChangeClearPAD(0);
    CdInit();
    Cartao_Iniciar();
    memset(&g_M, 0, sizeof g_M);
    g_M.familia = -1;
    Bancada_Log("PS1ENGINE:BANCADA BOOT versao %s", BANCADA_PS1_VERSAO);
    char msg[300];
    int ok = Bancada_TesteLaudo(msg, sizeof msg);
    Bancada_Log("PS1ENGINE:BANCADA LAUDOTEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Teste_Crc(msg, sizeof msg);
    Bancada_Log("PS1ENGINE:BANCADA CRCTEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Teste_March(msg, sizeof msg);
    Bancada_Log("PS1ENGINE:BANCADA MARCHTEST %s %s", ok ? "OK" : "FAIL", msg);
    for (int s = 0; s < SONDAS; s++) s_escolha[s] = Disponivel(s);

    uint32_t antes = 0;
    for (;;) {
        Relogio_Agora();
        uint32_t botoes = Botoes();
#ifdef BANCADA_TESTE
        botoes = Roteiro();
        antes = 0;
#endif
        uint32_t novos = botoes & ~antes;
        antes = botoes;
        Quadro_Comecar();
        switch (s_tela) {
        case T_MENU: {
            Cabecalho("Bancada de diagnóstico do PS1");
            EscreverCor(10, TOPO, COR_SUAVE, "versão %s", BANCADA_PS1_VERSAO);
            static const char *const desc[MODOS] = { "memórias, cartão, controle e leitor", "tudo o que esta versão mede",
                                                     "o Geral e o leitor de novo, quente (+15 min)", "você marca as sondas" };
            int y = TOPO + 20;
            for (int i = 0; i < MODOS; i++) {
                int sel = i == s_cursor;
                if (sel) {
                    Caixa(6, y - 2, 204, 32, 40, 66, 112, 6);
                    Caixa(6, y - 2, 3, 32, 240, 180, 60, 5);
                }
                EscreverCor(16, y, sel ? 128 : 116, sel ? 98 : 120, sel ? 40 : 128, "%s", Modo_Nome(i));
                EscreverCor(16, y + 14, COR_SUAVE, "%s", desc[i]);
                y += 34;
            }
            /* o tempo estimado do modo escolhido: a soma das durações de cada sonda (as do Escolher, as marcadas) */
            uint32_t ms = 0;
            for (int s = 0; s < SONDAS; s++) {
                if (!Disponivel(s)) continue;
                if (s_cursor == MODO_RAPIDO && !NoRapido(s)) continue;
                if (s_cursor == MODO_ESCOLHER && !s_escolha[s]) continue;
                ms += Estimado(s, s_cursor == MODO_RAPIDO ? MODO_RAPIDO : MODO_GERAL);
            }
            if (s_cursor == MODO_DERIVA) ms += Estimado(SONDA_DERIVA, MODO_GERAL); /* BC29 */
            {
                char tm[32];
                snprintf(tm, sizeof tm, "cerca de %u min", (unsigned)((ms + 59999u) / 60000u));
                CabecalhoDireita(COR_DESTAQUE, tm);
            }
            Crianca(262, 138, 360, s_quadro);
            Rodape("Cima/baixo: escolhe   X: começa   TRIÂNGULO: ferramentas");
            if (novos & BT_TRIANGULO) { /* BC25: o menu Ferramentas */
                if (!s_ferr_lido) Ferramentas_Carregar();
                s_tela = T_FERRAMENTAS;
                s_cursor = 0;
                s_ferr_conf = 0;
                break;
            }
            if (novos & BT_BAIXO) s_cursor = (s_cursor + 1) % MODOS;
            if (novos & BT_CIMA) s_cursor = (s_cursor + MODOS - 1) % MODOS;
            if (novos & BT_X) {
                if (s_cursor == MODO_ESCOLHER) {
                    s_tela = T_ESCOLHER;
                    s_cursor = 0;
                } else {
                    Bipe(9); /* BC15: o bipe ao começar a análise (~0,15 s) */
                    Fila_Montar(s_cursor);
                    s_tela = T_FILA;
                }
            }
            break;
        }
        case T_ESCOLHER: {
            Cabecalho("Escolher as sondas");
            int y = TOPO;
            /* o leitor quente (BC29, a última) não entra no Escolher: só no modo "Geral + deriva" */
            for (int s = 0; s < SONDA_DERIVA; s++) {
                if (s == s_cursor) Caixa(6, y, 308, 13, 40, 66, 112, 6);
                Caixa(12, y + 3, 8, 8, 90, 104, 130, 5);
                if (s_escolha[s] && Disponivel(s)) Caixa(14, y + 5, 4, 4, 70, 190, 100, 4);
                EscreverCor(26, y, Disponivel(s) ? 116 : 70, Disponivel(s) ? 120 : 76, Disponivel(s) ? 128 : 90, "%s%s", Sonda_Nome(s),
                            Disponivel(s) ? "" : " (não disponível)");
                y += 13; /* 13 sondas: de TOPO (34) até 203, antes do RODAPE (206) */
            }
            Rodape("X marca   CÍRCULO desmarca   START começa");
            if (novos & BT_BAIXO) s_cursor = (s_cursor + 1) % SONDA_DERIVA;
            if (novos & BT_CIMA) s_cursor = (s_cursor + SONDA_DERIVA - 1) % SONDA_DERIVA;
            if (novos & BT_X) s_escolha[s_cursor] = Disponivel(s_cursor);
            if (novos & BT_CIRCULO) s_escolha[s_cursor] = 0;
            if (novos & BT_START) {
                s_escolha[SONDA_IDENT] = 1;
                Bipe(9); /* BC15: o bipe ao começar a análise */
                Fila_Montar(MODO_ESCOLHER);
                s_tela = T_FILA;
            }
            break;
        }
        case T_FILA:
            Desenhar_Fila();
            if (Fila_Passo(novos)) {
                s_cursor = g_M.familia_provavel == BANCADA_F_PSONE_PM41 ? 3 : 4;
                s_tela = T_PLACA;
            }
            break;
        case T_PLACA: {
            Cabecalho("Qual é a placa? (impressa nela)");
            int y = EscreverCor(10, TOPO, COR_SUAVE, "BIOS: %s", g_M.bios_ok ? g_M.bios : "não lida");
            if (g_M.ps2_modo_ps1) y = EscreverCor(10, y, COR_DESTAQUE, "É um PS2 em modo PS1!");
            y += 6;
            for (int i = 0; i < 5; i++) {
                int sel = i == s_cursor;
                if (sel) {
                    Caixa(6, y - 1, 200, 16, 40, 66, 112, 6);
                    Caixa(6, y - 1, 3, 16, 240, 180, 60, 5);
                }
                EscreverCor(16, y, sel ? 128 : 116, sel ? 98 : 120, sel ? 40 : 128, "%s", s_placas[i]);
                y += 18;
            }
            /* BC27: onde ler (o 1º relatório do console saiu sem a placa) */
            y = EscreverCor(10, y + 2, COR_SUAVE, "A placa vem impressa nela (só abrindo o console).");
            EscreverCor(10, y, COR_SUAVE, "PSone: PM-41. Os grandes: PU-18, PU-22 ou PU-23.");
            Rodape("Cima/baixo: escolhe   X: confirma");
            if (novos & BT_BAIXO) s_cursor = (s_cursor + 1) % 5;
            if (novos & BT_CIMA) s_cursor = (s_cursor + 4) % 5;
            if (novos & BT_X) {
                if (s_cursor < 4) {
                    snprintf(g_M.placa, sizeof g_M.placa, "%s", s_placas[s_cursor]);
                    g_M.familia = s_cursor == 3 ? BANCADA_F_PSONE_PM41 : BANCADA_F_PS1_FAT_PU18_PU22;
                } else {
                    g_M.placa[0] = 0;
                    if (g_M.familia < 0) g_M.familia = g_M.familia_provavel;
                }
                memset(s_dig, 0, sizeof s_dig);
                s_dig_pos = 0;
                s_tela = T_SERIE;
            }
            break;
        }
        case T_SERIE: {
            Cabecalho("Número de série (a etiqueta)");
            Caixa(10, TOPO + 14, 200, 26, 40, 54, 84, 6);
            Caixa(11, TOPO + 15, 198, 24, 18, 24, 40, 5);
            EscreverCor(20, TOPO + 20, s_dig[0] ? 128 : 76, s_dig[0] ? 98 : 84, s_dig[0] ? 40 : 100, "%s", s_dig[0] ? s_dig : "(vazio)");
            EscreverCor(220, TOPO + 20, COR_SUAVE, "posição %d", s_dig_pos + 1);
            /* BC27: onde ler (o 1º relatório do console saiu com "0V") */
            int ys = EscreverCor(10, TOPO + 50, COR_SUAVE, "Na etiqueta de baixo do console: a linha logo");
            ys = EscreverCor(10, ys, COR_SUAVE, "abaixo de NTSC / PAL (ex.: U6387129).");
            EscreverCor(10, ys + 4, COR_SUAVE, "Vazio = \"não informado\" no relatório.");
            Rodape("Cima/baixo: letra  Esq/dir: anda  X: confirma");
            if (Digitar(novos)) {
                snprintf(g_M.serie, sizeof g_M.serie, "%s", s_dig);
                s_salvou = Relatorio_Salvar(s_resumo, sizeof s_resumo);
                s_aba = 0;
                s_tela = T_FIM; /* BC15: a tela final com a mensagem; o resultado detalhado fica no R1 */
            }
            break;
        }
        case T_FIM: {
            /* BC15: a tela final. A mensagem do "salvo" só aparece se a gravação deu certo; se falhou, a tela diz isso */
            Cabecalho("Análise concluída");
            Crianca(160, 102, 250, s_quadro); /* acima do texto (que começa em 158) */
            if (s_salvou) {
                static const char *const l[3] = { "A análise de diagnóstico terminou.", "O relatório completo está salvo no memory card.",
                                                  "Aperte X para voltar à tela inicial!" };
                for (int i = 0; i < 3; i++)
                    EscreverCor(160 - Largura(l[i]) / 2, 158 + i * 16, i == 2 ? 128 : 128, i == 2 ? 98 : 128, i == 2 ? 40 : 128, "%s", l[i]);
            } else {
                static const char *const l[3] = { "A análise de diagnóstico terminou,", "mas o relatório NÃO foi salvo no memory card.",
                                                  "Aperte X para voltar à tela inicial!" };
                for (int i = 0; i < 3; i++)
                    EscreverCor(160 - Largura(l[i]) / 2, 158 + i * 16, i == 1 ? 128 : 128, i == 1 ? 52 : (i == 2 ? 98 : 128), i == 1 ? 52 : (i == 2 ? 40 : 128),
                                "%s", l[i]);
            }
            Rodape("X: tela inicial   R1: ver o resultado aqui");
            if (novos & BT_X) {
                s_tela = T_MENU;
                s_cursor = 0;
            }
            if (novos & BT_R1) s_tela = T_RESULTADO;
            break;
        }
        case T_FERRAMENTAS: {
            /* BC25: os programas do disco; X escolhe, X de novo abre (a bancada sai), CÍRCULO desiste, TRIÂNGULO volta */
            Cabecalho("Ferramentas do disco");
            if (!s_ferr_n) {
                EscreverCor(10, TOPO + 10, COR_SUAVE, "Este disco não tem ferramentas.\nMonte o disco com a pasta das ferramentas\n(tools/bancada/ferramentas_ps1.py).");
            } else {
                /* BC25d: com mais de 4 programas a lista rola com o cursor (antes, os de baixo ficavam fora da tela) */
                enum { FERR_LINHAS = 4 };
                int ini = s_cursor - 1;
                if (ini > s_ferr_n - FERR_LINHAS) ini = s_ferr_n - FERR_LINHAS;
                if (ini < 0) ini = 0;
                int y = TOPO + 4;
                for (int i = ini; i < s_ferr_n && i < ini + FERR_LINHAS; i++) {
                    int sel = i == s_cursor;
                    if (sel) Caixa(6, y - 2, 308, 28, 40, 66, 112, 6);
                    EscreverCor(14, y, sel ? 128 : 116, sel ? 98 : 120, sel ? 40 : 128, "%s", s_ferr_nome[i]);
                    EscreverCor(14, y + 12, COR_SUAVE, "%s", s_ferr_desc[i]);
                    y += 30;
                }
                if (s_ferr_n > FERR_LINHAS) EscreverCor(250, TOPO - 14, COR_SUAVE, "%d de %d", s_cursor + 1, s_ferr_n);
                if (s_ferr_conf) {
                    Caixa(6, RODAPE - 54, 308, 50, 60, 40, 20, 4);
                    EscreverCor(12, RODAPE - 50, COR_DESTAQUE, "Abrir %s? A bancada sai (para voltar,\nreinicie o console). Programa de terceiros: a\nbancada não controla o que ele faz. X abre, O volta",
                                s_ferr_arq[s_cursor]);
                }
            }
            Rodape("Cima/baixo: escolhe   X: abrir   TRIÂNGULO: volta");
            if (s_ferr_n && !s_ferr_conf) {
                if (novos & BT_BAIXO) s_cursor = (s_cursor + 1) % s_ferr_n;
                if (novos & BT_CIMA) s_cursor = (s_cursor + s_ferr_n - 1) % s_ferr_n;
            }
            if ((novos & BT_CIRCULO) && s_ferr_conf) s_ferr_conf = 0;
            else if ((novos & BT_X) && s_ferr_n) {
                if (!s_ferr_conf) s_ferr_conf = 1;
                else Ferramenta_Abrir(s_ferr_arq[s_cursor]);
            }
            if ((novos & BT_TRIANGULO) && !s_ferr_conf) {
                s_tela = T_MENU;
                s_cursor = 0;
            }
            break;
        }
        case T_RESULTADO: {
            static const char *const abas[] = { "Resumo", "Leitor", "Memórias", "Laudo" };
            Cabecalho("Resultado");
            int ax = 10;
            for (int i = 0; i < 4; i++) {
                int w = Largura(abas[i]) + 12;
                Caixa(ax, TOPO, w, 16, i == s_aba ? 40 : 22, i == s_aba ? 66 : 30, i == s_aba ? 112 : 48, 6);
                if (i == s_aba) Caixa(ax, TOPO + 15, w, 2, 240, 180, 60, 5);
                EscreverCor(ax + 6, TOPO, i == s_aba ? 128 : 76, i == s_aba ? 98 : 84, i == s_aba ? 40 : 100, "%s", abas[i]);
                ax += w + 4;
            }
            int y = TOPO + 24;
            const MedidasPs1 *m = &g_M;
            if (s_aba == 0) {
                y = Escrever(8, y, "Família: %s", m->familia >= 0 ? g_BancadaFamilias[m->familia].nome : "?");
                y = Escrever(8, y, "%s", s_resumo);
            } else if (s_aba == 1) {
                if (m->cd_medido == -1) y = Escrever(8, y, "Leitor desligado (ODE)");
                else if (m->cd_medido == 1) {
                    y = Escrever(8, y, "Pronto %u ms  busca %u/%u ms", (unsigned)(m->cd_us_pronto / 1000u), (unsigned)(m->cd_us_busca_ida / 1000u),
                                 (unsigned)(m->cd_us_busca_volta / 1000u));
                    y = Escrever(8, y, "Divergentes %d de %d; erros %d", m->cd_divergentes, m->cd_relidos, m->cd_erros);
                    if (m->cd_padrao) y = Escrever(8, y, "Disco de teste: %d de %d errados", m->padrao_errados, m->padrao_conferidos);
                } else y = Escrever(8, y, "Leitor não medido");
            } else if (s_aba == 2) {
                y = Escrever(8, y, "RAM: %u KB, %d erros", (unsigned)m->ram_kb_testados, m->ram_erros);
                y = Escrever(8, y, "Scratchpad: %d erros", m->spr_erros);
                y = Escrever(8, y, "VRAM: %d blocos, %d erros", m->vram_blocos, m->vram_erros);
                y = Escrever(8, y, "Cartão: %s", !m->mc_medido ? "não medido" : (m->mc_teste_ok ? "certo" : (!m->mc_presente ? "não lido (ausente?)" : (m->mc_cheio ? "cheio (sem teste)" : "FALHOU"))));
            } else {
                BancadaSintomas s;
                BancadaItem it[5];
                Bancada_SintomasPs1(&s);
                int n = Bancada_Laudo(m->familia, m->placa, &s, it, 5);
                if (!n) y = Escrever(8, y, "Nenhum sintoma medido aponta\num componente.");
                for (int i = 0; i < n; i++) {
                    char d[25]; /* o designador cortado à mão (sem a precisão "%.24s" no SDK do PS1) */
                    snprintf(d, sizeof d, "%s", g_BancadaComponentes[it[i].componente].designador);
                    y = Escrever(8, y, "%d. Meça %s (%d)", i + 1, d, it[i].pontos);
                }
            }
            Rodape("L1/R1: troca a aba   START: tela inicial");
            if (novos & BT_R1) s_aba = (s_aba + 1) % 4;
            if (novos & BT_L1) s_aba = (s_aba + 3) % 4;
            if (novos & BT_START) {
                s_tela = T_MENU;
                s_cursor = 0;
            }
            break;
        }
        }
        Quadro_Fim();
    }
    return 0;
}
