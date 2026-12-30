/**
 * ==============================================================================
 * PS1 ENGINE - CENAS (ver include/cutscene.h)
 * ==============================================================================
 * Contas em inteiros, iguais às do Studio (CutsceneMath): fração do trecho em Q12, "suave" = smoothstep
 * (3f² − 2f³), giro pelo caminho mais curto, e a vista da câmera como a câmera da sala:
 *   M = RotX(inclinação) · RotY(giro) (convenção do Studio), T = −M · posição.
 * ==============================================================================
 */

#include "cutscene.h"
#include "sound_bank.h"
#include "cd_audio.h"
#include "font.h"
#include "screen_config.h"
#include <psxgpu.h>
#include <stdio.h>
#include <string.h>

static const Cutscene *s_cut;
static uint32_t s_ms;
static uint32_t s_seen;
static uint32_t s_sound_next, s_sounds_played;
static uint32_t s_frac;   /* resto do tempo (vblanks x 1000 que não deram 1 ms inteiro) */
static uint32_t s_shake_next;  /* a próxima chave da trilha "Tremor" (DT-192) */
static int32_t s_shake;        /* trauma das chaves que passaram (Q12), até o main pegar */
static uint32_t s_music_next;  /* a próxima chave da trilha "Música" (DT-333) */

void Cutscene_NewGame(void) {
    s_cut = NULL;
    CDAudio_SetDuck(100);
    s_seen = 0;
    s_shake = 0;
}

uint32_t Cutscene_Seen(void) { return s_seen; }

void Cutscene_SetSeen(uint32_t seen) { s_seen = seen; }

bool Cutscene_Active(void) { return s_cut != NULL; }

const Cutscene *Cutscene_Current(void) { return s_cut; }

uint32_t Cutscene_TimeMs(void) { return s_ms; }

uint32_t Cutscene_SoundsPlayed(void) { return s_sounds_played; }

int32_t Cutscene_TakeShake(void) {
    int32_t q = s_shake;
    s_shake = 0;
    return q;
}

static bool inside(const RoomAABB *b, int32_t x, int32_t y, int32_t z) {
    return x >= b->min.vx && x <= b->max.vx && y >= b->min.vy && y <= b->max.vy && z >= b->min.vz && z <= b->max.vz;
}

const Cutscene *Cutscene_Find(uint8_t trigger, uint32_t room, int32_t x, int32_t y, int32_t z) {
    for (uint32_t i = 0; i < g_CutsceneCount && i < 32; i++) {
        const Cutscene *c = &g_Cutscenes[i];
        if (c->trigger != trigger || c->room != room) continue;
        if (c->once && (s_seen & (1u << i))) continue;
        if (trigger == CUT_TRIGGER_AREA && !inside(&c->area, x, y, z)) continue;
        return c;
    }
    return NULL;
}

void Cutscene_Start(const Cutscene *c) {
    if (!c) return;
    uint32_t i = (uint32_t)(c - g_Cutscenes);
    if (i < 32) s_seen |= 1u << i;
    s_cut = c;
    s_ms = 0;
    s_frac = 0;
    s_sound_next = 0;
    s_sounds_played = 0;
    s_shake_next = 0;
    s_shake = 0;
    s_music_next = 0;
    printf("PS1ENGINE:CUTSCENE comecou %s (%u ms)\n", c->id, (unsigned)c->duration_ms);
}

void Cutscene_Finish(void) {
    if (!s_cut) return;
    s_ms = s_cut->duration_ms;
    printf("PS1ENGINE:CUTSCENE acabou %s\n", s_cut->id);
    s_cut = NULL;
    CDAudio_SetDuck(100); /* DT-333: a música volta ao normal no fim da cena */
}

