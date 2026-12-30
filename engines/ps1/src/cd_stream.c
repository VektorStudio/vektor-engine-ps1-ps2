/**
 * ==============================================================================
 * PS1 ENGINE - CD-ROM ASYNC STREAMING (CAPÍTULO 2)
 * ==============================================================================
 * Implementação do streaming assíncrono e não-bloqueante via CD-ROM do PS1.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 * Restrições e Paridade de Silício:
 * - Leitura a velocidade 2x (~300 KB/s) via CdlModeSpeed.
 * - Setores CD-XA Mode 2 Form 1 (2048 bytes por setor).
 * - DMA Canal 3 descarrega diretamente para a memória sem travar CPU/GPU.
 * - Zero Float, Zero Malloc.
 * ==============================================================================
 */

#include "ps1_opt.h"
#include "music.h"
#include "cd_stream.h"
#include <string.h>
#include <stdio.h>

#ifdef __mips__
#include <psxcd.h>
#include <psxapi.h>
#else
/* Declarações canônicas de compatibilidade para compilação host */
typedef struct {
    uint8_t minute;
    uint8_t second;
    uint8_t sector;
    uint8_t track;
} CdlLOC;

typedef struct {
    CdlLOC   pos;
    uint32_t size;
    char     name[16];
} CdlFILE;

#define CdlNop          0x01
#define CdlSetloc       0x02
#define CdlSetmode      0x0E
#define CdlPause        0x09
#define CdlStop         0x08
#define CdlGetTN        0x13
#define CdlGetlocL      0x10
#define CdlGetlocP      0x11
#define CdlStandby      0x07
#define CdlModeSpeed    0x80

static int  s_host_mock_read_ticks = 0;
static void CdInit(void) {}
static int  CdControl(uint8_t com, const uint8_t *param, uint8_t *result) {
    (void)param;
    if (result) {
        result[0] = CD_STAT_SPINDLE_SPINNING;
        if (com == CdlGetTN) {
            result[1] = 1;
            result[2] = 2;
        }
    }
    return 1;
}
static int  CdControlB(uint8_t com, const uint8_t *param, uint8_t *result) {
    return CdControl(com, param, result);
}
static int  CdRead(int sectors, uint32_t *buf, int mode) {
    (void)sectors; (void)buf; (void)mode;
    s_host_mock_read_ticks = 3;
    return 1;
}
static int  CdReadSync(int mode, uint8_t *result) {
    (void)mode; (void)result;
    if (s_host_mock_read_ticks > 0) {
        s_host_mock_read_ticks--;
        return s_host_mock_read_ticks;
    }
    return 0;
}
static int  CdSync(int mode, uint8_t *result) {
    (void)mode; (void)result;
    return 0;
}
static CdlFILE* CdSearchFile(CdlFILE *fp, const char *name) {
    if (!fp || !name) return NULL;
    fp->size = 65536;
    fp->pos.minute = 0;
    fp->pos.second = 2;
    fp->pos.sector = 0;
    fp->pos.track = 1;
    strncpy(fp->name, name, sizeof(fp->name) - 1);
    return fp;
}
static void CdIntToPos(int lba, CdlLOC *pos) {
    if (!pos) return;
    int f = (lba % 75);
    int s = (lba / 75) % 60;
    int m = (lba / (75 * 60));
    pos->minute = (uint8_t)m;
    pos->second = (uint8_t)s;
    pos->sector = (uint8_t)f;
    pos->track = 1;
}
#endif

/* DT-418: o índice do disco (o CDINDEX.BIN lido inteiro: "CDX1", quantidade e 3 palavras por arquivo) */
#define CD_INDEX_WORDS (((8u + 12u * CD_INDEX_MAX + 2047u) / 2048u) * 512u)
static uint32_t s_index_raw[CD_INDEX_WORDS] PS1_ALIGNED4;
static uint32_t s_index_count, s_index_hits, s_index_misses;

uint32_t CdIndex_Hash(const char *path) {
    uint32_t h = 0x811C9DC5u;
    if (!path) return h;
    if (strncmp(path, "cdrom:", 6) == 0) path += 6;
    if (*path != '\\') h = (h ^ (uint32_t)'\\') * 0x01000193u; /* a barra do começo conta mesmo sem ela no nome */
    for (; *path && *path != ';'; path++) {
        uint32_t c = (uint8_t)*path;
        if (c >= 'a' && c <= 'z') c -= 32u;
        h = (h ^ c) * 0x01000193u;
    }
    return h;
}

