/*
 * C3 (27/10): a tela de erro do console (ver crash.h).
 *
 * Como funciona:
 * - o vetor de exceção da CPU (0x80000080) tem, depois do boot, o salto da BIOS para o tratador dela (4 instruções:
 *   lui k0 / ori ou addiu k0 / jr k0 / nop). Crash_Install copia essas 4 instruções para a RAM (g_CrashBios) e põe no
 *   vetor um salto para CrashEntry;
 * - CrashEntry lê o CAUSE: interrupção (0) e chamada ao sistema (8) voltam para a cópia do salto da BIOS (o VSync, o
 *   CD, a SPU, o cartão e as seções críticas seguem iguais); qualquer outro código é erro: guarda o EPC, o CAUSE, o
 *   BADVADDR, o RA e o SP, troca a pilha por uma própria (a do jogo pode ser a causa) e sai da exceção (rfe) para
 *   Crash_Depois, que chama Crash_Show (dentro da exceção, o printf da BIOS travava: medido no gate "erro");
 * - Crash_Show desliga as interrupções, para o DMA da GPU e desenha direto pela porta GP0 (sem DMA, sem a lista de
 *   ordem), com uma fonte 5x7 própria. Os comandos da GPU são os do SDK (psxgpu.h: TILE, a área e a origem do desenho;
 *   psxgpu_common.c: os comandos da GP1).
 * Usa só os registradores do kernel (k0, k1) antes de decidir, como manda a convenção do MIPS.
 */
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <psxapi.h>
#include <psxgpu.h>
#include <hwregs_c.h>
#include "crash.h"
#if defined(__has_include)
#if __has_include("versao.h")
#include "versao.h"
#endif
#endif
#ifndef JOGO_VERSAO
#define JOGO_VERSAO ""
#endif

/* as 4 instruções da BIOS no vetor, copiadas para cá (o desvio volta por elas); alinhadas como código */
uint32_t g_CrashBios[4] __attribute__((aligned(16)));
/* o que o desvio guarda do erro: EPC, CAUSE, BADVADDR, RA e SP (nesta ordem); depois (F30, 10/11) v0, v1, a0 a a3,
 * s0, s1 e gp, gravados na entrada da exceção, antes de qualquer código do jogo mexer neles */
uint32_t g_CrashRegs[14] __attribute__((aligned(4)));
#define g_CrashSp g_CrashRegs[4]
#define CRASH_GPR 5 /* o índice do v0; a ordem: v0, v1, a0, a1, a2, a3, s0, s1, gp */
uint8_t g_CrashStack[2048] __attribute__((aligned(8)));

void Crash_Depois(void);

