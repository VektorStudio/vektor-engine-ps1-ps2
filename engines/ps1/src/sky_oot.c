/**
 * ==============================================================================
 * PS1 ENGINE - CÉU ESTILO OCARINA OF TIME & CICLO DIA/NOITE (IMPLEMENTAÇÃO)
 * ==============================================================================
 * Incluído por room_render.c para compatibilidade total com Makefiles e Vektor Lite.
 * Zero Float, Zero Malloc, aritmética inteira compatível com MIPS R3000A.
 * ==============================================================================
 */

#include "sky_oot.h"
#include "atmosphere.h"
#include "weather.h"
#include "ps1_libgte.h"
#include <psxgpu.h>
#include <stdio.h>
#include <string.h>

#define SKY_OOT_CLOUD_VRAM_X 960
#define SKY_OOT_CLOUD_VRAM_Y 0
#define SKY_OOT_CLUT_VRAM_X  0
#define SKY_OOT_CLUT_VRAM_Y  495

static uint32_t s_oot_time_fp;    /* (hora 0..65535) << 8 para avanço suave sem perda */
static uint32_t s_oot_yaw_fp;     /* (yaw 0..4095) << 8: 1 volta em ~314 s @ 1.0x */
static const RoomDefinition *s_oot_room;
static int s_oot_cloud_ready;

static uint32_t s_oot_cloud_clut[8] __attribute__((aligned(4)));
static uint32_t s_oot_cloud_pix[64 * 8] __attribute__((aligned(4)));

typedef struct {
    uint8_t zenith[3];
    uint8_t mid[3];
    uint8_t horizon[3];
    uint8_t cloud[3];
    uint8_t sun_col[3];
    uint8_t amb_col[3];
    uint8_t star_alpha;
} SkyOotPeriod;

static const SkyOotPeriod s_oot_periods[4] = {
    /* 0 = Daytime */
    { { 38, 86, 212 }, { 126, 178, 250 }, { 205, 226, 250 }, { 255, 255, 255 }, { 255, 252, 232 }, { 128, 128, 134 }, 0 },
    /* 1 = Sunset */
    { { 78, 52, 118 }, { 232, 118, 54 },  { 248, 168, 92 },  { 244, 172, 132 }, { 255, 138, 52 },  { 112, 82, 74 },   38 },
    /* 2 = Night */
    { { 6, 12, 44 },   { 14, 34, 98 },    { 22, 46, 112 },   { 96, 114, 168 },  { 208, 218, 240 }, { 48, 58, 94 },    255 },
    /* 3 = Sunrise */
    { { 88, 82, 128 }, { 194, 152, 168 }, { 228, 198, 206 }, { 236, 212, 218 }, { 255, 216, 180 }, { 104, 96, 114 },  26 },
};

static uint8_t oot_lerp_u8(uint8_t a, uint8_t b, int32_t k256) {
    int32_t v = (int32_t)a + ((((int32_t)b - (int32_t)a) * k256) >> 8);
    return (uint8_t)(v < 0 ? 0 : (v > 255 ? 255 : v));
}

static void oot_mix3(uint8_t dst[3], const uint8_t a[3], const uint8_t b[3], int32_t k256) {
    dst[0] = oot_lerp_u8(a[0], b[0], k256);
    dst[1] = oot_lerp_u8(a[1], b[1], k256);
    dst[2] = oot_lerp_u8(a[2], b[2], k256);
}

static uint32_t oot_hash2(uint32_t x, uint32_t y) {
    uint32_t h = (x & 63u) * 374761393u + (y & 63u) * 668265263u;
    h = (h ^ (h >> 13)) * 1274126177u;
    return h ^ (h >> 16);
}

