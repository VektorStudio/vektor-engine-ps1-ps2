/* orwf - Dicionario de texturas (TXD) D3D8 / D3D9 / PS2 (MIT) */
#include "orwf_internal.h"
#include <stdlib.h>

#define FOURCC(a, b, c, d) ((uint32_t)(a) | ((uint32_t)(b) << 8) | ((uint32_t)(c) << 16) | ((uint32_t)(d) << 24))

static uint32_t palette_entries(uint32_t format)
{
    if (format & ORWF_RASTER_PAL8) return 256;
    if (format & ORWF_RASTER_PAL4) return 32;   /* RW guarda 32 entradas */
    return 0;
}

static orwf_err read_d3d(orwf_arena *a, orwf_rd *r, orwf_native_texture *t)
{
    uint32_t i;
    t->filter_addressing = rd_u32(r);
    rd_bytes(r, t->name, 32);
    rd_bytes(r, t->mask, 32);
    t->raster_format = rd_u32(r);
    if (t->platform == ORWF_PLATFORM_D3D8) t->has_alpha = rd_u32(r);
    else                                   t->d3d_format = rd_u32(r);
    t->width = rd_u16(r); t->height = rd_u16(r);
    t->depth = rd_u8(r); t->num_levels = rd_u8(r);
    t->raster_type = rd_u8(r); t->compression_or_flags = rd_u8(r);
    if (r->err) return ORWF_ERR_TRUNCATED;
    t->palette_size = palette_entries(t->raster_format) * 4;
    t->palette = ALLOC_N(a, uint8_t, t->palette_size);
    if (!t->palette) return ORWF_ERR_NOMEM;
    rd_bytes(r, t->palette, t->palette_size);
    t->levels = ALLOC_N(a, uint8_t *, t->num_levels);
    t->level_sizes = ALLOC_N(a, uint32_t, t->num_levels);
    if (!t->levels || !t->level_sizes) return ORWF_ERR_NOMEM;
    for (i = 0; i < t->num_levels; i++) {
        uint32_t sz = rd_u32(r);
        if (sz > rd_left(r)) return ORWF_ERR_TRUNCATED;
        t->level_sizes[i] = sz;
        t->levels[i] = ALLOC_N(a, uint8_t, sz);
        if (!t->levels[i]) return ORWF_ERR_NOMEM;
        rd_bytes(r, t->levels[i], sz);
    }
    return r->err ? ORWF_ERR_TRUNCATED : ORWF_OK;
}

static orwf_err read_ps2(orwf_arena *a, const orwf_chunk *tn, orwf_native_texture *t)
{
    const orwf_chunk *c = orwf_chunk_find(tn, ORWF_ID_STRING), *ras, *hdr, *dat;
    orwf_rd r;
    size_t n;
    if (!c || !c->next || c->next->type != ORWF_ID_STRING) return ORWF_ERR_BADCHUNK;
    n = c->size < 32 ? c->size : 32;            memcpy(t->name, c->data, n);
    n = c->next->size < 32 ? c->next->size : 32; memcpy(t->mask, c->next->data, n);
    ras = c->next->next;
    if (!ras || ras->type != ORWF_ID_STRUCT) return ORWF_ERR_BADCHUNK;
    if (orwf_parse_children(a, (orwf_chunk *)ras) != ORWF_OK) return ORWF_ERR_BADCHUNK;
    hdr = ras->child; dat = hdr ? hdr->next : NULL;
    if (!hdr || !dat || hdr->size < 64) return ORWF_ERR_BADCHUNK;
    rd_init(&r, hdr->data, hdr->size);
    t->ps2.width = rd_i32(&r); t->ps2.height = rd_i32(&r); t->ps2.depth = rd_i32(&r);
    t->ps2.raster_format = rd_u16(&r); t->ps2.version = (int16_t)rd_u16(&r);
    t->ps2.tex0 = rd_u64(&r);
    t->ps2.palette_offset = rd_u32(&r); t->ps2.tex1_low = rd_u32(&r);
    t->ps2.miptbp1 = rd_u64(&r); t->ps2.miptbp2 = rd_u64(&r);
    t->ps2.pixel_size = rd_u32(&r); t->ps2.palette_size = rd_u32(&r);
    t->ps2.total_size = rd_u32(&r); t->ps2.mipmap_k = rd_u32(&r);
    t->ps2.data = dat->data; t->ps2.data_size = dat->size;
    t->width = (uint16_t)t->ps2.width; t->height = (uint16_t)t->ps2.height;
    t->depth = (uint8_t)t->ps2.depth; t->raster_format = t->ps2.raster_format;
    return ORWF_OK;
}

