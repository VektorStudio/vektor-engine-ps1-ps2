/* O .txd nativo de PS2 (DT-106): ver rw_txdps2.h. As contas seguem o ps2raster.cpp do librw (MIT) linha a linha. */
#include "rw_txdps2.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* os modos de pixel do GS que aparecem nas texturas */
enum { PSMCT32 = 0x0, PSMCT16S = 0xA, PSMT8 = 0x13, PSMT4 = 0x14 };
/* o formato do raster */
enum { C1555 = 0x100, PAL8 = 0x2000, PAL4 = 0x4000 };

static uint32_t Le32(const unsigned char *p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }

uint32_t RwTxdPs2_Versao(uint32_t marca)
{
    if ((marca & 0xFFFF0000u) == 0) return marca << 8;
    return ((((marca >> 14) & 0x3FF00u) + 0x30000u) | ((marca >> 16) & 0x3Fu));
}

uint32_t RwTxdPs2_Soma(const unsigned char *d, size_t n)
{
    uint32_t h = 2166136261u;
    for (size_t i = 0; i < n; i++) h = (h ^ d[i]) * 16777619u;
    return h;
}

static int Psm(const RwTxdPs2Raster *r)
{
    if (r->formato & PAL8) return PSMT8;
    if (r->formato & PAL4) return PSMT4;
    return r->prof == 16 ? PSMCT16S : PSMCT32;
}

/* As flags do arranjo pela regra do librw (a versão do raster, o tamanho e a versão do RenderWare). */
static int RwTxdPs2_Flags(const RwTxdPs2Raster *r)
{
    int psm = Psm(r);
    int grande = r->largura * r->altura * r->prof / 8 / 0x10 >= 0x7FFF;
    if (r->versao < 2) return r->versao == 1 && r->prof == 8 ? RWTXDPS2_ARRUMADO8 : 0;
    if (grande) return r->prof == 8 ? RWTXDPS2_ARRUMADO8 : 0;
    int f = RWTXDPS2_NOVO;
    if (psm == PSMT8) f |= RWTXDPS2_ARRUMADO8;
    if (psm == PSMT4 && r->versao_rw > 0x31000) f |= RWTXDPS2_ARRUMADO4;
    return f;
}

/* a largura e a altura mínimas de uma transferência (o transferMinSize) */
static void Minimo(int psm, int flags, int *w, int *h)
{
    *h = 1;
    *w = psm == PSMCT32 ? 2 : psm == PSMCT16S ? 4 : 8;
    if ((flags & RWTXDPS2_ARRUMADO8) && psm == PSMT8) {
        *w = 16;
        *h = 4;
    }
    if ((flags & RWTXDPS2_ARRUMADO4) && psm == PSMT4) {
        *w = 32;
        *h = 4;
    }
}

/* a posição de um texel de 8 (ou 4) bits arrumado como 32 (ou 16) bits (o swizzle) */
static uint32_t Posicao(uint32_t x, uint32_t y, uint32_t logw)
{
#define BX(n) ((x >> (n)) & 1u)
#define BY(n) ((y >> (n)) & 1u)
    x ^= (BY(1) ^ BY(2)) << 2;
    uint32_t nx = (x & 7u) | ((x >> 1) & ~7u);
    uint32_t ny = (y & 1u) | ((y >> 1) & ~1u);
    uint32_t n = BY(1) | (BX(3) << 1);
    return n | (nx << 2) | (ny << (logw - 1 + 2));
#undef BX
#undef BY
}

/* desfaz o arranjo (o unswizzleRaster), no lugar; w e h já com o mínimo da transferência */
static int Desarrumar(unsigned char *px, int w, int h, int prof)
{
    uint32_t logw = 0;
    for (int i = 1; i < w; i *= 2) logw++;
    uint32_t mask = (1u << (logw + 2)) - 1;
    unsigned char *tmp = (unsigned char *)malloc((size_t)w * 4);
    if (!tmp) return 0;
    for (int y = 0; y < h; y += 4) {
        if (prof == 4) {
            memcpy(tmp, px + ((size_t)y << (logw - 1)), (size_t)w * 2);
            for (int i = 0; i < 4; i++)
                for (int x = 0; x < w; x++) {
                    uint32_t a = ((uint32_t)(y + i) << logw) + (uint32_t)x;
                    uint32_t s = Posicao((uint32_t)x, (uint32_t)(y + i), logw) & mask;
                    unsigned c = (s & 1u) ? tmp[s >> 1] >> 4 : tmp[s >> 1] & 0xFu;
                    px[a >> 1] = (a & 1u) ? (unsigned char)((px[a >> 1] & 0xF) | (c << 4)) : (unsigned char)((px[a >> 1] & 0xF0) | c);
                }
        } else {
            memcpy(tmp, px + ((size_t)y << logw), (size_t)w * 4);
            for (int i = 0; i < 4; i++)
                for (int x = 0; x < w; x++) px[((uint32_t)(y + i) << logw) + (uint32_t)x] = tmp[Posicao((uint32_t)x, (uint32_t)(y + i), logw) & mask];
        }
    }
    free(tmp);
    return 1;
}

static unsigned char Alfa(unsigned a) { return (unsigned char)(a * 255u / 128u > 255u ? 255u : a * 255u / 128u); }

static void Cor1555(unsigned v, unsigned char *o)
{
    unsigned r = v & 31u, g = (v >> 5) & 31u, b = (v >> 10) & 31u;
    o[0] = (unsigned char)((r << 3) | (r >> 2));
    o[1] = (unsigned char)((g << 3) | (g >> 2));
    o[2] = (unsigned char)((b << 3) | (b >> 2));
    o[3] = (v & 0x8000u) ? 255 : 0;
}