static uint32_t oot_cloud_noise(int x, int y, int step) {
    int x0 = (x & 63) & ~(step - 1);
    int y0 = (y & 63) & ~(step - 1);
    int x1 = (x0 + step) & 63;
    int y1 = (y0 + step) & 63;
    uint32_t fx = (uint32_t)(x - x0) * 256u / (uint32_t)step;
    uint32_t fy = (uint32_t)(y - y0) * 256u / (uint32_t)step;
    uint32_t v00 = oot_hash2((uint32_t)x0, (uint32_t)y0) & 255u;
    uint32_t v10 = oot_hash2((uint32_t)x1, (uint32_t)y0) & 255u;
    uint32_t v01 = oot_hash2((uint32_t)x0, (uint32_t)y1) & 255u;
    uint32_t v11 = oot_hash2((uint32_t)x1, (uint32_t)y1) & 255u;
    uint32_t top = v00 + (((v10 - v00) * fx) >> 8);
    uint32_t bot = v01 + (((v11 - v01) * fx) >> 8);
    return top + (((bot - top) * fy) >> 8);
}

static void oot_ensure_cloud_vram(void) {
    if (s_oot_cloud_ready) return;
    s_oot_cloud_ready = 1;

    uint16_t *clut16 = (uint16_t *)s_oot_cloud_clut;
    clut16[0] = 0x0000u; /* índice 0 = transparente */
    for (int i = 1; i < 16; i++) {
        uint16_t c5 = (uint16_t)(12 + (i * 19) / 15);
        if (c5 > 31u) c5 = 31u;
        clut16[i] = (uint16_t)(0x8000u | (c5 << 10) | (c5 << 5) | c5);
    }

    uint8_t *nib = (uint8_t *)s_oot_cloud_pix;
    for (int y = 0; y < 64; y++) {
        for (int x = 0; x < 64; x += 2) {
            uint8_t row[2];
            for (int k = 0; k < 2; k++) {
                uint32_t n = (oot_cloud_noise(x + k, y, 16) * 5u +
                              oot_cloud_noise(x + k, y, 8) * 3u +
                              oot_cloud_noise(x + k, y, 4) * 2u) / 10u;
                int32_t v = (int32_t)n - 122;
                int32_t idx = v <= 0 ? 0 : (v * 15 / 115 + 1);
                if (idx > 15) idx = 15;
                row[k] = (uint8_t)idx;
            }
            nib[y * 32 + (x >> 1)] = (uint8_t)((row[0] & 0x0Fu) | ((row[1] & 0x0Fu) << 4));
        }
    }

#ifdef __mips__
    RECT cr = { SKY_OOT_CLUT_VRAM_X, SKY_OOT_CLUT_VRAM_Y, 16, 1 };
    RECT pr = { SKY_OOT_CLOUD_VRAM_X, SKY_OOT_CLOUD_VRAM_Y, 16, 64 };
    LoadImage(&cr, s_oot_cloud_clut);
    LoadImage(&pr, s_oot_cloud_pix);
    DrawSync(0);
#endif
}

void SkyOot_SetTime(uint16_t time_u16) {
    s_oot_time_fp = ((uint32_t)time_u16) << 8;
}

uint16_t SkyOot_CurrentTime(void) {
    return (uint16_t)((s_oot_time_fp >> 8) & 0xFFFFu);
}