void CdIndex_Clear(void) { s_index_count = 0; }
uint32_t CdIndex_Count(void) { return s_index_count; }
uint32_t CdIndex_Hits(void) { return s_index_hits; }
uint32_t CdIndex_Misses(void) { return s_index_misses; }

bool CdIndex_Find(const char *path, uint32_t *lba, uint32_t *size) {
    uint32_t h = CdIndex_Hash(path);
    const uint32_t *e = s_index_raw + 2;
    for (uint32_t i = 0; i < s_index_count; i++, e += 3) {
        if (e[0] != h) continue;
        *lba = e[1];
        *size = e[2];
        s_index_hits++;
        return true;
    }
    s_index_misses++;
    return false;
}

uint32_t CdIndex_Load(void) {
    s_index_count = 0;
#ifdef __mips__
    CdlFILE f;
    Music_CdBusy();
    if (!CdSearchFile(&f, "\\CDINDEX.BIN;1")) return 0;
    uint32_t sectors = ((uint32_t)f.size + 2047u) / 2048u;
    if (f.size < 8 || sectors * 512u > CD_INDEX_WORDS) sectors = CD_INDEX_WORDS / 512u; /* grande demais: os primeiros */
    if (!CdControl(CdlSetloc, (const uint8_t *)&f.pos, NULL)) return 0;
    if (!CdRead((int)sectors, s_index_raw, CdlModeSpeed) || CdReadSync(0, NULL) != 0) return 0;
    if (memcmp(s_index_raw, "CDX1", 4) != 0) return 0;
    uint32_t n = s_index_raw[1], cabe = (sectors * 2048u - 8u) / 12u;
    if (n > cabe) n = cabe;
    if (n > CD_INDEX_MAX) n = CD_INDEX_MAX;
    s_index_count = n;
#endif
    return s_index_count;
}

/* Contexto global do subsistema de streaming alinhado a 4 bytes para DMA */
static CdStreamContext s_CdContext PS1_ALIGNED4;
/* P33: o pedido em andamento (para ler de novo do mesmo lugar), as tentativas e as esperas da tampa */
static CdlLOC s_pedido_pos;
static int s_tentativas, s_tampas, s_falhas_teste, s_tampa_teste;

void CdStream_Init(void) {
    memset(&s_CdContext, 0, sizeof(CdStreamContext));
    s_CdContext.state = CD_STREAM_IDLE;
    s_CdContext.drive_speed = CD_DRIVE_SPEED_2X;

    CdInit();

    /* Configura o drive para velocidade 2x (300 KB/s - Mode 2 Form 1) bloqueante logo ao ligar */
    uint8_t mode = CdlModeSpeed;
    CdControlB(CdlSetmode, &mode, NULL);
}

/*
 * AU5 (PS1-A05-ERR-002): pede a leitura guardada (s_pedido_pos, total_sectors, dest_buffer) e confere a resposta do
 * leitor. Antes o retorno do CdControl e do CdRead era ignorado e o estado ia para READING sem confirmação: com o
 * comando recusado, o CdReadSync seguinte podia responder "pronto" para uma leitura que nunca começou (o buffer com o
 * que estava antes). Agora a recusa conta como a falha de uma tentativa: o CdStream_Update pede de novo até o limite
 * de tentativas (o mesmo caminho do erro de leitura).
 */
static bool s_pedido_recusado;

static bool PedirLeitura(void) {
    s_CdContext.sectors_read = 0;
    s_CdContext.state = CD_STREAM_READING;
    s_pedido_recusado = !CdControl(CdlSetloc, (const uint8_t *)&s_pedido_pos, NULL) ||
                        !CdRead((int)s_CdContext.total_sectors, (uint32_t *)s_CdContext.dest_buffer, CdlModeSpeed);
    return true;
}

