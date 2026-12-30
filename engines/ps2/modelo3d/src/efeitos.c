#include "efeitos.h"
#include "doutor.h"
#include "gs_leitor.h"
#include "mapa.h"

#include <stdio.h>
#include <stdlib.h>
#include <malloc.h>
#include <kernel.h>
#include <dma.h>
#include <graph.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <gif_tags.h>
#include <string.h>
#include <math.h>
#include <screenshot.h>

static int s_peq = -1; /* a imagem pequena do bloom na VRAM */
#define NEVOA_LADO 64
static int s_nev_tex = -1; /* N25: a textura da névoa na VRAM */
static void NevoaGerar(void);
static void NevoaSubir(void);
static int s_forca;
static int s_limiar; /* P35: só o que passa deste brilho (0..254) acende; 0 = a imagem inteira (o bloom de antes) */

#ifdef PS2_TELA16
static int s_zcopia = -1; /* a área PSMCT16 de uma linha do zbuffer (a mira, DT-104) */
#else
static int s_dof_clut = -1; /* a paleta da profundidade de campo pelo Z (DT-102): os 8 bits de cima do Z -> o alfa */
#endif

int Efeitos_Iniciar(const framebuffer_t *tela)
{
#ifdef PS2_TELA16
    s_zcopia = graph_vram_allocate((int)tela->width, 1, GS_PSM_16, GRAPH_ALIGN_PAGE);
    if (s_zcopia >= 0) Doutor_Vram("copia do Z", s_zcopia, graph_vram_size((int)tela->width, 1, GS_PSM_16, GRAPH_ALIGN_PAGE));
#else
    /* 256 cores de 32 bits (16 x 16, 1 KB): 4 blocos */
    s_dof_clut = graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    if (s_dof_clut >= 0) Doutor_Vram("paleta da DOF pelo Z", s_dof_clut, graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK));
#endif
    /* a largura do buffer em múltiplos de 64 (o FBW): 160 -> 192 */
    s_peq = graph_vram_allocate(192, EFEITOS_BLOOM_A, (int)tela->psm, GRAPH_ALIGN_PAGE);
    if (s_peq < 0) return 0;
    Doutor_Vram("bloom", s_peq, graph_vram_size(192, EFEITOS_BLOOM_A, (int)tela->psm, GRAPH_ALIGN_PAGE));
    /* N25: a textura da névoa (64 x 64 em 32 bits, 16 KB), gerada e subida uma vez */
    s_nev_tex = graph_vram_allocate(NEVOA_LADO, NEVOA_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    if (s_nev_tex >= 0) {
        Doutor_Vram("nevoa", s_nev_tex, graph_vram_size(NEVOA_LADO, NEVOA_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK));
        NevoaGerar();
        NevoaSubir();
    }
    return 1;
}

void Efeitos_Bloom(int forca) { s_forca = forca < 0 ? 0 : (forca > 128 ? 128 : forca); }
void Efeitos_BloomLimiar(int limiar) { s_limiar = limiar < 0 ? 0 : (limiar > 254 ? 254 : limiar); }

/* o log2 de cima (o TW/TH da textura) */
static int Log2Acima(int n)
{
    int l = 0;
    while ((1 << l) < n) l++;
    return l;
}

static qword_t *AD(qword_t *q, u64 valor, u64 reg)
{
    q->dw[0] = valor;
    q->dw[1] = reg;
    return q + 1;
}

