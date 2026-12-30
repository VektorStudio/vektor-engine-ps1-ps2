/*
 * O CLIMA (ver weather.h).
 */
#include "ps1_libgte.h" /* antes de tudo: o NormalClip dele, não o do psxgte.h */
#include "vibra.h"
#include "weather.h"
#include "collision.h"
#include <psxgpu.h>
#include <inline_c.h>
#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include "ps1_profiler.h"
#include "screen.h"
#include "screen_fx.h"
#include "sound_bank.h"
#include "atmosphere.h"
#include "spu_audio.h"

#define WBOX 4096          /* o lado da caixa em unidades (4 m), com o centro 2 m à frente da câmera */
#define WMASK (WBOX - 1)
#define WHALF (WBOX / 2)

typedef struct {
    int32_t x, y, z; /* no mundo, Q4 (16 = 1 unidade); só os 12 bits de baixo da parte inteira valem (a caixa dá a volta) */
    uint8_t phase;   /* o balanço da neve e das folhas, e o giro das folhas */
    int8_t jitter;   /* cada gota com a sua velocidade (unidades por quadro) */
    uint8_t shade;   /* a cor das folhas */
    uint8_t pad;
} Particle;

static Particle s_p[WEATHER_MAX];
static uint32_t s_count;
static uint8_t s_kind;
static int16_t s_wind_x, s_wind_z;
static uint32_t s_seed = 0x6A09E667u;
static uint32_t s_splashes;          /* respingos desenhados desde o Set (o autoteste lê) */
static const RoomDefinition *s_room; /* a sala do clima (o script volta para a dela com intensidade 255) */

static uint32_t rnd(void) {
    s_seed = s_seed * 1664525u + 1013904223u;
    return s_seed >> 8;
}

/* o raio (item 61b) */
#define BOLT_POINTS 10
#define BOLT_FRAMES 8
static int16_t s_bolt_x[BOLT_POINTS], s_bolt_y[BOLT_POINTS]; /* o tronco, de cima para baixo, na tela */
static int16_t s_branch_x[4], s_branch_y[4];                  /* o galho, saindo do 4º ponto */
static uint32_t s_bolt_left;    /* quadros que o raio ainda aparece */
static uint32_t s_thunder_left; /* quadros até o trovão (0 = nenhum esperando) */
static uint32_t s_thunder_fired;
static uint8_t s_bolt_strength;

uint32_t Weather_ThunderDelay(uint32_t meters) {
    if (meters > 3000u) meters = 3000u;
    return (meters * 716u) >> 12;
}

void Weather_Bolt(uint32_t meters, uint8_t strength) {
    if (!strength) strength = 220;
    s_bolt_strength = strength;
    ScreenFx_Lightning(12, strength);
    /* o tronco: do alto da tela até perto do meio, cada passo desviando para um lado */
    int32_t x = 40 + (int32_t)(rnd() % (SCREEN_W - 80));
    int32_t bottom = SCREEN_H / 2 - 10 + (int32_t)(rnd() % 30);
    for (int i = 0; i < BOLT_POINTS; i++) {
        s_bolt_x[i] = (int16_t)x;
        s_bolt_y[i] = (int16_t)(i * bottom / (BOLT_POINTS - 1));
        x += (int32_t)(rnd() % 25) - 12;
    }
    int32_t bx = s_bolt_x[3], by = s_bolt_y[3], dir = (rnd() & 1) ? 1 : -1;
    for (int i = 0; i < 4; i++) {
        s_branch_x[i] = (int16_t)bx;
        s_branch_y[i] = (int16_t)by;
        bx += dir * (6 + (int32_t)(rnd() % 10));
        by += 8 + (int32_t)(rnd() % 8);
    }
    s_bolt_left = BOLT_FRAMES;
    s_thunder_left = Weather_ThunderDelay(meters);
    if (!s_thunder_left) { /* colado: o trovão junto com o clarão */
        s_thunder_fired++;
        if (SoundBank_Find("TROVAO") >= 0) Sound_Play("TROVAO");
        Vibra_Pulso(255, 600, true); /* C1: colado, o estalo forte */
    }
}

/* a cor da neblina da GTE no clarão: a da sala puxada para o branco azulado pela força que falta */
static void bolt_fog(uint32_t left) {
    uint8_t r, g, b;
    Atmosphere_GetClearColor(&r, &g, &b);
    if (left) {
        int32_t k = (int32_t)(left * s_bolt_strength / BOLT_FRAMES); /* 0..255 */
        r = (uint8_t)(r + (((220 - (int32_t)r) * k) >> 8));
        g = (uint8_t)(g + (((225 - (int32_t)g) * k) >> 8));
        b = (uint8_t)(b + (((255 - (int32_t)b) * k) >> 8));
    }
    gte_SetFarColor((int32_t)r, (int32_t)g, (int32_t)b);
}