bool CdStream_StartRead(const char *filename, uint8_t *dest_buffer, size_t max_bytes) {
    if (!filename || !dest_buffer || max_bytes == 0) return false;
    if (((uintptr_t)dest_buffer & 3) != 0) return false;
    if (CdStream_IsBusy()) return false;
    Music_CdBusy(); /* a leitura para a música do CD: ela é retomada depois (Music_Tick) */

    CdlFILE file_entry;
    uint32_t ilba, isize;
    if (CdIndex_Find(filename, &ilba, &isize)) {
        /* DT-418: a posição vem do índice do disco (sem ler o diretório) */
        file_entry.size = (int)isize;
        CdIntToPos((int)ilba, &file_entry.pos);
    } else if (!CdSearchFile(&file_entry, filename)) {
        s_CdContext.state = CD_STREAM_ERROR;
        s_CdContext.error_code = -1;
        return false;
    }

    uint32_t file_size = file_entry.size;
    uint32_t sectors = (file_size + CD_SECTOR_SIZE_DATA - 1) / CD_SECTOR_SIZE_DATA;
    /* AU5 (16/11/2026, PS1-A05-ERR-001): o CD escreve setores inteiros. Antes o tamanho era cortado no max_bytes e o
     * arredondamento para setores vinha depois: com um max_bytes fora do múltiplo de 2048 a leitura passava do buffer
     * em até 2047 bytes, e um arquivo maior que o buffer chegava cortado como se estivesse inteiro. Agora o arquivo
     * que não cabe em setores inteiros no buffer é recusado (como o Assets_ReadCdFile, que devolve -2). */
    if (sectors == 0u || (uint64_t)sectors * CD_SECTOR_SIZE_DATA > (uint64_t)max_bytes) {
        s_CdContext.state = CD_STREAM_ERROR;
        s_CdContext.error_code = -2;
        printf("PS1ENGINE:CD %s: %u bytes nao cabem nos %u do buffer\n", filename, (unsigned)file_size, (unsigned)max_bytes);
        return false;
    }
    s_CdContext.file_size_bytes = file_size;
    s_CdContext.total_sectors = sectors;
    s_CdContext.sectors_read = 0;
    s_CdContext.dest_buffer = dest_buffer;
    s_CdContext.state = CD_STREAM_SEEKING;
    s_CdContext.error_code = 0;

    s_pedido_pos = file_entry.pos;
    s_tentativas = 1;
    s_tampas = 0;
    return PedirLeitura();
}

bool CdStream_StartReadLBA(uint32_t lba, uint32_t sector_count, uint8_t *dest_buffer) {
    if (!dest_buffer || sector_count == 0) return false;
    if (((uintptr_t)dest_buffer & 3) != 0) return false;
    if (CdStream_IsBusy()) return false;
    Music_CdBusy(); /* a leitura para a música do CD: ela é retomada depois (Music_Tick) */

    CdlLOC loc;
    CdIntToPos((int)lba, &loc);

    s_CdContext.start_lba = lba;
    s_CdContext.total_sectors = sector_count;
    s_CdContext.sectors_read = 0;
    s_CdContext.file_size_bytes = sector_count * CD_SECTOR_SIZE_DATA;
    s_CdContext.dest_buffer = dest_buffer;
    s_CdContext.state = CD_STREAM_SEEKING;
    s_CdContext.error_code = 0;

    s_pedido_pos = loc;
    s_tentativas = 1;
    s_tampas = 0;
    return PedirLeitura();
}

bool CD_Stream_ReadSectorAsync(uint32_t lba, uint32_t sector_count, uint8_t *dest_buffer) {
    if (!dest_buffer || sector_count == 0) {
        return false;
    }
    return CdStream_StartReadLBA(lba, sector_count, dest_buffer);
}


/* P33: o status do leitor pelo CdlNop: a tampa está (ou esteve) aberta? O Nop limpa o bit quando ela já fechou. */
static bool TampaAbertaAgora(void) {
    if (s_tampa_teste > 0) {
        s_tampa_teste--;
        return true;
    }
    uint8_t res[4] = { 0 };
    CdControl(CdlNop, NULL, res);
    return (res[0] & CD_STAT_SHELL_OPEN) != 0;
}