/* as duas passadas (força > 0); com o limiar (P35), uma no meio */
static qword_t *Bloom(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, int forca, int limiar)
{
    int w = (int)tela->width, h = (int)tela->height;
    int ox = 2048 - w / 2, oy = 2048 - h / 2; /* o XYOFFSET da tela (o mesmo do IniciarDesenho) */
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1); /* o Z sempre passa */
    R(0, GS_REG_TEXFLUSH);
    /* 1: a tela -> a imagem pequena (o bilinear faz a média) */
    R(GS_SET_FRAME(s_peq >> 11, 192 >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, EFEITOS_BLOOM_L - 1, 0, EFEITOS_BLOOM_A - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(tela->address >> 6, w >> 6, tela->psm, Log2Acima(w), Log2Acima(h), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(w << 4, h << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + EFEITOS_BLOOM_L) << 4, (oy + EFEITOS_BLOOM_A) << 4, 0), GS_REG_XYZ2);
    R(0, GS_REG_TEXFLUSH);
    int fix = forca;
    if (limiar > 0) {
        /* P35: o limiar na imagem pequena, no próprio GS (o EE não lê a tela): um retângulo da cor (T, T, T) sem textura,
         * misturado como (Cd - Cs) * FIX / 128 + 0 (o ALPHA do gs_gp.h: A = Cd 1, B = Cs 0, C = FIX 2, D = 0 2; FIX 128 =
         * 1), com o COLCLAMP cortando o negativo em 0: fica max(0, cor - T) por canal. O que sobra vai até 255 - T: o
         * ganho volta na soma do passo 2 (o FIX vai até 255, quase 2 vezes) */
        R(GS_SET_COLCLAMP(1), GS_REG_COLCLAMP);
        R(GS_SET_ALPHA(1, 0, 2, 2, 128), GS_REG_ALPHA_1);
        R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM);
        R(GS_SET_RGBAQ(limiar, limiar, limiar, 0x80, 0x3F800000), GS_REG_RGBAQ);
        R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + EFEITOS_BLOOM_L) << 4, (oy + EFEITOS_BLOOM_A) << 4, 0), GS_REG_XYZ2);
        R(0, GS_REG_TEXFLUSH);
        fix = forca * 255 / (255 - limiar);
        if (fix > 255) fix = 255;
    }
    /* 2: a imagem pequena esticada por cima da tela, somada: Cd + Cs * força / 128 */
    R(GS_SET_FRAME(tela->address >> 11, w >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, w - 1, 0, h - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(s_peq >> 6, 192 >> 6, tela->psm, Log2Acima(EFEITOS_BLOOM_L), Log2Acima(EFEITOS_BLOOM_A), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_ALPHA(0, 2, 2, 1, fix), GS_REG_ALPHA_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(EFEITOS_BLOOM_L << 4, EFEITOS_BLOOM_A << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2);
    /* volta o Z como o jogo usa */
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

int Efeitos_TemPausa(void) { return s_peq >= 0; }

qword_t *Efeitos_CapturarPausa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z)
{
    if (s_peq < 0) return q;
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(0, GS_REG_TEXFLUSH);
    /* a tela -> a imagem pequena (a 1ª passada do bloom) */
    R(GS_SET_FRAME(s_peq >> 11, 192 >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, EFEITOS_BLOOM_L - 1, 0, EFEITOS_BLOOM_A - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(tela->address >> 6, w >> 6, tela->psm, Log2Acima(w), Log2Acima(h), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(w << 4, h << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + EFEITOS_BLOOM_L) << 4, (oy + EFEITOS_BLOOM_A) << 4, 0), GS_REG_XYZ2);
    R(0, GS_REG_TEXFLUSH);
    R(GS_SET_FRAME(tela->address >> 11, w >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, w - 1, 0, h - 1), GS_REG_SCISSOR_1);
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *Efeitos_FundoPausa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, int escuro)
{
    if (s_peq < 0) return q;
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(0, GS_REG_TEXFLUSH);
    /* a imagem pequena esticada (o bilinear desfoca), modulada pela cor: escuro/128 */
    R(GS_SET_TEX0(s_peq >> 6, 192 >> 6, tela->psm, Log2Acima(EFEITOS_BLOOM_L), Log2Acima(EFEITOS_BLOOM_A), 0, 0, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_RGBAQ(escuro, escuro, escuro, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(EFEITOS_BLOOM_L << 4, EFEITOS_BLOOM_A << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *Efeitos_DesenharBloom(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z)
{
    if (s_forca <= 0 || s_peq < 0) return q;
    return Bloom(q, tela, z, s_forca, s_limiar);
}

int Efeitos_TesteBloom(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    if (s_peq < 0) {
        snprintf(msg, (size_t)max, "a imagem pequena do bloom nao coube na VRAM");
        return 0;
    }
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    static qword_t pac[96] __attribute__((aligned(64)));
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    /* 2 rodadas: 0 = o bloom de sempre (sem limiar); 1 = o limiar 180 (P35), com um quadrado cinza 50% ao lado do branco */
    int dentro = 0, perto = 0, longe = 0, cinza = 0, cinza_perto = 0, l_dentro = 0, l_perto = 0, voltas = 0;
    for (int rodada = 0; rodada < 2; rodada++) {
        qword_t *q = pac, *tag = q++;
        int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
        /* o fundo preto nas linhas 90..175, um quadrado branco de 32x32 em (400, 120) e, na 2ª, um cinza 128 em (200, 120) */
        R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
        R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
        R(GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
        R(GS_SET_XYZ(ox << 4, (oy + 90) << 4, 0), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + w) << 4, (oy + 176) << 4, 0), GS_REG_XYZ2);
        R(GS_SET_RGBAQ(255, 255, 255, 0x80, 0x3F800000), GS_REG_RGBAQ);
        R(GS_SET_XYZ((ox + 400) << 4, (oy + 120) << 4, 0), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + 432) << 4, (oy + 152) << 4, 0), GS_REG_XYZ2);
        if (rodada == 1) {
            R(GS_SET_RGBAQ(128, 128, 128, 0x80, 0x3F800000), GS_REG_RGBAQ);
            R(GS_SET_XYZ((ox + 200) << 4, (oy + 120) << 4, 0), GS_REG_XYZ2);
            R(GS_SET_XYZ((ox + 232) << 4, (oy + 152) << 4, 0), GS_REG_XYZ2);
        }
#undef R
        tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
        tag->dw[1] = GIF_REG_AD;
        q = Bloom(q, tela, z, 96, rodada == 1 ? 180 : 0);
        /* o FINISH no fim */
        q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
        q->dw[1] = GIF_REG_AD;
        q++;
        q = AD(q, 1, GS_REG_FINISH);
        *(volatile u64 *)0x12001000 = 2;
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
        dma_wait_fast();
        int v = 0;
        while (!(*(volatile u64 *)0x12001000 & 2) && ++v < 20000000)
            ;
        *(volatile u64 *)0x12001000 = 2;
        if (v > voltas) voltas = v;
        ler(tela, lido, 0, 104, w, 64);
        /* (as linhas lidas: 104..167; a 136 é a 32ª) */
        if (rodada == 0) {
            dentro = (int)(lido[32 * w + 416] & 0xFF);
            perto = (int)(lido[32 * w + 437] & 0xFF);
            longe = (int)(lido[32 * w + 560] & 0xFF);
        } else {
            /* com o limiar só os pixels pequenos acima de 180 brilham (os de dentro do quadrado: 4 da tela por 1 pequeno),
             * e o brilho vaza cerca de 2 px pela esticada bilinear: mede a 1 px da borda (no 1º gate media a 5 px e
             * deu 0, o halo fraco que o limiar corta de propósito) */
            l_dentro = (int)(lido[32 * w + 416] & 0xFF);
            l_perto = (int)(lido[32 * w + 433] & 0xFF);
            cinza = (int)(lido[32 * w + 216] & 0xFF);
            cinza_perto = (int)(lido[32 * w + 233] & 0xFF);
        }
    }
    free(lido);
    snprintf(msg, (size_t)max, "quadrado branco no preto com o bloom (forca 96): dentro %d, 5 px fora %d (o claro vazou), 128 px fora %d; "
                               "limiar 180: o branco %d e 1 px fora %d (brilha), o cinza 50%% %d e 1 px fora %d (nao brilha)",
             dentro, perto, longe, l_dentro, l_perto, cinza, cinza_perto);
    return voltas < 20000000 && dentro >= 240 && perto >= 8 && longe <= 4 && l_dentro >= 240 && l_perto >= 8 && cinza_perto <= 4 &&
           cinza >= 120 && cinza <= 136;
}

/* ------------------------------------------------------------------ a neblina pelo Z */

static float s_neb_comeco, s_neb_fim;
static int s_neb_cor[3], s_neb_ligada;

/* AQ12: a neblina de debaixo d'água guarda a do jogo e a devolve ao sair (o jogo que troca a neblina embaixo d'água troca
 * a guardada) */
static int s_neb_agua;
static float s_neb_g[2];
static int s_neb_gcor[3];

void Efeitos_NeblinaAgua(int ligar)
{
    if (ligar == s_neb_agua) return;
    if (ligar) {
        s_neb_g[0] = s_neb_ligada ? s_neb_comeco : 0.0f;
        s_neb_g[1] = s_neb_ligada ? s_neb_fim : 0.0f;
        for (int e = 0; e < 3; e++) s_neb_gcor[e] = s_neb_cor[e];
        Efeitos_Neblina(0.3f, 7.0f, 0x1c, 0x3a, 0x40); /* o verde-azulado escuro da água funda dos GIFs, perto */
        s_neb_agua = 1;
    } else {
        s_neb_agua = 0;
        Efeitos_Neblina(s_neb_g[0], s_neb_g[1], s_neb_gcor[0], s_neb_gcor[1], s_neb_gcor[2]);
    }
}

void Efeitos_NeblinaAguaLuz(float k)
{
    if (!s_neb_agua) return;
    static const int base[3] = { 0x1c, 0x3a, 0x40 };
    for (int e = 0; e < 3; e++) {
        int v = (int)((float)base[e] * k);
        s_neb_cor[e] = v < 0 ? 0 : v > 255 ? 255 : v;
    }
}

void Efeitos_Neblina(float comeco, float fim, int r, int g, int b)
{
    if (s_neb_agua) {
        s_neb_g[0] = comeco;
        s_neb_g[1] = fim;
        s_neb_gcor[0] = r;
        s_neb_gcor[1] = g;
        s_neb_gcor[2] = b;
        return;
    }
    s_neb_ligada = fim > comeco;
    s_neb_comeco = comeco;
    s_neb_fim = fim;
    s_neb_cor[0] = r < 0 ? 0 : (r > 255 ? 255 : r);
    s_neb_cor[1] = g < 0 ? 0 : (g > 255 ? 255 : g);
    s_neb_cor[2] = b < 0 ? 0 : (b > 255 ? 255 : b);
}

float Efeitos_NeblinaFimW(const float *vs)
{
    if (!s_neb_ligada || !(s_neb_fim > 0.0f)) return 0.0f;
    /* a mesma conta do Efeitos_ZDaDistancia: o ponto (0, 0, -fim) da câmera, ou (0, 0, fim) se ela olha para +z */
    float cw = -s_neb_fim * vs[11] + vs[15];
    if (cw <= 0.0f) cw = s_neb_fim * vs[11] + vs[15];
    return cw > 0.0f ? cw : 0.0f;
}

static u32 Efeitos_ZDaDistancia(const float *vs, float d)
{
    /* o ponto (0, 0, -d) da câmera pela projeção (linha x matriz, como a VU1); se o w sair negativo, a câmera olha
     * para +z: (0, 0, d) */
    float cz = -d * vs[10] + vs[14], cw = -d * vs[11] + vs[15];
    if (cw <= 0.0f) {
        cz = d * vs[10] + vs[14];
        cw = d * vs[11] + vs[15];
    }
    if (cw <= 0.0f) return 0;
#ifdef PS2_TELA16
    float zz = (cz / cw + 1.0f) * 32767.0f; /* o mesmo do recorte e da VU1 na tela de 16 bits */
    if (zz > 65535.0f) zz = 65535.0f;
#else
    float zz = (cz / cw + 1.0f) * 1073741824.0f; /* (z/w + 1) * 2^26 * 16 */
    if (zz > 2147483520.0f) zz = 2147483520.0f;
#endif
    if (zz < 0.0f) zz = 0.0f;
    return (u32)zz;
}

static qword_t *Neblina(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs, float comeco, float fim, const int *cor)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);         /* a camada não grava o Z */
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1);               /* só onde a camada está na frente (GEQUAL) */
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM); /* sem textura, com mistura */
    R(GS_SET_RGBAQ(cor[0], cor[1], cor[2], 0x80, 0x3F800000), GS_REG_RGBAQ);
    for (int i = 1; i <= EFEITOS_NEBLINA_CAMADAS; i++) {
        /* a camada i a d_i (de comeco a fim) misturando 1/(N - i + 1): depois dela, a fração i/N da cor */
        float d = comeco + (fim - comeco) * (float)i / (float)EFEITOS_NEBLINA_CAMADAS;
        int fix = (int)(128.0f / (float)(EFEITOS_NEBLINA_CAMADAS - i + 1) + 0.5f);
        u32 zl = Efeitos_ZDaDistancia(vs, d);
        R(GS_SET_ALPHA(0, 1, 2, 1, fix), GS_REG_ALPHA_1); /* (Cs - Cd) * FIX + Cd */
        R(GS_SET_XYZ(ox << 4, oy << 4, zl), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, zl), GS_REG_XYZ2);
    }
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *Efeitos_DesenharNeblina(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs)
{
    if (!s_neb_ligada) return q;
    return Neblina(q, tela, z, vs, s_neb_comeco, s_neb_fim, s_neb_cor);
}

int Efeitos_TesteNeblina(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                         char *msg, int max)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    static qword_t pac[128] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    int n = 0;
    u32 z_perto = Efeitos_ZDaDistancia(vs, 2.0f), z_longe = Efeitos_ZDaDistancia(vs, 40.0f);
#define R(v, r) (q = AD(q, (v), (r)), n++)
    /* o fundo preto com o Z zerado nas linhas 90..175; um retângulo cinza a 2 m (x 300..340) e outro a 40 m (x 420..460),
     * gravando o Z */
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 0), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ(ox << 4, (oy + 90) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + w) << 4, (oy + 176) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ((ox + 300) << 4, (oy + 110) << 4, z_perto), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 340) << 4, (oy + 160) << 4, z_perto), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 420) << 4, (oy + 110) << 4, z_longe), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 460) << 4, (oy + 160) << 4, z_longe), GS_REG_XYZ2);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    static const int cor[3] = { 40, 60, 200 };
    q = Neblina(q, tela, z, vs, 5.0f, 30.0f, cor);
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
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    ler(tela, lido, 0, 104, w, 64);
    u32 perto = lido[32 * w + 320] & 0xFFFFFF, longe = lido[32 * w + 440] & 0xFFFFFF, fundo = lido[32 * w + 560] & 0xFFFFFF;
    free(lido);
