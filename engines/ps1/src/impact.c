/* G6 (27/10): as partículas de impacto (ver impact.h). Como o clima (weather.c): os pontos vão relativos à câmera e a
 * GTE projeta com a translação 0. */
#include "ps1_libgte.h" /* antes de tudo: o NormalClip dele, não o do psxgte.h */
#include "impact.h"
#include <psxgpu.h>
#include <inline_c.h>
#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include "screen.h"
#include "screen_config.h"

typedef struct {
    int32_t x, y, z;    /* unidades */
    int16_t vx, vy, vz; /* unidades por quadro */
    uint8_t life, kind; /* life = quadros que faltam (0 = livre) */
    uint8_t life_max, frame_ini, frame_max, escala;
    uint8_t r, g, b, pad;
} Bit;

static Bit s_bits[IMPACT_MAX];
static uint32_t s_next, s_seed = 0x1234567u;
static uint8_t s_room_budget = IMPACT_MAX; /* Item 15/15: teto configuravel por sala (4..IMPACT_MAX) */
static int s_dust_ready;
static uint32_t s_dust_clut[8] __attribute__((aligned(4)));
static uint32_t s_dust_pix[32 * 32] __attribute__((aligned(4))); /* 256x32 em 4-bit = 4096 bytes = 1024 words */

#define IMPACT_DUST_VRAM_X 960
#define IMPACT_DUST_VRAM_Y 64
#define IMPACT_DUST_CLUT_X 0
#define IMPACT_DUST_CLUT_Y 494

static void impact_ensure_dust_vram(void) {
    if (s_dust_ready) return;
    s_dust_ready = 1;
    uint16_t *clut16 = (uint16_t *)s_dust_clut;
    clut16[0] = 0x0000u; /* 0 = transparente */
    for (int i = 1; i < 16; i++) {
        uint16_t c5 = (uint16_t)(10 + (i * 21) / 15);
        if (c5 > 31u) c5 = 31u;
        clut16[i] = (uint16_t)(0x8000u | (c5 << 10) | (c5 << 5) | c5);
    }
    static const int8_t lobes[4][3] = { { -2, -2, 9 }, { 3, 2, 8 }, { -1, 3, 7 }, { 3, -3, 7 } };
    uint8_t *nib = (uint8_t *)s_dust_pix;
    for (int y = 0; y < 32; y++) {
        for (int f = 0; f < 8; f++) {
            int fade256 = f == 0 ? 256 : (220 * (8 - f)) / 8;
            for (int x = 0; x < 32; x += 2) {
                uint8_t pair[2];
                for (int k = 0; k < 2; k++) {
                    int px = (x + k) - 15;
                    int py = y - 15;
                    int best = 0;
                    for (int l = 0; l < 4; l++) {
                        int lx = (lobes[l][0] * (8 + f)) / 10;
                        int ly = (lobes[l][1] * (8 + f)) / 10;
                        int rr = lobes[l][2] + (f >> 1);
                        int dx = px - lx, dy = py - ly;
                        int d2 = dx * dx + dy * dy;
                        int r2 = rr * rr;
                        if (d2 < r2) {
                            int v = ((r2 - d2) * 255) / r2;
                            if (v > best) best = v;
                        }
                    }
                    int val = (best * fade256) >> 8;
                    int idx = val < 24 ? 0 : (val * 15 / 255 + 1);
                    if (idx > 15) idx = 15;
                    pair[k] = (uint8_t)idx;
                }
                nib[y * 128 + f * 16 + (x >> 1)] = (uint8_t)((pair[0] & 0x0Fu) | ((pair[1] & 0x0Fu) << 4));
            }
        }
    }
#ifdef __mips__
    RECT cr = { IMPACT_DUST_CLUT_X, IMPACT_DUST_CLUT_Y, 16, 1 };
    RECT pr = { IMPACT_DUST_VRAM_X, IMPACT_DUST_VRAM_Y, 64, 32 };
    LoadImage(&cr, s_dust_clut);
    LoadImage(&pr, s_dust_pix);
    DrawSync(0);
#endif
}

static int32_t rnd(int32_t span) {
    s_seed = s_seed * 1103515245u + 12345u;
    return (int32_t)((s_seed >> 16) % (uint32_t)(2 * span + 1)) - span;
}

