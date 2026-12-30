/* orwf - nucleo: memoria, versoes, arvore de chunks, materiais (MIT) */
#include "orwf_internal.h"
#include <stdio.h>
#include <stdlib.h>

const char *orwf_strerror(orwf_err e)
{
    switch (e) {
    case ORWF_OK:              return "ok";
    case ORWF_ERR_NOMEM:       return "memoria insuficiente";
    case ORWF_ERR_TRUNCATED:   return "dados truncados";
    case ORWF_ERR_BADCHUNK:    return "chunk invalido ou inesperado";
    case ORWF_ERR_UNSUPPORTED: return "recurso nao suportado";
    case ORWF_ERR_IO:          return "erro de entrada/saida";
    }
    return "erro desconhecido";
}

/* ----------------------------- arena ------------------------------ */
/* P26 (13/11/2026, alteração deste projeto; ver o orwf.h): linear sobre o bloco de quem chama, sem heap aqui dentro */
void orwf_arena_usar(orwf_arena *a, void *bloco, size_t tamanho)
{
    a->base = (unsigned char *)bloco;
    a->size = bloco ? tamanho : 0;
    a->used = 0;
}

void *orwf_alloc(orwf_arena *a, size_t size)
{
    size_t o = (a->used + 15u) & ~(size_t)15u, t = size ? size : 1;
    if (!a->base || o > a->size || t > a->size - o) return NULL;
    a->used = o + t;
    memset(a->base + o, 0, t);
    return a->base + o;
}

void orwf_arena_free(orwf_arena *a)
{
    a->used = 0;
}

char *orwf_strdup(orwf_arena *a, const char *s, size_t n)
{
    char *d = (char *)orwf_alloc(a, n + 1);
    if (d) memcpy(d, s, n);
    return d;
}

/* ----------------------------- versao ----------------------------- */
uint32_t orwf_version_of(uint32_t libid)
{
    if (libid & 0xFFFF0000u)
        return (((libid >> 14) & 0x3FF00u) + 0x30000u) | ((libid >> 16) & 0x3Fu);
    return libid << 8;                 /* formato antigo (< 3.1) */
}

uint32_t orwf_build_of(uint32_t libid)
{
    return (libid & 0xFFFF0000u) ? (libid & 0xFFFFu) : 0;
}

uint32_t orwf_make_libid(uint32_t version, uint32_t build)
{
    if (version < 0x31000u)
        return version >> 8;
    return (((version - 0x30000u) & 0x3FF00u) << 14) |
           ((version & 0x3Fu) << 16) | (build & 0xFFFFu);
}

/* ------------------------------ escritor --------------------------- */
void wr_init(orwf_wr *w) { w->p = NULL; w->len = w->cap = 0; w->err = 0; }
static void wr_free(orwf_wr *w) { free(w->p); wr_init(w); }

void wr_bytes(orwf_wr *w, const void *src, size_t n)
{
    if (w->err || n == 0) return;
    if (w->len + n > w->cap) {
        size_t ncap = w->cap ? w->cap : 256;
        uint8_t *np;
        while (ncap < w->len + n) ncap *= 2;
        np = (uint8_t *)realloc(w->p, ncap);
        if (!np) { w->err = 1; return; }
        w->p = np; w->cap = ncap;
    }
    if (src) memcpy(w->p + w->len, src, n);
    else     memset(w->p + w->len, 0, n);
    w->len += n;
}

orwf_chunk *wr_to_leaf(orwf_arena *a, orwf_wr *w, uint32_t type, uint32_t libid)
{
    orwf_chunk *c = w->err ? NULL : orwf_chunk_leaf(a, type, libid, w->p, (uint32_t)w->len);
    wr_free(w);
    return c;
}

/* --------------------------- arvore de chunks ---------------------- */
static int is_container_type(uint32_t t)
{
    switch (t) {
    case ORWF_ID_EXTENSION: case ORWF_ID_CAMERA: case ORWF_ID_TEXTURE:
    case ORWF_ID_MATERIAL: case ORWF_ID_MATLIST: case ORWF_ID_ATOMICSECT:
    case ORWF_ID_PLANESECT: case ORWF_ID_WORLD: case ORWF_ID_FRAMELIST:
    case ORWF_ID_GEOMETRY: case ORWF_ID_CLUMP: case ORWF_ID_LIGHT:
    case ORWF_ID_ATOMIC: case ORWF_ID_TEXNATIVE: case ORWF_ID_TEXDICT:
    case ORWF_ID_GEOMLIST: case ORWF_ID_PITEXDICT: case ORWF_ID_UVANIMDICT:
        return 1;
    }
    return 0;
}

