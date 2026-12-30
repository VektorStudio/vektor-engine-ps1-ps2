#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "coop2p.h"
#include "characters.h"
#include "collision.h"
#include "font.h"
#include "game_combat.h"
#include "input_map.h"
#include "math_fix.h"
#include "screen.h"
#include <psxapi.h>
#include <psxgpu.h>
#include <psxgte.h>
#include <stdio.h>
#include <string.h>

static int     s_mode = COOP2P_OFF;
static int32_t s_p2_x, s_p2_y, s_p2_z;
static int16_t s_p2_yaw;
static int32_t s_p2_hp = 100, s_p2_hp_max = 100;
static GameInput s_p2_in;
static uint32_t  s_p2_fire_cd = 0;

static const CharModel *s_p2_model = NULL;
static CharInstance s_p2_char;
static int s_p2_clip_idle = -1, s_p2_clip_walk = -1, s_p2_clip_run = -1, s_p2_clip_shoot = -1;

static int p2_find_clip(const CharModel *m, const char *a, const char *b) {
    int c = Character_FindClip(m, a);
    if (c < 0 && b) c = Character_FindClip(m, b);
    return c;
}

static void p2_init_model(void) {
    s_p2_model = NULL;
    memset(&s_p2_char, 0, sizeof(s_p2_char));
    s_p2_clip_idle = s_p2_clip_walk = s_p2_clip_run = s_p2_clip_shoot = -1;
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        if (g_Characters[i].profile.role == CHAR_ROLE_JOGADOR && Character_Require(&g_Characters[i])) {
            s_p2_model = &g_Characters[i];
            break;
        }
    }
    if (!s_p2_model && g_CharacterCount > 0 && Character_Require(&g_Characters[0])) {
        s_p2_model = &g_Characters[0];
    }
    if (!s_p2_model) return;
    Character_Init(&s_p2_char, s_p2_model);
    s_p2_clip_idle  = p2_find_clip(s_p2_model, "parado", "idle");
    s_p2_clip_walk  = p2_find_clip(s_p2_model, "andar", "walk");
    s_p2_clip_run   = p2_find_clip(s_p2_model, "correr", "run");
    s_p2_clip_shoot = p2_find_clip(s_p2_model, "atirar", "shoot");
    if (s_p2_clip_idle >= 0) Character_Play(&s_p2_char, s_p2_clip_idle, 1);
}

void Coop2P_SetMode(int mode, int32_t spawn_x, int32_t spawn_y, int32_t spawn_z) {
    s_mode = (mode >= COOP2P_OFF && mode <= COOP2P_VERSUS) ? mode : COOP2P_OFF;
    s_p2_x = spawn_x;
    s_p2_y = spawn_y;
    s_p2_z = spawn_z;
    s_p2_yaw = 0;
    s_p2_hp = s_p2_hp_max = 100;
    s_p2_fire_cd = 0;
    memset(&s_p2_in, 0, sizeof(s_p2_in));
    if (s_mode == COOP2P_OFF) {
        s_p2_model = NULL;
        static const int32_t z3[3] = { 0, 0, 0 };
        Tela_Dividida(0, z3, z3);
    } else {
        p2_init_model();
    }
}

int  Coop2P_Mode(void) { return s_mode; }
bool Coop2P_Active(void) { return s_mode != COOP2P_OFF; }

void Coop2P_GetPos(int32_t *x, int32_t *y, int32_t *z, int16_t *yaw) {
    if (x) *x = s_p2_x;
    if (y) *y = s_p2_y;
    if (z) *z = s_p2_z;
    if (yaw) *yaw = s_p2_yaw;
}

int32_t Coop2P_Health(void) { return s_p2_hp; }

void Coop2P_DamageP2(int32_t dmg) {
    if (dmg <= 0) return;
    s_p2_hp = s_p2_hp > dmg ? s_p2_hp - dmg : 0;
}

void Coop2P_GetCamera(int32_t out_eye[3], int32_t out_target[3]) {
    int32_t fx = isin(s_p2_yaw & 4095), fz = icos(s_p2_yaw & 4095);
    out_target[0] = s_p2_x;
    out_target[1] = s_p2_y - 1200;
    out_target[2] = s_p2_z;
    out_eye[0] = s_p2_x - ((fx * 3200) >> 12);
    out_eye[1] = s_p2_y - 2100;
    out_eye[2] = s_p2_z - ((fz * 3200) >> 12);
}

