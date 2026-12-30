/*
 * Barra de vida com 4 estilos (ver include/health_hud.h). Cada estilo é um HUDStyleDriver; o estado vem do
 * game_combat.c. As primitivas são guardadas numa lista na ordem de pintura (fundo primeiro) e entram em ot[0]
 * de trás para frente, então o fundo é desenhado antes e o resto fica por cima.
 */
/* o ps1_libgte.h (via game_combat.h) declara NormalClip; a versão inline do psxgte.h conflitaria */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "health_hud.h"
#include "screen_config.h"
#include "screen.h"
#include "collision.h"
#include "font.h"
#include "interaction.h"
#include "rpg_loja.h"
#include "game_combat.h"
#include "assets.h"
#include <psxgpu.h>
#include <psxgte.h>
#include <stdio.h>
#include <string.h>

const HudLayoutConfig __attribute__((weak)) g_HudLayout = {
    20, 198, 296, 10, 0, 250, 18, 52, 0, 0
};

#define HUD_MAX_PRIMS 192

static HealthHudStyle s_style = HUD_STYLE_ECG;
static PlayerStatus   s_status;
static StandardTexture s_face;
static int s_face_ok;

/* ------------------------------------------------------------------ contas */

int HUD_StateOf(int32_t hp, int32_t hp_max, int poisoned) {
    if (hp <= 0) return HUD_STATE_DEAD;
    if (poisoned) return HUD_STATE_POISON;
    if (hp_max <= 0) hp_max = 1;
    if (hp * 100 < hp_max * 30) return HUD_STATE_DANGER;
    if (hp * 100 < hp_max * 60) return HUD_STATE_CAUTION;
    return HUD_STATE_FINE;
}

int HUD_SegmentsLit(int32_t hp, int32_t hp_max) {
    if (hp <= 0 || hp_max <= 0) return 0;
    if (hp >= hp_max) return HUD_SEGMENTS;
    return (int)((hp * HUD_SEGMENTS + hp_max - 1) / hp_max);
}

int HUD_FaceFrame(int32_t hp, int32_t hp_max) {
    if (hp <= 0) return 3;
    if (hp_max <= 0) hp_max = 1;
    if (hp * 100 >= hp_max * 75) return 0;
    if (hp * 100 >= hp_max * 40) return 1;
    return 2;
}

int32_t HUD_OrbFillTop(int32_t hp, int32_t hp_max, int32_t y0, int32_t y1) {
    if (hp_max <= 0 || hp <= 0) return y1;
    if (hp > hp_max) hp = hp_max;
    return y1 - (y1 - y0) * hp / hp_max;
}

int HUD_EcgPeriod(int state) {
    switch (state) {
    case HUD_STATE_DANGER: return 20;   /* taquicardia */
    case HUD_STATE_POISON: return 44;   /* lento */
    case HUD_STATE_CAUTION: return 26;
    default: return 32;
    }
}

/* ------------------------------------------------------------------ estado */

static uint32_t dec(uint32_t v, uint32_t ms) { return v > ms ? v - ms : 0; }

void HUD_UpdateStatus(PlayerStatus *st, int32_t hp, int32_t hp_max, int poisoned, uint32_t ms) {
    if (hp_max <= 0) hp_max = 1;
    if (hp < 0) hp = 0;
    int hit = hp < st->hp_current;
    if (hit) {
        /* o rastro fica onde a vida estava e espera um pouco antes de drenar */
        if (st->hp_ghost_q8 < st->hp_current * 256) st->hp_ghost_q8 = st->hp_current * 256;
        st->ghost_hold_ms = 350;
        st->damage_flash_ms = 400;
    }
    st->hp_current = hp;
    st->hp_max = hp_max;
    if (st->hp_ghost_q8 < hp * 256) st->hp_ghost_q8 = hp * 256; /* curou: o rastro acompanha */
    if (!hit) {
        if (st->ghost_hold_ms > 0) {
            st->ghost_hold_ms = dec(st->ghost_hold_ms, ms);
        } else {
            /* drena metade da vida cheia por segundo */
            int32_t drain = hp_max * 128 * (int32_t)ms / 1000;
            st->hp_ghost_q8 -= drain;
            if (st->hp_ghost_q8 < hp * 256) st->hp_ghost_q8 = hp * 256;
        }
        st->damage_flash_ms = (uint16_t)dec(st->damage_flash_ms, ms);
    }
    st->is_poisoned = (uint8_t)(poisoned != 0);
    st->tick_ms += ms;
    st->state = (uint8_t)HUD_StateOf(hp, hp_max, poisoned);
}