static void fire_sounds(void) {
    while (s_cut && s_sound_next < s_cut->sound_count && s_cut->sounds[s_sound_next].ms <= s_ms) {
        Sound_PlayInGroup(s_cut->sounds[s_sound_next].sound, SPU_GROUP_CENA, 100);
        s_sound_next++;
        s_sounds_played++;
    }
}

/* as chaves de tremor que o tempo passou somam trauma (o máximo é 4096, como no Shake_Add) */
static void fire_shakes(void) {
    while (s_cut && s_shake_next < s_cut->shake_count && s_cut->shakes[s_shake_next].ms <= s_ms) {
        s_shake += s_cut->shakes[s_shake_next].q12;
        if (s_shake > 4096) s_shake = 4096;
        s_shake_next++;
    }
}

/* as chaves de volume da música que o tempo passou (DT-333): o ducking anda até o pedido */
static void fire_music(void) {
    while (s_cut && s_music_next < s_cut->music_count && s_cut->music[s_music_next].ms <= s_ms) {
        CDAudio_SetDuck(s_cut->music[s_music_next].volume);
        s_music_next++;
    }
}

bool Cutscene_Update(uint32_t vblanks, uint32_t video_hz, bool skip) {
    if (!s_cut) return false;
    if (skip && s_cut->skippable) {
        s_ms = s_cut->duration_ms; /* pula: os sons que faltavam não tocam todos de uma vez */
        s_sound_next = s_cut->sound_count;
        s_shake_next = s_cut->shake_count; /* nem os tremores que faltavam */
        s_music_next = s_cut->music_count;
    } else if (video_hz) { /* FR7: sem a frequência do vídeo, o tempo da cena não anda (não divide por zero) */
        uint32_t t = vblanks * 1000u + s_frac;
        s_ms += t / video_hz;
        s_frac = t % video_hz;
        fire_sounds();
        fire_shakes();
        fire_music();
    }
    if (s_ms >= s_cut->duration_ms) {
        printf("PS1ENGINE:CUTSCENE acabou %s\n", s_cut->id);
        s_ms = s_cut->duration_ms;
        s_cut = NULL;
        CDAudio_SetDuck(100); /* DT-333: a música volta ao normal no fim da cena (e no pular) */
        return true;
    }
    return false;
}

/* Seno em Q12 de um ângulo em 131072 = 360 graus: tabela de um quarto de volta (257 valores, sin(i x 90/256) x 4096)
 * com interpolação. Erra menos de 1/4096; o hisin do SDK (polinômio) erra até ~13/4096 (0,2 grau), o que numa
 * câmera a 20 m vira ~6 cm de diferença do Studio. */
static const int16_t s_sin_quarter[257] = {
    0, 25, 50, 75, 101, 126, 151, 176, 201, 226, 251, 276, 301, 326, 351, 376,
    401, 426, 451, 476, 501, 526, 551, 576, 601, 626, 651, 675, 700, 725, 750, 774,
    799, 824, 848, 873, 897, 922, 946, 971, 995, 1020, 1044, 1068, 1092, 1117, 1141, 1165,
    1189, 1213, 1237, 1261, 1285, 1309, 1332, 1356, 1380, 1404, 1427, 1451, 1474, 1498, 1521, 1544,
    1567, 1591, 1614, 1637, 1660, 1683, 1706, 1729, 1751, 1774, 1797, 1819, 1842, 1864, 1886, 1909,
    1931, 1953, 1975, 1997, 2019, 2041, 2062, 2084, 2106, 2127, 2149, 2170, 2191, 2213, 2234, 2255,
    2276, 2296, 2317, 2338, 2359, 2379, 2399, 2420, 2440, 2460, 2480, 2500, 2520, 2540, 2559, 2579,
    2598, 2618, 2637, 2656, 2675, 2694, 2713, 2732, 2751, 2769, 2788, 2806, 2824, 2843, 2861, 2878,
    2896, 2914, 2932, 2949, 2967, 2984, 3001, 3018, 3035, 3052, 3068, 3085, 3102, 3118, 3134, 3150,
    3166, 3182, 3198, 3214, 3229, 3244, 3260, 3275, 3290, 3305, 3320, 3334, 3349, 3363, 3378, 3392,
    3406, 3420, 3433, 3447, 3461, 3474, 3487, 3500, 3513, 3526, 3539, 3551, 3564, 3576, 3588, 3600,
    3612, 3624, 3636, 3647, 3659, 3670, 3681, 3692, 3703, 3713, 3724, 3734, 3745, 3755, 3765, 3775,
    3784, 3794, 3803, 3812, 3822, 3831, 3839, 3848, 3857, 3865, 3873, 3881, 3889, 3897, 3905, 3912,
    3920, 3927, 3934, 3941, 3948, 3954, 3961, 3967, 3973, 3979, 3985, 3991, 3996, 4002, 4007, 4012,
    4017, 4022, 4027, 4031, 4036, 4040, 4044, 4048, 4052, 4055, 4059, 4062, 4065, 4068, 4071, 4074,
    4076, 4079, 4081, 4083, 4085, 4087, 4088, 4090, 4091, 4092, 4093, 4094, 4095, 4095, 4096, 4096,
    4096,
};