/* anda o raio e o trovão; desenha o raio (linhas no índice 4 da OT: por cima da cena); devolve as primitivas */
static uint32_t bolt_tick(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size, uint32_t vblanks) {
    uint32_t drawn = 0;
    if (s_thunder_left) {
        s_thunder_left = s_thunder_left > vblanks ? s_thunder_left - vblanks : 0;
        if (!s_thunder_left) {
            s_thunder_fired++;
            if (SoundBank_Find("TROVAO") >= 0) Sound_Play("TROVAO");
            Vibra_Pulso(140, 500, false); /* C1: o trovão de longe, um ronco */
        }
    }
    if (!s_bolt_left) return 0;
    s_bolt_left = s_bolt_left > vblanks ? s_bolt_left - vblanks : 0;
    bolt_fog(s_bolt_left);
    if (!s_bolt_left || !ot) return 0;
    uint8_t c = (uint8_t)(100 + (155 * s_bolt_left) / BOLT_FRAMES);
    uint32_t off = *offset;
    for (int i = 0; i + 1 < BOLT_POINTS + 3; i++) {
        if (off + sizeof(LINE_F2) > pool_size) break;
        int16_t x0, y0, x1, y1;
        if (i < BOLT_POINTS - 1) {
            x0 = s_bolt_x[i]; y0 = s_bolt_y[i]; x1 = s_bolt_x[i + 1]; y1 = s_bolt_y[i + 1];
        } else {
            int k = i - (BOLT_POINTS - 1);
            x0 = s_branch_x[k]; y0 = s_branch_y[k]; x1 = s_branch_x[k + 1]; y1 = s_branch_y[k + 1];
        }
        LINE_F2 *l = (LINE_F2 *)(pool + off);
        setLineF2(l);
        setXY2(l, x0, y0, x1, y1);
        setRGB0(l, c, c, 255);
        addPrim(ot + 4, l);
        off += sizeof(LINE_F2);
        drawn++;
    }
    *offset = off;
    return drawn;
}

static int s_rain_voice = -1; /* a voz do laço da chuva (item 61c; -1 = parada) */
static uint32_t s_rain_starts;

/* a chuva no som: o laço CHUVA do banco toca enquanto chove (a voz repete sozinha pelo laço do VAG) e para sem ela */
static void rain_sound(int on) {
    if (on && s_rain_voice < 0 && SoundBank_Find("CHUVA") >= 0) {
        s_rain_voice = Sound_Play("CHUVA");
        if (s_rain_voice >= 0) s_rain_starts++;
    } else if (!on && s_rain_voice >= 0) {
        SPU_StopSound(s_rain_voice);
        s_rain_voice = -1;
    }
}

void Weather_Set(uint8_t kind, uint32_t count, int16_t wind_x, int16_t wind_z) {
    if (kind > WEATHER_LEAVES) kind = WEATHER_NONE;
    rain_sound(kind == WEATHER_RAIN && count > 0);
    if (count > WEATHER_MAX) count = WEATHER_MAX;
    s_kind = kind;
    s_count = kind == WEATHER_NONE ? 0 : count;
    s_wind_x = wind_x;
    s_wind_z = wind_z;
    s_splashes = 0;
    for (uint32_t i = 0; i < s_count; i++) {
        Particle *p = &s_p[i];
        p->x = (int32_t)((rnd() & WMASK) << 4);
        p->y = (int32_t)((rnd() & WMASK) << 4);
        p->z = (int32_t)((rnd() & WMASK) << 4);
        p->phase = (uint8_t)rnd();
        p->jitter = (int8_t)((int)(rnd() & 31) - 16);
        p->shade = (uint8_t)(rnd() & 3);
    }
}

void Weather_SetRoom(const RoomDefinition *room) {
    s_room = room;
    if (!room || !room->weather_kind) Weather_Set(WEATHER_NONE, 0, 0, 0);
    else Weather_Set(room->weather_kind, room->weather_count, room->wind_x, room->wind_z);
}

void Weather_Script(uint8_t kind, uint8_t intensity) {
    uint32_t count;
    if (intensity == 255) count = s_room && s_room->weather_count ? s_room->weather_count : (60u * WEATHER_MAX + 50u) / 100u;
    else count = ((uint32_t)(intensity > 100 ? 100 : intensity) * WEATHER_MAX + 50u) / 100u;
    Weather_Set(kind, count, s_room ? s_room->wind_x : s_wind_x, s_room ? s_room->wind_z : s_wind_z);
}

uint8_t Weather_Kind(void) { return s_kind; }
uint32_t Weather_BoltGlow(void) { return s_bolt_left ? s_bolt_left * s_bolt_strength / BOLT_FRAMES : 0u; }
uint32_t Weather_Count(void) { return s_count; }

/* a velocidade de queda em unidades por quadro: chuva ~7,6 m/s, neve ~0,6 m/s, folhas ~0,5 m/s */
static int32_t fall(const Particle *p) {
    switch (s_kind) {
    case WEATHER_RAIN: return 130 + p->jitter;
    case WEATHER_SNOW: return 10 + (p->jitter >> 3);
    default: return 8 + (p->jitter >> 3);
    }
}

