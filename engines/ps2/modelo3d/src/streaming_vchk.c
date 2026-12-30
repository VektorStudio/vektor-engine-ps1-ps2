#include "streaming_vchk.h"
#include "vert_compacto.h"

#include <stdio.h>
#include <string.h>

#ifdef _EE
#include "disco.h"
#endif

static uint8_t s_pool[VCHK_SLOTS][VCHK_SLOT_BYTES] __attribute__((aligned(128)));
static VchkSlot s_slots[VCHK_SLOTS];
static uint32_t s_tick;
static uint32_t s_evicoes, s_acertos, s_crc_falhas;
static VchkLerFn s_ler;
static void *s_ctx;

#ifdef _EE
static int LerDiscoPadrao(const char *caminho, int inicio, void *dados, int n, void *ctx)
{
    (void)ctx;
    return Disco_LerParte(caminho, inicio, dados, n);
}
#endif

uint32_t VchkStream_Crc32(const void *dados, uint32_t bytes)
{
    const uint8_t *p = (const uint8_t *)dados;
    uint32_t crc = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < bytes; i++) {
        crc ^= (uint32_t)p[i];
        for (int b = 0; b < 8; b++) {
            uint32_t mask = (uint32_t)-(int32_t)(crc & 1u);
            crc = (crc >> 1) ^ (0xEDB88320u & mask);
        }
    }
    return ~crc;
}

static void ResetSlot(int i)
{
    s_slots[i].id = -1;
    s_slots[i].estado = VCHK_ESTADO_LIVRE;
    s_slots[i].caminho[0] = '\0';
    s_slots[i].bytes_total = 0;
    s_slots[i].bytes_lidos = 0;
    s_slots[i].ultimo_uso = 0;
    s_slots[i].crc_ok = 0;
    s_slots[i].section_count = 0;
    s_slots[i].usar_hlod = 0;
    s_slots[i].buf = s_pool[i];
}

void VchkStream_Limpar(void)
{
    s_tick = 1;
    s_evicoes = 0;
    s_acertos = 0;
    s_crc_falhas = 0;
    for (int i = 0; i < VCHK_SLOTS; i++) ResetSlot(i);
}

void VchkStream_Iniciar(VchkLerFn ler_fn, void *ctx)
{
    VchkStream_Limpar();
#ifdef _EE
    s_ler = ler_fn ? ler_fn : LerDiscoPadrao;
#else
    s_ler = ler_fn;
#endif
    s_ctx = ctx;
}

static int AcharPorId(int chunk_id)
{
    for (int i = 0; i < VCHK_SLOTS; i++)
        if (s_slots[i].estado != VCHK_ESTADO_LIVRE && s_slots[i].id == chunk_id)
            return i;
    return -1;
}

static int EscolherSlotLru(void)
{
    for (int i = 0; i < VCHK_SLOTS; i++)
        if (s_slots[i].estado == VCHK_ESTADO_LIVRE)
            return i;

    int vitima = 0;
    uint32_t menor = 0xFFFFFFFFu;
    for (int i = 0; i < VCHK_SLOTS; i++) {
        if (s_slots[i].ultimo_uso < menor) {
            menor = s_slots[i].ultimo_uso;
            vitima = i;
        }
    }
    s_evicoes++;
    return vitima;
}

static int ValidarChunk(VchkSlot *sl)
{
    if (sl->bytes_lidos < sizeof(VchkHeader)) return 0;
    const VchkHeader *h = (const VchkHeader *)sl->buf;
    if (h->magic != VCHK_MAGIC) return 0;
    if (h->total_bytes < sizeof(VchkHeader) || h->total_bytes > VCHK_SLOT_BYTES) return 0;
    if ((h->total_bytes & (VCHK_ALIGN_DMA - 1u)) != 0u) return 0;
    if (sizeof(VchkHeader) + h->section_count * sizeof(VchkSection) > h->total_bytes) return 0;

    uint32_t crc_calc = VchkStream_Crc32(sl->buf + sizeof(VchkHeader), h->total_bytes - (uint32_t)sizeof(VchkHeader));
    if (crc_calc != h->crc32) {
        s_crc_falhas++;
        return 0;
    }

    const VchkSection *secs = (const VchkSection *)(sl->buf + sizeof(VchkHeader));
    for (uint32_t i = 0; i < h->section_count; i++) {
        if ((secs[i].offset & (VCHK_ALIGN_DMA - 1u)) != 0u) return 0;
        if ((secs[i].padded_size & (VCHK_ALIGN_QWC - 1u)) != 0u) return 0;
        if (secs[i].offset + secs[i].padded_size > h->total_bytes) return 0;
    }

    sl->section_count = h->section_count;
    sl->crc_ok = 1;
    return 1;
}

