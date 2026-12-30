#include "fundo.h"
#include "disco.h"
#include "lz4.h"
#include "vu1.h"
#include "mundo.h"
#include "efeitos.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <malloc.h>
#include <fcntl.h>
#include <unistd.h>
#include <kernel.h>
#include <dma.h>
#include <graph.h>
#include <gs_psm.h>
#include <gs_gp.h>
#include <gif_tags.h>
#include "quadro.h"
#include "gs_leitor.h"
#include <math.h>

/* o .FND v1 (docs/ps2/FUNDO_PRE_RENDERIZADO.md) */
#define FND_CAB 64
#define FND_PALETA 1024
#define FND_INDICES (FUNDO_L * FUNDO_A)
#define FND_Z16 (FUNDO_L * FUNDO_A * 2)

/* as subidas para a VRAM, já com as GIFTAGs no meio (a VIF1 manda tudo num DIRECT só, sem FLUSH entre a GIFTAG e os
 * dados; uma GIFTAG IMAGE leva até 32767 qwords) */
#define IMG_PEDACO 32767
#define QW_INDICES (FND_INDICES / 16)          /* 17920 */
#define QW_Z (FUNDO_L * FUNDO_A * 4 / 16)      /* 71680 */
#define QW_IMG (6 + QW_INDICES + 6 + 64 + 2)   /* a imagem, a paleta e o TEXFLUSH */
#define QW_ZBUF (6 + QW_Z + 2)                 /* 3 pedaços: 2 GIFTAGs a mais */

typedef struct {
    unsigned char *arq; /* o arquivo inteiro (memalign 64) */
    float pos[3], alvo[3];
} Fundo;

static Fundo s_f[FUNDO_MAX];
static int s_nf;
static FundoCamada s_camadas[FUNDO_CAMADAS_MAX];
static int s_ncamadas;
static qword_t *s_img, *s_z;   /* as subidas (memalign 64), pedidas no primeiro uso */
static int s_tex = -1, s_clut = -1;
static int s_img_de = -1, s_z_de = -1, s_ativo = -1;
#ifdef PS2_DESENHO_VU1
static int s_img_mandar; /* a imagem subiu para o buffer e vai na cadeia do próximo quadro */
#endif
static u32 s_z_end = 0xFFFFFFFFu;

static u32 Le32(const unsigned char *p) { return (u32)p[0] | (u32)p[1] << 8 | (u32)p[2] << 16 | (u32)p[3] << 24; }
static float LeF(const unsigned char *p)
{
    u32 v = Le32(p);
    float f;
    memcpy(&f, &v, 4);
    return f;
}

/* O mesmo com o arquivo já na memória (o buffer passa a ser do fundo.c: memalign(64), liberado no Fundo_Limpar). */
static int Fundo_DeMemoria(unsigned char *buf, int tam, float *pos, float *alvo, char *erro, int max)
{
    if (s_nf >= FUNDO_MAX) {
        snprintf(erro, (size_t)max, "ja ha %d fundos na sala (o maximo)", FUNDO_MAX);
        free(buf);
        return -1;
    }
    if (tam < FND_CAB + FND_PALETA + FND_INDICES || memcmp(buf, "FND1", 4) != 0) {
        snprintf(erro, (size_t)max, "nao e um .FND v1 (%d bytes)", tam);
        free(buf);
        return -1;
    }
    int l = buf[4] | buf[5] << 8, a = buf[6] | buf[7] << 8;
    u32 zb = Le32(buf + 36);
    if (l != FUNDO_L || a != FUNDO_A || (u32)(FND_CAB + FND_PALETA + FND_INDICES) + zb != (u32)tam) {
        snprintf(erro, (size_t)max, "fundo de %dx%d com o Z de %u bytes num arquivo de %d (esperado %dx%d)", l, a, (unsigned)zb, tam, FUNDO_L, FUNDO_A);
        free(buf);
        return -1;
    }
    Fundo *f = &s_f[s_nf];
    f->arq = buf;
    for (int e = 0; e < 3; e++) {
        f->pos[e] = LeF(buf + 8 + 4 * e);
        f->alvo[e] = LeF(buf + 20 + 4 * e);
        if (pos) pos[e] = f->pos[e];
        if (alvo) alvo[e] = f->alvo[e];
    }
    return s_nf++;
}

