#include "ps1_opt.h"
#include "decal.h"
#include "game_combat.h"
#include "screen.h"
#include "selftest_area.h"
#include <psxgpu.h>
#include <inline_c.h>
#include <string.h>
#include <stdio.h>

#define DECAL_BAD_FLAGS ((1u << 17) | (1u << 14) | (1u << 13))

static Ps1Decal s_decals[DECAL_MAX] PS1_ALIGNED4;
static uint32_t s_count;
static uint32_t s_next;

static int32_t clamp_s16(int32_t v) {
    if (v > 32767) return 32767;
    if (v < -32768) return -32768;
    return v;
}

static void cross_q12(const int32_t a[3], const int32_t b[3], int32_t out[3]) {
    out[0] = (a[1] * b[2] - a[2] * b[1]) >> 12;
    out[1] = (a[2] * b[0] - a[0] * b[2]) >> 12;
    out[2] = (a[0] * b[1] - a[1] * b[0]) >> 12;
}

static void normalize_q12(int32_t v[3]) {
    int32_t sq = v[0] * v[0] + v[1] * v[1] + v[2] * v[2];
    if (sq <= 0) {
        v[0] = 0;
        v[1] = -4096; /* padrão apontando para cima no sistema Y-para-baixo do PS1 */
        v[2] = 0;
        return;
    }
    uint32_t len = Combat_Isqrt((uint32_t)sq);
    if (len == 0) len = 1;
    v[0] = (v[0] * 4096) / (int32_t)len;
    v[1] = (v[1] * 4096) / (int32_t)len;
    v[2] = (v[2] * 4096) / (int32_t)len;
}

void Decal_Init(void) {
    Decal_Clear();
}

void Decal_Clear(void) {
    memset(s_decals, 0, sizeof(s_decals));
    s_count = 0;
    s_next = 0;
}

uint32_t Decal_Count(void) {
    return s_count;
}

int Decal_Add(int32_t x, int32_t y, int32_t z, int16_t nx, int16_t ny, int16_t nz,
              int16_t half_size, uint8_t r, uint8_t g, uint8_t b, uint8_t semi_trans) {
    if (half_size <= 0) return -1;

    int32_t n[3] = { nx, ny, nz };
    normalize_q12(n);

    /* Eixo de referência superior no mundo (-Y no PS1; para chão/teto usa +Z) */
    int32_t cima[3] = { 0, -4096, 0 };
    if (n[1] > 3686 || n[1] < -3686) {
        cima[1] = 0;
        cima[2] = 4096;
    }

    int32_t t[3], bit[3];
    cross_q12(cima, n, t);
    normalize_q12(t);
    cross_q12(n, t, bit);
    normalize_q12(bit);

    int32_t tx = (t[0] * (int32_t)half_size) >> 12;
    int32_t ty = (t[1] * (int32_t)half_size) >> 12;
    int32_t tz = (t[2] * (int32_t)half_size) >> 12;
    int32_t bx = (bit[0] * (int32_t)half_size) >> 12;
    int32_t by = (bit[1] * (int32_t)half_size) >> 12;
    int32_t bz = (bit[2] * (int32_t)half_size) >> 12;

    int32_t cx = x + ((n[0] * DECAL_OFFSET_U) >> 12);
    int32_t cy = y + ((n[1] * DECAL_OFFSET_U) >> 12);
    int32_t cz = z + ((n[2] * DECAL_OFFSET_U) >> 12);

    uint32_t idx = s_next;
    Ps1Decal *d = &s_decals[idx];

    /* Ordem POLY_F4: 0=TL (-t +b), 1=TR (+t +b), 2=BL (-t -b), 3=BR (+t -b) */
    static const int8_t sinais[4][2] = { { -1, 1 }, { 1, 1 }, { -1, -1 }, { 1, -1 } };
    for (int k = 0; k < 4; k++) {
        d->v[k].vx = (int16_t)clamp_s16(cx + sinais[k][0] * tx + sinais[k][1] * bx);
        d->v[k].vy = (int16_t)clamp_s16(cy + sinais[k][0] * ty + sinais[k][1] * by);
        d->v[k].vz = (int16_t)clamp_s16(cz + sinais[k][0] * tz + sinais[k][1] * bz);
        d->v[k].pad = 0;
    }

    d->r = r;
    d->g = g;
    d->b = b;
    d->semi_trans = (uint8_t)(semi_trans != 0);
    d->active = 1;
    d->tile = DECAL_TIPO_MANCHA;

    s_next = (idx + 1u) % DECAL_MAX;
    if (s_count < DECAL_MAX) s_count++;
    return (int)idx;
}

