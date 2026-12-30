/* A parte do PS2 da engine 2D (ver tela2d.h): o desenho pelo GS (o SPRITE com textura de 8 bits, o retângulo liso e a
 * fonte do texto.c), o som pelo audsrv e o save pelo cartao.c. */
#include <kernel.h>
#include <stdio.h>
#include <string.h>
#include <dma.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <gs_psm.h>
#include <gs_gp.h>
#include <graph.h>
#include <draw.h>
#include <packet.h>
#include <screenshot.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <audsrv.h>
#include "tela2d.h"
#include "video2d.h"
#include "texto.h"
#include "cartao.h"

#define PACOTE_QW 60000 /* um envio normal do DMA leva até 65535 qwords */

static framebuffer_t s_frame;
static zbuffer_t s_z;
static int s_telas[2], s_mostrando;
static packet_t *s_pac[2];
static int s_ctx, s_tex_atual, s_qw, s_faltou;
static qword_t *s_q, *s_fim;
static int s_ox, s_oy;

typedef struct { int tex, clut, buf, lw, lh; } T2Vram;
static T2Vram s_vram[T2_ATLAS_MAX];

/* manda uma imagem da RAM para a VRAM (pelo GIF, em cadeia), como a engine 3D (mundo.c, Enviar) */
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

static int Log2(int v)
{
    int n = 0;
    while ((1 << n) < v) n++;
    return n;
}

int T2_Iniciar(T2Log log, int *bytes)
{
    int a, subiram = 0, usados = 0;
    dma_channel_initialize(DMA_CHANNEL_GIF, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_GIF);
    s_frame.width = T2_GS_W;
    s_frame.height = T2_GS_H;
    s_frame.mask = 0;
    s_frame.psm = GS_PSM_32;
    s_telas[0] = graph_vram_allocate(T2_GS_W, T2_GS_H, GS_PSM_32, GRAPH_ALIGN_PAGE);
    s_telas[1] = graph_vram_allocate(T2_GS_W, T2_GS_H, GS_PSM_32, GRAPH_ALIGN_PAGE);
    s_frame.address = (unsigned)s_telas[0];
    s_mostrando = s_telas[0];
    /* sem zbuffer: o 2D desenha na ordem (o fundo, as camadas, os objetos, o HUD) */
    memset(&s_z, 0, sizeof s_z);
    s_z.enable = DRAW_DISABLE;
    s_z.method = ZTEST_METHOD_ALLPASS;
    s_z.zsm = GS_ZBUF_32;
    graph_initialize(s_frame.address, T2_GS_W, T2_GS_H, GS_PSM_32, 0, 0);
    {
        packet_t *p = packet_init(16, PACKET_NORMAL);
        qword_t *q = p->data;
        q = draw_setup_environment(q, 0, &s_frame, &s_z);
        q = draw_primitive_xyoffset(q, 0, 2048 - T2_GS_W / 2, 2048 - T2_GS_H / 2);
        q = draw_finish(q);
        dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
        dma_wait_fast();
        packet_free(p);
    }
    s_ox = 2048 - T2_GS_W / 2;
    s_oy = 2048 - T2_GS_H / 2;
    log("PS2ENGINE:INIT_GS_OK %dx%d 32 bits, sem zbuffer (2D, a tela de %dx%d em dobro)", T2_GS_W, T2_GS_H, T2_TELA_W, T2_TELA_H);
    for (a = 0; a < g_Atlas2dCount && a < T2_ATLAS_MAX; a++) {
        const T2Atlas *at = &g_Atlas2d[a];
        int buf = at->w < 64 ? 64 : at->w;
        int t = graph_vram_allocate(buf, at->h, GS_PSM_8, GRAPH_ALIGN_BLOCK);
        if (t < 0) break;
        int c = graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (c < 0) break;
        Enviar(at->tex, at->w, at->h, GS_PSM_8, t, buf);
        Enviar(at->clut, 16, 16, GS_PSM_32, c, 64);
        s_vram[a].tex = t;
        s_vram[a].clut = c;
        s_vram[a].buf = buf;
        s_vram[a].lw = Log2(at->w);
        s_vram[a].lh = Log2(at->h);
        usados += graph_vram_size(buf, at->h, GS_PSM_8, GRAPH_ALIGN_BLOCK) + graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        subiram++;
    }
    int fonte = 0;
    Texto_Iniciar(T2_GS_W, T2_GS_H, &fonte);
    if (bytes) *bytes = usados * 4 + fonte;
    s_pac[0] = packet_init(PACOTE_QW, PACKET_NORMAL);
    s_pac[1] = packet_init(PACOTE_QW, PACKET_NORMAL);
    return subiram;
}

/* ---------- o quadro ---------- */

static int Cabe(int qw)
{
    if (s_q + qw <= s_fim) return 1;
    s_faltou = 1;
    return 0;
}