orwf_err orwf_txd_read(orwf_arena *a, const orwf_chunk *tc, orwf_txd **out)
{
    orwf_txd *x;
    const orwf_chunk *st, *c;
    orwf_rd r;
    uint32_t k = 0;
    *out = NULL;
    if (!tc || tc->type != ORWF_ID_TEXDICT || !tc->is_container) return ORWF_ERR_BADCHUNK;
    x = (orwf_txd *)orwf_alloc(a, sizeof *x);
    if (!x) return ORWF_ERR_NOMEM;
    x->version = orwf_version_of(tc->libid);
    x->build = orwf_build_of(tc->libid);
    st = orwf_chunk_find(tc, ORWF_ID_STRUCT);
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    x->num_textures = rd_u16(&r);
    x->device_id = rd_u16(&r);
    x->textures = ALLOC_N(a, orwf_native_texture, x->num_textures);
    if (!x->textures) return ORWF_ERR_NOMEM;
    for (c = st->next; c && k < x->num_textures; c = c->next) {
        orwf_native_texture *t;
        const orwf_chunk *ts;
        orwf_err e;
        if (c->type != ORWF_ID_TEXNATIVE || !c->is_container) continue;
        t = &x->textures[k++];
        ts = orwf_chunk_find(c, ORWF_ID_STRUCT);
        if (!ts) return ORWF_ERR_BADCHUNK;
        rd_init(&r, ts->data, ts->size);
        t->platform = rd_u32(&r);
        if (t->platform == ORWF_PLATFORM_D3D8 || t->platform == ORWF_PLATFORM_D3D9) {
            e = read_d3d(a, &r, t);
        } else if (t->platform == ORWF_PLATFORM_PS2) {
            t->filter_addressing = rd_u32(&r);
            e = read_ps2(a, c, t);
        } else {
            e = ORWF_ERR_UNSUPPORTED;
        }
        if (e != ORWF_OK) return e;
        t->ext_other = orwf_ext_filter(a, orwf_chunk_find(c, ORWF_ID_EXTENSION), NULL, 0);
    }
    x->num_textures = (uint16_t)k;
    x->ext_other = orwf_ext_filter(a, orwf_chunk_find(tc, ORWF_ID_EXTENSION), NULL, 0);
    *out = x;
    return ORWF_OK;
}

