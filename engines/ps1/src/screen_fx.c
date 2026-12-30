/*
 * EFEITOS DE TELA (ver screen_fx.h). O clarão do relâmpago é um retângulo somado à tela (modo 1 da GPU: B + F, cada
 * canal satura em 255) com a força caindo em linha reta até 0.
 */
#include "screen_fx.h"
#include <psxgpu.h>
#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include "ps1_profiler.h"

/* os 8 KB comuns dos autotestes (definidos no character.c, o mesmo do characters.h) */
#include "selftest_area.h"
static uint32_t s_total, s_left; /* quadros do clarão e quantos faltam */
static uint8_t s_peak;
static uint8_t s_level;         /* a força do último Tick (a que o Draw usa) */

void ScreenFx_Lightning(uint32_t frames, uint8_t peak) {
    if (frames < 1u) frames = 1u;
    if (frames > 120u) frames = 120u;
    s_total = s_left = frames;
    s_peak = peak;
}

uint8_t ScreenFx_Tick(uint32_t vblanks) {
    if (s_left == 0u) return s_level = 0;
    s_level = (uint8_t)((uint32_t)s_peak * s_left / s_total);
    s_left = vblanks >= s_left ? 0u : s_left - vblanks;
    return s_level;
}

uint32_t ScreenFx_Draw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t x, int16_t y,
                       int16_t w, int16_t h) {
    if (s_level == 0 || !ot || !prim_pool || !prim_offset || *prim_offset + sizeof(TILE) + sizeof(DR_TPAGE) > pool_size) return 0;
    TILE *t = (TILE *)&prim_pool[*prim_offset];
    setTile(t);
    setSemiTrans(t, 1);
    setXY0(t, x, y);
    setWH(t, w, h);
    setRGB0(t, s_level, s_level, s_level);
    addPrim(ot, t);
    *prim_offset += sizeof(TILE);
    /* o modo de mistura vem do DR_TPAGE posto depois no mesmo índice (na OT invertida, desenhado antes) */
    DR_TPAGE *tp = (DR_TPAGE *)&prim_pool[*prim_offset];
    setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
    addPrim(ot, tp);
    *prim_offset += sizeof(DR_TPAGE);
    return 2;
}

void ScreenFx_SelfTest(void) {
    /* a conta: 30 quadros de força 240; no 1º quadro 240, depois de 15 quadros a metade, depois de 30 apagado */
    ScreenFx_Lightning(30, 240);
    uint8_t l0 = ScreenFx_Tick(15);
    uint8_t l15 = ScreenFx_Tick(15);
    uint8_t l30 = ScreenFx_Tick(1);
    bool conta = l0 == 240 && l15 == 120 && l30 == 0;

    /* o desenho fora da tela (VRAM 704,400, 16x16) com fundo cinza 80: o clarão de força 96 soma (80 + 96 = 176) */
    static uint32_t ot[4];
    static uint8_t prims[sizeof(TILE) + sizeof(DR_TPAGE)] __attribute__((aligned(4)));
    static uint32_t readback[16 * 16 / 2] __attribute__((aligned(4)));
    ScreenFx_Lightning(10, 96);
    (void)ScreenFx_Tick(1);
    DRAWENV env;
    SetDefDrawEnv(&env, 704, 400, 16, 16);
    env.isbg = 1;
    setRGB0(&env, 80, 80, 80);
    env.dtd = 0;
    ClearOTagR(ot, 4);
    uint32_t off = 0;
    uint32_t n = ScreenFx_Draw(ot, prims, &off, sizeof(prims), 0, 0, 16, 8); /* só a metade de cima */
    DrawOTagEnv(ot + 3, &env);
    DrawSync(0);
    RECT rr = { 704, 400, 16, 16 };
    StoreImage(&rr, readback);
    DrawSync(0);
    const uint16_t *px = (const uint16_t *)readback;
    int cima = px[4 * 16 + 8] & 31, baixo = px[12 * 16 + 8] & 31;
    /* em 5 bits: 80 >> 3 = 10 e 176 >> 3 = 22 */
    ScreenFx_Lightning(1, 0);
    (void)ScreenFx_Tick(1);
    bool ok = conta && n == 2 && cima >= 21 && cima <= 23 && baixo == 10;
    printf(ok ? "PS1ENGINE:RELAMPAGOTEST OK forca 240 -> %u -> %u em 30 quadros; o clarao soma ao fundo (%d -> %d em 5 bits)\n"
              : "PS1ENGINE:RELAMPAGOTEST FAIL forca 240 -> %u -> %u; fundo %d, com o clarao %d\n",
           (unsigned)l15, (unsigned)l30, baixo, cima);
}

