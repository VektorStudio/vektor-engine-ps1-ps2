#include "realismo_ps2.h"
#include "mapa.h"
#include "malloc_conta.h"
#include <stdio.h>
#include <string.h>
#include <math.h>

/* CRC32 IEEE 802.3 sem tabela estática gigante no .bss (processamento nibble a nibble: 64 bytes em .rodata) */
static const uint32_t s_crc32_nibble[16] = {
    0x00000000u, 0x1DB71064u, 0x3B6E20C8u, 0x26D930ACu,
    0x76DC4190u, 0x6B6B51F4u, 0x4DB26158u, 0x5005713Cu,
    0xEDB88320u, 0xF00F9344u, 0xD6D6A3E8u, 0xCB61B38Cu,
    0x9B64C2B0u, 0x86D3D2D4u, 0xA00AE278u, 0xBDBDF21Cu
};

uint32_t Vkt_Crc32(const void *data, size_t len)
{
    const uint8_t *p = (const uint8_t *)data;
    uint32_t crc = 0xFFFFFFFFu;
    size_t i;
    if (!p && len > 0u) return 0u;
    for (i = 0u; i < len; i++) {
        crc = s_crc32_nibble[(crc ^ p[i]) & 0x0Fu] ^ (crc >> 4);
        crc = s_crc32_nibble[(crc ^ (p[i] >> 4)) & 0x0Fu] ^ (crc >> 4);
    }
    return ~crc;
}

int Vkt_MemMapInit(VktMemoryMap *mm, void *pool, size_t pool_bytes, const size_t capacities[ARENA_COUNT])
{
    uintptr_t raw_addr;
    uintptr_t aligned_addr;
    size_t usable;
    size_t cursor = 0u;
    int i;
    if (!mm || !pool || !capacities || pool_bytes < 256u) return 0;

    memset(mm, 0, sizeof(*mm));
    raw_addr = (uintptr_t)pool;
    aligned_addr = (raw_addr + 127u) & ~(uintptr_t)127u;
    if (aligned_addr - raw_addr >= pool_bytes) return 0;

    mm->ram_pool = (uint8_t *)aligned_addr;
    usable = pool_bytes - (size_t)(aligned_addr - raw_addr);
    mm->pool_bytes = usable;

    for (i = 0; i < ARENA_COUNT; i++) {
        size_t cap128 = PS2_ALIGN_UP(capacities[i], 128u);
        if (cap128 > usable - cursor) return 0;
        mm->arenas[i].base = mm->ram_pool + cursor;
        mm->arenas[i].capacity = cap128;
        mm->arenas[i].offset = 0u;
        mm->arenas[i].high_water = 0u;
        mm->arenas[i].generation = 1u;
        mm->arenas[i].alloc_fails = 0u;
        cursor += cap128;
    }
    return 1;
}

void Vkt_DmaDoubleInit(VktDmaDoubleBuffer *db, VktArena *dma_chain_arena)
{
    size_t half;
    if (!db || !dma_chain_arena || !dma_chain_arena->base) return;
    memset(db, 0, sizeof(*db));
    half = (dma_chain_arena->capacity / 2u) & ~(size_t)127u;
    db->buffers[0].base = dma_chain_arena->base;
    db->buffers[0].capacity = half;
    db->buffers[0].generation = 1u;
    db->buffers[1].base = dma_chain_arena->base + half;
    db->buffers[1].capacity = half;
    db->buffers[1].generation = 1u;
}

VktArena *Vkt_DmaBeginFrame(VktDmaDoubleBuffer *db)
{
    VktArena *cur;
    if (!db) return NULL;
    cur = &db->buffers[db->frame_index & 1u];
    vkt_arena_reset(cur);
    db->tags_submitted = 0u;
    db->qwords_submitted = 0u;
    return cur;
}

DmaTag128 *Vkt_DmaPushRef(VktDmaDoubleBuffer *db, const void *payload_16b, size_t bytes_16b,
                          uint32_t mark_id, int is_distant_hlod, float reserve_ratio)
{
    VktArena *cur;
    size_t qwc;
    size_t limit_bytes;
    DmaTag128 *tag;
    if (!db || !payload_16b || bytes_16b == 0u) return NULL;
    if (!PS2_IS_ALIGNED(payload_16b, 16u) || (bytes_16b & 15u) != 0u) return NULL;

    cur = &db->buffers[db->frame_index & 1u];
    if (reserve_ratio < 0.05f) reserve_ratio = 0.05f;
    if (reserve_ratio > 0.50f) reserve_ratio = 0.50f;

    /* Mantém sempre margem livre no buffer DMA (e corta HLOD distante antes de travar o frame) */
    limit_bytes = (size_t)((float)cur->capacity * (1.0f - reserve_ratio));
    if (is_distant_hlod && (cur->offset + sizeof(DmaTag128)) > limit_bytes) {
        db->chunks_culled++;
        return NULL;
    }
    /* Garante espaço mínimo para o tag END de fechamento */
    if (cur->offset + (2u * sizeof(DmaTag128)) > cur->capacity) {
        db->chunks_culled++;
        return NULL;
    }

    qwc = bytes_16b >> 4;
    if (qwc > 0xFFFFu) return NULL;
    tag = (DmaTag128 *)vkt_arena_alloc(cur, sizeof(DmaTag128), 16u);
    if (!tag) return NULL;

    tag->qwc = (uint32_t)qwc;
    tag->mark_id = mark_id;
    tag->dma_tag_lo = (VKT_DMA_ID_REF << 28) | PS2_DMA_PHYS_ADDR(payload_16b);
    tag->dma_tag_hi = VKT_VIF_NOP;

    db->tags_submitted++;
    db->qwords_submitted += qwc;
    return tag;
}