#ifdef PS2_TELA16
    const int folga = 14;
#else
    const int folga = 8;
#endif
    int ok = voltas < 20000000, dl = 0, df = 0;
    for (int c = 0; c < 3; c++) {
        int p = (int)((perto >> (8 * c)) & 0xFF), l = (int)((longe >> (8 * c)) & 0xFF), f = (int)((fundo >> (8 * c)) & 0xFF);
        if (p < 200 - folga || p > 200 + folga) ok = 0; /* a 2 m (antes do começo): sem neblina */
        if (abs(l - cor[c]) > dl) dl = abs(l - cor[c]);
        if (abs(f - cor[c]) > df) df = abs(f - cor[c]);
    }
    if (dl > folga || df > folga) ok = 0;
    snprintf(msg, (size_t)max, "neblina de 5 a 30 m em %d camadas pelo teste de Z: a 2 m %06X (sem neblina), a 40 m %06X e o fundo %06X (a cor 28,3C,C8; a %d e %d dela)",
             EFEITOS_NEBLINA_CAMADAS, (unsigned)perto, (unsigned)longe, (unsigned)fundo, dl, df);
    return ok;
}

/* ------------------------------------------------------------------ N25: a névoa que anda */

static int s_nev_n, s_nev_cor[3], s_nev_alfa;
static float s_nev_vu, s_nev_vv, s_nev_t;
static u32 s_nev_img[NEVOA_LADO * NEVOA_LADO] __attribute__((aligned(64)));