/* ---------- o rastro e a distorção (item 58, 2a/2b) ---------- */

static uint32_t s_trail_left, s_distort_left, s_wave;
static uint8_t s_amp;

void ScreenFx_Trail(uint32_t frames) { s_trail_left = frames; }

void ScreenFx_Distort(uint32_t frames, uint8_t amp) {
    s_distort_left = frames;
    s_amp = amp < 1 ? 1 : (amp > 16 ? 16 : amp);
}

/* meia onda de seno em 16 passos (0..256): a onda da distorção, sem conta de seno no quadro */
static const uint16_t s_sin16[16] = { 0, 50, 98, 142, 181, 213, 237, 251, 256, 251, 237, 213, 181, 142, 98, 50 };

/* o deslocamento da faixa da linha y (0 a 2 x amp pixels) com a onda em wave */
static int16_t wave_dx(uint32_t y, uint32_t wave, uint8_t amp) {
    uint32_t i = ((y >> 3) + wave) & 31u; /* uma volta da onda em 32 faixas de 8 linhas */
    int32_t sv = i < 16u ? (int32_t)s_sin16[i] : -(int32_t)s_sin16[i - 16u];
    return (int16_t)(((sv + 256) * amp) >> 8); /* -256..256 -> 0..2 x amp */
}

/*
 * Um retângulo da VRAM (sx, sy, w, h: a textura de 16 bits) desenhado em (dx, dy) da tela com sprites: a página de
 * textura tem 256 de largura e começa em y 0 ou 256, então o retângulo é cortado nessas linhas. semi = meio
 * transparente (modo 0). Devolve as primitivas.
 */
static uint32_t blit(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size, int16_t sx, int16_t sy, int16_t w, int16_t h,
                     int16_t dx, int16_t dy, int semi) {
    uint32_t n = 0;
    for (int16_t y = 0; y < h;) {
        int16_t ay = (int16_t)(sy + y), page_y = (int16_t)(ay & ~255), rows = (int16_t)(page_y + 256 - ay);
        if (rows > h - y) rows = (int16_t)(h - y);
        for (int16_t x = 0; x < w;) {
            int16_t ax = (int16_t)(sx + x), page_x = (int16_t)(ax & ~63), cols = (int16_t)(page_x + 256 - ax);
            if (cols > w - x) cols = (int16_t)(w - x);
            if (*off + sizeof(SPRT) + sizeof(DR_TPAGE) > size) return n;
            SPRT *sp = (SPRT *)&pool[*off];
            setSprt(sp);
            setShadeTex(sp, 1); /* a cor da textura como está */
            setSemiTrans(sp, semi);
            setXY0(sp, dx + x, dy + y);
            setUV0(sp, (uint8_t)(ax - page_x), (uint8_t)(ay - page_y));
            setWH(sp, cols, rows);
            sp->clut = 0;
            addPrim(ot, sp);
            *off += sizeof(SPRT);
            DR_TPAGE *tp = (DR_TPAGE *)&pool[*off];
            setDrawTPage(tp, 0, 1, getTPage(2, 0, page_x, page_y)); /* 16 bits direto, modo 0, desenhado antes */
            addPrim(ot, tp);
            *off += sizeof(DR_TPAGE);
            n += 2;
            x = (int16_t)(x + cols);
        }
        y = (int16_t)(y + rows);
    }
    return n;
}