__asm__(
    ".section .text.CrashEntry, \"ax\", @progbits\n"
    ".set push\n"
    ".set noreorder\n"
    ".set noat\n"
    ".global CrashEntry\n"
    ".type CrashEntry, @function\n"
    "CrashEntry:\n"
    "    mfc0  $k0, $13\n"            /* CAUSE */
    "    nop\n"                        /* o atraso do mfc0 */
    "    andi  $k0, $k0, 0x7c\n"       /* ExcCode << 2 */
    "    beqz  $k0, 1f\n"              /* 0: interrupção */
    "    addiu $k0, $k0, -0x20\n"      /* (no atraso) 8 << 2: chamada ao sistema */
    "    beqz  $k0, 1f\n"
    "    nop\n"
    /* guarda os registradores (endereços absolutos: o gp do jogo pode estar estragado), troca a pilha e sai da exceção
     * (o rfe no atraso do jr, o jeito do MIPS) direto para Crash_Depois: a tela é desenhada fora do modo de exceção,
     * onde as chamadas à BIOS (o printf) funcionam */
    "    lui   $k1, %hi(g_CrashRegs)\n"
    "    addiu $k1, $k1, %lo(g_CrashRegs)\n"
    "    sw    $ra, 12($k1)\n"
    "    sw    $sp, 16($k1)\n"
    "    sw    $v0, 20($k1)\n"
    "    sw    $v1, 24($k1)\n"
    "    sw    $a0, 28($k1)\n"
    "    sw    $a1, 32($k1)\n"
    "    sw    $a2, 36($k1)\n"
    "    sw    $a3, 40($k1)\n"
    "    sw    $s0, 44($k1)\n"
    "    sw    $s1, 48($k1)\n"
    "    sw    $gp, 52($k1)\n"
    "    mfc0  $k0, $14\n"             /* EPC */
    "    nop\n"
    "    sw    $k0, 0($k1)\n"
    "    mfc0  $k0, $13\n"             /* CAUSE */
    "    nop\n"
    "    sw    $k0, 4($k1)\n"
    "    mfc0  $k0, $8\n"              /* BADVADDR */
    "    nop\n"
    "    sw    $k0, 8($k1)\n"
    "    lui   $sp, %hi(g_CrashStack + 2048 - 32)\n"
    "    addiu $sp, $sp, %lo(g_CrashStack + 2048 - 32)\n"
    "    lui   $k0, %hi(Crash_Depois)\n"
    "    addiu $k0, $k0, %lo(Crash_Depois)\n"
    "    jr    $k0\n"
    "    rfe\n"
    "1:\n"
    "    lui   $k0, %hi(g_CrashBios)\n"
    "    addiu $k0, $k0, %lo(g_CrashBios)\n"
    "    jr    $k0\n"
    "    nop\n"
    ".set pop\n"
    ".text\n");

extern void CrashEntry(void);

/* as instruções MIPS do salto (o formato I: opcode, rs, rt, imediato; o jr: SPECIAL com a função 8) */
#define OP_LUI_K0      0x3c1a0000u  /* lui  k0, imm */
#define OP_ORI_K0K0    0x375a0000u  /* ori  k0, k0, imm */
#define OP_ADDIU_K0K0  0x275a0000u  /* addiu k0, k0, imm */
#define OP_JR_K0       0x03400008u  /* jr   k0 */

static int bios_jump(const volatile uint32_t *v) {
    return (v[0] & 0xffff0000u) == OP_LUI_K0 &&
           ((v[1] & 0xffff0000u) == OP_ORI_K0K0 || (v[1] & 0xffff0000u) == OP_ADDIU_K0K0) &&
           v[2] == OP_JR_K0 && v[3] == 0;
}

int Crash_Install(void) {
    /* o vetor pelo endereço de sempre (KSEG0): o R3000A não tem cache de dados (a escrita vai direto à RAM) e o
     * FlushCache abaixo limpa o de instruções; pelo espelho sem cache (KSEG1), o recompilador do DuckStation seguia
     * com o salto velho da BIOS (medido no gate "erro": com o interpretador, a tela aparecia) */
    volatile uint32_t *vec = (volatile uint32_t *)0x80000080;
    uint32_t alvo = (uint32_t)&CrashEntry;
    if ((vec[0] & 0xffff0000u) == OP_LUI_K0 && (vec[0] & 0xffffu) == (alvo >> 16) &&
        vec[1] == (OP_ORI_K0K0 | (alvo & 0xffffu)))
        return 1; /* já instalado */
    if (!bios_jump(vec)) return 0;
    EnterCriticalSection();
    for (int i = 0; i < 4; i++) g_CrashBios[i] = vec[i];
    vec[0] = OP_LUI_K0 | (alvo >> 16);
    vec[1] = OP_ORI_K0K0 | (alvo & 0xffffu);
    vec[2] = OP_JR_K0;
    vec[3] = 0;
    FlushCache(); /* o cache de instruções não pode ter o vetor velho nem a cópia */
    ExitCriticalSection();
    return 1;
}

/* ---- o desenho direto pela GP0 ---- */