/* o ruído que emenda nas 4 bordas: a soma de duas grades de valores sorteados (8 e 16 por lado), interpoladas suaves
 * e dando a volta; o alfa de 0 a 0x80 e a cor branca (a cor vem do vértice) */
static void NevoaGerar(void)
{
    static float g8[8][8], g16[16][16];
    u32 semente = 12345u;
    for (int i = 0; i < 64; i++) {
        semente = semente * 1103515245u + 12345u;
        g8[i / 8][i % 8] = (float)((semente >> 16) & 0x7FFF) / 32767.0f;
    }
    for (int i = 0; i < 256; i++) {
        semente = semente * 1103515245u + 12345u;
        g16[i / 16][i % 16] = (float)((semente >> 16) & 0x7FFF) / 32767.0f;
    }
    for (int y = 0; y < NEVOA_LADO; y++)
        for (int x = 0; x < NEVOA_LADO; x++) {
            float v = 0.0f;
            for (int o = 0; o < 2; o++) {
                int n = o ? 16 : 8;
                float fx = (float)x * (float)n / NEVOA_LADO, fy = (float)y * (float)n / NEVOA_LADO;
                int x0 = (int)fx, y0 = (int)fy, x1 = (x0 + 1) % n, y1 = (y0 + 1) % n;
                float tx = fx - (float)x0, ty = fy - (float)y0;
                tx = tx * tx * (3.0f - 2.0f * tx);
                ty = ty * ty * (3.0f - 2.0f * ty);
                float a = o ? g16[y0][x0] : g8[y0][x0], b = o ? g16[y0][x1] : g8[y0][x1];
                float c = o ? g16[y1][x0] : g8[y1][x0], d = o ? g16[y1][x1] : g8[y1][x1];
                float s = (a + (b - a) * tx) + ((c + (d - c) * tx) - (a + (b - a) * tx)) * ty;
                v += o ? s * 0.35f : s * 0.65f;
            }
            int al = (int)(v * v * 1.6f * 128.0f); /* o quadrado deixa os buracos claros e os fiapos densos */
            s_nev_img[y * NEVOA_LADO + x] = 0x808080u | ((u32)(al > 128 ? 128 : al) << 24);
        }
}

/* sobe a textura da névoa (uma vez, no Efeitos_Iniciar) */
static void NevoaSubir(void)
{
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_texture_transfer(pac, s_nev_img, NEVOA_LADO, NEVOA_LADO, GS_PSM_32, s_nev_tex, NEVOA_LADO);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
}

void Efeitos_Nevoa(int camadas, int r, int g, int b, int alfa, float vento_u, float vento_v)
{
    s_nev_n = camadas < 0 ? 0 : (camadas > EFEITOS_NEVOA_CAMADAS ? EFEITOS_NEVOA_CAMADAS : camadas);
    s_nev_cor[0] = r;
    s_nev_cor[1] = g;
    s_nev_cor[2] = b;
    s_nev_alfa = alfa < 0 ? 0 : (alfa > 128 ? 128 : alfa);
    s_nev_vu = vento_u;
    s_nev_vv = vento_v;
}

int Efeitos_NevoaCamadas(void) { return s_nev_tex >= 0 ? s_nev_n : 0; }

int Efeitos_TexturaNevoa(int *lado)
{
    *lado = NEVOA_LADO;
    return s_nev_tex;
}

/* as camadas: sprites da tela inteira com a textura repetida, cada uma maior, mais rápida e mais clara que a de trás */
static qword_t *Nevoa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, float t)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1); /* por cima de tudo */
    R(GS_SET_TEX0(s_nev_tex >> 6, 1, GS_PSM_32, 6, 6, 1, 0, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1); /* bilinear: os fiapos sem quadriculado */
    R(GS_SET_CLAMP(0, 0, 0, 0, 0, 0), GS_REG_CLAMP_1);    /* a textura repete */
    R(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);       /* (Cs - Cd) * As + Cd */
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GS_REG_PRIM);
    for (int k = 0; k < s_nev_n; k++) {
        /* a camada k: a textura cobre 320 / (k + 1) px, anda (1 + k / 2) vezes o vento e pesa 0,7^k do alfa */
        float escala = (float)NEVOA_LADO / (320.0f / (float)(k + 1)), vel = 1.0f + 0.5f * (float)k;
        float u0 = fmodf(t * s_nev_vu * vel, (float)NEVOA_LADO), v0 = fmodf(t * s_nev_vv * vel, (float)NEVOA_LADO);
        if (u0 < 0.0f) u0 += NEVOA_LADO;
        if (v0 < 0.0f) v0 += NEVOA_LADO;
        int al = s_nev_alfa;
        for (int i = 0; i < k; i++) al = al * 7 / 10;
        R(GS_SET_RGBAQ(s_nev_cor[0] * 128 / 255, s_nev_cor[1] * 128 / 255, s_nev_cor[2] * 128 / 255, al, 0x3F800000), GS_REG_RGBAQ);
        R(GS_SET_UV((int)(u0 * 16.0f), (int)(v0 * 16.0f)), GS_REG_UV);
        R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
        R(GS_SET_UV((int)((u0 + (float)w * escala) * 16.0f), (int)((v0 + (float)h * escala) * 16.0f)), GS_REG_UV);
        R(GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2);
    }
    R(GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *Efeitos_DesenharNevoa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z)
{
    if (s_nev_tex < 0 || s_nev_n <= 0) return q;
    s_nev_t += 1.0f / 60.0f;
    if (s_nev_t > 3600.0f) s_nev_t -= 3600.0f;
    return Nevoa(q, tela, z, s_nev_t);
}