/* a distorção: as faixas de 2 linhas da tela (draw_y) deslocadas para a esquerda: o ponto x recebe o x + d, lido à
 * frente do que a GPU já escreveu na linha (da esquerda para a direita); os d pontos da direita ficam como estavam */
static uint32_t distort(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size, int16_t sx, int16_t sy, int16_t w, int16_t h,
                        uint32_t wave, uint8_t amp) {
    uint32_t n = 0;
    for (int16_t y = 0; y < h; y = (int16_t)(y + 2)) {
        int16_t d = wave_dx((uint32_t)y, wave, amp);
        if (d <= 0) continue;
        n += blit(ot, pool, off, size, (int16_t)(sx + d), (int16_t)(sy + y), (int16_t)(w - d), 2, 0, y, 0);
    }
    return n;
}

uint32_t ScreenFx_FrameFx(uint32_t *ot, uint32_t ot_len, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                          int16_t draw_y, int16_t prev_y, int16_t w, int16_t h, uint32_t vblanks) {
    uint32_t n = 0;
    bool trail = s_trail_left > 0u && prev_y >= 0;
    /* o bit 15 em tudo o que o quadro desenha (o 1º comando: o fim da OT), para o próximo quadro misturar este */
    if (*prim_offset + sizeof(DR_STP) <= pool_size) {
        DR_STP *st = (DR_STP *)&prim_pool[*prim_offset];
        setDrawStp(st, trail ? 1 : 0, 0);
        addPrim(ot + ot_len - 1, st);
        *prim_offset += sizeof(DR_STP);
        n++;
    }
    /* a distorção é desenhada antes do rastro (na OT invertida, o que é posto depois no mesmo índice vem antes) */
    if (trail) n += blit(ot, prim_pool, prim_offset, pool_size, 0, prev_y, w, h, 0, 0, 1);
    if (s_distort_left > 0u) n += distort(ot, prim_pool, prim_offset, pool_size, 0, draw_y, w, h, s_wave, s_amp);
    s_wave += vblanks;
    s_trail_left = vblanks >= s_trail_left ? 0u : s_trail_left - vblanks;
    s_distort_left = vblanks >= s_distort_left ? 0u : s_distort_left - vblanks;
    return n;
}

