/**
 * ==============================================================================
 * PS1 ENGINE - TELA DE BOOT DA BIOS DA ENGINE (VEKTOR 32 CLEAN-ROOM)
 * ==============================================================================
 */

#include "bios_boot.h"
#include "ps1_opt.h"
#include "ps1_libgte.h"
#include "screen.h"
#include <stdio.h>
#include <string.h>

static uint8_t bb_clamp_u8(int32_t v) {
    return (uint8_t)(v < 0 ? 0 : (v > 255 ? 255 : v));
}

static void bb_draw_frame(BiosBootCtx *ctx, const char *label, uint8_t fade_black, int16_t scale_q12) {
    if (!ctx || !ctx->active || !ctx->active_buf) return;
    int buf = *ctx->active_buf;
    uint32_t *ot = ctx->ot[buf];
    uint8_t *pool = ctx->pool[buf];
    uint32_t off = 0u;
    int16_t sw = ctx->screen_w;
    int16_t sh = ctx->screen_h;
    int16_t cx = (int16_t)(sw / 2);
    int16_t cy = (int16_t)(sh / 2 - 16);

    ClearOTagR(ot, (int)ctx->ot_len);

    /* Camada 1: Fundo clássico marfim/prata 32-bit em degradê suave (slot mais fundo da OT) */
    if (off + sizeof(POLY_G4) <= ctx->pool_size) {
        POLY_G4 *bg = (POLY_G4 *)(pool + off);
        setPolyG4(bg);
        setXY4(bg, 0, 0, sw, 0, 0, sh, sw, sh);
        setRGB0(bg, 234, 236, 244);
        setRGB1(bg, 224, 228, 240);
        setRGB2(bg, 198, 206, 224);
        setRGB3(bg, 186, 196, 218);
        addPrim(ot + (ctx->ot_len - 1u), bg);
        off += (uint32_t)sizeof(POLY_G4);
    }

    /* Emblema prismático Vektor 32 com rotação leve em Q12 (ZERO formas/nomes da Sony) */
    int32_t ang = (int32_t)(ctx->frame * 26u) & 4095;
    int32_t tilt = (isin(ang) * 180) >> 12; /* balanço sutil em perspectiva */
    int32_t rx = (34 * scale_q12) >> 12;
    int32_t ry = (38 * scale_q12) >> 12;
    int32_t ix = (14 * scale_q12) >> 12;
    int32_t iy = (16 * scale_q12) >> 12;
    int16_t px_top_x = (int16_t)(cx + (tilt >> 4));
    int16_t px_top_y = (int16_t)(cy - ry);
    int16_t px_bot_x = (int16_t)(cx - (tilt >> 4));
    int16_t px_bot_y = (int16_t)(cy + ry);
    int16_t px_l_x   = (int16_t)(cx - rx);
    int16_t px_r_x   = (int16_t)(cx + rx);
    int16_t px_mid_y = cy;

    /* Sombra suave projetada abaixo do emblema */
    if (off + sizeof(POLY_G4) <= ctx->pool_size) {
        POLY_G4 *shd = (POLY_G4 *)(pool + off);
        int16_t sy = (int16_t)(cy + ry + 10);
        setPolyG4(shd);
        setXY4(shd, (int16_t)(cx - rx + 6), sy, (int16_t)(cx + rx - 6), sy,
               (int16_t)(cx - rx + 14), (int16_t)(sy + 6), (int16_t)(cx + rx - 14), (int16_t)(sy + 6));
        setRGB0(shd, 168, 176, 196);
        setRGB1(shd, 168, 176, 196);
        setRGB2(shd, 186, 194, 214);
        setRGB3(shd, 186, 194, 214);
        addPrim(ot + (ctx->ot_len - 2u), shd);
        off += (uint32_t)sizeof(POLY_G4);
    }

    /* Faceta esquerda (cobalto real -> azul celeste) */
    if (off + sizeof(POLY_G3) <= ctx->pool_size) {
        POLY_G3 *f0 = (POLY_G3 *)(pool + off);
        setPolyG3(f0);
        setXY3(f0, px_top_x, px_top_y, px_l_x, px_mid_y, cx, (int16_t)(cy + (iy >> 1)));
        setRGB0(f0, 28, 92, 224);
        setRGB1(f0, 14, 48, 148);
        setRGB2(f0, 62, 152, 248);
        addPrim(ot + 6u, f0);
        off += (uint32_t)sizeof(POLY_G3);
    }

    /* Faceta direita (rubi carmesim -> laranja âmbar) */
    if (off + sizeof(POLY_G3) <= ctx->pool_size) {
        POLY_G3 *f1 = (POLY_G3 *)(pool + off);
        setPolyG3(f1);
        setXY3(f1, px_top_x, px_top_y, cx, (int16_t)(cy + (iy >> 1)), px_r_x, px_mid_y);
        setRGB0(f1, 222, 46, 58);
        setRGB1(f1, 246, 166, 36);
        setRGB2(f1, 142, 20, 38);
        addPrim(ot + 6u, f1);
        off += (uint32_t)sizeof(POLY_G3);
    }

    /* Base inferior esquerda/direita fechando o cristal 3D */
    if (off + sizeof(POLY_G3) * 2u <= ctx->pool_size) {
        POLY_G3 *f2 = (POLY_G3 *)(pool + off);
        setPolyG3(f2);
        setXY3(f2, px_l_x, px_mid_y, px_bot_x, px_bot_y, cx, (int16_t)(cy + (iy >> 1)));
        setRGB0(f2, 18, 56, 164);
        setRGB1(f2, 16, 38, 108);
        setRGB2(f2, 86, 178, 250);
        addPrim(ot + 6u, f2);
        off += (uint32_t)sizeof(POLY_G3);

        POLY_G3 *f3 = (POLY_G3 *)(pool + off);
        setPolyG3(f3);
        setXY3(f3, px_r_x, px_mid_y, cx, (int16_t)(cy + (iy >> 1)), px_bot_x, px_bot_y);
        setRGB0(f3, 164, 26, 44);
        setRGB1(f3, 242, 182, 46);
        setRGB2(f3, 108, 18, 30);
        addPrim(ot + 6u, f3);
        off += (uint32_t)sizeof(POLY_G3);
    }

    /* Núcleo dourado central em V (chevron Vektor) */
    if (off + sizeof(POLY_G4) <= ctx->pool_size) {
        POLY_G4 *v = (POLY_G4 *)(pool + off);
        setPolyG4(v);
        setXY4(v, (int16_t)(cx - ix), (int16_t)(cy - iy + 4),
                  (int16_t)(cx + ix), (int16_t)(cy - iy + 4),
                  cx, (int16_t)(cy + iy + 6),
                  cx, (int16_t)(cy + iy));
        setRGB0(v, 252, 224, 96);
        setRGB1(v, 248, 198, 54);
        setRGB2(v, 224, 118, 18);
        setRGB3(v, 255, 244, 180);
        addPrim(ot + 4u, v);
        off += (uint32_t)sizeof(POLY_G4);
    }

    /* Faixa discreta de progresso na parte inferior */
    {
        int16_t bw = 180;
        int16_t bx = (int16_t)((sw - bw) / 2);
        int16_t by = (int16_t)(sh - 34);
        int16_t fill_w = (int16_t)((bw - 4) * ctx->pct / 100);
        if (off + sizeof(POLY_F4) * 2u <= ctx->pool_size) {
            POLY_F4 *bar_bg = (POLY_F4 *)(pool + off);
            setPolyF4(bar_bg);
            setXY4(bar_bg, bx, by, (int16_t)(bx + bw), by, bx, (int16_t)(by + 7), (int16_t)(bx + bw), (int16_t)(by + 7));
            setRGB0(bar_bg, 148, 156, 176);
            addPrim(ot + 5u, bar_bg);
            off += (uint32_t)sizeof(POLY_F4);

            if (fill_w > 0) {
                POLY_F4 *bar_fg = (POLY_F4 *)(pool + off);
                setPolyF4(bar_fg);
                setXY4(bar_fg, (int16_t)(bx + 2), (int16_t)(by + 2),
                       (int16_t)(bx + 2 + fill_w), (int16_t)(by + 2),
                       (int16_t)(bx + 2), (int16_t)(by + 5),
                       (int16_t)(bx + 2 + fill_w), (int16_t)(by + 5));
                setRGB0(bar_fg, 32, 96, 218);
                addPrim(ot + 4u, bar_fg);
                off += (uint32_t)sizeof(POLY_F4);
            }
        }
    }

    /* Texto BIOS limpo sem marcas da Sony */
    FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n      VEKTOR 32  OPEN SYSTEM BIOS\n");
    FntPrint(-1, "       32-BIT RISC CONSOLE ENGINE\n");
    if (label && label[0]) {
        FntPrint(-1, "\n          %-22s %3u%%\n", label, (unsigned)ctx->pct);
    }

    /* Fade subtrativo no slot 0 (cobre fundo + logo suavemente na entrada/saída) */
    if (fade_black > 0 && off + sizeof(POLY_F4) + sizeof(DR_TPAGE) <= ctx->pool_size) {
        POLY_F4 *fd = (POLY_F4 *)(pool + off);
        setPolyF4(fd);
        setSemiTrans(fd, 1);
        setRGB0(fd, fade_black, fade_black, fade_black);
        setXY4(fd, 0, 0, sw, 0, 0, sh, sw, sh);
        addPrim(ot, fd);
        off += (uint32_t)sizeof(POLY_F4);

        DR_TPAGE *tp = (DR_TPAGE *)(pool + off);
        setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0)); /* B - F (escurece limpo) */
        addPrim(ot, tp);
    }

    DrawSync(0);
    VSync(0);
    PutDispEnv(&ctx->disp[buf]);
    setRGB0(&ctx->draw[buf], 12, 14, 22);
    Screen_PutDrawEnv(&ctx->draw[buf]);
    DrawOTag(ot + (ctx->ot_len - 1u));
    FntFlush(-1);
    *ctx->active_buf = (uint8_t)(buf ^ 1);
    ctx->frame++;
}