DmaTag128 *Vkt_DmaEndFrame(VktDmaDoubleBuffer *db)
{
    VktArena *cur;
    DmaTag128 *end_tag;
    if (!db) return NULL;
    cur = &db->buffers[db->frame_index & 1u];
    end_tag = (DmaTag128 *)vkt_arena_alloc(cur, sizeof(DmaTag128), 16u);
    if (!end_tag) return NULL;

    end_tag->qwc = 0u;
    end_tag->mark_id = 0xFFFFFFFFu;
    end_tag->dma_tag_lo = (VKT_DMA_ID_END << 28);
    end_tag->dma_tag_hi = VKT_VIF_FLUSHE;
    db->frame_index++;
    return end_tag;
}

int Vkt_PakValidate(const void *pak_bytes, size_t max_len, const VktPakHeader **out_hdr,
                    const VktSectionEntry **out_secs)
{
    const VktPakHeader *h;
    const VktSectionEntry *secs;
    size_t table_end;
    uint32_t crc_calc;
    uint32_t i;
    if (!pak_bytes || max_len < sizeof(VktPakHeader) || !PS2_IS_ALIGNED(pak_bytes, 16u)) return 0;

    h = (const VktPakHeader *)pak_bytes;
    if (h->magic != VKT_MAGIC_PAK && h->magic != VKT_MAGIC_CHK) return 0;
    if (h->ver_major != VKT_VERSION_MAJ) return 0;
    if (h->total_bytes < sizeof(VktPakHeader) || h->total_bytes > max_len) return 0;
    if ((h->total_bytes & 127u) != 0u) return 0;
    if (h->section_count > 1024u) return 0;

    table_end = sizeof(VktPakHeader) + (size_t)h->section_count * sizeof(VktSectionEntry);
    if (table_end > h->total_bytes) return 0;

    crc_calc = Vkt_Crc32((const uint8_t *)pak_bytes + sizeof(VktPakHeader),
                         (size_t)h->total_bytes - sizeof(VktPakHeader));
    if (crc_calc != h->crc32) return 0;

    secs = (const VktSectionEntry *)((const uint8_t *)pak_bytes + sizeof(VktPakHeader));
    for (i = 0u; i < h->section_count; i++) {
        if ((secs[i].offset & 127u) != 0u) return 0;
        if ((secs[i].padded_size & 15u) != 0u) return 0;
        if (secs[i].padded_size < secs[i].size) return 0;
        if (secs[i].offset < table_end) return 0;
        if ((size_t)secs[i].offset + (size_t)secs[i].padded_size > h->total_bytes) return 0;
    }

    if (out_hdr) *out_hdr = h;
    if (out_secs) *out_secs = secs;
    return 1;
}

const void *Vkt_PakGetSection(const void *pak_bytes, const VktPakHeader *hdr,
                              const VktSectionEntry *secs, uint32_t sec_type, uint32_t *out_size)
{
    uint32_t i;
    if (!pak_bytes || !hdr || !secs) return NULL;
    for (i = 0u; i < hdr->section_count; i++) {
        if (secs[i].type == sec_type) {
            if (out_size) *out_size = secs[i].size;
            return (const uint8_t *)pak_bytes + secs[i].offset;
        }
    }
    return NULL;
}

