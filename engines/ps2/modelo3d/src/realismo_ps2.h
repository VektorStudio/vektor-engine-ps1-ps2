/*
 * Fase 1–5 de Realismo & Fundação Determinística do PS2 (C99 limpo, zero malloc em runtime):
 *   1. Mapa determinístico de 5 Arenas com alinhamento de 16/64/128 bytes, high-watermark e geração (sem inchar o .bss:
 *      opera sobre memória da ARENA_NIVEL, do Mapa_Rascunho ou de um pool estático fornecido no boot).
 *   2. Contêiner binário alinhado para DMA/VIF (.vktpak / "VTPK" e "VCHK"): cabeçalho de 32B, entradas de seção de 32B
 *      com offsets múltiplos de 128B (linha de cache / burst DMA), payload múltiplo de 16B (QWC) e CRC32 IEEE.
 *   3. Double-buffering de cadeia DMA/VIF (DmaTag128 de 16B) com endereço físico seguro (0x1FFFFFFF) e corte automático
 *      de chunks distantes quando o orçamento do quadro se aproxima do limite (zero travamento de frame).
 *   4. Iluminação indireta híbrida (PRT / Harmônicos Esféricos SH1 de 1ª ordem pré-assados por Raytracing no PC) +
 *      Raycast esparso coerente sem branches (<= 64 raios/quadro em AABBs alinhados a 16B para sombra de sonda, oclusão
 *      acústica da SPU2 e recorte de reflexo planar, consumindo < 3% do EE e preservando > 85% de margem livre).
 *   5. Compilador declarativo de sub-passes de "falsa física" do Graphics Synthesizer (parede úmida noir, metal matcap,
 *      folhagem podada anti-overdraw, espelho planar stencil e neblina volumétrica em 2..4 fatias + dither Bayer 4x4 CRT).
 */
#ifndef PS2_REALISMO_PS2_H
#define PS2_REALISMO_PS2_H

#include <stdint.h>
#include <stddef.h>

#define PS2_ALIGN_UP(x, align) (((size_t)(x) + ((size_t)(align) - 1u)) & ~((size_t)(align) - 1u))
#define PS2_IS_ALIGNED(x, align) ((((uintptr_t)(x)) & ((uintptr_t)(align) - 1u)) == 0u)
#define PS2_DMA_PHYS_ADDR(ptr) ((uint32_t)(((uintptr_t)(ptr)) & 0x1FFFFFFFu))

/* Layout canônico sugerido dos 32 MiB (33.554.432 bytes) */
#define VKT_ARENA_SUGERIDO_KERNEL_BYTES     (2u * 1024u * 1024u)
#define VKT_ARENA_SUGERIDO_PERSIST_BYTES    ((5u * 1024u * 1024u) / 2u) /* 2.5 MiB */
#define VKT_ARENA_SUGERIDO_STREAM_BYTES     (18u * 1024u * 1024u)
#define VKT_ARENA_SUGERIDO_DMA_BYTES        ((13u * 1024u * 1024u) / 2u) /* 6.5 MiB */
#define VKT_ARENA_SUGERIDO_DEBUG_BYTES      (1u * 1024u * 1024u)
#define VKT_ARENA_SUGERIDO_RESERVA_BYTES    ((3u * 1024u * 1024u) / 2u) /* 1.5 MiB */

typedef enum {
    ARENA_KERNEL = 0,
    ARENA_PERSISTENT = 1,
    ARENA_STREAMING = 2,
    ARENA_DMA_CHAIN = 3,
    ARENA_DEBUG = 4,
    ARENA_COUNT = 5
} VktArenaId;

typedef struct {
    uint8_t *base;        /* Alinhado em 128 bytes */
    size_t   capacity;    /* Capacidade total em bytes */
    size_t   offset;      /* Cursor atual */
    size_t   high_water;  /* Pico medido para telemetria */
    uint32_t generation;  /* Invalida handles antigos em resets */
    uint32_t alloc_fails; /* Falhas explícitas de orçamento */
} VktArena;

typedef struct {
    VktArena arenas[ARENA_COUNT];
    uint8_t *ram_pool;
    size_t   pool_bytes;
} VktMemoryMap;