/* P33: pede de novo a leitura guardada, do mesmo lugar */
static void LerDeNovo(void) {
    s_tentativas++;
    CdControl(CdlPause, NULL, NULL);
    (void)PedirLeitura(); /* AU5: com a resposta do leitor conferida */
}

CdStreamState CdStream_Update(void) {
    if (s_CdContext.state == CD_STREAM_TAMPA) {
        /* P33: um Nop por chamada até a tampa fechar; aí o motor volta a girar e a leitura é pedida de novo */
        if (!TampaAbertaAgora()) {
            CdControl(CdlStandby, NULL, NULL);
            LerDeNovo();
        }
        return s_CdContext.state;
    }
    if (s_CdContext.state != CD_STREAM_READING && s_CdContext.state != CD_STREAM_SEEKING) {
        return s_CdContext.state;
    }

    uint8_t sync_res = 0;
    int remaining;
    if (s_pedido_recusado) {
        /* AU5 (PS1-A05-ERR-002): o leitor recusou o pedido: a leitura nem começou (conta como a falha da tentativa) */
        s_pedido_recusado = false;
        remaining = -1;
    } else {
        remaining = CdReadSync(1, &sync_res);
    }
    if (remaining == 0 && s_falhas_teste > 0) {
        s_falhas_teste--; /* o autoteste: esta leitura conta como falha */
        remaining = -1;
    }
    if (remaining < 0) {
        if (TampaAbertaAgora()) {
            s_tampas++;
            s_CdContext.state = CD_STREAM_TAMPA;
            printf("PS1ENGINE:CD a tampa abriu no meio da leitura: o jogo pausa ate fechar\n");
        } else if (s_tentativas >= CD_STREAM_TENTATIVAS) {
            s_CdContext.state = CD_STREAM_ERROR;
            s_CdContext.error_code = remaining;
            printf("PS1ENGINE:CD ERRO a leitura em segundo plano nao leu em %d tentativas\n", s_tentativas);
        } else {
            LerDeNovo();
        }
    } else if (remaining == 0) {
        s_CdContext.sectors_read = s_CdContext.total_sectors;
        s_CdContext.state = CD_STREAM_COMPLETED;
    } else {
        if (s_CdContext.total_sectors > (uint32_t)remaining) {
            s_CdContext.sectors_read = s_CdContext.total_sectors - (uint32_t)remaining;
        }
    }

    CdSync(1, NULL);
    return s_CdContext.state;
}

bool CdStream_IsBusy(void) {
    /* P33: com a tampa aberta a leitura ainda não terminou (quem espera, espera ela fechar) */
    return (s_CdContext.state == CD_STREAM_SEEKING || s_CdContext.state == CD_STREAM_READING || s_CdContext.state == CD_STREAM_TAMPA);
}

bool CdStream_TampaAberta(void) { return s_CdContext.state == CD_STREAM_TAMPA; }

void CdStream_UltimaLeitura(int *tentativas, int *tampa) {
    *tentativas = s_tentativas;
    *tampa = s_tampas;
}

void CdStream_FalhasDeTeste(int n, int tampa_conferencias) {
    s_falhas_teste = n;
    s_tampa_teste = tampa_conferencias;
}

CdStreamState CdStream_GetState(void) {
    return s_CdContext.state;
}

void CdStream_Cancel(void) {
    if (CdStream_IsBusy()) {
        CdControl(CdlPause, NULL, NULL);
    }
    s_CdContext.state = CD_STREAM_IDLE;
    s_CdContext.sectors_read = 0;
}

uint32_t CdStream_GetBytesRead(void) {
    return s_CdContext.sectors_read * CD_SECTOR_SIZE_DATA;
}

/* ==============================================================================
 * MITIGAÇÃO DE SECTOR DROP OUT E PROTOCOLO DE TROCA DE DISCO (SCEE V2.9 CAP. 3)
 * ============================================================================== */
static uint32_t   s_dropped_command_count = 0;
static CdSwapStep s_swap_step = CD_SWAP_IDLE;

bool CdStream_IsCommandAllowed(uint8_t com) {
    if (!CdStream_IsBusy()) {
        return true;
    }
    /* Durante CdRead/CdRead2 enquanto CdReadSync ocupado: proibir comandos */
    if (com == CdlNop || com == CdlSetloc || com == CdlGetlocL || com == CdlGetlocP) {
        return false;
    }
    return true;
}

