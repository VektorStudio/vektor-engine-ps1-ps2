/* orwf - Clump (DFF): frames, geometrias, atomics, luzes, cameras (MIT) */
#include "orwf_internal.h"


/* ------------------------------ frames ----------------------------- */
static orwf_err read_frame_ext(orwf_arena *a, const orwf_chunk *ext, orwf_frame *f)
{
    const orwf_chunk *c;
    f->ext_other = orwf_ext_filter(a, ext, NULL, 0);
    for (c = ext ? ext->child : NULL; c; c = c->next) {
        if (c->type == ORWF_ID_FRAMENAME && !c->is_container) {
            f->name = orwf_strdup(a, (const char *)c->data, c->size);
        } else if (c->type == ORWF_ID_HANIM && !c->is_container) {
            orwf_rd r; uint32_t i;
            rd_init(&r, c->data, c->size);
            f->has_hanim = 1;
            f->hanim_version = rd_i32(&r);
            f->hanim_id = rd_i32(&r);
            f->hanim_num_nodes = rd_u32(&r);
            if (f->hanim_num_nodes) {
                f->hanim_flags = rd_i32(&r);
                f->hanim_keysize = rd_i32(&r);
                if ((size_t)f->hanim_num_nodes * 12 > rd_left(&r)) return ORWF_ERR_TRUNCATED;
                f->hanim_nodes = ALLOC_N(a, orwf_hanim_node, f->hanim_num_nodes);
                if (!f->hanim_nodes) return ORWF_ERR_NOMEM;
                for (i = 0; i < f->hanim_num_nodes; i++) {
                    f->hanim_nodes[i].node_id = rd_i32(&r);
                    f->hanim_nodes[i].index = rd_i32(&r);
                    f->hanim_nodes[i].flags = rd_i32(&r);
                }
            }
            if (r.err) return ORWF_ERR_TRUNCATED;
        }
    }
    return ORWF_OK;
}

static orwf_chunk *write_frame_ext(orwf_arena *a, uint32_t libid, const orwf_frame *f)
{
    static const uint32_t owned[2] = { ORWF_ID_FRAMENAME, ORWF_ID_HANIM };
    orwf_chunk *gen[2] = { NULL, NULL };
    if (f->name)
        gen[0] = orwf_chunk_leaf(a, ORWF_ID_FRAMENAME, libid, f->name, (uint32_t)strlen(f->name));
    if (f->has_hanim) {
        orwf_wr w; uint32_t i;
        wr_init(&w);
        wr_i32(&w, f->hanim_version); wr_i32(&w, f->hanim_id);
        wr_u32(&w, f->hanim_num_nodes);
        if (f->hanim_num_nodes) {
            wr_i32(&w, f->hanim_flags); wr_i32(&w, f->hanim_keysize);
            for (i = 0; i < f->hanim_num_nodes; i++) {
                wr_i32(&w, f->hanim_nodes[i].node_id);
                wr_i32(&w, f->hanim_nodes[i].index);
                wr_i32(&w, f->hanim_nodes[i].flags);
            }
        }
        gen[1] = wr_to_leaf(a, &w, ORWF_ID_HANIM, libid);
    }
    return orwf_build_ext(a, libid, f->ext_other, owned, 2, gen, 2);
}