int Fundo_Carregar(const char *caminho, float *pos, float *alvo, char *erro, int max)
{
    int tam = Disco_Tamanho(caminho);
    unsigned char *buf = 0;
    if (tam > 0) {
        buf = (unsigned char *)memalign(64, (size_t)tam);
        if (buf && Disco_Ler(caminho, buf, tam) != tam) {
            free(buf);
            buf = 0;
        }
    } else {
        /* sem o disco (pelo ps2link ou no emulador): o mesmo caminho no host: do PC */
        char h[160];
        snprintf(h, sizeof h, "host:%s", caminho);
        int fd = open(h, O_RDONLY);
        if (fd >= 0) {
            tam = (int)lseek(fd, 0, SEEK_END);
            lseek(fd, 0, SEEK_SET);
            buf = tam > 0 ? (unsigned char *)memalign(64, (size_t)tam) : 0;
            if (buf && read(fd, buf, (size_t)tam) != tam) {
                free(buf);
                buf = 0;
            }
            close(fd);
        }
    }
    if (!buf) {
        snprintf(erro, (size_t)max, "nao achei %s (nem no disco nem no host:)", caminho);
        return -1;
    }
    return Fundo_DeMemoria(buf, tam, pos, alvo, erro, max);
}

void Fundo_Limpar(void)
{
    Quadro_Esperar(); /* o quadro em voo pode estar lendo o Z de um deles */
    for (int i = 0; i < s_nf; i++) free(s_f[i].arq);
    s_nf = 0;
    s_img_de = s_z_de = s_ativo = -1;
    Fundo_CamadaLimpar();
    /* a sala sem fundo devolve os 1,4 MB de RAM; o próximo Fundo_Usar pede de novo */
    free(s_img);
    free(s_z);
    s_img = s_z = 0;
}

static qword_t *AD(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

/* a GIFTAG A+D de 4 registradores e a subida de l x a pixels em psm para o endereço end (palavras de 32 bits), largura
 * do buffer bw (em 64 pixels); depois as GIFTAGs IMAGE com os dados (que o chamador já pôs no lugar) */
static qword_t *Cabecalho(qword_t *q, u32 end, int bw, int psm, int l, int a)
{
    q->dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, GS_SET_BITBLTBUF(0, 0, 0, end / 64, bw, psm), GS_REG_BITBLTBUF);
    q = AD(q, GS_SET_TRXPOS(0, 0, 0, 0, 0), GS_REG_TRXPOS);
    q = AD(q, GS_SET_TRXREG(l, a), GS_REG_TRXREG);
    q = AD(q, GS_SET_TRXDIR(0), GS_REG_TRXDIR);
    return q;
}

static int Memoria(void)
{
    if (!s_img) s_img = (qword_t *)memalign(64, QW_IMG * 16);
    if (!s_z) s_z = (qword_t *)memalign(64, QW_ZBUF * 16);
    if (!s_img || !s_z) {
        /* sem a RAM, a VRAM nem é pedida (ela não volta) e o pedaço que coube é devolvido */
        free(s_img);
        free(s_z);
        s_img = s_z = 0;
        return 0;
    }
    if (s_tex < 0) s_tex = graph_vram_allocate(FUNDO_L, FUNDO_A, GS_PSM_8, GRAPH_ALIGN_PAGE);
    if (s_tex >= 0 && s_clut < 0) s_clut = graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    return s_img && s_z && s_tex >= 0 && s_clut >= 0;
}

/* a imagem: os índices e a paleta (na ordem do CSM1: em cada 32 cores, as de 8 a 15 trocam com as de 16 a 23) */
static void MontarImagem(const unsigned char *arq)
{
    qword_t *q = Cabecalho(s_img, (u32)s_tex, FUNDO_L / 64, GS_PSM_8, FUNDO_L, FUNDO_A);
    q->dw[0] = GIF_SET_TAG(QW_INDICES, 0, 0, 0, GIF_FLG_IMAGE, 0);
    q->dw[1] = 0;
    q++;
    memcpy(q, arq + FND_CAB + FND_PALETA, FND_INDICES);
    q += QW_INDICES;
    q = Cabecalho(q, (u32)s_clut, 1, GS_PSM_32, 16, 16);
    q->dw[0] = GIF_SET_TAG(64, 0, 0, 0, GIF_FLG_IMAGE, 0);
    q->dw[1] = 0;
    q++;
    u32 *pal = (u32 *)q;
    for (int i = 0; i < 256; i++) pal[(i & 0xE7) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)] = Le32(arq + FND_CAB + 4 * i);
    q += 64;
    q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, 0, GS_REG_TEXFLUSH);
}