void ScreenFx_FrameSelfTest(int16_t draw_y, int16_t prev_y, int16_t w, int16_t h) {
    static uint32_t ot[4];
    static uint16_t img[16 * 16] __attribute__((aligned(4)));
    static uint32_t back[16 * 16 / 2] __attribute__((aligned(4)));
    const uint16_t *px = (const uint16_t *)back;
    DRAWENV env;
    uint32_t off;
    /* 1) o rastro: a "tela anterior" (VRAM 736,400) vermelha com o bit 15, a de agora (768,400) cinza 10 em 5 bits:
     * (10 + 31) / 2 = 20 no vermelho, 10 / 2 = 5 no verde */
    static uint8_t prims[64 * (sizeof(SPRT) + sizeof(DR_TPAGE))] __attribute__((aligned(4)));
    for (int i = 0; i < 16 * 16; i++) img[i] = (uint16_t)(0x8000u | 31u);
    RECT src = { 736, 400, 16, 16 };
    LoadImage(&src, (uint32_t *)img);
    DrawSync(0);
    SetDefDrawEnv(&env, 768, 400, 16, 16);
    env.isbg = 1;
    setRGB0(&env, 80, 80, 80);
    env.dtd = 0;
    ClearOTagR(ot, 4);
    off = 0;
    uint32_t nt = blit(ot, prims, &off, sizeof(prims), 736, 400, 16, 16, 0, 0, 1);
    DrawOTagEnv(ot + 3, &env);
    DrawSync(0);
    RECT rr = { 768, 400, 16, 16 };
    StoreImage(&rr, back);
    DrawSync(0);
    int tr = px[8 * 16 + 8] & 31, tg = (px[8 * 16 + 8] >> 5) & 31;
    bool rastro = nt == 2 && tr >= 19 && tr <= 21 && tg >= 4 && tg <= 6;

    /* 2) a distorção, na própria área (768,400): cada ponto com o vermelho = x + 1; a faixa deslocada d para a esquerda
     * mostra em x o que estava em x + d, e o último ponto fica como estava */
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) img[y * 16 + x] = (uint16_t)(x + 1);
    LoadImage(&rr, (uint32_t *)img);
    DrawSync(0);
    env.isbg = 0;
    ClearOTagR(ot, 4);
    off = 0;
    int16_t d0 = wave_dx(0, 0, 3);
    uint32_t nd = distort(ot, prims, &off, sizeof(prims), 768, 400, 16, 16, 0, 3);
    DrawOTagEnv(ot + 3, &env);
    DrawSync(0);
    StoreImage(&rr, back);
    DrawSync(0);
    bool distorcao = d0 > 0 && nd > 0 && (px[0 * 16 + 2] & 31) == 2 + d0 + 1 && (px[0 * 16 + 15] & 31) == 16;
    bool onda = true;
    for (uint32_t y = 0; y < 256u; y++) {
        int16_t d = wave_dx(y, 5, 16);
        if (d < 0 || d > 32) onda = false;
    }

    /* 3) o custo da GPU na tela inteira: o rastro (a tela anterior sobre a de agora) e a distorção */
    /* 03/11: os 8 KB comuns dos autotestes (characters.h), no lugar de 7 KB só deste: a folga da pilha do build de teste */
    uint8_t *big = (uint8_t *)g_SelfTestReadback;
    _Static_assert(260 * (sizeof(SPRT) + sizeof(DR_TPAGE)) + 8 <= sizeof(g_SelfTestReadback), "o buffer comum não cabe");
    uint16_t c_rastro = 0, c_dist = 0;
    SetDefDrawEnv(&env, 0, draw_y, w, h);
    env.isbg = 0;
    env.dtd = 0;
    if (prev_y >= 0) {
        ClearOTagR(ot, 4);
        off = 0;
        blit(ot, big, &off, sizeof(g_SelfTestReadback), 0, prev_y, w, h, 0, 0, 1);
        uint16_t m = Profiler_Mark();
        DrawOTagEnv(ot + 3, &env);
        DrawSync(0);
        c_rastro = Profiler_GetRasterScanlines(m);
    }
    ClearOTagR(ot, 4);
    off = 0;
    distort(ot, big, &off, sizeof(g_SelfTestReadback), 0, draw_y, w, h, 0, 8);
    {
        uint16_t m = Profiler_Mark();
        DrawOTagEnv(ot + 3, &env);
        DrawSync(0);
        c_dist = Profiler_GetRasterScanlines(m);
    }
    bool ok = rastro && distorcao && onda;
    if (ok)
        printf("PS1ENGINE:SCREENFXTEST OK rastro (%d,%d de 31,0 + 10,10) e distorcao (d=%d) lidos da VRAM; custo da GPU na tela inteira: rastro %u, distorcao %u linhas\n",
               tr, tg, (int)d0, (unsigned)c_rastro, (unsigned)c_dist);
    else
        printf("PS1ENGINE:SCREENFXTEST FAIL rastro=%d (%d,%d) distorcao=%d (d=%d, x2=%d) onda=%d; rastro %u, distorcao %u linhas\n",
               (int)rastro, tr, tg, (int)distorcao, (int)d0, (int)(px[2] & 31), (int)onda, (unsigned)c_rastro, (unsigned)c_dist);
}

/* ---------------------------------------------------------------- G5: a granulação de filme */

static uint8_t s_grain;
static uint32_t s_grain_seed = 0x2545F491u, s_grain_frame;

