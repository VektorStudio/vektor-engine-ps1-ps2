/**
 * ==============================================================================
 * PS1 ENGINE - TENTÁCULOS PROCEDURAIS (MORPHA / OOT) - IMPLEMENTAÇÃO C99 PS1
 * ==============================================================================
 */

#include "tentaculo.h"
#include "atmosphere.h"
#include "ps1_libgte.h"
#include <psxgpu.h>
#include <stdio.h>
#include <string.h>

static uint8_t tent_lerp_u8(uint8_t a, uint8_t b, int32_t k12) {
    int32_t v = (int32_t)a + ((((int32_t)b - (int32_t)a) * k12) >> 12);
    return (uint8_t)(v < 0 ? 0 : (v > 255 ? 255 : v));
}

void Tentaculo_Init(TentaculoInst *t, SVECTOR base_pos, SVECTOR target_pos, uint8_t nodes, int16_t length, uint8_t semi) {
    if (!t) return;
    t->base_pos = base_pos;
    t->target_pos = target_pos;
    t->node_count = nodes < 6 ? 6 : (nodes > TENT_MAX_NODES ? TENT_MAX_NODES : nodes);
    t->estado = TENT_SWAY;
    t->semi = semi ? 1u : 0u;
    t->freq_q4 = 24;
    t->length = length > 512 ? length : 4096;
    t->amplitude = 512;
    t->r_base = 240;
    t->r_tip = 64;
    t->curl_radius = 440;
    t->blend_q12 = 3400;
    t->phase = 0;
    t->col_base[0] = 60;  t->col_base[1] = 152; t->col_base[2] = 255;
    t->col_tip[0]  = 190; t->col_tip[1]  = 238; t->col_tip[2]  = 255;
    Tentaculo_Update(t, 1u);
}

void Tentaculo_SetState(TentaculoInst *t, TentaculoEstado estado, uint16_t blend_q12) {
    if (!t) return;
    t->estado = (uint8_t)estado;
    t->blend_q12 = blend_q12 > 4096u ? 4096u : blend_q12;
}

void Tentaculo_Update(TentaculoInst *t, uint32_t vblanks) {
    if (!t || t->node_count < 2) return;
    if (vblanks > 8u) vblanks = 8u;
    uint32_t inc = (uint32_t)t->freq_q4 * vblanks * 4u;
    t->phase = (uint16_t)((t->phase + inc) & 4095u);

    int32_t segs = (int32_t)(t->node_count - 1u);
    int32_t dx = t->target_pos.vx - t->base_pos.vx;
    int32_t dy = t->target_pos.vy - t->base_pos.vy;
    int32_t dz = t->target_pos.vz - t->base_pos.vz;

    for (int32_t i = 0; i <= segs; i++) {
        int32_t s12 = (i * 4096) / segs;
        int32_t ang = ((int32_t)t->phase - i * 240) & 4095;
        int32_t sw = (isin(ang) * t->amplitude) >> 12;
        int32_t sw_s = (sw * s12) >> 12;
        /* Arco senoidal (isin 0..2048 => 0..1..0) */
        int32_t arc = isin((s12 >> 1) & 4095);

        int32_t px = t->base_pos.vx + ((dx * s12) >> 12);
        int32_t py = t->base_pos.vy + ((dy * s12) >> 12) - ((arc * (t->length / 3)) >> 12);
        int32_t pz = t->base_pos.vz + ((dz * s12) >> 12);

        if (t->estado == TENT_SWAY) {
            px += sw_s;
            pz += (icos(ang) * t->amplitude * s12) >> 24;
            py -= (t->length * s12) >> 14;
        } else if (t->estado == TENT_CURL && s12 > 2293) {
            int32_t u12 = ((s12 - 2293) * 4096) / (4096 - 2293);
            int32_t c_ang = ((u12 * 3) >> 1) & 4095;
            int32_t rc = (t->curl_radius * (4096 - (u12 >> 2))) >> 12;
            px = t->target_pos.vx + ((icos(c_ang) * rc) >> 12);
            pz = t->target_pos.vz + ((isin(c_ang) * rc) >> 12);
            py = t->target_pos.vy - ((u12 * 320) >> 12);
        } else if (t->estado == TENT_LIFT) {
            int32_t sway_top = (isin((int32_t)t->phase) * t->amplitude) >> 12;
            px = t->base_pos.vx + ((sway_top * s12) >> 12);
            py = t->base_pos.vy - ((t->length * 3 * s12) >> 14);
            pz = t->base_pos.vz + ((icos((int32_t)t->phase) * (t->amplitude / 2) * s12) >> 24);
        } else {
            px += (sw_s * (4096 - (int32_t)t->blend_q12)) >> 12;
        }

        t->nodes[i].vx = (int16_t)px;
        t->nodes[i].vy = (int16_t)py;
        t->nodes[i].vz = (int16_t)pz;
        t->nodes[i].pad = 0;
    }
}