int RwTxdPs2_Rgba(const RwTxdPs2Raster *r, unsigned char *rgba, char *erro, int max)
{
    int w = r->largura, h = r->altura, prof = r->prof;
    if (w <= 0 || h <= 0 || w > 1024 || h > 1024 || (prof != 4 && prof != 8 && prof != 16 && prof != 32)) {
        snprintf(erro, (size_t)max, "textura de PS2 %dx%d com %d bits: nao lida", w, h, prof);
        return -1;
    }
    int flags = RwTxdPs2_Flags(r), psm = Psm(r), minw, minh;
    Minimo(psm, flags, &minw, &minh);
    int mipw = w > minw ? w : minw, miph = h > minh ? h : minh;
    size_t bytes = (size_t)mipw * (size_t)miph * (size_t)prof / 8;
    size_t ini = (flags & RWTXDPS2_NOVO) ? 0x50 : 0;
    if (r->tam_texels > r->tam_dados || r->tam_paleta > r->tam_dados - r->tam_texels || ini + bytes > r->tam_texels) {
        snprintf(erro, (size_t)max, "os texels da textura de PS2 passam do bloco");
        return -1;
    }
    if (flags & RWTXDPS2_NOVO) {
        /* o pacote GIF do nível 0: o TRXREG tem de ser o tamanho da transferência do arranjo calculado */
        const unsigned char *g = r->dados;
        int arr = (flags & (RWTXDPS2_ARRUMADO8 | RWTXDPS2_ARRUMADO4)) != 0;
        uint32_t rrw = Le32(g + 32) & 0xFFF, rrh = Le32(g + 36) & 0xFFF;
        if (Le32(g + 40) != 0x52 || rrw != (uint32_t)(arr ? mipw / 2 : mipw) || rrh != (uint32_t)(arr ? miph / 2 : miph)) {
            snprintf(erro, (size_t)max, "a transferencia da textura de PS2 (%ux%u) nao bate com o arranjo %dx%d (flags %d)", (unsigned)rrw, (unsigned)rrh, mipw, miph, flags);
            return -1;
        }
    }
    unsigned char *t = (unsigned char *)malloc(bytes);
    if (!t) {
        snprintf(erro, (size_t)max, "sem memoria para a textura de PS2");
        return -1;
    }
    memcpy(t, r->dados + ini, bytes);
    if ((prof == 8 && (flags & RWTXDPS2_ARRUMADO8)) || (prof == 4 && (flags & RWTXDPS2_ARRUMADO4))) {
        /* FR7 (21/11/2026, a revisão dos agy): o arranjo do PS2 supõe a largura em potência de 2 e a altura em múltiplo de
         * 4; um arquivo fora disso leria e escreveria fora do buffer no Desarrumar */
        if ((mipw & (mipw - 1)) != 0 || (miph & 3) != 0) {
            free(t);
            snprintf(erro, (size_t)max, "textura de PS2 arrumada com %dx%d: a largura tem de ser potencia de 2 e a altura multiplo de 4", mipw, miph);
            return -1;
        }
        if (!Desarrumar(t, mipw, miph, prof)) {
            free(t);
            snprintf(erro, (size_t)max, "sem memoria para desarrumar a textura de PS2");
            return -1;
        }
    }
    unsigned char pal[256 * 4];
    if (prof <= 8) {
        int cores = prof == 4 ? 16 : 256, bpc = (r->formato & 0xF00) == C1555 ? 2 : 4;
        size_t po = r->tam_texels + ((flags & RWTXDPS2_NOVO) ? 0x50 : 0);
        if (r->tam_paleta == 0 || po + (size_t)cores * (size_t)bpc > r->tam_dados) {
            free(t);
            snprintf(erro, (size_t)max, "a textura de PS2 nao tem a paleta de %d cores", cores);
            return -1;
        }
        for (int i = 0; i < cores; i++) {
            int k = i;
            /* a ordem CSM1 das paletas de 256 cores: os blocos 8..15 e 16..23 trocados */
            if (cores == 256 && ((i & 0x18) == 0x08 || (i & 0x18) == 0x10)) k = i ^ 0x18;
            const unsigned char *p = r->dados + po + (size_t)k * (size_t)bpc;
            if (bpc == 4) {
                pal[4 * i] = p[0];
                pal[4 * i + 1] = p[1];
                pal[4 * i + 2] = p[2];
                pal[4 * i + 3] = Alfa(p[3]);
            } else Cor1555((unsigned)p[0] | ((unsigned)p[1] << 8), pal + 4 * i);
        }
    }
    for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++) {
            unsigned char *o = rgba + ((size_t)y * (size_t)w + (size_t)x) * 4;
            size_t a = (size_t)y * (size_t)mipw + (size_t)x;
            if (prof == 4) memcpy(o, pal + 4 * ((t[a >> 1] >> (4 * (a & 1))) & 0xF), 4);
            else if (prof == 8) memcpy(o, pal + 4 * t[a], 4);
            else if (prof == 16) Cor1555((unsigned)t[2 * a] | ((unsigned)t[2 * a + 1] << 8), o);
            else {
                o[0] = t[4 * a];
                o[1] = t[4 * a + 1];
                o[2] = t[4 * a + 2];
                o[3] = Alfa(t[4 * a + 3]);
            }
        }
    free(t);
    return 0;
}