int Decal_AddTipo(uint8_t tile, int32_t x, int32_t y, int32_t z, int16_t nx, int16_t ny, int16_t nz,
                  int16_t half_size, uint8_t r, uint8_t g, uint8_t b, uint8_t semi_trans) {
    int idx = Decal_Add(x, y, z, nx, ny, nz, half_size, r, g, b, semi_trans);
    if (idx >= 0) s_decals[idx].tile = (uint8_t)(tile & 3u);
    return idx;
}

void Decal_GetTileUv(uint8_t tile, uint8_t u_base, uint8_t v_base, uint8_t tile_size,
                     uint8_t *u0, uint8_t *v0, uint8_t *u1, uint8_t *v1) {
    uint8_t tx = (uint8_t)(tile & 1u);
    uint8_t ty = (uint8_t)((tile >> 1) & 1u);
    uint8_t x0 = (uint8_t)(u_base + tx * tile_size);
    uint8_t y0 = (uint8_t)(v_base + ty * tile_size);
    if (u0) *u0 = x0;
    if (v0) *v0 = y0;
    if (u1) *u1 = (uint8_t)(x0 + tile_size - 1u);
    if (v1) *v1 = (uint8_t)(y0 + tile_size - 1u);
}

int Decal_AtlasSelfTest(char *msg, int max) {
    Decal_Clear();
    int i0 = Decal_AddTipo(DECAL_TIPO_MANCHA, 0, 0, 0, 0, -4096, 0, 128, 80, 80, 80, 0);
    int i1 = Decal_AddTipo(DECAL_TIPO_TIRO, 100, 0, 0, 0, -4096, 0, 64, 40, 40, 40, 0);
    int i2 = Decal_AddTipo(DECAL_TIPO_SANGUE, 200, 0, 0, 0, -4096, 0, 160, 180, 20, 20, 1);
    int i3 = Decal_AddTipo(DECAL_TIPO_PEGADA, 300, 0, 0, 0, -4096, 0, 96, 60, 40, 20, 0);
    uint8_t u0, v0, u1, v1;
    Decal_GetTileUv(DECAL_TIPO_PEGADA, 0, 0, 16, &u0, &v0, &u1, &v1);
    int ok = (i0 == 0 && i1 == 1 && i2 == 2 && i3 == 3 &&
              s_decals[i3].tile == DECAL_TIPO_PEGADA &&
              u0 == 16 && v0 == 16 && u1 == 31 && v1 == 31);
    Decal_Clear();
    snprintf(msg, (size_t)max, "tiles=4 pegada_uv=(%u,%u..%u,%u)", u0, v0, u1, v1);
    return ok;
}

static int span4(int16_t a, int16_t b, int16_t c, int16_t d) {
    int16_t lo = a, hi = a;
    if (b < lo) lo = b;
    if (c < lo) lo = c;
    if (d < lo) lo = d;
    if (b > hi) hi = b;
    if (c > hi) hi = c;
    if (d > hi) hi = d;
    return (int)hi - (int)lo;
}

