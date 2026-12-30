/* O protocolo PRDS v1 (PRDS4, 28/11/2026): o quadro, o CRC, a compressão, a sequência e a fila limitada.
 * A especificação: docs/prds/PROTOCOLO_V1.md. O mesmo código no PC: tools/prds/protocolo.py;
 * o teste tools/verify/tests/test_prds_protocolo.py (compila este no PC e confere os dois com os mesmos bytes).
 * C puro (stdint), sem malloc: compila no EE e no PC (o teste). */
#ifndef PRDS_PROTOCOLO_H
#define PRDS_PROTOCOLO_H

#include <stdint.h>

#define PRDS_VERSAO 1
#define PRDS_CABECALHO 24
#define PRDS_CARGA_MAX 1400 /* cabe num pacote UDP de 1472 bytes */

/* os canais e as portas (internas do projeto, longe das do ps2link: 0x4711 e 0x4712) */
enum {
    PRDS_CANAL_CONTROLE = 0,      /* TCP 4750 */
    PRDS_CANAL_TELEMETRIA = 1,    /* UDP 4751 */
    PRDS_CANAL_INSTRUMENTACAO = 2,/* UDP 4752 */
    PRDS_CANAL_CAPTURA = 3,       /* UDP 4753 */
    PRDS_CANAL_EVENTOS = 4,       /* UDP 4754 */
    PRDS_CANAL_SESSAO = 5,        /* TCP 4755 */
    PRDS_CANAIS = 6
};
#define PRDS_PORTA_BASE 4750

/* as bandeiras */
#define PRDS_F_COMPRIMIDO 0x01 /* a carga está em PackBits */
#define PRDS_F_CRITICO 0x02    /* a telemetria crítica: passa na frente e não é a descartada na fila cheia */
#define PRDS_F_CONTINUA 0x04   /* um pedaço: a mensagem continua no próximo quadro do mesmo canal */

/* os tipos do canal de controle */
enum {
    PRDS_T_OLA = 1,      /* a carga: a versão (u8) e as capacidades (u32) */
    PRDS_T_BATIDA = 2,   /* a carga: o número (u32) */
    PRDS_T_CAPS = 3,     /* a carga: as capacidades (u32) */
    PRDS_T_RETOMAR = 4,  /* a carga: a sessão (u32) e a última sequência vista em cada canal (6 x u32) */
    PRDS_T_LINHA = 5     /* a carga: uma linha de texto (a telemetria PRDS: de hoje dentro do quadro) */
};

/* as capacidades (o OLA e o CAPS de cada lado; vale o E das duas) */
#define PRDS_C_TELEMETRIA 0x0001
#define PRDS_C_INSTRUMENTACAO 0x0002
#define PRDS_C_CAPTURA_GS 0x0004
#define PRDS_C_EVENTOS 0x0008
#define PRDS_C_MEMORIA_LER 0x0010
#define PRDS_C_BATIDA 0x0020
#define PRDS_C_PACKBITS 0x0040
#define PRDS_C_RETOMAR 0x0080

/* os resultados da leitura */
enum {
    PRDS_OK = 0,
    PRDS_E_CURTO = -1,    /* faltam bytes */
    PRDS_E_MAGIA = -2,    /* não começa com "PRDS" */
    PRDS_E_VERSAO = -3,   /* a versão não é a 1 */
    PRDS_E_TAMANHO = -4,  /* o tamanho passa do máximo ou do buffer */
    PRDS_E_CRC = -5,      /* o CRC não bate */
    PRDS_E_CANAL = -6,    /* o canal não existe */
    PRDS_E_COMPRESSAO = -7/* o PackBits não dá o tamanho original */
};

typedef struct {
    uint8_t versao, canal, flags, tipo;
    uint32_t seq;
    uint32_t tempo_us; /* o relógio de quem mandou, em microssegundos (dá a volta em 71,6 min) */
    uint16_t tamanho;  /* a carga no fio */
    uint16_t original; /* a carga depois de descomprimida */
    uint32_t crc;      /* o CRC-32 (o do zlib) dos 20 primeiros bytes do cabeçalho e da carga no fio */
} PrdsQuadro;

uint32_t Prds_Crc32(uint32_t crc, const void *dados, int n);

/* PackBits (o do TIFF/Apple): devolve os bytes escritos, ou -1 se não couber em max */
int Prds_PackBits(const uint8_t *in, int n, uint8_t *out, int max);
int Prds_UnpackBits(const uint8_t *in, int n, uint8_t *out, int max);

/* monta um quadro em out: com PRDS_F_COMPRIMIDO pedido, só comprime se ficar menor (senão tira a bandeira).
 * Devolve o total de bytes (cabeçalho + carga) ou -1 */
int Prds_Montar(uint8_t *out, int max, int canal, int tipo, int flags, uint32_t seq, uint32_t tempo_us,
                const uint8_t *carga, int n);

/* lê um quadro: confere tudo e põe a carga já descomprimida em carga (até max). Devolve PRDS_OK ou o erro; *usados
 * recebe os bytes do quadro (para o próximo, num fluxo TCP) */
int Prds_Ler(const uint8_t *in, int n, PrdsQuadro *q, uint8_t *carga, int max, int *usados);

/* a sequência de um canal visto pelo receptor */
typedef struct {
    uint32_t esperada;
    uint32_t recebidos, perdidos, repetidos, fora_de_ordem;
    uint32_t janela; /* o bit i: a sequência esperada-1-i chegou (separa o repetido do atrasado) */
    int comecou;
} PrdsSeq;
enum { PRDS_SEQ_NOVO = 0, PRDS_SEQ_SALTO = 1, PRDS_SEQ_VELHO = 2 };
int Prds_SeqVer(PrdsSeq *s, uint32_t seq);

/* a fila limitada da telemetria: PRDS_FILA_N quadros de até PRDS_FILA_L bytes. Cheia: o crítico tira o não crítico
 * mais velho; o não crítico novo é recusado; o crítico com a fila toda crítica é recusado. Nada de malloc */
#define PRDS_FILA_N 32
#define PRDS_FILA_L (PRDS_CABECALHO + 256)
typedef struct {
    uint8_t dados[PRDS_FILA_N][PRDS_FILA_L];
    uint16_t tam[PRDS_FILA_N];
    uint8_t critico[PRDS_FILA_N];
    int n; /* em ordem: o 0 é o mais velho */
    uint32_t recusados, descartados;
} PrdsFila;
void Prds_FilaZerar(PrdsFila *f);
int Prds_FilaPor(PrdsFila *f, const uint8_t *quadro, int n, int critico); /* 1 = entrou */
int Prds_FilaTirar(PrdsFila *f, uint8_t *out, int max); /* o próximo: o crítico mais velho, senão o mais velho; 0 = vazia */

#endif