int CdStream_SafeControl(uint8_t com, const uint8_t *param, uint8_t *result) {
    if (!CdStream_IsCommandAllowed(com)) {
        s_dropped_command_count++;
        return 0; /* Bloqueia envio ao barramento para evitar perda de setor */
    }
    return CdControl(com, param, result);
}

uint32_t CdStream_GetDroppedCommandCount(void) {
    return s_dropped_command_count;
}

CdSwapStep CdStream_GetSwapStep(void) {
    return s_swap_step;
}

static void CdSwap_Step1_StopDrive(void) {
    uint8_t mode = 0; /* Normal Speed Mode 1x */
    s_swap_step = CD_SWAP_STEP1_STOP_DRIVE;
    CdControl(CdlSetmode, &mode, NULL);
    CdControl(CdlStop, NULL, NULL);
}

/*
 * AU5 (16/11/2026, PS1-A05-ERR-003): os passos 2 a 5 devolviam true também quando o tempo acabava (o fim de cada laço
 * era "return true"), e o 5 aceitava qualquer disco com target_disc_number >= 0 mesmo sem achar o SYSTEM.CNF: a troca
 * de disco dizia "sucesso" sem nada ter acontecido (o código que simula sucesso, proibido no PLANO_DE_CORRECAO, 0.3).
 * Agora o tempo esgotado e o disco sem SYSTEM.CNF devolvem false e o CD_HandleDiscSwap marca CD_SWAP_ERROR. Ninguém
 * chama a troca hoje (os jogos são de um disco só); quando um jogo de dois discos usar, ela precisa da prova no
 * emulador e no console (regra 24).
 */
static bool CdSwap_Step2_CheckShell(void) {
    uint8_t res[8];
    s_swap_step = CD_SWAP_STEP2_SHELL_OPEN_CLOSE;
    for (int i = 0; i < 2000; i++) {
        memset(res, 0, sizeof(res));
        CdControl(CdlNop, NULL, res);
        if ((res[0] & CD_STAT_SHELL_OPEN) != 0) {
            return true;
        }
    }
    return false;
}

static bool CdSwap_Step3_WaitSpinUp(void) {
    uint8_t res[8];
    s_swap_step = CD_SWAP_STEP3_SPIN_UP;
    for (int i = 0; i < 2000; i++) {
        memset(res, 0, sizeof(res));
        CdControl(CdlNop, NULL, res);
        if ((res[0] & CD_STAT_SPINDLE_SPINNING) != 0) {
            return true;
        }
    }
    return false;
}

static bool CdSwap_Step4_ReadToc(void) {
    uint8_t res[8];
    s_swap_step = CD_SWAP_STEP4_READ_TOC;
    for (int i = 0; i < 50; i++) {
        memset(res, 0, sizeof(res));
        if (CdControl(CdlGetTN, NULL, res) == 1 && res[1] >= 1 && res[2] >= res[1]) {
            return true;
        }
    }
    return false;
}

static bool CdSwap_Step5_ValidateDisc(int target_disc_number) {
    s_swap_step = CD_SWAP_STEP5_VALIDATE_DISC;
    CdlFILE file_info;
    if (target_disc_number < 0) return false;
    return CdSearchFile(&file_info, "\\SYSTEM.CNF;1") != NULL;
}

int CD_HandleDiscSwap(int target_disc_number) {
    CdSwap_Step1_StopDrive();
    if (!CdSwap_Step2_CheckShell()) {
        s_swap_step = CD_SWAP_ERROR;
        return 0;
    }
    if (!CdSwap_Step3_WaitSpinUp()) {
        s_swap_step = CD_SWAP_ERROR;
        return 0;
    }
    if (!CdSwap_Step4_ReadToc()) {
        s_swap_step = CD_SWAP_ERROR;
        return 0;
    }
    if (!CdSwap_Step5_ValidateDisc(target_disc_number)) {
        s_swap_step = CD_SWAP_ERROR;
        return 0;
    }
    s_swap_step = CD_SWAP_SUCCESS;
    uint8_t speed_2x = CdlModeSpeed;
    CdControl(CdlSetmode, &speed_2x, NULL);
    return 1;
}