void T2_Comecar(void)
{
    s_q = s_pac[s_ctx]->data;
    s_fim = s_q + PACOTE_QW - 8;
    s_tex_atual = -1;
    s_faltou = 0;
    /* a tela de trás (FRAME_1) e o teste de alfa desligado */
    s_frame.address = (unsigned)(s_mostrando == s_telas[0] ? s_telas[1] : s_telas[0]);
    s_q->dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
    s_q->dw[1] = GIF_REG_AD;
    s_q++;
    s_q->dw[0] = GS_SET_FRAME(s_frame.address >> 11, s_frame.width >> 6, s_frame.psm, 0);
    s_q->dw[1] = GS_REG_FRAME;
    s_q++;
    s_q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1);
    s_q->dw[1] = GS_REG_TEST;
    s_q++;
    s_q->dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); /* (Cs - Cd) * As + Cd */
    s_q->dw[1] = GS_REG_ALPHA;
    s_q++;
}

void T2_Terminar(void)
{
    s_q = draw_finish(s_q);
    s_qw = (int)(s_q - s_pac[s_ctx]->data);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, s_pac[s_ctx]->data, s_qw, 0, 0);
    draw_wait_finish();
    graph_wait_vsync();
    graph_set_framebuffer_filtered((int)s_frame.address, (int)s_frame.width, (int)s_frame.psm, 0, 0);
    s_mostrando = (int)s_frame.address;
    s_ctx ^= 1;
}

/* DT-451: antes do 1º quadro a tela de desenho é a mostrada (s_telas[0]): o vídeo da engine aparece nela */
void T2_Tela(framebuffer_t **frame, zbuffer_t **z)
{
    *frame = &s_frame;
    *z = &s_z;
}

int T2_Qwords(void) { return s_qw; }
int T2_Faltou(void) { return s_faltou; }

void T2_LerTela(unsigned int *dst, int y, int linhas)
{
    ps2_screenshot(dst, (unsigned)s_mostrando / 64, 0, (unsigned)y, T2_GS_W, (unsigned)linhas, GS_PSM_32);
}

static void Liso(int x0, int y0, int x1, int y1, int r, int g, int b, int alfa)
{
    if (!Cabe(6)) return;
    s_q->dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    s_q->dw[1] = GIF_REG_AD;
    s_q++;
    s_q->dw[0] = GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, alfa < 128 ? 1 : 0, 0, 0, 0, 0);
    s_q->dw[1] = GS_REG_PRIM;
    s_q++;
    s_q->dw[0] = GS_SET_RGBAQ((unsigned)r, (unsigned)g, (unsigned)b, (unsigned)alfa, 0x3F800000);
    s_q->dw[1] = GS_REG_RGBAQ;
    s_q++;
    s_q->dw[0] = GS_SET_XYZ((unsigned)x0 << 4, (unsigned)y0 << 4, 0);
    s_q->dw[1] = GS_REG_XYZ2;
    s_q++;
    s_q->dw[0] = GS_SET_XYZ((unsigned)x1 << 4, (unsigned)y1 << 4, 0);
    s_q->dw[1] = GS_REG_XYZ2;
    s_q++;
}

/* a textura do atlas (TEX0 com a paleta CSM1, o texel mais perto e o teste de alfa cortando a cor 0) */
static void Textura(int atlas)
{
    if (s_tex_atual == atlas || !Cabe(4)) return;
    const T2Vram *v = &s_vram[atlas];
    s_q->dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
    s_q->dw[1] = GIF_REG_AD;
    s_q++;
    s_q->dw[0] = GS_SET_TEX0(v->tex >> 6, v->buf >> 6, GS_PSM_8, v->lw, v->lh, 1, 0, v->clut >> 6, 0, 0, 0, 1);
    s_q->dw[1] = GS_REG_TEX0;
    s_q++;
    s_q->dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    s_q->dw[1] = GS_REG_TEX1;
    s_q++;
    s_q->dw[0] = GS_SET_TEST(1, ATEST_METHOD_GREATER, 0, 0, 0, 0, 1, 1);
    s_q->dw[1] = GS_REG_TEST;
    s_q++;
    s_tex_atual = atlas;
}