/* o Z: o u16 do arquivo << 15, em 3 pedaços de até 32767 qwords, cada um com a sua GIFTAG IMAGE. O u16 é descomprimido
 * no fim do próprio s_z e expandido para a frente: o pixel i escrito acaba antes do u16 i+1 ainda não lido (os
 * cabeçalhos cabem nos 8 qwords da frente). Sem os 560 KB à parte: com a rede e o https o memalign deles falhava e o Z
 * não subia (o FUNDOTEST do gate da junção, 29/11) */
static int MontarZ(const unsigned char *arq, const zbuffer_t *z)
{
    u16 *z16 = (u16 *)((unsigned char *)(s_z + QW_ZBUF) - FND_Z16);
    u32 zb = Le32(arq + 36);
    if (Lz4_Descomprimir(arq + FND_CAB + FND_PALETA + FND_INDICES, (int)zb, (unsigned char *)z16, FND_Z16) != FND_Z16) return 0;
    qword_t *q = Cabecalho(s_z, z->address, FUNDO_L / 64, GS_PSMZ_32 | (z->zsm & 0xF), FUNDO_L, FUNDO_A);
    int feito = 0, total = FUNDO_L * FUNDO_A;
    while (feito < total) {
        int n = (total - feito) / 4 > IMG_PEDACO ? IMG_PEDACO : (total - feito) / 4;
        q->dw[0] = GIF_SET_TAG(n, feito + n * 4 >= total, 0, 0, GIF_FLG_IMAGE, 0);
        q->dw[1] = 0;
        q++;
        u32 *d = (u32 *)q;
        for (int i = 0; i < n * 4; i++) d[i] = (u32)z16[feito + i] << 15;
        q += n;
        feito += n * 4;
    }
    s_z_end = z->address;
    return 1;
}

int Fundo_Usar(int id, const zbuffer_t *z)
{
#ifdef PS2_DESENHO_VU1
    /* o Z do arquivo é o do zbuffer de 32 bits (a tela de 16 bits tem outro Z: o fundo não vale nela) */
    if (id < 0 || id >= s_nf || z->zsm != GS_ZBUF_32) {
        s_ativo = -1;
        return 0;
    }
    if (id != s_z_de || id != s_img_de || z->address != s_z_end) {
        if (!Memoria()) {
            s_ativo = -1;
            return 0;
        }
        Quadro_Esperar(); /* o quadro em voo ainda pode estar lendo a imagem e o Z de antes */
        if (id != s_img_de) {
            MontarImagem(s_f[id].arq);
            s_img_de = id;
            s_img_mandar = 1;
        }
        if (!MontarZ(s_f[id].arq, z)) {
            s_ativo = s_z_de = -1;
            return 0;
        }
        s_z_de = id;
        FlushCache(0);
    }
    s_ativo = id;
    return 1;
#else
    (void)id;
    (void)z;
    return 0;
#endif
}

void Fundo_Enviar(void)
{
#ifdef PS2_DESENHO_VU1
    if (s_ativo < 0) return;
    if (s_img_mandar) {
        Vu1_Direto(s_img, QW_IMG);
        s_img_mandar = 0;
    }
    Vu1_Direto(s_z, QW_ZBUF);
#endif
}

/* a imagem na tela em faixas de 32 pixels (o cache de textura do GS anda melhor que num quadrado só), sem gravar o Z
 * (o ZTST ALWAYS com o ZMSK), e o ZBUF e o TEST de volta */
static qword_t *Imagem(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z)
{
    int ox = 2048 - (int)frame->width / 2, oy = 2048 - (int)frame->height / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_TEX0((u32)s_tex / 64, FUNDO_L / 64, GS_PSM_8, 10, 9, 0, 1, (u32)s_clut / 64, 0, 0, 0, 1), GS_REG_TEX0_1);
    R(GS_SET_TEX1(1, 0, 0, 0, 0, 0, 0), GS_REG_TEX1_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0x80, 0x80, 0x80, 0x80, 0x3F800000), GS_REG_RGBAQ);
    for (int x = 0; x < FUNDO_L; x += 32) {
        R(GS_SET_UV(x << 4, 0), GS_REG_UV);
        R(GS_SET_XYZ((u32)(ox + x) << 4, (u32)oy << 4, 0), GS_REG_XYZ2);
        R(GS_SET_UV((x + 32) << 4, FUNDO_A << 4), GS_REG_UV);
        R(GS_SET_XYZ((u32)(ox + x + 32) << 4, (u32)(oy + FUNDO_A) << 4, 0), GS_REG_XYZ2);
    }
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return draw_enable_tests(q, 0, (zbuffer_t *)z); /* os testes de sempre, como depois do draw_clear */
}

qword_t *Fundo_Desenhar(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z)
{
    return s_ativo >= 0 ? Imagem(q, frame, z) : q;
}