static orwf_chunk *write_native(orwf_arena *a, uint32_t libid, const orwf_native_texture *t)
{
    orwf_chunk *tn = orwf_chunk_new(a, ORWF_ID_TEXNATIVE, libid, 1);
    orwf_wr w;
    uint32_t i;
    wr_init(&w);
    wr_u32(&w, t->platform);
    wr_u32(&w, t->filter_addressing);
    if (t->platform == ORWF_PLATFORM_PS2) {
        orwf_chunk *ras, *hdr;
        orwf_chunk_append(tn, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
        orwf_chunk_append(tn, orwf_string_chunk(a, t->name, libid));
        orwf_chunk_append(tn, orwf_string_chunk(a, t->mask, libid));
        ras = orwf_chunk_new(a, ORWF_ID_STRUCT, libid, 1);
        wr_init(&w);
        wr_u32(&w, (uint32_t)t->ps2.width); wr_u32(&w, (uint32_t)t->ps2.height);
        wr_u32(&w, (uint32_t)t->ps2.depth);
        wr_u16(&w, t->ps2.raster_format); wr_u16(&w, (uint16_t)t->ps2.version);
        wr_u64(&w, t->ps2.tex0);
        wr_u32(&w, t->ps2.palette_offset); wr_u32(&w, t->ps2.tex1_low);
        wr_u64(&w, t->ps2.miptbp1); wr_u64(&w, t->ps2.miptbp2);
        wr_u32(&w, t->ps2.pixel_size); wr_u32(&w, t->ps2.palette_size);
        wr_u32(&w, t->ps2.total_size); wr_u32(&w, t->ps2.mipmap_k);
        hdr = wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid);
        orwf_chunk_append(ras, hdr);
        orwf_chunk_append(ras, orwf_chunk_leaf(a, ORWF_ID_STRUCT, libid, t->ps2.data, t->ps2.data_size));
        orwf_chunk_append(tn, ras);
    } else {
        wr_bytes(&w, t->name, 32);
        wr_bytes(&w, t->mask, 32);
        wr_u32(&w, t->raster_format);
        wr_u32(&w, t->platform == ORWF_PLATFORM_D3D8 ? t->has_alpha : t->d3d_format);
        wr_u16(&w, t->width); wr_u16(&w, t->height);
        wr_u8(&w, t->depth); wr_u8(&w, t->num_levels);
        wr_u8(&w, t->raster_type); wr_u8(&w, t->compression_or_flags);
        wr_bytes(&w, t->palette, t->palette_size);
        for (i = 0; i < t->num_levels; i++) {
            wr_u32(&w, t->level_sizes[i]);
            wr_bytes(&w, t->levels[i], t->level_sizes[i]);
        }
        orwf_chunk_append(tn, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    }
    orwf_chunk_append(tn, orwf_build_ext(a, libid, t->ext_other, NULL, 0, NULL, 0));
    return tn;
}

orwf_err orwf_txd_write(orwf_arena *a, const orwf_txd *x, orwf_chunk **out)
{
    uint32_t libid = orwf_make_libid(x->version, x->build), i;
    orwf_chunk *tc = orwf_chunk_new(a, ORWF_ID_TEXDICT, libid, 1);
    orwf_wr w;
    *out = NULL;
    if (!tc) return ORWF_ERR_NOMEM;
    wr_init(&w);
    wr_u16(&w, x->num_textures); wr_u16(&w, x->device_id);
    orwf_chunk_append(tc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    for (i = 0; i < x->num_textures; i++)
        orwf_chunk_append(tc, write_native(a, libid, &x->textures[i]));
    orwf_chunk_append(tc, orwf_build_ext(a, libid, x->ext_other, NULL, 0, NULL, 0));
    *out = tc;
    return ORWF_OK;
}

/* ------------------------- decodificacao RGBA ----------------------- */
static void rgb565(uint16_t c, uint8_t *o)
{
    o[0] = (uint8_t)(((c >> 11) & 31) * 255 / 31);
    o[1] = (uint8_t)(((c >> 5) & 63) * 255 / 63);
    o[2] = (uint8_t)((c & 31) * 255 / 31);
}

/* Decodifica um bloco 4x4 BC1/BC2/BC3 em 16 pixels RGBA. */
static void dxt_block(const uint8_t *b, int kind, uint8_t px[16][4])
{
    const uint8_t *cb = kind == 1 ? b : b + 8;
    uint16_t c0 = (uint16_t)(cb[0] | cb[1] << 8), c1 = (uint16_t)(cb[2] | cb[3] << 8);
    uint8_t pal[4][4];
    uint32_t bits = (uint32_t)cb[4] | (uint32_t)cb[5] << 8 | (uint32_t)cb[6] << 16 | (uint32_t)cb[7] << 24;
    int i, j;
    rgb565(c0, pal[0]); rgb565(c1, pal[1]);
    pal[0][3] = pal[1][3] = 255;
    if (c0 > c1 || kind != 1) {
        for (j = 0; j < 3; j++) {
            pal[2][j] = (uint8_t)((2 * pal[0][j] + pal[1][j]) / 3);
            pal[3][j] = (uint8_t)((pal[0][j] + 2 * pal[1][j]) / 3);
        }
        pal[2][3] = pal[3][3] = 255;
    } else {
        for (j = 0; j < 3; j++) { pal[2][j] = (uint8_t)((pal[0][j] + pal[1][j]) / 2); pal[3][j] = 0; }
        pal[2][3] = 255; pal[3][3] = 0;
    }
    for (i = 0; i < 16; i++) memcpy(px[i], pal[(bits >> (2 * i)) & 3], 4);
    if (kind == 3) {                       /* alfa explicito de 4 bits */
        for (i = 0; i < 16; i++) {
            uint8_t v = (uint8_t)((b[i / 2] >> (4 * (i & 1))) & 15);
            px[i][3] = (uint8_t)(v * 17);
        }
    } else if (kind == 5) {                /* alfa interpolado */
        uint8_t a0 = b[0], a1 = b[1], al[8];
        uint64_t ab = 0;
        for (i = 0; i < 6; i++) ab |= (uint64_t)b[2 + i] << (8 * i);
        al[0] = a0; al[1] = a1;
        if (a0 > a1) for (i = 1; i < 7; i++) al[i + 1] = (uint8_t)(((7 - i) * a0 + i * a1) / 7);
        else {
            for (i = 1; i < 5; i++) al[i + 1] = (uint8_t)(((5 - i) * a0 + i * a1) / 5);
            al[6] = 0; al[7] = 255;
        }
        for (i = 0; i < 16; i++) px[i][3] = al[(ab >> (3 * i)) & 7];
    }
}

static int dxt_kind(const orwf_native_texture *t)
{
    if (t->platform == ORWF_PLATFORM_D3D8) {
        if (t->compression_or_flags >= 1 && t->compression_or_flags <= 5)
            return t->compression_or_flags == 1 ? 1 : t->compression_or_flags <= 3 ? 3 : 5;
        return 0;
    }
    if (t->d3d_format == FOURCC('D', 'X', 'T', '1')) return 1;
    if (t->d3d_format == FOURCC('D', 'X', 'T', '2') || t->d3d_format == FOURCC('D', 'X', 'T', '3')) return 3;
    if (t->d3d_format == FOURCC('D', 'X', 'T', '4') || t->d3d_format == FOURCC('D', 'X', 'T', '5')) return 5;
    return 0;
}

orwf_err orwf_texture_to_rgba(const orwf_native_texture *t, int level, uint8_t *o)
{
    uint32_t w, h, x, y, stride;
    const uint8_t *p;
    int kind;
    if (t->platform == ORWF_PLATFORM_PS2) return ORWF_ERR_UNSUPPORTED;
    if (level < 0 || level >= t->num_levels) return ORWF_ERR_BADCHUNK;
    w = t->width >> level; h = t->height >> level;
    if (!w) w = 1;
    if (!h) h = 1;
    p = t->levels[level];
    kind = dxt_kind(t);
    if (kind) {
        uint32_t bw = (w + 3) / 4, bh = (h + 3) / 4, bs = kind == 1 ? 8 : 16, bx, by;
        if ((size_t)bw * bh * bs > t->level_sizes[level]) return ORWF_ERR_TRUNCATED;
        for (by = 0; by < bh; by++)
            for (bx = 0; bx < bw; bx++) {
                uint8_t px[16][4];
                int i;
                dxt_block(p + (by * bw + bx) * bs, kind, px);
                for (i = 0; i < 16; i++) {
                    x = bx * 4 + (i & 3); y = by * 4 + (i >> 2);
                    if (x < w && y < h) memcpy(o + (y * w + x) * 4, px[i], 4);
                }
            }
        return ORWF_OK;
    }
    stride = h ? t->level_sizes[level] / h : 0;
    for (y = 0; y < h; y++) {
        const uint8_t *row = p + (size_t)y * stride;
        for (x = 0; x < w; x++) {
            uint8_t *d = o + ((size_t)y * w + x) * 4;
            uint32_t pf = t->raster_format & ORWF_RASTER_PIXMASK;
            if (t->raster_format & (ORWF_RASTER_PAL8 | ORWF_RASTER_PAL4)) {
                /* FR7 (21/11/2026, a revisão dos agy): a linha do arquivo menor que a largura (como nos outros formatos) */
                if (((t->raster_format & ORWF_RASTER_PAL8) ? x : x / 2) >= stride) return ORWF_ERR_TRUNCATED;
                uint32_t idx = (t->raster_format & ORWF_RASTER_PAL8) ? row[x]
                             : (uint32_t)((row[x / 2] >> (4 * (x & 1))) & 15);
                if (idx * 4 + 4 > t->palette_size) return ORWF_ERR_BADCHUNK;
                memcpy(d, t->palette + idx * 4, 4);
                continue;
            }
            switch (pf) {
            case ORWF_RASTER_8888: case ORWF_RASTER_888:
                if ((x + 1) * 4 > stride) return ORWF_ERR_TRUNCATED;
                d[0] = row[x * 4 + 2]; d[1] = row[x * 4 + 1]; d[2] = row[x * 4 + 0];
                d[3] = pf == ORWF_RASTER_8888 ? row[x * 4 + 3] : 255;
                break;
            case ORWF_RASTER_1555: case ORWF_RASTER_555: case ORWF_RASTER_565:
            case ORWF_RASTER_4444: {
                uint16_t v;
                if ((x + 1) * 2 > stride) return ORWF_ERR_TRUNCATED;
                v = (uint16_t)(row[x * 2] | row[x * 2 + 1] << 8);
                if (pf == ORWF_RASTER_565) { rgb565(v, d); d[3] = 255; }
                else if (pf == ORWF_RASTER_4444) {
                    d[0] = (uint8_t)(((v >> 8) & 15) * 17); d[1] = (uint8_t)(((v >> 4) & 15) * 17);
                    d[2] = (uint8_t)((v & 15) * 17);        d[3] = (uint8_t)(((v >> 12) & 15) * 17);
                } else {
                    d[0] = (uint8_t)(((v >> 10) & 31) * 255 / 31);
                    d[1] = (uint8_t)(((v >> 5) & 31) * 255 / 31);
                    d[2] = (uint8_t)((v & 31) * 255 / 31);
                    d[3] = (pf == ORWF_RASTER_1555) ? ((v & 0x8000) ? 255 : 0) : 255;
                }
                break;
            }
            case ORWF_RASTER_LUM8:
                if (x >= stride) return ORWF_ERR_TRUNCATED;
                d[0] = d[1] = d[2] = row[x]; d[3] = 255;
                break;
            default:
                return ORWF_ERR_UNSUPPORTED;
            }
        }
    }
    return ORWF_OK;
}

orwf_err orwf_texture_from_rgba(orwf_arena *a, orwf_native_texture *t, const char *name,
                                const uint8_t *rgba, int w, int h, int make_mips)
{
    int lv = 0, n = 1, x, y, cw = w, ch = h, has_alpha = 0;
    uint8_t *prev;
    if (w <= 0 || h <= 0 || w > 4096 || h > 4096) return ORWF_ERR_BADCHUNK;
    memset(t, 0, sizeof *t);
    if (make_mips) while ((cw >> n) || (ch >> n)) n++;
    t->platform = ORWF_PLATFORM_D3D9;
    t->filter_addressing = 0x1100u | (make_mips ? 6u : 2u);   /* wrap/wrap */
    strncpy(t->name, name ? name : "", 32);
    t->raster_format = ORWF_RASTER_8888 | (make_mips ? ORWF_RASTER_MIPMAP : 0);
    t->d3d_format = 21;                                       /* A8R8G8B8 */
    t->width = (uint16_t)w; t->height = (uint16_t)h;
    t->depth = 32; t->num_levels = (uint8_t)n; t->raster_type = 4;
    t->levels = ALLOC_N(a, uint8_t *, n);
    t->level_sizes = ALLOC_N(a, uint32_t, n);
    if (!t->levels || !t->level_sizes) return ORWF_ERR_NOMEM;
    for (x = 0; x < w * h; x++) if (rgba[x * 4 + 3] != 255) has_alpha = 1;
    /* nivel 0: RGBA -> BGRA */
    prev = NULL;
    for (lv = 0; lv < n; lv++) {
        int lw = w >> lv, lh = h >> lv;
        uint8_t *d;
        if (!lw) lw = 1;
        if (!lh) lh = 1;
        t->level_sizes[lv] = (uint32_t)(lw * lh * 4);
        d = t->levels[lv] = ALLOC_N(a, uint8_t, t->level_sizes[lv]);
        if (!d) return ORWF_ERR_NOMEM;
        for (y = 0; y < lh; y++)
            for (x = 0; x < lw; x++) {
                uint8_t *o = d + (y * lw + x) * 4;
                if (lv == 0) {
                    const uint8_t *s = rgba + (y * w + x) * 4;
                    o[0] = s[2]; o[1] = s[1]; o[2] = s[0]; o[3] = s[3];
                } else {                 /* filtro caixa 2x2 sobre o nivel anterior */
                    int pw = (w >> (lv - 1)) ? (w >> (lv - 1)) : 1;
                    int ph = (h >> (lv - 1)) ? (h >> (lv - 1)) : 1;
                    int c, sx = x * 2, sy = y * 2, sx1 = sx + 1 < pw ? sx + 1 : sx, sy1 = sy + 1 < ph ? sy + 1 : sy;
                    for (c = 0; c < 4; c++)
                        o[c] = (uint8_t)((prev[(sy * pw + sx) * 4 + c] + prev[(sy * pw + sx1) * 4 + c] +
                                          prev[(sy1 * pw + sx) * 4 + c] + prev[(sy1 * pw + sx1) * 4 + c] + 2) / 4);
                }
            }
        prev = d;
    }
    t->compression_or_flags = (uint8_t)(has_alpha ? 1 : 0);
    return ORWF_OK;
}