orwf_chunk *orwf_chunk_new(orwf_arena *a, uint32_t type, uint32_t libid, int container)
{
    orwf_chunk *c = (orwf_chunk *)orwf_alloc(a, sizeof *c);
    if (c) { c->type = type; c->libid = libid; c->is_container = container; }
    return c;
}

orwf_chunk *orwf_chunk_leaf(orwf_arena *a, uint32_t type, uint32_t libid,
                            const void *data, uint32_t size)
{
    orwf_chunk *c = orwf_chunk_new(a, type, libid, 0);
    if (!c) return NULL;
    c->size = size;
    c->data = (uint8_t *)orwf_alloc(a, size);
    if (!c->data) return NULL;
    if (data && size) memcpy(c->data, data, size);
    return c;
}

void orwf_chunk_append(orwf_chunk *parent, orwf_chunk *child)
{
    orwf_chunk **pp = &parent->child;
    while (*pp) pp = &(*pp)->next;
    *pp = child;
}

orwf_chunk *orwf_chunk_find(const orwf_chunk *parent, uint32_t type)
{
    orwf_chunk *c;
    for (c = parent ? parent->child : NULL; c; c = c->next)
        if (c->type == type) return c;
    return NULL;
}

uint32_t orwf_chunk_count(const orwf_chunk *parent, uint32_t type)
{
    uint32_t n = 0; orwf_chunk *c;
    for (c = parent ? parent->child : NULL; c; c = c->next)
        if (c->type == type) n++;
    return n;
}

/* P39 (13/11/2026), as recursões declaradas para a checagem da pilha (ps1cli pilha --ps2):
 * pilha: parse_seq repete no máximo 65 vezes (o "depth > 64" abaixo recusa o resto)
 * pilha: orwf_serialized_size repete no máximo ORWF_ARVORE_MAX vezes
 * pilha: orwf_serialize repete no máximo ORWF_ARVORE_MAX vezes
 * pilha: orwf_clone_list repete no máximo ORWF_ARVORE_MAX vezes
 * A árvore de chunks mais funda que aparece: a do parse (65 níveis) ou a que o write_sector monta de um mundo lido
 * (os 128 níveis de setores do read_sector, mais o mundo, o struct e a folha). */
#define ORWF_ARVORE_MAX 131

/* Le uma sequencia de chunks que deve ocupar exatamente [p, p+len). */
static orwf_err parse_seq(orwf_arena *a, const uint8_t *p, size_t len,
                          orwf_chunk **out, int depth, int strict, size_t *pad)
{
    orwf_chunk *head = NULL, **tail = &head;
    size_t pos = 0;
    if (depth > 64) return ORWF_ERR_BADCHUNK;
    while (len - pos >= 12) {
        orwf_rd r; uint32_t type, size, libid; orwf_chunk *c;
        rd_init(&r, p + pos, 12);
        type = rd_u32(&r); size = rd_u32(&r); libid = rd_u32(&r);
        if (size > len - pos - 12) {
            if (strict) return ORWF_ERR_TRUNCATED;
            break;                      /* lixo no fim do arquivo */
        }
        c = NULL;
        if (is_container_type(type)) {
            orwf_chunk *kids = NULL;
            size_t pad = 0;
            if (parse_seq(a, p + pos + 12, size, &kids, depth + 1, 1, &pad) == ORWF_OK) {
                c = orwf_chunk_new(a, type, libid, 1);
                if (!c) return ORWF_ERR_NOMEM;
                c->child = kids;
                c->pad_size = (uint32_t)pad;
                c->pad = pad ? (uint8_t *)(p + pos + 12 + size - pad) : NULL;
            }
        }
        if (!c) {
            c = orwf_chunk_new(a, type, libid, 0);
            if (!c) return ORWF_ERR_NOMEM;
            c->data = (uint8_t *)(p + pos + 12);   /* aponta para o buffer */
            c->size = size;
        }
        *tail = c; tail = &c->next;
        pos += 12 + (size_t)size;
    }
    /* Alguns exportadores alinham o container com ate 3 bytes extras. */
    if (strict && pos != len && !(pad && head && len - pos < 4)) return ORWF_ERR_BADCHUNK;
    if (pad) *pad = len - pos;
    *out = head;
    return ORWF_OK;
}