void SkyOot_SampleTime(uint16_t time_u16, SkyOotSample *out) {
    if (!out) return;
    /* Converte u16 (0..65536 = 0h..24h) para unidades de 1/256 de hora (0..6144 = 24h * 256) */
    uint32_t h256 = ((uint32_t)time_u16 * 6144u) >> 16;
    const SkyOotPeriod *pa = &s_oot_periods[0];
    const SkyOotPeriod *pb = &s_oot_periods[0];
    int32_t t256 = 0;

    if (h256 >= 2048u && h256 < 3968u) {          /* 08:00..15:30 Dia */
        pa = pb = &s_oot_periods[0];
        t256 = 0;
    } else if (h256 >= 3968u && h256 < 4480u) {   /* 15:30..17:30 Entardecer */
        pa = &s_oot_periods[0];
        pb = &s_oot_periods[1];
        t256 = (int32_t)((h256 - 3968u) * 256u / 512u);
    } else if (h256 >= 4480u && h256 < 4672u) {   /* 17:30..18:15 Por do sol */
        pa = pb = &s_oot_periods[1];
        t256 = 0;
    } else if (h256 >= 4672u && h256 < 4992u) {   /* 18:15..19:30 Anoitecer */
        pa = &s_oot_periods[1];
        pb = &s_oot_periods[2];
        t256 = (int32_t)((h256 - 4672u) * 256u / 320u);
    } else if (h256 >= 4992u || h256 < 1024u) {   /* 19:30..04:00 Noite */
        pa = pb = &s_oot_periods[2];
        t256 = 0;
    } else if (h256 >= 1024u && h256 < 1408u) {   /* 04:00..05:30 Madrugada */
        pa = &s_oot_periods[2];
        pb = &s_oot_periods[3];
        t256 = (int32_t)((h256 - 1024u) * 256u / 384u);
    } else if (h256 >= 1408u && h256 < 1600u) {   /* 05:30..06:15 Amanhecer */
        pa = pb = &s_oot_periods[3];
        t256 = 0;
    } else {                                      /* 06:15..08:00 Manha */
        pa = &s_oot_periods[3];
        pb = &s_oot_periods[0];
        t256 = (int32_t)((h256 - 1600u) * 256u / 448u);
    }

    oot_mix3(out->zenith,  pa->zenith,  pb->zenith,  t256);
    oot_mix3(out->mid,     pa->mid,     pb->mid,     t256);
    oot_mix3(out->horizon, pa->horizon, pb->horizon, t256);
    oot_mix3(out->cloud,   pa->cloud,   pb->cloud,   t256);
    oot_mix3(out->sun_col, pa->sun_col, pb->sun_col, t256);
    oot_mix3(out->amb_col, pa->amb_col, pb->amb_col, t256);
    out->star_alpha = oot_lerp_u8(pa->star_alpha, pb->star_alpha, t256);

    int32_t eb = 0;
    if (h256 >= 3968u && h256 <= 4608u) {
        eb = (int32_t)((h256 - 3968u) * 255u / 640u);
    } else if (h256 > 4608u && h256 < 5120u) {
        eb = 255;
    } else if (h256 >= 1280u && h256 < 2048u) {
        eb = (int32_t)((2048u - h256) * 255u / 768u);
    }
    out->evening_blend = (uint8_t)(eb < 0 ? 0 : (eb > 255 ? 255 : eb));

    /* Arco solar (4096 = volta completa: 6h = 0, 12h = 1024, 18h = 2048) */
    int32_t phase = (((int32_t)h256 - 1536) * 2048) / 3072;
    int32_t ss = isin(phase);
    int32_t sc = icos(phase);
    /* Normaliza mantendo ~36% no Z para um arco diagonal elegante */
    out->sun_dir.vx = (int16_t)((sc * 3768) >> 12);
    out->sun_dir.vy = (int16_t)-((ss * 3800) >> 12); /* Y para baixo: acima = negativo */
    out->sun_dir.vz = -1474;

    out->moon_dir.vx = (int16_t)-out->sun_dir.vx;
    out->moon_dir.vy = (int16_t)-out->sun_dir.vy;
    out->moon_dir.vz = (int16_t)-out->sun_dir.vz;

    int32_t sun_up = (-out->sun_dir.vy) + 512;
    out->sun_alpha = (uint8_t)(sun_up <= 0 ? 0 : (sun_up >= 1024 ? 255 : (sun_up * 255) / 1024));
    int32_t moon_up = (-out->moon_dir.vy) + 512;
    out->moon_alpha = (uint8_t)(moon_up <= 0 ? 0 : (moon_up >= 1024 ? 255 : (moon_up * 255) / 1024));

    out->light_dir = out->sun_alpha >= 64 ? out->sun_dir : out->moon_dir;
}

static void oot_apply_sync(const RoomDefinition *room, const SkyOotSample *s) {
    if (!room || !(room->sky_oot_flags & SKY_OOT_SYNCLIGHT)) {
        RoomRender_SetDynamicLight(NULL);
        return;
    }
    Atmosphere_SetDynamicClearColor(s->horizon[0], s->horizon[1], s->horizon[2]);
    RoomLight dl = room->light;
    dl.dir[0] = s->light_dir.vx;
    dl.dir[1] = s->light_dir.vy;
    dl.dir[2] = s->light_dir.vz;
    for (int k = 0; k < 3; k++) {
        dl.ambient[k] = (uint16_t)((uint32_t)s->amb_col[k] * 16u);
        dl.color[k]   = (uint16_t)((uint32_t)s->sun_col[k] * 16u);
    }
    RoomRender_SetDynamicLight(&dl);
}