void Impact_Clear(void) {
    for (uint32_t i = 0; i < IMPACT_MAX; i++) s_bits[i].life = 0;
    s_next = 0u;
}

void Impact_SetRoomBudget(uint8_t max_alive) {
    if (max_alive < 4u) max_alive = 4u;
    if (max_alive > IMPACT_MAX) max_alive = IMPACT_MAX;
    s_room_budget = max_alive;
    /* apaga excesso caso a sala nova tenha teto menor */
    for (uint32_t i = s_room_budget; i < IMPACT_MAX; i++) s_bits[i].life = 0u;
    if (s_next >= s_room_budget) s_next = 0u;
}

uint8_t Impact_GetRoomBudget(void) { return s_room_budget; }

static Bit *alloc_slot(void) {
    Bit *b = &s_bits[s_next];
    s_next = (s_next + 1u) % s_room_budget;
    return b;
}

void Impact_Spawn(uint8_t kind, int32_t x, int32_t y, int32_t z) {
    static const uint8_t count[IMPACT_TIPOS] = { 8, 6, 4, 6, 2, 4, 3, 6 };
    static const uint8_t life[IMPACT_TIPOS] = { 24, 10, 40, 16, 18, 42, 6, 22 };
    if (kind >= IMPACT_TIPOS) kind = IMPACT_SANGUE;
    if (kind == IMPACT_POEIRA) {
        Impact_SpawnPoeiraEx(x, y, z, 1u, 10u, 128u, 118u, 104u);
        return;
    }
    if (kind == IMPACT_FUMACA) {
        (void)Impact_SpawnVfx(IMPACT_FUMACA, x, y, z, count[kind], 14u, 72u, 72u, 78u);
        return;
    }
    if (kind == IMPACT_IMPACTO_LUZ) {
        (void)Impact_SpawnVfx(IMPACT_IMPACTO_LUZ, x, y, z, count[kind], 12u, 255u, 232u, 180u);
        return;
    }
    for (uint32_t k = 0; k < count[kind]; k++) {
        Bit *b = alloc_slot();
        b->x = x + rnd(40);
        b->y = y + rnd(40);
        b->z = z + rnd(40);
        b->kind = kind;
        b->life = (uint8_t)(life[b->kind] + rnd(4));
        b->life_max = b->life;
        b->frame_ini = 0;
        b->frame_max = 7;
        b->escala = 8;
        b->r = 128; b->g = 128; b->b = 128;
        switch (b->kind) {
        case IMPACT_SANGUE: b->vx = (int16_t)rnd(24); b->vy = (int16_t)(-20 + rnd(12)); b->vz = (int16_t)rnd(24); break;
        case IMPACT_FAISCA: b->vx = (int16_t)rnd(60); b->vy = (int16_t)(-30 + rnd(24)); b->vz = (int16_t)rnd(60); break;
        case IMPACT_FOGO: b->vx = (int16_t)rnd(5); b->vy = (int16_t)(-12 + rnd(5)); b->vz = (int16_t)rnd(5); break;
        case IMPACT_ESTILHACOS: b->vx = (int16_t)rnd(44); b->vy = (int16_t)(-38 + rnd(16)); b->vz = (int16_t)rnd(44); b->r = 152; b->g = 132; b->b = 104; break;
        default: b->vx = (int16_t)rnd(14); b->vy = (int16_t)(-24 + rnd(8)); b->vz = (int16_t)rnd(14); break;
        }
    }
}

