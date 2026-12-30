#include "motor2d.h"
#include "font.h"
#include "rpg_loja.h"
#include "screen.h"
#include "script_vm.h"
#include <psxgpu.h>
#include <psxpad.h>
#include <stdio.h>
#include <string.h>

const M2DFightMove __attribute__((weak)) g_Motor2DMoves[3] = {
    /* Leve: rapido, pouco dano */
    { 3, 4, 6,  8,  18, -32, 22, 14, 4, 12, 1 },
    /* Forte: alcance maior */
    { 7, 5, 11, 18, 22, -34, 28, 16, 8, 20, 3 },
    /* Especial: consome 50 super */
    { 9, 8, 14, 30, 24, -38, 36, 22, 12, 28, 6 },
};

const Motor2DMapData __attribute__((weak)) g_Motor2DMap = {
    { 18, 28, 62 }, { 64, 96, 148 },
    { 32, 46, 78 }, { 46, 68, 108 },
    {
        { 0 }, { 0 }, { 0 }, { 0 }, { 0 },
        { 0 },
        { 0,0,0,0,0,0,0,0,0,0,4,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 },
        { 0,0,0,0,0,0,0,0,0,2,2,2,2,0,0,0,0,0,0,0,4,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 },
        { 0 },
        { 0,0,0,0,0,0,4,0,0,0,0,0,0,0,0,0,0,0,2,2,2,2,2,0,0,0,0,4,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,5,0 },
        { 0,0,0,0,0,2,2,2,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,1,1,1,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,1,1,1,1 },
        { 0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,4,4,0,0,0,0,0,0,0,0,0,0,0,0,0 },
        { 1,1,1,1,1,1,1,1,1,1,1,1,0,0,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,0,0,1,1,1,1,1,1,1,1 },
        { 1,1,1,1,1,1,1,1,1,1,1,1,3,3,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,3,3,1,1,1,1,1,1,1,1 },
        { 1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1 },
    }
};

static int     s_mode = MOTOR2D_OFF;
static uint8_t s_win_flag = 0;

/* Estado do modo Plataforma 2D (em pixels Q8 para suavidade sem float) */
static int32_t s_p_x, s_p_y, s_p_vx, s_p_vy;
static int     s_p_dir = 1;
static int     s_p_coyote = 0;
static bool    s_p_ground = false;
static int32_t s_cam_x = 0;
static uint8_t s_coin_got[M2D_MAP_H][M2D_MAP_W];
static int     s_coins = 0;

/* Estado da engine de Luta 2D */
enum {
    L2D_IDLE = 0, L2D_WALK = 1, L2D_JUMP = 2, L2D_CROUCH = 3,
    L2D_BLOCK = 4, L2D_ATTACK = 5, L2D_HITSTUN = 6, L2D_KO = 7
};

typedef struct {
    int32_t x, y, vx, vy;
    int8_t  facing;
    int16_t hp, super_bar;
    uint8_t state, move_id, move_frame, hit_done;
    uint8_t stun_left, combo_taken;
    uint16_t btn_prev;
} Fighter2D;

static Fighter2D s_f[2];
static uint32_t  s_fight_ms = 99000u;
static char      s_msg2d[48];

static uint16_t decode_btn(const uint8_t *pad_raw) {
    if (!pad_raw) return 0;
    const PADTYPE *p = (const PADTYPE *)pad_raw;
    return p->stat == 0 ? (uint16_t)~p->btn : 0u;
}

static void init_platforma(void) {
    s_p_x = 32 << 8;
    s_p_y = 176 << 8;
    s_p_vx = s_p_vy = 0;
    s_p_dir = 1;
    s_p_coyote = 0;
    s_p_ground = true;
    s_cam_x = 0;
    s_coins = 0;
    memset(s_coin_got, 0, sizeof(s_coin_got));
    snprintf(s_msg2d, sizeof(s_msg2d), "PLATAFORMA 2D - COLETE OU CHEGUE NA META");
}

static void init_luta(void) {
    memset(s_f, 0, sizeof(s_f));
    s_f[0].x = 90;  s_f[0].y = 196; s_f[0].facing = 1;  s_f[0].hp = 100;
    s_f[1].x = 230; s_f[1].y = 196; s_f[1].facing = -1; s_f[1].hp = 100;
    s_fight_ms = 99000u;
    snprintf(s_msg2d, sizeof(s_msg2d), "ROUND 1 - LUTA!");
}