void BiosBoot_Begin(BiosBootCtx *ctx, DISPENV *disp0, DRAWENV *draw0,
                    uint32_t *ot0, uint32_t *ot1, uint32_t ot_len,
                    uint8_t *pool0, uint8_t *pool1, uint32_t pool_size,
                    uint8_t *active_buf, int16_t w, int16_t h, int (*skip_fn)(void)) {
    if (!ctx) return;
    memset(ctx, 0, sizeof(*ctx));
    ctx->disp = disp0;
    ctx->draw = draw0;
    ctx->ot[0] = ot0;
    ctx->ot[1] = ot1;
    ctx->ot_len = ot_len;
    ctx->pool[0] = pool0;
    ctx->pool[1] = pool1;
    ctx->pool_size = pool_size;
    ctx->active_buf = active_buf;
    ctx->screen_w = w;
    ctx->screen_h = h;
    ctx->pct = 6u;
    ctx->active = 1u;
    ctx->skip_fn = skip_fn;

    /* Fade-in curto e zoom suave do emblema (8 quadros ~133ms: responde na hora ao ligar) */
    for (int i = 0; i < 8; i++) {
        uint8_t fade = bb_clamp_u8(220 - i * 30);
        int16_t scale = (int16_t)(2400 + i * 240);
        bb_draw_frame(ctx, "INICIALIZANDO HARDWARE", fade, scale);
    }
}