static inline void *vkt_arena_alloc(VktArena *a, size_t size, size_t align)
{
    size_t aligned_off;
    void *ptr;
    if (!a || !a->base) return NULL;
    if (align < 16u) align = 16u;
    if ((align & (align - 1u)) != 0u) return NULL;
    aligned_off = PS2_ALIGN_UP(a->offset, align);
    if (aligned_off > a->capacity || size > (a->capacity - aligned_off)) {
        a->alloc_fails++;
        return NULL;
    }
    ptr = a->base + aligned_off;
    a->offset = aligned_off + size;
    if (a->offset > a->high_water) {
        a->high_water = a->offset;
    }
    return ptr;
}

static inline void vkt_arena_reset(VktArena *a)
{
    if (!a) return;
    a->offset = 0u;
    a->generation++;
}

/* ---------------- Formato Binário Alinhado DMA/VIF (.vktpak / VTPK) ---------------- */

#define VKT_MAGIC_PAK   0x4B505456u /* "VTPK" em little-endian */
#define VKT_MAGIC_CHK   0x4B484356u /* "VCHK" */
#define VKT_VERSION_MAJ 1u
#define VKT_VERSION_MIN 0u

#define VKT_SEC_FLAG_RESIDENT_VRAM 0x01u
#define VKT_SEC_FLAG_DOUBLE_BUF    0x02u
#define VKT_SEC_FLAG_DISTANT_HLOD  0x04u

typedef enum {
    SEC_MESH_VU1   = 1u, /* Pacotes VIF/DMA prontos para VU1 */
    SEC_TEX_CLUT   = 2u, /* Pixels indexados (4/8bpp) + CLUT alinhado */
    SEC_COLLISION  = 3u, /* Grades/caixas/cápsulas para EE/VU0 */
    SEC_ENTITIES   = 4u, /* Spawns, sondas PRT/SH1 assadas, gatilhos */
    SEC_AUDIO_META = 5u  /* Índices ADPCM / offsets na SPU2 */
} SectionType;

typedef struct __attribute__((aligned(16))) {
    uint32_t magic;         /* VKT_MAGIC_PAK ou VKT_MAGIC_CHK */
    uint16_t ver_major;
    uint16_t ver_minor;
    uint32_t section_count;
    uint32_t total_bytes;   /* Múltiplo de 128 */
    uint32_t crc32;         /* CRC32 IEEE de todos os bytes a partir do offset 32 */
    uint32_t reserved[3];   /* 32 bytes exatos */
} VktPakHeader;

typedef struct __attribute__((aligned(16))) {
    uint32_t type;          /* SectionType */
    uint32_t flags;         /* VKT_SEC_FLAG_* */
    uint32_t offset;        /* Offset absoluto no arquivo (múltiplo de 128) */
    uint32_t size;          /* Tamanho útil em bytes */
    uint32_t padded_size;   /* Múltiplo de 16 para QWC DMA/VIF */
    uint32_t vram_addr;     /* Endereço GS sugerido em blocos de 256B */
    uint32_t reserved[2];   /* 32 bytes exatos */
} VktSectionEntry;

/* Tag DMA Source-Chain de 128 bits (16 bytes) */
typedef struct __attribute__((aligned(16))) {
    uint32_t qwc;           /* Quad-words (16B) a transferir (16 bits baixos no DMAC + metadado) */
    uint32_t mark_id;       /* ID para telemetria/sincronia */
    uint32_t dma_tag_lo;    /* ID (bits 30:28) | IRQ (bit 31) | ADDR físico (bits 30..0 alinhado 16B) */
    uint32_t dma_tag_hi;    /* VIFcode opcional (NOP = 0, FLUSHE = 0x10000000u) */
} DmaTag128;

_Static_assert(sizeof(VktPakHeader) == 32, "VktPakHeader deve ter 32 bytes");
_Static_assert(sizeof(VktSectionEntry) == 32, "VktSectionEntry deve ter 32 bytes");
_Static_assert(sizeof(DmaTag128) == 16, "DmaTag128 deve ter 16 bytes");

/* IDs de Source Chain DMA do EE (DMAC CH1 VIF1 / CH2 GIF) */
#define VKT_DMA_ID_REFE 0u
#define VKT_DMA_ID_CNT  1u
#define VKT_DMA_ID_NEXT 2u
#define VKT_DMA_ID_REF  3u
#define VKT_DMA_ID_END  7u
#define VKT_VIF_NOP     0x00000000u
#define VKT_VIF_FLUSHE  0x10000000u

