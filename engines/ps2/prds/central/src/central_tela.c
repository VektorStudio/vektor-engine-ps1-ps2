/* Central PRDS: o desenho da tela (ver central_tela.h). */
#include <tamtypes.h>
#include <kernel.h>
#include <timer.h>
#include <string.h>
#include <math.h>
#include <dma.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <graph.h>
#include <draw.h>
#include <packet.h>
#include <screenshot.h>

#include "central_tela.h"

extern const u8 msx[]; /* a fonte 8x8 do scr_printf (libdebug, font.c): 8 bytes por letra, o bit 7 à esquerda */

#define TEX_L 128
#define TEX_A 64
#define PACOTE_QW 6144 /* 96 KB: o quadro inteiro numa ida só */

static qword_t s_pac[PACOTE_QW] __attribute__((aligned(64)));
static qword_t s_cab[64] __attribute__((aligned(64)));
static u32 s_textura[TEX_L * TEX_A] __attribute__((aligned(64)));

static qword_t *s_q, *s_tag, *s_fim;
static int s_estourou;
static int s_tela[2], s_desenho, s_tex;
static u32 s_vram_bytes;
static framebuffer_t s_frame;
static zbuffer_t s_z;
static int s_sema_vsync = -1, s_tratador = -1;
#define MINI_BUF_L 192
#define MEIO_A_RESERVA 256 /* 224 arredondado para páginas de 64 linhas */
#define MINI_A_RESERVA 128 /* 112 arredondado */
static int s_mini = -1, s_meio = -1;
static u16 s_mini_cru[MINI_BUF_L * MINI_A] __attribute__((aligned(64)));
static volatile u32 s_vsyncs;
static u32 s_t0;

/* ------------------------------------------------------------------ o vsync: o tratador só acorda a tela */

static int TratadorVsync(int causa)
{
    (void)causa;
    s_vsyncs++;
    iSignalSema(s_sema_vsync);
    ExitHandler();
    return 0;
}

u32 Tela_Vsyncs(void)
{
    return s_vsyncs;
}

/* ------------------------------------------------------------------ o pacote: A+D com o NLOOP contado no fim */

static void Reg(u64 v, u64 r)
{
    if (s_q >= s_fim) {
        s_estourou = 1;
        return;
    }
    s_q->dw[0] = v;
    s_q->dw[1] = r;
    s_q++;
}

static void Abrir(void)
{
    if (s_q >= s_fim) {
        s_estourou = 1;
        s_tag = 0;
        return;
    }
    s_tag = s_q++;
}

static void Fechar(void)
{
    if (!s_tag) return;
    int n = (int)(s_q - s_tag) - 1;
    s_tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    s_tag->dw[1] = GIF_REG_AD;
    s_tag = 0;
}

/* o tipo da primitiva do GS (o PRIM): 3 triângulos, 4 tira, 6 sprite */
static void Prim(int tipo, int gouraud, int textura, int mistura)
{
    Reg(GS_SET_PRIM(tipo, gouraud, textura, 0, mistura, 0, 1, 0, 0), GS_REG_PRIM);
}

static u64 Cor(u32 rgba)
{
    return GS_SET_RGBAQ(rgba & 0xFF, (rgba >> 8) & 0xFF, (rgba >> 16) & 0xFF, (rgba >> 24) & 0xFF, 0x3F800000);
}

static int Coord(float v)
{
    return (int)((v + 2048.0f) * 16.0f);
}

static void Ponto(float x, float y, u32 rgba)
{
    Reg(Cor(rgba), GS_REG_RGBAQ);
    Reg(GS_SET_XYZ(Coord(x), Coord(y), 0), GS_REG_XYZ2);
}

/* as misturas: normal (Cs - Cd) * As + Cd e somar (Cs - 0) * As + Cd; As = 0x80 é 1,0 */
static void MisturaNormal(void) { Reg(GS_SET_ALPHA(0, 1, 0, 1, 0x80), GS_REG_ALPHA); }
static void MisturaSomar(void) { Reg(GS_SET_ALPHA(0, 2, 0, 1, 0x80), GS_REG_ALPHA); }

static int Limitar(int v, int max)
{
    return v < 0 ? 0 : (v > max ? max : v);
}

static float Limitar01(float v)
{
    return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v);
}