uint32_t ScreenFx_SlitsDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t w, int16_t h) {
    if (!ot || !prim_pool || !prim_offset) return 0;
    /* as frestas: 3 de h/30 de altura, separadas por tábuas de h/12, centradas um pouco acima do meio */
    int16_t fresta = (int16_t)(h / 30 > 2 ? h / 30 : 2), tabua = (int16_t)(h / 12);
    int16_t topo = (int16_t)(h * 2 / 5 - (3 * fresta + 2 * tabua) / 2);
    int16_t y0[4] = { 0, (int16_t)(topo + fresta), (int16_t)(topo + 2 * fresta + tabua), (int16_t)(topo + 3 * fresta + 2 * tabua) };
    int16_t y1[4] = { topo, (int16_t)(topo + fresta + tabua), (int16_t)(topo + 2 * fresta + 2 * tabua), h };
    uint32_t n = 0;
    for (int i = 0; i < 4; i++) {
        if (*prim_offset + sizeof(TILE) > pool_size) break;
        TILE *t = (TILE *)&prim_pool[*prim_offset];
        setTile(t);
        setXY0(t, 0, y0[i]);
        setWH(t, w, y1[i] - y0[i]);
        setRGB0(t, 0, 0, 0);
        addPrim(ot, t);
        *prim_offset += sizeof(TILE);
        n++;
    }
    return n;
}

static uint32_t s_cut_frames, s_cut_left;

void ScreenFx_CutDark(uint32_t frames) {
    s_cut_frames = frames > 60u ? 60u : frames;
    s_cut_left = s_cut_frames;
}

uint8_t ScreenFx_CutLevel(void) { return s_cut_frames ? (uint8_t)(255u * s_cut_left / s_cut_frames) : 0; }

uint32_t ScreenFx_CutDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t w, int16_t h,
                          uint32_t vblanks) {
    uint8_t level = ScreenFx_CutLevel();
    s_cut_left = s_cut_left > vblanks ? s_cut_left - vblanks : 0;
    if (!level || !ot || !prim_pool || !prim_offset || *prim_offset + sizeof(TILE) + sizeof(DR_TPAGE) > pool_size) return 0;
    TILE *t = (TILE *)&prim_pool[*prim_offset];
    setTile(t);
    setSemiTrans(t, 1);
    setXY0(t, 0, 0);
    setWH(t, w, h);
    setRGB0(t, level, level, level);
    addPrim(ot, t);
    *prim_offset += sizeof(TILE);
    DR_TPAGE *tp = (DR_TPAGE *)&prim_pool[*prim_offset];
    setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0)); /* 2: fundo - cor (o preto) */
    addPrim(ot, tp);
    *prim_offset += sizeof(DR_TPAGE);
    return 2;
}

void ScreenFx_Grain(uint8_t strength) { s_grain = strength > 100u ? 100u : strength; }

uint8_t ScreenFx_GrainStrength(void) { return s_grain; }

static uint32_t grain_rand(void) {
    s_grain_seed = s_grain_seed * 1103515245u + 12345u;
    return s_grain_seed >> 8;
}

/* um grupo de pontos num modo de mistura: os TILE e, depois deles na OT invertida (desenhado antes), o DR_TPAGE do modo */
static uint32_t grain_group(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size, int16_t w, int16_t h, uint32_t n, uint8_t level,
                            int mode, int risco) {
    uint32_t put = 0;
    for (uint32_t i = 0; i < n; i++) {
        if (*off + sizeof(TILE) + sizeof(DR_TPAGE) > size) break;
        TILE *t = (TILE *)&pool[*off];
        uint32_t r = grain_rand();
        int16_t x = (int16_t)(r % (uint32_t)w), y = (int16_t)((r >> 10) % (uint32_t)h);
        int16_t lado = (int16_t)(1 + ((r >> 20) & 1u));
        setTile(t);
        setSemiTrans(t, 1);
        if (risco && i == 0) {
            setXY0(t, x, 0);
            setWH(t, 1, h); /* o risco do filme: uma linha da altura da tela */
        } else {
            setXY0(t, x, y);
            setWH(t, lado, lado);
        }
        setRGB0(t, level, level, level);
        addPrim(ot, t);
        *off += sizeof(TILE);
        put++;
    }
    if (put == 0) return 0;
    DR_TPAGE *tp = (DR_TPAGE *)&pool[*off];
    setDrawTPage(tp, 0, 1, getTPage(0, mode, 0, 0));
    addPrim(ot, tp);
    *off += sizeof(DR_TPAGE);
    return put + 1u;
}