void BiosBoot_Step(BiosBootCtx *ctx, const char *stage_label, uint8_t pct) {
    if (!ctx || !ctx->active) return;
    if (pct > 100u) pct = 100u;
    if (pct > ctx->pct) ctx->pct = pct;
    bb_draw_frame(ctx, stage_label, 0u, 4096);
}

int BiosBoot_Finish(BiosBootCtx *ctx, int autotest_fast) {
    if (!ctx || !ctx->active) return 0;
    ctx->pct = 100u;
    bb_draw_frame(ctx, "SISTEMA PRONTO", 0u, 4096);

    /* Autoteste de hardware: lê de volta 4x4 pixels do centro (emblema) e do canto (fundo claro) */
    int non_black = 0;
    {
        int shown = *ctx->active_buf ^ 1;
        const RECT *clip = &ctx->draw[shown].clip;
        uint16_t pix_mid[16] PS1_ALIGNED4;
        uint16_t pix_bg[16] PS1_ALIGNED4;
        RECT rm = { (int16_t)(clip->x + ctx->screen_w / 2 - 2), (int16_t)(clip->y + ctx->screen_h / 2 - 18), 4, 4 };
        RECT rb = { (int16_t)(clip->x + 12), (int16_t)(clip->y + 12), 4, 4 };
        DrawSync(0);
        StoreImage(&rm, (uint32_t *)pix_mid);
        StoreImage(&rb, (uint32_t *)pix_bg);
        DrawSync(0);
        for (int i = 0; i < 16; i++) {
            if ((pix_mid[i] & 0x7FFFu) != 0u || (pix_bg[i] & 0x7FFFu) != 0u) non_black++;
        }
    }

    int hold = autotest_fast ? 2 : 34;
    for (int i = 0; i < hold; i++) {
        if (ctx->skip_fn && ctx->skip_fn()) break;
        bb_draw_frame(ctx, "SISTEMA PRONTO", 0u, 4096);
    }
    int fade_steps = autotest_fast ? 4 : 12;
    for (int i = 1; i <= fade_steps; i++) {
        uint8_t fade = bb_clamp_u8((255 * i) / fade_steps);
        bb_draw_frame(ctx, "SISTEMA PRONTO", fade, 4096);
    }

    ctx->active = 0u;
    printf("PS1ENGINE:BIOSBOOT %s emblem_px=%d/16\n", non_black >= 8 ? "OK" : "FAIL", non_black);
    return non_black >= 8;
}