void HUD_Update(uint32_t ms) {
    HUD_UpdateStatus(&s_status, Combat_PlayerHealth(), Combat_PlayerMaxHealth(), Combat_PlayerPoisoned(), ms);
}

const PlayerStatus *HUD_Status(void) { return &s_status; }

/* ------------------------------------------------------------------ primitivas */

typedef struct {
    HudTarget *t;
    void *list[HUD_MAX_PRIMS];
    uint32_t n;
    int full;
} Painter;

static void *alloc(Painter *p, uint32_t bytes) {
    if (p->full || p->n >= HUD_MAX_PRIMS || *p->t->offset + bytes > p->t->pool_size) {
        p->full = 1;
        return 0;
    }
    void *prim = p->t->pool + *p->t->offset;
    *p->t->offset += bytes;
    p->list[p->n++] = prim;
    return prim;
}

/* o painel é desenhado em 320x240; HX/HY levam para a tela de verdade (screen_config.h) */
#define HX(x) ((x) * SCREEN_W / 320)
#define HY(y) ((y) * SCREEN_H / 240)

static void tile(Painter *p, int x, int y, int w, int h, int r, int g, int b) {
    if (w <= 0 || h <= 0) return;
    TILE *t = (TILE *)alloc(p, sizeof(TILE));
    if (!t) return;
    setTile(t);
    setXY0(t, HX(x), HY(y));
    setWH(t, HX(x + w) - HX(x), HY(y + h) - HY(y));
    setRGB0(t, r, g, b);
}

static void line(Painter *p, int x0, int y0, int x1, int y1, int r, int g, int b) {
    LINE_F2 *l = (LINE_F2 *)alloc(p, sizeof(LINE_F2));
    if (!l) return;
    setLineF2(l);
    setXY2(l, HX(x0), HY(y0), HX(x1), HY(y1));
    setRGB0(l, r, g, b);
}

/* retângulo com degradê: c0 no canto de cima à esquerda, c1 em cima à direita, c2 embaixo à esquerda, c3 embaixo à direita */
static void quad_g(Painter *p, int x, int y, int w, int h, const uint8_t c[4][3]) {
    if (w <= 0 || h <= 0) return;
    POLY_G4 *q = (POLY_G4 *)alloc(p, sizeof(POLY_G4));
    if (!q) return;
    setPolyG4(q);
    setXY4(q, HX(x), HY(y), HX(x + w), HY(y), HX(x), HY(y + h), HX(x + w), HY(y + h));
    setRGB0(q, c[0][0], c[0][1], c[0][2]);
    setRGB1(q, c[1][0], c[1][1], c[1][2]);
    setRGB2(q, c[2][0], c[2][1], c[2][2]);
    setRGB3(q, c[3][0], c[3][1], c[3][2]);
}

static void tri(Painter *p, int x0, int y0, int x1, int y1, int x2, int y2, int r, int g, int b) {
    POLY_F3 *t = (POLY_F3 *)alloc(p, sizeof(POLY_F3));
    if (!t) return;
    setPolyF3(t);
    setXY3(t, HX(x0), HY(y0), HX(x1), HY(y1), HX(x2), HY(y2));
    setRGB0(t, r, g, b);
}

