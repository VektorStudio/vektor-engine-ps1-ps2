/**
 * ==============================================================================
 * PS1 ENGINE - CD-ROM ASYNC STREAMING (CAPÍTULO 2)
 * ==============================================================================
 * Streaming assíncrono e não-bloqueante via unidade óptica de CD-ROM do PS1.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 * Restrições e Paridade de Silício:
 * - Leitura em velocidade dupla (2x / ~300 KB/s - 307.200 B/s).
 * - Setores canônicos CD-XA Mode 2 Form 1 (2.048 bytes de payload útil).
 * - Transferência direta via DMA Canal 3 (CD-ROM DMA) sem congelar CPU ou FPS.
 * - Zero Malloc / Zero Free / Zero Float.
 * ==============================================================================
 */

#ifndef CD_STREAM_H
#define CD_STREAM_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include "ps1_opt.h"

/* Constantes Físicas do Drive de CD-ROM */
#define CD_SECTOR_SIZE_DATA     2048    /* Setor Mode 2 Form 1 de dados */
#define CD_SPEED_2X_BYTES_SEC   307200  /* ~300 KB/s em 2x */
#define CD_DRIVE_SPEED_2X       2

/* Definições Canônicas de Setores de CD-ROM (SCEE Dev Guide v2.9) */
#define CD_SECTOR_MODE1_SIZE          2048 /* Mode 1: 2048B dados + ECC/EDC executáveis */
#define CD_SECTOR_XA_MODE2_FORM1_SIZE 2048 /* XA Mode 2 Form 1: 2048B áudio/vídeo */

/* Comandos do Controlador de CD (Prevenção de Sector Drop Out) */
#define CD_CMD_NOP      0x01
#define CD_CMD_SETLOC   0x02
#define CD_CMD_STOP     0x08
#define CD_CMD_GETLOCL  0x10
#define CD_CMD_GETLOCP  0x11
#define CD_CMD_GETTN    0x13

/* Bits de Status de Silício do Leitor de CD (result[0]) */
#define CD_STAT_SPINDLE_SPINNING 0x02   /* Bit 1: Motor girando / Spindle motor */
#define CD_STAT_SHELL_OPEN       0x10   /* Bit 4: Tampa do leitor aberta / Shell open */


/**
 * Máquina de Estados do Streaming de CD-ROM
 */
typedef enum {
    CD_STREAM_IDLE = 0,     /* Drive ocioso, pronto para leitura */
    CD_STREAM_SEEKING,      /* Posicionando cabeça óptica no setor LBA */
    CD_STREAM_READING,      /* DMA Canal 3 transferindo setores para a RAM */
    CD_STREAM_COMPLETED,    /* Leitura finalizada com sucesso */
    CD_STREAM_ERROR,        /* Falha de leitura, timeout ou arquivo inexistente */
    CD_STREAM_TAMPA         /* P33: a leitura falhou com a tampa aberta: espera fechar e lê de novo (conta como ocupado) */
} CdStreamState;

/* P33 (13/11/2026): a leitura em segundo plano que falha é pedida de novo do mesmo lugar (CdlPause, CdlSetloc, CdRead),
 * até CD_STREAM_TENTATIVAS vezes, como a leitura comum do assets.c; com a tampa aberta (o bit ShellOpen do status,
 * psx-spx "CDROM - Status Commands"), espera fechar sem travar o quadro e o jogo pausa com o aviso. */
#define CD_STREAM_TENTATIVAS 8
/* a tampa está aberta no meio de uma leitura (o jogo pausa e mostra o aviso) */
bool CdStream_TampaAberta(void);
/* as tentativas da última leitura e quantas vezes ela esperou a tampa */
void CdStream_UltimaLeitura(int *tentativas, int *tampa);
/* autoteste: as próximas N leituras falham; e a tampa parece aberta nas próximas M conferências */
void CdStream_FalhasDeTeste(int n, int tampa_conferencias);

/**
 * Contexto de Operação do Leitor Assíncrono
 */
typedef struct {
    CdStreamState state;            /* Estado atual da máquina */
    uint32_t      start_lba;        /* Setor lógico de início */
    uint32_t      total_sectors;    /* Total de setores da solicitação */
    uint32_t      sectors_read;     /* Setores transferidos até o momento */
    uint32_t      file_size_bytes;  /* Tamanho total do arquivo requisitado */
    uint8_t      *dest_buffer;      /* Ponteiro de destino alinhado na arena */
    uint8_t       drive_speed;      /* 2 = 2x speed (300 KB/s) */
    int           error_code;       /* Código de erro de diagnóstico */
} CdStreamContext;

