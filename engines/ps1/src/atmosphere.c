/**
 * ==============================================================================
 * PS1 ENGINE - ATMOSFERA (NEBLINA DA GTE, COR DE FUNDO E FOV)
 * ==============================================================================
 * Ver include/atmosphere.h para as fontes das fórmulas. Tudo é feito pela GTE de verdade: este módulo só
 * calcula e grava os registradores; o fator de neblina por vértice sai do RTPS/RTPT e a mistura de cor do DPCS.
 * ==============================================================================
 */

#include "atmosphere.h"
#include <psxgte.h>
#include <inline_c.h>

/* Presets artísticos dos prompts (versão mais recente de cada um; ver docs/ANALISE_PROMPTS.md).
 * near/far em metros * ATMO_UNITS_PER_METER. CLEAR mantém o fundo original do jogo (20, 24, 30). */
const AtmosphereConfig g_AtmospherePresets[ATMOSPHERE_COUNT] = {
    [ATMOSPHERE_CLEAR]              = { 0, 0, 0, 20, 24, 30 },
    [ATMOSPHERE_SILENT_HILL_FOG]    = { 4 * ATMO_UNITS_PER_METER, 14 * ATMO_UNITS_PER_METER, 42, 170, 175, 185 },
    [ATMOSPHERE_RESIDENT_EVIL_DARK] = { 2 * ATMO_UNITS_PER_METER, 18 * ATMO_UNITS_PER_METER, 0, 8, 8, 12 },
    [ATMOSPHERE_MGS_INDOOR]         = { 8 * ATMO_UNITS_PER_METER, 26 * ATMO_UNITS_PER_METER, 0, 25, 30, 35 },
};

static AtmospherePreset s_current = ATMOSPHERE_CLEAR;
static int32_t s_current_h = ATMO_DEFAULT_H; /* H do preset atual (o recorte pela câmera usa) */
static int32_t s_fog_far;                   /* onde a neblina atual fecha (0 = sem neblina) */
static int32_t s_fog_near;                  /* F63: onde ela começa (a troca do H refaz a conta) */
static int32_t s_preset_h = ATMO_DEFAULT_H; /* F63: o H do preset (a câmera de TV volta para ele) */
static uint8_t s_clear[3] = { 20, 24, 30 }; /* a cor da neblina e do fundo em uso (a do preset ou a livre da sala) */

/*
 * P21 (13/11/2026), a dedução: a GTE dá a força da neblina por IR0 = DQB + DQA·(H/SZ) (o depth cue, psx-spx "GTE
 * Registers"), linear em H/SZ, não em SZ. Com a = near_z e b = far_z, queremos IR0 = 0 em SZ = a e IR0 = 1 em SZ = b:
 *   0 = DQB + DQA·H/a  e  1 = DQB + DQA·H/b   =>   DQA = -a·b / (H·(b - a))   e   DQB = b / (b - a),
 * com DQA em 8.8 (o "<< 8", daí o 256) e DQB em 8.24 (o "<< 24"): a mesma conta do SetFogNearFar da Sony. A fórmula
 * curta da diretiva, DQA = -(4096·256)/range, ignora o near e o H: só bate quando a·b/H = 4096 (um near, um far e um FOV
 * específicos); com outro FOV ou outro near, a neblina começaria e fecharia fora do lugar. Por isso fica esta (análise
 * Reversa, ADR-005 "neblina pela fórmula do SetFogNearFar").
 */
bool Atmosphere_ComputeFog(int32_t near_z, int32_t far_z, int32_t h, int16_t *out_dqa, int32_t *out_dqb) {
    /* faixa do SetFogNearFar da Sony */
    if (near_z <= 0 || far_z >= 65536 || far_z - near_z < 100 || h <= 0) return false;
    int64_t span = (int64_t)(far_z - near_z);
    /* DQA = (K/h) << 8 com K = -a*b/(b-a): conta inteira em 64 bits, divisão só no fim */
    int64_t dqa = -((int64_t)near_z * far_z * 256) / (span * h);
    if (dqa < -32768) dqa = -32768;
    /* DQB = b/(b-a) com 24 bits de fração (c<<12, c = (b<<12)/(b-a)) */
    int64_t dqb = ((int64_t)far_z << 24) / span;
    if (out_dqa) *out_dqa = (int16_t)dqa;
    if (out_dqb) *out_dqb = (int32_t)dqb;
    return true;
}