u32 Tela_RGBA(int r, int g, int b, int a)
{
    return (u32)Limitar(r, 255) | ((u32)Limitar(g, 255) << 8) | ((u32)Limitar(b, 255) << 16) | ((u32)Limitar(a, 128) << 24);
}

/* a cor pelo matiz (0..1), com a saturação e o brilho fixos do estilo */
u32 Tela_Matiz(float h, int a)
{
    h = h - floorf(h);
    float r = Limitar01(fabsf(h * 6.0f - 3.0f) - 1.0f), g = Limitar01(2.0f - fabsf(h * 6.0f - 2.0f)),
          b = Limitar01(2.0f - fabsf(h * 6.0f - 4.0f));
    return Tela_RGBA((int)(90.0f + 165.0f * r), (int)(90.0f + 165.0f * g), (int)(90.0f + 165.0f * b), a);
}

/* ------------------------------------------------------------------ a textura: a fonte, os acentos, o brilho, a bolha */

/* os acentos nas duas linhas de cima das minúsculas (a fonte msx deixa as duas livres; o 'i' perde o pingo) */
static const struct {
    char base;
    u8 l0, l1, l7;
} s_acentos[12] = {
    { 'a', 0x10, 0x20, 0 }, { 'a', 0x40, 0x20, 0 }, { 'a', 0x20, 0x50, 0 }, { 'a', 0x68, 0xB0, 0 }, /* á à â ã */
    { 'e', 0x10, 0x20, 0 }, { 'e', 0x20, 0x50, 0 }, { 'i', 0x10, 0x20, 0 },                         /* é ê í */
    { 'o', 0x10, 0x20, 0 }, { 'o', 0x20, 0x50, 0 }, { 'o', 0x68, 0xB0, 0 },                         /* ó ô õ */
    { 'u', 0x10, 0x20, 0 }, { 'c', 0, 0, 0x20 },                                                    /* ú ç */
};

static void Letra(u32 *t, int slot, const u8 *g)
{
    int x0 = (slot % 16) * 8, y0 = (slot / 16) * 8;
    for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++) t[(y0 + y) * TEX_L + x0 + x] = (g[y] & (128 >> x)) ? 0x80808080u : 0u;
}

static void MontarTextura(u32 *t)
{
    memset(t, 0, TEX_L * TEX_A * 4);
    for (int c = 32; c < 128; c++) Letra(t, c - 32, &msx[c * 8]);
    for (int k = 0; k < 12; k++) {
        u8 g[8];
        memcpy(g, &msx[(int)s_acentos[k].base * 8], 8);
        if (s_acentos[k].l0 || s_acentos[k].l1) {
            g[0] = s_acentos[k].l0;
            g[1] = s_acentos[k].l1;
        }
        g[7] |= s_acentos[k].l7;
        Letra(t, 96 + k, g);
    }
    /* o brilho (96..111, 48..63) e a bolha de vidro (112..127, 48..63), 16x16 */
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) {
            float dx = ((float)x - 7.5f) / 7.5f, dy = ((float)y - 7.5f) / 7.5f, d = sqrtf(dx * dx + dy * dy);
            float b = d < 1.0f ? (1.0f - d) * (1.0f - d) : 0.0f;
            t[(48 + y) * TEX_L + 96 + x] = 0x00808080u | ((u32)(b * 128.0f) << 24);
            float hx = dx + 0.35f, hy = dy + 0.35f, h = sqrtf(hx * hx + hy * hy);
            float v = 0.0f;
            if (d < 1.0f) v = 0.12f;
            if (d > 0.72f && d < 1.0f) v = 0.75f;
            if (h < 0.28f) v = 0.95f;
            t[(48 + y) * TEX_L + 112 + x] = 0x00808080u | ((u32)(v * 128.0f) << 24);
        }
}

static void MandarTextura(void)
{
    MontarTextura(s_textura);
    qword_t *q = draw_texture_transfer(s_cab, s_textura, TEX_L, TEX_A, GS_PSM_32, s_tex, TEX_L);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, s_cab, (int)(q - s_cab), 0, 0);
    dma_wait_fast();
}

static void UsarTextura(int filtro)
{
    Reg(GS_SET_TEX0(s_tex / 64, TEX_L / 64, GS_PSM_32, 7, 6, 1, 0, 0, 0, 0, 0, 0), GS_REG_TEX0);
    Reg(GS_SET_TEX1(0, 0, filtro, filtro, 0, 0, 0), GS_REG_TEX1);
    Reg(GS_SET_CLAMP(1, 1, 0, 0, 0, 0), GS_REG_CLAMP);
}