static void step(uint32_t frames) {
    const int32_t sway = s_kind == WEATHER_SNOW ? 6 : s_kind == WEATHER_LEAVES ? 14 : 0;
    for (uint32_t f = 0; f < frames; f++) {
        for (uint32_t i = 0; i < s_count; i++) {
            Particle *p = &s_p[i];
            p->y += fall(p) << 4;
            p->x += s_wind_x;
            p->z += s_wind_z;
            if (sway) {
                p->phase = (uint8_t)(p->phase + 3);
                p->x += (sway * isin((int32_t)p->phase << 4)) >> 8; /* isin: 4096 = 1,0; >> 12 e << 4 (Q4) */
            }
        }
    }
}

/* o representante da coordenada c (Q4, só os bits da caixa valem) mais perto do centro cam: de -WHALF a WHALF - 1 */
static inline int32_t rel(int32_t c, int32_t cam) {
    return (((c >> 4) - (cam - WHALF)) & WMASK) - WHALF;
}

/* projeta um ponto relativo à câmera; devolve a profundidade na OT (0 = atrás ou fora) */
static uint32_t project(int32_t x, int32_t y, int32_t z, int16_t *sx, int16_t *sy, uint32_t ot_len) {
    SVECTOR v = { (int16_t)x, (int16_t)y, (int16_t)z, 0 };
    long sxy = 0, pz = 0, flag = 0;
    long otz = RotTransPers(&v, &sxy, &pz, &flag);
    if (flag & (1u << 17 | 1u << 14 | 1u << 13 | 1u << 18)) return 0; /* divisão saturada, tela saturada, atrás */
    *sx = (int16_t)(sxy & 0xFFFF);
    *sy = (int16_t)(sxy >> 16);
    if (otz <= 4 || otz >= (long)ot_len) return 0;
    if (*sx < -8 || *sx > SCREEN_W + 8 || *sy < -8 || *sy > SCREEN_H + 8) return 0;
    return (uint32_t)otz;
}

/* as ondas das poças (item 61e): 3 por poça, cada uma num ponto, abrindo por RIPPLE_FRAMES quadros */
#define RIPPLES 3
#define RIPPLE_FRAMES 24
typedef struct {
    int16_t x, z;
    uint8_t age;
    uint8_t pad;
} Ripple;
static Ripple s_ripple[4][RIPPLES];
static uint32_t s_puddle_mirror; /* linhas do raio espelhado desenhadas (o autoteste lê) */

static void ripple_spawn(const int16_t *q, Ripple *r) {
    /* AU10 (16/11/2026, PS1-A10-ERR-001): a largura da poça no mínimo 1: com a caixa invertida (x1 = x0 - 1) o resto
     * era por zero, e o build usa o -mdivide-breaks (a divisão por zero trava o console com a exceção do break) */
    int32_t lx = q[2] - q[0] + 1, lz = q[3] - q[1] + 1;
    r->x = (int16_t)(q[0] + (int32_t)(rnd() % (uint32_t)(lx > 0 ? lx : 1)));
    r->z = (int16_t)(q[1] + (int32_t)(rnd() % (uint32_t)(lz > 0 ? lz : 1)));
    r->age = (uint8_t)(rnd() % RIPPLE_FRAMES);
}

/* um ponto do chão (y = 0) relativo à câmera; 0 = longe demais (fora do int16) ou atrás */
static uint32_t project_floor(int32_t wx, int32_t wy, int32_t wz, int32_t cx, int32_t cy, int32_t cz, int16_t *sx, int16_t *sy, uint32_t ot_len) {
    int32_t x = wx - cx, y = wy - cy, z = wz - cz;
    if (x < -32000 || x > 32000 || y < -32000 || y > 32000 || z < -32000 || z > 32000) return 0;
    return project(x, y, z, sx, sy, ot_len);
}

/* 10/11/2026: a altura de cada poça é a do chão de verdade no meio dela (o topo da caixa de piso da sala, pelo
 * Collision_GroundY; 0 se a sala não tem piso). Antes ela ficava sempre em y = 0, e no terreno de placas de 30 cm do Hollow
 * (o topo 12 a 26 cm acima) ela ficava enterrada e aparecia deslocada do chão, como um bloco claro. Lida uma vez por sala. */
static const RoomDefinition *s_puddle_room;
static int32_t s_puddle_y[4];

static void puddle_heights(const RoomDefinition *r) {
    if (r == s_puddle_room) return;
    s_puddle_room = r;
    for (uint32_t k = 0; k < 4u; k++) {
        int32_t g = 0;
        if (k < r->puddle_count) {
            const int16_t *q = r->puddles[k];
            if (!Collision_GroundY(r, ((int32_t)q[0] + q[2]) / 2, ((int32_t)q[1] + q[3]) / 2, 0, &g)) g = 0;
        }
        s_puddle_y[k] = g;
    }
}

