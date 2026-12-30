/* projects/MeuJogoPS1/src/font.c — fontes e títulos (ver font.h). */
#include "font.h"
#include "lang.h"
#include "screen_config.h"
#include <stdio.h>
#include <string.h>
#include <psxgpu.h>
#include <psxapi.h>
#include "assets.h"
#include "scene_manager.h"
#include "tim_check.h"

#define FONT_MAX 8

static bool     s_loaded[FONT_MAX];
static uint16_t s_tpage[FONT_MAX];
static uint16_t s_clut[FONT_MAX];
static uint8_t  s_u0[FONT_MAX], s_v0[FONT_MAX];

void Font_Init(void) {
    uint8_t *buf = SceneManager_ArenaBuffer(ARENA_A); /* livre: a 1ª sala ainda não carregou */
    for (uint32_t i = 0; i < g_FontCount && i < FONT_MAX; i++) {
        const GameFont *f = &g_Fonts[i];
        s_loaded[i] = false;
        int size = Assets_ReadCdFile(f->cd_path, buf, SCENE_ARENA_SIZE);
        /* AU3 (16/11/2026, PS1-A03-ERR-005): a fonte é uma TIM de 4 bits com paleta, conferida pela tim_check.h (antes só
         * o tamanho mínimo: um bloco maior que o arquivo lia além do que foi lido) */
        TimInfo ti;
        if (size < 44 || !Tim_Check(buf, (uint32_t)size, &ti) || ti.mode != 0u || !ti.has_clut) {
            printf("PS1ENGINE:FONTLOAD FAIL %s (%d)\n", f->cd_path, size);
            continue;
        }
        RECT cr = { ti.clut_x, ti.clut_y, ti.clut_w, ti.clut_h };
        LoadImage(&cr, ti.clut);
        RECT pr = { ti.pix_x, ti.pix_y, ti.pix_w, ti.pix_h };
        LoadImage(&pr, ti.pix);
        DrawSync(0);
        s_tpage[i] = (uint16_t)getTPage(0, 0, pr.x, pr.y);
        s_clut[i] = (uint16_t)getClut(cr.x, cr.y);
        s_u0[i] = (uint8_t)((pr.x & 63) * 4);
        s_v0[i] = (uint8_t)(pr.y & 255);
        s_loaded[i] = true;
        printf("PS1ENGINE:FONTLOAD OK %s img=%d,%d %dx%d clut=%d,%d letras=%u\n", f->id, pr.x, pr.y, pr.w * 4, pr.h, cr.x, cr.y,
               (unsigned)f->glyph_count);
    }
}

static const TextStyle *style_of(int style) {
    if (style < 0 || (uint32_t)style >= g_TextStyleCount) return NULL;
    return &g_TextStyles[style];
}

static bool style_ready(const TextStyle *st) {
    return st && st->font < g_FontCount && st->font < FONT_MAX && s_loaded[st->font];
}

bool Text_StyleReady(int style) { return style_ready(style_of(style)); }

int Text_UseStyle(int use) {
    if (use < 0 || use >= TEXT_USE_COUNT) return -1;
    int s = g_TextUse[use];
    return Text_StyleReady(s) ? s : -1;
}

uint32_t Text_NowMs(void) {
    uint32_t hz = GetVideoMode() == MODE_PAL ? 50u : 60u;
    return (uint32_t)VSync(-1) * 1000u / hz;
}

/* ---- UTF-8 ---- */

/* próximo código do texto (0 no fim); só lê 1 a 3 bytes (o atlas vai até U+FFFF) */
static uint32_t next_code(const char **p) {
    const uint8_t *s = (const uint8_t *)*p;
    uint32_t c = s[0];
    if (c == 0) return 0;
    if (c < 0x80u) {
        *p += 1;
        return c;
    }
    if ((c & 0xE0u) == 0xC0u && (s[1] & 0xC0u) == 0x80u) {
        *p += 2;
        return ((c & 0x1Fu) << 6) | (s[1] & 0x3Fu);
    }
    if ((c & 0xF0u) == 0xE0u && (s[1] & 0xC0u) == 0x80u && (s[2] & 0xC0u) == 0x80u) {
        *p += 3;
        return ((c & 0x0Fu) << 12) | ((s[1] & 0x3Fu) << 6) | (s[2] & 0x3Fu);
    }
    *p += 1; /* byte solto: pula */
    return '?';
}

/* U+00C0..U+00FF sem acento (o mesmo que FormD + tirar as marcas do Studio; sem decomposição = '?') */
static const char s_fold[65] = "AAAAAA?CEEEEIIII?NOOOOO??UUUUY??aaaaaa?ceeeeiiii?nooooo??uuuuy?y";