static int32_t cut_sin(int32_t a) {
    a &= 131071;
    int32_t quadrant = a >> 15, r = a & 32767;
    if (quadrant & 1) r = 32768 - r;
    int32_t i = r >> 7, f = r & 127;
    int32_t v = i >= 256 ? 4096 : s_sin_quarter[i] + (((s_sin_quarter[i + 1] - s_sin_quarter[i]) * f + 64) >> 7);
    return (quadrant & 2) ? -v : v;
}

static int32_t cut_cos(int32_t a) { return cut_sin(a + 32768); }

/* fração em Q12 entre dois tempos (0..4096) e o "suave" (smoothstep) */
static int32_t frac_q12(uint32_t t0, uint32_t t1, uint32_t t) {
    if (t1 <= t0 || t <= t0) return t1 <= t0 && t > t0 ? 4096 : 0;
    if (t >= t1) return 4096;
    return (int32_t)(((t - t0) << 12) / (t1 - t0));
}

static int32_t ease_q12(uint8_t ease, int32_t f) {
    if (ease != 1) return f;
    int32_t s = (f * f) >> 12;
    return (s * (3 * 4096 - 2 * f)) >> 12;
}

static int32_t lerp(int32_t a, int32_t b, int32_t e) { return a + (((b - a) * e) >> 12); }

/* ângulo de a até b (4096 = 360) pelo caminho mais curto */
static int32_t lerp_angle(int32_t a, int32_t b, int32_t e) {
    int32_t d = ((b - a + 2048) & 4095) - 2048;
    return a + ((d * e) >> 12);
}

/*
 * P37 (14/11/2026): a curva Catmull-Rom (o ease 2, "curva") por eixo, com t em Q12: a câmera passa pelas chaves com a
 * velocidade contínua (o linear e o suave mudam a velocidade de golpe em cada chave). Nas pontas, o vizinho que falta é
 * a própria chave (p0 = p1 ou p3 = p2). Conta em 32 bits: cada termo vai por >> 12 antes da soma (com |p| <= 32767 os
 * coeficientes ficam abaixo de 10 x 32767, vezes 4096 cabe). A mesma conta no Studio (CutsceneMath.CurvaQ12).
 */
int32_t Cutscene_CurvaQ12(int32_t p0, int32_t p1, int32_t p2, int32_t p3, int32_t t) {
    int32_t t2 = (t * t) >> 12, t3 = (t2 * t) >> 12;
    int32_t c1 = p2 - p0, c2 = 2 * p0 - 5 * p1 + 4 * p2 - p3, c3 = -p0 + 3 * p1 - 3 * p2 + p3;
    int32_t s = 2 * p1 + ((c1 * t) >> 12) + ((c2 * t2) >> 12) + ((c3 * t3) >> 12);
    return s / 2;
}

