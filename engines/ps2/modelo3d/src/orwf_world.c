/* orwf - Mundo (BSP): arvore de setores de plano e setores atomicos (MIT)
 *
 * Layout verificado empiricamente contra arquivos .bsp de versao 3.7.0.2.
 */
#include "orwf_internal.h"


static uint32_t tex_sets_of(uint32_t flags)
{
    uint32_t n = (flags >> 16) & 0xFF;
    if (n == 0) n = (flags & ORWF_GEO_TEXTURED2) ? 2 : (flags & ORWF_GEO_TEXTURED) ? 1 : 0;
    return n > 8 ? 8 : n;
}

typedef struct {
    orwf_arena *a;
    uint32_t    format;
    uint32_t    planes, atomics, tris, verts;
    int         depth;
} world_ctx;

static orwf_err read_sector(world_ctx *x, const orwf_chunk *c, orwf_sector **out);

static orwf_err read_atomic_sector(world_ctx *x, const orwf_chunk *c, orwf_sector *s)
{
    const orwf_chunk *st = orwf_chunk_find(c, ORWF_ID_STRUCT), *ext, *e2;
    orwf_rd r;
    uint32_t i, k, nv, nt, nsets = tex_sets_of(x->format);
    orwf_err e;
    if (!st) return ORWF_ERR_BADCHUNK;
    s->is_atomic = 1;
    rd_init(&r, st->data, st->size);
    s->mat_base = rd_i32(&r);
    s->num_tris = nt = rd_u32(&r);
    s->num_verts = nv = rd_u32(&r);
    for (i = 0; i < 3; i++) s->inf[i] = rd_f32(&r);
    for (i = 0; i < 3; i++) s->sup[i] = rd_f32(&r);
    s->unused0 = rd_u32(&r);
    s->unused1 = rd_u32(&r);
    if (r.err) return ORWF_ERR_TRUNCATED;
    if (nv > 0x1000000 || nt > 0x1000000) return ORWF_ERR_BADCHUNK;
    if (!(x->format & ORWF_GEO_NATIVE)) {
        uint64_t need = (uint64_t)nt * 8u + (uint64_t)nv * (12u +
                        ((x->format & ORWF_GEO_NORMALS) ? 4u : 0u) +
                        ((x->format & ORWF_GEO_PRELIT) ? 4u : 0u) + nsets * 8u);
        if (need > rd_left(&r)) return ORWF_ERR_TRUNCATED;
    }
    x->tris += nt; x->verts += nv;

    if (x->format & ORWF_GEO_NATIVE) {
        s->native_struct_size = (uint32_t)rd_left(&r);
        s->native_struct = ALLOC_N(x->a, uint8_t, s->native_struct_size);
        if (!s->native_struct) return ORWF_ERR_NOMEM;
        rd_bytes(&r, s->native_struct, s->native_struct_size);
    } else if (nv) {
        s->verts = ALLOC_N(x->a, orwf_v3, nv);
        if (!s->verts) return ORWF_ERR_NOMEM;
        for (i = 0; i < nv; i++) {
            s->verts[i].x = rd_f32(&r); s->verts[i].y = rd_f32(&r); s->verts[i].z = rd_f32(&r);
        }
        if (x->format & ORWF_GEO_NORMALS) {
            s->normals = ALLOC_N(x->a, int8_t, nv * 4);
            if (!s->normals) return ORWF_ERR_NOMEM;
            rd_bytes(&r, s->normals, (size_t)nv * 4);
        }
        if (x->format & ORWF_GEO_PRELIT) {
            s->prelit = ALLOC_N(x->a, orwf_rgba, nv);
            if (!s->prelit) return ORWF_ERR_NOMEM;
            rd_bytes(&r, s->prelit, (size_t)nv * 4);
        }
        for (k = 0; k < nsets; k++) {
            s->uv[k] = ALLOC_N(x->a, orwf_uv, nv);
            if (!s->uv[k]) return ORWF_ERR_NOMEM;
            for (i = 0; i < nv; i++) { s->uv[k][i].u = rd_f32(&r); s->uv[k][i].v = rd_f32(&r); }
        }
        s->tris = ALLOC_N(x->a, orwf_wtri, nt);
        if (!s->tris) return ORWF_ERR_NOMEM;
        for (i = 0; i < nt; i++) {
            /* ordem no arquivo: v0, v1, v2, material (relativo a mat_base) */
            s->tris[i].v[0] = rd_u16(&r); s->tris[i].v[1] = rd_u16(&r);
            s->tris[i].v[2] = rd_u16(&r); s->tris[i].mat = rd_u16(&r);
        }
        if (r.err) return ORWF_ERR_TRUNCATED;
        if (rd_left(&r) != 0) return ORWF_ERR_BADCHUNK;   /* layout inesperado */
    }

    ext = orwf_chunk_find(c, ORWF_ID_EXTENSION);
    s->ext_other = orwf_ext_filter(x->a, ext, NULL, 0);
    for (e2 = ext ? ext->child : NULL; e2; e2 = e2->next) {
        if (e2->type == ORWF_ID_BINMESH && !e2->is_container) {
            e = orwf_read_binmesh(x->a, e2, (x->format & ORWF_GEO_NATIVE) != 0,
                                  &s->mesh_flags, &s->num_meshes, &s->mesh_total, &s->meshes);
            if (e != ORWF_OK) return e;
            s->has_binmesh = 1;
        }
    }
    return ORWF_OK;
}

