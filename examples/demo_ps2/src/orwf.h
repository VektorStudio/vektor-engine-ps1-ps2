/*
 * orwf - Open RenderWare-compatible Formats
 * Biblioteca C99 independente para ler e gravar os formatos binarios de
 * stream do RenderWare 3.x (DFF, BSP, TXD, ANM e similares).
 *
 * Escrita do zero a partir de uma especificacao de formato (veja
 * ESPECIFICACAO_RENDERWARE_OPEN.md). Nao contem codigo do SDK original.
 * Licenca: MIT (veja LICENSE).
 *
 * Projeto pensado para rodar tanto no PC (ferramentas) quanto no EE do
 * PlayStation 2 (little-endian, sem dependencias alem da libc).
 */
#ifndef ORWF_H
#define ORWF_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* ------------------------------------------------------------------ */
/* IDs de chunk                                                        */
/* ------------------------------------------------------------------ */
enum {
    ORWF_ID_STRUCT        = 0x01,
    ORWF_ID_STRING        = 0x02,
    ORWF_ID_EXTENSION     = 0x03,
    ORWF_ID_CAMERA        = 0x05,
    ORWF_ID_TEXTURE       = 0x06,
    ORWF_ID_MATERIAL      = 0x07,
    ORWF_ID_MATLIST       = 0x08,
    ORWF_ID_ATOMICSECT    = 0x09,
    ORWF_ID_PLANESECT     = 0x0A,
    ORWF_ID_WORLD         = 0x0B,
    ORWF_ID_FRAMELIST     = 0x0E,
    ORWF_ID_GEOMETRY      = 0x0F,
    ORWF_ID_CLUMP         = 0x10,
    ORWF_ID_LIGHT         = 0x12,
    ORWF_ID_ATOMIC        = 0x14,
    ORWF_ID_TEXNATIVE     = 0x15,
    ORWF_ID_TEXDICT       = 0x16,
    ORWF_ID_IMAGE         = 0x18,
    ORWF_ID_GEOMLIST      = 0x1A,
    ORWF_ID_ANIMANIMATION = 0x1B,
    ORWF_ID_RIGHTTORENDER = 0x1F,
    ORWF_ID_SPLINE        = 0x0C,
    ORWF_ID_MATRIX        = 0x0D,
    ORWF_ID_UNICODESTRING = 0x13,
    ORWF_ID_DMORPHANIM    = 0x1E,
    ORWF_ID_PITEXDICT     = 0x23,
    ORWF_ID_TOC           = 0x24,
    ORWF_ID_PATCHMESH     = 0x28,
    ORWF_ID_CHUNKGRPSTART = 0x29,
    ORWF_ID_CHUNKGRPEND   = 0x2A,
    ORWF_ID_COLLTREE      = 0x2C,
    ORWF_ID_ENVIRONMENT   = 0x2D,
    ORWF_ID_UVANIMDICT    = 0x2B,

    /* extensoes (plugins) */
    ORWF_ID_MORPH         = 0x105,
    ORWF_ID_SKYMIPMAP     = 0x110,
    ORWF_ID_SKIN          = 0x116,
    ORWF_ID_COLLISION     = 0x11D,
    ORWF_ID_HANIM         = 0x11E,
    ORWF_ID_USERDATA      = 0x11F,
    ORWF_ID_MATFX         = 0x120,
    ORWF_ID_ANISOT        = 0x127,
    ORWF_ID_PDS           = 0x131,
    ORWF_ID_ADC           = 0x134,
    ORWF_ID_UVANIM        = 0x135,
    ORWF_ID_BINMESH       = 0x50E,
    ORWF_ID_NATIVEDATA    = 0x510,
    ORWF_ID_FRAMENAME     = 0x253F2FE
};

/* Plataformas de textura nativa */
enum {
    ORWF_PLATFORM_D3D8 = 8,
    ORWF_PLATFORM_D3D9 = 9,
    ORWF_PLATFORM_PS2  = 0x00325350 /* 'P','S','2',0 */
};

