#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "fisica_mundo.h"
#include "collision.h"
#include "game_combat.h"
#include "screen.h"
#include "script_vm.h"
#include <psxgpu.h>
#include <psxgte.h>
#include <stdio.h>
#include <string.h>

typedef struct {
    bool    active;
    int32_t x, y, z, hw, hh;
    int32_t plate_x, plate_z;
    uint8_t plate_signal;
    bool    on_plate;
} CaixaItem;

typedef struct {
    bool    active;
    int32_t ax, ay, az, bx, by, bz;
    int32_t x, y, z;
    int32_t hw, hd, speed_ups;
    int32_t t_q12;
    int8_t  dir;
} PlatItem;

typedef struct {
    bool    active;
    int32_t x, z, y_bottom, y_top, radius;
} EscadaItem;

typedef struct {
    bool    active;
    int32_t x0, z0, x1, z1, surface_y, bottom_y;
} AguaItem;

static CaixaItem  s_caixas[CAIXA_MAX];
static PlatItem   s_plats[PLAT_MAX];
static EscadaItem s_escadas[ESCADA_MAX];
static AguaItem   s_aguas[AGUA_MAX];
static bool       s_on_ladder = false;
static bool       s_in_water = false;
static int32_t    s_oxygen = 1000;

const RoomFisicaObj __attribute__((weak)) g_RoomFisicaObjs[1] = { { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } };
const uint32_t __attribute__((weak)) g_RoomFisicaCount = 0;

void Fisica_Reset(void) {
    memset(s_caixas, 0, sizeof(s_caixas));
    memset(s_plats, 0, sizeof(s_plats));
    memset(s_escadas, 0, sizeof(s_escadas));
    memset(s_aguas, 0, sizeof(s_aguas));
    s_on_ladder = false;
    s_in_water = false;
    s_oxygen = 1000;
}

void Fisica_CarregarDaSala(uint32_t room_id) {
    Fisica_Reset();
    if (g_RoomFisicaCount == 0) return;
    for (uint32_t i = 0; i < g_RoomFisicaCount; i++) {
        const RoomFisicaObj *o = &g_RoomFisicaObjs[i];
        if (o->room_id != room_id) continue;
        switch (o->tipo) {
        case FISICA_OBJ_CAIXA:
            Fisica_AddCaixa(o->x0, o->y0, o->z0, o->hw, o->hh, o->x1, o->z1, o->sinal);
            break;
        case FISICA_OBJ_PLATAFORMA:
            Fisica_AddPlataforma(o->x0, o->y0, o->z0, o->x1, o->y1, o->z1, o->hw, o->hh, o->speed);
            break;
        case FISICA_OBJ_ESCADA:
            Fisica_AddEscada(o->x0, o->z0, o->y0, o->y1, o->hw);
            break;
        case FISICA_OBJ_AGUA:
            Fisica_AddAgua(o->x0, o->z0, o->x1, o->z1, o->y0, o->y1);
            break;
        default:
            break;
        }
    }
}

int Fisica_AddCaixa(int32_t x, int32_t y, int32_t z, int32_t half_w, int32_t half_h,
                    int32_t plate_x, int32_t plate_z, uint8_t plate_signal) {
    for (int i = 0; i < CAIXA_MAX; i++) {
        if (!s_caixas[i].active) {
            s_caixas[i].active = true;
            s_caixas[i].x = x; s_caixas[i].y = y; s_caixas[i].z = z;
            s_caixas[i].hw = half_w > 0 ? half_w : 400;
            s_caixas[i].hh = half_h > 0 ? half_h : 400;
            s_caixas[i].plate_x = plate_x;
            s_caixas[i].plate_z = plate_z;
            s_caixas[i].plate_signal = plate_signal;
            s_caixas[i].on_plate = false;
            return i;
        }
    }
    return -1;
}

int Fisica_CaixaCount(void) {
    int c = 0;
    for (int i = 0; i < CAIXA_MAX; i++) if (s_caixas[i].active) c++;
    return c;
}

bool Fisica_CaixaNaPlaca(int idx) {
    return idx >= 0 && idx < CAIXA_MAX && s_caixas[idx].active && s_caixas[idx].on_plate;
}

void Fisica_CaixaPos(int idx, int32_t *x, int32_t *y, int32_t *z) {
    if (idx < 0 || idx >= CAIXA_MAX || !s_caixas[idx].active) return;
    if (x) *x = s_caixas[idx].x;
    if (y) *y = s_caixas[idx].y;
    if (z) *z = s_caixas[idx].z;
}