/* o ângulo b (4096 = 360) "desenrolado" perto de a: a + o caminho mais curto de a até b (para a curva não dar a volta) */
static int32_t angle_near(int32_t a, int32_t b) { return a + (((b - a + 2048) & 4095) - 2048); }

void Cutscene_ViewAt(const Cutscene *c, uint32_t ms, MATRIX *out) {
    int32_t px = 0, py = 0, pz = 0, yaw = 0, pitch = 0;
    if (c && c->camera_count > 0) {
        const CutCameraKey *k = c->camera;
        uint32_t i = 0;
        while (i + 1 < c->camera_count && ms >= k[i + 1].ms) i++;
        const CutCameraKey *a = &k[i], *b = &k[i + 1 < c->camera_count ? i + 1 : i];
        if (a->ease == 2) {
            /* P37: a curva pelos 4 vizinhos (o de antes e o de depois do trecho) */
            const CutCameraKey *p = &k[i > 0 ? i - 1 : i], *d = &k[i + 2 < c->camera_count ? i + 2 : (i + 1 < c->camera_count ? i + 1 : i)];
            int32_t f = frac_q12(a->ms, b->ms, ms);
            px = Cutscene_CurvaQ12(p->pos.vx, a->pos.vx, b->pos.vx, d->pos.vx, f);
            py = Cutscene_CurvaQ12(p->pos.vy, a->pos.vy, b->pos.vy, d->pos.vy, f);
            pz = Cutscene_CurvaQ12(p->pos.vz, a->pos.vz, b->pos.vz, d->pos.vz, f);
            /* os giros desenrolados em volta da chave a (até ±4096 dela) e curvados em 32768 = 360 (x 8: com x 32 o termo
             * do meio passaria de 32 bits), depois em 131072 = 360 como o resto; a inclinação (até ±1024) cabe em x 32 */
            int32_t y1 = a->yaw, y0 = angle_near(y1, p->yaw), y2 = angle_near(y1, b->yaw), y3 = angle_near(y2, d->yaw);
            yaw = y1 * 32 + 4 * Cutscene_CurvaQ12((y0 - y1) * 8, 0, (y2 - y1) * 8, (y3 - y1) * 8, f);
            pitch = Cutscene_CurvaQ12(p->pitch * 32, a->pitch * 32, b->pitch * 32, d->pitch * 32, f);
        } else {
            int32_t e = ease_q12(a->ease, frac_q12(a->ms, b->ms, ms));
            px = lerp(a->pos.vx, b->pos.vx, e);
            py = lerp(a->pos.vy, b->pos.vy, e);
            pz = lerp(a->pos.vz, b->pos.vz, e);
            /* ângulos interpolados em 131072 = 360: sem o degrau de 1/4096 de volta no meio do trecho */
            int32_t d = ((b->yaw - a->yaw + 2048) & 4095) - 2048;
            yaw = a->yaw * 32 + ((d * 32 * e) >> 12);
            pitch = a->pitch * 32 + (((b->pitch - a->pitch) * 32 * e) >> 12);
        }
    }
    /* seno e cosseno da tabela (131072 = 360) */
    int32_t sa = cut_sin(pitch), ca = cut_cos(pitch), sb = cut_sin(yaw), cb = cut_cos(yaw);
    /* M = RotX(a) · RotY(b) na convenção de linha do Studio = a vista da GTE (como WorldBuilder.ViewFromCamera) */
    out->m[0][0] = (int16_t)cb;
    out->m[0][1] = 0;
    out->m[0][2] = (int16_t)-sb;
    out->m[1][0] = (int16_t)((sa * sb) >> 12);
    out->m[1][1] = (int16_t)ca;
    out->m[1][2] = (int16_t)((sa * cb) >> 12);
    out->m[2][0] = (int16_t)((ca * sb) >> 12);
    out->m[2][1] = (int16_t)-sa;
    out->m[2][2] = (int16_t)((ca * cb) >> 12);
    for (int r = 0; r < 3; r++) {
        out->t[r] = -((out->m[r][0] * px + out->m[r][1] * py + out->m[r][2] * pz) >> 12);
    }
}