/* Flags de geometria / formato de mundo */
enum {
    ORWF_GEO_TRISTRIP  = 0x01,
    ORWF_GEO_POSITIONS = 0x02,
    ORWF_GEO_TEXTURED  = 0x04,
    ORWF_GEO_PRELIT    = 0x08,
    ORWF_GEO_NORMALS   = 0x10,
    ORWF_GEO_LIGHT     = 0x20,
    ORWF_GEO_MODULATE  = 0x40,
    ORWF_GEO_TEXTURED2 = 0x80,
    ORWF_GEO_NATIVE    = 0x01000000
};

/* Formatos de raster */
enum {
    ORWF_RASTER_DEFAULT = 0x0000,
    ORWF_RASTER_1555    = 0x0100,
    ORWF_RASTER_565     = 0x0200,
    ORWF_RASTER_4444    = 0x0300,
    ORWF_RASTER_LUM8    = 0x0400,
    ORWF_RASTER_8888    = 0x0500,
    ORWF_RASTER_888     = 0x0600,
    ORWF_RASTER_555     = 0x0A00,
    ORWF_RASTER_PIXMASK = 0x0F00,
    ORWF_RASTER_AUTOMIP = 0x1000,
    ORWF_RASTER_PAL8    = 0x2000,
    ORWF_RASTER_PAL4    = 0x4000,
    ORWF_RASTER_MIPMAP  = 0x8000
};

/* Codigos de erro */
typedef enum {
    ORWF_OK = 0,
    ORWF_ERR_NOMEM,
    ORWF_ERR_TRUNCATED,
    ORWF_ERR_BADCHUNK,
    ORWF_ERR_UNSUPPORTED,
    ORWF_ERR_IO
} orwf_err;

const char *orwf_strerror(orwf_err e);

/* ------------------------------------------------------------------ */
/* Arena: toda memoria de um documento e liberada de uma so vez        */
/* ------------------------------------------------------------------ */
/* Alteração deste projeto (P26, 13/11/2026; a licença MIT permite): a arena é linear sobre um bloco que quem chama entrega
 * (orwf_arena_usar), em vez de um calloc por objeto numa lista que crescia por realloc. orwf_alloc avança o ponteiro
 * (alinhado a 16) e devolve NULL quando o bloco acaba; orwf_arena_free volta ao começo (o bloco é de quem o entregou).
 * Sem bloco, orwf_alloc devolve NULL (ORWF_ERR_NOMEM). */
typedef struct orwf_arena {
    unsigned char *base;
    size_t used, size;
} orwf_arena;

void  orwf_arena_usar(orwf_arena *a, void *bloco, size_t tamanho);
void *orwf_alloc(orwf_arena *a, size_t size);   /* zerada */
void  orwf_arena_free(orwf_arena *a);

/* ------------------------------------------------------------------ */
/* Versao: o terceiro campo do cabecalho codifica versao + build        */
/* ------------------------------------------------------------------ */
uint32_t orwf_version_of(uint32_t libid);            /* ex.: 0x37002 */
uint32_t orwf_build_of(uint32_t libid);
uint32_t orwf_make_libid(uint32_t version, uint32_t build);

/* ------------------------------------------------------------------ */
/* Arvore de chunks generica (preserva qualquer plugin desconhecido)   */
/* ------------------------------------------------------------------ */
typedef struct orwf_chunk {
    uint32_t type;
    uint32_t libid;
    int      is_container;        /* 1: filhos em child/next; 0: bytes  */
    uint8_t *data;                /* carga bruta de folhas              */
    uint32_t size;
    struct orwf_chunk *child;
    struct orwf_chunk *next;
    uint8_t *pad;                 /* bytes de preenchimento (< 12) apos */
    uint32_t pad_size;            /* o ultimo filho de um container     */
} orwf_chunk;