int VchkStream_Pedir(int chunk_id, const char *caminho, uint32_t tamanho_esperado, int usar_hlod)
{
    if (chunk_id < 0 || !caminho || caminho[0] == '\0') return -1;
    if (tamanho_esperado == 0 || tamanho_esperado > VCHK_SLOT_BYTES) return -1;

    s_tick++;
    int idx = AcharPorId(chunk_id);
    if (idx >= 0) {
        s_slots[idx].ultimo_uso = s_tick;
        s_slots[idx].usar_hlod = usar_hlod ? 1 : 0;
        s_acertos++;
        return idx;
    }

    idx = EscolherSlotLru();
    ResetSlot(idx);
    s_slots[idx].id = chunk_id;
    s_slots[idx].estado = VCHK_ESTADO_LENDO;
    s_slots[idx].bytes_total = tamanho_esperado;
    s_slots[idx].bytes_lidos = 0;
    s_slots[idx].ultimo_uso = s_tick;
    s_slots[idx].usar_hlod = usar_hlod ? 1 : 0;
    strncpy(s_slots[idx].caminho, caminho, VCHK_CAMINHO_MAX - 1);
    s_slots[idx].caminho[VCHK_CAMINHO_MAX - 1] = '\0';
    return idx;
}

int VchkStream_Passo(uint32_t orcamento_bytes)
{
    if (!s_ler) return 0;
    if (orcamento_bytes == 0) orcamento_bytes = VCHK_FATIA_BYTES;

    int total_lido = 0;
    for (int i = 0; i < VCHK_SLOTS && orcamento_bytes > 0; i++) {
        VchkSlot *sl = &s_slots[i];
        if (sl->estado != VCHK_ESTADO_LENDO) continue;

        uint32_t falta = sl->bytes_total - sl->bytes_lidos;
        uint32_t pedir = falta < orcamento_bytes ? falta : orcamento_bytes;
        int r = s_ler(sl->caminho, (int)sl->bytes_lidos, sl->buf + sl->bytes_lidos, (int)pedir, s_ctx);
        if (r <= 0) {
            sl->estado = VCHK_ESTADO_ERRO;
            continue;
        }
        sl->bytes_lidos += (uint32_t)r;
        orcamento_bytes -= (uint32_t)r;
        total_lido += r;

        if (sl->bytes_lidos >= sl->bytes_total) {
            sl->estado = ValidarChunk(sl) ? VCHK_ESTADO_PRONTO : VCHK_ESTADO_ERRO;
        }
    }
    return total_lido;
}

int VchkStream_AplicarPvs(const int *pvs_ids, int n_pvs)
{
    int removidos = 0;
    for (int i = 0; i < VCHK_SLOTS; i++) {
        if (s_slots[i].estado == VCHK_ESTADO_LIVRE) continue;
        int visivel = 0;
        for (int j = 0; j < n_pvs; j++) {
            if (pvs_ids && pvs_ids[j] == s_slots[i].id) {
                visivel = 1;
                break;
            }
        }
        if (!visivel) {
            ResetSlot(i);
            removidos++;
        }
    }
    return removidos;
}

const void *VchkStream_ObterSecaoEx(int chunk_id, uint32_t tipo_secao, uint32_t *out_bytes, uint32_t *out_flags)
{
    int idx = AcharPorId(chunk_id);
    if (idx < 0 || s_slots[idx].estado != VCHK_ESTADO_PRONTO) return NULL;
    s_tick++;
    s_slots[idx].ultimo_uso = s_tick;

    const VchkHeader *h = (const VchkHeader *)s_slots[idx].buf;
    const VchkSection *secs = (const VchkSection *)(s_slots[idx].buf + sizeof(VchkHeader));
    for (uint32_t i = 0; i < h->section_count; i++) {
        if (secs[i].type == tipo_secao) {
            if (out_bytes) *out_bytes = secs[i].size;
            if (out_flags) *out_flags = secs[i].flags;
            return s_slots[idx].buf + secs[i].offset;
        }
    }
    return NULL;
}

const void *VchkStream_ObterSecao(int chunk_id, uint32_t tipo_secao, uint32_t *out_bytes)
{
    return VchkStream_ObterSecaoEx(chunk_id, tipo_secao, out_bytes, NULL);
}