static void gp0_prim(const void *prim) {
    const uint32_t *w = (const uint32_t *)prim;
    uint32_t n = getlen(prim);
    while (!(GPU_GP1 & (1 << 26))) /* a GPU pronta para um comando novo */
        __asm__ volatile("");
    for (uint32_t i = 1; i <= n; i++) GPU_GP0 = w[i];
}

static void tile(int x, int y, int w, int h, int r, int g, int b) {
    TILE t;
    setTile(&t);
    setRGB0(&t, r, g, b);
    setXY0(&t, x, y);
    setWH(&t, w, h);
    gp0_prim(&t);
}

/* a fonte 5x7 (cada linha: 5 bits, o da esquerda no bit 4) */
static const uint8_t *glifo(char c) {
    static const uint8_t g[][7] = {
        {0, 0, 0, 0, 0, 0, 0},                          /* espaço */
        {0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E},     /* 0 */
        {0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E},
        {0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F},
        {0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E},
        {0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02},
        {0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E},
        {0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E},
        {0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08},
        {0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E},
        {0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C},     /* 9 */
        {0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11},     /* A */
        {0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E},
        {0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E},
        {0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C},
        {0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F},
        {0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10},
        {0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F},
        {0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11},
        {0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E},
        {0x07, 0x02, 0x02, 0x02, 0x02, 0x12, 0x0C},
        {0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11},
        {0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F},
        {0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11},
        {0x11, 0x11, 0x19, 0x15, 0x13, 0x11, 0x11},
        {0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E},
        {0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10},
        {0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D},
        {0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11},
        {0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E},
        {0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04},
        {0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E},
        {0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04},
        {0x11, 0x11, 0x11, 0x15, 0x15, 0x15, 0x0A},
        {0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11},
        {0x11, 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04},
        {0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F},     /* Z */
        {0x00, 0x0C, 0x0C, 0x00, 0x0C, 0x0C, 0x00},     /* : */
        {0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C},     /* . */
        {0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00},     /* - */
        {0x02, 0x04, 0x08, 0x08, 0x08, 0x04, 0x02},     /* ( */
        {0x08, 0x04, 0x02, 0x02, 0x02, 0x04, 0x08},     /* ) */
        {0x01, 0x01, 0x02, 0x04, 0x08, 0x10, 0x10},     /* / */
        {0x0E, 0x11, 0x01, 0x02, 0x04, 0x00, 0x04},     /* ? */
    };
    if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
    if (c >= '0' && c <= '9') return g[1 + (c - '0')];
    if (c >= 'A' && c <= 'Z') return g[11 + (c - 'A')];
    switch (c) {
    case ':': return g[37];
    case '.': return g[38];
    case '-': return g[39];
    case '(': return g[40];
    case ')': return g[41];
    case '/': return g[42];
    case ' ': return g[0];
    default: return g[43];
    }
}

#define CRASH_ESCALA 2
#define CRASH_COL    (6 * CRASH_ESCALA)
#define CRASH_LIN    (10 * CRASH_ESCALA)
/* as cores (r, g, b): o fundo vermelho escuro e o texto claro */
#define FUNDO_R 96
#define FUNDO_G 0
#define FUNDO_B 0

static void texto_esc(int x, int y, const char *s, int esc) {
    for (; *s; s++, x += 6 * esc) {
        const uint8_t *g = glifo(*s);
        for (int ly = 0; ly < 7; ly++)
            for (int lx = 0; lx < 5; lx++)
                if (g[ly] & (0x10 >> lx))
                    tile(x + lx * esc, y + ly * esc, esc, esc, 248, 240, 220);
    }
}

static void texto(int x, int y, const char *s) { texto_esc(x, y, s, CRASH_ESCALA); }

static void hex8(char *out, uint32_t v) {
    static const char d[] = "0123456789ABCDEF";
    for (int i = 0; i < 8; i++) out[i] = d[(v >> (28 - 4 * i)) & 15];
    out[8] = 0;
}

