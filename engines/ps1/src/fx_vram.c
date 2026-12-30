#include "fx_vram.h"
#include "screen.h"
#include "selftest_area.h"
#include <psxgpu.h>
#include <hwregs_c.h>
#include <stdio.h>
#include <string.h>

static uint8_t s_letterbox_mode;

/* Seno inteiro aproximado em Q12 (4096 = 1.0), periodo 4096 (Bhaskara 100% inteiro, zero float). */
static int16_t sin_q12(uint16_t a) {
    a &= 4095u;
    int neg = 0;
    if (a >= 2048u) {
        a -= 2048u;
        neg = 1;
    }
    int32_t x = (int32_t)a;
    int32_t p = x * (2048 - x);          /* 0..1048576 */
    int32_t p4 = p >> 4;                 /* 0..65536 (evita overflow de 32 bits em 4*p*4096) */
    int32_t den4 = (5 * 1048576 - p) >> 4; /* 262144..327680 */
    int32_t s = (16384 * p4) / den4;     /* max 1073741824 / 262144 = 4096 */
    return (int16_t)(neg ? -s : s);
}

void FxVram_SetLetterbox(uint8_t mode) {
    s_letterbox_mode = mode > FX_LETTERBOX_192 ? FX_LETTERBOX_192 : mode;
}

uint8_t FxVram_GetLetterbox(void) {
    return s_letterbox_mode;
}

uint16_t FxVram_LetterboxBarPx(uint8_t mode) {
    if (mode == FX_LETTERBOX_208) return (uint16_t)SY(16);
    if (mode == FX_LETTERBOX_192) return (uint16_t)SY(24);
    return 0u;
}

uint16_t FxVram_LetterboxActiveHeight(uint8_t mode) {
    uint16_t bar = FxVram_LetterboxBarPx(mode);
    return (uint16_t)(SCREEN_H - (bar * 2u));
}

uint32_t FxVram_EmitLetterbox(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool,
                              uint32_t *prim_offset, uint32_t pool_size,
                              int16_t draw_x, int16_t draw_y) {
    if (!ot || !prim_pool || !prim_offset || ot_length < 2u) return 0u;
    uint16_t bar = FxVram_LetterboxBarPx(s_letterbox_mode);
    if (bar == 0u || bar * 2u >= (uint16_t)SCREEN_H) return 0u;

    uint32_t off = *prim_offset;
    uint32_t need = (uint32_t)(sizeof(DR_AREA) * 2u + sizeof(TILE) * 2u);
    if (off + need > pool_size) return 0u;

    /* 1) Restringe a area de desenho da GPU durante toda a cena (slot mais distante -> desenhado primeiro!) */
    RECT inner = { draw_x, (int16_t)(draw_y + (int16_t)bar), (int16_t)SCREEN_W, (int16_t)(SCREEN_H - bar * 2u) };
    DR_AREA *da_in = (DR_AREA *)(prim_pool + off);
    setDrawArea(da_in, &inner);
    addPrim(ot + (ot_length - 1u), da_in);
    off += (uint32_t)sizeof(DR_AREA);

    /* 2) Restaura area completa e pinta barras pretas limpas no slot 0 (ultimo desenhado, cima de tudo) */
    RECT full = { draw_x, draw_y, (int16_t)SCREEN_W, (int16_t)SCREEN_H };
    DR_AREA *da_out = (DR_AREA *)(prim_pool + off);
    setDrawArea(da_out, &full);
    addPrim(ot, da_out);
    off += (uint32_t)sizeof(DR_AREA);

    TILE *top = (TILE *)(prim_pool + off);
    setTile(top);
    setRGB0(top, 0, 0, 0);
    setXY0(top, 0, 0);
    setWH(top, (int16_t)SCREEN_W, (int16_t)bar);
    addPrim(ot, top);
    off += (uint32_t)sizeof(TILE);

    TILE *bot = (TILE *)(prim_pool + off);
    setTile(bot);
    setRGB0(bot, 0, 0, 0);
    setXY0(bot, 0, (int16_t)(SCREEN_H - bar));
    setWH(bot, (int16_t)SCREEN_W, (int16_t)bar);
    addPrim(ot, bot);
    off += (uint32_t)sizeof(TILE);

    *prim_offset = off;
    return 4u;
}