uint32_t Tentaculo_Draw(const TentaculoInst *t, const MATRIX *view, uint32_t *ot, uint32_t ot_len,
                        uint8_t *pool, uint32_t *off, uint32_t pool_size) {
    if (!t || !view || !ot || !pool || !off || t->node_count < 2) return 0;
    int32_t segs = (int32_t)(t->node_count - 1u);
    int32_t h = Atmosphere_CurrentH();
    uint32_t drawn = 0;

    for (int32_t i = 0; i < segs; i++) {
        SVECTOR va = t->nodes[i], vb = t->nodes[i + 1];
        int32_t ax = ((view->m[0][0] * va.vx + view->m[0][1] * va.vy + view->m[0][2] * va.vz) >> 12) + view->t[0];
        int32_t ay = ((view->m[1][0] * va.vx + view->m[1][1] * va.vy + view->m[1][2] * va.vz) >> 12) + view->t[1];
        int32_t az = ((view->m[2][0] * va.vx + view->m[2][1] * va.vy + view->m[2][2] * va.vz) >> 12) + view->t[2];
        int32_t bx = ((view->m[0][0] * vb.vx + view->m[0][1] * vb.vy + view->m[0][2] * vb.vz) >> 12) + view->t[0];
        int32_t by = ((view->m[1][0] * vb.vx + view->m[1][1] * vb.vy + view->m[1][2] * vb.vz) >> 12) + view->t[1];
        int32_t bz = ((view->m[2][0] * vb.vx + view->m[2][1] * vb.vy + view->m[2][2] * vb.vz) >> 12) + view->t[2];
        if (az < 96 || bz < 96) continue;

        int32_t otz = (az + bz) >> 3;
        if (otz <= 1 || (uint32_t)otz >= ot_len) continue;
        if (*off + sizeof(POLY_G4) + sizeof(DR_TPAGE) > pool_size) break;

        int32_t sx0 = 160 + h * ax / az, sy0 = 120 + h * ay / az;
        int32_t sx1 = 160 + h * bx / bz, sy1 = 120 + h * by / bz;

        int32_t s0 = (i * 4096) / segs;
        int32_t s1 = ((i + 1) * 4096) / segs;
        int32_t r0 = t->r_base + (((t->r_tip - t->r_base) * s0) >> 12);
        int32_t r1 = t->r_base + (((t->r_tip - t->r_base) * s1) >> 12);
        int32_t p0 = (h * r0) / az; if (p0 < 1) p0 = 1;
        int32_t p1 = (h * r1) / bz; if (p1 < 1) p1 = 1;

        int32_t dx = sx1 - sx0, dy = sy1 - sy0;
        int32_t nx = -dy, ny = dx;
        int32_t absn = (nx < 0 ? -nx : nx) + (ny < 0 ? -ny : ny);
        if (absn < 1) { nx = 1; ny = 0; absn = 1; }
        int32_t wx0 = (nx * p0) / absn, wy0 = (ny * p0) / absn;
        int32_t wx1 = (nx * p1) / absn, wy1 = (ny * p1) / absn;

        uint8_t rA = tent_lerp_u8(t->col_base[0], t->col_tip[0], s0);
        uint8_t gA = tent_lerp_u8(t->col_base[1], t->col_tip[1], s0);
        uint8_t bA = tent_lerp_u8(t->col_base[2], t->col_tip[2], s0);
        uint8_t rB = tent_lerp_u8(t->col_base[0], t->col_tip[0], s1);
        uint8_t gB = tent_lerp_u8(t->col_base[1], t->col_tip[1], s1);
        uint8_t bB = tent_lerp_u8(t->col_base[2], t->col_tip[2], s1);

        POLY_G4 *q = (POLY_G4 *)(pool + *off);
        setPolyG4(q);
        if (t->semi) setSemiTrans(q, 1);
        setXY4(q,
               (int16_t)(sx0 - wx0), (int16_t)(sy0 - wy0),
               (int16_t)(sx0 + wx0), (int16_t)(sy0 + wy0),
               (int16_t)(sx1 - wx1), (int16_t)(sy1 - wy1),
               (int16_t)(sx1 + wx1), (int16_t)(sy1 + wy1));
        setRGB0(q, rA, gA, bA);
        setRGB1(q, (uint8_t)(rA * 3 / 4), (uint8_t)(gA * 3 / 4), (uint8_t)(bA * 3 / 4));
        setRGB2(q, rB, gB, bB);
        setRGB3(q, (uint8_t)(rB * 3 / 4), (uint8_t)(gB * 3 / 4), (uint8_t)(bB * 3 / 4));
        addPrim(ot + otz, q);
        *off += sizeof(POLY_G4);
        drawn++;

        if (t->semi) {
            DR_TPAGE *tp = (DR_TPAGE *)(pool + *off);
            setDrawTPage(tp, 0, 1, getTPage(0, 0, 0, 0));
            addPrim(ot + otz, tp);
            *off += sizeof(DR_TPAGE);
            drawn++;
        }
    }
    return drawn;
}