void Coop2P_Update(const RoomDefinition *room, const uint8_t *pad2_raw, uint32_t dt_ms,
                   int32_t p1_x, int32_t p1_y, int32_t p1_z, int32_t *out_p1_dmg) {
    if (out_p1_dmg) *out_p1_dmg = 0;
    if (s_mode == COOP2P_OFF) return;

    const PADTYPE *pad2 = (const PADTYPE *)pad2_raw;
    Input_Update(&s_p2_in, pad2);

    if (s_p2_in.turn != 0) {
        int32_t rot = (int32_t)s_p2_in.turn * (int32_t)dt_ms * 1800 / (4096 * 1000);
        s_p2_yaw = (int16_t)((s_p2_yaw + rot) & 4095);
    }

    int32_t spd = s_p2_in.run ? 3400 : 1800;
    int32_t fx = isin(s_p2_yaw & 4095), fz = icos(s_p2_yaw & 4095);
    int32_t step_f = (int32_t)((int64_t)s_p2_in.forward * spd * (int32_t)dt_ms / (4096 * 1000));
    int32_t step_s = (int32_t)((int64_t)s_p2_in.side    * spd * (int32_t)dt_ms / (4096 * 1000));
    s_p2_x += ((fx * step_f) >> 12) + ((fz * step_s) >> 12);
    s_p2_z += ((fz * step_f) >> 12) - ((fx * step_s) >> 12);

    if (room) {
        Collision_KeepInRoom(room, &s_p2_x, &s_p2_z);
        Collision_Resolve(room, &s_p2_x, &s_p2_z, s_p2_y, COLLISION_RADIUS);
    }

    if (s_p2_fire_cd > 0) s_p2_fire_cd = s_p2_fire_cd > dt_ms ? s_p2_fire_cd - dt_ms : 0;
    if (Input_Pressed(&s_p2_in, ACT_ATIRAR) && s_p2_fire_cd == 0) {
        s_p2_fire_cd = 380u;
        if (s_mode == COOP2P_VERSUS) {
            int32_t dx = p1_x - s_p2_x, dz = p1_z - s_p2_z;
            int32_t along = (dx * fx + dz * fz) >> 12;
            int32_t lat   = (dx * fz - dz * fx) >> 12;
            if (lat < 0) lat = -lat;
            if (along > 0 && along < 12288 && lat < 450 && (p1_y - s_p2_y) * (p1_y - s_p2_y) <= 1024 * 1024) {
                if (out_p1_dmg) *out_p1_dmg = 20;
            }
        } else {
            uint32_t n = Combat_EnemyCount();
            int best = -1;
            int32_t best_d = 12288;
            for (uint32_t i = 0; i < n; i++) {
                const Enemy *e = Combat_GetEnemy(i);
                if (!e || e->state == ENEMY_DEAD) continue;
                int32_t dx = e->x - s_p2_x, dz = e->z - s_p2_z;
                int32_t along = (dx * fx + dz * fz) >> 12;
                int32_t lat   = (dx * fz - dz * fx) >> 12;
                if (lat < 0) lat = -lat;
                if (along > 0 && along < best_d && lat < 500) {
                    best_d = along;
                    best = (int)i;
                }
            }
            if (best >= 0) Combat_ApplyDirectDamage((uint32_t)best, 25);
        }
    }

    int32_t eye[3], tgt[3];
    Coop2P_GetCamera(eye, tgt);
    Tela_Dividida(1, eye, tgt);

    if (s_p2_model) {
        int want = s_p2_fire_cd > 220u && s_p2_clip_shoot >= 0 ? s_p2_clip_shoot
                 : (s_p2_in.run && s_p2_in.move && s_p2_clip_run >= 0 ? s_p2_clip_run
                 : (s_p2_in.move && s_p2_clip_walk >= 0 ? s_p2_clip_walk : s_p2_clip_idle));
        if (want >= 0 && want != s_p2_char.clip) Character_Play(&s_p2_char, want, 0);
        uint32_t hz = GetVideoMode() == MODE_PAL ? 50u : 60u;
        uint32_t vbl = (dt_ms * hz + 500u) / 1000u;
        if (vbl < 1u) vbl = 1u;
        Character_Advance(&s_p2_char, vbl, hz);
    }
}