orwf_err orwf_parse(orwf_arena *a, const uint8_t *buf, size_t len, orwf_chunk **out_roots)
{
    *out_roots = NULL;
    if (len < 12) return ORWF_ERR_TRUNCATED;
    return parse_seq(a, buf, len, out_roots, 0, 0, NULL);
}

orwf_err orwf_parse_children(orwf_arena *a, orwf_chunk *leaf)
{
    orwf_chunk *kids = NULL;
    orwf_err e;
    if (leaf->is_container) return ORWF_OK;
    e = parse_seq(a, leaf->data, leaf->size, &kids, 1, 1, NULL);
    if (e != ORWF_OK) return e;
    leaf->is_container = 1;
    leaf->child = kids;
    return ORWF_OK;
}

static size_t payload_size(const orwf_chunk *c)
{
    return c->is_container ? orwf_serialized_size(c->child, 1) + c->pad_size : c->size;
}

size_t orwf_serialized_size(const orwf_chunk *c, int with_siblings)
{
    size_t n = 0;
    for (; c; c = with_siblings ? c->next : NULL)
        n += 12 + payload_size(c);
    return n;
}

size_t orwf_serialize(const orwf_chunk *c, uint8_t *buf, int with_siblings)
{
    size_t pos = 0;
    for (; c; c = with_siblings ? c->next : NULL) {
        uint32_t sz = (uint32_t)payload_size(c), h[3];
        int i;
        h[0] = c->type; h[1] = sz; h[2] = c->libid;
        for (i = 0; i < 12; i++) buf[pos + i] = (uint8_t)(h[i / 4] >> (8 * (i % 4)));
        pos += 12;
        if (c->is_container) {
            pos += orwf_serialize(c->child, buf + pos, 1);
            if (c->pad_size) { memcpy(buf + pos, c->pad, c->pad_size); pos += c->pad_size; }
        }
        else { if (sz) memcpy(buf + pos, c->data, sz); pos += sz; }
    }
    return pos;
}

static orwf_chunk *orwf_clone_list(orwf_arena *a, const orwf_chunk *c)
{
    orwf_chunk *head = NULL, **tail = &head;
    for (; c; c = c->next) {
        orwf_chunk *n = orwf_chunk_new(a, c->type, c->libid, c->is_container);
        if (!n) return NULL;
        n->data = c->data; n->size = c->size;
        n->pad = c->pad; n->pad_size = c->pad_size;
        if (c->is_container) n->child = orwf_clone_list(a, c->child);
        *tail = n; tail = &n->next;
    }
    return head;
}

orwf_chunk *orwf_ext_filter(orwf_arena *a, const orwf_chunk *ext,
                            const uint32_t *skip, int nskip)
{
    orwf_chunk *head = NULL, **tail = &head, *c;
    (void)skip; (void)nskip;
    /* Guardamos TODAS as extensoes na ordem original; as interpretadas sao
     * substituidas na escrita (veja build_ext em cada modulo). */
    for (c = ext ? ext->child : NULL; c; c = c->next) {
        orwf_chunk *n = orwf_chunk_new(a, c->type, c->libid, c->is_container);
        if (!n) return NULL;
        n->data = c->data; n->size = c->size; n->child = c->child;
        *tail = n; tail = &n->next;
    }
    return head;
}

orwf_chunk *orwf_build_ext(orwf_arena *a, uint32_t libid, const orwf_chunk *orig,
                           const uint32_t *owned, int nowned,
                           orwf_chunk **gen, int ngen)
{
    orwf_chunk *ext = orwf_chunk_new(a, ORWF_ID_EXTENSION, libid, 1);
    int used[16] = { 0 }, i;
    const orwf_chunk *c;
    if (!ext || ngen > 16) return NULL;
    for (c = orig; c; c = c->next) {
        int is_owned = 0;
        for (i = 0; i < nowned; i++) if (owned[i] == c->type) is_owned = 1;
        if (!is_owned) {
            orwf_chunk *n = orwf_chunk_new(a, c->type, c->libid, c->is_container);
            if (!n) return NULL;
            n->data = c->data; n->size = c->size;
            n->child = c->is_container ? orwf_clone_list(a, c->child) : NULL;
            orwf_chunk_append(ext, n);
            continue;
        }
        for (i = 0; i < ngen; i++)
            if (!used[i] && gen[i] && gen[i]->type == c->type) {
                used[i] = 1; gen[i]->next = NULL;
                orwf_chunk_append(ext, gen[i]);
                break;
            }
    }
    for (i = 0; i < ngen; i++)
        if (!used[i] && gen[i]) { gen[i]->next = NULL; orwf_chunk_append(ext, gen[i]); }
    return ext;
}