void Cutscene_View(MATRIX *out) { Cutscene_ViewAt(s_cut, s_ms, out); }

bool Cutscene_Actor(int32_t *x, int32_t *y, int32_t *z, int16_t *yaw, int *clip) {
    if (!s_cut || s_cut->actor_count == 0) return false;
    const CutActorKey *k = s_cut->actor;
    uint32_t i = 0;
    while (i + 1 < s_cut->actor_count && s_ms >= k[i + 1].ms) i++;
    const CutActorKey *a = &k[i], *b = &k[i + 1 < s_cut->actor_count ? i + 1 : i];
    int32_t e = ease_q12(a->ease, frac_q12(a->ms, b->ms, s_ms));
    *x = lerp(a->pos.vx, b->pos.vx, e);
    *y = lerp(a->pos.vy, b->pos.vy, e);
    *z = lerp(a->pos.vz, b->pos.vz, e);
    *yaw = (int16_t)(lerp_angle(a->yaw, b->yaw, e) & 4095);
    *clip = a->clip;
    return true;
}

static const CutText *active_text(void) {
    if (!s_cut) return NULL;
    const CutText *found = NULL;
    for (uint32_t i = 0; i < s_cut->text_count; i++) {
        const CutText *t = &s_cut->texts[i];
        if (s_ms >= t->start_ms && s_ms < t->end_ms) found = t;
    }
    return found;
}

const char *Cutscene_TextLine(void) {
    const CutText *t = active_text();
    return t && t->line_count > 0 ? t->lines[0] : NULL;
}

uint32_t Cutscene_FadeLevel(bool *white) {
    *white = false;
    if (!s_cut || s_cut->fade_count == 0) return 0;
    const CutFade *f = NULL;
    for (uint32_t i = 0; i < s_cut->fade_count; i++) {
        const CutFade *c = &s_cut->fades[i];
        if (s_ms >= c->start_ms && s_ms < c->end_ms) f = c;
    }
    if (!f) {
        /* depois do fim do último fade que já passou: fica no estado final dele */
        for (uint32_t i = 0; i < s_cut->fade_count; i++) {
            if (s_ms >= s_cut->fades[i].end_ms) f = &s_cut->fades[i];
        }
    }
    if (!f) return 0;
    int32_t u = frac_q12(f->start_ms, f->end_ms, s_ms);
    int32_t amount = (f->kind == 0 || f->kind == 2) ? 4096 - u : u;
    *white = f->kind >= 2;
    return (uint32_t)((amount * 255) >> 12);
}

static void add_box(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size, int16_t x0, int16_t y0, int16_t x1, int16_t y1,
                    uint8_t r, uint8_t g, uint8_t b, int semi) {
    if (*off + sizeof(POLY_F4) > size) return;
    POLY_F4 *p = (POLY_F4 *)(pool + *off);
    setPolyF4(p);
    setSemiTrans(p, semi);
    setRGB0(p, r, g, b);
    setXY4(p, x0, y0, x1, y0, x0, y1, x1, y1);
    addPrim(ot, p);
    *off += sizeof(POLY_F4);
}