uint32_t Coop2P_RenderHud(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    (void)ot_len;
    if (!Coop2P_Active() || !ot || !pool || !offset) return 0;
    char lbl[32];
    snprintf(lbl, sizeof(lbl), "J2 HP %d/%d", (int)s_p2_hp, (int)s_p2_hp_max);
    Font_DrawUiText(ot, pool, offset, pool_size, 4, lbl, 18, 128, 120, 225, 255);
    int w = s_p2_hp_max > 0 ? (int)(s_p2_hp * 72 / s_p2_hp_max) : 0;
    if (w < 0) w = 0;
    if (w > 72) w = 72;
    uint32_t prims = 0;
    const struct { int x, y, w, h; uint8_t r, g, b; } b[2] = {
        { 18, 140, w, 6, 70, 190, 250 },
        { 16, 138, 76, 10, 16, 22, 36 },
    };
    for (int i = 0; i < 2; i++) {
        if (b[i].w <= 0 || *offset + sizeof(TILE) > pool_size) continue;
        TILE *t = (TILE *)(pool + *offset);
        setTile(t); setXY0(t, SX(b[i].x), SY(b[i].y)); setWH(t, SX(b[i].w), SY(b[i].h));
        setRGB0(t, b[i].r, b[i].g, b[i].b); addPrim(ot, t); *offset += sizeof(TILE);
        prims++;
    }
    return prims;
}

uint32_t Coop2P_RenderPlayer2(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (!Coop2P_Active() || !view || !ot || !pool || !offset) return 0;
    if (s_p2_model && Character_IsLoaded(s_p2_model)) {
        MATRIX world;
        SVECTOR rot = { 0, s_p2_yaw, 0, 0 };
        RotMatrix(&rot, &world);
        world.t[0] = s_p2_x;
        world.t[1] = s_p2_y;
        world.t[2] = s_p2_z;
        Character_DrawShadow(s_p2_x, s_p2_y, s_p2_z, CHAR_SHADOW_RADIUS, view, ot, ot_len, pool, offset, pool_size);
        return Character_Draw(&s_p2_char, &world, view, ot, ot_len, pool, offset, pool_size);
    }
    if (*offset + sizeof(TILE) > pool_size) return 0;
    Screen_SetGteMatrix(view);
    SVECTOR v = { (int16_t)s_p2_x, (int16_t)(s_p2_y - 900), (int16_t)s_p2_z, 0 };
    long sxy = 0, pz = 0, flag = 0;
    long otz = RotTransPers(&v, &sxy, &pz, &flag);
    if ((flag & (1u << 17)) || otz <= 4 || otz >= (long)ot_len) return 0;
    int16_t sx = (int16_t)(sxy & 0xFFFF), sy = (int16_t)(sxy >> 16);
    TILE *t = (TILE *)(pool + *offset);
    setTile(t); setXY0(t, sx - 6, sy - 14); setWH(t, 12, 24);
    setRGB0(t, 65, 195, 250); addPrim(ot + (uint32_t)otz, t); *offset += sizeof(TILE);
    return 1;
}

int Coop2P_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    int bad = 0;
    Coop2P_SetMode(COOP2P_VERSUS, 0, 0, 1024);
    int tem_modelo3d = s_p2_model ? 1 : 0;
    /* Simula pad 2 conectado: stat=0, id=0x41 (digital), btn=UP+CROSS ativos (bits 0 = apertado) */
    uint8_t pad2[8] = { 0x00, 0x41, 0xFF, 0xFF, 0x80, 0x80, 0x80, 0x80 };
    uint16_t btn = (uint16_t)(~(PAD_UP | PAD_CROSS));
    pad2[2] = (uint8_t)(btn & 0xFFu);
    pad2[3] = (uint8_t)(btn >> 8);

    int32_t p1_dmg = 0;
    Coop2P_Update(NULL, pad2, 100u, 0, 0, 3072, &p1_dmg);
    int32_t x2 = 0, y2 = 0, z2 = 0;
    Coop2P_GetPos(&x2, &y2, &z2, NULL);
    if (z2 <= 1024) bad++;

    uint32_t off = 0;
    uint32_t hp = Coop2P_RenderHud(ot, ot_len, pool, &off, pool_size);
    if (hp == 0) bad++;
    Coop2P_SetMode(COOP2P_OFF, 0, 0, 0);

    snprintf(msg, (size_t)max, "z2=%d vs_dmg=%d hud=%u modelo3d=%d", (int)z2, (int)p1_dmg, (unsigned)hp, tem_modelo3d);
    return bad == 0 ? 1 : 0;
}