int Tentaculo_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg) {
    TentaculoInst t;
    SVECTOR base = { 0, 0, 0, 0 };
    SVECTOR tgt  = { 1500, -1000, 4096, 0 };
    Tentaculo_Init(&t, base, tgt, 12u, 4096, 1u);
    Tentaculo_SetState(&t, TENT_SWAY, 1800u);
    Tentaculo_Update(&t, 4u);
    SVECTOR p_sway = t.nodes[11];

    Tentaculo_SetState(&t, TENT_LUNGE, 3800u);
    Tentaculo_Update(&t, 8u);
    SVECTOR p_lunge = t.nodes[11];

    Tentaculo_SetState(&t, TENT_CURL, 4096u);
    Tentaculo_Update(&t, 12u);

    MATRIX view;
    memset(&view, 0, sizeof(view));
    view.m[0][0] = 4096;
    view.m[1][1] = 4096;
    view.m[2][2] = 4096;
    view.t[2] = 5120;

    ClearOTagR(ot, (int)ot_len);
    uint32_t off = 0u;
    uint32_t prims = Tentaculo_Draw(&t, &view, ot, ot_len, pool, &off, pool_size);

    int moved = (p_lunge.vx != p_sway.vx) || (p_lunge.vy != p_sway.vy) || (p_lunge.vz != p_sway.vz);
    int ok = (t.node_count == 12u) && moved && (prims >= 4u) && (off > 0u);
    if (msg) {
        snprintf(msg, 120, "nos=%u mov=%d prims=%u off=%u", (unsigned)t.node_count, moved, (unsigned)prims, (unsigned)off);
    }
    return ok;
}