static const char *causa_nome(uint32_t code) {
    switch (code) {
    case 4: return "ENDERECO RUIM (LER)";
    case 5: return "ENDERECO RUIM (GRAVAR)";
    case 6: return "BARRAMENTO (CODIGO)";
    case 7: return "BARRAMENTO (DADOS)";
    case 9: return "BREAK (DIVISAO POR ZERO?)";
    case 10: return "INSTRUCAO INVALIDA";
    case 11: return "COPROCESSADOR";
    case 12: return "ESTOURO DE CONTA";
    default: return "OUTRA";
    }
}

/* depois do desvio (fora da exceção, na pilha própria): os registradores guardados vão para a tela */
void Crash_Depois(void) {
    IRQ_MASK = 0; /* antes de tudo: nenhuma interrupção do jogo daqui em diante */
    Crash_Show(g_CrashRegs[0], g_CrashRegs[1], g_CrashRegs[2], g_CrashRegs[3]);
}

static const char *s_afirma; /* DB3: a asserção que falhou (arquivo:linha condição), mostrada na tela */

/* DB7: o anel dos últimos acontecimentos */
#define CRASH_EVENTOS 6
static char s_eventos[CRASH_EVENTOS][32];
static uint32_t s_ev_n;

void Crash_Registrar(const char *evento, int valor) {
    snprintf(s_eventos[s_ev_n % CRASH_EVENTOS], sizeof s_eventos[0], "%.23s %d", evento ? evento : "?", valor);
    s_ev_n++;
}

void Crash_Afirma(const char *onde) {
    s_afirma = onde;
    printf("PS1ENGINE:AFIRMA FAIL %s\n", onde);
    Crash_Show(0, 9u << 2, 0, (uint32_t)__builtin_return_address(0)); /* causa 9: BREAK */
    for (;;) {}
}