void SkyOot_EnterRoom(const RoomDefinition *room) {
    uint8_t prev_flags = s_oot_room ? s_oot_room->sky_oot_flags : 0u;
    s_oot_room = room;
    if (!room || room->sky_oot_flags == 0u) {
        RoomRender_SetDynamicLight(NULL);
        return;
    }
    if (room->sky_oot_flags & SKY_OOT_CLOUDS) {
        oot_ensure_cloud_vram();
    }
    /* Se mudou de interior/sem-ciclo ou se a hora e fixa nesta sala, posiciona o relogio inicial */
    if (!(prev_flags & SKY_OOT_CYCLE) || !(room->sky_oot_flags & SKY_OOT_CYCLE) || room->sky_oot_day_secs == 0u) {
        s_oot_time_fp = ((uint32_t)room->sky_oot_start_time) << 8;
    }
    SkyOotSample s;
    SkyOot_SampleTime(SkyOot_CurrentTime(), &s);
    oot_apply_sync(room, &s);
}

void SkyOot_Tick(const RoomDefinition *room, uint32_t vblanks) {
    if (!room || room->sky_oot_flags == 0u) return;
    if (vblanks == 0u) return;
    if (vblanks > 8u) vblanks = 8u;

    /* 1 volta (4096<<8 = 1048576) em 314 s * 60Hz (18840 vblanks) => ~55.6 * speed_q4 / 16 */
    if (room->sky_oot_flags & SKY_OOT_CLOUDS) {
        uint32_t spd = room->sky_oot_cloud_speed ? room->sky_oot_cloud_speed : 16u;
        uint32_t step_yaw = (56u * spd * vblanks) >> 4;
        s_oot_yaw_fp = (s_oot_yaw_fp + step_yaw) & ((4096u << 8) - 1u);
    }

    if ((room->sky_oot_flags & SKY_OOT_CYCLE) && room->sky_oot_day_secs > 0u) {
        /* 24h (65536<<8 = 16777216) / (day_secs * 60) */
        uint32_t denom = (uint32_t)room->sky_oot_day_secs * 60u;
        uint32_t inc = (16777216u * vblanks + denom / 2u) / denom;
        if (inc == 0u) inc = 1u;
        s_oot_time_fp = (s_oot_time_fp + inc) & ((65536u << 8) - 1u);
    }

    if (room->sky_oot_flags & SKY_OOT_SYNCLIGHT) {
        SkyOotSample s;
        SkyOot_SampleTime(SkyOot_CurrentTime(), &s);
        oot_apply_sync(room, &s);
    }
}

static int oot_project_dir(const MATRIX *v, int32_t h, int32_t dx, int32_t dy, int32_t dz,
                           int32_t *ox, int32_t *oy, int32_t *oz) {
    int32_t cx = (v->m[0][0] * dx + v->m[0][1] * dy + v->m[0][2] * dz) >> 12;
    int32_t cy = (v->m[1][0] * dx + v->m[1][1] * dy + v->m[1][2] * dz) >> 12;
    int32_t cz = (v->m[2][0] * dx + v->m[2][1] * dy + v->m[2][2] * dz) >> 12;
    if (oz) *oz = cz;
    if (cz < 128) return 0;
    *ox = RR_SCREEN_W / 2 + h * cx / cz;
    *oy = RR_SCREEN_H / 2 + h * cy / cz;
    return 1;
}

static int16_t oot_clamp_x(int32_t x) { return (int16_t)(x < -256 ? -256 : (x > 576 ? 576 : x)); }
static int16_t oot_clamp_y(int32_t y) { return (int16_t)(y < -180 ? -180 : (y > 420 ? 420 : y)); }