static orwf_err read_plane_sector(world_ctx *x, const orwf_chunk *c, orwf_sector *s)
{
    const orwf_chunk *st = orwf_chunk_find(c, ORWF_ID_STRUCT), *k;
    orwf_rd r;
    orwf_err e;
    int side = 0;
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    s->axis = rd_i32(&r);
    s->value = rd_f32(&r);
    s->left_is_atomic = rd_i32(&r);
    s->right_is_atomic = rd_i32(&r);
    s->left_value = rd_f32(&r);
    s->right_value = rd_f32(&r);
    if (r.err) return ORWF_ERR_TRUNCATED;
    x->planes++;
    for (k = st->next; k && side < 2; k = k->next) {
        if (k->type != ORWF_ID_PLANESECT && k->type != ORWF_ID_ATOMICSECT) continue;
        e = read_sector(x, k, side == 0 ? &s->left : &s->right);
        if (e != ORWF_OK) return e;
        side++;
    }
    return side == 2 ? ORWF_OK : ORWF_ERR_BADCHUNK;
}

/* P39 (13/11/2026), as recursões declaradas para a checagem da pilha (ps1cli pilha --ps2):
 * pilha: read_sector repete no máximo 128 vezes (o "++x->depth > 128" abaixo recusa o resto)
 * pilha: write_sector repete no máximo 128 vezes (escreve uma árvore que o read_sector leu) */
static orwf_err read_sector(world_ctx *x, const orwf_chunk *c, orwf_sector **out)
{
    orwf_sector *s;
    orwf_err e;
    if (!c->is_container || ++x->depth > 128) return ORWF_ERR_BADCHUNK;
    s = (orwf_sector *)orwf_alloc(x->a, sizeof *s);
    if (!s) return ORWF_ERR_NOMEM;
    if (c->type == ORWF_ID_ATOMICSECT) { x->atomics++; e = read_atomic_sector(x, c, s); }
    else if (c->type == ORWF_ID_PLANESECT) e = read_plane_sector(x, c, s);
    else e = ORWF_ERR_BADCHUNK;
    x->depth--;
    *out = s;
    return e;
}

orwf_err orwf_world_read(orwf_arena *a, const orwf_chunk *wc, orwf_world **out)
{
    orwf_world *w;
    const orwf_chunk *st, *c;
    orwf_rd r;
    orwf_err e;
    world_ctx x;
    int i;
    *out = NULL;
    if (!wc || wc->type != ORWF_ID_WORLD || !wc->is_container) return ORWF_ERR_BADCHUNK;
    w = (orwf_world *)orwf_alloc(a, sizeof *w);
    if (!w) return ORWF_ERR_NOMEM;
    w->version = orwf_version_of(wc->libid);
    w->build = orwf_build_of(wc->libid);
    st = orwf_chunk_find(wc, ORWF_ID_STRUCT);
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    w->root_is_atomic = rd_i32(&r);
    for (i = 0; i < 3; i++) w->inv_origin[i] = rd_f32(&r);
    /* Versoes antigas guardam propriedades de superficie aqui. */
    w->has_surf = (st->size == 52 || st->size == 76);
    if (w->has_surf) for (i = 0; i < 3; i++) w->surf[i] = rd_f32(&r);
    w->num_tris = rd_u32(&r);
    w->num_verts = rd_u32(&r);
    w->num_plane_sectors = rd_u32(&r);
    w->num_atomic_sectors = rd_u32(&r);
    w->col_sector_size = rd_u32(&r);
    w->format = rd_u32(&r);
    w->has_bbox = rd_left(&r) >= 24;
    if (w->has_bbox) {
        for (i = 0; i < 3; i++) w->bbox_sup[i] = rd_f32(&r);
        for (i = 0; i < 3; i++) w->bbox_inf[i] = rd_f32(&r);
    }
    if (r.err) return ORWF_ERR_TRUNCATED;

    e = orwf_read_matlist(a, orwf_chunk_find(wc, ORWF_ID_MATLIST), w->version,
                          &w->num_materials, &w->mat_refs, &w->materials);
    if (e != ORWF_OK) return e;

    memset(&x, 0, sizeof x);
    x.a = a; x.format = w->format;
    for (c = wc->child; c; c = c->next)
        if (c->type == ORWF_ID_PLANESECT || c->type == ORWF_ID_ATOMICSECT) {
            if ((e = read_sector(&x, c, &w->root)) != ORWF_OK) return e;
            break;
        }
    if (!w->root) return ORWF_ERR_BADCHUNK;
    /* Coerencia com o cabecalho */
    if (x.planes != w->num_plane_sectors || x.atomics != w->num_atomic_sectors ||
        x.tris != w->num_tris || x.verts != w->num_verts)
        return ORWF_ERR_BADCHUNK;
    w->ext_other = orwf_ext_filter(a, orwf_chunk_find(wc, ORWF_ID_EXTENSION), NULL, 0);
    *out = w;
    return ORWF_OK;
}

