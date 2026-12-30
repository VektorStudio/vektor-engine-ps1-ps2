#include "inspetor.h"

#include <stdio.h>
#include <string.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include <stdlib.h>
#include <malloc.h>
#include <kernel.h>
#include <dma.h>

static const u8 INSPETOR_CORES[INSP_CATEGORIAS][3] = {
    { 40, 40, 40 },    /* livre: cinza escuro */
    { 40, 80, 220 },   /* tela: azul */
    { 150, 60, 200 },  /* zbuffer: roxo */
    { 40, 170, 60 },   /* textura: verde */
    { 150, 230, 150 }, /* paleta: verde claro */
    { 220, 200, 40 },  /* fonte: amarelo */
    { 230, 130, 30 },  /* bloom: laranja */
    { 40, 190, 200 },  /* outro (imagem, vídeo): ciano */
    { 210, 50, 170 },  /* os espaços do anel de texturas: magenta */
};

static struct {
    int ini, fim;
    u8 cat;
} s_areas[INSPETOR_AREAS];
static int s_n, s_ligado;

static int Categoria(const char *q)
{
    if (!q) return INSP_OUTRO;
    if (!strncmp(q, "tela", 4)) return INSP_TELA;
    if (!strcmp(q, "zbuffer")) return INSP_Z;
    if (!strcmp(q, "paleta")) return INSP_PALETA;
    if (!strcmp(q, "fonte")) return INSP_FONTE;
    if (!strcmp(q, "bloom")) return INSP_BLOOM;
    if (!strncmp(q, "anel", 4)) return INSP_ANEL;
    if (!strncmp(q, "textura", 7) || !strcmp(q, "particulas") || !strcmp(q, "sombra") || !strcmp(q, "reflexo")) return INSP_TEXTURA;
    return INSP_OUTRO;
}

void Inspetor_Marcar(const char *qual, int endereco, int palavras)
{
    if (endereco < 0 || palavras <= 0) return;
    int cat = Categoria(qual);
    /* a mesma área de novo (a textura recarregada no mesmo lugar) não ocupa outra entrada */
    for (int i = 0; i < s_n; i++)
        if (s_areas[i].ini == endereco && s_areas[i].fim == endereco + palavras) {
            s_areas[i].cat = (u8)cat;
            return;
        }
    if (s_n >= INSPETOR_AREAS) return;
    s_areas[s_n].ini = endereco;
    s_areas[s_n].fim = endereco + palavras;
    s_areas[s_n].cat = (u8)cat;
    s_n++;
}

/* A categoria de cada página (o que vem por último ganha) e quantas páginas estão ocupadas. */
static int Inspetor_Paginas(u8 *cat)
{
    memset(cat, INSP_LIVRE, INSPETOR_PAGINAS);
    for (int i = 0; i < s_n; i++) {
        int p0 = s_areas[i].ini / INSPETOR_PAGINA, p1 = (s_areas[i].fim - 1) / INSPETOR_PAGINA;
        for (int p = p0; p <= p1 && p < INSPETOR_PAGINAS; p++) cat[p] = s_areas[i].cat;
    }
    int usadas = 0;
    for (int p = 0; p < INSPETOR_PAGINAS; p++) usadas += cat[p] != INSP_LIVRE;
    return usadas;
}

int Inspetor_Fim(void)
{
    int fim = 0;
    for (int i = 0; i < s_n; i++)
        if (s_areas[i].fim > fim) fim = s_areas[i].fim;
    return fim;
}

void Inspetor_Ligar(int ligar) { s_ligado = ligar ? 1 : 0; }
int Inspetor_Ligado(void) { return s_ligado; }

void Inspetor_Legenda(char *texto, int max)
{
    u8 cat[INSPETOR_PAGINAS];
    int usadas = Inspetor_Paginas(cat);
    snprintf(texto, (size_t)max, "VRAM %d/4096 KB: azul tela, roxo Z, verde textura, magenta anel, cinza livre",
             usadas * 8);
}