int VchkStream_EhVertCompacto(int chunk_id, uint32_t tipo_secao)
{
    uint32_t flags = 0u;
    const void *p = VchkStream_ObterSecaoEx(chunk_id, tipo_secao, NULL, &flags);
    return (p != NULL && (flags & VCHK_FLAG_VERT_COMPACTO) != 0u) ? 1 : 0;
}

int VchkStream_Estado(int chunk_id)
{
    int idx = AcharPorId(chunk_id);
    return idx < 0 ? VCHK_ESTADO_LIVRE : s_slots[idx].estado;
}

void VchkStream_Stats(VchkStats *out)
{
    if (!out) return;
    memset(out, 0, sizeof(*out));
    for (int i = 0; i < VCHK_SLOTS; i++) {
        if (s_slots[i].estado == VCHK_ESTADO_LIVRE) continue;
        out->ativos++;
        if (s_slots[i].estado == VCHK_ESTADO_PRONTO) out->prontos++;
        else if (s_slots[i].estado == VCHK_ESTADO_LENDO) out->lendo++;
        else if (s_slots[i].estado == VCHK_ESTADO_ERRO) out->erros++;
    }
    out->evicoes_lru = s_evicoes;
    out->acertos_cache = s_acertos;
    out->crc_falhas = s_crc_falhas;
}

/* ------------------------------------------------------------------ Autoteste */

typedef struct {
    uint8_t data[1024];
    uint32_t len;
} MockVchk;

static int MockLer(const char *caminho, int inicio, void *dados, int n, void *ctx)
{
    const MockVchk *m = (const MockVchk *)ctx;
    (void)caminho;
    if (inicio < 0 || (uint32_t)inicio >= m->len) return 0;
    uint32_t disp = m->len - (uint32_t)inicio;
    uint32_t copiar = (uint32_t)n < disp ? (uint32_t)n : disp;
    memcpy(dados, m->data + inicio, copiar);
    return (int)copiar;
}

static void MontarMock(MockVchk *m, uint32_t payload_tag)
{
    memset(m, 0, sizeof(*m));
    m->len = 256u;
    VchkHeader *h = (VchkHeader *)m->data;
    h->magic = VCHK_MAGIC;
    h->ver_major = 1;
    h->ver_minor = 0;
    h->section_count = 1;
    h->total_bytes = 256u;
    VchkSection *s = (VchkSection *)(m->data + sizeof(VchkHeader));
    s->type = VCHK_SEC_MESH_VU1;
    s->offset = 128u;
    s->size = 16u;
    s->padded_size = 16u;
    uint32_t *pl = (uint32_t *)(m->data + 128u);
    pl[0] = payload_tag;
    h->crc32 = VchkStream_Crc32(m->data + sizeof(VchkHeader), h->total_bytes - (uint32_t)sizeof(VchkHeader));
}