int Efeitos_TesteNevoa(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    if (s_nev_tex < 0) {
        snprintf(msg, (size_t)max, "a textura da nevoa nao coube na VRAM");
        return 0;
    }
    /* a textura: o alfa varia (fiapos e buracos) e emenda nas bordas */
    int amin = 255, amax = 0, emenda = 0;
    for (int i = 0; i < NEVOA_LADO * NEVOA_LADO; i++) {
        int a = (int)(s_nev_img[i] >> 24);
        if (a < amin) amin = a;
        if (a > amax) amax = a;
    }
    for (int y = 0; y < NEVOA_LADO; y++) {
        int a = (int)(s_nev_img[y * NEVOA_LADO] >> 24), b = (int)(s_nev_img[y * NEVOA_LADO + NEVOA_LADO - 1] >> 24);
        if (abs(a - b) > emenda) emenda = abs(a - b);
    }
    /* o desenho: a tela preta, 2 camadas brancas de alfa 128 no tempo 0 e no tempo 1 s com vento: a linha 300 muda */
    int w = (int)tela->width, antes_n = s_nev_n, antes_cor[3] = { s_nev_cor[0], s_nev_cor[1], s_nev_cor[2] }, antes_a = s_nev_alfa;
    float antes_u = s_nev_vu, antes_v = s_nev_vv;
    Efeitos_Nevoa(2, 255, 255, 255, 128, 16.0f, 4.0f);
    u32 *lido = (u32 *)memalign(64, (size_t)w * 16 * 4 * 2);
    int soma[2] = { 0, 0 }, dif = 0, var = 0;
    for (int passo = 0; passo < 2 && lido; passo++) {
        static qword_t pac[64] __attribute__((aligned(64)));
        qword_t *q = pac, *tag = q++;
        q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
        q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
        q = AD(q, GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
        q = AD(q, GS_SET_XYZ((2048 - w / 2) << 4, (2048 - (int)tela->height / 2 + 290) << 4, 0), GS_REG_XYZ2);
        q = AD(q, GS_SET_XYZ((2048 + w / 2) << 4, (2048 - (int)tela->height / 2 + 310) << 4, 0), GS_REG_XYZ2);
        tag->dw[0] = GIF_SET_TAG(5, 0, 0, 0, GIF_FLG_PACKED, 1);
        tag->dw[1] = GIF_REG_AD;
        q = Nevoa(q, tela, z, passo ? 1.0f : 0.0f);
        q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
        q->dw[1] = GIF_REG_AD;
        q++;
        q = AD(q, 1, GS_REG_FINISH);
        *(volatile u64 *)0x12001000 = 2;
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
        dma_wait_fast();
        for (int v = 0; v < 20000000 && !(*(volatile u64 *)0x12001000 & 2); v++)
            ;
        *(volatile u64 *)0x12001000 = 2;
        ler(tela, lido + passo * w * 16, 0, 292, w, 16);
    }
    if (lido) {
        int mn = 255, mx = 0;
        for (int x = 0; x < w; x += 4) {
            int a = (int)(lido[8 * w + x] & 0xFF), b = (int)(lido[w * 16 + 8 * w + x] & 0xFF);
            soma[0] += a;
            soma[1] += b;
            dif += abs(a - b);
            if (a < mn) mn = a;
            if (a > mx) mx = a;
        }
        var = mx - mn;
        free(lido);
    }
    s_nev_n = antes_n;
    s_nev_alfa = antes_a;
    memcpy(s_nev_cor, antes_cor, sizeof s_nev_cor);
    s_nev_vu = antes_u;
    s_nev_vv = antes_v;
    int pontos = w / 4, media = pontos ? soma[0] / pontos : 0;
    snprintf(msg, (size_t)max, "a textura de %dx%d: alfa de %d a %d, emenda de %d nas bordas; na tela (2 camadas brancas): media %d, de um ponto ao outro %d, depois de 1 s com o vento muda %d por ponto",
             NEVOA_LADO, NEVOA_LADO, amin, amax, emenda, media, var, pontos ? dif / pontos : 0);
    return amax - amin > 40 && emenda <= 24 && media > 20 && media < 235 && var > 20 && pontos && dif / pontos > 2;
}

/* ------------------------------------------------------------------ a profundidade de campo pelo Z (item 43a, DT-102) */

static float s_dof_foco, s_dof_fim;
static int s_dof_ligada;

void Efeitos_Profundidade(float foco, float fim)
{
    s_dof_ligada = fim > foco && foco >= 0.0f;
    s_dof_foco = foco;
    s_dof_fim = fim;
}

/* a tela vai para a imagem pequena (a média do bilinear, como a 1ª passada do bloom) e volta esticada (borrada) em
 * camadas pelo Z, como a neblina: a camada i, a d_i metros entre o foco e o fim, só pinta onde a cena está mais longe e
 * mistura 1/(N - i + 1) da imagem borrada; depois do fim, a imagem fica toda borrada; antes do foco, nítida */
static qword_t *Profundidade(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs, float foco, float fim)
{
    if (s_peq < 0) return q;
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1); /* nenhuma passada grava o Z */
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);       /* a captura: o Z sempre passa */
    R(0, GS_REG_TEXFLUSH);
    R(GS_SET_FRAME(s_peq >> 11, 192 >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, EFEITOS_BLOOM_L - 1, 0, EFEITOS_BLOOM_A - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(tela->address >> 6, w >> 6, tela->psm, Log2Acima(w), Log2Acima(h), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(w << 4, h << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + EFEITOS_BLOOM_L) << 4, (oy + EFEITOS_BLOOM_A) << 4, 0), GS_REG_XYZ2);
    R(0, GS_REG_TEXFLUSH);
    /* as camadas de volta na tela, com o teste de Z (GEQUAL) e a mistura pelo FIX */
    R(GS_SET_FRAME(tela->address >> 11, w >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, w - 1, 0, h - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(s_peq >> 6, 192 >> 6, tela->psm, Log2Acima(EFEITOS_BLOOM_L), Log2Acima(EFEITOS_BLOOM_A), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GS_REG_PRIM);
    for (int i = 1; i <= EFEITOS_NEBLINA_CAMADAS; i++) {
        float d = foco + (fim - foco) * (float)i / (float)EFEITOS_NEBLINA_CAMADAS;
        int fix = (int)(128.0f / (float)(EFEITOS_NEBLINA_CAMADAS - i + 1) + 0.5f);
        u32 zl = Efeitos_ZDaDistancia(vs, d);
        R(GS_SET_ALPHA(0, 1, 2, 1, fix), GS_REG_ALPHA_1); /* (Cs - Cd) * FIX + Cd */
        R(GS_SET_UV(0, 0), GS_REG_UV);
        R(GS_SET_XYZ(ox << 4, oy << 4, zl), GS_REG_XYZ2);
        R(GS_SET_UV(EFEITOS_BLOOM_L << 4, EFEITOS_BLOOM_A << 4), GS_REG_UV);
        R(GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, zl), GS_REG_XYZ2);
    }
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

/* ------------------------------------------------------------------ a profundidade de campo pelo Z lido como textura (DT-102) */

/* O que o GS User's Manual 6.0 (8.3.1) diz e esta conta usa: o PSMZ32 e o PSMCT32 têm o mesmo arranjo de colunas e de
 * pixels dentro de um bloco, mas a ordem dos blocos na página é outra: o bloco do Z na posição de um bloco b do PSMCT32 é o
 * b XOR 24 (a tabela das duas ordens). O XOR 16 troca a metade da esquerda da página (64 x 32) com a da direita (+32 em x)
 * e o XOR 8 troca a de cima com a de baixo (+16 em y): o Z do pixel (x, y) da tela está, lido como PSMCT32, no texel
 * (x XOR 32, y XOR 16). O PSMT8H tem o arranjo do PSMCT32 e lê os bits 31..24 (8.3.1): o índice da paleta é o byte de cima
 * do Z. Por isso a tela vai em sprites de 32 x 16 pixels, cada um com o UV trocado.
 * Só na tela de 32 bits (o PSMZ32 e o alfa de 8 bits da tela); na de 16, a profundidade de campo fica a de camadas. */

static int s_dof_modo; /* 0 = as camadas pelo teste de Z; 1 = o Z lido como textura */

int Efeitos_ProfundidadeModo(int modo)
{
#ifdef PS2_TELA16
    (void)modo;
    s_dof_modo = 0;
#else
    s_dof_modo = modo == 1 && s_dof_clut >= 0 ? 1 : 0;
#endif
    return s_dof_modo;
}

#ifndef PS2_TELA16
static u32 s_dof_tab[256] __attribute__((aligned(64)));

/* a posição do índice i na paleta de 256 cores na ordem CSM1 (as cores 8..15 e 16..23 de cada 32 trocadas) */
static int Csm1(int i) { return (i & ~0x18) | ((i & 0x08) << 1) | ((i & 0x10) >> 1); }

/* o alfa (0..128) de cada valor do byte de cima do Z: a distância do meio da faixa dele pela projeção; antes do foco 0,
 * depois do fim 128 e o fundo (Z 0 e o que não volta distância) 128 */
static void TabelaDof(const float *vs, float foco, float fim)
{
    for (int i = 0; i < 256; i++) {
        float d = i == 0 ? -1.0f : Efeitos_DistanciaDoZ(vs, ((u32)i << 24) | 0x800000u);
        float a = d < 0.0f ? 1.0f : (d - foco) / (fim - foco);
        if (a < 0.0f) a = 0.0f;
        if (a > 1.0f) a = 1.0f;
        s_dof_tab[Csm1(i)] = (u32)(a * 128.0f + 0.5f) << 24;
    }
}

/* o alfa que a paleta dá a um Z (para o teste) */
static int AlfaDof(u32 z) { return (int)(s_dof_tab[Csm1((int)(z >> 24))] >> 24); }

#define DOFZ_TILE_L 32
#define DOFZ_TILE_A 16

static qword_t *ProfundidadeZ(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs, float foco, float fim)
{
    if (s_peq < 0 || s_dof_clut < 0) return q;
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    TabelaDof(vs, foco, fim);
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    /* 1. a tela para a imagem pequena (a média do bilinear), como nas camadas */
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(0, GS_REG_TEXFLUSH);
    R(GS_SET_FRAME(s_peq >> 11, 192 >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, EFEITOS_BLOOM_L - 1, 0, EFEITOS_BLOOM_A - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(tela->address >> 6, w >> 6, tela->psm, Log2Acima(w), Log2Acima(h), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(w << 4, h << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + EFEITOS_BLOOM_L) << 4, (oy + EFEITOS_BLOOM_A) << 4, 0), GS_REG_XYZ2);
    /* 2. a paleta para a VRAM (o caminho host -> local: BITBLTBUF, TRXPOS, TRXREG e TRXDIR, depois o IMAGE) */
    R(GS_SET_BITBLTBUF(0, 0, 0, s_dof_clut >> 6, 1, GS_PSM_32), GS_REG_BITBLTBUF);
    R(GS_SET_TRXPOS(0, 0, 0, 0, 0), GS_REG_TRXPOS);
    R(GS_SET_TRXREG(16, 16), GS_REG_TRXREG);
    R(GS_SET_TRXDIR(0), GS_REG_TRXDIR);
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q->dw[0] = GIF_SET_TAG(64, 1, 0, 0, GIF_FLG_IMAGE, 0);
    q->dw[1] = 0;
    q++;
    memcpy(q, s_dof_tab, sizeof s_dof_tab);
    q += 64;
    /* 3. o alfa da tela pelo Z: o zbuffer lido como PSMT8H (o byte de cima) pela paleta (DECAL com o alfa da paleta); só o
     *    alfa da tela é gravado (FBMSK = os 24 bits da cor) */
    tag = q++;
    n = 0;
    R(0, GS_REG_TEXFLUSH);
    R(GS_SET_FRAME(tela->address >> 11, w >> 6, tela->psm, 0x00FFFFFFu), GS_REG_FRAME_1);
    R(GS_SET_SCISSOR(0, w - 1, 0, h - 1), GS_REG_SCISSOR_1);
    R(GS_SET_TEX0(z->address >> 6, w >> 6, GS_PSM_8H, Log2Acima(w), Log2Acima(h), 1, 1, s_dof_clut >> 6, GS_PSM_32, 0, 0, 1), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    /* os sprites de 32 x 16 em REGLIST (UV, XYZ2, UV, XYZ2: 2 qwords cada) */
    int tl = (w + DOFZ_TILE_L - 1) / DOFZ_TILE_L, ta = (h + DOFZ_TILE_A - 1) / DOFZ_TILE_A;
    q->dw[0] = GIF_SET_TAG(tl * ta, 1, 0, 0, GIF_FLG_REGLIST, 4);
    q->dw[1] = (u64)GS_REG_UV | ((u64)GS_REG_XYZ2 << 4) | ((u64)GS_REG_UV << 8) | ((u64)GS_REG_XYZ2 << 12);
    q++;
    for (int ty = 0; ty < ta; ty++)
        for (int tx = 0; tx < tl; tx++) {
            int x = tx * DOFZ_TILE_L, y = ty * DOFZ_TILE_A, u = x ^ 32, v = y ^ 16;
            q->dw[0] = GS_SET_UV(u << 4, v << 4);
            q->dw[1] = GS_SET_XYZ((ox + x) << 4, (oy + y) << 4, 0);
            q++;
            q->dw[0] = GS_SET_UV((u + DOFZ_TILE_L) << 4, (v + DOFZ_TILE_A) << 4);
            q->dw[1] = GS_SET_XYZ((ox + x + DOFZ_TILE_L) << 4, (oy + y + DOFZ_TILE_A) << 4, 0);
            q++;
        }
    /* 4. a imagem pequena esticada (borrada) por cima: (Cs - Cd) * Ad + Cd, o alfa da tela guardado (FBMSK = o alfa) */
    tag = q++;
    n = 0;
    R(0, GS_REG_TEXFLUSH);
    R(GS_SET_FRAME(tela->address >> 11, w >> 6, tela->psm, 0xFF000000u), GS_REG_FRAME_1);
    R(GS_SET_TEX0(s_peq >> 6, 192 >> 6, tela->psm, Log2Acima(EFEITOS_BLOOM_L), Log2Acima(EFEITOS_BLOOM_A), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
    R(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_ALPHA(0, 1, 1, 1, 0), GS_REG_ALPHA_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_UV(0, 0), GS_REG_UV);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    R(GS_SET_UV(EFEITOS_BLOOM_L << 4, EFEITOS_BLOOM_A << 4), GS_REG_UV);
    R(GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_FRAME(tela->address >> 11, w >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}
#endif

int Efeitos_TesteProfundidadeZ(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                               char *msg, int max)
{
#ifdef PS2_TELA16
    (void)tela;
    (void)z;
    (void)vs;
    (void)ler;
    snprintf(msg, (size_t)max, "a tela de 16 bits nao tem o PSMZ32 nem o alfa de 8 bits: a profundidade de campo fica a de camadas");
    return -1;
#else
    if (s_peq < 0 || s_dof_clut < 0) {
        snprintf(msg, (size_t)max, "a imagem pequena ou a paleta nao coube na VRAM");
        return 0;
    }
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    /* o pacote num bloco próprio (só neste teste de boot, liberado no fim): montado no rascunho da arena, o RWTXDTELA da
     * rodada 480p com o anel forçado saía preto depois dele (medido no Play!; a causa não foi achada: ver a DT-105) */
    qword_t *pac = (qword_t *)memalign(64, 1500 * 16);
    if (!pac) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    qword_t *q = pac, *tag = q++;
    int n = 0;
    /* 3 blocos com listras brancas de 2 pixels a cada 4: a 2 m (x 296..344), a 12 m (356..404) e a 40 m (416..464), em
     * y 110..160 (cruzam 2 sprites de 16 de altura e vários de 32 de largura: um UV errado leria o Z do vizinho) */
    const float dist[3] = { 2.0f, 12.0f, 40.0f };
    u32 zb[3];
    for (int k = 0; k < 3; k++) zb[k] = Efeitos_ZDaDistancia(vs, dist[k]);
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 0), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ(ox << 4, (oy + 90) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + w) << 4, (oy + 176) << 4, 0), GS_REG_XYZ2);
    for (int k = 0; k < 3; k++) {
        R(GS_SET_XYZ((ox + 296 + 60 * k) << 4, (oy + 110) << 4, zb[k]), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + 344 + 60 * k) << 4, (oy + 160) << 4, zb[k]), GS_REG_XYZ2);
    }
    R(GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ);
    for (int k = 0; k < 3; k++)
        for (int x = 300; x < 340; x += 4) {
            R(GS_SET_XYZ((ox + x + 60 * k) << 4, (oy + 110) << 4, zb[k]), GS_REG_XYZ2);
            R(GS_SET_XYZ((ox + x + 2 + 60 * k) << 4, (oy + 160) << 4, zb[k]), GS_REG_XYZ2);
        }
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = ProfundidadeZ(q, tela, z, vs, 5.0f, 30.0f);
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
    free(pac);
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    ler(tela, lido, 0, 104, w, 64);
    /* o alfa de cada pixel das linhas 110..159 (os blocos e o fundo entre eles) contra o da paleta para o Z dele */
    int errados = 0, conferidos = 0, a_bloco[3] = { -1, -1, -1 };
    for (int y = 110; y < 160; y++)
        for (int x = 280; x < 480; x++) {
            int k = -1;
            for (int b = 0; b < 3; b++)
                if (x >= 296 + 60 * b && x < 344 + 60 * b) k = b;
            int esp = k >= 0 ? AlfaDof(zb[k]) : 128;
            int a = (int)(lido[(y - 104) * w + x] >> 24);
            if (k >= 0 && y == 130 && x == 320 + 60 * k) a_bloco[k] = a;
            conferidos++;
            if (a != esp) errados++;
        }
    /* o contraste das listras na linha do meio (o maior salto de vermelho entre vizinhos) em cada bloco */
    int c[3] = { 0, 0, 0 };
    for (int k = 0; k < 3; k++)
        for (int x = 300 + 60 * k; x < 338 + 60 * k; x++) {
            int a = (int)(lido[32 * w + x] & 0xFF), b = (int)(lido[32 * w + x + 1] & 0xFF);
            if (abs(a - b) > c[k]) c[k] = abs(a - b);
        }
    free(lido);
    /* os degraus da paleta entre o foco e o fim (as camadas dão 8) */
    int degraus = 0, antes = -1;
    for (int i = 1; i <= 128; i++) {
        int a = AlfaDof((u32)i << 24);
        if (a > 0 && a < 128 && a != antes) degraus++;
        antes = a;
    }
    int ok = voltas < 20000000 && errados == 0 && c[0] >= 150 && c[2] <= 60 && c[1] < c[0] && c[1] > c[2] && degraus > EFEITOS_NEBLINA_CAMADAS;
    snprintf(msg, (size_t)max, "o Z como PSMT8H em %dx%d sprites (UV x^32, y^16): alfa de %d pixels, %d errados; alfa %d/%d/%d a 2/12/40 m; listras %d/%d/%d; %d degraus de 5 a 30 m (as camadas: %d)",
             (w + DOFZ_TILE_L - 1) / DOFZ_TILE_L, (h + DOFZ_TILE_A - 1) / DOFZ_TILE_A, conferidos, errados, a_bloco[0], a_bloco[1], a_bloco[2], c[0], c[1], c[2],
             degraus, EFEITOS_NEBLINA_CAMADAS);
    return ok;
#endif
}

qword_t *Efeitos_DesenharProfundidade(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs)
{
    if (!s_dof_ligada) return q;
#ifndef PS2_TELA16
    if (s_dof_modo == 1) return ProfundidadeZ(q, tela, z, vs, s_dof_foco, s_dof_fim);
#endif
    return Profundidade(q, tela, z, vs, s_dof_foco, s_dof_fim);
}

int Efeitos_TesteProfundidade(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                              char *msg, int max)
{
    if (s_peq < 0) {
        snprintf(msg, (size_t)max, "a imagem pequena nao coube na VRAM");
        return 0;
    }
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    static qword_t pac[200] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    int n = 0;
    u32 z_perto = Efeitos_ZDaDistancia(vs, 2.0f), z_longe = Efeitos_ZDaDistancia(vs, 40.0f);
#define R(v, r) (q = AD(q, (v), (r)), n++)
    /* o fundo preto com o Z zerado; um bloco preto a 2 m (x 296..344) e outro a 40 m (x 416..464), com listras brancas
     * de 2 pixels a cada 4 (o padrão mais fino que a imagem pequena de 1/4 não guarda) no mesmo Z de cada bloco */
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 0), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ(ox << 4, (oy + 90) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + w) << 4, (oy + 176) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 296) << 4, (oy + 110) << 4, z_perto), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 344) << 4, (oy + 160) << 4, z_perto), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 416) << 4, (oy + 110) << 4, z_longe), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + 464) << 4, (oy + 160) << 4, z_longe), GS_REG_XYZ2);
    R(GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ);
    for (int x = 300; x < 340; x += 4) {
        R(GS_SET_XYZ((ox + x) << 4, (oy + 110) << 4, z_perto), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + x + 2) << 4, (oy + 160) << 4, z_perto), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + x + 120) << 4, (oy + 110) << 4, z_longe), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + x + 122) << 4, (oy + 160) << 4, z_longe), GS_REG_XYZ2);
    }
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = Profundidade(q, tela, z, vs, 5.0f, 30.0f);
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
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    ler(tela, lido, 0, 104, w, 64);
    /* o contraste das listras: o maior salto de vermelho entre vizinhos numa linha do meio, perto (x 300..338) e longe (x 420..458) */
    int c_perto = 0, c_longe = 0;
    for (int x = 300; x < 338; x++) {
        int a = (int)(lido[32 * w + x] & 0xFF), b = (int)(lido[32 * w + x + 1] & 0xFF);
        if (abs(a - b) > c_perto) c_perto = abs(a - b);
        a = (int)(lido[32 * w + x + 120] & 0xFF);
        b = (int)(lido[32 * w + x + 121] & 0xFF);
        if (abs(a - b) > c_longe) c_longe = abs(a - b);
    }
    free(lido);
    int ok = voltas < 20000000 && c_perto >= 150 && c_longe <= 60;
    snprintf(msg, (size_t)max, "foco de 5 a 30 m em %d camadas pelo teste de Z: as listras a 2 m com o contraste %d (nitidas) e as a 40 m com %d (borradas)",
             EFEITOS_NEBLINA_CAMADAS, c_perto, c_longe);
    return ok;
}