/* ------------------------------ escrita ---------------------------- */
static orwf_chunk *write_sector(orwf_arena *a, uint32_t libid, uint32_t format,
                                const orwf_sector *s)
{
    orwf_wr w;
    orwf_chunk *c;
    uint32_t i, k;
    wr_init(&w);
    if (!s->is_atomic) {
        c = orwf_chunk_new(a, ORWF_ID_PLANESECT, libid, 1);
        wr_i32(&w, s->axis); wr_f32(&w, s->value);
        wr_i32(&w, s->left->is_atomic); wr_i32(&w, s->right->is_atomic);
        wr_f32(&w, s->left_value); wr_f32(&w, s->right_value);
        orwf_chunk_append(c, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
        orwf_chunk_append(c, write_sector(a, libid, format, s->left));
        orwf_chunk_append(c, write_sector(a, libid, format, s->right));
        return c;
    }
    c = orwf_chunk_new(a, ORWF_ID_ATOMICSECT, libid, 1);
    wr_i32(&w, s->mat_base); wr_u32(&w, s->num_tris); wr_u32(&w, s->num_verts);
    for (i = 0; i < 3; i++) wr_f32(&w, s->inf[i]);
    for (i = 0; i < 3; i++) wr_f32(&w, s->sup[i]);
    wr_u32(&w, s->unused0); wr_u32(&w, s->unused1);
    if (format & ORWF_GEO_NATIVE) {
        wr_bytes(&w, s->native_struct, s->native_struct_size);
    } else if (s->num_verts) {
        for (i = 0; i < s->num_verts; i++) {
            wr_f32(&w, s->verts[i].x); wr_f32(&w, s->verts[i].y); wr_f32(&w, s->verts[i].z);
        }
        if (format & ORWF_GEO_NORMALS) wr_bytes(&w, s->normals, (size_t)s->num_verts * 4);
        if (format & ORWF_GEO_PRELIT) wr_bytes(&w, s->prelit, (size_t)s->num_verts * 4);
        for (k = 0; k < tex_sets_of(format); k++)
            for (i = 0; i < s->num_verts; i++) { wr_f32(&w, s->uv[k][i].u); wr_f32(&w, s->uv[k][i].v); }
        for (i = 0; i < s->num_tris; i++) {
            wr_u16(&w, s->tris[i].v[0]); wr_u16(&w, s->tris[i].v[1]);
            wr_u16(&w, s->tris[i].v[2]); wr_u16(&w, s->tris[i].mat);
        }
    }
    orwf_chunk_append(c, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    {
        static const uint32_t owned[1] = { ORWF_ID_BINMESH };
        orwf_chunk *gen[1] = { NULL };
        if (s->has_binmesh)
            gen[0] = orwf_write_binmesh(a, libid, s->mesh_flags, s->num_meshes, s->mesh_total, s->meshes);
        orwf_chunk_append(c, orwf_build_ext(a, libid, s->ext_other, owned, 1, gen, 1));
    }
    return c;
}

orwf_err orwf_world_write(orwf_arena *a, const orwf_world *wd, orwf_chunk **out)
{
    uint32_t libid = orwf_make_libid(wd->version, wd->build);
    orwf_chunk *wc = orwf_chunk_new(a, ORWF_ID_WORLD, libid, 1);
    orwf_wr w;
    int i;
    *out = NULL;
    if (!wc || !wd->root) return ORWF_ERR_BADCHUNK;
    wr_init(&w);
    wr_i32(&w, wd->root->is_atomic);
    for (i = 0; i < 3; i++) wr_f32(&w, wd->inv_origin[i]);
    if (wd->has_surf) for (i = 0; i < 3; i++) wr_f32(&w, wd->surf[i]);
    wr_u32(&w, wd->num_tris); wr_u32(&w, wd->num_verts);
    wr_u32(&w, wd->num_plane_sectors); wr_u32(&w, wd->num_atomic_sectors);
    wr_u32(&w, wd->col_sector_size); wr_u32(&w, wd->format);
    if (wd->has_bbox) {
        for (i = 0; i < 3; i++) wr_f32(&w, wd->bbox_sup[i]);
        for (i = 0; i < 3; i++) wr_f32(&w, wd->bbox_inf[i]);
    }
    orwf_chunk_append(wc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    orwf_chunk_append(wc, orwf_write_matlist(a, libid, wd->num_materials, wd->mat_refs, wd->materials));
    orwf_chunk_append(wc, write_sector(a, libid, wd->format, wd->root));
    orwf_chunk_append(wc, orwf_build_ext(a, libid, wd->ext_other, NULL, 0, NULL, 0));
    *out = wc;
    return ORWF_OK;
}
