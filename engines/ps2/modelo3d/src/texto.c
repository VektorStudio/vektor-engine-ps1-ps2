#include "texto.h"
#include "doutor.h"
#include "dialogo.h" /* F42: os códigos de cor */

#include <kernel.h>
#include <dma.h>
#include <gs_psm.h>
#include <graph.h>
#include <draw.h>
#include <draw2d.h>

static texbuffer_t s_tex;
static clutbuffer_t s_clut;
static int s_pronto, s_meio_x, s_meio_y;

static void Enviar(const void *dados, int largura, int altura, int psm, int endereco, int largura_buffer)
{
    static packet_t *p;
    if (!p) p = packet_init(256, PACKET_NORMAL);
    qword_t *q = p->data;
    q = draw_texture_transfer(q, (void *)dados, largura, altura, psm, endereco, largura_buffer);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
}

int Texto_Iniciar(int largura_tela, int altura_tela, int *bytes)
{
    *bytes = 0;
    s_meio_x = largura_tela / 2;
    s_meio_y = altura_tela / 2;
    if (g_FonteLetrasCount <= 0 || g_FonteLargura <= 0 || g_FonteAltura <= 0) return 0;
    int buf = g_FonteLargura < 64 ? 64 : g_FonteLargura;
    int t = graph_vram_allocate(buf, g_FonteAltura, GS_PSM_8, GRAPH_ALIGN_BLOCK);
    if (t < 0) return 0;
    int c = graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    if (c < 0) return 0;
    Doutor_Vram("fonte", t, graph_vram_size(buf, g_FonteAltura, GS_PSM_8, GRAPH_ALIGN_BLOCK));
    s_tex.address = t;
    s_tex.width = buf;
    s_tex.psm = GS_PSM_8;
    s_tex.info.width = draw_log2(g_FonteLargura);
    s_tex.info.height = draw_log2(g_FonteAltura);
    s_tex.info.components = TEXTURE_COMPONENTS_RGBA; /* o alfa da paleta: 0 no fundo da letra */
    s_tex.info.function = TEXTURE_FUNCTION_MODULATE;
    s_clut.address = c;
    s_clut.psm = GS_PSM_32;
    s_clut.storage_mode = CLUT_STORAGE_MODE1;
    s_clut.start = 0;
    s_clut.load_method = CLUT_LOAD;
    Enviar(g_FonteTex, g_FonteLargura, g_FonteAltura, GS_PSM_8, t, buf);
    Enviar(g_FonteClut, 16, 16, GS_PSM_32, c, 64);
    *bytes = (graph_vram_size(buf, g_FonteAltura, GS_PSM_8, GRAPH_ALIGN_BLOCK) + graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK)) * 4;
    s_pronto = 1;
    return 1;
}

/* o próximo caractere de um texto UTF-8 (1 a 3 bytes); '?' para uma sequência quebrada */
static int Proximo(const unsigned char **p)
{
    const unsigned char *s = *p;
    int c = s[0];
    if (c < 0x80) {
        *p = s + 1;
        return c;
    }
    if ((c & 0xE0) == 0xC0 && (s[1] & 0xC0) == 0x80) {
        *p = s + 2;
        return ((c & 0x1F) << 6) | (s[1] & 0x3F);
    }
    if ((c & 0xF0) == 0xE0 && (s[1] & 0xC0) == 0x80 && (s[2] & 0xC0) == 0x80) {
        *p = s + 3;
        return ((c & 0x0F) << 12) | ((s[1] & 0x3F) << 6) | (s[2] & 0x3F);
    }
    *p = s + 1;
    return '?';
}

static const Ps2Letra *Achar(int code)
{
    int lo = 0, hi = g_FonteLetrasCount - 1;
    while (lo <= hi) {
        int m = (lo + hi) / 2;
        if (g_FonteLetras[m].code == code) return &g_FonteLetras[m];
        if (g_FonteLetras[m].code < code) lo = m + 1;
        else hi = m - 1;
    }
    return code == '?' ? 0 : Achar('?');
}