static int Efeitos_ZLegivel(void);

int Efeitos_LerZ(const zbuffer_t *z, int largura, int x, int y, u32 *valor)
{
#ifdef PS2_TELA16
    /* o zbuffer de 16 bits pelo leitor próprio (DT-104): o ps2_screenshot contaria 4 bytes por pixel e travaria; a
     * linha passa antes por uma área PSMCT16 (a cópia local -> local), que o leitor lê como uma tela */
    static u16 linha16[1024] __attribute__((aligned(64)));
    if (!Efeitos_ZLegivel() || largura <= 0 || largura > 1024 || x < 0 || x >= largura || y < 0 || s_zcopia < 0) return 0;
    if (!GsLer_LinhaZ16(linha16, z->address / 64, (u32)s_zcopia / 64, largura, y)) return 0;
    *valor = linha16[x];
    return 1;
#else
    static u32 linha[1024] __attribute__((aligned(64)));
    if (largura <= 0 || largura > 1024 || x < 0 || x >= largura || y < 0) return 0;
    ps2_screenshot(linha, z->address / 64, 0, (unsigned)y, (unsigned)largura, 1, GS_PSMZ_32);
    *valor = linha[x];
    return 1;
#endif
}

float Efeitos_DistanciaDoZ(const float *vs, u32 z)
{
    if (z == 0) return -1.0f;
#ifdef PS2_TELA16
    float zn = (float)z / 32767.0f - 1.0f;
#else
    float zn = (float)z / 1073741824.0f - 1.0f;
#endif
    /* zn = cz / cw com cz = -d * vs[10] + vs[14] e cw = -d * vs[11] + vs[15] (a câmera olhando para -z) */
    float den = vs[10] - zn * vs[11];
    if (den == 0.0f) return -1.0f;
    float d = (vs[14] - zn * vs[15]) / den;
    if (d > 0.0f && -d * vs[11] + vs[15] > 0.0f) return d;
    d = -d; /* olhando para +z */
    if (d > 0.0f && d * vs[11] + vs[15] > 0.0f) return d;
    return -1.0f;
}