static void CorDe(u32 rgba)
{
    Reg(Cor(rgba), GS_REG_RGBAQ);
}

/* um pedaço da textura num retângulo da tela (sprite com UV em pixels), na cor do último CorDe */
static void Pedaco(float x, float y, float l, float a, int u, int v, int ul, int va)
{
    Reg(GS_SET_UV(u * 16, v * 16), GS_REG_UV);
    Reg(GS_SET_XYZ(Coord(x), Coord(y), 0), GS_REG_XYZ2);
    Reg(GS_SET_UV((u + ul) * 16, (v + va) * 16), GS_REG_UV);
    Reg(GS_SET_XYZ(Coord(x + l), Coord(y + a), 0), GS_REG_XYZ2);
}

/* ------------------------------------------------------------------ o texto (UTF-8 com os acentos do português) */

static int Slot(const unsigned char **p)
{
    unsigned c = **p;
    (*p)++;
    if (c < 0x80) return (c >= 32 && c < 128) ? (int)c - 32 : '?' - 32;
    if (c == 0xC3 && **p) {
        unsigned d = **p;
        (*p)++;
        switch (d) {
        case 0xA1: return 96;  case 0xA0: return 97;  case 0xA2: return 98;  case 0xA3: return 99;
        case 0xA9: return 100; case 0xAA: return 101; case 0xAD: return 102; case 0xB3: return 103;
        case 0xB4: return 104; case 0xB5: return 105; case 0xBA: return 106; case 0xA7: return 107;
        case 0x81: case 0x80: case 0x82: case 0x83: return 'A' - 32;
        case 0x89: case 0x8A: return 'E' - 32;
        case 0x8D: return 'I' - 32;
        case 0x93: case 0x94: case 0x95: return 'O' - 32;
        case 0x9A: return 'U' - 32;
        case 0x87: return 'C' - 32;
        default: return '?' - 32;
        }
    }
    if (c == 0xC2 && **p) { /* o "°" (C2 B0) vira um "o" pequeno; o resto, "?" */
        unsigned d = **p;
        (*p)++;
        return d == 0xB0 ? 'o' - 32 : '?' - 32;
    }
    while ((**p & 0xC0) == 0x80) (*p)++;
    return '?' - 32;
}

#define PASSO 6 /* a letra da msx tem 5 de largura: 6 por letra deixa o texto junto */

int Tela_Largura(const char *s, int esc)
{
    int n = 0;
    const unsigned char *p = (const unsigned char *)s;
    while (*p) {
        Slot(&p);
        n++;
    }
    return n * PASSO * esc;
}

void Tela_Texto(float x, float y, int esc, u32 rgba, const char *s)
{
    const unsigned char *p = (const unsigned char *)s;
    Abrir();
    MisturaNormal();
    UsarTextura(0);
    Prim(6, 0, 1, 1);
    CorDe(rgba);
    while (*p) {
        int k = Slot(&p);
        /* fora da tela não gasta pacote (a faixa que corre embaixo) */
        if (k != 0 && x > -8.0f * (float)esc && x < (float)TELA_L)
            Pedaco(x, y, 8.0f * (float)esc, 8.0f * (float)esc, (k % 16) * 8, (k / 16) * 8, 8, 8);
        x += (float)(PASSO * esc);
    }
    Fechar();
}

void Tela_TextoSombra(float x, float y, int esc, u32 rgba, const char *s)
{
    Tela_Texto(x + (float)esc, y + (float)esc, esc, Tela_RGBA(0, 10, 30, 70), s);
    Tela_Texto(x, y, esc, rgba, s);
}

/* ------------------------------------------------------------------ o vídeo */