/* ------------------------------------------------------------------ Camadas animadas sobre o fundo (zero malloc) */

static u32 ZDe(float d);

static int ClampByte(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }

void Fundo_CamadaLimpar(void)
{
    memset(s_camadas, 0, sizeof(s_camadas));
    s_ncamadas = 0;
}

int Fundo_CamadaAdd(float x, float y, float w, float h, float z_metros,
                    int r, int g, int b, int a, int modo,
                    float scroll_x, float scroll_y, float flicker_hz, float pulse_amp, int z_teste)
{
    if (s_ncamadas >= FUNDO_CAMADAS_MAX || w <= 0.0f || h <= 0.0f) return -1;
    int id = s_ncamadas++;
    FundoCamada *c = &s_camadas[id];
    memset(c, 0, sizeof(*c));
    c->ativo = 1;
    c->z_teste = z_teste ? 1 : 0;
    c->x = x;
    c->y = y;
    c->w = w;
    c->h = h;
    c->z_metros = z_metros < 1.0f ? 1.0f : (z_metros > 1999.0f ? 1999.0f : z_metros);
    c->r = (unsigned char)ClampByte(r);
    c->g = (unsigned char)ClampByte(g);
    c->b = (unsigned char)ClampByte(b);
    c->a = (unsigned char)ClampByte(a > 128 ? 128 : a);
    c->modo = (modo >= 0 && modo <= 2) ? modo : 0;
    c->scroll_x = scroll_x;
    c->scroll_y = scroll_y;
    c->flicker_hz = flicker_hz < 0.0f ? 0.0f : flicker_hz;
    c->pulse_amp = pulse_amp < 0.0f ? 0.0f : (pulse_amp > 1.0f ? 1.0f : pulse_amp);
    return id;
}

void Fundo_CamadaAtiva(int id, int ativo)
{
    if (id < 0 || id >= s_ncamadas) return;
    s_camadas[id].ativo = ativo ? 1 : 0;
}

int Fundo_CamadaCont(void) { return s_ncamadas; }

void Fundo_CamadaPasso(float dt_seg)
{
    if (dt_seg <= 0.0f || dt_seg > 0.25f) return;
    for (int i = 0; i < s_ncamadas; i++) {
        FundoCamada *c = &s_camadas[i];
        if (!c->ativo) continue;
        c->tempo += dt_seg;
        c->fase_x += c->scroll_x * dt_seg;
        c->fase_y += c->scroll_y * dt_seg;
        while (c->fase_x >= (float)FUNDO_L) c->fase_x -= (float)FUNDO_L;
        while (c->fase_x <= -(float)FUNDO_L) c->fase_x += (float)FUNDO_L;
        while (c->fase_y >= (float)FUNDO_A) c->fase_y -= (float)FUNDO_A;
        while (c->fase_y <= -(float)FUNDO_A) c->fase_y += (float)FUNDO_A;
    }
}

static unsigned char AlphaAnimado(const FundoCamada *c)
{
    float mul = 1.0f;
    if (c->pulse_amp > 0.001f) {
        float s = sinf(c->tempo * 6.2831853f * (c->flicker_hz > 0.0f ? c->flicker_hz : 0.75f));
        mul *= 1.0f - c->pulse_amp * (0.5f - 0.5f * s);
    } else if (c->flicker_hz > 0.0f) {
        /* piscar tipo neon: liga/desliga deterministico com micro-oscilacao */
        float ph = c->tempo * c->flicker_hz;
        float frac = ph - (float)(int)ph;
        mul *= (frac < 0.72f) ? 1.0f : 0.30f;
    }
    int v = (int)((float)c->a * mul);
    return (unsigned char)(v < 0 ? 0 : (v > 128 ? 128 : v));
}