uint32_t Impact_SpawnVfx(uint8_t kind, int32_t x, int32_t y, int32_t z, uint8_t count,
                         uint8_t escala, uint8_t r, uint8_t g, uint8_t bcol) {
    if (kind >= IMPACT_TIPOS) kind = IMPACT_FUMACA;
    if (count == 0u) return 0u;
    if (count > s_room_budget) count = s_room_budget;
    if (kind == IMPACT_POEIRA || kind == IMPACT_FUMACA || kind == IMPACT_IMPACTO_LUZ) {
        impact_ensure_dust_vram();
    }
    for (uint32_t k = 0; k < count; k++) {
        Bit *b = alloc_slot();
        b->x = x + rnd(36);
        b->y = y + rnd(24);
        b->z = z + rnd(36);
        b->kind = kind;
        b->escala = escala > 0u ? escala : 10u;
        b->r = r; b->g = g; b->b = bcol;
        b->frame_ini = (kind == IMPACT_POEIRA) ? 1u : 0u;
        b->frame_max = 7u;
        if (kind == IMPACT_FUMACA) {
            b->life = (uint8_t)(38 + rnd(6));
            b->vx = (int16_t)rnd(6); b->vy = (int16_t)(-10 + rnd(3)); b->vz = (int16_t)rnd(6);
        } else if (kind == IMPACT_IMPACTO_LUZ) {
            b->life = (uint8_t)(6 + (rnd(2) > 0 ? 1 : 0));
            b->vx = 0; b->vy = 0; b->vz = 0;
        } else if (kind == IMPACT_ESTILHACOS) {
            b->life = (uint8_t)(24 + rnd(4));
            b->vx = (int16_t)rnd(44); b->vy = (int16_t)(-38 + rnd(14)); b->vz = (int16_t)rnd(44);
        } else if (kind == IMPACT_FOGO) {
            b->life = (uint8_t)(18 + rnd(4));
            b->vx = (int16_t)rnd(5); b->vy = (int16_t)(-12 + rnd(5)); b->vz = (int16_t)rnd(5);
        } else {
            b->life = (uint8_t)(24 + rnd(4));
            b->vx = (int16_t)rnd(24); b->vy = (int16_t)(-20 + rnd(10)); b->vz = (int16_t)rnd(24);
        }
        b->life_max = b->life;
    }
    return count;
}

void Impact_SpawnPoeiraEx(int32_t x, int32_t y, int32_t z, uint8_t frame_ini, uint8_t escala, uint8_t r, uint8_t g, uint8_t bcol) {
    impact_ensure_dust_vram();
    if (frame_ini > 7u) frame_ini = 7u;
    for (uint32_t k = 0; k < 4u; k++) {
        Bit *b = alloc_slot();
        b->x = x + rnd(48);
        b->y = y + rnd(24);
        b->z = z + rnd(48);
        b->kind = IMPACT_POEIRA;
        b->life = (uint8_t)(28 + rnd(4));
        b->life_max = b->life;
        b->frame_ini = frame_ini;
        b->frame_max = 7u;
        b->escala = escala > 0u ? escala : 10u;
        b->r = r; b->g = g; b->b = bcol;
        b->vx = (int16_t)rnd(8);
        b->vy = (int16_t)(-6 + rnd(2));
        b->vz = (int16_t)rnd(8);
    }
}

uint32_t Impact_AliveKind(uint8_t kind) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < IMPACT_MAX; i++) n += (s_bits[i].life && s_bits[i].kind == kind) ? 1u : 0u;
    return n;
}

uint32_t Impact_Alive(void) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < IMPACT_MAX; i++) n += s_bits[i].life ? 1u : 0u;
    return n;
}

static void step(uint32_t frames) {
    for (uint32_t f = 0; f < frames; f++) {
        for (uint32_t i = 0; i < IMPACT_MAX; i++) {
            Bit *b = &s_bits[i];
            if (!b->life) continue;
            b->life--;
            b->x += b->vx;
            b->y += b->vy;
            b->z += b->vz;
            if (b->kind == IMPACT_FOGO) {
                /* a chama sobe devagar, freando, e balança para os lados */
                b->vy = (int16_t)(b->vy * 15 / 16);
                b->vx = (int16_t)(b->vx + rnd(2));
                b->vz = (int16_t)(b->vz + rnd(2));
            } else if (b->kind == IMPACT_POEIRA || b->kind == IMPACT_FUMACA) {
                b->vx = (int16_t)(b->vx * 7 / 8);
                b->vz = (int16_t)(b->vz * 7 / 8);
            } else if (b->kind == IMPACT_IMPACTO_LUZ) {
                /* flash estacionario */
            } else {
                b->vy = (int16_t)(b->vy + 4); /* a gravidade */
                if (b->y > 0) {               /* no chão: estilhacos quicam 1x; sangue para; faisca apaga */
                    b->y = 0;
                    if (b->kind == IMPACT_ESTILHACOS && b->vy > 10) {
                        b->vy = (int16_t)(-b->vy / 2);
                        b->vx = (int16_t)(b->vx / 2);
                        b->vz = (int16_t)(b->vz / 2);
                    } else {
                        b->vx = b->vy = b->vz = 0;
                        if (b->kind == IMPACT_FAISCA && b->life > 2) b->life = 2;
                    }
                }
            }
        }
    }
}