int Tela_Ligar(void)
{
    ee_sema_t sem;
    memset(&sem, 0, sizeof sem);
    sem.init_count = 0;
    sem.max_count = 1;
    s_sema_vsync = CreateSema(&sem);
    if (s_sema_vsync < 0) return 0;

    dma_channel_initialize(DMA_CHANNEL_GIF, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_GIF);

    s_frame.width = TELA_L;
    s_frame.height = TELA_A;
    s_frame.mask = 0;
    s_frame.psm = GS_PSM_32;
    s_tela[0] = graph_vram_allocate(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE);
    s_tela[1] = graph_vram_allocate(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE);
    s_tex = graph_vram_allocate(TEX_L, TEX_A, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    /* ES18: a tela pequena do monitor (16 bits; a largura do buffer do GS anda de 64 em 64: 192 para os 160) */
    /* as alturas reservadas em páginas inteiras do formato de 16 bits (64 linhas): com 224 e 112, a área pequena começava
     * dentro da última faixa da grande, e a 2ª passada desenhava por cima do que lia (a cópia dentro da cópia no canto
     * do monitor, no SCPH-90006, 20/11; o PCSX2 não mostrava) */
    s_meio = graph_vram_allocate(MEIO_L, MEIO_A_RESERVA, GS_PSM_16, GRAPH_ALIGN_PAGE); /* a 1ª passada (e o modo alta) */
    s_mini = graph_vram_allocate(MINI_BUF_L, MINI_A_RESERVA, GS_PSM_16, GRAPH_ALIGN_PAGE);
    /* o graph_vram_allocate devolve o endereço em palavras de 32 bits: o fim da última área é o total reservado */
    s_vram_bytes = ((u32)s_mini + (u32)graph_vram_size(MINI_BUF_L, MINI_A_RESERVA, GS_PSM_16, GRAPH_ALIGN_PAGE)) * 4u;
    s_frame.address = (unsigned)s_tela[0];
    /* sem zbuffer de verdade: o teste de Z sempre passa e nada é gravado (mask) */
    s_z.enable = DRAW_ENABLE;
    s_z.mask = 1;
    s_z.method = ZTEST_METHOD_ALLPASS;
    s_z.zsm = GS_ZBUF_32;
    s_z.address = (unsigned)s_tela[1];
    graph_initialize(s_tela[0], TELA_L, TELA_A, GS_PSM_32, 0, 0);
    s_desenho = 1;
    MandarTextura();

    s_tratador = AddIntcHandler(INTC_VBLANK_S, TratadorVsync, 0);
    if (s_tratador < 0) return 0;
    EnableIntc(INTC_VBLANK_S);
    return 1;
}

u32 Tela_VramUsada(void)
{
    return s_vram_bytes;
}

int Tela_Mostrada(void)
{
    return s_tela[s_desenho ^ 1];
}

int Tela_Estourou(void)
{
    return s_estourou;
}

/* Uma passada da redução: a textura (endereço em palavras, largura do buffer em pixels, o formato, o log2 da textura) em
 * src_l x src_a desenhada com o filtro bilinear em dst_l x dst_a no alvo (16 bits). Reduzindo à metade, cada ponto do alvo
 * cai entre 2x2 pixels da fonte e o filtro tira a média deles. */
static qword_t *Reduzir(qword_t *q, int *n, int fonte, int fonte_bw, int fonte_psm, int tw, int th, int src_l, int src_a, int alvo,
                        int alvo_bw, int dst_l, int dst_a)
{
#define AD(v, r) do { q->dw[0] = (v); q->dw[1] = (r); q++; (*n)++; } while (0)
    AD(0, GS_REG_TEXFLUSH); /* a fonte acabou de ser desenhada: o GS esquece o que guardou dela como textura */
    AD(GS_SET_FRAME(alvo / 2048, alvo_bw / 64, GS_PSM_16, 0), GS_REG_FRAME);
    AD(GS_SET_SCISSOR(0, dst_l - 1, 0, dst_a - 1), GS_REG_SCISSOR);
    AD(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST);
    AD(GS_SET_TEX0(fonte / 64, fonte_bw / 64, fonte_psm, tw, th, 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0); /* sem cor por cima (DECAL) */
    AD(GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1);
    AD(GS_SET_CLAMP(1, 1, 0, 0, 0, 0), GS_REG_CLAMP);
    AD(GS_SET_PRIM(6, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    AD(GS_SET_UV(0, 0), GS_REG_UV);
    AD(GS_SET_XYZ(Coord(0.0f), Coord(0.0f), 0), GS_REG_XYZ2);
    AD(GS_SET_UV(src_l * 16, src_a * 16), GS_REG_UV);
    AD(GS_SET_XYZ(Coord((float)dst_l), Coord((float)dst_a), 0), GS_REG_XYZ2);
#undef AD
    return q;
}

int Tela_Miniatura(u16 *dst, int alta, int *largura, int *altura)
{
    if (s_mini < 0 || s_meio < 0) return 0;
    int fonte = s_tela[s_desenho ^ 1]; /* a que a TV mostra (o Tela_Terminar já trocou) */
    qword_t *q = s_cab;
    qword_t *tag = q++;
    int n = 0;
    /* ES18 A: a redução em duas passadas. 640x448 (32 bits; a textura de 1024x512 na conta do GS) para 320x224, e
     * 320x224 (16 bits; 512x256) para 160x112: cada ponto final é a média de 4x4 pixels da tela, sem o serrilhado da
     * redução de uma vez (que só via 2x2 de cada 4x4). O modo alta (B) para na 1ª passada. */
    q = Reduzir(q, &n, fonte, TELA_L, GS_PSM_32, 10, 9, TELA_L, TELA_A, s_meio, MEIO_L, MEIO_L, MEIO_A);
    if (!alta) q = Reduzir(q, &n, s_meio, MEIO_L, GS_PSM_16, 9, 8, MEIO_L, MEIO_A, s_mini, MINI_BUF_L, MINI_L, MINI_A);
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, s_cab, (int)(q - s_cab), 0, 0);
    draw_wait_finish();
    /* a área reduzida volta ao EE (o ps2_screenshot do ps2sdk, como a tela do PRDS3 fazia com a tela inteira) */
    if (alta) {
        ps2_screenshot(dst, (unsigned)s_meio / 64u, 0, 0, MEIO_L, MEIO_A, GS_PSM_16);
        *largura = MEIO_L;
        *altura = MEIO_A;
    } else {
        ps2_screenshot(s_mini_cru, (unsigned)s_mini / 64u, 0, 0, MINI_BUF_L, MINI_A, GS_PSM_16);
        for (int y = 0; y < MINI_A; y++) memcpy(dst + y * MINI_L, s_mini_cru + y * MINI_BUF_L, MINI_L * 2);
        *largura = MINI_L;
        *altura = MINI_A;
    }
    return 1;
}

void Tela_Comecar(void)
{
    s_t0 = cpu_ticks();
    s_frame.address = (unsigned)s_tela[s_desenho];
    s_q = s_pac;
    s_fim = s_pac + PACOTE_QW - 2;
    s_estourou = 0;
    s_q = draw_setup_environment(s_q, 0, &s_frame, &s_z);
    s_q = draw_primitive_xyoffset(s_q, 0, 2048, 2048);
}

u32 Tela_Terminar(void)
{
    s_q = draw_finish(s_q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, s_pac, (int)(s_q - s_pac), 0, 0);
    draw_wait_finish();
    u32 gasto = cpu_ticks() - s_t0;
    /* dorme até o próximo vsync (as outras threads rodam); o PollSema antes tira um sinal velho de um quadro lento */
    PollSema(s_sema_vsync);
    WaitSema(s_sema_vsync);
    graph_set_framebuffer_filtered(s_tela[s_desenho], TELA_L, GS_PSM_32, 0, 0);
    s_desenho ^= 1;
    return gasto;
}

/* ------------------------------------------------------------------ o fundo e os enfeites */

static void Degrade(float t)
{
    float m = 0.5f + 0.5f * sinf(t * 0.15f);
    u32 cima = Tela_RGBA((int)(8.0f + 20.0f * m), (int)(30.0f + 20.0f * m), (int)(90.0f + 40.0f * m), 128);
    u32 baixo = Tela_RGBA(0, (int)(110.0f + 40.0f * m), (int)(150.0f + 30.0f * m), 128);
    Abrir();
    Prim(4, 1, 0, 0);
    Ponto(0, 0, cima);
    Ponto(TELA_L, 0, cima);
    Ponto(0, TELA_A, baixo);
    Ponto(TELA_L, TELA_A, baixo);
    Fechar();
}

/* os raios de luz girando devagar, de cima */
static void Raios(float t)
{
    Abrir();
    MisturaSomar();
    Prim(3, 1, 0, 1);
    for (int i = 0; i < 14; i++) {
        float a = t * 0.08f + (float)i * (6.2831853f / 14.0f), l = 0.09f;
        Ponto(320.0f, -60.0f, Tela_RGBA(140, 220, 255, 26));
        Ponto(320.0f + 900.0f * cosf(a - l), -60.0f + 900.0f * sinf(a - l), Tela_RGBA(140, 220, 255, 0));
        Ponto(320.0f + 900.0f * cosf(a + l), -60.0f + 900.0f * sinf(a + l), Tela_RGBA(140, 220, 255, 0));
    }
    Fechar();
}

/* as ondas de luz atravessando a tela (as fitas da "ethernet wave") */
static void Ondas(float t)
{
    static const float vel[3] = { 0.55f, 0.8f, 0.4f }, fase[3] = { 0.0f, 2.1f, 4.0f }, alt[3] = { 300.0f, 330.0f, 280.0f };
    Abrir();
    MisturaSomar();
    for (int k = 0; k < 3; k++)
        for (int metade = 0; metade < 2; metade++) {
            Prim(4, 1, 0, 1);
            for (int i = 0; i <= 20; i++) {
                float x = (float)i * 32.0f;
                float meio = alt[k] + 34.0f * sinf(x * 0.010f + t * vel[k] + fase[k]) + 12.0f * sinf(x * 0.027f - t * 1.2f);
                float esp = 16.0f + 10.0f * sinf(x * 0.019f + t * 0.7f + (float)k);
                u32 forte = k == 1 ? Tela_RGBA(120, 255, 230, 70) : Tela_RGBA(170, 220, 255, 60), nada = Tela_RGBA(170, 220, 255, 0);
                if (metade == 0) {
                    Ponto(x, meio - esp, nada);
                    Ponto(x, meio, forte);
                } else {
                    Ponto(x, meio, forte);
                    Ponto(x, meio + esp, nada);
                }
            }
        }
    Fechar();
}

/* as bolhas de vidro subindo (a textura da bolha, somando) */
static void Bolhas(float t)
{
    Abrir();
    MisturaSomar();
    UsarTextura(1);
    Prim(6, 0, 1, 1);
    CorDe(Tela_RGBA(170, 230, 255, 70));
    for (int i = 0; i < 32; i++) {
        float vel = 18.0f + (float)((i * 37) % 23);
        float y = (float)TELA_A + 40.0f - fmodf(t * vel + (float)(i * 53), (float)TELA_A + 80.0f);
        float x = fmodf((float)(i * 97), (float)TELA_L) + 14.0f * sinf(t * 0.9f + (float)i);
        float tam = 8.0f + (float)((i * 13) % 14);
        Pedaco(x, y, tam, tam, 112, 48, 16, 16);
    }
    Fechar();
}

void Tela_Fundo(float t)
{
    Degrade(t);
    Raios(t);
    Ondas(t);
    Bolhas(t);
}

/* o anel girando (o logo do PRDS): 12 pedaços com as cores correndo */
void Tela_Anel(float cx, float cy, float t)
{
    Abrir();
    MisturaNormal();
    Prim(3, 1, 0, 1);
    for (int i = 0; i < 12; i++) {
        float a0 = t * 1.4f + (float)i * (6.2831853f / 12.0f), a1 = a0 + 6.2831853f / 12.0f - 0.08f;
        float r0 = 22.0f, r1 = 36.0f;
        float brilho = 0.5f + 0.5f * sinf(t * 4.0f - (float)i * 0.6f);
        u32 c = Tela_Matiz((float)i / 12.0f + t * 0.05f, (int)(60.0f + 68.0f * brilho));
        float x00 = cx + r0 * cosf(a0), y00 = cy + r0 * sinf(a0), x01 = cx + r1 * cosf(a0), y01 = cy + r1 * sinf(a0);
        float x10 = cx + r0 * cosf(a1), y10 = cy + r0 * sinf(a1), x11 = cx + r1 * cosf(a1), y11 = cy + r1 * sinf(a1);
        Ponto(x00, y00, c);
        Ponto(x01, y01, c);
        Ponto(x11, y11, c);
        Ponto(x00, y00, c);
        Ponto(x11, y11, c);
        Ponto(x10, y10, c);
    }
    Fechar();
}

/* o painel de vidro com o brilho em cima */
void Tela_Painel(float x0, float y0, float x1, float y1)
{
    float brilho = (y1 - y0) < 60.0f ? (y1 - y0) * 0.5f : 60.0f;
    Abrir();
    MisturaNormal();
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, Tela_RGBA(200, 235, 255, 34));
    Ponto(x1, y0, Tela_RGBA(200, 235, 255, 34));
    Ponto(x0, y1, Tela_RGBA(120, 190, 230, 14));
    Ponto(x1, y1, Tela_RGBA(120, 190, 230, 14));
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, Tela_RGBA(255, 255, 255, 44));
    Ponto(x1, y0, Tela_RGBA(255, 255, 255, 44));
    Ponto(x0, y0 + brilho, Tela_RGBA(255, 255, 255, 0));
    Ponto(x1, y0 + brilho, Tela_RGBA(255, 255, 255, 0));
    Prim(6, 0, 0, 1);
    Ponto(x0, y0, Tela_RGBA(230, 250, 255, 100));
    Ponto(x1, y0 + 2.0f, Tela_RGBA(230, 250, 255, 100));
    Prim(6, 0, 0, 1);
    Ponto(x0, y1 - 2.0f, Tela_RGBA(0, 20, 50, 60));
    Ponto(x1, y1, Tela_RGBA(0, 20, 50, 60));
    Fechar();
}

/* a barra do item escolhido, pulsando */
void Tela_Barra(float x0, float y0, float x1, float y1, float t)
{
    float p = 0.5f + 0.5f * sinf(t * 5.0f);
    Abrir();
    MisturaNormal();
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, Tela_RGBA(90, 200, 255, (int)(70.0f + 40.0f * p)));
    Ponto(x1, y0, Tela_RGBA(40, 120, 255, (int)(40.0f + 30.0f * p)));
    Ponto(x0, y1, Tela_RGBA(20, 110, 220, (int)(70.0f + 40.0f * p)));
    Ponto(x1, y1, Tela_RGBA(10, 60, 180, (int)(40.0f + 30.0f * p)));
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, Tela_RGBA(255, 255, 255, 60));
    Ponto(x1, y0, Tela_RGBA(255, 255, 255, 30));
    Ponto(x0, (y0 + y1) * 0.5f, Tela_RGBA(255, 255, 255, 6));
    Ponto(x1, (y0 + y1) * 0.5f, Tela_RGBA(255, 255, 255, 2));
    Fechar();
}