/* Le todos os chunks de nivel raiz de um buffer. */
orwf_err orwf_parse(orwf_arena *a, const uint8_t *buf, size_t len,
                    orwf_chunk **out_roots);
/* Tenta interpretar a carga de uma folha como sequencia de chunks
 * (usado pelo STRUCT aninhado das texturas PS2). */
orwf_err orwf_parse_children(orwf_arena *a, orwf_chunk *leaf);

orwf_chunk *orwf_chunk_new(orwf_arena *a, uint32_t type, uint32_t libid,
                           int container);
orwf_chunk *orwf_chunk_leaf(orwf_arena *a, uint32_t type, uint32_t libid,
                            const void *data, uint32_t size);
void        orwf_chunk_append(orwf_chunk *parent, orwf_chunk *child);
orwf_chunk *orwf_chunk_find(const orwf_chunk *parent, uint32_t type);
uint32_t    orwf_chunk_count(const orwf_chunk *parent, uint32_t type);

/* Tamanho total serializado (cabecalho incluido) de um chunk e irmaos. */
size_t   orwf_serialized_size(const orwf_chunk *c, int with_siblings);
/* Serializa (com irmaos) para buf; retorna bytes escritos. */
size_t   orwf_serialize(const orwf_chunk *c, uint8_t *buf, int with_siblings);

/* Utilitarios de arquivo */
orwf_err orwf_read_file(const char *path, uint8_t **data, size_t *len);
orwf_err orwf_write_file(const char *path, const uint8_t *data, size_t len);
orwf_err orwf_write_tree(const char *path, const orwf_chunk *roots);

/* ------------------------------------------------------------------ */
/* Modelo de alto nivel: Clump (DFF)                                   */
/* ------------------------------------------------------------------ */
typedef struct { float x, y, z; } orwf_v3;
typedef struct { float u, v; }    orwf_uv;
typedef struct { uint8_t r, g, b, a; } orwf_rgba;

typedef struct {
    int32_t node_id, index, flags;
} orwf_hanim_node;

typedef struct {
    float     right[3], up[3], at[3], pos[3];
    int32_t   parent;               /* -1 = raiz */
    uint32_t  matrix_flags;
    char     *name;                 /* plugin de nome de frame, ou NULL */
    int       has_hanim;
    int32_t   hanim_version, hanim_id;
    int32_t   hanim_flags, hanim_keysize;
    uint32_t  hanim_num_nodes;
    orwf_hanim_node *hanim_nodes;
    orwf_chunk *ext_other;          /* extensoes nao interpretadas */
} orwf_frame;

typedef struct {
    uint8_t   filter, addr_u, addr_v;
    uint16_t  extra_flags;          /* bits 16..31 do campo original */
    char     *name, *mask;
    /* chunks String de origem: reaproveitados na escrita se o texto nao
     * mudou (alguns exportadores deixam lixo apos o NUL) */
    const orwf_chunk *src_name, *src_mask;
    orwf_chunk *ext_other;
} orwf_texture;

typedef struct {
    uint32_t     flags;
    orwf_rgba    color;
    int32_t      unused;
    float        ambient, specular, diffuse;
    orwf_texture *texture;          /* NULL se sem textura */
    orwf_chunk  *ext_other;         /* MatFX, UV anim, etc. preservados */
} orwf_material;

typedef struct { uint16_t v[3]; uint16_t mat; } orwf_tri;

typedef struct {
    float     sphere[4];            /* centro xyz + raio */
    orwf_v3  *verts;                /* NULL se ausente */
    orwf_v3  *normals;              /* NULL se ausente */
} orwf_morph_target;

typedef struct {
    uint32_t  num_indices;
    uint32_t  material;
    uint32_t *indices;              /* NULL em geometria nativa */
} orwf_mesh;