static int clamp255(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }

/* cor do estado (traçado, segmentos) */
static void state_color(int state, int *r, int *g, int *b) {
    static const uint8_t c[5][3] = { { 40, 220, 90 }, { 240, 200, 40 }, { 230, 40, 40 }, { 170, 70, 230 }, { 90, 90, 90 } };
    *r = c[state][0];
    *g = c[state][1];
    *b = c[state][2];
}

/* ------------------------------------------------------------------ ECG */

/* um batimento (P, QRS, T) em 32 amostras; positivo = para cima */
static const int8_t s_ecg_wave[32] = { 0, 0, 0, 0, 1, 2, 2, 1, 0, 0, 0, -2, 9, 15, -6, -3,
                                       0, 0, 0, 1, 2, 3, 3, 2, 1, 0, 0, 0, 0, 0, 0, 0 };

#define ECG_X 16
#define ECG_Y 186
#define ECG_W 84
#define ECG_H 36

static uint32_t draw_ecg(const PlayerStatus *st, HudTarget *t) {
    Painter p = { t, { 0 }, 0, 0 };
    int r, g, b;
    state_color(st->state, &r, &g, &b);
    /* moldura do monitor e a tela com a grade */
    static const uint8_t frame_c[4][3] = { { 150, 155, 165 }, { 150, 155, 165 }, { 60, 62, 70 }, { 60, 62, 70 } };
    quad_g(&p, ECG_X - 3, ECG_Y - 3, ECG_W + 6, ECG_H + 6, frame_c);
    tile(&p, ECG_X, ECG_Y, ECG_W, ECG_H, 6, 18, 10);
    for (int gx = ECG_X + 12; gx < ECG_X + ECG_W; gx += 12) line(&p, gx, ECG_Y + 1, gx, ECG_Y + ECG_H - 2, 14, 40, 22);
    for (int gy = ECG_Y + 9; gy < ECG_Y + ECG_H; gy += 9) line(&p, ECG_X + 1, gy, ECG_X + ECG_W - 2, gy, 14, 40, 22);

    int base = ECG_Y + 24;
    int period = HUD_EcgPeriod(st->state);
    /* velocidade do papel em pixels por segundo: mais rápido com pouca vida, mais lento envenenado */
    int speed = st->state == HUD_STATE_DANGER ? 70 : (st->state == HUD_STATE_POISON ? 24 : 40);
    int phase = (int)((st->tick_ms * (uint32_t)speed / 1000u) % (uint32_t)period);
    int px = ECG_X + 2, py = base;
    for (int x = ECG_X + 2; x <= ECG_X + ECG_W - 3; x += 2) {
        int y = base;
        if (st->state != HUD_STATE_DEAD) {
            int k = ((x - ECG_X) + phase) % period;
            int amp = s_ecg_wave[k * 32 / period];
            if (st->state == HUD_STATE_POISON) {
                /* curva amortecida e com ruído */
                uint32_t n = (uint32_t)(x * 1103515245u + (st->tick_ms / 90u) * 12345u);
                amp = amp / 2 + (int)((n >> 16) % 3u) - 1;
            }
            y = base - amp;
        }
        if (x > ECG_X + 2) line(&p, px, py, x, y, r, g, b);
        px = x;
        py = y;
    }
    tile(&p, px - 1, py - 1, 3, 3, clamp255(r + 120), clamp255(g + 120), clamp255(b + 120)); /* ponta brilhante */
    /* vida em barrinha no rodapé da tela do monitor */
    tile(&p, ECG_X + 2, ECG_Y + ECG_H - 4, (ECG_W - 4) * (st->hp_current > 0 ? st->hp_current : 0) / st->hp_max, 2, r / 2, g / 2, b / 2);
    if (p.full) return 0;
    for (uint32_t i = p.n; i-- > 0;) addPrim(t->ot, p.list[i]);
    return p.n;
}