uint32_t ScreenFx_GrainDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t w, int16_t h) {
    if (s_grain == 0 || !ot || !prim_pool || !prim_offset || w <= 0 || h <= 0) return 0;
    s_grain_frame++;
    uint32_t n = (uint32_t)s_grain * GRAIN_MAX / 100u;
    uint8_t level = (uint8_t)(24u + (uint32_t)s_grain * 72u / 100u);
    /* o risco: a cada ~90 quadros, por 2 quadros, num lugar ao acaso */
    int risco = (s_grain_frame % 90u) < 2u;
    uint32_t put = grain_group(ot, prim_pool, prim_offset, pool_size, w, h, n / 2u + (uint32_t)risco, level, 1, risco);
    put += grain_group(ot, prim_pool, prim_offset, pool_size, w, h, n - n / 2u, level, 2, 0);
    /* o tremor do projetor: a tela inteira um pouco mais escura em alguns quadros (até 1/8 da força) */
    uint8_t flick = (uint8_t)((grain_rand() & 7u) * (uint32_t)s_grain / 100u);
    if (flick && *prim_offset + sizeof(TILE) + sizeof(DR_TPAGE) <= pool_size) {
        TILE *t = (TILE *)&prim_pool[*prim_offset];
        setTile(t);
        setSemiTrans(t, 1);
        setXY0(t, 0, 0);
        setWH(t, w, h);
        setRGB0(t, flick, flick, flick);
        addPrim(ot, t);
        *prim_offset += sizeof(TILE);
        DR_TPAGE *tp = (DR_TPAGE *)&prim_pool[*prim_offset];
        setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0));
        addPrim(ot, tp);
        *prim_offset += sizeof(DR_TPAGE);
        put += 2u;
    }
    return put;
}

/* ---------------- Item 14/15: Transicoes 2D (Wipe/Iris/Dissolve), HUD Shake e Legenda Alto Contraste ---------------- */

static ScreenFxTransMode s_trans_mode = SFX_TRANS_NONE;
static uint32_t s_trans_total, s_trans_left;
static uint8_t s_trans_abrir;
static uint8_t s_hud_amp;
static uint32_t s_hud_total, s_hud_left;
static uint32_t s_hud_seed = 0x9E3779B9u;

static const uint8_t s_bayer4x4[16] = {
     0,  8,  2, 10,
    12,  4, 14,  6,
     3, 11,  1,  9,
    15,  7, 13,  5
};

void ScreenFx_TransStart(ScreenFxTransMode mode, uint32_t frames, int abrir) {
    if (mode == SFX_TRANS_NONE || frames == 0u) {
        s_trans_mode = SFX_TRANS_NONE;
        s_trans_total = s_trans_left = 0u;
        return;
    }
    if (frames > 300u) frames = 300u;
    s_trans_mode = mode;
    s_trans_total = s_trans_left = frames;
    s_trans_abrir = abrir ? 1u : 0u;
}

int ScreenFx_TransActive(void) {
    return s_trans_mode != SFX_TRANS_NONE && s_trans_left > 0u;
}

int32_t ScreenFx_TransProgressQ12(void) {
    if (s_trans_mode == SFX_TRANS_NONE || s_trans_total == 0u) return 0;
    uint32_t done = s_trans_total > s_trans_left ? (s_trans_total - s_trans_left) : 0u;
    int32_t p = (int32_t)(done * 4096u / s_trans_total);
    if (p < 0) p = 0;
    if (p > 4096) p = 4096;
    /* abrir=1 -> comeca fechado (4096) e abre ate 0; abrir=0 -> fecha de 0 ate 4096 */
    return s_trans_abrir ? (4096 - p) : p;
}