/* o retângulo (u0,v0)-(u1,v1) do atlas em (x0,y0)-(x1,y1) da tela do GS; u1 < u0 vira na horizontal */
static void Quadro(int u0, int v0, int u1, int v1, int x0, int y0, int x1, int y1, int alfa)
{
    if (!Cabe(8)) return;
    PACK_GIFTAG(s_q, GIF_SET_TAG(2, 0, 1, GIF_SET_PRIM(PRIM_SPRITE, 0, 1, 0, alfa < 128 ? 1 : 0, 0, 1, 0, 0), GIF_FLG_PACKED, 3),
                (u64)GIF_REG_UV | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
    s_q++;
    for (int c = 0; c < 2; c++) {
        s_q->dw[0] = (u64)((c ? u1 : u0) << 4) | ((u64)((c ? v1 : v0) << 4) << 32);
        s_q->dw[1] = 0;
        s_q++;
        s_q->dw[0] = 0x80 | ((u64)0x80 << 32);
        s_q->dw[1] = 0x80 | ((u64)(unsigned)alfa << 32);
        s_q++;
        s_q->dw[0] = (u64)((c ? x1 : x0) << 4) | ((u64)((c ? y1 : y0) << 4) << 32);
        s_q->dw[1] = 0;
        s_q++;
    }
}

void C2_Bloco(int atlas, int u, int v, int tam, int sx, int sy)
{
    if (atlas < 0 || atlas >= g_Atlas2dCount || sx >= T2_TELA_W || sy >= T2_TELA_H || sx + tam <= 0 || sy + tam <= 0) return;
    Textura(atlas);
    Quadro(u, v, u + tam, v + tam, s_ox + sx * T2_ESCALA, s_oy + sy * T2_ESCALA, s_ox + (sx + tam) * T2_ESCALA, s_oy + (sy + tam) * T2_ESCALA, 128);
}

void C2_Sprite(int atlas, int u, int v, int w, int h, int sx, int sy, int espelho, int pisca)
{
    if (atlas < 0 || atlas >= g_Atlas2dCount) return;
    Textura(atlas);
    int x0 = s_ox + sx * T2_ESCALA, y0 = s_oy + sy * T2_ESCALA, x1 = s_ox + (sx + w) * T2_ESCALA, y1 = s_oy + (sy + h) * T2_ESCALA;
    if (espelho) Quadro(u + w, v, u, v + h, x0, y0, x1, y1, pisca ? 64 : 128);
    else Quadro(u, v, u + w, v + h, x0, y0, x1, y1, pisca ? 64 : 128);
}

void C2_Retangulo(int x, int y, int w, int h, int r, int g, int b)
{
    if (w <= 0 || h <= 0) return;
    Liso(s_ox + x * T2_ESCALA, s_oy + y * T2_ESCALA, s_ox + (x + w) * T2_ESCALA, s_oy + (y + h) * T2_ESCALA, r, g, b, 128);
}

void T2_TextoGs(int x, int y, const char *s, int r, int g, int b)
{
    int n = (int)strlen(s);
    if (!Cabe(TEXTO_QWORDS(n))) return;
    s_q = Texto_Desenhar(s_q, x, y, s, r, g, b);
    s_tex_atual = -1;
}

void C2_Texto(int x, int y, const char *s)
{
    T2_TextoGs(x * T2_ESCALA, y * T2_ESCALA, s, 128, 128, 128);
}

/* ---------- o som ---------- */

extern unsigned char libsd_irx[], audsrv_irx[];
extern unsigned int size_libsd_irx, size_audsrv_irx;
static audsrv_adpcm_t s_amostra[N2S_N];
static int s_som_ok[N2S_N], s_som_pronto;

int T2_Sons(void)
{
    int r = 0, n = 0;
    if (SifExecModuleBuffer(libsd_irx, size_libsd_irx, 0, NULL, &r) < 0 || r < 0) return -1;
    if (SifExecModuleBuffer(audsrv_irx, size_audsrv_irx, 0, NULL, &r) < 0 || r < 0) return -1;
    if (audsrv_init() != 0 || audsrv_adpcm_init() != 0) return -1;
    audsrv_set_volume(MAX_VOLUME);
    FlushCache(0); /* o audsrv manda os dados por DMA ao IOP: tudo na RAM */
    for (int s = 0; s < N2S_N; s++) {
        s_som_ok[s] = audsrv_load_adpcm(&s_amostra[s], (void *)g_Sons2d[s].dados, g_Sons2d[s].tamanho) == 0;
        n += s_som_ok[s];
    }
    s_som_pronto = 1;
    return n;
}

void C2_Som(int som)
{
    if (!s_som_pronto || som < 0 || som >= N2S_N || !s_som_ok[som]) return;
    int canal = audsrv_ch_play_adpcm(-1, &s_amostra[som]);
    if (canal >= 0) audsrv_adpcm_set_volume_and_pan(canal, 80, 0);
}

/* ---------- o save (o cartao.c da engine, na pasta /PS2ENGINE com o ícone) ---------- */

static int s_cartao = -1;

static int Cartao(void)
{
    if (s_cartao < 0) s_cartao = Cartao_Iniciar();
    return s_cartao;
}

int C2_Salvar(const unsigned char *dados, int n)
{
    if (!Cartao()) return 0;
    return Cartao_Salvar("JOGO2D", dados, n) >= 0;
}

int C2_Carregar(unsigned char *dados, int n)
{
    if (!Cartao()) return 0;
    return Cartao_Carregar("JOGO2D", dados, n) == n;
}