bool Fisica_TryPush(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t dx, int32_t dz) {
    if (dx == 0 && dz == 0) return false;
    bool moved_any = false;
    for (int i = 0; i < CAIXA_MAX; i++) {
        CaixaItem *c = &s_caixas[i];
        if (!c->active) continue;
        int32_t reach = c->hw + COLLISION_RADIUS + 180;
        int32_t vx = c->x - px, vz = c->z - pz, vy = c->y - py;
        if (vy < -900 || vy > 500) continue;
        if (vx > reach || vx < -reach || vz > reach || vz < -reach) continue;
        /* So empurra na direcao em que o jogador esta indo */
        if (vx * dx + vz * dz <= 0) continue;
        int32_t nx = c->x + dx, nz = c->z + dz;
        if (room) {
            Collision_KeepInRoom(room, &nx, &nz);
            Collision_Resolve(room, &nx, &nz, c->y, c->hw);
        }
        if (nx != c->x || nz != c->z) {
            c->x = nx; c->z = nz;
            moved_any = true;
            if (c->plate_signal > 0) {
                int32_t pdx = c->x - c->plate_x, pdz = c->z - c->plate_z;
                bool now_on = (pdx * pdx + pdz * pdz) <= (c->hw * c->hw);
                if (now_on && !c->on_plate) Script_Post(SCRIPT_EV_SINAL, c->plate_signal);
                c->on_plate = now_on;
            }
        }
    }
    return moved_any;
}

int Fisica_AddPlataforma(int32_t ax, int32_t ay, int32_t az, int32_t bx, int32_t by, int32_t bz,
                         int32_t half_w, int32_t half_d, int32_t speed_ups) {
    for (int i = 0; i < PLAT_MAX; i++) {
        if (!s_plats[i].active) {
            s_plats[i].active = true;
            s_plats[i].ax = ax; s_plats[i].ay = ay; s_plats[i].az = az;
            s_plats[i].bx = bx; s_plats[i].by = by; s_plats[i].bz = bz;
            s_plats[i].x = ax;  s_plats[i].y = ay;  s_plats[i].z = az;
            s_plats[i].hw = half_w > 0 ? half_w : 768;
            s_plats[i].hd = half_d > 0 ? half_d : 768;
            s_plats[i].speed_ups = speed_ups > 0 ? speed_ups : 1024;
            s_plats[i].t_q12 = 0;
            s_plats[i].dir = 1;
            return i;
        }
    }
    return -1;
}

void Fisica_PlatPos(int idx, int32_t *x, int32_t *y, int32_t *z) {
    if (idx < 0 || idx >= PLAT_MAX || !s_plats[idx].active) return;
    if (x) *x = s_plats[idx].x;
    if (y) *y = s_plats[idx].y;
    if (z) *z = s_plats[idx].z;
}

void Fisica_StepPlataformas(uint32_t dt_ms, int32_t *px, int32_t *py, int32_t *pz, bool *on_plat) {
    if (on_plat) *on_plat = false;
    if (dt_ms == 0) return;
    for (int i = 0; i < PLAT_MAX; i++) {
        PlatItem *p = &s_plats[i];
        if (!p->active) continue;
        int32_t ox = p->x, oy = p->y, oz = p->z;
        int32_t dx = p->bx - p->ax, dy = p->by - p->ay, dz = p->bz - p->az;
        uint32_t dist = Combat_Isqrt((uint32_t)(dx * dx + dy * dy + dz * dz));
        if (dist < 16u) dist = 1024u;
        int32_t dt_q12 = (int32_t)((int64_t)p->speed_ups * (int64_t)dt_ms * 4096 / ((int64_t)dist * 1000));
        if (dt_q12 < 1) dt_q12 = 1;
        p->t_q12 += p->dir * dt_q12;
        if (p->t_q12 >= 4096) { p->t_q12 = 4096; p->dir = -1; }
        if (p->t_q12 <= 0)    { p->t_q12 = 0;    p->dir = 1;  }
        p->x = p->ax + ((dx * p->t_q12) >> 12);
        p->y = p->ay + ((dy * p->t_q12) >> 12);
        p->z = p->az + ((dz * p->t_q12) >> 12);

        if (px && py && pz) {
            int32_t rx = *px - ox, rz = *pz - oz, ry = *py - oy;
            if (rx >= -p->hw && rx <= p->hw && rz >= -p->hd && rz <= p->hd && ry >= -180 && ry <= 180) {
                *px += p->x - ox;
                *py += p->y - oy;
                *pz += p->z - oz;
                if (on_plat) *on_plat = true;
            }
        }
    }
}