void Vkt_PrtBlendProbes(const VktPrtProbe *probes, int count, const float pos[3],
                        float out_c0[4], float out_c1[4], float out_c2[4], float out_c3[4])
{
    float w_sum = 0.0f;
    int i, k;
    for (k = 0; k < 4; k++) {
        out_c0[k] = 0.0f;
        out_c1[k] = 0.0f;
        out_c2[k] = 0.0f;
        out_c3[k] = (k < 3) ? 1.0f : 0.0f;
    }
    if (!probes || count <= 0 || !pos) return;

    out_c3[0] = out_c3[1] = out_c3[2] = 0.0f;
    for (i = 0; i < count; i++) {
        float dx = pos[0] - probes[i].pos[0];
        float dy = pos[1] - probes[i].pos[1];
        float dz = pos[2] - probes[i].pos[2];
        float r = probes[i].radius > 0.01f ? probes[i].radius : 1.0f;
        float d2 = dx * dx + dy * dy + dz * dz;
        float r2 = r * r;
        if (d2 < r2) {
            float t = 1.0f - sqrtf(d2) / r;
            float w = t * t * (3.0f - 2.0f * t); /* smoothstep sem descontinuidade */
            for (k = 0; k < 3; k++) {
                out_c0[k] += probes[i].c0[k] * w;
                out_c1[k] += probes[i].c1[k] * w;
                out_c2[k] += probes[i].c2[k] * w;
                out_c3[k] += probes[i].c3[k] * w;
            }
            w_sum += w;
        }
    }
    if (w_sum > 1e-5f) {
        float inv = 1.0f / w_sum;
        for (k = 0; k < 3; k++) {
            out_c0[k] *= inv;
            out_c1[k] *= inv;
            out_c2[k] *= inv;
            out_c3[k] *= inv;
        }
    } else {
        /* Fora do raio: usa a sonda mais próxima para nunca apagar a sala */
        int best = 0;
        float best_d2 = 1e30f;
        for (i = 0; i < count; i++) {
            float dx = pos[0] - probes[i].pos[0];
            float dy = pos[1] - probes[i].pos[1];
            float dz = pos[2] - probes[i].pos[2];
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 < best_d2) {
                best_d2 = d2;
                best = i;
            }
        }
        for (k = 0; k < 3; k++) {
            out_c0[k] = probes[best].c0[k];
            out_c1[k] = probes[best].c1[k];
            out_c2[k] = probes[best].c2[k];
            out_c3[k] = probes[best].c3[k];
        }
    }
}

void Vkt_PrtEvalVertex(const float normal[3], const float base_rgb[3],
                       const float c0[4], const float c1[4], const float c2[4], const float c3[4],
                       float out_rgb_255[3])
{
    int k;
    for (k = 0; k < 3; k++) {
        float l = c0[k] * normal[0] + c1[k] * normal[1] + c2[k] * normal[2] + c3[k];
        float v;
        if (l < 0.0f) l = 0.0f;
        v = base_rgb[k] * l;
        if (v > 255.0f) v = 255.0f;
        if (v < 0.0f) v = 0.0f;
        out_rgb_255[k] = v;
    }
}

static VktPrtProbe s_prt_sondas[VKT_PRT_MAX_SONDAS] __attribute__((aligned(16)));
static int s_prt_count = 0;
static int s_prt_versao = 1;

void Vkt_PrtLimpar(void)
{
    if (s_prt_count != 0) {
        s_prt_count = 0;
        s_prt_versao++;
    }
}

int Vkt_PrtAdicionarSonda(const VktPrtProbe *probe)
{
    if (!probe || s_prt_count >= VKT_PRT_MAX_SONDAS) return -1;
    s_prt_sondas[s_prt_count] = *probe;
    s_prt_count++;
    s_prt_versao++;
    return s_prt_count - 1;
}

int Vkt_PrtQuantas(void) { return s_prt_count; }

int Vkt_PrtVersao(void) { return s_prt_versao; }

void Vkt_PrtAplicarMalha(float (*cor_rgba)[4], const float (*pos)[4], const float (*nrm)[4], int verts)
{
    int v, k;
    float c0[4], c1[4], c2[4], c3[4];
    if (!cor_rgba || !pos || !nrm || verts <= 0 || s_prt_count <= 0) return;

    for (v = 0; v < verts; v++) {
        Vkt_PrtBlendProbes(s_prt_sondas, s_prt_count, pos[v], c0, c1, c2, c3);
        for (k = 0; k < 3; k++) {
            float l = c0[k] * nrm[v][0] + c1[k] * nrm[v][1] + c2[k] * nrm[v][2] + c3[k];
            float out_c;
            if (l < 0.0f) l = 0.0f;
            if (l > 1.99f) l = 1.99f;
            out_c = cor_rgba[v][k] * l;
            if (out_c > 1.99f) out_c = 1.99f;
            if (out_c < 0.0f) out_c = 0.0f;
            cor_rgba[v][k] = out_c;
        }
    }
}

static inline float vkt_minf(float a, float b) { return a < b ? a : b; }
static inline float vkt_maxf(float a, float b) { return a > b ? a : b; }