int16_t FxVram_RippleOffset(uint16_t strip_idx, int16_t amp_px, uint16_t phase_4096) {
    if (amp_px == 0) return 0;
    uint16_t ang = (uint16_t)((phase_4096 + (uint32_t)strip_idx * 384u) & 4095u);
    int32_t s = (int32_t)sin_q12(ang);
    return (int16_t)((s * (int32_t)amp_px) / 4096);
}

static int rects_overlap(int16_t ax, int16_t ay, uint16_t aw, uint16_t ah,
                         int16_t bx, int16_t by, uint16_t bw, uint16_t bh) {
    if (ax + (int32_t)aw <= bx || bx + (int32_t)bw <= ax) return 0;
    if (ay + (int32_t)ah <= by || by + (int32_t)bh <= ay) return 0;
    return 1;
}

/* Copia VRAM->VRAM sincrona via GP0(80h) com espera limitada em GP1 bit 26 (sem depender de GPU IRQ). */
static int gpu_wait_cmd_ready(void) {
    for (uint32_t t = 0; t < 200000u; t++) {
        if (GPU_GP1 & (1u << 26)) return 1;
    }
    return 0;
}

static int gpu_move_rect_sync(int16_t sx, int16_t sy, int16_t dx, int16_t dy, uint16_t w, uint16_t h) {
    if (!gpu_wait_cmd_ready()) return 0;
    GPU_GP0 = 0x80000000u;
    GPU_GP0 = ((uint32_t)(uint16_t)sx) | ((uint32_t)(uint16_t)sy << 16);
    GPU_GP0 = ((uint32_t)(uint16_t)dx) | ((uint32_t)(uint16_t)dy << 16);
    GPU_GP0 = ((uint32_t)w) | ((uint32_t)h << 16);
    return gpu_wait_cmd_ready();
}

int FxVram_MoveImageRipple(int16_t src_x, int16_t src_y,
                           int16_t dst_x, int16_t dst_y,
                           uint16_t w, uint16_t h,
                           uint16_t strip_h, int16_t amp_px, uint16_t phase_4096) {
    if (w == 0u || h == 0u || strip_h == 0u) return 0;
    if (src_x < 0 || src_y < 0 || dst_x < 0 || dst_y < 0) return 0;
    int16_t max_amp = amp_px < 0 ? (int16_t)(-amp_px) : amp_px;
    if (src_x + (int32_t)w > 1024 || src_y + (int32_t)h > 512) return 0;
    if (dst_x - (int32_t)max_amp < 0 || dst_x + (int32_t)w + (int32_t)max_amp > 1024) return 0;
    if (dst_y + (int32_t)h > 512) return 0;
    /* Regra anti-travamento/corrupcao na VRAM do PS1: origem e destino nao podem se sobrepor */
    if (rects_overlap(src_x, src_y, w, h, (int16_t)(dst_x - max_amp), dst_y, (uint16_t)(w + max_amp * 2), h)) {
        return 0;
    }

    DrawSync(0);
    int strips = 0;
    for (uint16_t y = 0u; y < h; y = (uint16_t)(y + strip_h)) {
        uint16_t ch = (uint16_t)(h - y);
        if (ch > strip_h) ch = strip_h;
        int16_t dx = FxVram_RippleOffset((uint16_t)strips, amp_px, phase_4096);
        if (!gpu_move_rect_sync(src_x, (int16_t)(src_y + (int16_t)y),
                                (int16_t)(dst_x + dx), (int16_t)(dst_y + (int16_t)y),
                                w, ch)) {
            break;
        }
        strips++;
    }
    return strips;
}