uint16_t Atmosphere_HFromFov(int fov_deg) {
    if (fov_deg < 10 || fov_deg > 170) return ATMO_DEFAULT_H;
    /* hisin/hicos: 131072 = 360 graus, resultado em Q12. Meio ângulo = fov/2 graus. */
    int a = (fov_deg * 131072) / 720;
    int s = hisin(a), c = hicos(a);
    if (s <= 0) return ATMO_DEFAULT_H;
    return (uint16_t)((ATMO_SCREEN_HALF_WIDTH * c + s / 2) / s);
}

bool Atmosphere_Apply(AtmospherePreset preset) { return Atmosphere_ApplyWithFog(preset, 0, 0); }

bool Atmosphere_ApplyWithFog(AtmospherePreset preset, int32_t near_z, int32_t far_z) {
    return Atmosphere_ApplyWithFogColor(preset, near_z, far_z, 0);
}

bool Atmosphere_ApplyWithFogColor(AtmospherePreset preset, int32_t near_z, int32_t far_z, uint32_t color) {
    if ((unsigned)preset >= ATMOSPHERE_COUNT) return false;
    const AtmosphereConfig *cfg = &g_AtmospherePresets[preset];
    if (far_z <= 0) {
        near_z = cfg->near_z;
        far_z = cfg->far_z;
    }
    int32_t h = cfg->fov_deg ? Atmosphere_HFromFov(cfg->fov_deg) : ATMO_DEFAULT_H;
    int16_t dqa = 0;
    int32_t dqb = 0;
    if (near_z > 0 && !Atmosphere_ComputeFog(near_z, far_z, h, &dqa, &dqb)) return false;
    s_fog_far = near_z > 0 ? far_z : 0;
    s_fog_near = near_z > 0 ? near_z : 0;
    s_preset_h = h;
    int32_t a = dqa; /* ctc2 grava 32 bits; DQA é lido como 16 bits com sinal */
    gte_SetGeomScreen(h);
    __asm__ volatile ("ctc2 %0, $27;" : : "r"(a));
    __asm__ volatile ("ctc2 %0, $28;" : : "r"(dqb));
    if (color & ATMO_FOG_COLOR_SET) {
        s_clear[0] = (uint8_t)(color >> 16);
        s_clear[1] = (uint8_t)(color >> 8);
        s_clear[2] = (uint8_t)color;
    } else {
        s_clear[0] = cfg->fog_r;
        s_clear[1] = cfg->fog_g;
        s_clear[2] = cfg->fog_b;
    }
    gte_SetFarColor((int32_t)s_clear[0], (int32_t)s_clear[1], (int32_t)s_clear[2]);
    s_current = preset;
    s_current_h = h;
    return true;
}

AtmospherePreset Atmosphere_Current(void) {
    return s_current;
}

int32_t Atmosphere_FogFar(void) { return s_fog_far; }

bool Atmosphere_TrocarH(int32_t h) {
    if (h <= 0) h = s_preset_h;
    if (h == s_current_h) return true;
    int16_t dqa = 0;
    int32_t dqb = 0;
    if (s_fog_near > 0 && !Atmosphere_ComputeFog(s_fog_near, s_fog_far, h, &dqa, &dqb)) return false;
    int32_t a = dqa;
    gte_SetGeomScreen(h);
    if (s_fog_near > 0) {
        __asm__ volatile ("ctc2 %0, $27;" : : "r"(a));
        __asm__ volatile ("ctc2 %0, $28;" : : "r"(dqb));
    }
    s_current_h = h;
    return true;
}

int32_t Atmosphere_CurrentH(void) {
    return s_current_h; /* guardado no Apply: o HFromFov é caro para chamar a cada objeto */
}

void Atmosphere_GetClearColor(uint8_t *r, uint8_t *g, uint8_t *b) {
    if (r) *r = s_clear[0];
    if (g) *g = s_clear[1];
    if (b) *b = s_clear[2];
}

void Atmosphere_SetDynamicClearColor(uint8_t r, uint8_t g, uint8_t b) {
    s_clear[0] = r;
    s_clear[1] = g;
    s_clear[2] = b;
    gte_SetFarColor((int32_t)r, (int32_t)g, (int32_t)b);
}

void Atmosphere_FogColor(const CVECTOR *in, CVECTOR *out) {
    static CVECTOR s_in __attribute__((aligned(4)));
    static CVECTOR s_out __attribute__((aligned(4)));
    s_in = *in;
    gte_ldrgb(&s_in);
    gte_dpcs();
    gte_strgb(&s_out);
    *out = s_out;
}