typedef struct {
    uint8_t   num_bones, num_used, max_weights, pad;
    uint8_t  *used_bones;
    uint8_t  *indices;              /* 4 por vertice */
    float    *weights;              /* 4 por vertice */
    float    *inverse_matrices;     /* 16 por osso */
    int       old_format;           /* matriz precedida de 4 bytes */
    uint8_t  *tail; uint32_t tail_size; /* dados de split preservados */
} orwf_skin;

typedef struct {
    uint32_t  flags;                /* bits 0..15 flags, 16..23 texsets */
    uint32_t  num_tex_sets;
    uint32_t  num_verts, num_tris, num_morph;
    float     ambient, specular, diffuse; /* apenas versao < 3.4 */
    orwf_rgba *prelit;
    orwf_uv  *uv[8];
    orwf_tri *tris;
    orwf_morph_target *morph;
    uint32_t  num_materials;
    int32_t  *mat_refs;             /* indices da lista de materiais    */
    orwf_material *materials;       /* materiais unicos, em ordem       */
    /* bin mesh */
    int       has_binmesh;
    uint32_t  mesh_flags, num_meshes, mesh_total;
    orwf_mesh *meshes;
    orwf_skin *skin;
    uint8_t  *native_struct; uint32_t native_struct_size; /* se NATIVE */
    orwf_chunk *ext_other;
} orwf_geometry;

typedef struct {
    int32_t   frame, geometry;
    uint32_t  flags, unused;
    orwf_chunk *ext_other;          /* RightToRender, MatFX, etc. */
} orwf_atomic;

typedef struct {
    int32_t   frame;
    float     radius, r, g, b, minus_cos_angle;
    uint16_t  flags, type;
    orwf_chunk *ext_other;
} orwf_light;

typedef struct {
    int32_t   frame;
    uint8_t  *raw; uint32_t raw_size;  /* struct da camera preservado */
    orwf_chunk *ext_other;
} orwf_camera;

typedef struct {
    uint32_t       version;         /* ex.: 0x37002 */
    uint32_t       build;
    uint32_t       num_frames, num_geometries, num_atomics;
    uint32_t       num_lights, num_cameras;
    orwf_frame    *frames;
    orwf_geometry *geometries;
    orwf_atomic   *atomics;
    orwf_light    *lights;
    orwf_camera   *cameras;
    orwf_chunk    *ext_other;
} orwf_clump;

orwf_err    orwf_clump_read(orwf_arena *a, const orwf_chunk *clump_chunk,
                            orwf_clump **out);
orwf_err    orwf_clump_write(orwf_arena *a, const orwf_clump *c,
                             orwf_chunk **out_chunk);

/* ------------------------------------------------------------------ */
/* Mundo (BSP)                                                         */
/* ------------------------------------------------------------------ */
typedef struct { uint16_t v[3]; uint16_t mat; } orwf_wtri;

typedef struct orwf_sector {
    int       is_atomic;
    /* setor de plano */
    int32_t   axis;                 /* 0=x, 4=y, 8=z (offset no RwV3d) */
    float     value, left_value, right_value;
    int32_t   left_is_atomic, right_is_atomic;
    struct orwf_sector *left, *right;
    /* setor atomico */
    int32_t   mat_base;
    uint32_t  num_tris, num_verts;
    float     inf[3], sup[3];
    uint32_t  unused0, unused1;
    orwf_v3  *verts;
    int8_t   *normals;              /* 4 bytes por vertice (x,y,z,pad) */
    orwf_rgba *prelit;
    orwf_uv  *uv[8];
    orwf_wtri *tris;
    int       has_binmesh;
    uint32_t  mesh_flags, num_meshes, mesh_total;
    orwf_mesh *meshes;
    uint8_t  *native_struct; uint32_t native_struct_size;
    orwf_chunk *ext_other;
} orwf_sector;