qword_t *Fundo_DesenharCamadas(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z)
{
    if (s_ativo < 0 || s_ncamadas <= 0) return q;
    int ox = 2048 - (int)frame->width / 2, oy = 2048 - (int)frame->height / 2;
    int algum = 0;
    for (int i = 0; i < s_ncamadas; i++) if (s_camadas[i].ativo) { algum = 1; break; }
    if (!algum) return q;

    Fundo_CamadaPasso(1.0f / 60.0f);

    qword_t *tag = q++;
    int n = 0;
#define RC(v, r) (q = AD(q, (v), (r)), n++)
    /* Nao sobrescreve o zbuffer (ZMSK=1) */
    RC(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    for (int i = 0; i < s_ncamadas; i++) {
        const FundoCamada *c = &s_camadas[i];
        if (!c->ativo) continue;
        unsigned char al = AlphaAnimado(c);
        if (al == 0) continue;
        /* modo 0 = normal (Cs*As + Cd*(1-As)), 1 = aditivo (Cs*As + Cd), 2 = subtrativo (Cd - Cs*As) */
        if (c->modo == 1)      RC(GS_SET_ALPHA(0, 2, 0, 1, 0), GS_REG_ALPHA_1);
        else if (c->modo == 2) RC(GS_SET_ALPHA(1, 0, 0, 2, 0), GS_REG_ALPHA_1);
        else                   RC(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);

        RC(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, c->z_teste ? 2 : 1), GS_REG_TEST_1); /* 2=GEQUAL, 1=ALLPASS */
        RC(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM);
        RC(GS_SET_RGBAQ(c->r, c->g, c->b, al, 0x3F800000), GS_REG_RGBAQ);

        int x0 = (int)(c->x + c->fase_x);
        int y0 = (int)(c->y + c->fase_y);
        int x1 = x0 + (int)c->w;
        int y1 = y0 + (int)c->h;
        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (x1 > (int)frame->width) x1 = (int)frame->width;
        if (y1 > (int)frame->height) y1 = (int)frame->height;
        if (x1 > x0 && y1 > y0) {
            u32 gz = c->z_teste ? ZDe(c->z_metros) : 0u;
            RC(GS_SET_XYZ((u32)(ox + x0) << 4, (u32)(oy + y0) << 4, gz), GS_REG_XYZ2);
            RC(GS_SET_XYZ((u32)(ox + x1) << 4, (u32)(oy + y1) << 4, gz), GS_REG_XYZ2);
        }
    }
    RC(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);
    RC(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
#undef RC
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return draw_enable_tests(q, 0, (zbuffer_t *)z);
}

int Fundo_CamadaTeste(char *msg, int max)
{
    Fundo_CamadaLimpar();
    int id0 = Fundo_CamadaAdd(10.0f, 20.0f, 120.0f, 60.0f, 4.0f, 255, 80, 40, 96, 1, 30.0f, 0.0f, 2.0f, 0.5f, 1);
    int id1 = Fundo_CamadaAdd(0.0f, 300.0f, 640.0f, 100.0f, 8.0f, 180, 200, 220, 48, 0, 10.0f, 0.0f, 0.0f, 0.25f, 1);
    int ok_add = (id0 == 0 && id1 == 1 && Fundo_CamadaCont() == 2);
    unsigned char a0 = AlphaAnimado(&s_camadas[0]);
    Fundo_CamadaPasso(0.25f);
    float fx = s_camadas[0].fase_x;
    Fundo_CamadaPasso(0.25f);
    unsigned char a1 = AlphaAnimado(&s_camadas[0]);
    int ok_anim = (fx > 7.0f && fx < 8.0f && a0 != a1);
    Fundo_CamadaAtiva(id1, 0);
    int ok_toggle = (s_camadas[1].ativo == 0);
    int ok_lim = 1;
    for (int i = 0; i < FUNDO_CAMADAS_MAX; i++) (void)Fundo_CamadaAdd(0, 0, 8, 8, 5, 128, 128, 128, 64, 0, 0, 0, 0, 0, 0);
    if (Fundo_CamadaCont() != FUNDO_CAMADAS_MAX) ok_lim = 0;
    Fundo_CamadaLimpar();
    int ok = ok_add && ok_anim && ok_toggle && ok_lim && Fundo_CamadaCont() == 0;
    int fx10 = (int)(fx * 10.0f);
    if (msg) snprintf(msg, (size_t)max, "add=%d anim=%d(fx=%d.%d a=%u->%u) toggle=%d max=%d",
                      ok_add, ok_anim, fx10 / 10, fx10 < 0 ? (-fx10) % 10 : fx10 % 10,
                      (unsigned)a0, (unsigned)a1, ok_toggle, FUNDO_CAMADAS_MAX);
    return ok;
}

/* ------------------------------------------------------------------ FUNDOTEST */

static void EnviarGif(const qword_t *d, int qw)
{
    while (qw > 0) {
        int n = qw > 32768 ? 32768 : qw;
        dma_channel_send_normal(DMA_CHANNEL_GIF, (void *)d, n, 0, 0);
        dma_wait_fast();
        d += n;
        qw -= n;
    }
}

/* o Z do GS de um ponto a d metros na frente da câmera (a conta do Efeitos_ZDaDistancia com a view_screen da engine) */
static u32 ZDe(float d) { return (u32)((-(2001.0f / 1999.0f) + 4000.0f / (1999.0f * d) + 1.0f) * 1073741824.0f); }

/* um quadrado verde puro (x 0 a 20, y 210 a 230), sem textura e sem teste de Z, e a leitura do pixel (10, 220): o
 * emulador devolve o que se desenha? (pac: 16 qwords livres) */
static int QuadradoAparece(const framebuffer_t *frame, zbuffer_t *z, qword_t *pac)
{
    int ox = 2048 - FUNDO_L / 2, oy = 2048 - FUNDO_A / 2;
    qword_t *q = pac, *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0x00, 0xFF, 0x00, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ((u32)ox << 4, (u32)(oy + 210) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((u32)(ox + 20) << 4, (u32)(oy + 230) << 4, 0), GS_REG_XYZ2);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = draw_enable_tests(q, 0, z); /* os testes de sempre de volta */
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    static u32 l[64] __attribute__((aligned(64)));
    Tela_Ler(frame, l, 0, 220, 64, 1);
    return (l[10] & 0xFFFFFF) == 0x00FF00u;
}

/* a linha 220 do teste: o azul (x 80 a 120), o quadrado escondido atrás do perto (x 220 a 300), o vermelho na frente do
 * longe (x 340 a 420) e o verde (x 520 a 560); as 4 cores do meio de cada faixa em texto. 1 = leu */
static int Contar(const framebuffer_t *frame, int certos[4], char *linha, int max)
{
    for (int i = 0; i < 4; i++) certos[i] = 0;
    u32 *lido = (u32 *)memalign(64, FUNDO_L * 4 * 2);
    if (!lido) return 0;
    Tela_Ler(frame, lido, 0, 220, FUNDO_L, 2);
    static const int xs[4] = { 100, 260, 380, 540 };
    int k = 0;
    for (int i = 0; i < 4; i++) k += snprintf(linha + k, (size_t)(max - k), " %06X", (unsigned)(lido[xs[i]] & 0xFFFFFF));
    for (int x = 0; x < FUNDO_L; x++) {
        u32 v = lido[x] & 0xFFFFFF;
        int r = (int)(v & 0xFF), g = (int)((v >> 8) & 0xFF), bl = (int)((v >> 16) & 0xFF);
        int e_azul = r < 0x40 && g > 0x30 && g < 0x50 && bl > 0xB0, e_verde = r < 0x40 && g > 0xB0 && bl < 0x50, e_verm = r > 0xE0 && g < 0x20 && bl < 0x20;
        if (x >= 80 && x < 120) certos[0] += e_azul;
        if (x >= 220 && x < 300) certos[1] += e_azul;
        if (x >= 340 && x < 420) certos[2] += e_verm;
        if (x >= 520 && x < 560) certos[3] += e_verde;
    }
    free(lido);
    return 1;
}

int Fundo_Teste(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    if ((int)frame->width != FUNDO_L || (int)frame->height != FUNDO_A) {
        snprintf(msg, (size_t)max, "a tela e de %dx%d (o fundo e de %dx%d)", (int)frame->width, (int)frame->height, FUNDO_L, FUNDO_A);
        return -1;
    }
    if (z->zsm != GS_ZBUF_32) {
        snprintf(msg, (size_t)max, "a tela de 16 bits tem o zbuffer de 16 bits: o fundo (o Z de 32 bits do .FND) nao vale nela");
        return -1;
    }
    /* o emulador sobe imagem para o zbuffer? 4 valores pelo GIF (PSMZ32) no canto do zbuffer, lidos de volta; o Play!
     * devolve outra coisa (medido no gate do porte, 22/11): sem isso não há o que conferir, SKIP com os números */
    {
        static qword_t sonda[8] __attribute__((aligned(64)));
        qword_t *q = Cabecalho(sonda, z->address, FUNDO_L / 64, GS_PSMZ_32 | (z->zsm & 0xF), 4, 1);
        q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_IMAGE, 0);
        q->dw[1] = 0;
        q++;
        u32 *d = (u32 *)q;
        for (int i = 0; i < 4; i++) d[i] = 0x12340000u + (u32)i * 0x1111u;
        q++;
        Quadro_Esperar();
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, sonda, q - sonda, 0, 0);
        dma_wait_fast();
        u32 v = 0;
        if (!Efeitos_LerZ(z, FUNDO_L, 2, 0, &v) || v != 0x12342222u) {
            snprintf(msg, (size_t)max, "o emulador nao sobe imagem para o zbuffer (PSMZ32): gravado 12342222, lido %08X; o fundo precisa disso", (unsigned)v);
            return -1;
        }
    }
    /* o .FND na memória: azul na metade esquerda (a 3 m), verde na direita (a 20 m); o Z num bloco LZ4 de verdade (cada
     * meia linha: 2 bytes literais e uma cópia de 638 com o deslocamento 2; o fim em literais, como o formato pede) */
    int lz = FUNDO_A * 16 + 7;
    int tam = FND_CAB + FND_PALETA + FND_INDICES + lz;
    unsigned char *b = (unsigned char *)memalign(64, (size_t)tam);
    if (!b) {
        snprintf(msg, (size_t)max, "sem os %d KB livres para o .FND de teste neste jogo", tam / 1024);
        return -1;
    }
    memset(b, 0, FND_CAB + FND_PALETA);
    memcpy(b, "FND1", 4);
    b[4] = FUNDO_L & 0xFF, b[5] = FUNDO_L >> 8, b[6] = FUNDO_A & 0xFF, b[7] = FUNDO_A >> 8;
    b[36] = (unsigned char)lz, b[37] = (unsigned char)(lz >> 8), b[38] = (unsigned char)(lz >> 16), b[39] = (unsigned char)(lz >> 24);
    const u32 azul = 0x80C04020u, verde = 0x8040C020u; /* R no byte de baixo */
    memcpy(b + FND_CAB + 4, &azul, 4);
    memcpy(b + FND_CAB + 8, &verde, 4);
    unsigned char *ind = b + FND_CAB + FND_PALETA, *p = ind + FND_INDICES;
    u16 zperto = (u16)(ZDe(3.0f) >> 15), zlonge = (u16)(ZDe(20.0f) >> 15);
    for (int y = 0; y < FUNDO_A; y++)
        for (int x = 0; x < FUNDO_L; x++) ind[y * FUNDO_L + x] = x < FUNDO_L / 2 ? 1 : 2;
    unsigned char *z0 = p;
    for (int y = 0; y < FUNDO_A; y++)
        for (int h = 0; h < 2; h++) {
            u16 v = h ? zlonge : zperto;
            int ultima = y == FUNDO_A - 1 && h == 1;
            int copia = ultima ? 632 : 638; /* a última meia linha deixa 6 bytes para os literais do fim */
            *p++ = (unsigned char)(0x20 | 15); /* 2 literais; a cópia continua em bytes de 255 */
            *p++ = (unsigned char)v;
            *p++ = (unsigned char)(v >> 8);
            *p++ = 2; /* o deslocamento: 2 bytes para trás (o mesmo u16 de novo) */
            *p++ = 0;
            int resto = copia - 4 - 15;
            *p++ = 255, *p++ = 255, *p++ = (unsigned char)(resto - 510);
            if (ultima) {
                *p++ = 0x60; /* os 6 bytes finais em literais */
                for (int k = 0; k < 3; k++) *p++ = (unsigned char)v, *p++ = (unsigned char)(v >> 8);
            }
        }
    lz = (int)(p - z0);
    tam = FND_CAB + FND_PALETA + FND_INDICES + lz;
    b[36] = (unsigned char)lz, b[37] = (unsigned char)(lz >> 8), b[38] = (unsigned char)(lz >> 16), b[39] = (unsigned char)(lz >> 24);
    char erro[96];
    int nf_antes = s_nf, ativo_antes = s_ativo;
    int id = Fundo_DeMemoria(b, tam, 0, 0, erro, sizeof erro);
    if (id < 0) {
        snprintf(msg, (size_t)max, "o .FND de teste recusado: %s", erro);
        return 0;
    }
    int ram_antes = s_img != 0;
    int ok_mem = Memoria();
    if (!ok_mem) {
        /* um jogo sem 1,4 MB de RAM livre (o Farol com tudo carregado) não usa fundos: não é erro do fundo, é falta de
         * lugar; o teste vale no jogo que tem a memória (o modelo3d) */
        snprintf(msg, (size_t)max, "sem os 1,4 MB de RAM livres neste jogo (RAM %s, VRAM tex %d clut %d): o fundo nao cabe aqui", s_img && s_z ? "ok" : "faltou",
                 s_tex, s_clut);
        free(s_f[id].arq);
        s_nf = nf_antes;
        return -1;
    }
    Quadro_Esperar();
    MontarImagem(s_f[id].arq);
    int zok = MontarZ(s_f[id].arq, z);
    FlushCache(0);
    /* pelo GIF: a imagem, o Z, o fundo e o quadrado vermelho a 8 m (x 200 a 440, y 150 a 300) pelo teste de Z */
    static qword_t pac[160] __attribute__((aligned(64)));
    int ox = 2048 - FUNDO_L / 2, oy = 2048 - FUNDO_A / 2;
    EnviarGif(s_img, QW_IMG);
    if (zok) EnviarGif(s_z, QW_ZBUF);
    s_ativo = id;
    /* o teste desenha na tela que vai ler: o FRAME, o recorte e o deslocamento ditos aqui (no jogo o quadro já os
     * mandou; no teste o GS podia estar na outra tela do par, e o fundo ia para ela: o gate de 22/11 em 3 projetos) */
    qword_t *q = pac;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    R(GS_SET_FRAME(frame->address >> 11, frame->width >> 6, frame->psm, frame->mask), GS_REG_FRAME_1);
    R(GS_SET_XYOFFSET((u32)ox << 4, (u32)oy << 4), GS_REG_XYOFFSET_1);
    R(GS_SET_SCISSOR(0, FUNDO_L - 1, 0, FUNDO_A - 1), GS_REG_SCISSOR_1);
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = Imagem(q, frame, z);
    tag = q++;
    n = 0;
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0xFF, 0x00, 0x00, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ((u32)(ox + 200) << 4, (u32)(oy + 150) << 4, ZDe(8.0f)), GS_REG_XYZ2);
    R(GS_SET_XYZ((u32)(ox + 440) << 4, (u32)(oy + 300) << 4, ZDe(8.0f)), GS_REG_XYZ2);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    /* a linha 220: o azul (x 100), o quadrado escondido atrás do perto (x 220 a 300), o vermelho na frente do longe
     * (x 340 a 420) e o verde (x 540); e o Z lido de volta do zbuffer na linha 50 */
    int certos[4];
    u32 zlido[2] = { 0, 0 };
    char linha[32] = "";
    int lidos = Contar(frame, certos, linha, sizeof linha);
    int zler = Efeitos_LerZ(z, FUNDO_L, 100, 50, &zlido[0]) && Efeitos_LerZ(z, FUNDO_L, 540, 50, &zlido[1]);
    /* desfaz: o fundo de teste sai, a imagem da VRAM vale como "de nenhum" (o próximo uso sobe de novo) */
    free(s_f[id].arq);
    s_nf = nf_antes;
    s_ativo = ativo_antes;
    s_img_de = s_z_de = -1;
    /* os 1,4 MB de RAM voltam ao jogo (o Farol pelo disco ficava sem memória para o Theora, gate de 22/11); a VRAM
     * fica, ela não volta */
    if (!ram_antes) {
        free(s_img);
        free(s_z);
        s_img = s_z = 0;
    }
    u32 zp = (u32)zperto << 15, zl = (u32)zlonge << 15;
    int z_ok = zok && zler && zlido[0] == zp && zlido[1] == zl;