/* ------------------------------------------------------------------ barra segmentada */

#define BAR_X 16
#define BAR_Y 206
#define BAR_W 104
#define BAR_H 16

static uint32_t draw_bar(const PlayerStatus *st, HudTarget *t) {
    Painter p = { t, { 0 }, 0, 0 };
    int flash = st->damage_flash_ms > 0 && ((st->tick_ms / 60u) & 1u);
    uint8_t frame_c[4][3] = { { 200, 205, 215 }, { 200, 205, 215 }, { 70, 72, 80 }, { 70, 72, 80 } };
    if (flash) {
        frame_c[0][0] = frame_c[1][0] = 255;
        frame_c[0][1] = frame_c[1][1] = frame_c[0][2] = frame_c[1][2] = 60;
    }
    quad_g(&p, BAR_X, BAR_Y, BAR_W, BAR_H, (const uint8_t (*)[3])frame_c);
    tile(&p, BAR_X + 2, BAR_Y + 2, BAR_W - 4, BAR_H - 4, 10, 10, 14);
    /* área dos segmentos: 12 x (7 + 1 de vão) = 96 px */
    int sx = BAR_X + 4, sy = BAR_Y + 4, sw = 96, sh = BAR_H - 8;
    int max = st->hp_max > 0 ? st->hp_max : 1;
    int hp = st->hp_current > 0 ? st->hp_current : 0;
    int ghost = st->hp_ghost_q8 / 256;
    int ghost_px = sw * (ghost > max ? max : ghost) / max;
    int hp_px = sw * hp / max;
    if (ghost_px > hp_px) {
        if (st->damage_flash_ms > 0) tile(&p, sx + hp_px, sy, ghost_px - hp_px, sh, 240, 240, 240);
        else tile(&p, sx + hp_px, sy, ghost_px - hp_px, sh, 170, 40, 40);
    }
    int lit = HUD_SegmentsLit(hp, max);
    for (int i = 0; i < lit; i++) {
        int r, g, b;
        if (st->state == HUD_STATE_POISON) {
            r = 120 + i * 6; g = 50; b = 200;
        } else {
            /* vermelho à esquerda até verde à direita */
            r = 230 - i * 190 / (HUD_SEGMENTS - 1);
            g = 40 + i * 180 / (HUD_SEGMENTS - 1);
            b = 40;
        }
        uint8_t c[4][3] = { { (uint8_t)clamp255(r + 70), (uint8_t)clamp255(g + 70), (uint8_t)clamp255(b + 70) },
                            { (uint8_t)clamp255(r + 70), (uint8_t)clamp255(g + 70), (uint8_t)clamp255(b + 70) },
                            { (uint8_t)(r * 5 / 8), (uint8_t)(g * 5 / 8), (uint8_t)(b * 5 / 8) },
                            { (uint8_t)(r * 5 / 8), (uint8_t)(g * 5 / 8), (uint8_t)(b * 5 / 8) } };
        quad_g(&p, sx + i * 8, sy, 7, sh, (const uint8_t (*)[3])c);
    }
    /* linhas de varredura de CRT por cima dos blocos */
    for (int y = sy + 1; y < sy + sh; y += 2) line(&p, sx, y, sx + sw - 2, y, 0, 0, 0);
    if (p.full) return 0;
    for (uint32_t i = p.n; i-- > 0;) addPrim(t->ot, p.list[i]);
    return p.n;
}

/* ------------------------------------------------------------------ retrato */

#define FACE_X 16
#define FACE_Y 184