static void oot_emit_orb_quad(uint32_t *fundo, uint8_t *pool, uint32_t *off, uint32_t pool_size,
                              int32_t cx, int32_t cy, int32_t r,
                              uint8_t cr, uint8_t cg, uint8_t cb, uint32_t *drawn) {
    if (*off + sizeof(POLY_G4) + sizeof(DR_TPAGE) > pool_size) return;
    if (cx + r < 0 || cx - r >= RR_SCREEN_W || cy + r < 0 || cy - r >= RR_SCREEN_H) return;
    POLY_G4 *q = (POLY_G4 *)(pool + *off);
    setPolyG4(q);
    setSemiTrans(q, 1);
    setXY4(q,
           (int16_t)cx, (int16_t)(cy - r),
           (int16_t)(cx + r), (int16_t)cy,
           (int16_t)(cx - r), (int16_t)cy,
           (int16_t)cx, (int16_t)(cy + r));
    setRGB0(q, cr, cg, cb);
    setRGB1(q, cr >> 1, cg >> 1, cb >> 1);
    setRGB2(q, cr >> 1, cg >> 1, cb >> 1);
    setRGB3(q, cr >> 2, cg >> 2, cb >> 2);
    addPrim(fundo, q);
    *off += sizeof(POLY_G4);

    DR_TPAGE *tp = (DR_TPAGE *)(pool + *off);
    setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
    addPrim(fundo, tp);
    *off += sizeof(DR_TPAGE);
    if (drawn) (*drawn)++;
}