/* ------------------------------ arquivos --------------------------- */
orwf_err orwf_read_file(const char *path, uint8_t **data, size_t *len)
{
    FILE *f = fopen(path, "rb");
    long n;
    *data = NULL; *len = 0;
    if (!f) return ORWF_ERR_IO;
    if (fseek(f, 0, SEEK_END) != 0 || (n = ftell(f)) < 0) { fclose(f); return ORWF_ERR_IO; }
    rewind(f);
    *data = (uint8_t *)malloc((size_t)n + 1);
    if (!*data) { fclose(f); return ORWF_ERR_NOMEM; }
    if (fread(*data, 1, (size_t)n, f) != (size_t)n) {
        free(*data); *data = NULL; fclose(f); return ORWF_ERR_IO;
    }
    fclose(f);
    *len = (size_t)n;
    return ORWF_OK;
}

orwf_err orwf_write_file(const char *path, const uint8_t *data, size_t len)
{
    FILE *f = fopen(path, "wb");
    size_t ok;
    if (!f) return ORWF_ERR_IO;
    ok = fwrite(data, 1, len, f);
    if (fclose(f) != 0 || ok != len) return ORWF_ERR_IO;
    return ORWF_OK;
}

orwf_err orwf_write_tree(const char *path, const orwf_chunk *roots)
{
    size_t n = orwf_serialized_size(roots, 1);
    uint8_t *buf = (uint8_t *)malloc(n ? n : 1);
    orwf_err e;
    if (!buf) return ORWF_ERR_NOMEM;
    orwf_serialize(roots, buf, 1);
    e = orwf_write_file(path, buf, n);
    free(buf);
    return e;
}

/* --------------------------- strings ------------------------------ */
orwf_chunk *orwf_string_chunk(orwf_arena *a, const char *s, uint32_t libid)
{
    size_t n = s ? strlen(s) : 0;
    uint32_t padded = (uint32_t)((n + 4) & ~(size_t)3);   /* inclui o NUL */
    orwf_chunk *c = orwf_chunk_leaf(a, ORWF_ID_STRING, libid, NULL, padded);
    if (c && n) memcpy(c->data, s, n);
    return c;
}

static char *read_string(orwf_arena *a, const orwf_chunk *c)
{
    size_t n = 0;
    if (!c || c->is_container) return orwf_strdup(a, "", 0);
    while (n < c->size && c->data[n]) n++;
    return orwf_strdup(a, (const char *)c->data, n);
}

/* Reusa o chunk String original quando o texto e identico. */
static orwf_chunk *string_or_source(orwf_arena *a, const char *s,
                                    const orwf_chunk *src, uint32_t libid)
{
    if (src && !src->is_container && src->type == ORWF_ID_STRING && s) {
        size_t n = 0;
        while (n < src->size && src->data[n]) n++;
        if (n == strlen(s) && memcmp(src->data, s, n) == 0)
            return orwf_chunk_leaf(a, ORWF_ID_STRING, libid, src->data, src->size);
    }
    return orwf_string_chunk(a, s, libid);
}

/* --------------------------- texturas ----------------------------- */
static orwf_err read_texture(orwf_arena *a, const orwf_chunk *tc, orwf_texture *t)
{
    const orwf_chunk *st = orwf_chunk_find(tc, ORWF_ID_STRUCT), *s;
    orwf_rd r;
    uint32_t fa;
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    fa = st->size >= 4 ? rd_u32(&r) : rd_u16(&r);
    t->filter = (uint8_t)(fa & 0xFF);
    t->addr_u = (uint8_t)((fa >> 8) & 0xF);
    t->addr_v = (uint8_t)((fa >> 12) & 0xF);
    t->extra_flags = (uint16_t)(fa >> 16);
    s = orwf_chunk_find(tc, ORWF_ID_STRING);
    t->name = read_string(a, s);
    t->mask = read_string(a, s ? s->next : NULL);
    t->src_name = s;
    t->src_mask = s ? s->next : NULL;
    t->ext_other = orwf_ext_filter(a, orwf_chunk_find(tc, ORWF_ID_EXTENSION), NULL, 0);
    return ORWF_OK;
}