static uint32_t draw_face(const PlayerStatus *st, HudTarget *t) {
    Painter p = { t, { 0 }, 0, 0 };
    int dx = 0, dy = 0;
    if (st->damage_flash_ms > 0) {
        /* tremor do retrato quando apanha */
        dx = ((st->tick_ms / 40u) & 1u) ? 2 : -2;
        dy = ((st->tick_ms / 60u) & 1u) ? 1 : -1;
    }
    static const uint8_t frame_c[4][3] = { { 190, 170, 120 }, { 120, 100, 70 }, { 120, 100, 70 }, { 60, 50, 35 } };
    quad_g(&p, FACE_X, FACE_Y, 38, 38, frame_c);
    tile(&p, FACE_X + 2, FACE_Y + 2, 34, 34, 18, 16, 22);
    int frame = HUD_FaceFrame(st->hp_current, st->hp_max);
    if (s_face_ok) {
        DR_TPAGE *tp = (DR_TPAGE *)alloc(&p, sizeof(DR_TPAGE));
        SPRT *s = (SPRT *)alloc(&p, sizeof(SPRT));
        if (tp && s) {
            setDrawTPage(tp, 0, 1, s_face.tpage);
            setSprt(s);
            setXY0(s, HX(FACE_X + 3 + dx), HY(FACE_Y + 3 + dy));
            setWH(s, 32, 32);
            /* UV dentro da página: a imagem começa em (x mod 64) * 4 pixels (4 bits), cada quadro tem 32 px */
            setUV0(s, (s_face.vram_rect.x & 63) * 4 + frame * 32, s_face.vram_rect.y & 255);
            s->clut = s_face.clut;
            if (st->state == HUD_STATE_POISON) setRGB0(s, 130, 90, 160); /* tom arroxeado */
            else if (st->damage_flash_ms > 0) setRGB0(s, 200, 110, 110);
            else setRGB0(s, 128, 128, 128);
        }
    } else {
        /* sem a TIM: um rosto simples de blocos na cor do estado */
        int r, g, b;
        state_color(st->state, &r, &g, &b);
        tile(&p, FACE_X + 6 + dx, FACE_Y + 5 + dy, 26, 28, r / 2 + 60, g / 2 + 50, b / 2 + 40);
        tile(&p, FACE_X + 11 + dx, FACE_Y + 14 + dy, 4, 3, 20, 20, 20);
        tile(&p, FACE_X + 23 + dx, FACE_Y + 14 + dy, 4, 3, 20, 20, 20);
        tile(&p, FACE_X + 13 + dx, FACE_Y + 25 + dy, 12, 2 + frame, 90, 20, 20);
    }
    int r, g, b;
    state_color(st->state, &r, &g, &b);
    int w = 38 * (st->hp_current > 0 ? st->hp_current : 0) / st->hp_max;
    tile(&p, FACE_X, FACE_Y + 40, 38, 4, 20, 20, 24);
    tile(&p, FACE_X, FACE_Y + 40, w, 4, r, g, b);
    if (p.full) return 0;
    for (uint32_t i = p.n; i-- > 0;) addPrim(t->ot, p.list[i]);
    return p.n;
}

/* ------------------------------------------------------------------ orbe */

#define ORB_CX 42
#define ORB_CY 200
#define ORB_R  22

static void orb_piece(Painter *p, int y, int h, int hw, const int cen[3], const int edge[3]) {
    const uint8_t l[4][3] = { { (uint8_t)edge[0], (uint8_t)edge[1], (uint8_t)edge[2] }, { (uint8_t)cen[0], (uint8_t)cen[1], (uint8_t)cen[2] },
                              { (uint8_t)edge[0], (uint8_t)edge[1], (uint8_t)edge[2] }, { (uint8_t)cen[0], (uint8_t)cen[1], (uint8_t)cen[2] } };
    const uint8_t rr[4][3] = { { (uint8_t)cen[0], (uint8_t)cen[1], (uint8_t)cen[2] }, { (uint8_t)edge[0], (uint8_t)edge[1], (uint8_t)edge[2] },
                               { (uint8_t)cen[0], (uint8_t)cen[1], (uint8_t)cen[2] }, { (uint8_t)edge[0], (uint8_t)edge[1], (uint8_t)edge[2] } };
    quad_g(p, ORB_CX - hw, y, hw, h, l);
    quad_g(p, ORB_CX, y, hw, h, rr);
}

