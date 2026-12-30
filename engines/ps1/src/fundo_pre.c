#include "ps1_opt.h"
#include "fundo_pre.h"
#include "screen.h"
#include "selftest_area.h"
#include <psxgpu.h>
#include <string.h>
#include <stdio.h>

typedef struct {
    uint16_t tpage_left;
    uint16_t tpage_right;
    uint16_t clut;
    uint8_t  u0;
    uint8_t  v0;
    uint8_t  is_15bit;
    uint8_t  active;
    uint8_t  has_bg;
    uint8_t  mask_count;
    Ps1FundoMask masks[FUNDO_PRE_MAX_MASKS];
} FundoPreState;

static FundoPreState s_fp PS1_ALIGNED4;

void FundoPre_Reset(void) {
    memset(&s_fp, 0, sizeof(s_fp));
}

void FundoPre_SetBackground(uint16_t tpage_left, uint16_t tpage_right, uint16_t clut,
                            uint8_t u0, uint8_t v0, uint8_t is_15bit) {
    s_fp.tpage_left = tpage_left;
    s_fp.tpage_right = tpage_right;
    s_fp.clut = clut;
    s_fp.u0 = u0;
    s_fp.v0 = v0;
    s_fp.is_15bit = (uint8_t)(is_15bit != 0);
    s_fp.has_bg = 1;
}

int FundoPre_AddMaskEx(int16_t x, int16_t y, uint16_t w, uint16_t h, uint16_t otz,
                       uint8_t u, uint8_t v, uint16_t tpage, uint16_t clut, uint8_t semi_trans) {
    if (w == 0 || h == 0 || s_fp.mask_count >= FUNDO_PRE_MAX_MASKS) return -1;
    Ps1FundoMask *m = &s_fp.masks[s_fp.mask_count++];
    memset(m, 0, sizeof(*m));
    m->x = x;
    m->y = y;
    m->w = w;
    m->h = h;
    m->otz = otz;
    m->u = u;
    m->v = v;
    m->tpage = tpage;
    m->clut = clut;
    m->flags = semi_trans ? FUNDO_MASK_FLAG_SEMI : 0u;
    return (int)(s_fp.mask_count - 1);
}

int FundoPre_AddMask(int16_t x, int16_t y, uint16_t w, uint16_t h, uint16_t otz,
                     uint8_t u, uint8_t v, uint16_t tpage, uint16_t clut) {
    return FundoPre_AddMaskEx(x, y, w, h, otz, u, v, tpage, clut, 0u);
}

int FundoPre_AddPolyMask(const int16_t xs[4], const int16_t ys[4], const uint8_t us[4], const uint8_t vs[4],
                         uint16_t otz, uint16_t tpage, uint16_t clut, uint8_t semi_trans) {
    if (!xs || !ys || !us || !vs || s_fp.mask_count >= FUNDO_PRE_MAX_MASKS) return -1;
    Ps1FundoMask *m = &s_fp.masks[s_fp.mask_count++];
    memset(m, 0, sizeof(*m));
    m->otz = otz;
    m->tpage = tpage;
    m->clut = clut;
    m->flags = (uint8_t)(FUNDO_MASK_FLAG_POLY | (semi_trans ? FUNDO_MASK_FLAG_SEMI : 0u));
    for (int i = 0; i < 4; i++) {
        m->px[i] = xs[i];
        m->py[i] = ys[i];
        m->pu[i] = us[i];
        m->pv[i] = vs[i];
    }
    return (int)(s_fp.mask_count - 1);
}

void FundoPre_SetActive(int on) {
    s_fp.active = (uint8_t)(on != 0);
}

int FundoPre_IsActive(void) {
    return s_fp.active && s_fp.has_bg;
}

uint32_t FundoPre_MaskCount(void) {
    return s_fp.mask_count;
}

static uint32_t emit_sprite_tpage_ex(uint32_t *slot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                                     int16_t x, int16_t y, int16_t w, int16_t h, uint8_t u, uint8_t v,
                                     uint16_t tpage, uint16_t clut, uint8_t semi_trans) {
    uint32_t off = *offset;
    if (off + sizeof(SPRT) + sizeof(DR_TPAGE) > pool_size) return 0;

    SPRT *sp = (SPRT *)(pool + off);
    setSprt(sp);
    setSemiTrans(sp, semi_trans ? 1 : 0);
    setRGB0(sp, 128, 128, 128);
    setXY0(sp, x, y);
    setWH(sp, w, h);
    setUV0(sp, u, v);
    sp->clut = clut;
    addPrim(slot, sp);

    DR_TPAGE *tp = (DR_TPAGE *)(pool + off + sizeof(SPRT));
    setDrawTPage(tp, 0, 1, tpage);
    addPrim(slot, tp);

    *offset = off + sizeof(SPRT) + sizeof(DR_TPAGE);
    return 1;
}

static uint32_t emit_sprite_tpage(uint32_t *slot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                                  int16_t x, int16_t y, int16_t w, int16_t h, uint8_t u, uint8_t v,
                                  uint16_t tpage, uint16_t clut) {
    return emit_sprite_tpage_ex(slot, pool, offset, pool_size, x, y, w, h, u, v, tpage, clut, 0u);
}

