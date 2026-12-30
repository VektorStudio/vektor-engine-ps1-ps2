/* orwf - utilitarios internos de leitura/escrita de bytes (MIT) */
#ifndef ORWF_INTERNAL_H
#define ORWF_INTERNAL_H

#include "orwf.h"
#include <string.h>

/* Leitor com verificacao de limites. Ao estourar, marca err e devolve 0. */
typedef struct {
    const uint8_t *p;
    size_t len, pos;
    int err;
} orwf_rd;

static inline void rd_init(orwf_rd *r, const uint8_t *p, size_t len)
{ r->p = p; r->len = len; r->pos = 0; r->err = 0; }

static inline int rd_need(orwf_rd *r, size_t n)
{
    if (r->err || r->len - r->pos < n || r->pos > r->len) { r->err = 1; return 0; }
    return 1;
}
static inline uint8_t rd_u8(orwf_rd *r)
{ return rd_need(r, 1) ? r->p[r->pos++] : 0; }
static inline uint16_t rd_u16(orwf_rd *r)
{
    uint16_t v;
    if (!rd_need(r, 2)) return 0;
    v = (uint16_t)(r->p[r->pos] | (r->p[r->pos + 1] << 8));
    r->pos += 2; return v;
}
static inline uint32_t rd_u32(orwf_rd *r)
{
    uint32_t v;
    if (!rd_need(r, 4)) return 0;
    v = (uint32_t)r->p[r->pos] | ((uint32_t)r->p[r->pos + 1] << 8) |
        ((uint32_t)r->p[r->pos + 2] << 16) | ((uint32_t)r->p[r->pos + 3] << 24);
    r->pos += 4; return v;
}
static inline uint64_t rd_u64(orwf_rd *r)
{ uint64_t lo = rd_u32(r); return lo | ((uint64_t)rd_u32(r) << 32); }
static inline int32_t rd_i32(orwf_rd *r) { return (int32_t)rd_u32(r); }
static inline float rd_f32(orwf_rd *r)
{ uint32_t u = rd_u32(r); float f; memcpy(&f, &u, 4); return f; }
static inline void rd_bytes(orwf_rd *r, void *dst, size_t n)
{ if (rd_need(r, n)) { memcpy(dst, r->p + r->pos, n); r->pos += n; } }
static inline size_t rd_left(const orwf_rd *r) { return r->err ? 0 : r->len - r->pos; }

/* Escritor com buffer crescente (malloc). */
typedef struct {
    uint8_t *p;
    size_t len, cap;
    int err;
} orwf_wr;

void wr_init(orwf_wr *w);
void wr_free(orwf_wr *w);
void wr_bytes(orwf_wr *w, const void *src, size_t n);
static inline void wr_u8(orwf_wr *w, uint8_t v) { wr_bytes(w, &v, 1); }
static inline void wr_u16(orwf_wr *w, uint16_t v)
{ uint8_t b[2] = { (uint8_t)v, (uint8_t)(v >> 8) }; wr_bytes(w, b, 2); }
static inline void wr_u32(orwf_wr *w, uint32_t v)
{
    uint8_t b[4] = { (uint8_t)v, (uint8_t)(v >> 8), (uint8_t)(v >> 16), (uint8_t)(v >> 24) };
    wr_bytes(w, b, 4);
}
static inline void wr_u64(orwf_wr *w, uint64_t v)
{ wr_u32(w, (uint32_t)v); wr_u32(w, (uint32_t)(v >> 32)); }
static inline void wr_i32(orwf_wr *w, int32_t v) { wr_u32(w, (uint32_t)v); }
static inline void wr_f32(orwf_wr *w, float f)
{ uint32_t u; memcpy(&u, &f, 4); wr_u32(w, u); }

static inline size_t orwf_n1(size_t n) { return n ? n : 1u; }
#define ALLOC_N(a, T, n) ((T *)orwf_alloc((a), orwf_n1((size_t)(n)) * sizeof(T)))

/* Transforma o conteudo do escritor em folha STRUCT (copia para a arena). */
orwf_chunk *wr_to_leaf(orwf_arena *a, orwf_wr *w, uint32_t type, uint32_t libid);

/* Helpers compartilhados entre modulos */
char       *orwf_strdup(orwf_arena *a, const char *s, size_t n);
orwf_chunk *orwf_string_chunk(orwf_arena *a, const char *s, uint32_t libid);
orwf_chunk *orwf_clone_list(orwf_arena *a, const orwf_chunk *c);
orwf_err    orwf_read_matlist(orwf_arena *a, const orwf_chunk *ml,
                              uint32_t version, uint32_t *num,
                              int32_t **refs, orwf_material **mats);
orwf_chunk *orwf_write_matlist(orwf_arena *a, uint32_t libid, uint32_t num,
                               const int32_t *refs,
                               const orwf_material *mats);
orwf_err    orwf_read_binmesh(orwf_arena *a, const orwf_chunk *c, int native,
                              uint32_t *flags, uint32_t *num, uint32_t *total,
                              orwf_mesh **meshes);
orwf_chunk *orwf_write_binmesh(orwf_arena *a, uint32_t libid, uint32_t flags,
                               uint32_t num, uint32_t total,
                               const orwf_mesh *meshes);
/* Copia (raso) a lista original de extensoes, preservando a ordem. */
orwf_chunk *orwf_ext_filter(orwf_arena *a, const orwf_chunk *ext,
                            const uint32_t *skip, int nskip);
/* Monta um chunk EXTENSION: percorre a lista original e, para os tipos
 * "owned" (interpretados pelo modelo), usa o chunk gerado em gen[] ou
 * descarta; os demais sao copiados. Gerados sem par vao para o fim. */
orwf_chunk *orwf_build_ext(orwf_arena *a, uint32_t libid, const orwf_chunk *orig,
                           const uint32_t *owned, int nowned,
                           orwf_chunk **gen, int ngen);

#endif