int Vkt_RaycastBatch(const VktRayBox16 *boxes, int box_count,
                     const VktRayQuery *rays, int ray_count, VktRayResult *results)
{
    int r, b;
    int hits = 0;
    if (!rays || !results || ray_count <= 0) return 0;
    if (ray_count > VKT_RAY_MAX_BATCH) ray_count = VKT_RAY_MAX_BATCH;

    for (r = 0; r < ray_count; r++) {
        float best_t = rays[r].max_dist > 0.0f ? rays[r].max_dist : 1000.0f;
        uint32_t best_id = 0xFFFFFFFFu;
        float inv_x = fabsf(rays[r].dir[0]) > 1e-6f ? (1.0f / rays[r].dir[0]) : 1e6f;
        float inv_y = fabsf(rays[r].dir[1]) > 1e-6f ? (1.0f / rays[r].dir[1]) : 1e6f;
        float inv_z = fabsf(rays[r].dir[2]) > 1e-6f ? (1.0f / rays[r].dir[2]) : 1e6f;

        for (b = 0; b < box_count; b++) {
            float tx1, tx2, ty1, ty2, tz1, tz2, tmin, tmax;
            if ((boxes[b].flags & rays[r].mask) == 0u) continue;
            tx1 = (boxes[b].min_v[0] - rays[r].origin[0]) * inv_x;
            tx2 = (boxes[b].max_v[0] - rays[r].origin[0]) * inv_x;
            tmin = vkt_minf(tx1, tx2);
            tmax = vkt_maxf(tx1, tx2);

            ty1 = (boxes[b].min_v[1] - rays[r].origin[1]) * inv_y;
            ty2 = (boxes[b].max_v[1] - rays[r].origin[1]) * inv_y;
            tmin = vkt_maxf(tmin, vkt_minf(ty1, ty2));
            tmax = vkt_minf(tmax, vkt_maxf(ty1, ty2));

            tz1 = (boxes[b].min_v[2] - rays[r].origin[2]) * inv_z;
            tz2 = (boxes[b].max_v[2] - rays[r].origin[2]) * inv_z;
            tmin = vkt_maxf(tmin, vkt_minf(tz1, tz2));
            tmax = vkt_minf(tmax, vkt_maxf(tz1, tz2));

            if (tmax >= vkt_maxf(0.0f, tmin) && tmin < best_t) {
                float th = tmin >= 0.0f ? tmin : 0.0f;
                if (th < best_t) {
                    best_t = th;
                    best_id = boxes[b].id;
                }
            }
        }
        results[r].t_hit = best_t;
        results[r].hit_box_id = best_id;
        results[r].occlusion = (best_id != 0xFFFFFFFFu) ? 1.0f : 0.0f;
        if (best_id != 0xFFFFFFFFu) hits++;
    }
    return hits;
}

/* ---------------- Tabela Acústica Zero-Malloc (Oclusão Ponderada Multi-Parede para SPU2) ---------------- */

static VktRayBox16 s_som_caixas[VKT_SOM_MAX_CAIXAS];      /* explícitas via ps2.som_caixa (portas/zonas) */
static int         s_som_n;
static VktRayBox16 s_som_obj_caixas[VKT_SOM_MAX_CAIXAS];  /* sincronizadas de s_col[] com abafa_som = 1 */
static int         s_som_obj_n;
static VktRayBox16 s_som_transp[VKT_SOM_MAX_CAIXAS];      /* caixas marcadas transparentes ao som (abafa_som = 2) */
static int         s_som_transp_n;

static uint32_t vkt_abs_para_pct(float absorcao)
{
    int pct;
    if (absorcao <= 0.0f) return 0u;
    if (absorcao > 0.95f) absorcao = 0.95f;
    pct = (int)(absorcao * 100.0f + 0.5f);
    if (pct < 1) pct = 1;
    if (pct > 95) pct = 95;
    return (uint32_t)pct;
}

static int vkt_ponto_dentro(const float p[3], const VktRayBox16 *b)
{
    return p[0] >= b->min_v[0] && p[0] <= b->max_v[0] &&
           p[1] >= b->min_v[1] && p[1] <= b->max_v[1] &&
           p[2] >= b->min_v[2] && p[2] <= b->max_v[2];
}

static int vkt_segmento_toca_caixa(const float de[3], const float dir[3], const VktRayBox16 *b)
{
    float t0 = 0.0f, t1 = 1.0f;
    int e;
    for (e = 0; e < 3; e++) {
        if (fabsf(dir[e]) < 1e-6f) {
            if (de[e] < b->min_v[e] || de[e] > b->max_v[e]) return 0;
            continue;
        }
        float inv = 1.0f / dir[e];
        float a = (b->min_v[e] - de[e]) * inv;
        float c = (b->max_v[e] - de[e]) * inv;
        if (a > c) { float tmp = a; a = c; c = tmp; }
        t0 = vkt_maxf(t0, a);
        t1 = vkt_minf(t1, c);
        if (t0 > t1) return 0;
    }
    return 1;
}

static void vkt_preencher_caixa(VktRayBox16 *dst, const float mn[3], const float mx[3], uint32_t flags, uint32_t id)
{
    int e;
    for (e = 0; e < 3; e++) {
        dst->min_v[e] = mn[e] < mx[e] ? mn[e] : mx[e];
        dst->max_v[e] = mn[e] < mx[e] ? mx[e] : mn[e];
    }
    dst->flags = flags;
    dst->id = id;
}

void Vkt_SomLimpar(void)
{
    s_som_n = 0;
    s_som_obj_n = 0;
    s_som_transp_n = 0;
}