typedef struct {
    uint32_t  version, build;
    int32_t   root_is_atomic;
    float     inv_origin[3];
    float     surf[3]; int has_surf; /* versoes antigas */
    uint32_t  num_tris, num_verts, num_plane_sectors, num_atomic_sectors;
    uint32_t  col_sector_size, format;
    float     bbox_sup[3], bbox_inf[3]; int has_bbox;
    uint32_t  num_materials;
    int32_t  *mat_refs;
    orwf_material *materials;
    orwf_sector *root;
    orwf_chunk *ext_other;
} orwf_world;

orwf_err orwf_world_read(orwf_arena *a, const orwf_chunk *world_chunk,
                         orwf_world **out);
orwf_err orwf_world_write(orwf_arena *a, const orwf_world *w,
                          orwf_chunk **out_chunk);

/* ------------------------------------------------------------------ */
/* Dicionario de texturas (TXD)                                        */
/* ------------------------------------------------------------------ */
typedef struct {
    uint32_t  platform;
    uint32_t  filter_addressing;
    char      name[33], mask[33];
    uint32_t  raster_format;
    uint32_t  d3d_format;           /* D3D9: D3DFORMAT ou FOURCC        */
    uint32_t  has_alpha;            /* D3D8                             */
    uint16_t  width, height;
    uint8_t   depth, num_levels, raster_type, compression_or_flags;
    uint8_t  *palette; uint32_t palette_size; /* bytes */
    uint8_t **levels;  uint32_t *level_sizes;
    /* PS2 */
    struct {
        int32_t  width, height, depth;
        uint16_t raster_format; int16_t version;
        uint64_t tex0; uint32_t palette_offset, tex1_low;
        uint64_t miptbp1, miptbp2;
        uint32_t pixel_size, palette_size, total_size, mipmap_k;
        uint8_t *data; uint32_t data_size; /* pixels + paleta (GS) */
    } ps2;
    orwf_chunk *ext_other;
} orwf_native_texture;

typedef struct {
    uint32_t  version, build;
    uint16_t  num_textures, device_id;
    orwf_native_texture *textures;
    orwf_chunk *ext_other;
} orwf_txd;

orwf_err orwf_txd_read(orwf_arena *a, const orwf_chunk *txd_chunk,
                       orwf_txd **out);
orwf_err orwf_txd_write(orwf_arena *a, const orwf_txd *t,
                        orwf_chunk **out_chunk);
/* Converte um nivel de textura D3D8/D3D9 em RGBA8 (w*h*4 bytes).
 * Suporta 8888, 888, 1555, 555, 565, 4444, LUM8, PAL8, PAL4, DXT1/3/5. */
orwf_err orwf_texture_to_rgba(const orwf_native_texture *t, int level,
                              uint8_t *out_rgba);
/* Cria uma textura D3D9 8888 (com mipmaps opcionais) a partir de RGBA8. */
orwf_err orwf_texture_from_rgba(orwf_arena *a, orwf_native_texture *t,
                                const char *name, const uint8_t *rgba,
                                int w, int h, int make_mips);

/* ------------------------------------------------------------------ */
/* Animacao hierarquica (ANM)                                          */
/* ------------------------------------------------------------------ */
typedef struct {
    float   time;
    float   q[4];                   /* x, y, z, w */
    float   t[3];
    int32_t prev;                   /* indice do quadro anterior do osso, -1 se nenhum */
    int32_t prev_raw;               /* valor bruto quando prev == -1 (lixo do exportador) */
} orwf_keyframe;

typedef struct {
    uint32_t  version, build;
    int32_t   anim_version, type_id, num_frames, flags;
    float     duration;
    orwf_keyframe *frames;          /* type_id == 1 */
    uint8_t  *raw_frames; uint32_t raw_size; /* outros tipos, preservado */
} orwf_anim;

orwf_err orwf_anim_read(orwf_arena *a, const orwf_chunk *anim_chunk,
                        orwf_anim **out);
orwf_err orwf_anim_write(orwf_arena *a, const orwf_anim *an,
                         orwf_chunk **out_chunk);

#ifdef __cplusplus
}
#endif
#endif /* ORWF_H */