uint32_t SkyOot_Draw(const RoomDefinition *r, const MATRIX *v, uint32_t *ot, uint32_t ot_len,
                     uint8_t *pool, uint32_t *off, uint32_t pool_size) {
    s_sky_stars_drawn = 0;
    s_sky_drawn = 0;
    if (!r || !v || !ot || ot_len == 0u || !pool || !off) return 0;
    if (r != s_sky_room) sky_prepare(r);
    s_sky_tick++;

    int32_t fx = v->m[2][0], fz = v->m[2][2];
    int32_t yc = (v->m[1][0] * fx + v->m[1][2] * fz) >> 12;
    int32_t zc = (v->m[2][0] * fx + v->m[2][2] * fz) >> 12;
    int32_t h = Atmosphere_CurrentH();
    int32_t hy = zc > 64 ? RR_SCREEN_H / 2 + h * yc / zc : RR_SCREEN_H;
    if (hy > RR_SCREEN_H + 80) hy = RR_SCREEN_H + 80;
    s_sky_horizon = hy;

    SkyOotSample s;
    SkyOot_SampleTime(SkyOot_CurrentTime(), &s);

    /* Relampago clareia o ceu inteiro igual no sky_draw classico */
    int32_t glow = (int32_t)Weather_BoltGlow();
    if (glow) {
        static const uint8_t claro[3] = { 220, 225, 255 };
        oot_mix3(s.zenith,  s.zenith,  claro, glow * 2 / 3);
        oot_mix3(s.mid,     s.mid,     claro, glow * 2 / 3);
        oot_mix3(s.horizon, s.horizon, claro, glow / 2);
        oot_mix3(s.cloud,   s.cloud,   claro, glow * 2 / 3);
    }

    uint32_t *fundo = ot + ot_len - 1u;

    /* 1. PRIMEIRO na OT invertida (desenhado POR ULTIMO = POR CIMA): Sol (blend Dia->Entardecer + lens flare) & Lua */
    if (r->sky_oot_flags & SKY_OOT_SUNMOON) {
        int32_t sx, sy;
        if (s.sun_alpha > 8 && oot_project_dir(v, h, s.sun_dir.vx, s.sun_dir.vy, s.sun_dir.vz, &sx, &sy, NULL)) {
            uint8_t sr = (uint8_t)(((uint32_t)s.sun_col[0] * s.sun_alpha) >> 8);
            uint8_t sg = (uint8_t)(((uint32_t)s.sun_col[1] * s.sun_alpha) >> 8);
            uint8_t sb = (uint8_t)(((uint32_t)s.sun_col[2] * s.sun_alpha) >> 8);
            int32_t rad = 16 + ((s.evening_blend * 8) >> 8);
            /* Lens flare (3 aneis suaves ao longo do eixo centro-da-tela <-> Sol) */
            for (int f = 1; f <= 3; f++) {
                int32_t lx = sx + (RR_SCREEN_W / 2 - sx) * f / 3;
                int32_t ly = sy + (RR_SCREEN_H / 2 - sy) * f / 3;
                oot_emit_orb_quad(fundo, pool, off, pool_size, lx, ly, 5 + f * 3,
                                  (uint8_t)(sr >> (f + 1)), (uint8_t)(sg >> (f + 1)), (uint8_t)(sb >> f), &s_sky_drawn);
            }
            /* Halo externo + disco central (6+ triangulos equivalentes por 2 losangos sobrepostos) */
            oot_emit_orb_quad(fundo, pool, off, pool_size, sx, sy, rad + 8, sr >> 1, sg >> 1, sb >> 1, &s_sky_drawn);
            oot_emit_orb_quad(fundo, pool, off, pool_size, sx, sy, rad, sr, sg, sb, &s_sky_drawn);
        }

        if (s.moon_alpha > 8 && oot_project_dir(v, h, s.moon_dir.vx, s.moon_dir.vy, s.moon_dir.vz, &sx, &sy, NULL)) {
            uint8_t mr = (uint8_t)((226u * s.moon_alpha) >> 8);
            uint8_t mg = (uint8_t)((232u * s.moon_alpha) >> 8);
            uint8_t mb = (uint8_t)((246u * s.moon_alpha) >> 8);
            if (*off + sizeof(POLY_G4) <= pool_size) {
                POLY_G4 *mq = (POLY_G4 *)(pool + *off);
                setPolyG4(mq);
                setXY4(mq, (int16_t)(sx - 10), (int16_t)(sy - 10), (int16_t)(sx + 10), (int16_t)(sy - 10),
                       (int16_t)(sx - 10), (int16_t)(sy + 10), (int16_t)(sx + 10), (int16_t)(sy + 10));
                setRGB0(mq, mr, mg, mb);
                setRGB1(mq, mr, mg, mb);
                setRGB2(mq, (uint8_t)(mr * 3 / 4), (uint8_t)(mg * 3 / 4), (uint8_t)(mb * 4 / 5));
                setRGB3(mq, (uint8_t)(mr * 3 / 4), (uint8_t)(mg * 3 / 4), (uint8_t)(mb * 4 / 5));
                addPrim(fundo, mq);
                *off += sizeof(POLY_G4);
                s_sky_drawn++;
            }
        }
    }

    /* 2. SEGUNDO: Nuvens rotativas nas 4+4 faces ao redor + topo com o texto procedural de nuvens */
    if (r->sky_oot_flags & SKY_OOT_CLOUDS) {
        oot_ensure_cloud_vram();
        uint32_t yaw = (s_oot_yaw_fp >> 8) & 4095u;
        uint8_t cr = (uint8_t)((uint32_t)s.cloud[0] >> 1);
        uint8_t cg = (uint8_t)((uint32_t)s.cloud[1] >> 1);
        uint8_t cb = (uint8_t)((uint32_t)s.cloud[2] >> 1);
        /* 8 fatias em torno do horizonte (4 lados divididos ao meio para nao cortar no plano Z=0) */
        for (int seg = 0; seg < 8; seg++) {
            int32_t a0 = ((seg * 512) + (int32_t)yaw) & 4095;
            int32_t a1 = (((seg + 1) * 512) + (int32_t)yaw) & 4095;
            int32_t dx0 = isin(a0), dz0 = icos(a0);
            int32_t dx1 = isin(a1), dz1 = icos(a1);
            int32_t tx0, ty0, tz0, tx1, ty1, tz1;
            int32_t mx0, my0, mz0, mx1, my1, mz1;
            if (!oot_project_dir(v, h, dx0, -2400, dz0, &tx0, &ty0, &tz0)) continue;
            if (!oot_project_dir(v, h, dx1, -2400, dz1, &tx1, &ty1, &tz1)) continue;
            if (!oot_project_dir(v, h, dx0, -160,  dz0, &mx0, &my0, &mz0)) continue;
            if (!oot_project_dir(v, h, dx1, -160,  dz1, &mx1, &my1, &mz1)) continue;
            if (*off + sizeof(POLY_GT4) > pool_size) break;
            uint8_t u0 = (uint8_t)((seg * 8) & 63);
            uint8_t u1 = (uint8_t)(((seg * 8) + 8) & 63);
            if (u1 <= u0) u1 = 63;
            POLY_GT4 *cq = (POLY_GT4 *)(pool + *off);
            setPolyGT4(cq);
            setSemiTrans(cq, 1);
            setXY4(cq, oot_clamp_x(tx0), oot_clamp_y(ty0), oot_clamp_x(tx1), oot_clamp_y(ty1),
                   oot_clamp_x(mx0), oot_clamp_y(my0), oot_clamp_x(mx1), oot_clamp_y(my1));
            setUV4(cq, u0, 0, u1, 0, u0, 63, u1, 63);
            setTPage(cq, 0, 1, SKY_OOT_CLOUD_VRAM_X, SKY_OOT_CLOUD_VRAM_Y);
            setClut(cq, SKY_OOT_CLUT_VRAM_X, SKY_OOT_CLUT_VRAM_Y);
            setRGB0(cq, cr, cg, cb);
            setRGB1(cq, cr, cg, cb);
            setRGB2(cq, (uint8_t)(cr * 2 / 3), (uint8_t)(cg * 2 / 3), (uint8_t)(cb * 2 / 3));
            setRGB3(cq, (uint8_t)(cr * 2 / 3), (uint8_t)(cg * 2 / 3), (uint8_t)(cb * 2 / 3));
            addPrim(fundo, cq);
            *off += sizeof(POLY_GT4);
            s_sky_drawn++;
        }
    }

    /* 3. TERCEIRO: Estrelas noturnas moduladas pelo alpha do ciclo (chuvoso = oculto) */
    if (s.star_alpha > 12 && r->weather_kind == 0 && Weather_Kind() == 0) {
        int32_t ylim = hy < RR_SCREEN_H ? hy : RR_SCREEN_H;
        for (uint32_t i = 0; i < s_sky_n; i++) {
            const SVECTOR *d = &s_sky_dir[i];
            int32_t sx, sy;
            if (!oot_project_dir(v, h, d->vx, d->vy, d->vz, &sx, &sy, NULL)) continue;
            if (sx < 0 || sx >= RR_SCREEN_W || sy < 0 || sy >= ylim - 2) continue;
            if (*off + sizeof(TILE) > pool_size) break;
            uint32_t t = (s_sky_tick * (2u + (i & 3u)) + s_sky_fase[i]) & 63u;
            int32_t onda = (int32_t)(t < 32u ? t : 63u - t);
            int32_t b = (s_sky_base[i] * (96 + onda)) >> 7;
            b = (b * s.star_alpha) >> 8;
            if (ylim > SKY_FADE_PX && sy > ylim - SKY_FADE_PX) b = b * (ylim - sy) / SKY_FADE_PX;
            if (b < 8) continue;
            uint8_t scr = (uint8_t)b, scg = (uint8_t)b, scb = (uint8_t)b;
            if (s_sky_tom[i] == 0) { scr = (uint8_t)(b * 3 / 4); scg = (uint8_t)(b * 7 / 8); }
            else if (s_sky_tom[i] == 1) { scb = (uint8_t)(b * 3 / 4); scg = (uint8_t)(b * 7 / 8); }
            TILE *tl = (TILE *)(pool + *off);
            setTile(tl);
            setXY0(tl, (int16_t)sx, (int16_t)sy);
            setWH(tl, 1, 1);
            setRGB0(tl, scr, scg, scb);
            addPrim(fundo, tl);
            *off += sizeof(TILE);
            s_sky_stars_drawn++;
        }
    }

    /* 4. QUARTO (desenhado PRIMEIRO = ATRAS DE TUDO): Degradê do alto -> meio -> horizonte + faixa espelhada abaixo do horizonte */
    if (hy < RR_SCREEN_H && *off + sizeof(POLY_G4) <= pool_size) {
        /* Espelhado abaixo do horizonte (como no skybox do OoT) */
        int32_t y_bot = hy + 44;
        if (y_bot > RR_SCREEN_H) y_bot = RR_SCREEN_H;
        if (y_bot > hy) {
            int32_t yh = hy < 0 ? 0 : hy;
            POLY_G4 *mr = (POLY_G4 *)(pool + *off);
            setPolyG4(mr);
            setXY4(mr, 0, (int16_t)yh, RR_SCREEN_W, (int16_t)yh, 0, (int16_t)y_bot, RR_SCREEN_W, (int16_t)y_bot);
            setRGB0(mr, s.horizon[0], s.horizon[1], s.horizon[2]);
            setRGB1(mr, s.horizon[0], s.horizon[1], s.horizon[2]);
            setRGB2(mr, s.mid[0], s.mid[1], s.mid[2]);
            setRGB3(mr, s.mid[0], s.mid[1], s.mid[2]);
            addPrim(fundo, mr);
            *off += sizeof(POLY_G4);
            s_sky_drawn++;
        }
    }

    if (hy > 0) {
        int32_t ym = hy * 2 / 5, yb = hy < RR_SCREEN_H ? hy : RR_SCREEN_H;
        const uint8_t *cols[3] = { s.zenith, s.mid, s.horizon };
        for (int f = 1; f >= 0; f--) {
            int32_t y0 = f ? ym : 0, y1 = f ? yb : ym;
            if (y1 <= y0 || y0 >= RR_SCREEN_H) continue;
            if (*off + sizeof(POLY_G4) > pool_size) break;
            const uint8_t *a = cols[f], *b = cols[f + 1];
            uint8_t e[3];
            for (int k = 0; k < 3; k++) {
                e[k] = f && hy > yb ? oot_lerp_u8(a[k], b[k], (yb - ym) * 256 / (hy - ym)) : b[k];
            }
            POLY_G4 *q = (POLY_G4 *)(pool + *off);
            setPolyG4(q);
            setXY4(q, 0, (int16_t)y0, RR_SCREEN_W, (int16_t)y0, 0, (int16_t)y1, RR_SCREEN_W, (int16_t)y1);
            setRGB0(q, a[0], a[1], a[2]);
            setRGB1(q, a[0], a[1], a[2]);
            setRGB2(q, e[0], e[1], e[2]);
            setRGB3(q, e[0], e[1], e[2]);
            addPrim(fundo, q);
            *off += sizeof(POLY_G4);
            s_sky_drawn++;
        }
    }

    return s_sky_drawn + s_sky_stars_drawn;
}