static orwf_err read_framelist(orwf_arena *a, const orwf_chunk *fl, orwf_clump *cl)
{
    const orwf_chunk *st = orwf_chunk_find(fl, ORWF_ID_STRUCT), *c;
    orwf_rd r;
    uint32_t i, k = 0;
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    cl->num_frames = rd_u32(&r);
    if ((size_t)cl->num_frames * 56 > rd_left(&r)) return ORWF_ERR_TRUNCATED;
    cl->frames = ALLOC_N(a, orwf_frame, cl->num_frames);
    if (!cl->frames) return ORWF_ERR_NOMEM;
    for (i = 0; i < cl->num_frames; i++) {
        orwf_frame *f = &cl->frames[i];
        int j;
        for (j = 0; j < 3; j++) f->right[j] = rd_f32(&r);
        for (j = 0; j < 3; j++) f->up[j] = rd_f32(&r);
        for (j = 0; j < 3; j++) f->at[j] = rd_f32(&r);
        for (j = 0; j < 3; j++) f->pos[j] = rd_f32(&r);
        f->parent = rd_i32(&r);
        f->matrix_flags = rd_u32(&r);
    }
    for (c = st->next; c && k < cl->num_frames; c = c->next) {
        orwf_err e;
        if (c->type != ORWF_ID_EXTENSION) continue;
        if ((e = read_frame_ext(a, c, &cl->frames[k++])) != ORWF_OK) return e;
    }
    return ORWF_OK;
}