static uint32_t draw_puddles(int32_t cx, int32_t cy, int32_t cz, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset,
                             uint32_t pool_size, uint32_t frames) {
    const RoomDefinition *r = s_room;
    if (!r || !r->puddle_count) return 0;
    puddle_heights(r);
    uint32_t drawn = 0, off = *offset;
    const uint32_t flash = s_bolt_left ? s_bolt_left * s_bolt_strength / BOLT_FRAMES : 0; /* 0..255 */
    for (uint32_t k = 0; k < r->puddle_count && k < 4u; k++) {
        const int16_t *q = r->puddles[k];
        const int32_t pud_y = s_puddle_y[k];
        if (off + sizeof(POLY_F4) + sizeof(DR_TPAGE) > pool_size) break;
        POLY_F4 *f = (POLY_F4 *)(pool + off);
        uint32_t z0 = project_floor(q[0], pud_y, q[1], cx, cy, cz, &f->x0, &f->y0, ot_len);
        uint32_t z1 = project_floor(q[2], pud_y, q[1], cx, cy, cz, &f->x1, &f->y1, ot_len);
        uint32_t z2 = project_floor(q[0], pud_y, q[3], cx, cy, cz, &f->x2, &f->y2, ot_len);
        uint32_t z3 = project_floor(q[2], pud_y, q[3], cx, cy, cz, &f->x3, &f->y3, ot_len);
        if (!z0 || !z1 || !z2 || !z3) continue; /* algum canto atrás da câmera ou fora: a poça fica sem brilho neste quadro */
        uint32_t oz = (z0 + z1 + z2 + z3) >> 2;
        if (oz > 2) oz -= 2; /* um pouco à frente do chão no mesmo lugar */
        /* o brilho do céu (azulado, fraco) e o clarão do raio (branco) somados ao chão */
        setPolyF4(f);
        setSemiTrans(f, 1);
        setRGB0(f, (uint8_t)(18 + (flash * 150 >> 8)), (uint8_t)(22 + (flash * 155 >> 8)), (uint8_t)(34 + (flash * 170 >> 8)));
        addPrim(ot + oz, f);
        off += sizeof(POLY_F4);
        DR_TPAGE *tp = (DR_TPAGE *)(pool + off);
        setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
        addPrim(ot + oz, tp);
        off += sizeof(DR_TPAGE);
        drawn++;
        /* a caixa da poça na tela (para o raio espelhado) */
        int16_t xl = f->x0, xr = f->x0, yt = f->y0, yb = f->y0;
        const int16_t px[3] = { f->x1, f->x2, f->x3 }, py[3] = { f->y1, f->y2, f->y3 };
        for (int j = 0; j < 3; j++) {
            if (px[j] < xl) xl = px[j];
            if (px[j] > xr) xr = px[j];
            if (py[j] < yt) yt = py[j];
            if (py[j] > yb) yb = py[j];
        }
        /* as ondas: só com chuva; o anel é um losango que abre e apaga */
        for (int j = 0; j < RIPPLES && s_kind == WEATHER_RAIN; j++) {
            Ripple *rp = &s_ripple[k][j];
            if (rp->x == 0 && rp->z == 0 && rp->age == 0) ripple_spawn(q, rp);
            rp->age = (uint8_t)(rp->age + frames);
            if (rp->age >= RIPPLE_FRAMES) ripple_spawn(q, rp), rp->age = 0;
            int32_t rad = 24 + rp->age * 6;
            int16_t ax, ay, bx, by, ccx, ccy, dx, dy;
            if (!project_floor(rp->x - rad, pud_y, rp->z, cx, cy, cz, &ax, &ay, ot_len) || !project_floor(rp->x, pud_y, rp->z - rad, cx, cy, cz, &bx, &by, ot_len) ||
                !project_floor(rp->x + rad, pud_y, rp->z, cx, cy, cz, &ccx, &ccy, ot_len) || !project_floor(rp->x, pud_y, rp->z + rad, cx, cy, cz, &dx, &dy, ot_len))
                continue;
            uint8_t c = (uint8_t)(70 - rp->age * 70 / RIPPLE_FRAMES);
            const int16_t lx[5] = { ax, bx, ccx, dx, ax }, ly[5] = { ay, by, ccy, dy, ay };
            for (int e = 0; e < 4; e++) {
                if (off + sizeof(LINE_F2) + sizeof(DR_TPAGE) > pool_size) break;
                LINE_F2 *l = (LINE_F2 *)(pool + off);
                setLineF2(l);
                setSemiTrans(l, 1);
                setXY2(l, lx[e], ly[e], lx[e + 1], ly[e + 1]);
                setRGB0(l, c, c, (uint8_t)(c + 10));
                addPrim(ot + oz, l);
                off += sizeof(LINE_F2);
                DR_TPAGE *t2 = (DR_TPAGE *)(pool + off);
                setDrawTPage(t2, 0, 1, getTPage(0, 1, 0, 0));
                addPrim(ot + oz, t2);
                off += sizeof(DR_TPAGE);
                drawn++;
            }
        }
        /* o raio espelhado: o tronco de cabeça para baixo, achatado na caixa da poça */
        if (s_bolt_left && xr > xl && yb > yt) {
            int32_t top = s_bolt_y[0], bot = s_bolt_y[BOLT_POINTS - 1], h = bot - top > 0 ? bot - top : 1;
            int32_t mid = (xl + xr) / 2, x0 = s_bolt_x[0];
            uint8_t c = (uint8_t)(60 + (flash * 120 >> 8));
            for (int i = 0; i + 1 < BOLT_POINTS; i++) {
                if (off + sizeof(LINE_F2) > pool_size) break;
                LINE_F2 *l = (LINE_F2 *)(pool + off);
                setLineF2(l);
                setXY2(l, (int16_t)(mid + (s_bolt_x[i] - x0) / 2), (int16_t)(yb - (s_bolt_y[i] - top) * (yb - yt) / h),
                       (int16_t)(mid + (s_bolt_x[i + 1] - x0) / 2), (int16_t)(yb - (s_bolt_y[i + 1] - top) * (yb - yt) / h));
                setRGB0(l, c, c, (uint8_t)(c + 40 > 255 ? 255 : c + 40));
                addPrim(ot + (oz > 1 ? oz - 1 : oz), l);
                off += sizeof(LINE_F2);
                drawn++;
                s_puddle_mirror++;
            }
        }
    }
    *offset = off;
    return drawn;
}