void Vkt_SomLimparObjetos(void)
{
    s_som_obj_n = 0;
    s_som_transp_n = 0;
}

int Vkt_SomRegistrarCaixa(const float mn[3], const float mx[3], float absorcao, uint32_t id)
{
    uint32_t pct;
    if (!mn || !mx || s_som_n >= VKT_SOM_MAX_CAIXAS) return -1;
    pct = vkt_abs_para_pct(absorcao > 0.0f ? absorcao : VKT_SOM_ABSORCAO_PADRAO);
    vkt_preencher_caixa(&s_som_caixas[s_som_n], mn, mx, VKT_RAY_FLAGS_ABAFA(pct), id);
    return s_som_n++;
}

int Vkt_SomRegistrarCaixaObjeto(const float mn[3], const float mx[3], float absorcao, uint32_t id)
{
    uint32_t pct;
    if (!mn || !mx || s_som_obj_n >= VKT_SOM_MAX_CAIXAS) return -1;
    pct = vkt_abs_para_pct(absorcao > 0.0f ? absorcao : VKT_SOM_ABSORCAO_PADRAO);
    vkt_preencher_caixa(&s_som_obj_caixas[s_som_obj_n], mn, mx, VKT_RAY_FLAGS_ABAFA(pct), id);
    return s_som_obj_n++;
}

int Vkt_SomRegistrarTransparente(const float mn[3], const float mx[3])
{
    if (!mn || !mx || s_som_transp_n >= VKT_SOM_MAX_CAIXAS) return -1;
    vkt_preencher_caixa(&s_som_transp[s_som_transp_n], mn, mx, 0u, (uint32_t)s_som_transp_n);
    return s_som_transp_n++;
}

int Vkt_SomCaixaAtiva(int idx, int ativa)
{
    if (idx < 0 || idx >= s_som_n) return 0;
    if (ativa) s_som_caixas[idx].flags |= VKT_RAY_FLAG_ABAFA_SOM;
    else s_som_caixas[idx].flags &= ~VKT_RAY_FLAG_ABAFA_SOM;
    return 1;
}

int Vkt_SomQuantasCaixas(void) { return s_som_n + s_som_obj_n; }
int Vkt_SomQuantasTransparentes(void) { return s_som_transp_n; }

int Vkt_SomCaixaTransparente(const float mn[3], const float mx[3])
{
    int i;
    const float eps = 0.05f;
    if (!mn || !mx) return 0;
    for (i = 0; i < s_som_transp_n; i++) {
        const VktRayBox16 *t = &s_som_transp[i];
        if (mn[0] >= t->min_v[0] - eps && mx[0] <= t->max_v[0] + eps &&
            mn[1] >= t->min_v[1] - eps && mx[1] <= t->max_v[1] + eps &&
            mn[2] >= t->min_v[2] - eps && mx[2] <= t->max_v[2] + eps)
            return 1;
    }
    return 0;
}

int Vkt_SomCaixaJaRegistrada(const float mn[3], const float mx[3])
{
    int i;
    const float eps = 0.05f;
    if (!mn || !mx) return 0;
    for (i = 0; i < s_som_obj_n; i++) {
        const VktRayBox16 *t = &s_som_obj_caixas[i];
        if (mn[0] >= t->min_v[0] - eps && mx[0] <= t->max_v[0] + eps &&
            mn[1] >= t->min_v[1] - eps && mx[1] <= t->max_v[1] + eps &&
            mn[2] >= t->min_v[2] - eps && mx[2] <= t->max_v[2] + eps)
            return 1;
    }
    return 0;
}

float Vkt_SomAvaliarCaixas(const VktRayBox16 *boxes, int box_count,
                           const float de[3], const float ate[3], int *out_paredes)
{
    float dir[3];
    float ganho = 1.0f;
    int paredes = 0;
    int b;
    if (out_paredes) *out_paredes = 0;
    if (!boxes || box_count <= 0 || !de || !ate) return 1.0f;
    dir[0] = ate[0] - de[0];
    dir[1] = ate[1] - de[1];
    dir[2] = ate[2] - de[2];
    for (b = 0; b < box_count; b++) {
        uint32_t fl = boxes[b].flags;
        uint32_t pct;
        float absorcao;
        if ((fl & VKT_RAY_FLAG_ABAFA_SOM) == 0u) continue;
        if (vkt_ponto_dentro(de, &boxes[b]) || vkt_ponto_dentro(ate, &boxes[b])) continue;
        if (!vkt_segmento_toca_caixa(de, dir, &boxes[b])) continue;
        pct = (fl & VKT_RAY_ABAFA_PESO_MASK) >> VKT_RAY_ABAFA_PESO_SHIFT;
        absorcao = pct > 0u ? ((float)pct * 0.01f) : VKT_SOM_ABSORCAO_PADRAO;
        if (absorcao > 0.95f) absorcao = 0.95f;
        ganho *= (1.0f - absorcao);
        paredes++;
        if (ganho < VKT_SOM_GANHO_MIN) {
            ganho = VKT_SOM_GANHO_MIN;
        }
    }
    if (out_paredes) *out_paredes = paredes;
    return ganho;
}