uint32_t Decal_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                    uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (!view || !ot || !prim_pool || !prim_offset || s_count == 0 || ot_length < 4) return 0;

    Screen_SetGteMatrix(view);
    uint32_t drawn = 0;
    const long ot_len = (long)ot_length;

    for (uint32_t i = 0; i < DECAL_MAX; i++) {
        const Ps1Decal *d = &s_decals[i];
        if (!d->active) continue;

        uint32_t off = *prim_offset;
        uint32_t need = sizeof(POLY_F4) + (d->semi_trans ? sizeof(DR_TPAGE) : 0u);
        if (off + need > pool_size) break;

        POLY_F4 *q = (POLY_F4 *)(prim_pool + off);
        gte_ldv3(&d->v[0], &d->v[1], &d->v[2]);
        gte_rtpt();
        uint32_t flag0 = 0;
        gte_stflg(&flag0);
        if (flag0 & DECAL_BAD_FLAGS) continue;
        gte_stsxy3(&q->x0, &q->x1, &q->x2);

        gte_ldv0(&d->v[3]);
        gte_rtps();
        uint32_t flag1 = 0;
        gte_stflg(&flag1);
        if (flag1 & DECAL_BAD_FLAGS) continue;
        gte_stsxy(&q->x3);

        if ((q->x0 < 0 && q->x1 < 0 && q->x2 < 0 && q->x3 < 0) ||
            (q->y0 < 0 && q->y1 < 0 && q->y2 < 0 && q->y3 < 0) ||
            (q->x0 >= SCREEN_W && q->x1 >= SCREEN_W && q->x2 >= SCREEN_W && q->x3 >= SCREEN_W) ||
            (q->y0 >= SCREEN_H && q->y1 >= SCREEN_H && q->y2 >= SCREEN_H && q->y3 >= SCREEN_H)) {
            continue;
        }
        if (span4(q->x0, q->x1, q->x2, q->x3) > 1023 || span4(q->y0, q->y1, q->y2, q->y3) > 511) {
            continue;
        }

        long otz = 0;
        gte_avsz4();
        gte_stotz(&otz);
        if (otz <= 0 || otz >= ot_len) continue;
        long slot = otz > 2 ? otz - 2 : 1;

        setPolyF4(q);
        setRGB0(q, d->r, d->g, d->b);
        if (d->semi_trans) {
            setSemiTrans(q, 1);
            addPrim(ot + slot, q);
            DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + off + sizeof(POLY_F4));
            setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0)); /* ABR 2: B - F (marca escura) */
            addPrim(ot + slot, tp);
            *prim_offset = off + sizeof(POLY_F4) + sizeof(DR_TPAGE);
        } else {
            addPrim(ot + slot, q);
            *prim_offset = off + sizeof(POLY_F4);
        }
        drawn++;
    }
    return drawn;
}

int Decal_SelfTest(char *msg) {
    Decal_Clear();
    int bad = 0;
    if (Decal_Add(0, 0, 1024, 0, 0, -4096, 128, 80, 10, 10, 1) < 0) bad++;
    for (int i = 0; i < DECAL_MAX + 5; i++) {
        if (Decal_Add(0, 0, 1536, 0, -4096, 0, 96, 40, 40, 40, 0) < 0) bad++;
    }
    if (Decal_Count() != DECAL_MAX) bad++;

    MATRIX ident PS1_ALIGNED4;
    memset(&ident, 0, sizeof(ident));
    ident.m[0][0] = 4096;
    ident.m[1][1] = 4096;
    ident.m[2][2] = 4096;
    __asm__ volatile("" ::: "memory");

    uint32_t *ot = g_SelfTestOt;
    ClearOTagR(ot, 1024);
    DrawSync(0);
    uint8_t *pool = (uint8_t *)g_SelfTestReadback;
    uint32_t off = 0;
    uint32_t drawn = Decal_Draw(&ident, ot, 1024, pool, &off, sizeof(g_SelfTestReadback));
    if (drawn == 0 || off == 0) bad++;

    Decal_Clear();
    if (Decal_Count() != 0) bad++;
    if (msg) {
        snprintf(msg, 128, "cap=%d drawn=%u bytes=%u bad=%d", DECAL_MAX, (unsigned)drawn, (unsigned)off, bad);
    }
    return bad == 0;
}