void Motor2D_Start(int mode, uint8_t win_flag) {
    s_mode = (mode >= MOTOR2D_OFF && mode <= MOTOR2D_LUTA) ? mode : MOTOR2D_OFF;
    s_win_flag = win_flag;
    if (s_mode == MOTOR2D_PLATAFORMA) init_platforma();
    else if (s_mode == MOTOR2D_LUTA) init_luta();
}

void Motor2D_Stop(void) { s_mode = MOTOR2D_OFF; }
int  Motor2D_Mode(void) { return s_mode; }
bool Motor2D_Active(void) { return s_mode != MOTOR2D_OFF; }

bool Luta2D_BoxOverlap(M2DBox2D a, M2DBox2D b) {
    return a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
}

static uint8_t tile_at(int tx, int ty) {
    if (tx < 0 || tx >= M2D_MAP_W || ty < 0 || ty >= M2D_MAP_H) return M2D_T_SOLIDO;
    uint8_t t = g_Motor2DMap.tiles[ty][tx];
    if (t == M2D_T_MOEDA && s_coin_got[ty][tx]) return M2D_T_VAZIO;
    return t;
}

static void step_plataforma(uint16_t b1, uint16_t b1_prev) {
    uint16_t ap = (uint16_t)(b1 & ~b1_prev);
    if (ap & PAD_START) { Motor2D_Stop(); return; }

    int move = ((b1 & PAD_RIGHT) ? 1 : 0) - ((b1 & PAD_LEFT) ? 1 : 0);
    s_p_vx = move * 560; /* ~2.2 px/quadro */
    if (move != 0) s_p_dir = move;

    if (s_p_ground) s_p_coyote = 6;
    else if (s_p_coyote > 0) s_p_coyote--;

    if ((ap & PAD_CROSS) && s_p_coyote > 0) {
        s_p_vy = -1400;
        s_p_ground = false;
        s_p_coyote = 0;
    }
    if (!(b1 & PAD_CROSS) && s_p_vy < -500) s_p_vy = -500; /* corte do pulo */

    s_p_vy += 88;
    if (s_p_vy > 1800) s_p_vy = 1800;

    /* Movimento X */
    int32_t nx = s_p_x + s_p_vx;
    int px0 = (nx >> 8) - 6, px1 = (nx >> 8) + 6;
    int py0 = (s_p_y >> 8) - 20, py1 = (s_p_y >> 8) - 2;
    bool hit_x = false;
    for (int ty = py0 / M2D_TILE; ty <= py1 / M2D_TILE; ty++) {
        for (int tx = px0 / M2D_TILE; tx <= px1 / M2D_TILE; tx++) {
            if (tile_at(tx, ty) == M2D_T_SOLIDO) hit_x = true;
        }
    }
    if (!hit_x) s_p_x = nx;

    /* Movimento Y */
    int32_t ny = s_p_y + s_p_vy;
    px0 = (s_p_x >> 8) - 5; px1 = (s_p_x >> 8) + 5;
    int foot_ty = (ny >> 8) / M2D_TILE;
    int head_ty = ((ny >> 8) - 20) / M2D_TILE;
    s_p_ground = false;
    if (s_p_vy >= 0) {
        bool sup = false;
        for (int tx = px0 / M2D_TILE; tx <= px1 / M2D_TILE; tx++) {
            uint8_t t = tile_at(tx, foot_ty);
            if (t == M2D_T_SOLIDO || (t == M2D_T_PLATA && (s_p_y >> 8) <= foot_ty * M2D_TILE + 4)) sup = true;
        }
        if (sup) {
            s_p_y = (foot_ty * M2D_TILE) << 8;
            s_p_vy = 0;
            s_p_ground = true;
        } else {
            s_p_y = ny;
        }
    } else {
        bool ceil_hit = false;
        for (int tx = px0 / M2D_TILE; tx <= px1 / M2D_TILE; tx++) {
            if (tile_at(tx, head_ty) == M2D_T_SOLIDO) ceil_hit = true;
        }
        if (ceil_hit) s_p_vy = 0;
        else s_p_y = ny;
    }

    /* Moedas, perigos e meta */
    int cx = (s_p_x >> 8) / M2D_TILE, cy = ((s_p_y >> 8) - 10) / M2D_TILE;
    if (cx >= 0 && cx < M2D_MAP_W && cy >= 0 && cy < M2D_MAP_H) {
        uint8_t tc = tile_at(cx, cy);
        if (tc == M2D_T_MOEDA) {
            s_coin_got[cy][cx] = 1;
            s_coins++;
            Rpg_AddGold(10);
            snprintf(s_msg2d, sizeof(s_msg2d), "MOEDAS: %d", s_coins);
        } else if (tc == M2D_T_PERIGO) {
            init_platforma();
        } else if (tc == M2D_T_META) {
            if (s_win_flag > 0) Script_SetFlags(Script_Flags() | (1u << ((s_win_flag - 1u) & 31u)));
            Motor2D_Stop();
            return;
        }
    }

    s_cam_x = (s_p_x >> 8) - 160;
    if (s_cam_x < 0) s_cam_x = 0;
    int max_cam = M2D_MAP_W * M2D_TILE - 320;
    if (s_cam_x > max_cam) s_cam_x = max_cam;
}