uint32_t Impact_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                     uint32_t vblanks) {
    step(vblanks > 4u ? 4u : vblanks);
    if (!view || !ot || !pool || !offset || !Impact_Alive()) return 0;
    /* a câmera no mundo: c = -Rᵀ·t */
    const int32_t cx = -(((int32_t)view->m[0][0] * view->t[0] + (int32_t)view->m[1][0] * view->t[1] + (int32_t)view->m[2][0] * view->t[2]) >> 12);
    const int32_t cy = -(((int32_t)view->m[0][1] * view->t[0] + (int32_t)view->m[1][1] * view->t[1] + (int32_t)view->m[2][1] * view->t[2]) >> 12);
    const int32_t cz = -(((int32_t)view->m[0][2] * view->t[0] + (int32_t)view->m[1][2] * view->t[1] + (int32_t)view->m[2][2] * view->t[2]) >> 12);
    MATRIX m = *view;
    m.t[0] = m.t[1] = m.t[2] = 0;
    Screen_SetGteMatrix(&m);
    uint32_t drawn = 0, off = *offset;
    for (uint32_t i = 0; i < IMPACT_MAX; i++) {
        const Bit *b = &s_bits[i];
        if (!b->life) continue;
        int32_t x = b->x - cx, y = b->y - cy, z = b->z - cz;
        if (x < -32000 || x > 32000 || y < -32000 || y > 32000 || z < -32000 || z > 32000) continue;
        SVECTOR v = { (int16_t)x, (int16_t)y, (int16_t)z, 0 };
        long sxy = 0, pz = 0, flag = 0;
        long otz = RotTransPers(&v, &sxy, &pz, &flag);
        if (flag & (1u << 17 | 1u << 14 | 1u << 13 | 1u << 18)) continue;
        if (otz <= 4 || otz >= (long)ot_len) continue;
        int16_t sx = (int16_t)(sxy & 0xFFFF), sy = (int16_t)(sxy >> 16);
        if (sx < 0 || sx >= SCREEN_W || sy < 0 || sy >= SCREEN_H) continue;
        if (b->kind == IMPACT_POEIRA || b->kind == IMPACT_FUMACA || b->kind == IMPACT_IMPACTO_LUZ) {
            if (off + sizeof(POLY_FT4) > pool_size) break;
            impact_ensure_dust_vram();
            uint32_t age = b->life_max > b->life ? (uint32_t)(b->life_max - b->life) : 0u;
            uint32_t span = b->frame_max >= b->frame_ini ? (uint32_t)(b->frame_max - b->frame_ini + 1u) : 1u;
            uint32_t fr = (uint32_t)b->frame_ini + (age * span) / (b->life_max ? b->life_max : 1u);
            if (fr > 7u) fr = 7u;
            int16_t half = (int16_t)((int32_t)b->escala + (int32_t)((age * b->escala) / 28u));
            if (b->kind == IMPACT_IMPACTO_LUZ) half = (int16_t)((int32_t)b->escala + (int32_t)(b->life * 2u));
            if (otz > (long)(ot_len / 4u)) half = (int16_t)((half * 2) / 3);
            if (half < 4) half = 4;
            uint8_t u0 = (uint8_t)(fr * 32u);
            uint8_t u1 = (uint8_t)(u0 + 31u);
            POLY_FT4 *pq = (POLY_FT4 *)(pool + off);
            setPolyFT4(pq);
            setSemiTrans(pq, 1);
            setXY4(pq, (int16_t)(sx - half), (int16_t)(sy - half), (int16_t)(sx + half), (int16_t)(sy - half),
                   (int16_t)(sx - half), (int16_t)(sy + half), (int16_t)(sx + half), (int16_t)(sy + half));
            setUV4(pq, u0, IMPACT_DUST_VRAM_Y, u1, IMPACT_DUST_VRAM_Y,
                   u0, (uint8_t)(IMPACT_DUST_VRAM_Y + 31u), u1, (uint8_t)(IMPACT_DUST_VRAM_Y + 31u));
            /* modo 1 (B+F) p/ flash luminoso; modo 0 (B/2+F/2) p/ poeira e fumaca */
            setTPage(pq, 0, b->kind == IMPACT_IMPACTO_LUZ ? 1 : 0, IMPACT_DUST_VRAM_X, 0);
            setClut(pq, IMPACT_DUST_CLUT_X, IMPACT_DUST_CLUT_Y);
            setRGB0(pq, b->r, b->g, b->b);
            addPrim(ot + otz, pq);
            off += sizeof(POLY_FT4);
            drawn++;
            continue;
        }
        if (off + sizeof(TILE) + sizeof(DR_TPAGE) > pool_size) break;
        int16_t size = otz < (long)(ot_len / 16u) ? 3 : 2;
        if (b->kind == IMPACT_FOGO) size = (int16_t)(size + (b->life > 10 ? 1 : 0)); /* a língua nova é maior */
        TILE *t = (TILE *)(pool + off);
        setTile(t);
        setXY0(t, sx, sy);
        setWH(t, size, size);
        uint8_t fade = b->life > 8 ? 255 : (uint8_t)(b->life * 32u);
        switch (b->kind) {
        case IMPACT_SANGUE: setRGB0(t, 120, 6, 6); break;
        case IMPACT_FAISCA: setRGB0(t, fade, fade * 3 / 4, fade / 4); setSemiTrans(t, 1); break;
        case IMPACT_POEIRA: setRGB0(t, 70, 64, 56); setSemiTrans(t, 1); break;
        case IMPACT_FOGO: /* nova: amarela; no meio: laranja; no fim: vermelho escuro (somando na tela) */
            if (b->life > 12) setRGB0(t, 255, 200, 80);
            else if (b->life > 6) setRGB0(t, 230, 110, 20);
            else setRGB0(t, (uint8_t)(b->life * 24u), (uint8_t)(b->life * 4u), 0);
            setSemiTrans(t, 1);
            break;
        case IMPACT_ESTILHACOS: setRGB0(t, b->r, b->g, b->b); break;
        default: setRGB0(t, fade / 3, fade / 2, fade / 2); setSemiTrans(t, 1); break;
        }
        addPrim(ot + otz, t);
        off += sizeof(TILE);
        drawn++;
        if (b->kind != IMPACT_SANGUE && b->kind != IMPACT_ESTILHACOS) {
            /* o modo de mistura: faísca e respingo somam (1), a poeira é meio a meio (0) */
            DR_TPAGE *tp = (DR_TPAGE *)(pool + off);
            setDrawTPage(tp, 0, 1, getTPage(0, b->kind == IMPACT_POEIRA ? 0 : 1, 0, 0));
            addPrim(ot + otz, tp);
            off += sizeof(DR_TPAGE);
            drawn++;
        }
    }
    *offset = off;
    return drawn;
}