static uint32_t emit_poly_mask(uint32_t *slot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                               const Ps1FundoMask *m) {
    uint32_t off = *offset;
    if (off + sizeof(POLY_FT4) > pool_size) return 0;

    POLY_FT4 *p = (POLY_FT4 *)(pool + off);
    setPolyFT4(p);
    setSemiTrans(p, (m->flags & FUNDO_MASK_FLAG_SEMI) ? 1 : 0);
    setRGB0(p, 128, 128, 128);
    setXY4(p, m->px[0], m->py[0], m->px[1], m->py[1], m->px[2], m->py[2], m->px[3], m->py[3]);
    setUV4(p, m->pu[0], m->pv[0], m->pu[1], m->pv[1], m->pu[2], m->pv[2], m->pu[3], m->pv[3]);
    p->tpage = m->tpage;
    p->clut = m->clut;
    addPrim(slot, p);

    *offset = off + sizeof(POLY_FT4);
    return 1;
}

uint32_t FundoPre_Draw(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool,
                       uint32_t *prim_offset, uint32_t pool_size) {
    if (!FundoPre_IsActive() || !ot || !prim_pool || !prim_offset || ot_length < 2) return 0;

    uint32_t drawn = 0;
    uint32_t bg_slot = ot_length - 1u;

    /* Tira principal até 256 px à esquerda */
    int16_t left_w = s_fp.tpage_right ? 256 : SCREEN_W;
    if (emit_sprite_tpage(ot + bg_slot, prim_pool, prim_offset, pool_size,
                          0, 0, left_w, SCREEN_H, s_fp.u0, s_fp.v0,
                          s_fp.tpage_left, s_fp.clut)) {
        drawn++;
    }
    /* Tira direita de 64 px quando o fundo completo de 320x240 ocupa duas tpages */
    if (s_fp.tpage_right) {
        if (emit_sprite_tpage(ot + bg_slot, prim_pool, prim_offset, pool_size,
                              256, 0, SCREEN_W - 256, SCREEN_H, 0, s_fp.v0,
                              s_fp.tpage_right, s_fp.clut)) {
            drawn++;
        }
    }

    for (uint32_t i = 0; i < s_fp.mask_count; i++) {
        const Ps1FundoMask *m = &s_fp.masks[i];
        uint32_t slot = m->otz;
        if (slot == 0) slot = 1;
        if (slot >= ot_length) slot = ot_length - 1u;
        if (m->flags & FUNDO_MASK_FLAG_POLY) {
            if (emit_poly_mask(ot + slot, prim_pool, prim_offset, pool_size, m)) drawn++;
        } else if (emit_sprite_tpage_ex(ot + slot, prim_pool, prim_offset, pool_size,
                                        m->x, m->y, (int16_t)m->w, (int16_t)m->h,
                                        m->u, m->v, m->tpage, m->clut,
                                        (uint8_t)((m->flags & FUNDO_MASK_FLAG_SEMI) != 0u))) {
            drawn++;
        }
    }
    return drawn;
}

int FundoPre_SelfTest(char *msg) {
    FundoPre_Reset();
    int bad = 0;

    FundoPre_SetBackground(getTPage(1, 0, 320, 0), getTPage(1, 0, 576, 0), 0, 0, 0, 0);
    if (FundoPre_AddMask(100, 80, 48, 96, 120, 0, 0, getTPage(1, 0, 640, 0), 0) < 0) bad++;
    if (FundoPre_AddMask(210, 110, 32, 64, 60, 48, 0, getTPage(1, 0, 640, 0), 0) < 0) bad++;
    static const int16_t pxs[4] = { 40, 90, 30, 100 };
    static const int16_t pys[4] = { 50, 50, 120, 120 };
    static const uint8_t pus[4] = { 40, 90, 30, 100 };
    static const uint8_t pvs[4] = { 50, 50, 120, 120 };
    if (FundoPre_AddPolyMask(pxs, pys, pus, pvs, 80, getTPage(1, 0, 640, 0), 0, 1u) < 0) bad++;
    if (FundoPre_MaskCount() != 3) bad++;
    FundoPre_SetActive(1);

    uint32_t *ot = g_SelfTestOt;
    ClearOTagR(ot, 1024);
    DrawSync(0);
    uint32_t empty_last = ot[1023];
    uint32_t empty_mask = ot[120];
    uint32_t empty_poly = ot[80];

    uint8_t *pool = (uint8_t *)g_SelfTestReadback;
    uint32_t off = 0;
    uint32_t drawn = FundoPre_Draw(ot, 1024, pool, &off, sizeof(g_SelfTestReadback));
    if (drawn != 5) bad++;
    if (ot[1023] == empty_last || ot[120] == empty_mask || ot[80] == empty_poly) bad++;

    /* Testar saturação do limite máximo de máscaras sem ultrapassar */
    for (int i = 0; i < FUNDO_PRE_MAX_MASKS; i++) (void)FundoPre_AddMask(0, 0, 8, 8, 10, 0, 0, 0, 0);
    if (FundoPre_MaskCount() != FUNDO_PRE_MAX_MASKS) bad++;

    FundoPre_Reset();
    if (FundoPre_IsActive()) bad++;
    if (msg) {
        snprintf(msg, 128, "drawn=%u masks_max=%d bytes=%u bad=%d", (unsigned)drawn, FUNDO_PRE_MAX_MASKS, (unsigned)off, bad);
    }
    return bad == 0;
}