static M2DBox2D fighter_hurtbox(const Fighter2D *f) {
    int h = (f->state == L2D_CROUCH) ? 26 : 42;
    M2DBox2D r = { (int16_t)(f->x - 10), (int16_t)(f->y - h), 20, (int16_t)h };
    return r;
}

static void step_luta(uint16_t b1, uint16_t b2, bool p2_human, uint32_t dt_ms) {
    if ((b1 & ~s_f[0].btn_prev) & PAD_START) { Motor2D_Stop(); return; }
    if (s_fight_ms > dt_ms) s_fight_ms -= dt_ms;
    else s_fight_ms = 0;

    if (s_f[0].state != L2D_KO && s_f[1].state != L2D_KO) {
        if (s_f[0].x != s_f[1].x) {
            s_f[0].facing = s_f[0].x < s_f[1].x ? 1 : -1;
            s_f[1].facing = -s_f[0].facing;
        }
    }

    for (int i = 0; i < 2; i++) {
        Fighter2D *f = &s_f[i];
        Fighter2D *opp = &s_f[1 - i];
        uint16_t b = (i == 0) ? b1 : b2;
        if (i == 1 && !p2_human) {
            /* CPU basica para 1 jogador */
            int32_t d = opp->x - f->x;
            int32_t ad = d < 0 ? -d : d;
            b = 0;
            if (ad > 44) b |= (d > 0 ? PAD_RIGHT : PAD_LEFT);
            else if ((s_fight_ms / 180u) % 3u == 0u) b |= PAD_SQUARE;
        }
        uint16_t ap = (uint16_t)(b & ~f->btn_prev);
        f->btn_prev = b;

        if (f->state == L2D_KO) continue;
        if (f->state == L2D_HITSTUN) {
            f->x += f->vx;
            f->vx = f->vx * 2 / 3;
            if (f->stun_left > 0) f->stun_left--;
            else f->state = L2D_IDLE;
            continue;
        }
        if (f->state == L2D_ATTACK) {
            const M2DFightMove *mv = &g_Motor2DMoves[f->move_id % 3];
            f->move_frame++;
            if (!f->hit_done && f->move_frame >= mv->startup && f->move_frame < mv->startup + mv->active) {
                int16_t hx = (int16_t)(f->facing > 0 ? (f->x + mv->hit_dx) : (f->x - mv->hit_dx - mv->hit_w));
                M2DBox2D hitbox = { hx, (int16_t)(f->y + mv->hit_dy), mv->hit_w, mv->hit_h };
                if (Luta2D_BoxOverlap(hitbox, fighter_hurtbox(opp)) && opp->state != L2D_KO) {
                    f->hit_done = 1;
                    bool blk = (opp->state == L2D_BLOCK);
                    int dmg = blk ? mv->chip : mv->damage;
                    opp->hp = (int16_t)(opp->hp > dmg ? opp->hp - dmg : 0);
                    f->super_bar = (int16_t)(f->super_bar + (blk ? 6 : 14));
                    if (f->super_bar > 100) f->super_bar = 100;
                    opp->vx = f->facing * mv->knockback;
                    if (!blk) {
                        opp->state = L2D_HITSTUN;
                        opp->stun_left = mv->stun_frames;
                        opp->combo_taken++;
                        snprintf(s_msg2d, sizeof(s_msg2d), "J%d ACERTOU! COMBO %u", i + 1, (unsigned)opp->combo_taken);
                    } else {
                        snprintf(s_msg2d, sizeof(s_msg2d), "DEFESA!");
                    }
                    if (opp->hp <= 0) {
                        opp->state = L2D_KO;
                        snprintf(s_msg2d, sizeof(s_msg2d), "K.O.! JOGADOR %d VENCEU!", i + 1);
                        if (i == 0 && s_win_flag > 0) Script_SetFlags(Script_Flags() | (1u << ((s_win_flag - 1u) & 31u)));
                    }
                }
            }
            if (f->move_frame >= mv->startup + mv->active + mv->recovery) {
                f->state = L2D_IDLE;
                opp->combo_taken = 0;
            }
            continue;
        }

        /* Ataques */
        if (ap & (PAD_SQUARE | PAD_TRIANGLE | PAD_CIRCLE)) {
            uint8_t mid = (ap & PAD_CIRCLE) && f->super_bar >= 50 ? 2 : ((ap & PAD_TRIANGLE) ? 1 : 0);
            if (mid == 2) f->super_bar = (int16_t)(f->super_bar - 50);
            f->state = L2D_ATTACK;
            f->move_id = mid;
            f->move_frame = 0;
            f->hit_done = 0;
            continue;
        }

        /* Movimento / defesa / pulo */
        int dir = ((b & PAD_RIGHT) ? 1 : 0) - ((b & PAD_LEFT) ? 1 : 0);
        bool back = (dir != 0 && dir != f->facing);
        if (f->y < 196) {
            f->x += dir * 3;
            f->y += f->vy;
            f->vy += 1;
            if (f->y >= 196) { f->y = 196; f->vy = 0; f->state = L2D_IDLE; }
        } else if (ap & PAD_CROSS) {
            f->vy = -9;
            f->y -= 1;
            f->state = L2D_JUMP;
        } else if (b & PAD_DOWN) {
            f->state = L2D_CROUCH;
        } else if (back && opp->state == L2D_ATTACK) {
            f->state = L2D_BLOCK;
        } else if (dir != 0) {
            f->x += dir * 3;
            f->state = L2D_WALK;
        } else {
            f->state = L2D_IDLE;
        }
        if (f->x < 24) f->x = 24;
        if (f->x > 296) f->x = 296;
    }

    /* Pushbox para os dois lutadores nao se atravessarem */
    int32_t dist = s_f[1].x - s_f[0].x;
    if (dist >= 0 && dist < 22) { s_f[0].x -= (22 - dist) / 2; s_f[1].x += (22 - dist) / 2; }
    else if (dist < 0 && -dist < 22) { s_f[1].x -= (22 + dist) / 2; s_f[0].x += (22 + dist) / 2; }
}