int Texto_Largura(const char *s)
{
    int w = 0;
    const unsigned char *p = (const unsigned char *)s;
    while (*p && *p != '\n') {
        const Ps2Letra *l = Achar(Proximo(&p));
        if (l) w += l->avanco;
    }
    return w;
}

qword_t *Texto_DesenharCrt(qword_t *q, int x, int y, const char *s, int r, int g, int b)
{
    int ys = y & ~1; /* scanline par: evita flicker interlace 480i */
    q = Texto_Desenhar(q, x, ys + 2, s, 0, 0, 0);
    return Texto_Desenhar(q, x, ys, s, r, g, b);
}

qword_t *Texto_Desenhar(qword_t *q, int x, int y, const char *s, int r, int g, int b)
{
    if (!s_pronto) return q;
    /* o texto passa por cima de tudo (z sempre aceito) e só onde a fonte tem alfa (o fundo da letra é descartado) */
    atest_t at = { .enable = DRAW_ENABLE, .method = ATEST_METHOD_GREATER, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_NEAREST, .min_filter = LOD_MIN_NEAREST, .l = 0, .k = 0.0f };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texturebuffer(q, 0, &s_tex, &s_clut);
    texrect_t rect;
    rect.color.r = (unsigned char)r;
    rect.color.g = (unsigned char)g;
    rect.color.b = (unsigned char)b;
    rect.color.a = 0x80;
    rect.color.q = 1.0f;
    int pen = x, linha = y, n = 0;
    const unsigned char *p = (const unsigned char *)s;
    while (*p && n < TEXTO_MAX_LETRAS) {
        if (*p == '\n') {
            p++;
            pen = x;
            linha += g_FonteLinha;
            continue;
        }
        /* F42: os bytes 1 a 8 trocam a cor (o \c[...] do diálogo; 1 volta à cor pedida); a sombra (a cor 0, 0, 0) fica preta */
        if (*p >= DIALOGO_COR_PADRAO && *p <= DIALOGO_COR_LARANJA) {
            static const unsigned char cores[8][3] = { { 0, 0, 0 },     { 128, 32, 32 },  { 40, 128, 40 },  { 60, 80, 128 },
                                                       { 128, 120, 40 }, { 40, 120, 128 }, { 80, 80, 80 }, { 128, 80, 24 } };
            if (r | g | b) {
                int k = *p - DIALOGO_COR_PADRAO;
                rect.color.r = k ? cores[k][0] : (unsigned char)r;
                rect.color.g = k ? cores[k][1] : (unsigned char)g;
                rect.color.b = k ? cores[k][2] : (unsigned char)b;
            }
            p++;
            continue;
        }
        const Ps2Letra *l = Achar(Proximo(&p));
        if (!l) continue;
        if (l->w > 0 && l->h > 0) {
            int gx = pen + l->xoff, gy = linha + g_FonteAscent + l->yoff;
            rect.v0.x = (float)(gx - s_meio_x);
            rect.v0.y = (float)(gy - s_meio_y);
            rect.v0.z = 0xFFFFFFFFu;
            /* o canto final do draw_rect_textured é o último pixel (ele soma 0,5625; o inicial, -0,4375) */
            rect.v1.x = (float)(gx + l->w - 1 - s_meio_x);
            rect.v1.y = (float)(gy + l->h - 1 - s_meio_y);
            rect.v1.z = 0xFFFFFFFFu;
            rect.t0.u = (float)l->u;
            rect.t0.v = (float)l->v;
            rect.t1.u = (float)(l->u + l->w);
            rect.t1.v = (float)(l->v + l->h);
            q = draw_rect_textured(q, 0, &rect);
            n++;
        }
        pen += l->avanco;
    }
    /* volta os testes do 3D: alfa desligado, z "maior ou igual" */
    at.enable = DRAW_DISABLE;
    zt.method = ZTEST_METHOD_GREATER_EQUAL;
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    return q;
}