/* Bloco 1 (29/10): o brilho no cano: um ponto de 2x2 que soma (o modo 1), no ponto do mundo, por cima de tudo perto */
/* 07/11/2026: o cabo da travessia: uma linha entre dois pontos do mundo (a mesma conta da câmera do Impact_Draw). */
void Impact_DrawCabo(const MATRIX *view, int32_t x0, int32_t y0, int32_t z0, int32_t x1, int32_t y1, int32_t z1, uint32_t *ot, uint32_t ot_len,
                     uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    Impact_DrawLinha(view, x0, y0, z0, x1, y1, z1, 40, 40, 44, ot, ot_len, pool, offset, pool_size);
}

/* F3 (28/11/2026): a mesma linha com a cor (o arame das caixas e das portas no menu de depuração). 1 = desenhou. */
int Impact_DrawLinha(const MATRIX *view, int32_t x0, int32_t y0, int32_t z0, int32_t x1, int32_t y1, int32_t z1, uint8_t cr, uint8_t cg,
                     uint8_t cb, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (!view || !ot || !pool || !offset || *offset + sizeof(LINE_F2) > pool_size) return 0;
    const int32_t cx = -(((int32_t)view->m[0][0] * view->t[0] + (int32_t)view->m[1][0] * view->t[1] + (int32_t)view->m[2][0] * view->t[2]) >> 12);
    const int32_t cy = -(((int32_t)view->m[0][1] * view->t[0] + (int32_t)view->m[1][1] * view->t[1] + (int32_t)view->m[2][1] * view->t[2]) >> 12);
    const int32_t cz = -(((int32_t)view->m[0][2] * view->t[0] + (int32_t)view->m[1][2] * view->t[1] + (int32_t)view->m[2][2] * view->t[2]) >> 12);
    x0 -= cx; y0 -= cy; z0 -= cz;
    x1 -= cx; y1 -= cy; z1 -= cz;
    if (x0 < -32000 || x0 > 32000 || y0 < -32000 || y0 > 32000 || z0 < -32000 || z0 > 32000) return 0;
    if (x1 < -32000 || x1 > 32000 || y1 < -32000 || y1 > 32000 || z1 < -32000 || z1 > 32000) return 0;
    MATRIX m = *view;
    m.t[0] = m.t[1] = m.t[2] = 0;
    Screen_SetGteMatrix(&m);
    SVECTOR a = { (int16_t)x0, (int16_t)y0, (int16_t)z0, 0 }, b = { (int16_t)x1, (int16_t)y1, (int16_t)z1, 0 };
    long sa = 0, sb = 0, pz = 0, fa = 0, fb = 0;
    long oa = RotTransPers(&a, &sa, &pz, &fa), ob = RotTransPers(&b, &sb, &pz, &fb);
    /* uma ponta atrás da câmera ou fora do alcance da GTE: não desenha, em vez de uma linha cruzando a tela */
    const long fora = 1u << 17 | 1u << 14 | 1u << 13 | 1u << 18;
    if ((fa | fb) & fora) return 0;
    long otz = oa < ob ? oa : ob;
    if (otz <= 4 || otz >= (long)ot_len) return 0;
    LINE_F2 *l = (LINE_F2 *)(pool + *offset);
    setLineF2(l);
    setXY2(l, (int16_t)(sa & 0xFFFF), (int16_t)(sa >> 16), (int16_t)(sb & 0xFFFF), (int16_t)(sb >> 16));
    setRGB0(l, cr, cg, cb);
    addPrim(ot + otz, l);
    *offset += sizeof(LINE_F2);
    return 1;
}

