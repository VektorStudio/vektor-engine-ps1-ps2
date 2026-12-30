/**
 * ==============================================================================
 * PS1 ENGINE - KERNEL LIBRARY (libapi.lib / SONY LIBREF46 CONFORMANCE)
 * ==============================================================================
 * Mapeamento canónico da biblioteca do Kernel do Sony PlayStation 1 (libapi.lib)
 * em conformidade estrita com o manual Sony LIBREF46 (Páginas 1-3 a 1-82).
 *
 * Características:
 * - 6 Estruturas Canónicas: DIRENTRY, EvCB, EXEC, TCB, TCBH, ToT.
 * - Barramento de Eventos: 32 slots EvCB (DescHW, DescSW, HwVBLANK, etc.).
 * - Seções Críticas: Syscall BIOS vs SwEnter/ExitCriticalSection (mfc0/mtc0).
 * - Threading Cooperativo: Pool de TCBs e troca de contexto (ChangeTh).
 * - 3 Root Counters de Silício: Timers 0 (Pixel), 1 (H-Blank), 2 (SYS/8).
 * - I-Cache Flush Seguro com sentinela contra DMA activo (DPCR 0x1F8010F0).
 * - Proteção dos 64 KB de RAM do Kernel (0x00000000 - 0x0000FFFF).
 *
 * Regras Estritas: Zero Float, Zero Malloc no gameplay loop, Alinhamento 4 bytes.
 * ==============================================================================
 */

#ifndef PS1_KERNEL_H
#define PS1_KERNEL_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

/* ========================================================================== */
/* CONSTANTES CANÓNICAS DO KERNEL (LIBREF46 PÁGINAS 1-3 A 1-8)                */
/* ========================================================================== */

/* Status de Eventos (EvCB.status) */
#define EvStUNUSED        0
#define EvStWAIT          1
#define EvStACTIVE        2
#define EvStALREADY       3

/* Modos de Eventos (EvCB.mode) */
#define EvMdINTR          1
#define EvMdNOINTR        2

/* Classes de Descritores de Eventos */
#define DescMask          0xFF000000u
#define DescHW            0xF0000000u
#define DescEV            0xF1000000u
#define DescRC            0xF2000000u
#define DescUEV           0xF3000000u
#define DescUFunction     0xF3000000u
#define DescSW            0xF4000000u
#define DescTH            0xFF000000u

/* Fontes de Interrupção de Hardware (DescHW | Spec) */
#define HwVBLANK          0x01
#define HwGPU             0x02
#define HwCDROM           0x03
#define HwDMA             0x04
#define HwRTC             0x05
#define HwRTC0            0x05
#define HwRTC1            0x06
#define HwRTC2            0x07
#define HwCNTL            0x08
#define HwSPU             0x09
#define HwPIO             0x0A
#define HwSIO             0x0B

/* Especificadores de Root Counters (Timers de Hardware) */
#define RCntCNT0          0  /* Timer 0: Pixel Clock (0x1F801100) */
#define RCntCNT1          1  /* Timer 1: H-Blank Clock (0x1F801110) */
#define RCntCNT2          2  /* Timer 2: SYS/8 Clock (0x1F801120) */

#define RCntMdINTR        0x1000
#define RCntMdNOINTR      0x2000
#define RCntMdSC          0x0001
#define RCntMdDIV2        0x0100

/* Endereços de Registradores de Hardware de Timers e DMA */
#define PS1_TIMER0_VAL    0x1F801100u
#define PS1_TIMER0_MODE   0x1F801104u
#define PS1_TIMER0_TAR    0x1F801108u

#define PS1_TIMER1_VAL    0x1F801110u
#define PS1_TIMER1_MODE   0x1F801114u
#define PS1_TIMER1_TAR    0x1F801118u

#define PS1_TIMER2_VAL    0x1F801120u
#define PS1_TIMER2_MODE   0x1F801124u
#define PS1_TIMER2_TAR    0x1F801128u

#define PS1_DMA_DPCR      0x1F8010F0u
#define PS1_KERNEL_RAM_GUARD_LIMIT 0x00010000u  /* 64 KB de RAM do Kernel */

#define PS1_MAX_EVENTS    32
#define PS1_MAX_TCBS      8

/* ========================================================================== */
/* AS 6 ESTRUTURAS CANÓNICAS DA LIBREF46                                      */
/* ========================================================================== */

/**
 * 1. struct DIRENTRY (LIBREF46 Página 1-3)
 * Entrada de diretório no sistema de arquivos do PlayStation 1.
 */
struct DIRENTRY {
    char            name[20];
    int32_t         attr;
    int32_t         size;
    struct DIRENTRY *next;
    int32_t         system[8];
} __attribute__((aligned(4)));
typedef struct DIRENTRY DIRENTRY;

/**
 * 2. struct EvCB (LIBREF46 Página 1-4)
 * Bloco de controle de evento (Event Control Block).
 */
struct EvCB {
    uint32_t        desc;
    int32_t         status;
    int32_t         spec;
    int32_t         mode;
    int32_t       (*FHandler)(void);
    int32_t         system[2];
} __attribute__((aligned(4)));
typedef struct EvCB EvCB;

/**
 * 3. struct EXEC (LIBREF46 Página 1-5)
 * Bloco de execução e parâmetros de carregamento de executáveis PS-X EXE.
 */
struct EXEC {
    uint32_t pc0;
    uint32_t gp0;
    uint32_t t_addr;
    uint32_t t_size;
    uint32_t d_addr;
    uint32_t d_size;
    uint32_t b_addr;
    uint32_t b_size;
    uint32_t s_addr;
    uint32_t s_size;
    uint32_t sp;
    uint32_t fp;
    uint32_t gp;
    uint32_t ret;
    uint32_t base;
} __attribute__((aligned(4)));
typedef struct EXEC EXEC;