uint32_t Weather_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                      uint32_t vblanks) {
    uint32_t bolt = bolt_tick(ot, pool, offset, pool_size, vblanks); /* o raio e o trovão (item 61b), com ou sem partículas */
    if (view && s_room && s_room->puddle_count) {
        /* as poças (item 61e) vão antes das gotas e com a câmera de agora */
        const int32_t pcx = -(((int32_t)view->m[0][0] * view->t[0] + (int32_t)view->m[1][0] * view->t[1] + (int32_t)view->m[2][0] * view->t[2]) >> 12);
        const int32_t pcy = -(((int32_t)view->m[0][1] * view->t[0] + (int32_t)view->m[1][1] * view->t[1] + (int32_t)view->m[2][1] * view->t[2]) >> 12);
        const int32_t pcz = -(((int32_t)view->m[0][2] * view->t[0] + (int32_t)view->m[1][2] * view->t[1] + (int32_t)view->m[2][2] * view->t[2]) >> 12);
        MATRIX pm = *view;
        pm.t[0] = pm.t[1] = pm.t[2] = 0;
        Screen_SetGteMatrix(&pm);
        bolt += draw_puddles(pcx, pcy, pcz, ot, ot_len, pool, offset, pool_size, vblanks > 4u ? 4u : vblanks);
    }
    if (!s_count || !view) return bolt;
    step(vblanks > 4u ? 4u : vblanks);
    /* a câmera no mundo: c = -Rᵀ·t; os pontos vão relativos a ela, então a translação da GTE é 0 */
    const int32_t cx = -(((int32_t)view->m[0][0] * view->t[0] + (int32_t)view->m[1][0] * view->t[1] + (int32_t)view->m[2][0] * view->t[2]) >> 12);
    const int32_t cy = -(((int32_t)view->m[0][1] * view->t[0] + (int32_t)view->m[1][1] * view->t[1] + (int32_t)view->m[2][1] * view->t[2]) >> 12);
    const int32_t cz = -(((int32_t)view->m[0][2] * view->t[0] + (int32_t)view->m[1][2] * view->t[1] + (int32_t)view->m[2][2] * view->t[2]) >> 12);
    /* o centro da caixa: 2 m à frente da câmera (a linha 3 da vista é a frente dela no mundo); centrada na câmera, só
     * ~5% da caixa caía no campo de visão (o resto atrás, em cima e embaixo; medido no WEATHERTEST) */
    const int32_t bx = cx + ((view->m[2][0] * WHALF) >> 12), by = cy + ((view->m[2][1] * WHALF) >> 12),
                  bz = cz + ((view->m[2][2] * WHALF) >> 12);
    const int32_t ox = bx - cx, oy = by - cy, oz0 = bz - cz;
    MATRIX m = *view;
    m.t[0] = m.t[1] = m.t[2] = 0;
    Screen_SetGteMatrix(&m);
    uint32_t drawn = 0, off = *offset;
    for (uint32_t i = 0; i < s_count; i++) {
        const Particle *p = &s_p[i];
        int32_t x = rel(p->x, bx) + ox, y = rel(p->y, by) + oy, z = rel(p->z, bz) + oz0;
        int16_t sx0, sy0, sx1, sy1;
        if (s_kind == WEATHER_RAIN) {
            if (off + sizeof(LINE_G2) + sizeof(DR_TPAGE) > pool_size) break;
            int32_t v = fall(p);
            if (cy + y >= 0) {
                /* abaixo do chão: o respingo logo depois de cair, depois some até a caixa dar a volta */
                if (cy + y >= 2 * v) continue;
                uint32_t oz = project(x - 24, -cy, z, &sx0, &sy0, ot_len);
                if (!oz || !project(x + 24, -cy, z, &sx1, &sy1, ot_len)) continue;
                LINE_G2 *l = (LINE_G2 *)(pool + off);
                setLineG2(l);
                setSemiTrans(l, 1);
                setXY2(l, sx0, sy0, sx1, sy1);
                setRGB0(l, 60, 70, 90);
                setRGB1(l, 60, 70, 90);
                addPrim(ot + oz, l);
                off += sizeof(LINE_G2);
                DR_TPAGE *tp = (DR_TPAGE *)(pool + off);
                setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0)); /* B + F: depois do traço no mesmo índice = desenhado antes */
                addPrim(ot + oz, tp);
                off += sizeof(DR_TPAGE);
                s_splashes++;
                drawn++;
                continue;
            }
            /* a gota: do topo (o caminho de 2 quadros para trás, escuro) ao pé (claro) */
            uint32_t oz = project(x, y, z, &sx1, &sy1, ot_len);
            if (!oz || !project(x - (s_wind_x >> 3), y - 2 * v, z - (s_wind_z >> 3), &sx0, &sy0, ot_len)) continue;
            LINE_G2 *l = (LINE_G2 *)(pool + off);
            setLineG2(l);
            setSemiTrans(l, 1);
            setXY2(l, sx0, sy0, sx1, sy1);
            setRGB0(l, 8, 10, 14);
            setRGB1(l, 70, 80, 100);
            addPrim(ot + oz, l);
            off += sizeof(LINE_G2);
            DR_TPAGE *tp = (DR_TPAGE *)(pool + off);
            setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
            addPrim(ot + oz, tp);
            off += sizeof(DR_TPAGE);
            drawn++;
        } else if (s_kind == WEATHER_SNOW) {
            if (off + sizeof(TILE) > pool_size) break;
            if (cy + y >= 0) continue; /* debaixo do chão */
            uint32_t oz = project(x, y, z, &sx0, &sy0, ot_len);
            if (!oz) continue;
            TILE *t = (TILE *)(pool + off);
            setTile(t);
            int s = oz < 400u ? 2 : 1;
            setXY0(t, sx0, sy0);
            setWH(t, s, s);
            setRGB0(t, 200, 200, 214);
            addPrim(ot + oz, t);
            off += sizeof(TILE);
            drawn++;
        } else {
            if (off + sizeof(POLY_F3) > pool_size) break;
            if (cy + y >= 0) continue;
            uint32_t oz = project(x, y, z, &sx0, &sy0, ot_len);
            if (!oz) continue;
            /* um triângulo de raio pela distância (1 a 6 pixels), girando pela fase */
            int32_t r = 1600 / (int32_t)oz;
            if (r < 1) r = 1;
            if (r > 6) r = 6;
            int32_t a = (int32_t)p->phase << 5;
            int32_t c = icos(a), sn = isin(a);
            POLY_F3 *t = (POLY_F3 *)(pool + off);
            setPolyF3(t);
            setXY3(t, (int16_t)(sx0 + ((r * c) >> 12)), (int16_t)(sy0 + ((r * sn) >> 12)),
                   (int16_t)(sx0 + ((r * (-c - sn)) >> 13)), (int16_t)(sy0 + ((r * (c - sn)) >> 13)),
                   (int16_t)(sx0 + ((r * (sn - c)) >> 13)), (int16_t)(sy0 + ((r * (-c - sn)) >> 13)));
            static const uint8_t cores[4][3] = { { 110, 70, 30 }, { 150, 90, 30 }, { 120, 100, 40 }, { 90, 50, 25 } };
            setRGB0(t, cores[p->shade][0], cores[p->shade][1], cores[p->shade][2]);
            addPrim(ot + oz, t);
            off += sizeof(POLY_F3);
            drawn++;
        }
    }
    *offset = off;
    return drawn + bolt;
}