int FxVram_LetterboxSelfTest(char *msg, int max) {
    uint8_t prev = FxVram_GetLetterbox();
    uint32_t *ot = g_SelfTestOt;
    uint8_t *pool = (uint8_t *)g_SelfTestReadback;
    int bad = 0;

    FxVram_SetLetterbox(FX_LETTERBOX_OFF);
    uint16_t h0 = FxVram_LetterboxActiveHeight(FX_LETTERBOX_OFF);
    uint16_t h1 = FxVram_LetterboxActiveHeight(FX_LETTERBOX_208);
    uint16_t h2 = FxVram_LetterboxActiveHeight(FX_LETTERBOX_192);
    if (h0 != (uint16_t)SCREEN_H || h1 >= h0 || h2 >= h1) bad++;

    ClearOTagR(ot, 64);
    uint32_t off = 0u;
    uint32_t n0 = FxVram_EmitLetterbox(ot, 64, pool, &off, sizeof(g_SelfTestReadback), 0, 0);
    if (n0 != 0u) bad++;

    FxVram_SetLetterbox(FX_LETTERBOX_208);
    uint32_t e_last = ot[63], e_zero = ot[0];
    uint32_t n1 = FxVram_EmitLetterbox(ot, 64, pool, &off, sizeof(g_SelfTestReadback), 0, 0);
    if (n1 != 4u || ot[63] == e_last || ot[0] == e_zero) bad++;

    FxVram_SetLetterbox(FX_LETTERBOX_192);
    uint32_t n2 = FxVram_EmitLetterbox(ot, 64, pool, &off, sizeof(g_SelfTestReadback), 0, 0);
    if (n2 != 4u) bad++;

    FxVram_SetLetterbox(99u);
    if (FxVram_GetLetterbox() != FX_LETTERBOX_192) bad++;

    FxVram_SetLetterbox(prev);
    if (msg) {
        snprintf(msg, (size_t)max, "h=(%u,%u,%u) prims=%u,%u bytes=%u bad=%d",
                 (unsigned)h0, (unsigned)h1, (unsigned)h2, (unsigned)n1, (unsigned)n2, (unsigned)off, bad);
    }
    return bad == 0;
}

int FxVram_MoveImageSelfTest(char *msg, int max) {
    int bad = 0;
    /* Sobreposicao deve ser recusada (0 faixas) */
    int ov = FxVram_MoveImageRipple(640, 256, 644, 256, 32, 16, 4, 2, 0);
    if (ov != 0) bad++;
    /* Fora da VRAM 1024x512 deve ser recusado */
    int oob = FxVram_MoveImageRipple(1000, 256, 700, 256, 64, 16, 4, 2, 0);
    if (oob != 0) bad++;

    /* Prepara padrao de teste em area segura fora do framebuffer (x=768,y=480) e copia para (x=832,y=480) */
    static uint16_t src_px[16 * 8] __attribute__((aligned(4)));
    static uint16_t dst_px[16 * 8] __attribute__((aligned(4)));
    for (int i = 0; i < 16 * 8; i++) src_px[i] = (uint16_t)(0x7C00u | (uint16_t)(i & 31)); /* azul+variacao */
    memset(dst_px, 0, sizeof(dst_px));
    RECT r_src = { 768, 480, 16, 8 };
    RECT r_dst = { 832, 480, 16, 8 };
    DrawSync(0);
    LoadImage(&r_src, (const uint32_t *)src_px);
    DrawSync(0);
    LoadImage(&r_dst, (const uint32_t *)dst_px);
    DrawSync(0);

    /* Copia com amp=0 para verificar integridade exata dos pixels */
    int st0 = FxVram_MoveImageRipple(768, 480, 832, 480, 16, 8, 4, 0, 0);
    DrawSync(0);
    StoreImage(&r_dst, (uint32_t *)dst_px);
    DrawSync(0);
    int eq = (memcmp(src_px, dst_px, sizeof(src_px)) == 0);
    if (st0 != 2 || !eq) bad++;

    /* Verifica amplitude senoidal (fase 1024 ~ 90 graus -> offset == amp_px) */
    int16_t o_sin = FxVram_RippleOffset(0, 4, 1024);
    int16_t o_neg = FxVram_RippleOffset(0, 4, 3072);
    if (o_sin < 3 || o_neg > -3) bad++;

    if (msg) {
        snprintf(msg, (size_t)max, "ov=%d oob=%d st=%d eq=%d px=%04X/%04X sin=%d,%d bad=%d",
                 ov, oob, st0, eq, (unsigned)src_px[0], (unsigned)dst_px[0], (int)o_sin, (int)o_neg, bad);
    }
    return bad == 0;
}