static orwf_chunk *write_texture(orwf_arena *a, uint32_t libid, const orwf_texture *t)
{
    orwf_chunk *tc = orwf_chunk_new(a, ORWF_ID_TEXTURE, libid, 1), *ext;
    orwf_wr w;
    if (!tc) return NULL;
    wr_init(&w);
    wr_u32(&w, (uint32_t)t->filter | ((uint32_t)t->addr_u << 8) |
               ((uint32_t)t->addr_v << 12) | ((uint32_t)t->extra_flags << 16));
    orwf_chunk_append(tc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    orwf_chunk_append(tc, string_or_source(a, t->name, t->src_name, libid));
    orwf_chunk_append(tc, string_or_source(a, t->mask, t->src_mask, libid));
    ext = orwf_chunk_new(a, ORWF_ID_EXTENSION, libid, 1);
    if (!ext) return NULL; /* AEC: a arena acabou */
    ext->child = orwf_clone_list(a, t->ext_other);
    orwf_chunk_append(tc, ext);
    return tc;
}

/* --------------------------- materiais ---------------------------- */
static orwf_err read_material(orwf_arena *a, const orwf_chunk *mc,
                              uint32_t version, orwf_material *m)
{
    const orwf_chunk *st = orwf_chunk_find(mc, ORWF_ID_STRUCT), *tc;
    orwf_rd r;
    uint32_t textured;
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    m->flags = rd_u32(&r);
    m->color.r = rd_u8(&r); m->color.g = rd_u8(&r);
    m->color.b = rd_u8(&r); m->color.a = rd_u8(&r);
    m->unused = rd_i32(&r);
    textured = rd_u32(&r);
    m->ambient = m->specular = m->diffuse = 1.0f;
    if (version > 0x30400 && rd_left(&r) >= 12) {
        m->ambient = rd_f32(&r); m->specular = rd_f32(&r); m->diffuse = rd_f32(&r);
    }
    if (r.err) return ORWF_ERR_TRUNCATED;
    tc = orwf_chunk_find(mc, ORWF_ID_TEXTURE);
    if (textured && tc) {
        orwf_err e;
        m->texture = (orwf_texture *)orwf_alloc(a, sizeof(orwf_texture));
        if (!m->texture) return ORWF_ERR_NOMEM;
        if ((e = read_texture(a, tc, m->texture)) != ORWF_OK) return e;
    }
    m->ext_other = orwf_ext_filter(a, orwf_chunk_find(mc, ORWF_ID_EXTENSION), NULL, 0);
    return ORWF_OK;
}

static orwf_chunk *write_material(orwf_arena *a, uint32_t libid, const orwf_material *m)
{
    orwf_chunk *mc = orwf_chunk_new(a, ORWF_ID_MATERIAL, libid, 1), *ext;
    orwf_wr w;
    if (!mc) return NULL;
    wr_init(&w);
    wr_u32(&w, m->flags);
    wr_u8(&w, m->color.r); wr_u8(&w, m->color.g); wr_u8(&w, m->color.b); wr_u8(&w, m->color.a);
    wr_i32(&w, m->unused);
    wr_u32(&w, m->texture ? 1u : 0u);
    if (orwf_version_of(libid) > 0x30400) {
        wr_f32(&w, m->ambient); wr_f32(&w, m->specular); wr_f32(&w, m->diffuse);
    }
    orwf_chunk_append(mc, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    if (m->texture) orwf_chunk_append(mc, write_texture(a, libid, m->texture));
    ext = orwf_chunk_new(a, ORWF_ID_EXTENSION, libid, 1);
    if (!ext) return NULL; /* AEC: a arena acabou */
    ext->child = orwf_clone_list(a, m->ext_other);
    orwf_chunk_append(mc, ext);
    return mc;
}

orwf_err orwf_read_matlist(orwf_arena *a, const orwf_chunk *ml, uint32_t version,
                           uint32_t *num, int32_t **refs, orwf_material **mats)
{
    const orwf_chunk *st, *c;
    orwf_rd r;
    uint32_t i, n, unique = 0, k = 0;
    *num = 0; *refs = NULL; *mats = NULL;
    if (!ml) return ORWF_OK;
    st = orwf_chunk_find(ml, ORWF_ID_STRUCT);
    if (!st) return ORWF_ERR_BADCHUNK;
    rd_init(&r, st->data, st->size);
    n = rd_u32(&r);
    if (n > 0x100000 || (size_t)n * 4 > rd_left(&r)) return ORWF_ERR_TRUNCATED;
    *refs = (int32_t *)orwf_alloc(a, n * sizeof(int32_t));
    for (i = 0; i < n; i++) {
        (*refs)[i] = rd_i32(&r);
        if ((*refs)[i] < 0) unique++;
    }
    *mats = (orwf_material *)orwf_alloc(a, (unique ? unique : 1) * sizeof(orwf_material));
    if (!*refs || !*mats) return ORWF_ERR_NOMEM;
    for (c = ml->child; c && k < unique; c = c->next) {
        orwf_err e;
        if (c->type != ORWF_ID_MATERIAL) continue;
        if ((e = read_material(a, c, version, &(*mats)[k++])) != ORWF_OK) return e;
    }
    if (k != unique) return ORWF_ERR_BADCHUNK;
    *num = n;
    return ORWF_OK;
}

orwf_chunk *orwf_write_matlist(orwf_arena *a, uint32_t libid, uint32_t num,
                               const int32_t *refs, const orwf_material *mats)
{
    orwf_chunk *ml = orwf_chunk_new(a, ORWF_ID_MATLIST, libid, 1);
    orwf_wr w;
    uint32_t i, k = 0;
    if (!ml) return NULL;
    wr_init(&w);
    wr_u32(&w, num);
    for (i = 0; i < num; i++) wr_i32(&w, refs[i]);
    orwf_chunk_append(ml, wr_to_leaf(a, &w, ORWF_ID_STRUCT, libid));
    for (i = 0; i < num; i++)
        if (refs[i] < 0) orwf_chunk_append(ml, write_material(a, libid, &mats[k++]));
    return ml;
}

/* ---------------------------- bin mesh ---------------------------- */
orwf_err orwf_read_binmesh(orwf_arena *a, const orwf_chunk *c, int native,
                           uint32_t *flags, uint32_t *num, uint32_t *total,
                           orwf_mesh **meshes)
{
    orwf_rd r;
    uint32_t i, j;
    rd_init(&r, c->data, c->size);
    *flags = rd_u32(&r); *num = rd_u32(&r); *total = rd_u32(&r);
    if (r.err || *num > 0x10000) return ORWF_ERR_TRUNCATED;
    *meshes = (orwf_mesh *)orwf_alloc(a, (*num ? *num : 1) * sizeof(orwf_mesh));
    if (!*meshes) return ORWF_ERR_NOMEM;
    for (i = 0; i < *num; i++) {
        orwf_mesh *m = &(*meshes)[i];
        m->num_indices = rd_u32(&r);
        m->material = rd_u32(&r);
        if (native) continue;
        if ((size_t)m->num_indices * 4 > rd_left(&r)) return ORWF_ERR_TRUNCATED;
        m->indices = (uint32_t *)orwf_alloc(a, (m->num_indices ? m->num_indices : 1) * 4);
        if (!m->indices) return ORWF_ERR_NOMEM;
        for (j = 0; j < m->num_indices; j++) m->indices[j] = rd_u32(&r);
    }
    return r.err ? ORWF_ERR_TRUNCATED : ORWF_OK;
}

orwf_chunk *orwf_write_binmesh(orwf_arena *a, uint32_t libid, uint32_t flags,
                               uint32_t num, uint32_t total, const orwf_mesh *meshes)
{
    orwf_wr w;
    uint32_t i, j;
    wr_init(&w);
    wr_u32(&w, flags); wr_u32(&w, num); wr_u32(&w, total);
    for (i = 0; i < num; i++) {
        wr_u32(&w, meshes[i].num_indices);
        wr_u32(&w, meshes[i].material);
        if (meshes[i].indices)
            for (j = 0; j < meshes[i].num_indices; j++) wr_u32(&w, meshes[i].indices[j]);
    }
    return wr_to_leaf(a, &w, ORWF_ID_BINMESH, libid);
}
