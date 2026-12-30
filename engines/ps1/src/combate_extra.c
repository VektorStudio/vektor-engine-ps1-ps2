#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "combate_extra.h"
#include "collision.h"
#include "font.h"
#include "game_combat.h"
#include "impact.h"
#include "math_fix.h"
#include "screen.h"
#include "script_vm.h"
#include <psxgpu.h>
#include <psxgte.h>
#include <stdio.h>
#include <string.h>

typedef struct {
    bool     active;
    bool     from_player;
    int32_t  x, y, z;
    int32_t  vx, vy, vz;
    int32_t  grav;
    int32_t  dmg;
    int32_t  aoe_r;
    uint16_t life_ms;
    uint8_t  r, g, b;
} ProjItem;

static ProjItem s_proj[PROJ_MAX];

/* Defesa e esquiva */
static bool     s_blocking = false;
static uint32_t s_dodge_until_ms = 0;
static int16_t  s_dodge_yaw = 0;

/* Sistema de Chefe */
typedef struct {
    bool        active;
    int         enemy_idx;
    const char *name;
    uint8_t     p2_pct, p3_pct;
    uint8_t     phase;
    uint32_t    shield_ms;
    int32_t     hp, hp_max;
    int32_t     ghost_q8;
} BossState;

static BossState s_boss;

/* ---- Melee & Defesa ---- */

bool Melee_ConeHit(int32_t px, int32_t pz, int16_t yaw, int32_t tx, int32_t tz, int32_t range_u, int32_t arc_deg) {
    int32_t dx = tx - px;
    int32_t dz = tz - pz;
    if (dx > range_u || dx < -range_u || dz > range_u || dz < -range_u) return false;
    uint32_t dist_sq = (uint32_t)(dx * dx + dz * dz);
    if (dist_sq > (uint32_t)(range_u * range_u)) return false;
    if (dist_sq < 64u) return true;
    int32_t dist = (int32_t)Combat_Isqrt(dist_sq);
    if (dist <= 0) return true;
    int32_t fx = isin(yaw & 4095);
    int32_t fz = icos(yaw & 4095);
    /* dot norm = (dx*fx + dz*fz) / dist, em escala Q12 */
    int32_t dot_q12 = ((dx * fx) + (dz * fz)) / dist;
    int32_t half_arc_q = arc_deg * 4096 / (360 * 2);
    if (half_arc_q < 0) half_arc_q = 0;
    if (half_arc_q > 2048) half_arc_q = 2048;
    int32_t min_cos = icos(half_arc_q & 4095);
    return dot_q12 >= min_cos;
}

int Melee_Swing(int32_t px, int32_t py, int32_t pz, int16_t yaw, int32_t range_u, int32_t arc_deg, int32_t damage) {
    (void)py;
    int hits = 0;
    uint32_t n = Combat_EnemyCount();
    for (uint32_t i = 0; i < n; i++) {
        const Enemy *e = Combat_GetEnemy(i);
        if (!e || e->state == ENEMY_DEAD) continue;
        int32_t reach = range_u + (e->model ? e->model->profile.hit_radius : 256);
        if (Melee_ConeHit(px, pz, yaw, e->x, e->z, reach, arc_deg)) {
            Combat_ApplyDirectDamage(i, damage);
            hits++;
        }
    }
    return hits;
}

void Defense_Reset(void) {
    s_blocking = false;
    s_dodge_until_ms = 0;
    s_dodge_yaw = 0;
}

void Defense_SetBlock(bool on) { s_blocking = on; }
bool Defense_IsBlocking(void) { return s_blocking; }

bool Defense_StartDodge(int16_t yaw, uint32_t now_ms) {
    if (now_ms < s_dodge_until_ms + 180u) return false;
    s_dodge_yaw = yaw;
    s_dodge_until_ms = now_ms + 280u;
    return true;
}

bool Defense_IsDodging(uint32_t now_ms) { return now_ms < s_dodge_until_ms; }

