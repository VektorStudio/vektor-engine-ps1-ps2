/**
 * ==============================================================================
 * PS1 ENGINE - CAMADA DE NEBLINA EM BITMAP ANIMADA
 * ==============================================================================
 * Ver include/fog_layer.h (regras de hardware e fontes).
 * ==============================================================================
 */

#include "fog_layer.h"
#include <psxgpu.h>

#define FOG_TILE 128 /* lado máximo de um quadro: com textura <= 128, u0 + 128 cabe nos 8 bits de UV */

static bool fog_size_ok(uint8_t s) {
    return s == 8 || s == 16 || s == 32 || s == 64 || s == 128;
}

static int32_t fog_wrap(int32_t v, int32_t period) {
    v %= period;
    return v < 0 ? v + period : v;
}

void FogLayer_Update(FogLayer *f) {
    if (!f || !f->active || !fog_size_ok(f->tex_w) || !fog_size_ok(f->tex_h)) return;
    f->u_q12 = fog_wrap(f->u_q12 + f->speed_u_q12, (int32_t)f->tex_w << 12);
    f->v_q12 = fog_wrap(f->v_q12 + f->speed_v_q12, (int32_t)f->tex_h << 12);
}

static int fog_tiles(int len) {
    return (len + FOG_TILE - 1) / FOG_TILE;
}

uint32_t FogLayer_PrimBytes(const FogLayer *f) {
    if (!f || f->w <= 0 || f->h <= 0) return 0;
    return (uint32_t)(2 * sizeof(DR_TWIN) + (uint32_t)(fog_tiles(f->w) * fog_tiles(f->h)) * sizeof(POLY_FT4));
}

uint8_t *FogLayer_Render(const FogLayer *f, uint32_t *ot_slot, uint8_t *prim, const uint8_t *prim_end) {
    if (!f || !f->active || !ot_slot || !prim || f->w <= 0 || f->h <= 0) return prim;
    if (!fog_size_ok(f->tex_w) || !fog_size_ok(f->tex_h) || f->tex_mode > 2) return prim;
    if (prim + FogLayer_PrimBytes(f) > prim_end) return NULL;

    /* texels por pixel de VRAM: 4 (4 bits), 2 (8 bits), 1 (15 bits) */
    int tpp = f->tex_mode == 0 ? 4 : (f->tex_mode == 1 ? 2 : 1);
    int base_u = (f->tex_x & 63) * tpp;   /* posição dentro da página de textura, em texels */
    int base_v = f->tex_y & 255;
    uint16_t tpage = getTPage(f->tex_mode, f->blend, f->tex_x, f->tex_y);
    int su = f->u_q12 >> 12, sv = f->v_q12 >> 12;

    /* AddPrim encadeia na frente: o último adicionado é desenhado primeiro.
     * Ordem de desenho: liga a janela, quadros, desliga a janela. */
    DR_TWIN *off = (DR_TWIN *)prim;
    RECT none = { 0, 0, 0, 0 };
    setTexWindow(off, &none);
    addPrim(ot_slot, off);
    prim += sizeof(DR_TWIN);

    for (int ty = 0; ty < f->h; ty += FOG_TILE) {
        for (int tx = 0; tx < f->w; tx += FOG_TILE) {
            int qw = f->w - tx < FOG_TILE ? f->w - tx : FOG_TILE;
            int qh = f->h - ty < FOG_TILE ? f->h - ty : FOG_TILE;
            POLY_FT4 *q = (POLY_FT4 *)prim;
            setPolyFT4(q);
            setSemiTrans(q, f->semi_transparent ? 1 : 0);
            setShadeTex(q, f->raw_texture ? 1 : 0);
            setRGB0(q, f->r, f->g, f->b);
            setXYWH(q, f->x + tx, f->y + ty, qw, qh);
            /* fase: tx/ty são múltiplos de 128, logo múltiplos do tamanho da textura (a janela repete) */
            setUVWH(q, su, sv, qw, qh);
            q->tpage = tpage;
            q->clut = f->clut;
            addPrim(ot_slot, q);
            prim += sizeof(POLY_FT4);
        }
    }

    DR_TWIN *on = (DR_TWIN *)prim;
    /* máscara: bits de UV acima do tamanho da textura são trocados pelo offset (passos de 8 texels) */
    RECT win = { (int16_t)(base_u >> 3), (int16_t)(base_v >> 3),
                 (int16_t)((256 - f->tex_w) >> 3), (int16_t)((256 - f->tex_h) >> 3) };
    setTexWindow(on, &win);
    addPrim(ot_slot, on);
    prim += sizeof(DR_TWIN);
    return prim;
}