void Crash_Show(uint32_t epc, uint32_t cause, uint32_t badvaddr, uint32_t ra) {
    uint32_t code = (cause >> 2) & 31;
    IRQ_MASK = 0;                   /* nenhuma interrupção daqui em diante */
    GPU_GP1 = 0x04000000;           /* sem DMA para a GPU (psxgpu_common.c) */
    GPU_GP1 = 0x01000000;           /* esvazia a fila de comandos */
    GPU_GP1 = 0x05000000;           /* mostra a VRAM a partir de (0, 0) */
    GPU_GP1 = 0x03000000;           /* a tela ligada */
    printf("PS1ENGINE:CRASH causa=%u epc=%08x badvaddr=%08x ra=%08x sp=%08x versao=%s\n", (unsigned)code, (unsigned)epc,
           (unsigned)badvaddr, (unsigned)ra, (unsigned)g_CrashSp, JOGO_VERSAO);
    printf("PS1ENGINE:CRASHREGS v0=%08x v1=%08x a0=%08x a1=%08x a2=%08x a3=%08x s0=%08x s1=%08x gp=%08x\n",
           (unsigned)g_CrashRegs[5], (unsigned)g_CrashRegs[6], (unsigned)g_CrashRegs[7], (unsigned)g_CrashRegs[8],
           (unsigned)g_CrashRegs[9], (unsigned)g_CrashRegs[10], (unsigned)g_CrashRegs[11], (unsigned)g_CrashRegs[12],
           (unsigned)g_CrashRegs[13]);
    DR_AREA a;
    setDrawAreaXY(&a, 0, 0, 1023, 511);
    gp0_prim(&a);
    DR_OFFSET o;
    setDrawOffset(&o, 0, 0);
    gp0_prim(&o);
    tile(0, 0, 320, 240, FUNDO_R, FUNDO_G, FUNDO_B);
    char linha[48], h[9];
    int y = 14;
    texto(16, y, "ERRO NO JOGO"); y += CRASH_LIN + 6;
    snprintf(linha, sizeof linha, "CAUSA %u: %s", (unsigned)code, causa_nome(code));
    texto(16, y, linha); y += CRASH_LIN;
    hex8(h, epc);  snprintf(linha, sizeof linha, "PC  %s", h);  texto(16, y, linha); y += CRASH_LIN;
    hex8(h, badvaddr); snprintf(linha, sizeof linha, "END %s", h); texto(16, y, linha); y += CRASH_LIN;
    hex8(h, ra);   snprintf(linha, sizeof linha, "RA  %s", h);  texto(16, y, linha); y += CRASH_LIN;
    hex8(h, g_CrashSp); snprintf(linha, sizeof linha, "SP  %s", h); texto(16, y, linha); y += CRASH_LIN;
    {
        /* F30: os registradores de uso geral, na letra pequena (3 por linha) */
        static const char *const nome[9] = { "V0", "V1", "A0", "A1", "A2", "A3", "S0", "S1", "GP" };
        for (int l = 0; l < 3; l++) {
            char ra_[9], rb_[9], rc_[9];
            hex8(ra_, g_CrashRegs[CRASH_GPR + 3 * l]);
            hex8(rb_, g_CrashRegs[CRASH_GPR + 3 * l + 1]);
            hex8(rc_, g_CrashRegs[CRASH_GPR + 3 * l + 2]);
            snprintf(linha, sizeof linha, "%s %s  %s %s  %s %s", nome[3 * l], ra_, nome[3 * l + 1], rb_, nome[3 * l + 2], rc_);
            texto_esc(16, y, linha, 1);
            y += 10;
        }
        y += 4;
    }
    if (s_afirma) { texto_esc(16, y, s_afirma, 1); y += 10; } /* DB3: a asserção, na letra pequena */
    /* DB7: os últimos acontecimentos, do mais velho ao mais novo, na letra pequena (e no TTY) */
    for (uint32_t k = s_ev_n > CRASH_EVENTOS ? s_ev_n - CRASH_EVENTOS : 0u; k < s_ev_n; k++) {
        printf("PS1ENGINE:CRASHEV %s\n", s_eventos[k % CRASH_EVENTOS]);
        if (y > 240 - 3 * CRASH_LIN) continue; /* sem espaço na tela: só no TTY */
        texto_esc(16, y, s_eventos[k % CRASH_EVENTOS], 1);
        y += 9;
    }
    if (JOGO_VERSAO[0]) { texto(16, y, JOGO_VERSAO); y += CRASH_LIN; }
    texto(16, 240 - 2 * CRASH_LIN, "TIRE UMA FOTO DESTA TELA");
#ifdef PS1_SELFTEST_CRASH
    /* a prova: lê de volta da VRAM um pixel do fundo e um do "E" de "ERRO" (o canto de cima, à esquerda), pela porta
     * (o comando de cópia VRAM -> CPU do psxgpu_image.c, sem o DMA) */
    while (!(GPU_GP1 & (1 << 26))) __asm__ volatile("");
    GPU_GP0 = 0x01000000;
    GPU_GP0 = 0xc0000000;
    GPU_GP0 = (uint32_t)310 | ((uint32_t)120 << 16); /* longe de qualquer texto */
    GPU_GP0 = (uint32_t)2 | ((uint32_t)1 << 16);
    while (!(GPU_GP1 & (1 << 27))) __asm__ volatile("");
    uint32_t fundo = GPU_GP0 & 0xffff;
    while (!(GPU_GP1 & (1 << 26))) __asm__ volatile("");
    GPU_GP0 = 0x01000000;
    GPU_GP0 = 0xc0000000;
    GPU_GP0 = (uint32_t)16 | ((uint32_t)14 << 16);
    GPU_GP0 = (uint32_t)2 | ((uint32_t)1 << 16);
    while (!(GPU_GP1 & (1 << 27))) __asm__ volatile("");
    uint32_t letra = GPU_GP0 & 0xffff;
    printf("PS1ENGINE:CRASHSHOT fundo=%04x letra=%04x\n", (unsigned)fundo, (unsigned)letra);
#endif
    for (;;)
        __asm__ volatile("");
}