void Defense_StepDodgeMove(uint32_t now_ms, uint32_t dt_ms, int32_t *px, int32_t *pz) {
    if (!px || !pz || !Defense_IsDodging(now_ms)) return;
    int32_t step = (int32_t)(3800u * dt_ms / 1000u);
    *px += (isin(s_dodge_yaw & 4095) * step) >> 12;
    *pz += (icos(s_dodge_yaw & 4095) * step) >> 12;
}

int32_t Defense_ScaleDamage(uint32_t now_ms, int32_t dmg) {
    if (dmg <= 0) return 0;
    if (now_ms < s_dodge_until_ms) return 0; /* invulneravel durante esquiva */
    if (s_blocking) {
        int32_t d = (dmg * 3) / 10;
        return d < 1 ? 1 : d;
    }
    return dmg;
}

/* ---- Projeteis fisicos ---- */

void Proj_Reset(void) { memset(s_proj, 0, sizeof(s_proj)); }

int Proj_Spawn(int32_t x, int32_t y, int32_t z, int32_t vx, int32_t vy, int32_t vz,
               int32_t grav, int32_t dmg, int32_t aoe_r, bool from_player, uint8_t r, uint8_t g, uint8_t b) {
    for (int i = 0; i < PROJ_MAX; i++) {
        if (!s_proj[i].active) {
            s_proj[i].active = true;
            s_proj[i].from_player = from_player;
            s_proj[i].x = x; s_proj[i].y = y; s_proj[i].z = z;
            s_proj[i].vx = vx; s_proj[i].vy = vy; s_proj[i].vz = vz;
            s_proj[i].grav = grav;
            s_proj[i].dmg = dmg;
            s_proj[i].aoe_r = aoe_r;
            s_proj[i].life_ms = 2400;
            s_proj[i].r = r; s_proj[i].g = g; s_proj[i].b = b;
            return i;
        }
    }
    return -1;
}

int Proj_ActiveCount(void) {
    int c = 0;
    for (int i = 0; i < PROJ_MAX; i++) if (s_proj[i].active) c++;
    return c;
}

static void proj_explode(const ProjItem *p) {
    Impact_Spawn(IMPACT_FAISCA, p->x, p->y, p->z);
    if (!p->from_player) return;
    int32_t r = p->aoe_r > 0 ? p->aoe_r : 512;
    uint32_t r2 = (uint32_t)(r * r);
    uint32_t n = Combat_EnemyCount();
    for (uint32_t i = 0; i < n; i++) {
        const Enemy *e = Combat_GetEnemy(i);
        if (!e || e->state == ENEMY_DEAD) continue;
        int32_t dx = e->x - p->x, dz = e->z - p->z;
        if ((uint32_t)(dx * dx + dz * dz) <= r2) {
            Combat_ApplyDirectDamage(i, p->dmg);
        }
    }
}

void Proj_Update(const RoomDefinition *room, uint32_t dt_ms, int32_t px, int32_t py, int32_t pz, int32_t *out_player_dmg) {
    if (out_player_dmg) *out_player_dmg = 0;
    if (dt_ms == 0) return;
    for (int i = 0; i < PROJ_MAX; i++) {
        ProjItem *p = &s_proj[i];
        if (!p->active) continue;
        if (p->life_ms <= dt_ms) { p->active = false; continue; }
        p->life_ms = (uint16_t)(p->life_ms - dt_ms);

        p->vy += (p->grav * (int32_t)dt_ms) / 1000;
        p->x  += (p->vx   * (int32_t)dt_ms) / 1000;
        p->y  += (p->vy   * (int32_t)dt_ms) / 1000;
        p->z  += (p->vz   * (int32_t)dt_ms) / 1000;

        bool hit = false;
        if (p->y >= 0) hit = true; /* tocou o chao */
        if (!hit && room) {
            int32_t tx = p->x, tz = p->z;
            if (Collision_Resolve(room, &tx, &tz, p->y, 64)) hit = true;
        }
        if (!hit && p->from_player) {
            uint32_t n = Combat_EnemyCount();
            for (uint32_t k = 0; k < n; k++) {
                const Enemy *e = Combat_GetEnemy(k);
                if (!e || e->state == ENEMY_DEAD) continue;
                int32_t hr = e->model ? e->model->profile.hit_radius + 128 : 384;
                int32_t dx = e->x - p->x, dz = e->z - p->z;
                if (dx * dx + dz * dz <= hr * hr) { hit = true; break; }
            }
        } else if (!hit && !p->from_player) {
            int32_t dx = px - p->x, dz = pz - p->z, dy = (py - 900) - p->y;
            if (dx * dx + dz * dz <= 320 * 320 && dy * dy <= 700 * 700) {
                hit = true;
                if (out_player_dmg) *out_player_dmg += p->dmg;
            }
        }
        if (hit) {
            proj_explode(p);
            p->active = false;
        }
    }
}