static qword_t *AD(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

qword_t *Inspetor_Desenhar(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, int x, int y)
{
    if (!s_ligado) return q;
    u8 cat[INSPETOR_PAGINAS];
    Inspetor_Paginas(cat);
    int ox = 2048 - (int)tela->width / 2, oy = 2048 - (int)tela->height / 2;
    const int linhas = INSPETOR_PAGINAS / INSPETOR_COLUNAS;
    qword_t *tag = q++;
    int n = 0;
    /* sem textura, sem mistura, sem o teste de Z (por cima de tudo) e o fundo preto da grade */
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    q = AD(q, GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
    q = AD(q, GS_SET_XYZ((ox + x - 2) << 4, (oy + y - 2) << 4, 0), GS_REG_XYZ2);
    q = AD(q, GS_SET_XYZ((ox + x + INSPETOR_COLUNAS * 11 + 1) << 4, (oy + y + linhas * 7 + 1) << 4, 0), GS_REG_XYZ2);
    n += 5;
    for (int p = 0; p < INSPETOR_PAGINAS; p++) {
        int cx = x + (p % INSPETOR_COLUNAS) * 11, cy = y + (p / INSPETOR_COLUNAS) * 7;
        const u8 *c = INSPETOR_CORES[cat[p]];
        q = AD(q, GS_SET_RGBAQ(c[0], c[1], c[2], 0x80, 0x3F800000), GS_REG_RGBAQ);
        q = AD(q, GS_SET_XYZ((ox + cx) << 4, (oy + cy) << 4, 0), GS_REG_XYZ2);
        q = AD(q, GS_SET_XYZ((ox + cx + 10) << 4, (oy + cy + 6) << 4, 0), GS_REG_XYZ2);
        n += 3;
    }
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1); /* o teste de Z do jogo de volta */
    n++;
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

int Inspetor_Teste(const framebuffer_t *tela, const zbuffer_t *z, int tela1, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                   char *msg, int max)
{
    u8 cat[INSPETOR_PAGINAS];
    int usadas = Inspetor_Paginas(cat);
    int p_tela = tela1 / INSPETOR_PAGINA, p_z = (int)z->address / INSPETOR_PAGINA, p_livre = -1;
    for (int p = INSPETOR_PAGINAS - 1; p >= 0 && p_livre < 0; p--)
        if (cat[p] == INSP_LIVRE) p_livre = p;
    int ok = cat[p_tela] == INSP_TELA && cat[p_z] == INSP_Z;
    /* desenha a grade e lê de volta a linha do meio de cada quadradinho */
    static qword_t pac[INSPETOR_QWORDS + 8] __attribute__((aligned(64)));
    int antes = s_ligado;
    s_ligado = 1;
    int x0 = INSPETOR_X((int)tela->width), y0 = INSPETOR_Y;
    qword_t *q = Inspetor_Desenhar(pac, tela, z, x0, y0);
    s_ligado = antes;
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
    const int linhas = INSPETOR_PAGINAS / INSPETOR_COLUNAS, w = (int)tela->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * (size_t)(linhas * 7) * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    ler(tela, lido, 0, y0, w, linhas * 7);
#ifdef PS2_TELA16
    const int folga = 10;
#else
    const int folga = 2;
#endif
    const int paginas[3] = { p_tela, p_z, p_livre };
    const int esperada[3] = { INSP_TELA, INSP_Z, INSP_LIVRE };
    u32 cores[3] = { 0, 0, 0 };
    int pior = 0;
    for (int k = 0; k < 3; k++) {
        if (paginas[k] < 0) continue;
        int px = x0 + (paginas[k] % INSPETOR_COLUNAS) * 11 + 5, py = (paginas[k] / INSPETOR_COLUNAS) * 7 + 3;
        cores[k] = lido[py * w + px] & 0xFFFFFF;
        for (int c = 0; c < 3; c++) {
            int d = abs((int)((cores[k] >> (8 * c)) & 0xFF) - INSPETOR_CORES[esperada[k]][c]);
            if (d > pior) pior = d;
        }
    }
    free(lido);
    if (pior > folga || voltas >= 20000000) ok = 0;
    snprintf(msg, (size_t)max, "%d de %d paginas ocupadas (%d KB); tela na pagina %d %06X, zbuffer na %d %06X, livre na %d %06X (a %d das cores)",
             usadas, INSPETOR_PAGINAS, usadas * 8, p_tela, (unsigned)cores[0], p_z, (unsigned)cores[1], p_livre, (unsigned)cores[2], pior);
    return ok;
}