const char *Text_Ascii(const char *utf8) {
    static char bufs[8][96];
    static uint32_t next;
    char *out = bufs[next++ & 7u];
    uint32_t n = 0;
    const char *p = utf8 ? Lang_Text(utf8) : ""; /* E3: no idioma escolhido */
    uint32_t c;
    while ((c = next_code(&p)) != 0 && n < sizeof(bufs[0]) - 1u) {
        if (c < 0x20u && c != '\n') continue; /* F42: os códigos das tags do diálogo não aparecem */
        if (c >= 0x20u && c <= 0x7Eu) out[n++] = (char)c;
        else if (c == '\n') out[n++] = '\n';
        else if (c >= 0xC0u && c <= 0xFFu) out[n++] = s_fold[c - 0xC0u];
        else out[n++] = '?';
    }
    out[n] = 0;
    return out;
}

/* ---- medidas (iguais a FontAtlas.LineWidth) ---- */

static const FontGlyph *find_glyph(const GameFont *f, uint32_t code) {
    int lo = 0, hi = (int)f->glyph_count - 1;
    while (lo <= hi) {
        int mid = (lo + hi) / 2;
        uint32_t c = f->glyphs[mid].code;
        if (c == code) return &f->glyphs[mid];
        if (c < code) lo = mid + 1;
        else hi = mid - 1;
    }
    return NULL;
}

static const FontGlyph *glyph_or_question(const GameFont *f, uint32_t code) {
    const FontGlyph *g = find_glyph(f, code);
    return g ? g : find_glyph(f, '?');
}

/* largura da linha que começa em p (até '\n' ou o fim) */
static int line_width(const GameFont *f, const TextStyle *st, const char *p) {
    int w = 0;
    uint32_t c;
    while ((c = next_code(&p)) != 0 && c != '\n') {
        if (c < 0x20u) continue; /* F42: os códigos das tags não têm largura */
        const FontGlyph *g = glyph_or_question(f, c);
        w += (g ? g->adv : 0) + st->letter;
    }
    return w * st->scale;
}

static int line_step(const GameFont *f, const TextStyle *st) {
    int s = ((int)f->line_h + st->line) * st->scale;
    return s > 0 ? s : 1;
}

int Text_LineStep(int style) {
    const TextStyle *st = style_of(style);
    if (!style_ready(st)) return 8;
    return line_step(&g_Fonts[st->font], st);
}

int Text_Measure(int style, const char *utf8) {
    const TextStyle *st = style_of(style);
    if (!style_ready(st) || !utf8) return 0;
    const GameFont *f = &g_Fonts[st->font];
    int best = 0;
    const char *p = utf8;
    for (;;) {
        int w = line_width(f, st, p);
        if (w > best) best = w;
        const char *nl = strchr(p, '\n');
        if (!nl) break;
        p = nl + 1;
    }
    return best;
}

int Text_Height(int style, const char *utf8) {
    const TextStyle *st = style_of(style);
    if (!style_ready(st) || !utf8) return 0;
    int lines = 1;
    for (const char *p = utf8; *p; p++) if (*p == '\n') lines++;
    return lines * line_step(&g_Fonts[st->font], st);
}

/* ---- desenho ---- */

/* onda: 16 passos de 40 ms, 2 passos por letra */
static const int8_t s_wave[16] = { 0, 1, 2, 2, 3, 2, 2, 1, 0, -1, -2, -2, -3, -2, -2, -1 };

typedef struct {
    uint32_t *ot;
    uint8_t *pool;
    uint32_t *offset;
    uint32_t size;
    uint16_t tpage, clut;
    uint8_t u0, v0;
} DrawCtx;