/* ---------------- Item 13/15: Dithering (GP0(E1h) bit 9 DTD) e precisao visual por sala ---------------- */

static const AtmoVisualConfig s_visual_presets[ATMO_VISUAL_COUNT] = {
    [ATMO_VISUAL_CLASSICO_PS1] = { 1, 0, 1, 0 },
    [ATMO_VISUAL_EQUILIBRADO]  = { 1, 4, 1, 0 },
    [ATMO_VISUAL_NITIDO]       = { 0, 2, 1, 0 },
    [ATMO_VISUAL_RETRO_SUAVE]  = { 1, 8, 1, 0 },
};

static AtmoVisualConfig s_visual = { 1, 4, 1, 0 };

void Atmosphere_SetRoomVisual(uint8_t dither_on, uint8_t tex_corr_px, uint8_t dfe_on) {
    s_visual.dither_on = dither_on ? 1u : 0u;
    s_visual.tex_corr_px = tex_corr_px > 16u ? 16u : tex_corr_px;
    s_visual.dfe_on = dfe_on ? 1u : 0u;
}

void Atmosphere_SetVisualPreset(AtmoVisualPreset preset) {
    if ((unsigned)preset >= ATMO_VISUAL_COUNT) preset = ATMO_VISUAL_EQUILIBRADO;
    s_visual = s_visual_presets[preset];
}

void Atmosphere_GetRoomVisual(uint8_t *out_dither, uint8_t *out_tex_corr_px, uint8_t *out_dfe) {
    if (out_dither) *out_dither = s_visual.dither_on;
    if (out_tex_corr_px) *out_tex_corr_px = s_visual.tex_corr_px;
    if (out_dfe) *out_dfe = s_visual.dfe_on;
}

uint32_t Atmosphere_BuildDrawModeE1(uint16_t base_tpage) {
    /* GP0(E1h): bits 0..8 = texpage base, bit 9 = DTD (dither), bit 10 = DFE (draw to display area) */
    uint32_t cmd = 0xE1000000u;
    cmd |= ((uint32_t)base_tpage & 0x1FFu);
    cmd |= ((uint32_t)(s_visual.dither_on & 1u) << 9);
    cmd |= ((uint32_t)(s_visual.dfe_on & 1u) << 10);
    return cmd;
}

void Atmosphere_ApplyDitherFlag(uint8_t *drawenv_dtd_field) {
    if (drawenv_dtd_field) *drawenv_dtd_field = s_visual.dither_on;
}

int Atmosphere_VisualSelfTest(char *msg, int max) {
    AtmoVisualConfig ant = s_visual;
    uint8_t d = 0, tc = 0, dfe = 0, env_dtd = 9;

    Atmosphere_SetVisualPreset(ATMO_VISUAL_CLASSICO_PS1);
    Atmosphere_GetRoomVisual(&d, &tc, &dfe);
    uint32_t e1_cls = Atmosphere_BuildDrawModeE1(0x0025u);
    int cls_ok = (d == 1 && tc == 0 && dfe == 1 && e1_cls == 0xE1000625u);

    Atmosphere_SetVisualPreset(ATMO_VISUAL_NITIDO);
    Atmosphere_GetRoomVisual(&d, &tc, &dfe);
    Atmosphere_ApplyDitherFlag(&env_dtd);
    uint32_t e1_nit = Atmosphere_BuildDrawModeE1(0x0025u);
    int nit_ok = (d == 0 && tc == 2 && env_dtd == 0 && e1_nit == 0xE1000425u);

    Atmosphere_SetRoomVisual(1, 99, 0); /* deve saturar tex_corr_px em 16 */
    Atmosphere_GetRoomVisual(&d, &tc, &dfe);
    uint32_t e1_clp = Atmosphere_BuildDrawModeE1(0x0001u);
    int clp_ok = (d == 1 && tc == 16 && dfe == 0 && e1_clp == 0xE1000201u);

    s_visual = ant;
    int ok = cls_ok && nit_ok && clp_ok;
    if (msg && max > 0) {
        static const char ok_txt[] = "PS1_ATMO_VISUAL_OK gp0_e1_dtd+dfe+texcorr+clamp";
        static const char er_txt[] = "PS1_ATMO_VISUAL_FAIL";
        const char *src = ok ? ok_txt : er_txt;
        int i = 0;
        while (src[i] && i < max - 1) { msg[i] = src[i]; i++; }
        msg[i] = '\0';
    }
    return ok;
}