int Fisica_AddEscada(int32_t x, int32_t z, int32_t y_bottom, int32_t y_top, int32_t radius) {
    for (int i = 0; i < ESCADA_MAX; i++) {
        if (!s_escadas[i].active) {
            s_escadas[i].active = true;
            s_escadas[i].x = x; s_escadas[i].z = z;
            s_escadas[i].y_bottom = y_bottom;
            s_escadas[i].y_top = y_top < y_bottom ? y_top : y_bottom - 2048;
            s_escadas[i].radius = radius > 0 ? radius : 420;
            return i;
        }
    }
    return -1;
}

bool Fisica_OnLadder(void) { return s_on_ladder; }

bool Fisica_UpdateEscada(int32_t *px, int32_t *py, int32_t *pz, int16_t forward_q12, bool jump_pressed, uint32_t dt_ms) {
    if (!px || !py || !pz) return false;
    if (jump_pressed) { s_on_ladder = false; return false; }
    for (int i = 0; i < ESCADA_MAX; i++) {
        const EscadaItem *l = &s_escadas[i];
        if (!l->active) continue;
        int32_t dx = *px - l->x, dz = *pz - l->z;
        if (dx * dx + dz * dz <= l->radius * l->radius &&
            *py <= l->y_bottom + 200 && *py >= l->y_top - 120) {
            if (forward_q12 > 512 || forward_q12 < -512 || s_on_ladder) {
                s_on_ladder = true;
                int32_t climb = (int32_t)((int64_t)forward_q12 * 1800 * (int32_t)dt_ms / (4096 * 1000));
                *py -= climb; /* Y para baixo: subir diminui Y */
                if (*py < l->y_top) { *py = l->y_top; s_on_ladder = false; }
                if (*py > l->y_bottom) { *py = l->y_bottom; s_on_ladder = false; }
                return s_on_ladder;
            }
        }
    }
    s_on_ladder = false;
    return false;
}

bool Fisica_TryLedgeGrab(const RoomDefinition *room, int32_t px, int32_t *py, int32_t pz, int16_t yaw) {
    if (!room || !py || !room->colliders) return false;
    int32_t tx = px + ((isin(yaw & 4095) * 420) >> 12);
    int32_t tz = pz + ((icos(yaw & 4095) * 420) >> 12);
    for (uint16_t i = 0; i < room->collider_count; i++) {
        const RoomCollider *c = &room->colliders[i];
        if (tx >= c->x0 - 120 && tx <= c->x1 + 120 && tz >= c->z0 - 120 && tz <= c->z1 + 120) {
            int32_t diff = *py - c->y0; /* quanto falta para o topo */
            if (diff > 180 && diff <= 1150) {
                *py = c->y0;
                return true;
            }
        }
    }
    return false;
}

int Fisica_AddAgua(int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t surface_y, int32_t bottom_y) {
    for (int i = 0; i < AGUA_MAX; i++) {
        if (!s_aguas[i].active) {
            s_aguas[i].active = true;
            s_aguas[i].x0 = x0 < x1 ? x0 : x1;
            s_aguas[i].x1 = x0 < x1 ? x1 : x0;
            s_aguas[i].z0 = z0 < z1 ? z0 : z1;
            s_aguas[i].z1 = z0 < z1 ? z1 : z0;
            s_aguas[i].surface_y = surface_y;
            s_aguas[i].bottom_y = bottom_y > surface_y ? bottom_y : surface_y + 2048;
            return i;
        }
    }
    return -1;
}

bool Fisica_InWater(void) { return s_in_water; }
int32_t Fisica_Oxygen(void) { return s_oxygen; }

