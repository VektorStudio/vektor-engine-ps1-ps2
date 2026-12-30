/*
 * PS2 ENGINE - STREAMING ASSINCRONO DE CHUNKS .VCHK (IOP -> EE) COM CACHE LRU
 *
 * Consome exatamente o formato binario gerado por Ps2WorldBaker.cs:
 *   - Cabecalho VktPakHeader (32 bytes, magic "VCHK" = 0x4B484356, alinhado em 16/128B)
 *   - Tabela VktSectionEntry (32 bytes por secao, offsets alinhados em 128B, payload multiplo de 16B)
 *   - Validacao CRC-32 IEEE sobre os bytes apos os primeiros 32 bytes do cabecalho
 *
 * Zero malloc apos inicializacao: usa um buffer estatico/externo alinhado em 128 bytes
 * fatiado em VCHK_SLOTS slots de tamanho fixo (VCHK_SLOT_BYTES).
 * Leitura em fatias (VCHK_FATIA_BYTES por frame) para nao travar o loop de 60 Hz.
 */
#ifndef PS2_STREAMING_VCHK_H
#define PS2_STREAMING_VCHK_H

#include <stdint.h>
#include <stddef.h>

#define VCHK_MAGIC        0x4B484356u /* "VCHK" em little-endian */
#define VCHK_ALIGN_DMA    128u
#define VCHK_ALIGN_QWC    16u
#define VCHK_SLOTS        6
#define VCHK_SLOT_BYTES   (64u * 1024u) /* 64 KB por slot (384 KB total) */
#define VCHK_FATIA_BYTES  (16u * 1024u) /* fatia maxima lida por quadro */
#define VCHK_CAMINHO_MAX  96

typedef enum {
    VCHK_SEC_MESH_VU1  = 1u,
    VCHK_SEC_TEX_CLUT  = 2u,
    VCHK_SEC_COLLISION = 3u,
    VCHK_SEC_ENTITIES  = 4u,
    VCHK_SEC_HLOD      = 6u
} VchkSectionType;

#define VCHK_FLAG_RESIDENT_VRAM 0x01u
#define VCHK_FLAG_DOUBLE_BUF    0x02u
#define VCHK_FLAG_DISTANT_HLOD  0x04u
#define VCHK_FLAG_VERT_COMPACTO 0x08u

/* Cabecalho de 16B antes dos vertices VertCompacto20 quando VCHK_FLAG_VERT_COMPACTO esta ativo. */
typedef struct __attribute__((aligned(16))) {
    uint32_t vertex_count;
    uint32_t tri_count;
    float    escala_pos;
    uint32_t flags;
} VchkMeshCompactoHeader;

_Static_assert(sizeof(VchkMeshCompactoHeader) == 16, "VchkMeshCompactoHeader deve ter 16 bytes");

typedef struct __attribute__((aligned(16))) {
    uint32_t magic;
    uint16_t ver_major;
    uint16_t ver_minor;
    uint32_t section_count;
    uint32_t total_bytes;
    uint32_t crc32;
    uint32_t reserved[3];
} VchkHeader;

typedef struct __attribute__((aligned(16))) {
    uint32_t type;
    uint32_t flags;
    uint32_t offset;
    uint32_t size;
    uint32_t padded_size;
    uint32_t vram_addr;
    uint32_t reserved[2];
} VchkSection;

_Static_assert(sizeof(VchkHeader) == 32, "VchkHeader deve ter 32 bytes");
_Static_assert(sizeof(VchkSection) == 32, "VchkSection deve ter 32 bytes");

typedef enum {
    VCHK_ESTADO_LIVRE = 0,
    VCHK_ESTADO_LENDO = 1,
    VCHK_ESTADO_PRONTO = 2,
    VCHK_ESTADO_ERRO = 3
} VchkEstado;

/* Callback de leitura por fatia (ex.: Disco_LerParte no PS2 ou leitura de memoria/arquivo em testes) */
typedef int (*VchkLerFn)(const char *caminho, int inicio, void *dados, int n, void *ctx);

typedef struct {
    int id;
    int estado;
    char caminho[VCHK_CAMINHO_MAX];
    uint32_t bytes_total;
    uint32_t bytes_lidos;
    uint32_t ultimo_uso;   /* tick LRU */
    uint32_t crc_ok;
    uint32_t section_count;
    int usar_hlod;
    uint8_t *buf;          /* alinhado em 128 bytes */
} VchkSlot;

typedef struct {
    int ativos;
    int prontos;
    int lendo;
    int erros;
    uint32_t evicoes_lru;
    uint32_t acertos_cache;
    uint32_t crc_falhas;
} VchkStats;

void VchkStream_Iniciar(VchkLerFn ler_fn, void *ctx);
void VchkStream_Limpar(void);

/* Solicita chunk pelo ID e caminho. Se ja estiver no cache, atualiza LRU e devolve o slot imediatamente.
 * Caso contrario, reaproveita slot livre ou despeja o LRU (menos recentemente usado) e agenda leitura em fatias. */
int VchkStream_Pedir(int chunk_id, const char *caminho, uint32_t tamanho_esperado, int usar_hlod);

/* Atualiza a fila de streaming (le ate orcamento_bytes neste quadro; 0 = VCHK_FATIA_BYTES).
 * Devolve quantos bytes foram lidos neste quadro. */
int VchkStream_Passo(uint32_t orcamento_bytes);

/* Mantem no cache apenas chunks visiveis no PVS atual (descarta slots fora da mascara pvs_ids). */
int VchkStream_AplicarPvs(const int *pvs_ids, int n_pvs);

/* Retorna ponteiro alinhado em 128B para o payload de uma secao dentro de um chunk PRONTO (ou NULL). */
const void *VchkStream_ObterSecao(int chunk_id, uint32_t tipo_secao, uint32_t *out_bytes);

/* Mesma busca devolvendo tambem as flags da secao (ex.: VCHK_FLAG_VERT_COMPACTO). */
const void *VchkStream_ObterSecaoEx(int chunk_id, uint32_t tipo_secao, uint32_t *out_bytes, uint32_t *out_flags);

/* Retorna 1 se a secao de malha do chunk usa o layout VertCompacto20 (20 B/vertice). */
int VchkStream_EhVertCompacto(int chunk_id, uint32_t tipo_secao);

/* Retorna o estado atual do chunk (VCHK_ESTADO_*). */
int VchkStream_Estado(int chunk_id);

/* Estatisticas de LRU / cache / integridade. */
void VchkStream_Stats(VchkStats *out);

/* CRC-32 IEEE compativel com Ps2WorldBaker.cs */
uint32_t VchkStream_Crc32(const void *dados, uint32_t bytes);

/* Autoteste de validacao real (LRU eviction, leitura fatiada, PVS filter, CRC32 ok + corrupcao rejeitada). */
int VchkStream_Teste(char *msg, int max);

#endif