static uint32_t draw_orb(const PlayerStatus *st, HudTarget *t) {
    Painter p = { t, { 0 }, 0, 0 };
    int y0 = ORB_CY - ORB_R, y1 = ORB_CY + ORB_R;
    int top = HUD_OrbFillTop(st->hp_current, st->hp_max, y0, y1);
    /* líquido: vermelho (pulsa com pouca vida), roxo envenenado */
    int lc[3] = { 210, 25, 35 };
    if (st->state == HUD_STATE_POISON) { lc[0] = 140; lc[1] = 50; lc[2] = 200; }
    if (st->state == HUD_STATE_DANGER) {
        int pulse = (int)((st->tick_ms / 8u) % 64u);
        if (pulse > 32) pulse = 64 - pulse;
        lc[0] = 150 + pulse * 3;
    }
    const int glass_c[3] = { 46, 42, 66 }, glass_e[3] = { 16, 14, 26 };
    const int liq_e[3] = { lc[0] / 3, lc[1] / 3, lc[2] / 3 };
    for (int by = y0; by < y1; by += 2) {
        int dy = by + 1 - ORB_CY;
        int hw = (int)Combat_Isqrt((uint32_t)(ORB_R * ORB_R - dy * dy));
        if (hw <= 0) continue;
        /* corte exato: a faixa que contém a superfície vira dois pedaços (vidro em cima, líquido embaixo) */
        if (top <= by) {
            orb_piece(&p, by, 2, hw, lc, liq_e);
        } else if (top >= by + 2) {
            orb_piece(&p, by, 2, hw, glass_c, glass_e);
        } else {
            orb_piece(&p, by, top - by, hw, glass_c, glass_e);
            orb_piece(&p, top, by + 2 - top, hw, lc, liq_e);
        }
    }
    if (top > y0 && top < y1) {
        int dy = top - ORB_CY;
        int hw = (int)Combat_Isqrt((uint32_t)(ORB_R * ORB_R - dy * dy));
        int wob = ((st->tick_ms / 120u) & 1u) ? 1 : 0;
        line(&p, ORB_CX - hw + 1, top + wob, ORB_CX + hw - 1, top - wob, clamp255(lc[0] + 60), clamp255(lc[1] + 60), clamp255(lc[2] + 60));
    }
    /* moldura gótica: dois anéis dourados e quatro pontas */
    for (int ring = 0; ring < 2; ring++) {
        int rr = ORB_R + 1 + ring;
        int cr = ring ? 120 : 215, cg = ring ? 90 : 175, cb = ring ? 40 : 85;
        int lx = ORB_CX + (rr * icos(0) >> 12), ly = ORB_CY + (rr * isin(0) >> 12);
        for (int a = 1; a <= 24; a++) {
            int ang = a * 4096 / 24;
            int x = ORB_CX + (rr * icos(ang) >> 12), y = ORB_CY + (rr * isin(ang) >> 12);
            line(&p, lx, ly, x, y, cr, cg, cb);
            lx = x;
            ly = y;
        }
    }
    tri(&p, ORB_CX - 4, y0 - 2, ORB_CX + 4, y0 - 2, ORB_CX, y0 - 10, 215, 175, 85);
    tri(&p, ORB_CX - 4, y1 + 2, ORB_CX + 4, y1 + 2, ORB_CX, y1 + 8, 215, 175, 85);
    tri(&p, ORB_CX - ORB_R - 2, ORB_CY - 4, ORB_CX - ORB_R - 2, ORB_CY + 4, ORB_CX - ORB_R - 9, ORB_CY, 215, 175, 85);
    tri(&p, ORB_CX + ORB_R + 2, ORB_CY - 4, ORB_CX + ORB_R + 2, ORB_CY + 4, ORB_CX + ORB_R + 9, ORB_CY, 215, 175, 85);
    tile(&p, ORB_CX - 10, ORB_CY - 12, 3, 3, 225, 225, 240); /* brilho do vidro */
    if (p.full) return 0;
    for (uint32_t i = p.n; i-- > 0;) addPrim(t->ot, p.list[i]);
    return p.n;
}