/* G7: a legenda no estilo "Legenda", na cor de quem fala (o degradê escurece um quarto embaixo) e tremendo se pedido */
bool Cutscene_DrawText(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size, const CutText *t, const char *const *lines,
                       uint32_t n, uint32_t t_ms) {
    if (!(t->flags & (CUT_TEXT_COLOR | CUT_TEXT_SHAKE)))
        return Text_DrawUse(ot, pool, offset, pool_size, TEXT_USE_SUBTITLE, lines, n, 176, false, t_ms);
    int st = Text_UseStyle(TEXT_USE_SUBTITLE);
    if (st < 0) return false;
    TextStyle s = g_TextStyles[st];
    if (t->flags & CUT_TEXT_COLOR) {
        s.r = t->rgb[0];
        s.g = t->rgb[1];
        s.b = t->rgb[2];
        s.r2 = (uint8_t)(t->rgb[0] * 3u / 4u);
        s.g2 = (uint8_t)(t->rgb[1] * 3u / 4u);
        s.b2 = (uint8_t)(t->rgb[2] * 3u / 4u);
    }
    if (t->flags & CUT_TEXT_SHAKE) s.effect = TEXT_FX_SHAKE;
    int x = (s.align == TEXT_ALIGN_LEFT ? 24 : (s.align == TEXT_ALIGN_RIGHT ? 296 : 160)) * SCREEN_W / 320;
    Text_DrawStyle(ot, pool, offset, pool_size, &s, lines, n, x, 176 * SCREEN_H / 240, t_ms);
    return true;
}

void Cutscene_Render(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (!s_cut) return;
    /* fade da tela inteira: subtrair (B − F, modo 2) escurece, somar (B + F, modo 1) clareia; o modo vem do DR_TPAGE
     * desenhado antes (na OT invertida, o que é posto depois no mesmo índice é desenhado primeiro) */
    bool white;
    uint32_t level = Cutscene_FadeLevel(&white);
    if (level > 0) {
        add_box(ot + 1, prim_pool, prim_offset, pool_size, 0, 0, SCREEN_W, SCREEN_H, (uint8_t)level, (uint8_t)level, (uint8_t)level, 1);
        if (*prim_offset + sizeof(DR_TPAGE) <= pool_size) {
            DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + *prim_offset);
            setDrawTPage(tp, 0, 1, getTPage(0, white ? 1 : 2, 0, 0));
            addPrim(ot + 1, tp);
            *prim_offset += sizeof(DR_TPAGE);
        }
    }
    /* legenda com estilo (uso "Legenda"): antes das faixas, porque no mesmo índice da OT o que entra antes é
     * desenhado depois (o texto fica por cima da faixa de baixo) */
    const CutText *t = active_text();
    bool styled = false;
    if (t) {
        static char speaker[40];
        const char *lines[3];
        uint32_t n = 0;
        if (t->speaker && t->speaker[0]) {
            strncpy(speaker, t->speaker, sizeof(speaker) - 2u);
            speaker[sizeof(speaker) - 2u] = 0;
            strcat(speaker, ":");
            lines[n++] = speaker;
        }
        for (uint32_t i = 0; i < t->line_count && n < 3u; i++) lines[n++] = t->lines[i];
        styled = Cutscene_DrawText(ot, prim_pool, prim_offset, pool_size, t, lines, n, s_ms - t->start_ms);
    }
    /* faixas pretas de cinema (em cima e embaixo), na frente de tudo */
    if (s_cut->letterbox) {
        add_box(ot, prim_pool, prim_offset, pool_size, 0, 0, SCREEN_W, 28 * SCREEN_H / 240, 0, 0, 0, 0);
        add_box(ot, prim_pool, prim_offset, pool_size, 0, 212 * SCREEN_H / 240, SCREEN_W, SCREEN_H, 0, 0, 0, 0);
    }
    /* legenda na fonte da BIOS: quem fala e as linhas, embaixo (dentro da faixa de baixo quando há faixas) */
    if (t && !styled) {
        Text_BiosPad(1);
        FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n");
        if (t->speaker && t->speaker[0]) FntPrint(-1, " %s:\n", Text_Ascii(t->speaker));
        for (uint32_t i = 0; i < t->line_count; i++) FntPrint(-1, " %s\n", Text_Ascii(t->lines[i]));
    }
}