typedef struct {
    VktArena  buffers[2];       /* Ping-pong N & 1 dentro da ARENA_DMA_CHAIN */
    uint32_t  frame_index;
    uint32_t  tags_submitted;
    uint32_t  chunks_culled;    /* Chunks distantes cortados para nunca estourar o quadro */
    size_t    qwords_submitted;
} VktDmaDoubleBuffer;

/* ---------------- PRT / Harmônicos Esféricos SH1 (GI Assada sem custo de raio) ---------------- */

typedef struct __attribute__((aligned(16))) {
    float pos[3];
    float radius;
    /* 4 colunas RGB da matriz SH1 compatível com luz.h / vu1.vsm (endereços 1016..1019):
     * L_rgb(n) = max(0, c0*nx + c1*ny + c2*nz + c3) */
    float c0[4]; /* X direcional RGB */
    float c1[4]; /* Y direcional RGB */
    float c2[4]; /* Z direcional RGB */
    float c3[4]; /* Termo ambiente + rebote difuso (color bleeding) + AO */
} VktPrtProbe;

/* ---------------- Raycast Esparso Coerente Sem Branches (<= 64 raios/quadro) ---------------- */

#define VKT_RAY_MAX_BATCH 64
#define VKT_RAY_FLAG_BLOQUEIA_LUZ  (1u << 0)
#define VKT_RAY_FLAG_ABAFA_SOM     (1u << 1)
#define VKT_RAY_FLAG_CORTA_REFLEXO (1u << 2)
/* Peso de absorção acústica (0..100%) codificado nos bits 8..15 de VktRayBox16.flags (zero custo de memória extra) */
#define VKT_RAY_ABAFA_PESO_SHIFT   8u
#define VKT_RAY_ABAFA_PESO_MASK    0xFF00u
#define VKT_RAY_FLAGS_ABAFA(pct)   (VKT_RAY_FLAG_ABAFA_SOM | (((uint32_t)(pct) & 0xFFu) << VKT_RAY_ABAFA_PESO_SHIFT))
#define VKT_SOM_MAX_CAIXAS         64
#define VKT_SOM_ABSORCAO_PADRAO    0.60f
#define VKT_SOM_GANHO_MIN          0.10f

typedef struct __attribute__((aligned(16))) {
    float min_v[3];
    uint32_t flags;   /* bit 0 = bloqueia luz, bit 1 = abafa som SPU2, bit 2 = corta reflexo, bits 8..15 = absorção % */
    float max_v[3];
    uint32_t id;
} VktRayBox16;

typedef struct __attribute__((aligned(16))) {
    float origin[3];
    float max_dist;
    float dir[3];
    uint32_t mask;
} VktRayQuery;

typedef struct {
    float    t_hit;      /* < max_dist se acertou; == max_dist se livre */
    uint32_t hit_box_id; /* 0xFFFFFFFFu se livre */
    float    occlusion;  /* 0.0 = totalmente livre, 1.0 = bloqueado (útil para reverb SPU2 / sombra suave) */
} VktRayResult;

/* ---------------- Compilador de Sub-Passes "Falsa Física" do GS & Neblina CRT ---------------- */

typedef enum {
    VKT_MAT_OPACO_PRT          = 0, /* 1 passe: Vertex AO/PRT na VU1, zero alpha overdraw */
    VKT_MAT_PAREDE_UMIDA_NOIR  = 1, /* 2 passes: base PRT + reflexo rasante (matcap/esfera aditivo controlado) */
    VKT_MAT_METAL_MATCAP       = 2, /* 2 passes: albedo 4/8bpp + sphere map VU1Motor_Reflexo GEQUAL */
    VKT_MAT_FOLHAGEM_PODADA    = 3, /* 1 passe: tronco sólido + cards alpha-test ATST=GEQUAL, culling estrito */
    VKT_MAT_ESPELHO_STENCIL    = 4, /* 2 passes: piso c/ máscara alpha + malha espelhada clipada */
    VKT_MAT_NEBLINA_FATIAS_CRT = 5  /* Fog nativo GS + 2..4 fatias alpha baixo + dither Bayer 4x4 anti-banding */
} VktMaterialTipo;