/* ------------------------------------------------------------------ drivers */

static const HUDStyleDriver s_drivers[HUD_STYLE_COUNT] = {
    { "ECG", draw_ecg },
    { "BARRA", draw_bar },
    { "ROSTO", draw_face },
    { "ORBE", draw_orb },
};

void HUD_Init(void) {
    memset(&s_face, 0, sizeof(s_face));
    /* o retrato só vai para o disco quando o Rosto é o estilo escolhido (AssetCdStager) */
    if (g_HudDefaultStyle == HUD_STYLE_ROSTO) Assets_LoadTimToVram("\\ASSETS\\TEXTURES\\HUD_ROST.TIM;1", &s_face);
    s_face_ok = s_face.vram_rect.w > 0;
    memset(&s_status, 0, sizeof(s_status));
    HUD_UpdateStatus(&s_status, Combat_PlayerHealth(), Combat_PlayerMaxHealth(), Combat_PlayerPoisoned(), 0);
    s_status.hp_ghost_q8 = s_status.hp_current * 256;
    HUD_SetStyle((HealthHudStyle)g_HudDefaultStyle);
}

void HUD_SetStyle(HealthHudStyle style) { s_style = (unsigned)style < HUD_STYLE_COUNT ? style : HUD_STYLE_ECG; }

HealthHudStyle HUD_GetStyle(void) { return s_style; }

const char *HUD_StyleName(HealthHudStyle style) { return (unsigned)style < HUD_STYLE_COUNT ? s_drivers[style].name : "?"; }

uint32_t HUD_DrawWith(HealthHudStyle style, const PlayerStatus *st, uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if ((unsigned)style >= HUD_STYLE_COUNT || st->hp_max <= 0) return 0;
    HudTarget t = { ot, pool, offset, pool_size };
    uint32_t before = *offset;
    uint32_t n = s_drivers[style].draw(st, &t);
    if (n == 0) *offset = before; /* não coube: nada fica pela metade */
    return n;
}

uint32_t HUD_Draw(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    return HUD_DrawWith(s_style, &s_status, ot, pool, offset, pool_size);
}

static void mm_tile(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                    int x0, int y0, int x1, int y1, uint8_t r, uint8_t g, uint8_t b) {
    if (x1 < x0) { int t = x0; x0 = x1; x1 = t; }
    if (y1 < y0) { int t = y0; y0 = y1; y1 = t; }
    int w = x1 - x0, h = y1 - y0;
    if (w < 1) w = 1;
    if (h < 1) h = 1;
    if (*offset + sizeof(TILE) > pool_size) return;
    TILE *t = (TILE *)(pool + *offset);
    setTile(t);
    setXY0(t, SX(x0), SY(y0));
    setWH(t, SX(w), SY(h));
    setRGB0(t, r, g, b);
    addPrim(ot, t);
    *offset += sizeof(TILE);
}