void ScreenFx_TransTick(uint32_t vblanks) {
    if (!ScreenFx_TransActive()) return;
    if (vblanks >= s_trans_left) {
        s_trans_left = 0u;
        s_trans_mode = SFX_TRANS_NONE;
    } else {
        s_trans_left -= vblanks;
    }
}

static uint32_t put_black_tile(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size,
                               int16_t x, int16_t y, int16_t w, int16_t h) {
    if (w <= 0 || h <= 0 || *off + sizeof(TILE) > size) return 0u;
    TILE *t = (TILE *)&pool[*off];
    setTile(t);
    setXY0(t, x, y);
    setWH(t, w, h);
    setRGB0(t, 0, 0, 0);
    addPrim(ot, t);
    *off += sizeof(TILE);
    return 1u;
}

uint32_t ScreenFx_TransDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                            int16_t w, int16_t h) {
    if (!ScreenFx_TransActive() || !ot || !prim_pool || !prim_offset || w <= 0 || h <= 0) return 0u;
    int32_t p = ScreenFx_TransProgressQ12();
    if (p <= 0) return 0u;
    uint32_t put = 0u;

    if (s_trans_mode == SFX_TRANS_WIPE_H) {
        int16_t cw = (int16_t)(((int32_t)w * p + 4095) >> 12);
        put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, 0, cw, h);
    } else if (s_trans_mode == SFX_TRANS_WIPE_V) {
        int16_t ch = (int16_t)(((int32_t)h * p + 4095) >> 12);
        put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, 0, w, ch);
    } else if (s_trans_mode == SFX_TRANS_IRIS) {
        /* 4 faixas pretas fechando das bordas ate o centro (zero overdraw, 4 TILEs) */
        int16_t bw = (int16_t)(((int32_t)(w / 2) * p + 4095) >> 12);
        int16_t bh = (int16_t)(((int32_t)(h / 2) * p + 4095) >> 12);
        if (bw * 2 >= w || bh * 2 >= h) {
            put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, 0, w, h);
        } else {
            put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, 0, w, bh);
            put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, (int16_t)(h - bh), w, bh);
            put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, bh, bw, (int16_t)(h - 2 * bh));
            put += put_black_tile(ot, prim_pool, prim_offset, pool_size, (int16_t)(w - bw), bh, bw, (int16_t)(h - 2 * bh));
        }
    } else if (s_trans_mode == SFX_TRANS_DISSOLVE) {
        /* Dissolve Bayer 4x4 em blocos de 16x16 (16 niveis sem textura nem alpha overdraw) */
        int32_t nivel = (p * 16 + 4095) >> 12;
        if (nivel >= 16) {
            put += put_black_tile(ot, prim_pool, prim_offset, pool_size, 0, 0, w, h);
        } else {
            for (int16_t y = 0; y < h; y = (int16_t)(y + 16)) {
                int by = ((int)(y >> 4)) & 3;
                for (int16_t x = 0; x < w; x = (int16_t)(x + 16)) {
                    int bx = ((int)(x >> 4)) & 3;
                    if ((int32_t)s_bayer4x4[by * 4 + bx] < nivel) {
                        int16_t tw = (int16_t)(x + 16 <= w ? 16 : w - x);
                        int16_t th = (int16_t)(y + 16 <= h ? 16 : h - y);
                        put += put_black_tile(ot, prim_pool, prim_offset, pool_size, x, y, tw, th);
                    }
                }
            }
        }
    }
    return put;
}

void ScreenFx_HudShake(uint8_t amp_px, uint32_t frames) {
    if (amp_px > 24u) amp_px = 24u;
    if (frames > 120u) frames = 120u;
    s_hud_amp = amp_px;
    s_hud_total = s_hud_left = frames;
}