static orwf_chunk *write_framelist(orwf_arena *a, uint32_t libid, const orwf_clump *cl)
{
    orwf_chunk *fl = orwf_chunk_new(a, ORWF_ID_FRAMELIST, libid, 1);
    orwf_wr w;
    uint32_t i;
    wr_init(&w);
    wr_u32(&w, cl->num_frames);
    for (i = 0; i < cl->num_frames; i++) {
        const orwf_frame *f = &cl->frames[i];
        int j;
        for (j = 0; j < 3; j++) wr_f32(&w, f->right[j]);
        for (j = 0; j < 3; j++) wr_f32(&w, f->up[j]);
        for (j = 0; j < 3; j++) wr_f32(&w, f->at[j]);
        for (j = 0; j < 3; j++) wr_f32(&w, f->pos[j]);
        wr_i32(&w, f->parent);
        wr_u32(&w, f->matrix_flags);
    }
    orwf_chunk_append(fl, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    for (i = 0; i < cl->num_frames; i++)
        orwf_chunk_append(fl, write_frame_ext(a, libid, &cl->frames[i]));
    return fl;
}

/* ------------------------------- skin ------------------------------ */
static orwf_err read_skin(orwf_arena *a, const orwf_chunk *c, uint32_t nv, orwf_skin *s)
{
    orwf_rd r;
    uint32_t i, j, nb, rem;
    if ((uint64_t)nv * 20u + 4u > c->size) return ORWF_ERR_TRUNCATED;
    rd_init(&r, c->data, c->size);
    s->num_bones = rd_u8(&r); s->num_used = rd_u8(&r);
    s->max_weights = rd_u8(&r); s->pad = rd_u8(&r);
    nb = s->num_bones;
    s->used_bones = ALLOC_N(a, uint8_t, s->num_used);
    s->indices = ALLOC_N(a, uint8_t, nv * 4);
    s->weights = ALLOC_N(a, float, nv * 4);
    s->inverse_matrices = ALLOC_N(a, float, nb * 16);
    if (!s->used_bones || !s->indices || !s->weights || !s->inverse_matrices)
        return ORWF_ERR_NOMEM;
    rd_bytes(&r, s->used_bones, s->num_used);
    rd_bytes(&r, s->indices, (size_t)nv * 4);
    for (i = 0; i < nv * 4; i++) s->weights[i] = rd_f32(&r);
    if (r.err) return ORWF_ERR_TRUNCATED;
    /* Formato antigo: cada matriz e precedida por uma palavra marcadora. */
    rem = (uint32_t)rd_left(&r);
    s->old_format = (rem == nb * 68u && nb > 0 &&
                     r.p[r.pos] == 0xAD && r.p[r.pos + 1] == 0xDE);
    for (i = 0; i < nb; i++) {
        if (s->old_format) (void)rd_u32(&r);
        for (j = 0; j < 16; j++) s->inverse_matrices[i * 16 + j] = rd_f32(&r);
    }
    if (r.err) return ORWF_ERR_TRUNCATED;
    s->tail_size = (uint32_t)rd_left(&r);
    s->tail = ALLOC_N(a, uint8_t, s->tail_size);
    if (!s->tail) return ORWF_ERR_NOMEM;
    rd_bytes(&r, s->tail, s->tail_size);
    return ORWF_OK;
}

static orwf_chunk *write_skin(orwf_arena *a, uint32_t libid, uint32_t nv, const orwf_skin *s)
{
    orwf_wr w;
    uint32_t i, j;
    wr_init(&w);
    wr_u8(&w, s->num_bones); wr_u8(&w, s->num_used);
    wr_u8(&w, s->max_weights); wr_u8(&w, s->pad);
    wr_bytes(&w, s->used_bones, s->num_used);
    wr_bytes(&w, s->indices, (size_t)nv * 4);
    for (i = 0; i < nv * 4; i++) wr_f32(&w, s->weights[i]);
    for (i = 0; i < s->num_bones; i++) {
        if (s->old_format) wr_u32(&w, 0xDEADDEADu);
        for (j = 0; j < 16; j++) wr_f32(&w, s->inverse_matrices[i * 16 + j]);
    }
    wr_bytes(&w, s->tail, s->tail_size);
    return wr_to_leaf(a, &w, ORWF_ID_SKIN, libid);
}

/* ----------------------------- geometria --------------------------- */
static uint32_t tex_sets_of(uint32_t flags)
{
    uint32_t n = (flags >> 16) & 0xFF;
    if (n == 0) n = (flags & ORWF_GEO_TEXTURED2) ? 2 : (flags & ORWF_GEO_TEXTURED) ? 1 : 0;
    return n > 8 ? 8 : n;
}

static orwf_err read_geometry(orwf_arena *a, const orwf_chunk *gc, orwf_geometry *g)
{
    const orwf_chunk *st = orwf_chunk_find(gc, ORWF_ID_STRUCT), *ext, *c;
    uint32_t version = orwf_version_of(gc->libid), i, k, nv;
    orwf_rd r;
    orwf_err e;
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    g->flags = rd_u32(&r);
    g->num_tris = rd_u32(&r);
    g->num_verts = rd_u32(&r);
    g->num_morph = rd_u32(&r);
    if (version < 0x34000) {
        g->ambient = rd_f32(&r); g->specular = rd_f32(&r); g->diffuse = rd_f32(&r);
    }
    if (r.err) return ORWF_ERR_TRUNCATED;
    g->num_tex_sets = tex_sets_of(g->flags);
    nv = g->num_verts;
    if (g->flags & ORWF_GEO_NATIVE) {
        g->native_struct_size = (uint32_t)rd_left(&r);
        g->native_struct = ALLOC_N(a, uint8_t, g->native_struct_size);
        if (!g->native_struct) return ORWF_ERR_NOMEM;
        rd_bytes(&r, g->native_struct, g->native_struct_size);
    } else {
        {   /* valida tamanhos antes de alocar (contadores corrompidos) */
            uint64_t need = (uint64_t)g->num_tris * 8u +
                            (uint64_t)nv * (((g->flags & ORWF_GEO_PRELIT) ? 4u : 0u) + g->num_tex_sets * 8u);
            if (nv > 0x1000000 || g->num_tris > 0x1000000 || need > rd_left(&r))
                return ORWF_ERR_TRUNCATED;
        }
        if (g->flags & ORWF_GEO_PRELIT) {
            g->prelit = ALLOC_N(a, orwf_rgba, nv);
            if (!g->prelit) return ORWF_ERR_NOMEM;
            rd_bytes(&r, g->prelit, (size_t)nv * 4);
        }
        for (k = 0; k < g->num_tex_sets; k++) {
            g->uv[k] = ALLOC_N(a, orwf_uv, nv);
            if (!g->uv[k]) return ORWF_ERR_NOMEM;
            for (i = 0; i < nv; i++) { g->uv[k][i].u = rd_f32(&r); g->uv[k][i].v = rd_f32(&r); }
        }
        g->tris = ALLOC_N(a, orwf_tri, g->num_tris);
        if (!g->tris) return ORWF_ERR_NOMEM;
        for (i = 0; i < g->num_tris; i++) {
            /* ordem no arquivo: v1, v0, material, v2 */
            g->tris[i].v[1] = rd_u16(&r);
            g->tris[i].v[0] = rd_u16(&r);
            g->tris[i].mat  = rd_u16(&r);
            g->tris[i].v[2] = rd_u16(&r);
        }
        if (g->num_morph > 256) return ORWF_ERR_BADCHUNK;
        g->morph = ALLOC_N(a, orwf_morph_target, g->num_morph);
        if (!g->morph) return ORWF_ERR_NOMEM;
        for (k = 0; k < g->num_morph; k++) {
            orwf_morph_target *m = &g->morph[k];
            uint32_t has_v, has_n;
            for (i = 0; i < 4; i++) m->sphere[i] = rd_f32(&r);
            has_v = rd_u32(&r); has_n = rd_u32(&r);
            if ((uint64_t)nv * 12u * ((has_v ? 1u : 0u) + (has_n ? 1u : 0u)) > rd_left(&r))
                return ORWF_ERR_TRUNCATED;
            if (has_v) {
                m->verts = ALLOC_N(a, orwf_v3, nv);
                if (!m->verts) return ORWF_ERR_NOMEM;
                for (i = 0; i < nv; i++) {
                    m->verts[i].x = rd_f32(&r); m->verts[i].y = rd_f32(&r); m->verts[i].z = rd_f32(&r);
                }
            }
            if (has_n) {
                m->normals = ALLOC_N(a, orwf_v3, nv);
                if (!m->normals) return ORWF_ERR_NOMEM;
                for (i = 0; i < nv; i++) {
                    m->normals[i].x = rd_f32(&r); m->normals[i].y = rd_f32(&r); m->normals[i].z = rd_f32(&r);
                }
            }
        }
        if (r.err) return ORWF_ERR_TRUNCATED;
    }
    e = orwf_read_matlist(a, orwf_chunk_find(gc, ORWF_ID_MATLIST), version,
                          &g->num_materials, &g->mat_refs, &g->materials);
    if (e != ORWF_OK) return e;

    ext = orwf_chunk_find(gc, ORWF_ID_EXTENSION);
    g->ext_other = orwf_ext_filter(a, ext, NULL, 0);
    for (c = ext ? ext->child : NULL; c; c = c->next) {
        if (c->is_container) continue;
        if (c->type == ORWF_ID_BINMESH) {
            e = orwf_read_binmesh(a, c, (g->flags & ORWF_GEO_NATIVE) != 0,
                                  &g->mesh_flags, &g->num_meshes, &g->mesh_total, &g->meshes);
            if (e != ORWF_OK) return e;
            g->has_binmesh = 1;
        } else if (c->type == ORWF_ID_SKIN && !(g->flags & ORWF_GEO_NATIVE)) {
            g->skin = (orwf_skin *)orwf_alloc(a, sizeof(orwf_skin));
            if (!g->skin) return ORWF_ERR_NOMEM;
            if ((e = read_skin(a, c, nv, g->skin)) != ORWF_OK) return e;
        }
    }
    return ORWF_OK;
}

static orwf_chunk *write_geometry(orwf_arena *a, uint32_t libid, const orwf_geometry *g)
{
    static const uint32_t owned[2] = { ORWF_ID_BINMESH, ORWF_ID_SKIN };
    orwf_chunk *gc = orwf_chunk_new(a, ORWF_ID_GEOMETRY, libid, 1), *gen[2] = { NULL, NULL };
    uint32_t version = orwf_version_of(libid), i, k, nv = g->num_verts;
    orwf_wr w;
    int native = (g->flags & ORWF_GEO_NATIVE) != 0;
    if (!gc) return NULL;
    wr_init(&w);
    wr_u32(&w, g->flags); wr_u32(&w, g->num_tris); wr_u32(&w, nv); wr_u32(&w, g->num_morph);
    if (version < 0x34000) { wr_f32(&w, g->ambient); wr_f32(&w, g->specular); wr_f32(&w, g->diffuse); }
    if (native) {
        wr_bytes(&w, g->native_struct, g->native_struct_size);
    } else {
        if (g->flags & ORWF_GEO_PRELIT) wr_bytes(&w, g->prelit, (size_t)nv * 4);
        for (k = 0; k < g->num_tex_sets; k++)
            for (i = 0; i < nv; i++) { wr_f32(&w, g->uv[k][i].u); wr_f32(&w, g->uv[k][i].v); }
        for (i = 0; i < g->num_tris; i++) {
            wr_u16(&w, g->tris[i].v[1]); wr_u16(&w, g->tris[i].v[0]);
            wr_u16(&w, g->tris[i].mat);  wr_u16(&w, g->tris[i].v[2]);
        }
        for (k = 0; k < g->num_morph; k++) {
            const orwf_morph_target *m = &g->morph[k];
            for (i = 0; i < 4; i++) wr_f32(&w, m->sphere[i]);
            wr_u32(&w, m->verts ? 1u : 0u); wr_u32(&w, m->normals ? 1u : 0u);
            if (m->verts)
                for (i = 0; i < nv; i++) { wr_f32(&w, m->verts[i].x); wr_f32(&w, m->verts[i].y); wr_f32(&w, m->verts[i].z); }
            if (m->normals)
                for (i = 0; i < nv; i++) { wr_f32(&w, m->normals[i].x); wr_f32(&w, m->normals[i].y); wr_f32(&w, m->normals[i].z); }
        }
    }
    orwf_chunk_append(gc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    orwf_chunk_append(gc, orwf_write_matlist(a, libid, g->num_materials, g->mat_refs, g->materials));
    if (g->has_binmesh)
        gen[0] = orwf_write_binmesh(a, libid, g->mesh_flags, g->num_meshes, g->mesh_total, g->meshes);
    if (g->skin) gen[1] = write_skin(a, libid, nv, g->skin);
    /* Em geometria nativa o skin fica preservado bruto (nao e "owned"). */
    orwf_chunk_append(gc, orwf_build_ext(a, libid, g->ext_other, owned, native ? 1 : 2, gen, 2));
    return gc;
}

/* ------------------------------- clump ----------------------------- */
orwf_err orwf_clump_read(orwf_arena *a, const orwf_chunk *cc, orwf_clump **out)
{
    orwf_clump *cl;
    const orwf_chunk *st, *c, *gl;
    orwf_rd r;
    orwf_err e;
    uint32_t ia = 0, il = 0, ic = 0, i;
    *out = NULL;
    if (!cc || cc->type != ORWF_ID_CLUMP || !cc->is_container) return ORWF_ERR_BADCHUNK;
    cl = (orwf_clump *)orwf_alloc(a, sizeof *cl);
    if (!cl) return ORWF_ERR_NOMEM;
    cl->version = orwf_version_of(cc->libid);
    cl->build = orwf_build_of(cc->libid);
    st = orwf_chunk_find(cc, ORWF_ID_STRUCT);
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    cl->num_atomics = rd_u32(&r);
    if (st->size >= 12) { cl->num_lights = rd_u32(&r); cl->num_cameras = rd_u32(&r); }
    if (cl->num_atomics > 0x10000 || cl->num_lights > 0x10000 || cl->num_cameras > 0x10000)
        return ORWF_ERR_BADCHUNK;

    if ((e = read_framelist(a, orwf_chunk_find(cc, ORWF_ID_FRAMELIST), cl)) != ORWF_OK) return e;

    gl = orwf_chunk_find(cc, ORWF_ID_GEOMLIST);
    if (gl) {
        const orwf_chunk *gst = orwf_chunk_find(gl, ORWF_ID_STRUCT);
        uint32_t k = 0;
        if (!gst) return ORWF_ERR_BADCHUNK;
        rd_init(&r, gst->data, gst->size);
        cl->num_geometries = rd_u32(&r);
        if (cl->num_geometries > 0x10000) return ORWF_ERR_BADCHUNK;
        cl->geometries = ALLOC_N(a, orwf_geometry, cl->num_geometries);
        if (!cl->geometries) return ORWF_ERR_NOMEM;
        for (c = gl->child; c && k < cl->num_geometries; c = c->next)
            if (c->type == ORWF_ID_GEOMETRY && c->is_container)
                if ((e = read_geometry(a, c, &cl->geometries[k++])) != ORWF_OK) return e;
        if (k != cl->num_geometries) return ORWF_ERR_BADCHUNK;
    }

    cl->atomics = ALLOC_N(a, orwf_atomic, cl->num_atomics);
    cl->lights = ALLOC_N(a, orwf_light, cl->num_lights);
    cl->cameras = ALLOC_N(a, orwf_camera, cl->num_cameras);
    if (!cl->atomics || !cl->lights || !cl->cameras) return ORWF_ERR_NOMEM;

    for (c = st->next; c; c = c->next) {
        if (c->type == ORWF_ID_ATOMIC && c->is_container && ia < cl->num_atomics) {
            orwf_atomic *at = &cl->atomics[ia++];
            const orwf_chunk *as = orwf_chunk_find(c, ORWF_ID_STRUCT);
            if (!as) return ORWF_ERR_BADCHUNK;
            rd_init(&r, as->data, as->size);
            at->frame = rd_i32(&r); at->geometry = rd_i32(&r);
            at->flags = rd_u32(&r); at->unused = rd_u32(&r);
            at->ext_other = orwf_ext_filter(a, orwf_chunk_find(c, ORWF_ID_EXTENSION), NULL, 0);
        } else if (c->type == ORWF_ID_STRUCT && c->next && c->next->is_container &&
                   (c->next->type == ORWF_ID_LIGHT || c->next->type == ORWF_ID_CAMERA)) {
            int32_t frame;
            const orwf_chunk *obj = c->next, *os = orwf_chunk_find(obj, ORWF_ID_STRUCT);
            rd_init(&r, c->data, c->size);
            frame = rd_i32(&r);
            if (!os) return ORWF_ERR_BADCHUNK;
            if (obj->type == ORWF_ID_LIGHT && il < cl->num_lights) {
                orwf_light *l = &cl->lights[il++];
                l->frame = frame;
                rd_init(&r, os->data, os->size);
                l->radius = rd_f32(&r); l->r = rd_f32(&r); l->g = rd_f32(&r); l->b = rd_f32(&r);
                l->minus_cos_angle = rd_f32(&r);
                l->flags = rd_u16(&r); l->type = rd_u16(&r);
                l->ext_other = orwf_ext_filter(a, orwf_chunk_find(obj, ORWF_ID_EXTENSION), NULL, 0);
            } else if (obj->type == ORWF_ID_CAMERA && ic < cl->num_cameras) {
                orwf_camera *cam = &cl->cameras[ic++];
                cam->frame = frame;
                cam->raw = os->data; cam->raw_size = os->size;
                cam->ext_other = orwf_ext_filter(a, orwf_chunk_find(obj, ORWF_ID_EXTENSION), NULL, 0);
            }
            c = obj;
        }
    }
    cl->num_atomics = ia; cl->num_lights = il; cl->num_cameras = ic;
    for (i = 0; i < ia; i++)
        if (cl->atomics[i].frame >= (int32_t)cl->num_frames ||
            cl->atomics[i].geometry >= (int32_t)cl->num_geometries)
            return ORWF_ERR_BADCHUNK;
    cl->ext_other = orwf_ext_filter(a, orwf_chunk_find(cc, ORWF_ID_EXTENSION), NULL, 0);
    *out = cl;
    return ORWF_OK;
}

static orwf_chunk *plain_ext(orwf_arena *a, uint32_t libid, const orwf_chunk *orig)
{
    return orwf_build_ext(a, libid, orig, NULL, 0, NULL, 0);
}

orwf_err orwf_clump_write(orwf_arena *a, const orwf_clump *cl, orwf_chunk **out)
{
    uint32_t libid = orwf_make_libid(cl->version, cl->build), i;
    orwf_chunk *cc = orwf_chunk_new(a, ORWF_ID_CLUMP, libid, 1), *gl;
    orwf_wr w;
    *out = NULL;
    if (!cc) return ORWF_ERR_NOMEM;
    wr_init(&w);
    wr_u32(&w, cl->num_atomics);
    if (cl->version > 0x33000) { wr_u32(&w, cl->num_lights); wr_u32(&w, cl->num_cameras); }
    orwf_chunk_append(cc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    orwf_chunk_append(cc, write_framelist(a, libid, cl));

    gl = orwf_chunk_new(a, ORWF_ID_GEOMLIST, libid, 1);
    wr_init(&w);
    wr_u32(&w, cl->num_geometries);
    orwf_chunk_append(gl, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    for (i = 0; i < cl->num_geometries; i++)
        orwf_chunk_append(gl, write_geometry(a, libid, &cl->geometries[i]));
    orwf_chunk_append(cc, gl);

    for (i = 0; i < cl->num_atomics; i++) {
        const orwf_atomic *at = &cl->atomics[i];
        orwf_chunk *ac = orwf_chunk_new(a, ORWF_ID_ATOMIC, libid, 1);
        wr_init(&w);
        wr_i32(&w, at->frame); wr_i32(&w, at->geometry);
        wr_u32(&w, at->flags); wr_u32(&w, at->unused);
        orwf_chunk_append(ac, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
        orwf_chunk_append(ac, plain_ext(a, libid, at->ext_other));
        orwf_chunk_append(cc, ac);
    }
    for (i = 0; i < cl->num_lights; i++) {
        const orwf_light *l = &cl->lights[i];
        orwf_chunk *lc = orwf_chunk_new(a, ORWF_ID_LIGHT, libid, 1);
        wr_init(&w); wr_i32(&w, l->frame);
        orwf_chunk_append(cc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
        wr_init(&w);
        wr_f32(&w, l->radius); wr_f32(&w, l->r); wr_f32(&w, l->g); wr_f32(&w, l->b);
        wr_f32(&w, l->minus_cos_angle); wr_u16(&w, l->flags); wr_u16(&w, l->type);
        orwf_chunk_append(lc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
        orwf_chunk_append(lc, plain_ext(a, libid, l->ext_other));
        orwf_chunk_append(cc, lc);
    }
    for (i = 0; i < cl->num_cameras; i++) {
        const orwf_camera *cam = &cl->cameras[i];
        orwf_chunk *kc = orwf_chunk_new(a, ORWF_ID_CAMERA, libid, 1);
        wr_init(&w); wr_i32(&w, cam->frame);
        orwf_chunk_append(cc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
        orwf_chunk_append(kc, orwf_chunk_leaf(a, ORWF_ID_STRUCT, libid, cam->raw, cam->raw_size));
        orwf_chunk_append(kc, plain_ext(a, libid, cam->ext_other));
        orwf_chunk_append(cc, kc);
    }
    orwf_chunk_append(cc, plain_ext(a, libid, cl->ext_other));
    *out = cc;
    return ORWF_OK;
}