float Vkt_SomAvaliarLinha(const float de[3], const float ate[3], int *out_paredes)
{
    int p1 = 0, p2 = 0;
    float g1 = Vkt_SomAvaliarCaixas(s_som_caixas, s_som_n, de, ate, &p1);
    float g2 = Vkt_SomAvaliarCaixas(s_som_obj_caixas, s_som_obj_n, de, ate, &p2);
    float g = g1 * g2;
    if (g < VKT_SOM_GANHO_MIN) g = VKT_SOM_GANHO_MIN;
    if (out_paredes) *out_paredes = p1 + p2;
    return g;
}

void Vkt_CompilarMaterialGs(VktMaterialTipo tipo, float intensidade, VktGsMaterialDesc *out_desc)
{
    int fix;
    if (!out_desc) return;
    if (intensidade < 0.0f) intensidade = 0.0f;
    if (intensidade > 1.0f) intensidade = 1.0f;
    fix = (int)(intensidade * 128.0f + 0.5f);
    memset(out_desc, 0, sizeof(*out_desc));
    out_desc->tipo = tipo;

    switch (tipo) {
        case VKT_MAT_PAREDE_UMIDA_NOIR:
            out_desc->passes_gs = 2u;
            out_desc->usa_fog_gs = 1u;
            out_desc->usa_dither_crt = 1u;
            out_desc->z_write = 1u;
            out_desc->alpha_fix = (uint8_t)(fix > 0 ? fix : 44);
            out_desc->overdraw_permil = 1350u; /* reflexo rasante clipado ~1.35x */
            out_desc->fbmsk = 0x00000000u;
            break;
        case VKT_MAT_METAL_MATCAP:
            out_desc->passes_gs = 2u;
            out_desc->usa_fog_gs = 1u;
            out_desc->usa_dither_crt = 0u;
            out_desc->z_write = 1u;
            out_desc->alpha_fix = (uint8_t)(fix > 0 ? fix : 64);
            out_desc->overdraw_permil = 1250u;
            out_desc->fbmsk = 0x00000000u;
            break;
        case VKT_MAT_FOLHAGEM_PODADA:
            out_desc->passes_gs = 1u;
            out_desc->usa_fog_gs = 1u;
            out_desc->usa_dither_crt = 1u;
            out_desc->z_write = 1u; /* tronco sólido + ATST=GEQUAL, sem empilhar alpha */
            out_desc->alpha_fix = 128u;
            out_desc->overdraw_permil = 1150u;
            out_desc->fbmsk = 0x00000000u;
            break;
        case VKT_MAT_ESPELHO_STENCIL:
            out_desc->passes_gs = 2u;
            out_desc->usa_fog_gs = 1u;
            out_desc->usa_dither_crt = 1u;
            out_desc->z_write = 0u;
            out_desc->alpha_fix = (uint8_t)(fix > 0 ? fix : 56);
            out_desc->overdraw_permil = 1450u;
            out_desc->fbmsk = 0xFF000000u; /* preserva máscara alfa/stencil do piso */
            break;
        case VKT_MAT_NEBLINA_FATIAS_CRT:
            out_desc->passes_gs = 1u;
            out_desc->usa_fog_gs = 1u;
            out_desc->usa_dither_crt = 1u;
            out_desc->fatias_neblina = (uint8_t)(2 + (int)(intensidade * 2.0f + 0.49f)); /* 2..4 fatias */
            if (out_desc->fatias_neblina > 4u) out_desc->fatias_neblina = 4u;
            out_desc->z_write = 0u;
            out_desc->alpha_fix = (uint8_t)(16 + (fix >> 2)); /* alfa baixo p/ zero saturar */
            out_desc->overdraw_permil = (uint16_t)(1000u + (uint16_t)out_desc->fatias_neblina * 90u);
            out_desc->fbmsk = 0xFF000000u;
            break;
        case VKT_MAT_OPACO_PRT:
        default:
            out_desc->passes_gs = 1u;
            out_desc->usa_fog_gs = 1u;
            out_desc->usa_dither_crt = 1u;
            out_desc->z_write = 1u;
            out_desc->alpha_fix = 128u;
            out_desc->overdraw_permil = 1000u;
            out_desc->fbmsk = 0x00000000u;
            break;
    }
}

void Vkt_MatrizDitherCrt4x4(int out_dither_4x4[16])
{
    /* Matriz DIMX 4x4 balanceada (-4..+3) para eliminar banding de neblina e tela 16-bit no GS */
    static const int s_dimx[16] = {
        -4,  2, -3,  3,
         0, -2,  1, -1,
        -3,  3, -4,  2,
         1, -1,  0, -2
    };
    int i;
    if (!out_dither_4x4) return;
    for (i = 0; i < 16; i++) out_dither_4x4[i] = s_dimx[i];
}