int SkyOot_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg) {
    SkyOotSample day, eve, night;
    SkyOot_SampleTime(32768u, &day);   /* 12:00 dia */
    SkyOot_SampleTime(49152u, &eve);   /* 18:00 pôr do sol */
    SkyOot_SampleTime(0u, &night);     /* 00:00 noite */

    RoomDefinition r;
    memset(&r, 0, sizeof(r));
    r.sky_oot_flags = SKY_OOT_CYCLE | SKY_OOT_CLOUDS | SKY_OOT_SUNMOON | SKY_OOT_SYNCLIGHT;
    r.sky_oot_cloud_speed = 16u;
    r.sky_oot_start_time = 32768u;
    r.sky_oot_day_secs = 240u;

    SkyOot_SetTime(32768u);
    MATRIX v;
    memset(&v, 0, sizeof(v));
    v.m[0][0] = 4096;
    v.m[1][1] = 4096;
    v.m[2][2] = 4096;

    ClearOTagR(ot, (int)ot_len);
    uint32_t off = 0u;
    uint32_t prims = SkyOot_Draw(&r, &v, ot, ot_len, pool, &off, pool_size);

    int diff_ok = (day.zenith[2] > night.zenith[2]) && (eve.horizon[0] >= day.horizon[0]);
    int ok = diff_ok && (night.star_alpha > 128u) && (prims >= 5u) && (off > 0u);
    if (msg) {
        snprintf(msg, 120, "prims=%u dayZ=(%u,%u,%u) nightStars=%u", (unsigned)prims,
                 (unsigned)day.zenith[0], (unsigned)day.zenith[1], (unsigned)day.zenith[2], (unsigned)night.star_alpha);
    }
    return ok;
}