static int clampi(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

/* cor 0..255 de c1 a c2 na posição t (0..256) -> cor do vértice 0..128 (128 = a cor do atlas) */
static uint8_t vcol(int c1, int c2, int t, int fade) {
    int c = c1 + (c2 - c1) * t / 256;
    c = c * fade / 256;
    return (uint8_t)(clampi(c, 0, 255) * 128 / 255);
}

static bool put_glyph(DrawCtx *d, const FontGlyph *g, int x0, int y0, int scale,
                      const uint8_t *c1, const uint8_t *c2, int line_top, int lstep, int fade) {
    if (*d->offset + sizeof(POLY_GT4) > d->size) return false;
    int u = d->u0 + g->u, v = d->v0 + g->v, w = g->w, h = g->h;
    if (u + w > 255) w = 255 - u; /* a coluna 256 não cabe no byte (é transparente: margem do atlas) */
    if (v + h > 255) h = 255 - v;
    if (w <= 0 || h <= 0) return true;
    int qw = w * scale, qh = h * scale;
    /* degradê pela posição do polígono na linha (o mesmo em todas as letras) */
    int t0 = clampi((y0 - line_top) * 256 / lstep, 0, 256), t1 = clampi((y0 + qh - line_top) * 256 / lstep, 0, 256);
    POLY_GT4 *p = (POLY_GT4 *)(d->pool + *d->offset);
    setPolyGT4(p);
    setXY4(p, x0, y0, x0 + qw, y0, x0, y0 + qh, x0 + qw, y0 + qh);
    setUV4(p, u, v, u + w, v, u, v + h, u + w, v + h);
    uint8_t r0 = vcol(c1[0], c2[0], t0, fade), g0 = vcol(c1[1], c2[1], t0, fade), b0 = vcol(c1[2], c2[2], t0, fade);
    uint8_t r1 = vcol(c1[0], c2[0], t1, fade), g1 = vcol(c1[1], c2[1], t1, fade), b1 = vcol(c1[2], c2[2], t1, fade);
    setRGB0(p, r0, g0, b0);
    setRGB1(p, r0, g0, b0);
    setRGB2(p, r1, g1, b1);
    setRGB3(p, r1, g1, b1);
    p->tpage = d->tpage;
    p->clut = d->clut;
    addPrim(d->ot, p);
    *d->offset += sizeof(POLY_GT4);
    return true;
}

int Text_DrawStyle(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                   const TextStyle *st, const char *const *lines, uint32_t count, int x, int y, uint32_t t_ms) {
    if (!style_ready(st) || !lines) return 0;
    /* E3: as linhas no idioma escolhido (sem a tradução de uma, ela sai como está) */
    const char *trad[16];
    if (count > 16u) count = 16u;
    for (uint32_t i = 0; i < count; i++) trad[i] = Lang_Text(lines[i]);
    lines = trad;
    const GameFont *f = &g_Fonts[st->font];
    DrawCtx d = { ot, pool, offset, pool_size, s_tpage[st->font], s_clut[st->font], s_u0[st->font], s_v0[st->font] };
    int scale = st->scale ? st->scale : 1;
    /* efeitos que valem para o texto todo */
    int fade = 256, max_glyphs = 0x7FFFFFFF;
    uint32_t dur = st->speed;
    switch (st->effect) {
    case TEXT_FX_FADE:
        if (!dur) dur = TEXT_FADE_MS;
        if (t_ms < dur) fade = (int)(t_ms * 256u / dur);
        break;
    case TEXT_FX_TYPE:
        max_glyphs = (int)(t_ms * (dur ? dur : TEXT_TYPE_CPS) / 1000u);
        break;
    case TEXT_FX_BLINK:
        if (!dur) dur = TEXT_BLINK_MS;
        if ((t_ms / dur) & 1u) return 0;
        break;
    case TEXT_FX_SLIDE:
        if (!dur) dur = TEXT_SLIDE_MS;
        if (t_ms < dur) y += (int)((dur - t_ms) * (uint32_t)TEXT_SLIDE_PX / dur);
        break;
    default:
        break;
    }
    const uint8_t c1s[3] = { st->r, st->g, st->b };
    const uint8_t c2s[3] = { st->gradient ? st->r2 : st->r, st->gradient ? st->g2 : st->g, st->gradient ? st->b2 : st->b };
    /* F42: os bytes 1 a 8 do texto (o \c[...] da mensagem) trocam a cor; o 1 volta à do estilo */
    static const uint8_t cores[8][3] = { { 0, 0, 0 },     { 255, 64, 64 },  { 80, 255, 80 },  { 120, 160, 255 },
                                         { 255, 240, 80 }, { 80, 240, 255 }, { 160, 160, 160 }, { 255, 160, 48 } };
    const uint8_t *c1 = c1s, *c2 = c2s;
    const uint8_t sc[3] = { st->sr, st->sg, st->sb };
    int lstep = line_step(f, st), top = y, drawn = 0, index = 0;
    for (uint32_t li = 0; li < count; li++) {
        const char *p = lines[li] ? lines[li] : "";
        for (;;) {
            int w = line_width(f, st, p);
            int pen = st->align == TEXT_ALIGN_CENTER ? x - w / 2 : (st->align == TEXT_ALIGN_RIGHT ? x - w : x);
            int base = top + f->ascent * scale;
            uint32_t c;
            c1 = c1s; /* F42: a cor de uma tag vale até o fim da linha (como no PS2) */
            c2 = c2s;
            while ((c = next_code(&p)) != 0 && c != '\n') {
                if (c < 0x20u) { /* F42: as tags: a cor (1 a 8); a pausa e a velocidade só valem na mensagem */
                    if (c >= 1u && c <= 8u) {
                        c1 = c == 1u ? c1s : cores[c - 1u];
                        c2 = c == 1u ? c2s : cores[c - 1u];
                    }
                    continue;
                }
                const FontGlyph *g = glyph_or_question(f, c);
                if (!g) continue;
                if (index >= max_glyphs) return drawn;
                if (g->w > 0) {
                    int gx = pen + g->xoff * scale, gy = base + g->yoff * scale;
                    if (st->effect == TEXT_FX_SHAKE) {
                        uint32_t hsh = (uint32_t)index * 37u + (t_ms / 60u) * 101u;
                        gx += ((int)(hsh % 3u) - 1) * scale;
                        gy += ((int)((hsh / 3u) % 3u) - 1) * scale;
                    } else if (st->effect == TEXT_FX_WAVE) {
                        gy += s_wave[(t_ms / 40u + (uint32_t)index * 2u) & 15u] * scale;
                    }
                    /* a letra antes da sombra: no mesmo índice da OT, a sombra (posta depois) é desenhada antes */
                    if (!put_glyph(&d, g, gx, gy, scale, c1, c2, top, lstep, fade)) return drawn;
                    if (st->shadow && !put_glyph(&d, g, gx + scale, gy + scale, scale, sc, sc, top, lstep, fade)) return drawn;
                    drawn++;
                }
                index++;
                pen += (g->adv + st->letter) * scale;
            }
            top += lstep;
            if (c == 0) break;
        }
    }
    return drawn;
}

int Text_DrawLines(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                   int style, const char *const *lines, uint32_t count, int x, int y, uint32_t t_ms) {
    return Text_DrawStyle(ot, pool, offset, pool_size, style_of(style), lines, count, x, y, t_ms);
}

int Text_Draw(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
              int style, const char *utf8, int x, int y, uint32_t t_ms) {
    const char *one[1] = { utf8 };
    return Text_DrawStyle(ot, pool, offset, pool_size, style_of(style), one, 1, x, y, t_ms);
}

void Text_BiosPad(int bottom) {
    int n = (SCREEN_H - 240) / 8;
    if (!bottom) n /= 2;
    for (int i = 0; i < n; i++) FntPrint(-1, "\n");
}

bool Text_DrawUse(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                  int use, const char *const *lines, uint32_t count, int y, bool center_y, uint32_t t_ms) {
    int st = Text_UseStyle(use);
    if (st < 0) return false;
    return Text_DrawIndex(ot, pool, offset, pool_size, st, lines, count, y, center_y, t_ms);
}

bool Font_HasBitmap(void) {
    for (uint32_t i = 0; i < g_FontCount && i < FONT_MAX; i++) {
        if (s_loaded[i]) return true;
    }
    return false;
}

bool Font_DrawUiText(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                     int use, const char *utf8, int x, int y, uint8_t r, uint8_t g, uint8_t b) {
    if (!utf8 || !*utf8 || !ot || !pool || !offset) return false;
    uint8_t font_idx = 255;
    int st = Text_UseStyle(use);
    if (st >= 0) {
        font_idx = g_TextStyles[st].font;
    } else {
        for (uint32_t i = 0; i < g_FontCount && i < FONT_MAX; i++) {
            if (s_loaded[i]) { font_idx = (uint8_t)i; break; }
        }
    }
    if (font_idx >= g_FontCount || font_idx >= FONT_MAX || !s_loaded[font_idx]) return false;
    TextStyle tmp;
    memset(&tmp, 0, sizeof(tmp));
    tmp.font = font_idx;
    tmp.align = TEXT_ALIGN_LEFT;
    tmp.scale = 1;
    tmp.r = r; tmp.g = g; tmp.b = b;
    tmp.shadow = 1;
    tmp.sr = 12; tmp.sg = 12; tmp.sb = 18;
    const char *one[1] = { utf8 };
    Text_DrawStyle(ot, pool, offset, pool_size, &tmp, one, 1, x * SCREEN_W / 320, y * SCREEN_H / 240, 0);
    return true;
}

bool Text_DrawIndex(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                    int st, const char *const *lines, uint32_t count, int y, bool center_y, uint32_t t_ms) {
    if (!Text_StyleReady(st)) return false;
    const TextStyle *s = &g_TextStyles[st];
    /* os usos são posicionados em 320x240: leva para a tela de verdade (screen_config.h) */
    int x = (s->align == TEXT_ALIGN_LEFT ? 24 : (s->align == TEXT_ALIGN_RIGHT ? 296 : 160)) * SCREEN_W / 320;
    y = y * SCREEN_H / 240;
    if (center_y) {
        int n = 0;
        for (uint32_t i = 0; i < count; i++) {
            n++;
            for (const char *p = lines[i]; p && *p; p++) if (*p == '\n') n++;
        }
        y -= n * Text_LineStep(st) / 2;
    }
    Text_DrawStyle(ot, pool, offset, pool_size, s, lines, count, x, y, t_ms);
    return true;
}