uint32_t Proj_Render(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (!view || !ot || !pool || !offset) return 0;
    Screen_SetGteMatrix(view);
    uint32_t count = 0;
    for (int i = 0; i < PROJ_MAX; i++) {
        if (!s_proj[i].active || *offset + sizeof(TILE) > pool_size) continue;
        SVECTOR v = { (int16_t)s_proj[i].x, (int16_t)s_proj[i].y, (int16_t)s_proj[i].z, 0 };
        long sxy = 0, pz = 0, flag = 0;
        long otz = RotTransPers(&v, &sxy, &pz, &flag);
        if ((flag & (1u << 17)) || otz <= 4 || otz >= (long)ot_len) continue;
        int16_t sx = (int16_t)(sxy & 0xFFFF), sy = (int16_t)(sxy >> 16);
        TILE *t = (TILE *)(pool + *offset);
        setTile(t);
        setXY0(t, sx - 3, sy - 3);
        setWH(t, 6, 6);
        setRGB0(t, s_proj[i].r, s_proj[i].g, s_proj[i].b);
        addPrim(ot + (uint32_t)otz, t);
        *offset += sizeof(TILE);
        count++;
    }
    return count;
}

/* ---- Sistema de Chefe ---- */

void Boss_Clear(void) { memset(&s_boss, 0, sizeof(s_boss)); s_boss.enemy_idx = -1; }

void Boss_Bind(int enemy_idx, const char *name, uint8_t p2_pct, uint8_t p3_pct) {
    Boss_Clear();
    s_boss.active = true;
    s_boss.enemy_idx = enemy_idx;
    s_boss.name = name ? name : "CHEFE";
    s_boss.p2_pct = p2_pct ? p2_pct : 65;
    s_boss.p3_pct = p3_pct ? p3_pct : 30;
    s_boss.phase = 1;
}

bool Boss_Active(void) { return s_boss.active; }
int  Boss_Phase(void) { return s_boss.active ? (int)s_boss.phase : 0; }
int  Boss_EnemyIndex(void) { return s_boss.active ? s_boss.enemy_idx : -1; }

void Boss_Update(int32_t hp, int32_t hp_max, uint32_t dt_ms) {
    if (!s_boss.active) return;
    if (hp_max <= 0) hp_max = 1;
    if (s_boss.hp_max == 0) { s_boss.hp_max = hp_max; s_boss.ghost_q8 = hp * 256; }
    if (hp <= 0) { s_boss.hp = 0; s_boss.active = false; return; }
    if (s_boss.shield_ms > 0) {
        s_boss.shield_ms = s_boss.shield_ms > dt_ms ? s_boss.shield_ms - dt_ms : 0;
    }
    s_boss.hp = hp;
    if (s_boss.ghost_q8 > hp * 256) {
        int32_t drain = (int32_t)(dt_ms * 12u);
        s_boss.ghost_q8 = s_boss.ghost_q8 - drain > hp * 256 ? s_boss.ghost_q8 - drain : hp * 256;
    } else {
        s_boss.ghost_q8 = hp * 256;
    }
    int pct = (int)(hp * 100 / hp_max);
    if (s_boss.phase < 2 && pct <= (int)s_boss.p2_pct) {
        s_boss.phase = 2;
        s_boss.shield_ms = 600u;
        Script_Post(SCRIPT_EV_SINAL, 202u);
    }
    if (s_boss.phase < 3 && pct <= (int)s_boss.p3_pct) {
        s_boss.phase = 3;
        s_boss.shield_ms = 600u;
        Script_Post(SCRIPT_EV_SINAL, 203u);
    }
}