bool Fisica_UpdateAgua(int32_t px, int32_t *py, int32_t pz, int16_t dive_dir_q12, uint32_t dt_ms, int32_t *out_o2_dmg) {
    if (out_o2_dmg) *out_o2_dmg = 0;
    s_in_water = false;
    if (!py) return false;
    for (int i = 0; i < AGUA_MAX; i++) {
        const AguaItem *a = &s_aguas[i];
        if (!a->active) continue;
        if (px >= a->x0 && px <= a->x1 && pz >= a->z0 && pz <= a->z1 && *py >= a->surface_y - 256) {
            s_in_water = true;
            int32_t vy = (int32_t)((int64_t)dive_dir_q12 * 1400 * (int32_t)dt_ms / (4096 * 1000));
            *py += vy;
            if (*py < a->surface_y) *py = a->surface_y;
            if (*py > a->bottom_y) *py = a->bottom_y;
            bool submerso = (*py > a->surface_y + 380);
            if (submerso) {
                int32_t cost = (int32_t)(dt_ms / 16u);
                if (cost < 1 && dt_ms > 0) cost = 1;
                s_oxygen -= cost;
                if (s_oxygen <= 0) {
                    s_oxygen = 0;
                    if (out_o2_dmg) *out_o2_dmg = 2;
                }
            } else {
                s_oxygen += (int32_t)(dt_ms / 4u);
                if (s_oxygen > 1000) s_oxygen = 1000;
            }
            return true;
        }
    }
    if (s_oxygen < 1000) {
        s_oxygen += (int32_t)(dt_ms / 3u);
        if (s_oxygen > 1000) s_oxygen = 1000;
    }
    return false;
}

uint32_t Fisica_Render(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (!ot || !pool || !offset) return 0;
    uint32_t count = 0;
    if (s_in_water && *offset + sizeof(TILE) * 2 <= pool_size) {
        TILE *bar = (TILE *)(pool + *offset);
        setTile(bar); setXY0(bar, SX(20), SY(182)); setWH(bar, SX(s_oxygen * 80 / 1000), SY(6));
        setRGB0(bar, 75, 200, 245); addPrim(ot, bar); *offset += sizeof(TILE);
        TILE *bg = (TILE *)(pool + *offset);
        setTile(bg); setXY0(bg, SX(19), SY(181)); setWH(bg, SX(82), SY(8));
        setRGB0(bg, 14, 24, 40); addPrim(ot, bg); *offset += sizeof(TILE);
        count += 2;
    }
    if (!view) return count;
    Screen_SetGteMatrix(view);
    for (int i = 0; i < CAIXA_MAX; i++) {
        if (!s_caixas[i].active || *offset + sizeof(TILE) > pool_size) continue;
        SVECTOR v = { (int16_t)s_caixas[i].x, (int16_t)(s_caixas[i].y - s_caixas[i].hh), (int16_t)s_caixas[i].z, 0 };
        long sxy = 0, pz = 0, flag = 0;
        long otz = RotTransPers(&v, &sxy, &pz, &flag);
        if ((flag & (1u << 17)) || otz <= 4 || otz >= (long)ot_len) continue;
        int16_t sx = (int16_t)(sxy & 0xFFFF), sy = (int16_t)(sxy >> 16);
        TILE *t = (TILE *)(pool + *offset);
        setTile(t); setXY0(t, sx - 6, sy - 6); setWH(t, 12, 12);
        setRGB0(t, 180, 125, 65); addPrim(ot + (uint32_t)otz, t); *offset += sizeof(TILE);
        count++;
    }
    return count;
}

int FisicaMundo_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    int bad = 0;
    Fisica_Reset();

    int c = Fisica_AddCaixa(0, 0, 0, 400, 400, 512, 0, 77);
    if (c < 0 || !Fisica_TryPush(NULL, -600, 0, 0, 512, 0)) bad++;
    if (!Fisica_CaixaNaPlaca(c)) bad++;

    int pl = Fisica_AddPlataforma(0, 0, 0, 2048, -1024, 0, 600, 600, 2048);
    int32_t px = 0, py = 0, pz = 0;
    bool on_p = false;
    Fisica_StepPlataformas(500u, &px, &py, &pz, &on_p);
    if (pl < 0 || !on_p || px <= 0 || py >= 0) bad++;

    int esc = Fisica_AddEscada(0, 0, 0, -2048, 500);
    int32_t ex = 0, ey = 0, ez = 0;
    if (esc < 0 || !Fisica_UpdateEscada(&ex, &ey, &ez, 4096, false, 300u) || ey >= 0) bad++;

    int ag = Fisica_AddAgua(-1000, -1000, 1000, 1000, 0, 3000);
    int32_t wy = 900, wdmg = 0;
    if (ag < 0 || !Fisica_UpdateAgua(0, &wy, 0, 0, 500u, &wdmg) || Fisica_Oxygen() >= 1000) bad++;

    uint32_t off = 0;
    Fisica_Render(NULL, ot, ot_len, pool, &off, pool_size);
    Fisica_Reset();
    snprintf(msg, (size_t)max, "caixa=1 plat=(%d,%d) escada_y=%d o2=%d", (int)px, (int)py, (int)ey, (int)Fisica_Oxygen());
    return bad == 0 ? 1 : 0;
}