int RealismoPs2_Teste(char *msg, int max)
{
    uint8_t *scratch = Mapa_Rascunho();
    VktMemoryMap mm;
    size_t caps[ARENA_COUNT] = { 16384u, 16384u, 65536u, 32768u, 8192u };
    int malloc_antes;
    uint8_t *pak_buf;
    VktPakHeader *hdr;
    VktSectionEntry *secs;
    const VktPakHeader *vh = NULL;
    const VktSectionEntry *vs = NULL;
    uint32_t mesh_sz = 0u;
    const void *mesh_ptr;
    VktDmaDoubleBuffer db = { 0 };
    DmaTag128 *t1, *t2, *tend;
    VktPrtProbe probes[2];
    float c0[4], c1[4], c2[4], c3[4], rgb[3];
    float p_meio[3] = { 2.0f, 1.0f, 0.0f };
    float n_up[3] = { 0.0f, 1.0f, 0.0f };
    float base_c[3] = { 128.0f, 128.0f, 128.0f };
    VktRayBox16 boxes[2];
    VktRayQuery rays[2];
    VktRayResult rres[2];
    int hits;
    VktGsMaterialDesc mat_umido, mat_fog;
    int dimx[16];
    int sum_dimx = 0, i;

    if (!scratch) {
        snprintf(msg, (size_t)max, "rascunho nulo");
        return 0;
    }

    MallocConta_Ligar(1);
    malloc_antes = MallocConta_Total();

    /* 1. Mapa de 5 arenas determinísticas alinhadas a 128B */
    if (!Vkt_MemMapInit(&mm, scratch, 200000u, caps)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "memmap init falhou");
        return 0;
    }
    for (i = 0; i < ARENA_COUNT; i++) {
        if (!PS2_IS_ALIGNED(mm.arenas[i].base, 128u)) {
            MallocConta_Ligar(0);
            snprintf(msg, (size_t)max, "arena %d desalinhada", i);
            return 0;
        }
    }

    /* 2. Construção e validação zero-copy de um contêiner .vktpak (VTPK) com 3 seções alinhadas a 128B */
    pak_buf = (uint8_t *)vkt_arena_alloc(&mm.arenas[ARENA_STREAMING], 1024u, 128u);
    if (!pak_buf) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "falha alloc pak");
        return 0;
    }
    memset(pak_buf, 0, 1024u);
    hdr = (VktPakHeader *)pak_buf;
    secs = (VktSectionEntry *)(pak_buf + sizeof(VktPakHeader));
    hdr->magic = VKT_MAGIC_PAK;
    hdr->ver_major = VKT_VERSION_MAJ;
    hdr->ver_minor = VKT_VERSION_MIN;
    hdr->section_count = 3u;
    hdr->total_bytes = 1024u;

    secs[0].type = SEC_MESH_VU1;
    secs[0].flags = VKT_SEC_FLAG_DOUBLE_BUF;
    secs[0].offset = 256u;
    secs[0].size = 192u;
    secs[0].padded_size = 192u;

    secs[1].type = SEC_TEX_CLUT;
    secs[1].flags = VKT_SEC_FLAG_RESIDENT_VRAM;
    secs[1].offset = 512u;
    secs[1].size = 240u;
    secs[1].padded_size = 240u;
    secs[1].vram_addr = 1360u;

    secs[2].type = SEC_COLLISION;
    secs[2].flags = 0u;
    secs[2].offset = 768u;
    secs[2].size = 96u;
    secs[2].padded_size = 96u;

    for (i = 0; i < 192; i++) pak_buf[256 + i] = (uint8_t)(i ^ 0x5Au);
    hdr->crc32 = Vkt_Crc32(pak_buf + sizeof(VktPakHeader), 1024u - sizeof(VktPakHeader));

    if (!Vkt_PakValidate(pak_buf, 1024u, &vh, &vs)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "pak validate falhou");
        return 0;
    }
    mesh_ptr = Vkt_PakGetSection(pak_buf, vh, vs, SEC_MESH_VU1, &mesh_sz);
    if (!mesh_ptr || mesh_sz != 192u || !PS2_IS_ALIGNED(mesh_ptr, 128u)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "secao mesh desalinhada");
        return 0;
    }

    /* 3. Double-buffering DMA/VIF + corte automático de HLOD distante na reserva */
    Vkt_DmaDoubleInit(&db, &mm.arenas[ARENA_DMA_CHAIN]);
    if (!Vkt_DmaBeginFrame(&db)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "dma begin falhou");
        return 0;
    }
    t1 = Vkt_DmaPushRef(&db, mesh_ptr, 192u, 101u, 0, 0.15f);
    t2 = Vkt_DmaPushRef(&db, pak_buf + 512u, 240u, 102u, 1, 0.15f);
    tend = Vkt_DmaEndFrame(&db);
    if (!t1 || !t2 || !tend || t1->qwc != 12u || tend->dma_tag_hi != VKT_VIF_FLUSHE) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "dma tags invalidas");
        return 0;
    }

    /* 4. Iluminação indireta PRT/SH1 (rebote quente vs frio sem traçar raios na VU1) */
    memset(probes, 0, sizeof(probes));
    probes[0].pos[0] = 0.0f; probes[0].pos[1] = 1.0f; probes[0].pos[2] = 0.0f; probes[0].radius = 5.0f;
    probes[0].c1[0] = 0.50f; probes[0].c1[1] = 0.30f; probes[0].c1[2] = 0.10f;
    probes[0].c3[0] = 0.80f; probes[0].c3[1] = 0.60f; probes[0].c3[2] = 0.40f;

    probes[1].pos[0] = 4.0f; probes[1].pos[1] = 1.0f; probes[1].pos[2] = 0.0f; probes[1].radius = 5.0f;
    probes[1].c1[0] = 0.10f; probes[1].c1[1] = 0.30f; probes[1].c1[2] = 0.50f;
    probes[1].c3[0] = 0.40f; probes[1].c3[1] = 0.60f; probes[1].c3[2] = 0.90f;

    Vkt_PrtBlendProbes(probes, 2, p_meio, c0, c1, c2, c3);
    Vkt_PrtEvalVertex(n_up, base_c, c0, c1, c2, c3, rgb);
    if (rgb[0] < 90.0f || rgb[2] < 90.0f || rgb[0] > 255.0f) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "prt invalido r=%d b=%d", (int)rgb[0], (int)rgb[2]);
        return 0;
    }

    /* 5. Raycast esparso coerente (1 bloqueado por parede, 1 livre) */
    memset(boxes, 0, sizeof(boxes));
    boxes[0].min_v[0] = 2.0f; boxes[0].min_v[1] = 0.0f; boxes[0].min_v[2] = -2.0f; boxes[0].flags = 3u;
    boxes[0].max_v[0] = 3.0f; boxes[0].max_v[1] = 3.0f; boxes[0].max_v[2] =  2.0f; boxes[0].id = 77u;

    memset(rays, 0, sizeof(rays));
    rays[0].origin[0] = 0.0f; rays[0].origin[1] = 1.5f; rays[0].origin[2] = 0.0f;
    rays[0].dir[0] = 1.0f; rays[0].dir[1] = 0.0f; rays[0].dir[2] = 0.0f;
    rays[0].max_dist = 10.0f; rays[0].mask = 1u;

    rays[1].origin[0] = 0.0f; rays[1].origin[1] = 1.5f; rays[1].origin[2] = 0.0f;
    rays[1].dir[0] = 0.0f; rays[1].dir[1] = 1.0f; rays[1].dir[2] = 0.0f;
    rays[1].max_dist = 10.0f; rays[1].mask = 1u;

    hits = Vkt_RaycastBatch(boxes, 1, rays, 2, rres);
    if (hits != 1 || rres[0].hit_box_id != 77u || fabsf(rres[0].t_hit - 2.0f) > 0.01f || rres[1].hit_box_id != 0xFFFFFFFFu) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "raycast falhou hits=%d t_cm=%d", hits, (int)(rres[0].t_hit * 100.0f));
        return 0;
    }

    /* 6. Compilador de sub-passes GS + Dither CRT 4x4 */
    Vkt_CompilarMaterialGs(VKT_MAT_PAREDE_UMIDA_NOIR, 0.5f, &mat_umido);
    Vkt_CompilarMaterialGs(VKT_MAT_NEBLINA_FATIAS_CRT, 0.7f, &mat_fog);
    Vkt_MatrizDitherCrt4x4(dimx);
    for (i = 0; i < 16; i++) sum_dimx += dimx[i];
    if (mat_umido.passes_gs != 2u || mat_fog.fatias_neblina < 2u || mat_fog.fatias_neblina > 4u || sum_dimx != -8) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "gs material/dither invalido");
        return 0;
    }

    /* 7. Garantia inegociável: ZERO bytes/chamadas de malloc dinâmico! */
    if (MallocConta_Total() != malloc_antes) {
        int delta = MallocConta_Total() - malloc_antes;
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "malloc proibido detectado (%d)", delta);
        return 0;
    }
    MallocConta_Ligar(0);

    snprintf(msg, (size_t)max,
             "arenas=5(128B) vtpk_crc=0x%08X dma_qwc=%u prt_rgb=(%d,%d,%d) rays=%d/2 fog_fatias=%u malloc=0",
             (unsigned)hdr->crc32, (unsigned)db.qwords_submitted,
             (int)(rgb[0] + 0.5f), (int)(rgb[1] + 0.5f), (int)(rgb[2] + 0.5f),
             hits, (unsigned)mat_fog.fatias_neblina);
    return 1;
}