typedef struct {
    VktMaterialTipo tipo;
    uint8_t  passes_gs;         /* 1 ou 2 passes */
    uint8_t  usa_fog_gs;        /* 1 = fog por profundidade nativo do GS */
    uint8_t  usa_dither_crt;    /* 1 = DTHE=1 + matriz Bayer 4x4 no GS */
    uint8_t  fatias_neblina;    /* 0, ou 2..4 fatias volumétricas espaçadas */
    uint8_t  z_write;           /* 1 = grava Z, 0 = Z-mask (partículas/fatias/2º passe) */
    uint8_t  alpha_fix;         /* Valor FIX (0..128) na fórmula (A-B)*C+D do GS */
    uint16_t overdraw_permil;   /* Custo relativo de fillrate (1000 = 1.0x, 1350 = 1.35x) */
    uint32_t fbmsk;             /* Máscara de canais do FRAME do GS */
} VktGsMaterialDesc;

/* API pública */
uint32_t Vkt_Crc32(const void *data, size_t len);
int Vkt_MemMapInit(VktMemoryMap *mm, void *pool, size_t pool_bytes, const size_t capacities[ARENA_COUNT]);
void Vkt_DmaDoubleInit(VktDmaDoubleBuffer *db, VktArena *dma_chain_arena);
VktArena *Vkt_DmaBeginFrame(VktDmaDoubleBuffer *db);
DmaTag128 *Vkt_DmaPushRef(VktDmaDoubleBuffer *db, const void *payload_16b, size_t bytes_16b,
                          uint32_t mark_id, int is_distant_hlod, float reserve_ratio);
DmaTag128 *Vkt_DmaEndFrame(VktDmaDoubleBuffer *db);

int Vkt_PakValidate(const void *pak_bytes, size_t max_len, const VktPakHeader **out_hdr,
                    const VktSectionEntry **out_secs);
const void *Vkt_PakGetSection(const void *pak_bytes, const VktPakHeader *hdr,
                              const VktSectionEntry *secs, uint32_t sec_type, uint32_t *out_size);

void Vkt_PrtBlendProbes(const VktPrtProbe *probes, int count, const float pos[3],
                        float out_c0[4], float out_c1[4], float out_c2[4], float out_c3[4]);
void Vkt_PrtEvalVertex(const float normal[3], const float base_rgb[3],
                       const float c0[4], const float c1[4], const float c2[4], const float c3[4],
                       float out_rgb_255[3]);

/* Tabela estática zero-malloc de sondas PRT/SH1 da sala ativa (alimentada via Lua ps2.prt_sonda) */
#define VKT_PRT_MAX_SONDAS 32
void Vkt_PrtLimpar(void);
int  Vkt_PrtAdicionarSonda(const VktPrtProbe *probe);
int  Vkt_PrtQuantas(void);
int  Vkt_PrtVersao(void);
void Vkt_PrtAplicarMalha(float (*cor_rgba)[4], const float (*pos)[4], const float (*nrm)[4], int verts);

int Vkt_RaycastBatch(const VktRayBox16 *boxes, int box_count,
                     const VktRayQuery *rays, int ray_count, VktRayResult *results);

/* Tabela estática zero-malloc de oclusão acústica SPU2 (caixas explícitas abafa_som + transparência acústica) */
void  Vkt_SomLimpar(void);
void  Vkt_SomLimparObjetos(void);
int   Vkt_SomRegistrarCaixa(const float mn[3], const float mx[3], float absorcao, uint32_t id);
int   Vkt_SomRegistrarCaixaObjeto(const float mn[3], const float mx[3], float absorcao, uint32_t id);
int   Vkt_SomRegistrarTransparente(const float mn[3], const float mx[3]);
int   Vkt_SomCaixaAtiva(int idx, int ativa);
int   Vkt_SomQuantasCaixas(void);
int   Vkt_SomQuantasTransparentes(void);
int   Vkt_SomCaixaTransparente(const float mn[3], const float mx[3]);
int   Vkt_SomCaixaJaRegistrada(const float mn[3], const float mx[3]);
float Vkt_SomAvaliarCaixas(const VktRayBox16 *boxes, int box_count,
                           const float de[3], const float ate[3], int *out_paredes);
float Vkt_SomAvaliarLinha(const float de[3], const float ate[3], int *out_paredes);

void Vkt_CompilarMaterialGs(VktMaterialTipo tipo, float intensidade, VktGsMaterialDesc *out_desc);
void Vkt_MatrizDitherCrt4x4(int out_dither_4x4[16]);

/* Autoteste de hardware (executado no boot de dev no Play! / console, desligado em PS2_ENTREGA) */
int RealismoPs2_Teste(char *msg, int max);

#endif