void Motor2D_Step(const uint8_t *pad1_raw, const uint8_t *pad2_raw, uint32_t dt_ms) {
    if (s_mode == MOTOR2D_OFF) return;
    static uint16_t p1_prev;
    uint16_t b1 = decode_btn(pad1_raw);
    uint16_t b2 = decode_btn(pad2_raw);
    bool p2_human = pad2_raw && ((const PADTYPE *)pad2_raw)->stat == 0;
    if (s_mode == MOTOR2D_PLATAFORMA) {
        step_plataforma(b1, p1_prev);
        p1_prev = b1;
    } else if (s_mode == MOTOR2D_LUTA) {
        step_luta(b1, b2, p2_human, dt_ms);
    }
}

static void put_t(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size,
                  int x, int y, int w, int h, uint8_t r, uint8_t g, uint8_t b) {
    if (*off + sizeof(TILE) > size || w <= 0 || h <= 0) return;
    TILE *t = (TILE *)(pool + *off);
    setTile(t); setXY0(t, SX(x), SY(y)); setWH(t, SX(w), SY(h)); setRGB0(t, r, g, b);
    addPrim(ot, t); *off += sizeof(TILE);
}

void Motor2D_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    (void)ot_len;
    if (s_mode == MOTOR2D_OFF || !ot || !pool || !offset) return;

    if (s_mode == MOTOR2D_PLATAFORMA) {
        char hud[48];
        snprintf(hud, sizeof(hud), "2D PLATAFORMA | MOEDAS: %d", s_coins);
        Font_DrawUiText(ot, pool, offset, pool_size, 3, hud, 12, 10, 250, 230, 120);

        /* Jogador na frente */
        int px = (s_p_x >> 8) - s_cam_x;
        int py = s_p_y >> 8;
        put_t(ot, pool, offset, pool_size, px - 6, py - 20, 12, 20, 80, 220, 250);

        /* Tiles visiveis */
        int first_tx = s_cam_x / M2D_TILE;
        int last_tx = (s_cam_x + 320) / M2D_TILE + 1;
        if (last_tx >= M2D_MAP_W) last_tx = M2D_MAP_W - 1;
        for (int ty = 0; ty < M2D_MAP_H; ty++) {
            for (int tx = first_tx; tx <= last_tx; tx++) {
                uint8_t t = tile_at(tx, ty);
                if (t == M2D_T_VAZIO) continue;
                int sx = tx * M2D_TILE - s_cam_x, sy = ty * M2D_TILE;
                uint8_t r = 115, g = 90, b = 70;
                if (t == M2D_T_PLATA) { r = 90; g = 165; b = 95; }
                else if (t == M2D_T_PERIGO) { r = 225; g = 55; b = 55; }
                else if (t == M2D_T_MOEDA) { r = 250; g = 215; b = 60; sx += 4; sy += 4; }
                else if (t == M2D_T_META) { r = 75; g = 235; b = 220; }
                int sz = (t == M2D_T_MOEDA) ? 8 : M2D_TILE;
                put_t(ot, pool, offset, pool_size, sx, sy, sz, sz, r, g, b);
            }
        }
        /* Parallax medio e distante */
        int mid_off = (s_cam_x / 2) % 80;
        for (int x = -mid_off; x < 320; x += 80) put_t(ot, pool, offset, pool_size, x, 130, 52, 110, g_Motor2DMap.mid_rgb[0], g_Motor2DMap.mid_rgb[1], g_Motor2DMap.mid_rgb[2]);
        int far_off = (s_cam_x / 4) % 96;
        for (int x = -far_off; x < 320; x += 96) put_t(ot, pool, offset, pool_size, x, 92, 74, 148, g_Motor2DMap.far_rgb[0], g_Motor2DMap.far_rgb[1], g_Motor2DMap.far_rgb[2]);
    } else if (s_mode == MOTOR2D_LUTA) {
        char top[48];
        snprintf(top, sizeof(top), "J1 %3d   [%02u]   J2 %3d", (int)s_f[0].hp, (unsigned)(s_fight_ms / 1000u), (int)s_f[1].hp);
        Font_DrawUiText(ot, pool, offset, pool_size, 3, top, 86, 10, 250, 230, 120);
        Font_DrawUiText(ot, pool, offset, pool_size, 3, s_msg2d, 74, 34, 235, 240, 255);

        /* Barras HP + Super + Arena */
        put_t(ot, pool, offset, pool_size, 20, 22, s_f[0].hp * 110 / 100, 8, 80, 225, 110);
        put_t(ot, pool, offset, pool_size, 190 + (100 - s_f[1].hp) * 110 / 100, 22, s_f[1].hp * 110 / 100, 8, 225, 85, 85);
        put_t(ot, pool, offset, pool_size, 20, 218, s_f[0].super_bar, 5, 85, 190, 255);
        put_t(ot, pool, offset, pool_size, 200, 218, s_f[1].super_bar, 5, 250, 165, 65);

        for (int i = 0; i < 2; i++) {
            M2DBox2D hb = fighter_hurtbox(&s_f[i]);
            uint8_t cr = i == 0 ? 75 : 230, cg = i == 0 ? 185 : 85, cb = i == 0 ? 250 : 95;
            if (s_f[i].state == L2D_HITSTUN) { cr = 255; cg = 235; cb = 120; }
            if (s_f[i].state == L2D_ATTACK) {
                const M2DFightMove *mv = &g_Motor2DMoves[s_f[i].move_id % 3];
                if (s_f[i].move_frame >= mv->startup && s_f[i].move_frame < mv->startup + mv->active) {
                    int16_t hx = (int16_t)(s_f[i].facing > 0 ? (s_f[i].x + mv->hit_dx) : (s_f[i].x - mv->hit_dx - mv->hit_w));
                    put_t(ot, pool, offset, pool_size, hx, s_f[i].y + mv->hit_dy, mv->hit_w, mv->hit_h, 255, 190, 60);
                }
            }
            put_t(ot, pool, offset, pool_size, hb.x, hb.y, hb.w, hb.h, cr, cg, cb);
        }
        put_t(ot, pool, offset, pool_size, 0, 196, 320, 44, 52, 56, 74); /* chao da arena */
    }

    /* Ceu degradê no fundo em ot[0] */
    if (*offset + sizeof(POLY_G4) <= pool_size) {
        POLY_G4 *sky = (POLY_G4 *)(pool + *offset);
        setPolyG4(sky);
        setXY4(sky, 0, 0, SX(320), 0, 0, SY(240), SX(320), SY(240));
        setRGB0(sky, g_Motor2DMap.sky_top[0], g_Motor2DMap.sky_top[1], g_Motor2DMap.sky_top[2]);
        setRGB1(sky, g_Motor2DMap.sky_top[0], g_Motor2DMap.sky_top[1], g_Motor2DMap.sky_top[2]);
        setRGB2(sky, g_Motor2DMap.sky_bot[0], g_Motor2DMap.sky_bot[1], g_Motor2DMap.sky_bot[2]);
        setRGB3(sky, g_Motor2DMap.sky_bot[0], g_Motor2DMap.sky_bot[1], g_Motor2DMap.sky_bot[2]);
        addPrim(ot, sky);
        *offset += sizeof(POLY_G4);
    }
}