extern char g_RomVer[]; /* main.c: vazio com a BIOS própria do Play! */

static int Efeitos_ZLegivel(void)
{
#ifdef PS2_TELA16
    /* o Play! não copia nem lê os formatos de Z do GS (a cópia deixa o GS sem desenhar depois): com a BIOS própria dele
     * (sem o rom0:ROMVER), o zbuffer de 16 bits fica sem ler; no PCSX2 e no console, lê (MIRATEST OK, 2026-10-16) */
    return g_RomVer[0] != 0;
#else
    return 1;
#endif
}

int Efeitos_TesteMira(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, char *msg, int max)
{
    if (!Efeitos_ZLegivel()) {
        snprintf(msg, (size_t)max, "a tela de 16 bits no Play!: ele nao le o formato de Z (no PCSX2 e no console le; DT-104)");
        return -1;
    }
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2, cx = w / 2, cy = h / 2;
    static qword_t pac[32] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    int n = 0;
    const float metros = 7.5f;
    u32 zz = Efeitos_ZDaDistancia(vs, metros);
#define R(v, r) (q = AD(q, (v), (r)), n++)
    /* o zbuffer zerado numa faixa e um retângulo de 40x20 no centro com o Z de 7,5 m (o Z gravado, sem teste) */
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 0), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0, 0, 0, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ(ox << 4, (oy + cy - 20) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + w) << 4, (oy + cy + 20) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_RGBAQ(90, 90, 90, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ((ox + cx - 20) << 4, (oy + cy - 10) << 4, zz), GS_REG_XYZ2);
    R(GS_SET_XYZ((ox + cx + 20) << 4, (oy + cy + 10) << 4, zz), GS_REG_XYZ2);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(1, GS_REG_FINISH);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    *(volatile u64 *)0x12001000 = 2;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    int voltas = 0;
    while (!(*(volatile u64 *)0x12001000 & 2) && ++voltas < 20000000)
        ;
    *(volatile u64 *)0x12001000 = 2;
    u32 z_meio = 0, z_fora = 1;
    int ok = Efeitos_LerZ(z, w, cx, cy, &z_meio) && Efeitos_LerZ(z, w, cx - 100, cy, &z_fora);
    float d = Efeitos_DistanciaDoZ(vs, z_meio), f = Efeitos_DistanciaDoZ(vs, z_fora);
    float erro = d > 0.0f ? (d - metros) / metros : 1.0f;
    if (erro < 0.0f) erro = -erro;
    ok = ok && voltas < 20000000 && z_meio == zz && erro < 0.01f && f < 0.0f;
    snprintf(msg, (size_t)max, "o Z do centro lido do zbuffer: %08X (gravado %08X) = %.3f m (esperado 7,5); 100 px ao lado %08X = %s",
             (unsigned)z_meio, (unsigned)zz, (double)d, (unsigned)z_fora, f < 0.0f ? "fundo" : "ERRADO");
    return ok;
}