#define CERTOS (lidos && certos[0] == 40 && certos[1] == 80 && certos[2] == 80 && certos[3] == 40)
    if (z_ok && !CERTOS) {
        /* o Play! em 3 projetos do gate (22/11): o desenho só aparecia na leitura depois de outro pacote passar pelo GIF
         * (vinha a tela de antes, medido). Um quadrado verde simples (x 0 a 20, fora das faixas contadas) e a linha lida
         * de novo; se nem o quadrado aparece, não há leitura para conferir: SKIP com os números */
        if (!QuadradoAparece(frame, z, pac)) {
            snprintf(msg, (size_t)max, "o emulador nao devolve o desenho na leitura da tela (nem um quadrado simples): sem como conferir; o Z subiu certo (%08X e %08X); as cores em x 100/260/380/540:%s",
                     (unsigned)zlido[0], (unsigned)zlido[1], linha);
            return -1;
        }
        lidos = Contar(frame, certos, linha, sizeof linha);
    }
    int ok = z_ok && CERTOS;
#undef CERTOS
    snprintf(msg, (size_t)max,
             "fundo de 640x448 (o Z em LZ4 de %d bytes): azul %d/40, o quadrado a 8 m escondido atras do perto (3 m) %d/80 azuis, na frente do longe (20 m) %d/80 vermelhos, verde %d/40; o Z lido %08X e %08X (esperado %08X e %08X); VRAM %d KB; as cores em x 100/260/380/540:%s",
             lz, certos[0], certos[1], certos[2], certos[3], (unsigned)zlido[0], (unsigned)zlido[1], (unsigned)zp, (unsigned)zl,
             (int)(graph_vram_size(FUNDO_L, FUNDO_A, GS_PSM_8, GRAPH_ALIGN_PAGE) * 4 / 1024), linha);
    return ok;
}