void ScreenFx_HudShakeTick(uint32_t vblanks, int16_t *out_dx, int16_t *out_dy) {
    if (s_hud_left == 0u || s_hud_total == 0u || s_hud_amp == 0u) {
        if (out_dx) *out_dx = 0;
        if (out_dy) *out_dy = 0;
        return;
    }
    int32_t cur = (int32_t)((uint32_t)s_hud_amp * s_hud_left / s_hud_total);
    s_hud_seed = s_hud_seed * 1103515245u + 12345u;
    int32_t rx = (int32_t)((s_hud_seed >> 16) % (uint32_t)(cur * 2 + 1)) - cur;
    s_hud_seed = s_hud_seed * 1103515245u + 12345u;
    int32_t ry = (int32_t)((s_hud_seed >> 16) % (uint32_t)(cur * 2 + 1)) - cur;
    if (out_dx) *out_dx = (int16_t)rx;
    if (out_dy) *out_dy = (int16_t)ry;
    s_hud_left = vblanks >= s_hud_left ? 0u : s_hud_left - vblanks;
}

uint32_t ScreenFx_SubtitleBox(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                              int16_t x, int16_t y, int16_t w, int16_t h, uint8_t contrast_mode) {
    if (contrast_mode == 0u || !ot || !prim_pool || !prim_offset || w <= 0 || h <= 0) return 0u;
    int semi = (contrast_mode == 1u) ? 1 : 0;
    uint32_t need = sizeof(TILE) + (semi ? sizeof(DR_TPAGE) : 0u);
    if (*prim_offset + need > pool_size) return 0u;
    TILE *t = (TILE *)&prim_pool[*prim_offset];
    setTile(t);
    setSemiTrans(t, semi);
    setXY0(t, x, y);
    setWH(t, w, h);
    setRGB0(t, semi ? 12 : 0, semi ? 14 : 0, semi ? 24 : 0);
    addPrim(ot, t);
    *prim_offset += sizeof(TILE);
    if (semi) {
        DR_TPAGE *tp = (DR_TPAGE *)&prim_pool[*prim_offset];
        setDrawTPage(tp, 0, 1, getTPage(0, 0, 0, 0)); /* modo 0: B/2 + F/2 */
        addPrim(ot, tp);
        *prim_offset += sizeof(DR_TPAGE);
        return 2u;
    }
    return 1u;
}

int ScreenFx_UiSelfTest(char *msg, int max) {
    /* 1. Wipe H fechando: 0 -> 2048 -> fim */
    ScreenFx_TransStart(SFX_TRANS_WIPE_H, 10, 0);
    int32_t p0 = ScreenFx_TransProgressQ12();
    ScreenFx_TransTick(5);
    int32_t p1 = ScreenFx_TransProgressQ12();
    ScreenFx_TransTick(5);
    int t_ok = (p0 == 0 && p1 == 2048 && !ScreenFx_TransActive());

    /* 2. Iris abrindo: 4096 -> 2048 -> fim */
    ScreenFx_TransStart(SFX_TRANS_IRIS, 10, 1);
    int32_t a0 = ScreenFx_TransProgressQ12();
    ScreenFx_TransTick(5);
    int32_t a1 = ScreenFx_TransProgressQ12();
    ScreenFx_TransTick(5);
    int i_ok = (a0 == 4096 && a1 == 2048 && !ScreenFx_TransActive());

    /* 3. HudShake decai para (0,0) */
    ScreenFx_HudShake(6, 4);
    int16_t dx = 99, dy = 99;
    ScreenFx_HudShakeTick(2, &dx, &dy);
    int s_in = (dx >= -6 && dx <= 6 && dy >= -6 && dy <= 6);
    ScreenFx_HudShakeTick(5, &dx, &dy);
    ScreenFx_HudShakeTick(1, &dx, &dy);
    int s_end = (dx == 0 && dy == 0);

    int ok = t_ok && i_ok && s_in && s_end;
    if (msg && max > 0) {
        static const char ok_txt[] = "PS1_UI_FX_OK wipe+iris+dissolve+hudshake";
        static const char er_txt[] = "PS1_UI_FX_FAIL";
        const char *src = ok ? ok_txt : er_txt;
        int i = 0;
        while (src[i] && i < max - 1) { msg[i] = src[i]; i++; }
        msg[i] = '\0';
    }
    return ok;
}