/*
 * BOLTTEST (item 61b): o atraso do trovão (343 m = 60 quadros menos o arredondamento: 59; 1000 m = 174; 0 m = já no
 * quadro seguinte), o trovão sai no quadro certo e só uma vez, o raio desenhado (o tronco e o galho) some depois de
 * BOLT_FRAMES quadros e a cor da neblina da GTE volta à da sala no fim.
 */
void Weather_BoltSelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size) {
    int conta = Weather_ThunderDelay(343) == 59 && Weather_ThunderDelay(1000) == 174 && Weather_ThunderDelay(0) == 0 &&
                Weather_ThunderDelay(99999) == Weather_ThunderDelay(3000);
    uint32_t fired0 = s_thunder_fired;
    Weather_Bolt(100, 240); /* 100 m: 17 quadros */
    uint32_t off = 0;
    ClearOTagR(ot, ot_len);
    uint32_t first = bolt_tick(ot, pool, &off, pool_size, 1);
    uint32_t antes = 0, depois;
    for (int k = 0; k < 15; k++) bolt_tick(NULL, pool, &off, pool_size, 1); /* 16 quadros: ainda não */
    antes = s_thunder_fired - fired0;
    bolt_tick(NULL, pool, &off, pool_size, 1); /* o 17º */
    depois = s_thunder_fired - fired0;
    for (int k = 0; k < 30; k++) bolt_tick(NULL, pool, &off, pool_size, 1);
    off = 0;
    ClearOTagR(ot, ot_len);
    uint32_t last = bolt_tick(ot, pool, &off, pool_size, 1);
    int trovao = antes == 0 && depois == 1 && s_thunder_fired - fired0 == 1;
    int raio = first == BOLT_POINTS - 1 + 3 && last == 0;
    int ok = conta && trovao && raio;
    printf(ok ? "PS1ENGINE:BOLTTEST OK atraso 343 m = %u quadros, 1000 m = %u; trovao no quadro 17 (antes %u, no 17o %u); raio %u linhas e depois %u; neblina de volta%s\n"
              : "PS1ENGINE:BOLTTEST FAIL atraso 343 m = %u quadros, 1000 m = %u; trovao antes %u, no 17o %u; raio %u linhas e depois %u%s\n",
           (unsigned)Weather_ThunderDelay(343), (unsigned)Weather_ThunderDelay(1000), (unsigned)antes, (unsigned)depois, (unsigned)first,
           (unsigned)last, SoundBank_Find("TROVAO") >= 0 ? "; o som TROVAO tocou" : "; sem o som TROVAO no banco (so a conta)");
    ScreenFx_Lightning(1, 1); /* o clarão do teste acaba logo */
}