uint32_t Impact_DrawGlint(const MATRIX *view, int32_t x, int32_t y, int32_t z, uint32_t *ot, uint32_t ot_len, uint8_t *pool,
                          uint32_t *offset, uint32_t pool_size) {
    if (!view || *offset + sizeof(TILE) + sizeof(DR_TPAGE) > pool_size) return 0;
    /* como no Impact_Draw: o ponto perto da câmera (c = -Rᵀ·t), sem a translação na GTE (as coordenadas cabem em 16 bits) */
    const int32_t cx = -(((int32_t)view->m[0][0] * view->t[0] + (int32_t)view->m[1][0] * view->t[1] + (int32_t)view->m[2][0] * view->t[2]) >> 12);
    const int32_t cy = -(((int32_t)view->m[0][1] * view->t[0] + (int32_t)view->m[1][1] * view->t[1] + (int32_t)view->m[2][1] * view->t[2]) >> 12);
    const int32_t cz = -(((int32_t)view->m[0][2] * view->t[0] + (int32_t)view->m[1][2] * view->t[1] + (int32_t)view->m[2][2] * view->t[2]) >> 12);
    x -= cx;
    y -= cy;
    z -= cz;
    if (x < -32000 || x > 32000 || y < -32000 || y > 32000 || z < -32000 || z > 32000) return 0;
    MATRIX m = *view;
    m.t[0] = m.t[1] = m.t[2] = 0;
    Screen_SetGteMatrix(&m);
    SVECTOR v = { (int16_t)x, (int16_t)y, (int16_t)z, 0 };
    long sxy = 0, pz = 0, flag = 0;
    long otz = RotTransPers(&v, &sxy, &pz, &flag);
    if (flag & (1u << 17 | 1u << 14 | 1u << 13 | 1u << 18)) return 0;
    if (otz <= 4 || otz >= (long)ot_len) return 0;
    int16_t sx = (int16_t)(sxy & 0xFFFF), sy = (int16_t)(sxy >> 16);
    if (sx < 1 || sx >= SCREEN_W - 2 || sy < 1 || sy >= SCREEN_H - 2) return 0;
    uint32_t off = *offset;
    TILE *t = (TILE *)(pool + off);
    setTile(t);
    setXY0(t, sx - 1, sy - 1);
    setWH(t, 2, 2);
    setRGB0(t, 255, 250, 220);
    setSemiTrans(t, 1);
    long at = otz > 8 ? otz - 8 : 1; /* um pouco à frente da arma */
    addPrim(ot + at, t);
    off += sizeof(TILE);
    DR_TPAGE *tp = (DR_TPAGE *)(pool + off);
    setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
    addPrim(ot + at, tp);
    off += sizeof(DR_TPAGE);
    *offset = off;
    return 2;
}