void Boss_UpdateFromCombat(uint32_t dt_ms) {
    if (!s_boss.active || s_boss.enemy_idx < 0) return;
    const Enemy *e = Combat_GetEnemy((uint32_t)s_boss.enemy_idx);
    if (!e) { s_boss.active = false; return; }
    int32_t hmax = s_boss.hp_max > 0 ? s_boss.hp_max : (e->model ? e->model->profile.health : 200);
    Boss_Update(e->health, hmax, dt_ms);
}

uint32_t Boss_RenderHud(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    (void)ot_len;
    if (!s_boss.active || s_boss.hp_max <= 0 || !ot || !pool || !offset) return 0;
    uint32_t prims = 0;
    char lbl[48];
    snprintf(lbl, sizeof(lbl), "%.28s  [FASE %d]", s_boss.name, (int)s_boss.phase);
    if (!Font_DrawUiText(ot, pool, offset, pool_size, 4, lbl, 64, 22, 250, 215, 130)) {
        FntPrint(-1, "\n    %s\n", Text_Ascii(lbl));
    }
    int w_full = 192;
    int w_hp = (int)(s_boss.hp * w_full / s_boss.hp_max);
    int w_gh = (int)((s_boss.ghost_q8 >> 8) * w_full / s_boss.hp_max);
    if (w_hp < 0) w_hp = 0;
    if (w_hp > w_full) w_hp = w_full;
    if (w_gh < w_hp) w_gh = w_hp;
    if (w_gh > w_full) w_gh = w_full;

    const struct { int x, y, w, h; uint8_t r, g, b; } bars[4] = {
        { 64, 34, w_hp, 7, (uint8_t)(s_boss.phase == 3 ? 245 : 210), (uint8_t)(s_boss.phase == 1 ? 45 : 70), 45 },
        { 64, 34, w_gh, 7, 250, 200, 90 },
        { 64, 34, w_full, 7, 28, 18, 22 },
        { 62, 32, w_full + 4, 11, 210, 175, 85 },
    };
    for (int i = 0; i < 4; i++) {
        if (bars[i].w <= 0 || *offset + sizeof(TILE) > pool_size) continue;
        TILE *t = (TILE *)(pool + *offset);
        setTile(t);
        setXY0(t, SX(bars[i].x), SY(bars[i].y));
        setWH(t, SX(bars[i].w), SY(bars[i].h));
        setRGB0(t, bars[i].r, bars[i].g, bars[i].b);
        addPrim(ot, t);
        *offset += sizeof(TILE);
        prims++;
    }
    return prims;
}

int CombateExtra_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    int bad = 0;
    if (!Melee_ConeHit(0, 0, 0, 0, 1024, 1500, 90)) bad++;
    if (Melee_ConeHit(0, 0, 0, 0, -1024, 1500, 90)) bad++;

    Defense_Reset();
    Defense_SetBlock(true);
    if (Defense_ScaleDamage(500u, 100) != 30) bad++;
    Defense_SetBlock(false);
    Defense_StartDodge(0, 1000u);
    if (Defense_ScaleDamage(1100u, 100) != 0) bad++;

    Proj_Reset();
    int p = Proj_Spawn(0, -1000, 0, 2048, 0, 0, 400, 40, 1024, true, 255, 160, 40);
    if (p < 0) bad++;
    Proj_Update(NULL, 500u, 9999, 0, 9999, NULL);

    Boss_Bind(0, "GUARDIAO TESTE", 65, 30);
    Boss_Update(200, 200, 16u);
    Boss_Update(50, 200, 16u);
    int ph = Boss_Phase();
    if (ph != 3) bad++;
    uint32_t off = 0;
    uint32_t bp = Boss_RenderHud(ot, ot_len, pool, &off, pool_size);
    if (bp == 0) bad++;
    Boss_Clear();
    Proj_Reset();
    Defense_Reset();

    snprintf(msg, (size_t)max, "cone=1 bloco=30/100 esquiva=0 chefe_fase=%d hud=%u", ph, (unsigned)bp);
    return bad == 0 ? 1 : 0;
}