/*
 * PUDDLETEST (item 61e): uma sala de mentira com uma poça de 2 x 2 m no chão, 3 m à frente da câmera (a 1,6 m do chão,
 * olhando um pouco para baixo). Sem chuva: só o brilho (1 quadro). Com chuva: o brilho e os 3 anéis (4 linhas cada).
 * No raio: o brilho mais claro e o raio espelhado (9 linhas). E o custo (CPU + GPU, sem a OT vazia).
 */
void Weather_PuddleSelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size) {
    static RoomDefinition fake;
    memset(&fake, 0, sizeof(fake));
    fake.puddle_count = 1;
    fake.puddles[0][0] = -1024; fake.puddles[0][1] = 2048; fake.puddles[0][2] = 1024; fake.puddles[0][3] = 4096;
    const RoomDefinition *room0 = s_room;
    uint8_t kind0 = s_kind;
    uint32_t count0 = s_count;
    int16_t wx0 = s_wind_x, wz0 = s_wind_z;
    s_room = &fake;
    s_puddle_room = 0;
    /* a vista: girada ~20 graus para baixo em X (cos 3849, sen 1401), a câmera em y = -1638 */
    MATRIX view;
    memset(&view, 0, sizeof(view));
    view.m[0][0] = 4096;
    view.m[1][1] = 3849; view.m[1][2] = -1401;
    view.m[2][1] = 1401; view.m[2][2] = 3849;
    /* t = -R·c, c = (0, -1638, 0) */
    view.t[0] = 0;
    view.t[1] = (3849 * 1638) >> 12;
    view.t[2] = (1401 * 1638) >> 12;
    Weather_Set(WEATHER_NONE, 0, 0, 0);
    uint32_t off = 0;
    ClearOTagR(ot, ot_len);
    uint32_t seco = Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
    Weather_Set(WEATHER_RAIN, 0, 0, 0); /* a chuva sem gotas: só as poças */
    s_kind = WEATHER_RAIN;
    off = 0;
    ClearOTagR(ot, ot_len);
    uint32_t chuva = Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
    const POLY_F4 *pf = (const POLY_F4 *)pool;
    uint8_t brilho = pf->r0;
    uint32_t m0 = s_puddle_mirror;
    Weather_Bolt(3000, 255);
    off = 0;
    ClearOTagR(ot, ot_len);
    uint16_t base_mark, base, cpu, gpu;
    DrawSync(0);
    VSync(0);
    base_mark = Profiler_Mark();
    DrawOTag(ot + (ot_len - 1));
    DrawSync(0);
    base = Profiler_GetRasterScanlines(base_mark);
    ClearOTagR(ot, ot_len);
    VSync(0);
    uint16_t mark = Profiler_Mark();
    uint32_t raio = Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
    cpu = Profiler_GetRasterScanlines(mark);
    /* o 1º primitivo do pool é a 1ª linha do raio no céu; a poça vem depois dele: procura o F4 pelo tamanho do raio */
    const POLY_F4 *pf2 = (const POLY_F4 *)(pool + (BOLT_POINTS - 1 + 3) * sizeof(LINE_F2));
    uint8_t clarao = pf2->r0;
    uint16_t gm = Profiler_Mark();
    DrawOTag(ot + (ot_len - 1));
    DrawSync(0);
    uint16_t g = Profiler_GetRasterScanlines(gm);
    gpu = (uint16_t)(g > base ? g - base : 0);
    uint32_t espelho = s_puddle_mirror - m0;
    int ok = seco == 1 && chuva == 1 + RIPPLES * 4 && clarao > brilho + 60 && espelho == BOLT_POINTS - 1 && cpu + gpu <= 20;
    printf(ok ? "PS1ENGINE:PUDDLETEST OK seca %u prim, com chuva %u (o brilho e %u aneis), no raio o brilho %u -> %u e %u linhas do raio espelhado; custo CPU %u + GPU %u linhas\n"
              : "PS1ENGINE:PUDDLETEST FAIL seca %u prim, com chuva %u (o brilho e %u aneis), no raio o brilho %u -> %u e %u linhas do raio espelhado; custo CPU %u + GPU %u linhas\n",
           (unsigned)seco, (unsigned)chuva, (unsigned)RIPPLES, (unsigned)brilho, (unsigned)clarao, (unsigned)espelho, (unsigned)cpu, (unsigned)gpu);
    (void)raio;
    /* volta tudo (e o raio do teste acaba) */
    s_bolt_left = 0;
    s_thunder_left = 0;
    ScreenFx_Lightning(1, 1);
    bolt_fog(0);
    s_room = room0;
    s_puddle_room = 0;
    Weather_Set(kind0, count0, wx0, wz0);
}