int Motor2D_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    int bad = 0;
    Motor2D_Start(MOTOR2D_PLATAFORMA, 0);
    int32_t y0 = s_p_y;
    uint8_t pad1[8] = { 0x00, 0x41, 0xFF, 0xFF, 0x80, 0x80, 0x80, 0x80 };
    uint16_t jbtn = (uint16_t)(~(PAD_CROSS | PAD_RIGHT));
    pad1[2] = (uint8_t)(jbtn & 0xFFu); pad1[3] = (uint8_t)(jbtn >> 8);
    Motor2D_Step(pad1, NULL, 16u);
    if (s_p_y >= y0) bad++;
    uint32_t off = 0;
    Motor2D_Render(ot, ot_len, pool, &off, pool_size);
    if (off == 0) bad++;

    M2DBox2D a = { 10, 10, 20, 20 }, b = { 25, 15, 10, 10 }, c = { 40, 10, 10, 10 };
    if (!Luta2D_BoxOverlap(a, b) || Luta2D_BoxOverlap(a, c)) bad++;

    Motor2D_Start(MOTOR2D_LUTA, 0);
    s_f[1].x = 122; /* ao alcance do golpe forte */
    uint8_t pad2[8] = { 0x00, 0x41, 0xFF, 0xFF, 0x80, 0x80, 0x80, 0x80 };
    uint16_t abtn = (uint16_t)(~PAD_TRIANGLE);
    pad1[2] = (uint8_t)(abtn & 0xFFu); pad1[3] = (uint8_t)(abtn >> 8);
    for (int f = 0; f < 16; f++) {
        Motor2D_Step(pad1, pad2, 16u);
        pad1[2] = 0xFF; pad1[3] = 0xFF;
    }
    if (s_f[1].hp >= 100) bad++;
    uint32_t off2 = 0;
    Motor2D_Render(ot, ot_len, pool, &off2, pool_size);
    if (off2 == 0) bad++;
    Motor2D_Stop();

    snprintf(msg, (size_t)max, "plat_y=%d->%d luta_hp2=%d ui=%uB", (int)(y0 >> 8), (int)(s_p_y >> 8), (int)s_f[1].hp, (unsigned)(off + off2));
    return bad == 0 ? 1 : 0;
}