int VchkStream_Teste(char *msg, int max)
{
    static MockVchk mock;
    MontarMock(&mock, 0xCAFEBABEu);
    VchkStream_Iniciar(MockLer, &mock);

    /* 1. Leitura fatiada em blocos de 64B (256B = 4 passos) */
    VchkStream_Pedir(10, "C0.VCHK", mock.len, 0);
    int passos = 0;
    while (VchkStream_Estado(10) == VCHK_ESTADO_LENDO && passos < 10) {
        VchkStream_Passo(64u);
        passos++;
    }
    uint32_t sec_sz = 0;
    const uint32_t *pl = (const uint32_t *)VchkStream_ObterSecao(10, VCHK_SEC_MESH_VU1, &sec_sz);
    int ok_carga = (VchkStream_Estado(10) == VCHK_ESTADO_PRONTO && passos == 4 && pl && pl[0] == 0xCAFEBABEu && sec_sz == 16u);

    /* 2. LRU: enche os 6 slots (10..15) e pede mais 1 (16) -> deve despejar o mais antigo (11, ja que 10 foi tocado) */
    for (int id = 11; id <= 15; id++) VchkStream_Pedir(id, "C.VCHK", mock.len, 0);
    VchkStream_Pedir(10, "C0.VCHK", mock.len, 0); /* cache hit, refresca LRU do 10 */
    VchkStream_Pedir(16, "C6.VCHK", mock.len, 0);
    VchkStats st;
    VchkStream_Stats(&st);
    int ok_lru = (st.evicoes_lru == 1u && st.acertos_cache == 1u &&
                  VchkStream_Estado(10) == VCHK_ESTADO_PRONTO && VchkStream_Estado(11) == VCHK_ESTADO_LIVRE);

    /* 3. Filtro PVS: mantem apenas 10 e 16 */
    int pvs[2] = { 10, 16 };
    int rem = VchkStream_AplicarPvs(pvs, 2);
    int ok_pvs = (rem == 4 && VchkStream_Estado(10) == VCHK_ESTADO_PRONTO);

    /* 4. Rejeicao de CRC corrompido (esvazia fila pendente antes de corromper o mock) */
    VchkStream_Passo(1024u);
    uint32_t falhas_antes = 0;
    VchkStream_Stats(&st);
    falhas_antes = st.crc_falhas;
    mock.data[132] ^= 0x5Au;
    VchkStream_Pedir(99, "BAD.VCHK", mock.len, 0);
    VchkStream_Passo(512u);
    VchkStream_Stats(&st);
    int ok_crc = (VchkStream_Estado(99) == VCHK_ESTADO_ERRO && st.crc_falhas == falhas_antes + 1u);

    /* 5. Round-trip de secao marcada com VCHK_FLAG_VERT_COMPACTO (VertCompacto20) */
    memset(&mock, 0, sizeof(mock));
    mock.len = 256u;
    VchkHeader *hc = (VchkHeader *)mock.data;
    hc->magic = VCHK_MAGIC;
    hc->ver_major = 1;
    hc->ver_minor = 0;
    hc->section_count = 1;
    hc->total_bytes = 256u;
    VchkSection *sc = (VchkSection *)(mock.data + sizeof(VchkHeader));
    sc->type = VCHK_SEC_MESH_VU1;
    sc->flags = VCHK_FLAG_DOUBLE_BUF | VCHK_FLAG_VERT_COMPACTO;
    sc->offset = 128u;
    sc->size = 48u; /* 16B header + 20B vert + 6B indices + pad */
    sc->padded_size = 48u;
    VchkMeshCompactoHeader *mh = (VchkMeshCompactoHeader *)(mock.data + 128u);
    mh->vertex_count = 1u;
    mh->tri_count = 0u;
    mh->escala_pos = 1024.0f;
    mh->flags = 1u;
    const float p_in[3] = { 1.25f, 0.5f, -2.0f };
    const float n_in[3] = { 0.0f, 1.0f, 0.0f };
    const uint8_t c_in[4] = { 128, 128, 128, 128 };
    const float uv_in[2] = { 0.5f, 0.25f };
    VertCompacto_Empacotar(p_in, n_in, c_in, uv_in, mh->escala_pos, (VertCompacto20 *)(mock.data + 144u));
    hc->crc32 = VchkStream_Crc32(mock.data + sizeof(VchkHeader), hc->total_bytes - (uint32_t)sizeof(VchkHeader));
    VchkStream_Pedir(77, "VC.VCHK", mock.len, 0);
    VchkStream_Passo(512u);
    uint32_t vbytes = 0u, vflags = 0u;
    const uint8_t *vsec = (const uint8_t *)VchkStream_ObterSecaoEx(77, VCHK_SEC_MESH_VU1, &vbytes, &vflags);
    int ok_vc = 0;
    if (vsec && (vflags & VCHK_FLAG_VERT_COMPACTO) != 0u && VchkStream_EhVertCompacto(77, VCHK_SEC_MESH_VU1)) {
        const VchkMeshCompactoHeader *rh = (const VchkMeshCompactoHeader *)vsec;
        float po[3], no[3], uvo[2];
        uint8_t co[4];
        VertCompacto_Desempacotar((const VertCompacto20 *)(vsec + 16u), 1.0f / rh->escala_pos, po, no, co, uvo);
        float dx = po[0] - p_in[0];
        if (dx < 0.0f) dx = -dx;
        ok_vc = (rh->vertex_count == 1u && dx < 0.002f);
    }

    int ok = ok_carga && ok_lru && ok_pvs && ok_crc && ok_vc;
    snprintf(msg, (size_t)max, "carga=%d(%dp) lru=%d(evic=%u hit=%u) pvs_rem=%d crc_blk=%d vc20=%d",
             ok_carga, passos, ok_lru, (unsigned)st.evicoes_lru, (unsigned)st.acertos_cache, rem, ok_crc, ok_vc);
    VchkStream_Limpar();
    return ok;
}