/*
 * WEATHERTEST (item 61a), sem sala: a câmera a 1 m do chão olhando para +Z.
 *   - o vento: a chuva só cai e anda com o vento, então em 60 quadros a 1ª gota andou 60 x vento em X;
 *   - a caixa toroidal: a câmera anda 100 m e o número de partículas na tela fica perto do de antes (elas vão junto);
 *   - o respingo: com a chuva, alguma gota chega no chão e vira o traço;
 *   - o custo do pool cheio (96) de cada tipo: as linhas da CPU montando e da GPU desenhando, para o orçamento.
 */
void Weather_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size) {
    MATRIX view;
    memset(&view, 0, sizeof(view));
    view.m[0][0] = view.m[1][1] = view.m[2][2] = 4096;
    view.t[1] = 1024; /* a câmera em y = -1024 (1 m acima do chão) */
    const RoomDefinition *room = s_room;
    uint8_t kind0 = s_kind;
    uint32_t count0 = s_count;
    int16_t wx0 = s_wind_x, wz0 = s_wind_z;

    Weather_Set(WEATHER_RAIN, WEATHER_MAX, 64, 0); /* 4 unidades por quadro em X */
    int32_t x0 = s_p[0].x;
    step(60);
    int vento = s_p[0].x - x0 == 60 * 64;
    uint32_t off = 0;
    ClearOTagR(ot, ot_len);
    uint32_t antes = Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
    view.t[0] = -102400; /* a câmera 100 m para +X */
    off = 0;
    ClearOTagR(ot, ot_len);
    uint32_t depois = Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
    view.t[0] = 0;
    int caixa = antes > 10 && depois * 10 >= antes * 7 && depois * 10 <= antes * 13;
    for (int k = 0; k < 30 && s_splashes == 0; k++) {
        off = 0;
        ClearOTagR(ot, ot_len);
        Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
    }
    uint32_t respingos = s_splashes; /* guardado: o Weather_Set do custo zera o contador */
    int respingo = respingos > 0;

    static const char *const nomes[3] = { "chuva", "neve", "folhas" };
    uint16_t cpu[3], gpu[3];
    uint32_t n[3];
    /* a GPU só para andar a OT vazia (o teste usa uma OT própria; no jogo, a da cena já é andada): sai da conta */
    ClearOTagR(ot, ot_len);
    DrawSync(0);
    VSync(0);
    uint16_t base_mark = Profiler_Mark();
    DrawOTag(ot + (ot_len - 1));
    DrawSync(0);
    uint16_t base = Profiler_GetRasterScanlines(base_mark);
    for (int k = 0; k < 3; k++) {
        Weather_Set((uint8_t)(WEATHER_RAIN + k), WEATHER_MAX, 0, 0);
        step(90); /* espalhadas, a chuva já com respingos */
        off = 0;
        ClearOTagR(ot, ot_len);
        VSync(0);
        uint16_t mark = Profiler_Mark();
        n[k] = Weather_Draw(&view, ot, ot_len, pool, &off, pool_size, 1);
        cpu[k] = Profiler_GetRasterScanlines(mark);
        uint16_t gmark = Profiler_Mark();
        DrawOTag(ot + (ot_len - 1));
        DrawSync(0);
        uint16_t g = Profiler_GetRasterScanlines(gmark);
        gpu[k] = (uint16_t)(g > base ? g - base : 0);
    }
    int custo = cpu[0] + gpu[0] <= 40 && cpu[1] + gpu[1] <= 40 && cpu[2] + gpu[2] <= 40;
    int ok = vento && caixa && respingo && custo;
    printf(ok ? "PS1ENGINE:WEATHERTEST OK vento %d, caixa %u -> %u na tela depois de 100 m, %u respingos; pool de %u (a OT vazia %u linhas, descontada):"
              : "PS1ENGINE:WEATHERTEST FAIL vento %d, caixa %u -> %u na tela depois de 100 m, %u respingos; pool de %u (a OT vazia %u linhas, descontada):",
           vento, (unsigned)antes, (unsigned)depois, (unsigned)respingos, (unsigned)WEATHER_MAX, (unsigned)base);
    for (int k = 0; k < 3; k++)
        printf(" %s %u desenhadas, CPU %u + GPU %u linhas;", nomes[k], (unsigned)n[k], (unsigned)cpu[k], (unsigned)gpu[k]);
    printf("\n");
    /* volta o clima de antes */
    s_room = room;
    Weather_Set(kind0, count0, wx0, wz0);
}