void Tela_Retangulo(float x0, float y0, float x1, float y1, u32 rgba)
{
    Abrir();
    MisturaNormal();
    Prim(6, 0, 0, 1);
    Ponto(x0, y0, rgba);
    Ponto(x1, y1, rgba);
    Fechar();
}

void Tela_Medidor(float x0, float y0, float x1, float y1, float cheio, u32 cor)
{
    cheio = Limitar01(cheio);
    float xm = x0 + (x1 - x0) * cheio;
    Abrir();
    MisturaNormal();
    Prim(6, 0, 0, 1);
    Ponto(x0, y0, Tela_RGBA(0, 20, 50, 70));
    Ponto(x1, y1, Tela_RGBA(0, 20, 50, 70));
    if (cheio > 0.0f) {
        Prim(4, 1, 0, 1);
        Ponto(x0, y0, cor | 0x7F000000u);
        Ponto(xm, y0, cor | 0x7F000000u);
        Ponto(x0, y1, (cor & 0x00FFFFFFu) | 0x50000000u);
        Ponto(xm, y1, (cor & 0x00FFFFFFu) | 0x50000000u);
        Prim(4, 1, 0, 1);
        Ponto(x0, y0, Tela_RGBA(255, 255, 255, 70));
        Ponto(xm, y0, Tela_RGBA(255, 255, 255, 70));
        Ponto(x0, (y0 + y1) * 0.5f, Tela_RGBA(255, 255, 255, 0));
        Ponto(xm, (y0 + y1) * 0.5f, Tela_RGBA(255, 255, 255, 0));
    }
    Fechar();
}

void Tela_Led(float x, float y, float tam, u32 rgba)
{
    Abrir();
    MisturaSomar();
    UsarTextura(1);
    Prim(6, 0, 1, 1);
    CorDe(rgba);
    Pedaco(x, y, tam, tam, 96, 48, 16, 16);
    CorDe(Tela_RGBA(230, 255, 240, 110));
    Pedaco(x + tam * 0.25f, y + tam * 0.25f, tam * 0.5f, tam * 0.5f, 96, 48, 16, 16);
    Fechar();
}