uint32_t HUD_DrawMinimap(const RoomDefinition *room, int32_t px, int32_t pz, int16_t yaw, int force,
                         uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if ((!g_HudLayout.minimap_on && !force) || !ot || !pool || !offset) return 0;
    int mx0 = g_HudLayout.minimap_x > 0 ? g_HudLayout.minimap_x : 250;
    int my0 = g_HudLayout.minimap_y > 0 ? g_HudLayout.minimap_y : 18;
    int sz  = g_HudLayout.minimap_size >= 24 ? g_HudLayout.minimap_size : 52;

    int32_t ax0 = -4096, az0 = -4096, ax1 = 4096, az1 = 4096;
    if (room && room->colliders && room->collider_count > 0 && room->colliders[0].item_id == 0) {
        ax0 = room->colliders[0].x0; az0 = room->colliders[0].z0;
        ax1 = room->colliders[0].x1; az1 = room->colliders[0].z1;
    }
    int32_t ww = ax1 - ax0; if (ww < 512) ww = 512;
    int32_t wh = az1 - az0; if (wh < 512) wh = 512;
    int32_t span = ww > wh ? ww : wh;
    int32_t cx = (ax0 + ax1) / 2, cz = (az0 + az1) / 2;
    int ox = mx0 + sz / 2, oy = my0 + sz / 2;

#define MM_X(vx) (ox + (int)((((int32_t)(vx) - cx) * (sz - 6)) / span))
#define MM_Y(vz) (oy - (int)((((int32_t)(vz) - cz) * (sz - 6)) / span))
    uint32_t before = *offset;
    /* Seta do jogador na frente (adicionada primeiro em ot[0]) */
    int fx = isin(yaw & 4095) * 4 >> 12, fz = -(icos(yaw & 4095) * 4 >> 12);
    int jx = MM_X(px), jy = MM_Y(pz);
    if (*offset + sizeof(TILE) <= pool_size) {
        mm_tile(ot, pool, offset, pool_size, jx - 1 + fx / 2, jy - 1 + fz / 2, jx + 2 + fx / 2, jy + 2 + fz / 2, 250, 225, 65);
    }
    if (room && room->portals) {
        for (uint32_t i = 0; i < room->portal_count; i++) {
            const PortalDefinition *p = &room->portals[i];
            bool tr = p->requires_item && !Interaction_Has(p->requires_item);
            mm_tile(ot, pool, offset, pool_size,
                    MM_X(p->trigger_box.min.vx), MM_Y(p->trigger_box.max.vz),
                    MM_X(p->trigger_box.max.vx), MM_Y(p->trigger_box.min.vz),
                    tr ? 225 : 65, tr ? 60 : 210, 75);
        }
    }
    if (room && room->colliders) {
        for (uint32_t i = 1; i < room->collider_count; i++) {
            const RoomCollider *c = &room->colliders[i];
            if (c->flags & COLLIDER_PISO) continue;
            mm_tile(ot, pool, offset, pool_size, MM_X(c->x0), MM_Y(c->z1), MM_X(c->x1), MM_Y(c->z0), 125, 130, 145);
        }
    }
    mm_tile(ot, pool, offset, pool_size, mx0, my0, mx0 + sz, my0 + sz, 14, 18, 30);
    mm_tile(ot, pool, offset, pool_size, mx0 - 1, my0 - 1, mx0 + sz + 1, my0 + sz + 1, 95, 135, 195);
#undef MM_X
#undef MM_Y
    return (*offset - before) / (uint32_t)sizeof(TILE);
}

uint32_t HUD_DrawRpgBar(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (!g_HudLayout.show_rpg || !ot || !pool || !offset) return 0;
    const RpgStats *st = Rpg_Stats();
    char line[48];
    snprintf(line, sizeof(line), "NV%u  MP %d/%d  %dG", (unsigned)st->level, (int)st->mp, (int)st->mp_max, (int)st->gold);
    if (Font_DrawUiText(ot, pool, offset, pool_size, 1, line, 18, 12, 240, 225, 130)) return 1u;
    return 0u;
}

int HUD_LayoutSelfTest(uint32_t *ot, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    uint32_t off = 0;
    uint32_t pr = HUD_DrawMinimap(NULL, 0, 0, 0, 1, ot, pool, &off, pool_size);
    snprintf(msg, (size_t)max, "minimap_prims=%u layout_xy=(%d,%d)", (unsigned)pr, (int)g_HudLayout.minimap_x, (int)g_HudLayout.minimap_y);
    return pr > 0 ? 1 : 0;
}
