/*
 * tim_check.h — a conferência única do cabeçalho de uma TIM (AU3, 16/11/2026, PS1-A03-ERR-005).
 *
 * Antes cada leitor (assets.c, scene_manager.c, font.c, a troca de sala sem tela de carregamento do main.c) lia o
 * cabeçalho do seu jeito: o assets.c supunha sempre a paleta (uma TIM de 16 bits subia os pixels como paleta e depois
 * lia memória além do bloco), nenhum conferia se o bloco cabia no que foi lido, e um tamanho de bloco fora do múltiplo
 * de 4 levava a leitura de 32 bits a um endereço torto (exceção no R3000).
 *
 * O formato (o mesmo que o Studio grava): a palavra 0x10; a palavra das flags (bits 0-2 o modo: 0 = 4 bits, 1 = 8 bits,
 * 2 = 16 bits; bit 3 = tem paleta); a paleta, se houver; os pixels. Cada bloco: o tamanho em bytes (com os 12 do
 * cabeçalho), x e y na VRAM, a largura (em unidades de 16 bits) e a altura, e os dados.
 *
 * Só C puro (sem a GPU): o teste do gate pytools compila este cabeçalho no PC e confere todas as TIM do projeto.
 */
#ifndef TIM_CHECK_H
#define TIM_CHECK_H

#include <stdint.h>

typedef struct {
    uint32_t mode;           /* 0 = 4 bits, 1 = 8 bits, 2 = 16 bits */
    int has_clut;
    int16_t clut_x, clut_y, clut_w, clut_h;
    const uint32_t *clut;    /* os dados da paleta (depois dos 12 bytes do cabeçalho) ou NULL */
    int16_t pix_x, pix_y, pix_w, pix_h;
    const uint32_t *pix;     /* os dados dos pixels */
    uint32_t end;            /* o fim do bloco dos pixels, em bytes desde o começo do arquivo */
} TimInfo;

/* um bloco (paleta ou pixels) a partir de off: cabe em size, tamanho múltiplo de 4, área dentro da VRAM e os dados
 * (w x h unidades de 16 bits) dentro do bloco */
static inline int Tim_CheckBlock(const uint8_t *d, uint32_t size, uint32_t off, int16_t *x, int16_t *y, int16_t *w,
                                 int16_t *h, uint32_t *len) {
    if (off > size || size - off < 12u) return 0;
    const uint32_t *b = (const uint32_t *)(const void *)(d + off);
    const uint16_t *s = (const uint16_t *)(const void *)(d + off);
    uint32_t n = b[0];
    if (n < 12u || (n & 3u) || n > size - off) return 0;
    int32_t bx = (int16_t)s[2], by = (int16_t)s[3], bw = (int16_t)s[4], bh = (int16_t)s[5];
    if (bx < 0 || by < 0 || bw <= 0 || bh <= 0 || bx + bw > 1024 || by + bh > 512) return 0;
    if ((uint32_t)bw * (uint32_t)bh * 2u > n - 12u) return 0;
    *x = (int16_t)bx;
    *y = (int16_t)by;
    *w = (int16_t)bw;
    *h = (int16_t)bh;
    *len = n;
    return 1;
}

/* 1 = a TIM serve (out preenchido); 0 = não serve. data alinhado em 4; size = os bytes lidos do arquivo. */
static inline int Tim_Check(const void *data, uint32_t size, TimInfo *out) {
    const uint8_t *d = (const uint8_t *)data;
    if (!d || !out || ((uintptr_t)d & 3u) || size < 8u + 12u) return 0;
    const uint32_t *w32 = (const uint32_t *)data;
    if (w32[0] != 0x10u) return 0;
    uint32_t flags = w32[1];
    uint32_t mode = flags & 7u;
    int clut = (flags & 8u) != 0;
    if (mode > 2u) return 0;                 /* 24 bits e o modo misto não são textura */
    if (mode < 2u && !clut) return 0;        /* 4 e 8 bits precisam da paleta */
    uint32_t off = 8u, len = 0;
    out->mode = mode;
    out->has_clut = clut;
    out->clut = 0;
    out->clut_x = out->clut_y = out->clut_w = out->clut_h = 0;
    if (clut) {
        if (!Tim_CheckBlock(d, size, off, &out->clut_x, &out->clut_y, &out->clut_w, &out->clut_h, &len)) return 0;
        out->clut = (const uint32_t *)(const void *)(d + off + 12u);
        off += len;
    }
    if (!Tim_CheckBlock(d, size, off, &out->pix_x, &out->pix_y, &out->pix_w, &out->pix_h, &len)) return 0;
    out->pix = (const uint32_t *)(const void *)(d + off + 12u);
    out->end = off + len;
    return 1;
}

#endif /* TIM_CHECK_H */