int Impact_PoeiraSelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg) {
    Impact_Clear();
    Impact_Spawn(IMPACT_POEIRA, 0, 0, 4096);
    uint8_t first_epona = 99u;
    for (uint32_t i = 0; i < IMPACT_MAX; i++) {
        if (s_bits[i].life > 0u && s_bits[i].kind == IMPACT_POEIRA) {
            first_epona = s_bits[i].frame_ini;
            break;
        }
    }
    Impact_SpawnPoeiraEx(256, 0, 4096, 0u, 14u, 255u, 42u, 236u);
    uint8_t has_f0 = 0u;
    for (uint32_t i = 0; i < IMPACT_MAX; i++) {
        if (s_bits[i].life > 0u && s_bits[i].kind == IMPACT_POEIRA && s_bits[i].frame_ini == 0u) {
            has_f0 = 1u;
            break;
        }
    }

    MATRIX v;
    memset(&v, 0, sizeof(v));
    v.m[0][0] = 4096;
    v.m[1][1] = 4096;
    v.m[2][2] = 4096;
    ClearOTagR(ot, (int)ot_len);
    uint32_t off = 0u;
    uint32_t drawn = Impact_Draw(&v, ot, ot_len, pool, &off, pool_size, 1u);
    int ok = (first_epona == 1u) && (has_f0 == 1u) && (drawn >= 2u) && s_dust_ready;
    if (msg) snprintf(msg, 120, "epona_ini=%u f0=%u drawn=%u vram_ok=%d", (unsigned)first_epona, (unsigned)has_f0, (unsigned)drawn, s_dust_ready);
    Impact_Clear();
    return ok;
}

int Impact_VfxSelfTest(char *msg, int max) {
    uint8_t ant = s_room_budget;
    Impact_Clear();
    Impact_SetRoomBudget(12u);

    /* 1. Teto por sala: pedir 30 particulas nunca pode passar de 12 vivas */
    (void)Impact_SpawnVfx(IMPACT_FUMACA, 0, -500, 4096, 30u, 14u, 80u, 80u, 90u);
    uint32_t vivos_fum = Impact_Alive();
    int cap_ok = (vivos_fum <= 12u && Impact_AliveKind(IMPACT_FUMACA) == vivos_fum);

    /* 2. Flash de luz e estilhacos respeitam o mesmo pool */
    (void)Impact_SpawnVfx(IMPACT_IMPACTO_LUZ, 0, -500, 4096, 3u, 12u, 255u, 230u, 180u);
    (void)Impact_SpawnVfx(IMPACT_ESTILHACOS, 0, -500, 4096, 4u, 8u, 160u, 140u, 110u);
    uint32_t total = Impact_Alive();
    int mix_ok = (total <= 12u && Impact_AliveKind(IMPACT_IMPACTO_LUZ) == 3u && Impact_AliveKind(IMPACT_ESTILHACOS) == 4u);

    /* 3. Avanca tempo -> todas morrem naturalmente sem vazamento */
    for (int i = 0; i < 60; i++) step(1u);
    int die_ok = (Impact_Alive() == 0u);

    Impact_SetRoomBudget(ant);
    Impact_Clear();
    int ok = cap_ok && mix_ok && die_ok;
    if (msg && max > 0)
        snprintf(msg, (size_t)max, "cap=%u/12 mix=%u flash+shards+smoke die_ok=%d",
                 (unsigned)vivos_fum, (unsigned)total, die_ok);
    return ok;
}