/**
 * 4. struct TCB (LIBREF46 Página 1-6)
 * Bloco de controle de tarefa/thread (Thread Control Block).
 * reg[0..31]: $zero..$ra (32 registradores MIPS).
 * reg[32]: HI, reg[33]: LO, reg[34]: SR (Status), reg[35]: EPC.
 */
struct TCB {
    int32_t  status;
    int32_t  mode;
    uint32_t reg[36];
    int32_t  system[6];
} __attribute__((aligned(4)));
typedef struct TCB TCB;

/**
 * 5. struct TCBH (LIBREF46 Página 1-7)
 * Cabeçalho de gerenciamento de lista de tarefas (Thread Control Block Header).
 */
struct TCBH {
    struct TCB *entry;
    int32_t     flag;
} __attribute__((aligned(4)));
typedef struct TCBH TCBH;

/**
 * 6. struct ToT (LIBREF46 Página 1-8)
 * Tabela de tarefas e interrupções mapeada na base física 0x00000100.
 */
struct ToT {
    uint32_t *head;
    int32_t   size;
} __attribute__((aligned(4)));
typedef struct ToT ToT;

#if defined(_WIN32) && !defined(__mips__)
/* No Windows host, EnterCriticalSection e ExitCriticalSection colidem com a Win32 API (kernel32.dll).
   Redirecionamos os identificadores para Ps1_EnterCriticalSection / Ps1_ExitCriticalSection. */
#ifdef OpenEvent
#undef OpenEvent
#endif
#define EnterCriticalSection Ps1_EnterCriticalSection
#define ExitCriticalSection  Ps1_ExitCriticalSection
#endif

/* ========================================================================== */
/* PROTÓTIPOS DAS FUNÇÕES DO KERNEL (LIBREF46 PÁGINAS 1-9 A 1-82)             */
/* ========================================================================== */

/* --- Inicialização Global --- */
void Ps1Kernel_Init(void);

/* --- A. Barramento Canónico de Eventos --- */
uint32_t OpenEvent(uint32_t desc, int32_t spec, int32_t mode, int32_t (*func)(void));
int32_t  CloseEvent(uint32_t event);
int32_t  EnableEvent(uint32_t event);
int32_t  DisableEvent(uint32_t event);
int32_t  DeliverEvent(uint32_t desc, int32_t spec);
int32_t  UnDeliverEvent(uint32_t desc, int32_t spec);
int32_t  TestEvent(uint32_t event);
int32_t  WaitEvent(uint32_t event);

/* --- B. Seções Críticas e Exceções --- */
int32_t  EnterCriticalSection(void);
void     ExitCriticalSection(void);
int32_t  SwEnterCriticalSection(void);
void     SwExitCriticalSection(void);

/* --- C. Threading e Controle de TCB --- */
uint32_t OpenTh(void (*func)(void), uint32_t sp, uint32_t gp);
int32_t  ChangeTh(uint32_t thread_id);
int32_t  CloseTh(uint32_t thread_id);

/* --- D. Root Counters de Silício (Timers 0, 1 e 2) --- */
int32_t  SetRCnt(int32_t spec, uint16_t target, int32_t mode);
uint16_t GetRCnt(int32_t spec);
int32_t  StartRCnt(int32_t spec);
int32_t  StopRCnt(int32_t spec);
int32_t  ResetRCnt(int32_t spec);

/* --- E. I-Cache Flush Seguro --- */
void     FlushCache(void);

/* --- E2. Em assembly (sdk/src/ps1_kernel_context.s), P19 ---
 * SafeFlushCache: espera o bit 24 (ocupado) do CHCR dos canais 0, 1 e 2 (MDEC in, MDEC out, GPU), com limite de
 * voltas, e chama o FlushCache da BIOS (A0:44). Devolve 0, ou -1 se um canal não parou (aí não faz o flush).
 * ContextSwitch: salva s0-s7, gp, sp, fp, ra e HI/LO em salvar[] e restaura de restaurar[] (NULL pula cada lado).
 * Os vetores são o TCB.reg[36] (reg[16..23], [28..31], [32] = HI, [33] = LO), não o TCB inteiro.
 * O HI/LO das interrupções é guardado pelo handler de exceção da BIOS (o caminho atual, pelo HookEntryInt); o
 * crt0_baremetal.s (sem BIOS) precisaria de um handler próprio que salve o HI/LO antes de ser usado. */
int32_t  Ps1Kernel_SafeFlushCache(void);
void     Ps1Kernel_ContextSwitch(uint32_t *salvar, const uint32_t *restaurar);

/* --- F. Defesa dos 64 KB da BIOS --- */
bool     Kernel_ValidateAddressSafety(uint32_t addr, uint32_t size);

/* --- Telemetria e Inspeção de Baixo Nível para Host Desktop --- */
int32_t      Ps1Kernel_GetEventCount(void);
const EvCB*  Ps1Kernel_GetEventSlot(uint32_t index);
int32_t      Ps1Kernel_GetActiveThreadId(void);
const TCB*   Ps1Kernel_GetThreadSlot(uint32_t index);
uint32_t     Ps1Kernel_GetCriticalNesting(void);
void         Ps1Kernel_TickTimersForHost(uint32_t delta_ticks);
uint32_t     Ps1Kernel_GetMemoryAccessViolations(void);

#ifdef __cplusplus
}
#endif

#endif /* PS1_KERNEL_H */