/* Inicialização do subsistema de CD-ROM e configuração para 2x */
void CdStream_Init(void);

/*
 * O índice do disco (DT-418, 23/10): o tools/cdrom_master.py grava na raiz o CDINDEX.BIN com a posição (LBA) e o
 * tamanho de cada arquivo. O jogo lê o índice uma vez, no começo (CdIndex_Load), e as leituras por nome (a sala nova na
 * troca de sala, os personagens, a música XA, o vídeo) vão direto para a posição: o CdSearchFile não lê o diretório do
 * disco no meio do jogo. Um arquivo fora do índice (ou um disco sem ele) é procurado pelo nome, como antes.
 */
#define CD_INDEX_MAX 500
/* Lê o índice do disco do leitor; devolve quantos arquivos (0 = o disco não tem índice: tudo pelo nome). */
uint32_t CdIndex_Load(void);
/* Esquece o índice (a troca de disco: o próximo disco tem o dele). */
void CdIndex_Clear(void);
uint32_t CdIndex_Count(void);
/* O número do caminho no índice: FNV-1a de 32 bits em maiúsculas, com a barra no começo e sem o ";1" (o mesmo do
 * cdrom_master.py). */
uint32_t CdIndex_Hash(const char *path);
/* A posição e o tamanho do arquivo pelo índice; false = não está nele. */
bool CdIndex_Find(const char *path, uint32_t *lba, uint32_t *size);
/* Quantas vezes um arquivo foi achado pelo índice e quantas foi procurado pelo nome (o CDINDEXTEST e o diagnóstico). */
uint32_t CdIndex_Hits(void);
uint32_t CdIndex_Misses(void);

/* Dispara a leitura assíncrona não-bloqueante buscando o arquivo no ISO */
bool CdStream_StartRead(const char *filename, uint8_t *dest_buffer, size_t max_bytes);

/* Dispara a leitura assíncrona direta a partir de um setor LBA e contagem */
bool CdStream_StartReadLBA(uint32_t lba, uint32_t sector_count, uint8_t *dest_buffer);

/* Leitura assíncrona arquitetural (Silicon Audit) */
bool CD_Stream_ReadSectorAsync(uint32_t lba, uint32_t sector_count, uint8_t *dest_buffer);


/* Atualização por frame da máquina de estados (chamar a cada VBlank/Tick) */
CdStreamState CdStream_Update(void);

/* Retorna se o drive está ocupado com busca ou transferência de dados */
bool CdStream_IsBusy(void);

/* Consulta o estado atual da máquina de streaming */
CdStreamState CdStream_GetState(void);

/* Cancela a leitura corrente e retorna o drive para IDLE */
void CdStream_Cancel(void);

/* Retorna a quantidade de bytes efetivamente transferidos */
uint32_t CdStream_GetBytesRead(void);

/* Sentinela de Prevenção de Sector Drop Out (SCEE Dev Guide v2.9 Cap. 3) */
bool CdStream_IsCommandAllowed(uint8_t com);
int  CdStream_SafeControl(uint8_t com, const uint8_t *param, uint8_t *result);
uint32_t CdStream_GetDroppedCommandCount(void);

/* Protocolo Canônico Sony SCEE Dev Guide v2.9: Troca de Discos (Multi-Disc) */
typedef enum {
    CD_SWAP_IDLE = 0,
    CD_SWAP_STEP1_STOP_DRIVE,       /* 1. Normal Speed Mode e parar com CdlStop */
    CD_SWAP_STEP2_SHELL_OPEN_CLOSE, /* 2. Verificar Bit 4 (0x10) com CdlNop */
    CD_SWAP_STEP3_SPIN_UP,          /* 3. Aguardar Bit 1 (0x02) giro do disco */
    CD_SWAP_STEP4_READ_TOC,         /* 4. CdlGetTN repetido para leitura da TOC */
    CD_SWAP_STEP5_VALIDATE_DISC,    /* 5. Leitura lógica de validação de disco */
    CD_SWAP_SUCCESS,                /* Disco validado e pronto */
    CD_SWAP_ERROR                   /* Falha ou erro de timeout */
} CdSwapStep;

/* Rotina Oficial de Conformidade Sony de Troca de Discos Multi-Disc */
int CD_HandleDiscSwap(int target_disc_number);
CdSwapStep CdStream_GetSwapStep(void);

#endif /* CD_STREAM_H */

