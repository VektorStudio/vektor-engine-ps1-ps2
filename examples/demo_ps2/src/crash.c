#include "crash.h"
#ifndef JOGO_VERSAO
#define JOGO_VERSAO "" /* ED5: o Makefile passa o commit (git describe) */
#endif

#include <stdio.h>
#include <string.h>
#include <malloc.h>
#include <kernel.h>
#include <gs_gp.h>
#include <gs_privileged.h>
#include <gs_psm.h>
#include <gif_tags.h>
#include <ee_debug.h>
#include <timer.h>

extern const unsigned char g_CrashFonte[95][8];

static framebuffer_t s_tela;
static zbuffer_t s_z;
static int s_pronta;

/* as causas de erro que o tratador pega (o ExcCode do Cause): não a 0 (interrupção) nem a 8 (syscall, o kernel) */
static const int CAUSAS[] = { 1, 2, 3, 4, 5, 6, 7, 9, 10, 12, 13 };
#define N_CAUSAS ((int)(sizeof CAUSAS / sizeof CAUSAS[0]))

const char *Crash_Causa(int c)
{
    switch (c) {
    case 1: return "TLB MODIFICACAO (escrita em pagina so de leitura)";
    case 2: return "TLB LEITURA (endereco sem pagina)";
    case 3: return "TLB ESCRITA (endereco sem pagina)";
    case 4: return "ENDERECO NA LEITURA (desalinhado ou do kernel)";
    case 5: return "ENDERECO NA ESCRITA (desalinhado ou do kernel)";
    case 6: return "BARRAMENTO NA BUSCA DA INSTRUCAO";
    case 7: return "BARRAMENTO NO DADO";
    case 8: return "SYSCALL";
    case 9: return "BREAK";
    case 10: return "INSTRUCAO RESERVADA";
    case 11: return "COPROCESSADOR NAO HABILITADO";
    case 12: return "OVERFLOW NA CONTA";
    case 13: return "TRAP";
    default: return "OUTRA";
    }
}

/* ------------------------------------------------------------------ o desenho pelo FIFO do GIF (sem DMA) */

#define GIF_FIFO ((volatile u128 *)0x10006000)
#define GIF_CTRL (*(volatile u32 *)0x10003000)
#define GIF_STAT (*(volatile u32 *)0x10003020)
#define VIF1_FBRST (*(volatile u32 *)0x10003C10)
#define GS_DISPFB1 (*(volatile u64 *)0x12000070)
#define GS_DISPFB2 (*(volatile u64 *)0x12000090)

/* ------------------------------------------------------------------ a VU1 na hora do crash (DT-101) */

/* O que diz o VU User's Manual 6.0 (5.5 e 7.3) e o EE User's Manual 6.0 (6.2.1): os registradores da VU1 (VF, VI, as
 * flags, o R/I/Q/P e o TPC, em 0x43A0) aparecem na memória de dados da VU0, nos endereços 0x4000..0x43FF, que NÃO
 * estão no espaço do EE ("not mapped to main memory"). Quem lê é a VU0: em modo macro, o VILWR com o endereço dividido
 * por 16 (0x43A) e o CFC2 traz o valor para o EE. Só valem com a VU1 e o GIF parados; com a VU1 rodando, o Force Break
 * (FB1, o bit 8 do FBRST, o registrador de controle 28 da COP2) a para antes. O VPU-STAT (o 29): bit 8 VBS1 (rodando),
 * 9 VDS1 (parou pelo bit D), 10 VTS1 (pelo bit T), 11 VFS1 (pelo Force Break), 12 VGW1 (esperando o XGKICK). */
#define VPU_VBS1 0x100u
#define VPU_VFS1 0x800u

static const char *(*s_nome_vu1)(u32 tpc, u32 *desl);

void Crash_EntradasVu1(const char *(*nome)(u32 tpc, u32 *desl)) { s_nome_vu1 = nome; }

u32 Crash_VpuStat(void)
{
    u32 st;
    __asm__ __volatile__("cfc2 %0, $vi29" : "=r"(st));
    return st;
}

u32 Crash_LerTpcVu1(void) { return Crash_LerVu0(0x43Au); }

u32 Crash_LerVu0(u32 qword)
{
    u32 v, vi1, vi2;
    __asm__ __volatile__("cfc2 %1, $vi1\n\t"
                         "cfc2 %2, $vi2\n\t"
                         "ctc2 %3, $vi1\n\t"
                         "vnop\n\t"
                         "vilwr.x $vi2, ($vi1)\n\t"
                         "vnop\n\t"
                         "cfc2 %0, $vi2\n\t"
                         "ctc2 %1, $vi1\n\t"
                         "ctc2 %2, $vi2\n\t"
                         : "=&r"(v), "=&r"(vi1), "=&r"(vi2)
                         : "r"(qword));
    return v & 0xFFFFu;
}

int Crash_PararVu1(void)
{
    if (!(Crash_VpuStat() & VPU_VBS1)) return 0;
    __asm__ __volatile__("li $8, 0x100\n\tctc2 $8, $vi28\n\tsync.p" ::: "$8");
    for (int voltas = 0; voltas < 1000000; voltas++)
        if (!(Crash_VpuStat() & VPU_VBS1)) return 1;
    return -1;
}

static int s_preso; /* o FIFO do GIF não andou (o teste diz, em vez de travar) */
static u32 s_gif_stat;

static void Qword(u64 baixo, u64 alto)
{
    int voltas = 0;
    while (((GIF_STAT >> 24) & 0x1F) >= 16) /* o FIFO do GIF tem 16 qwords */
        if (++voltas > 2000000) {
            s_preso = 1;
            s_gif_stat = GIF_STAT;
            return;
        }
    /* o FIFO só aceita o qword inteiro de uma vez: lq + sq (o compilador poderia partir um u128 em 2 escritas de 64) */
    static u64 q[2] __attribute__((aligned(16)));
    q[0] = baixo;
    q[1] = alto;
    __asm__ __volatile__("lq $8, 0(%0)\n\tsq $8, 0(%1)" : : "r"(q), "r"(GIF_FIFO) : "$8", "memory");
}

static void AD(u64 valor, u64 reg) { Qword(valor, reg); }

static int s_cx, s_cy, s_w, s_h;

/* um SPRITE de (x0, y0) a (x1, y1) em pixels da tela (PACKED: XYZ2 duas vezes; a PRIM e a cor já estão no GS) */
static void Retangulo(int x0, int y0, int x1, int y1)
{
    Qword(GIF_SET_TAG(2, 1, 0, 0, GIF_FLG_PACKED, 1), GIF_REG_XYZ2);
    Qword(((u64)((2048 - s_w / 2 + x0) << 4)) | ((u64)((2048 - s_h / 2 + y0) << 4) << 32), 0);
    Qword(((u64)((2048 - s_w / 2 + x1) << 4)) | ((u64)((2048 - s_h / 2 + y1) << 4) << 32), 0);
}

static void Cor(int r, int g, int b)
{
    Qword(GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1), GIF_REG_AD);
    AD(GS_SET_RGBAQ(r, g, b, 0x80, 0x3F800000), GS_REG_RGBAQ);
}

/* uma linha de texto na coluna/linha do cursor (cada letra 8x8, as corridas de pixels acesos viram um retângulo só) */
static void Texto(const char *s)
{
    for (int i = 0; s[i] && s_cx < s_w / 8; i++, s_cx++) {
        int c = (unsigned char)s[i];
        if (c < 32 || c > 126) c = '?';
        const unsigned char *l = g_CrashFonte[c - 32];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8;) {
                if (!(l[y] & (0x80 >> x))) {
                    x++;
                    continue;
                }
                int x0 = x;
                while (x < 8 && (l[y] & (0x80 >> x))) x++;
                Retangulo(s_cx * 8 + x0, s_cy * 10 + y, s_cx * 8 + x, s_cy * 10 + y + 1);
            }
    }
}

static void Linha(const char *s)
{
    s_cx = 1;
    Texto(s);
    s_cy++;
}

/* para o que estiver mandando dados ao GS e prepara o contexto 1 para a tela (teste = 1: a tela não é trocada e o ZBUF
 * volta no fim; o jogo continua) */
static void Preparar(int teste)
{
    if (!teste) {
        /* os 10 canais de DMA: STR = 0 */
        static const u32 chcr[10] = { 0x10008000, 0x10009000, 0x1000A000, 0x1000B000, 0x1000B400, 0x1000C000, 0x1000C400, 0x1000C800, 0x1000D000, 0x1000D400 };
        for (int k = 0; k < 10; k++) *(volatile u32 *)chcr[k] &= ~0x100u;
        VIF1_FBRST = 1;
        /* a VU1: o RS1 (bit 9) do FBRST, o registrador de controle 28 da COP2 */
        __asm__ __volatile__("li $8, 0x200\n\tctc2 $8, $vi28\n\tsync.p" ::: "$8");
        GIF_CTRL = 1;
    }
    s_w = (int)s_tela.width;
    s_h = (int)s_tela.height;
    Qword(GIF_SET_TAG(7, 1, 0, 0, GIF_FLG_PACKED, 1), GIF_REG_AD);
    AD(GS_SET_FRAME(s_tela.address >> 11, s_tela.width >> 6, s_tela.psm, 0), GS_REG_FRAME_1);
    AD(GS_SET_ZBUF(s_z.address >> 11, s_z.zsm, 1), GS_REG_ZBUF_1);
    AD(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1); /* o Z sempre passa (e não grava) */
    AD(GS_SET_SCISSOR(0, s_w - 1, 0, s_h - 1), GS_REG_SCISSOR_1);
    AD(GS_SET_XYOFFSET((2048 - s_w / 2) << 4, (2048 - s_h / 2) << 4), GS_REG_XYOFFSET_1);
    AD(GS_SET_PRMODECONT(1), GS_REG_PRMODECONT);
    AD(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    if (!teste) {
        /* a TV mostra a tela que vai ser desenhada (o resto do modo de vídeo fica como está) */
        u64 d = GS_SET_DISPFB(s_tela.address >> 11, s_tela.width >> 6, s_tela.psm, 0, 0);
        GS_DISPFB1 = d;
        GS_DISPFB2 = d;
    }
}

static void Hex32(char *o, u32 v)
{
    for (int i = 7; i >= 0; i--, v >>= 4) o[i] = "0123456789ABCDEF"[v & 15];
    o[8] = 0;
}

typedef struct {
    u32 r[32][4];
    u32 status, cause, epc, errorepc, badvaddr;
    const char *motivo;
    u32 vpu_antes, vpu_depois, tpc; /* o VPU-STAT na hora, depois do Force Break e o TPC da VU1 */
    int vu1;                        /* 0 = não lido; 1 = a VU1 estava parada; 2 = parada pelo Force Break; -1 = não parou */
} Quadro;

/* para o DMA, a VIF1, a VU1 (o Force Break, se estiver rodando) e o GIF, e lê o TPC (antes do reset da VU1) */
static void LerVu1(Quadro *q)
{
    static const u32 chcr[10] = { 0x10008000, 0x10009000, 0x1000A000, 0x1000B000, 0x1000B400, 0x1000C000, 0x1000C400, 0x1000C800, 0x1000D000, 0x1000D400 };
    for (int k = 0; k < 10; k++) *(volatile u32 *)chcr[k] &= ~0x100u;
    VIF1_FBRST = 1;
    q->vpu_antes = Crash_VpuStat();
    int f = Crash_PararVu1();
    GIF_CTRL = 1; /* o GIF parado (o manual pede a VU1 e o GIF parados para ler) */
    q->vpu_depois = Crash_VpuStat();
    q->vu1 = f < 0 ? -1 : (f ? 2 : 1);
    q->tpc = f < 0 ? 0 : Crash_LerTpcVu1();
}

static void Desenhar(const Quadro *q, int teste)
{
    Preparar(teste);
    Cor(40, 0, 0);
    Retangulo(0, 0, s_w, s_h);
    Cor(255, 255, 255);
    s_cy = 1;
    char l[96], a[9], b[9], c[9];
    Linha("VEKTOR ENGINE - O JOGO PAROU (TELA DE CRASH)");
    if (JOGO_VERSAO[0]) Linha(JOGO_VERSAO); /* ED5 (21/11): a versão do código que travou */
    s_cy++;
    int cod = (int)((q->cause >> 2) & 0x1F);
    if (q->motivo) snprintf(l, sizeof l, "PANICO DO JOGO: %.60s", q->motivo);
    else snprintf(l, sizeof l, "CAUSA %d: %s%s", cod, Crash_Causa(cod), (q->cause & 0x80000000u) ? " (no slot do desvio)" : "");
    Linha(l);
    Hex32(a, q->epc);
    Hex32(b, q->errorepc);
    Hex32(c, q->r[31][0]);
    snprintf(l, sizeof l, "EPC %s  ERROREPC %s  RA %s", a, b, c);
    Linha(l);
    Hex32(a, q->badvaddr);
    snprintf(l, sizeof l, "BADVADDR %s  %s", a, (q->badvaddr & 15) ? "DESALINHADO A 16 BYTES" : "alinhado a 16");
    Linha(l);
    Hex32(a, q->status);
    Hex32(b, q->cause);
    snprintf(l, sizeof l, "STATUS %s  CAUSE %s", a, b);
    Linha(l);
    Hex32(a, *(volatile u32 *)0x10009030);
    Hex32(b, *(volatile u32 *)0x1000A030);
    snprintf(l, sizeof l, "D1_TADR %s  D2_TADR %s  (VIF1 e GIF)", a, b);
    Linha(l);
    if (q->vu1) {
        /* a VU1 (DT-101): o TPC em instruções de 64 bits, a entrada do microprograma e o VPU-STAT da hora */
        u32 desl = 0;
        const char *nome = q->vu1 > 0 && s_nome_vu1 ? s_nome_vu1(q->tpc, &desl) : 0;
        Hex32(a, q->vpu_antes);
        if (q->vu1 < 0) snprintf(l, sizeof l, "VU1 NAO PAROU (VPU-STAT %s): sem o TPC", a);
        else if (nome) snprintf(l, sizeof l, "VU1 TPC %04X (%s+%u) %s VPU-STAT %s", (unsigned)q->tpc, nome, (unsigned)desl, q->vu1 == 2 ? "RODANDO" : "PARADA", a);
        else snprintf(l, sizeof l, "VU1 TPC %04X %s VPU-STAT %s%s", (unsigned)q->tpc, q->vu1 == 2 ? "RODANDO" : "PARADA", a,
                      (q->vpu_antes & 0x1000u) ? " (esperando o XGKICK)" : "");
        Linha(l);
    }
    s_cy++;
    static const char *const nomes[32] = { "zr", "at", "v0", "v1", "a0", "a1", "a2", "a3", "t0", "t1", "t2", "t3", "t4", "t5", "t6", "t7",
                                           "s0", "s1", "s2", "s3", "s4", "s5", "s6", "s7", "t8", "t9", "k0", "k1", "gp", "sp", "fp", "ra" };
    for (int i = 0; i < 16; i++) {
        char e[2][40];
        for (int k = 0; k < 2; k++) {
            const u32 *r = q->r[i + 16 * k];
            char p[4][9];
            for (int w = 0; w < 4; w++) Hex32(p[w], r[3 - w]);
            snprintf(e[k], sizeof e[k], "%s %s%s%s%s", nomes[i + 16 * k], p[0], p[1], p[2], p[3]);
        }
        snprintf(l, sizeof l, "%s  %s", e[0], e[1]);
        Linha(l);
    }
    s_cy++;
    Linha("Os registradores tem 128 bits (o de cima a esquerda). Desligue o console.");
    if (teste) {
        /* o jogo continua: o ZBUF volta (o resto o quadro seguinte refaz) e um FINISH avisa que acabou */
        Qword(GIF_SET_TAG(2, 1, 0, 0, GIF_FLG_PACKED, 1), GIF_REG_AD);
        AD(GS_SET_ZBUF(s_z.address >> 11, s_z.zsm, s_z.mask), GS_REG_ZBUF_1);
        AD(1, GS_REG_FINISH);
    }
}

/* o tratador de nível 1 da libeedebug (no contexto da exceção: sem kernel e sem DMA) */
static int Tratador(struct st_EE_RegFrame *f)
{
    static Quadro q;
    memcpy(q.r, f, sizeof q.r);
    q.status = f->status;
    q.cause = f->cause;
    q.epc = f->epc;
    q.errorepc = f->errorepc;
    q.badvaddr = f->badvaddr;
    q.motivo = 0;
    LerVu1(&q);
    if (s_pronta) Desenhar(&q, 0);
    for (;;)
        ;
    return 0;
}

int Crash_Iniciar(const framebuffer_t *tela, const zbuffer_t *z)
{
    s_tela = *tela;
    s_z = *z;
    s_pronta = 1;
#ifdef PS2_DEPURAR
    return 0; /* o ps2gdb tem os tratadores dele */
#else
    ee_dbg_install(1);
    int n = 0;
    for (int k = 0; k < N_CAUSAS; k++) {
        ee_dbg_set_level1_handler(CAUSAS[k], Tratador);
        n += ee_dbg_get_level1_handler(CAUSAS[k]) == Tratador;
    }
    return n;
#endif
}

/* EF4 (21/11/2026): um aviso no meio da tela que não para o jogo (a tampa aberta, o erro de leitura): a faixa preta
 * com as duas linhas na tela de crash, mostrada na TV; o quadro seguinte do jogo desenha por cima */
void Crash_Aviso(const char *linha1, const char *linha2)
{
    if (!s_pronta) return;
    Preparar(1);
    Cor(0, 0, 0);
    Retangulo(0, s_h / 2 - 30, s_w, s_h / 2 + 30);
    Cor(255, 255, 255);
    s_cy = (s_h / 2 - 20) / 10;
    if (linha1) Linha(linha1);
    if (linha2) Linha(linha2);
    u64 d = GS_SET_DISPFB(s_tela.address >> 11, s_tela.width >> 6, s_tela.psm, 0, 0);
    GS_DISPFB1 = d;
    GS_DISPFB2 = d;
}

void Crash_Panico(const char *motivo)
{
    static Quadro q;
    memset(&q, 0, sizeof q);
    q.r[31][0] = (u32)__builtin_return_address(0);
    q.motivo = motivo ? motivo : "(sem motivo)";
    DI();
    LerVu1(&q);
    if (s_pronta) Desenhar(&q, 0);
    for (;;)
        ;
}

int Crash_Teste(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    int instaladas = 0;
#ifndef PS2_DEPURAR
    for (int k = 0; k < N_CAUSAS; k++) instaladas += ee_dbg_get_level1_handler(CAUSAS[k]) == Tratador;
    int syscall_livre = ee_dbg_get_level1_handler(8) != Tratador;
#else
    int syscall_livre = 1;
#endif
    /* uma exceção de mentira: leitura desalinhada em 0x00123457 */
    static Quadro q;
    memset(&q, 0, sizeof q);
    q.cause = 4u << 2;
    q.epc = 0x00100abcu;
    q.badvaddr = 0x00123457u;
    for (int i = 0; i < 32; i++) q.r[i][0] = 0x11111111u * (u32)(i & 15);
    q.vu1 = 1;
    q.tpc = 0x0123u;
    framebuffer_t antes = s_tela;
    zbuffer_t zantes = s_z;
    s_tela = *tela;
    s_z = *z;
    *(volatile u64 *)0x12001000 = 2; /* limpa o FINISH antigo */
    s_preso = 0;
    Desenhar(&q, 1);
    int voltas = 0, finish = 1;
    while (!(*(volatile u64 *)0x12001000 & 2))
        if (++voltas > 20000000) {
            finish = 0;
            break;
        }
    *(volatile u64 *)0x12001000 = 2;
    u32 stat_fim = GIF_STAT;
    s_tela = antes;
    s_z = zantes;
    /* as 3 primeiras linhas de texto (a cada 10 pixels a partir de 10): letras brancas sobre o vermelho escuro */
    int w = (int)tela->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 40 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    ler(tela, lido, 0, 10, w, 40);
    int brancos = 0, fundo = 0;
    for (int i = 0; i < w * 40; i++) {
        u32 v = lido[i] & 0xFFFFFF;
        if ((v & 0xFF) > 200 && ((v >> 8) & 0xFF) > 200 && ((v >> 16) & 0xFF) > 200) brancos++;
        else if ((v & 0xFF) > 25 && (v & 0xFF) < 60 && ((v >> 8) & 0xFF) < 15) fundo++;
    }
    free(lido);
    snprintf(msg, (size_t)max, "tratador em %d de %d causas de erro (a syscall %s); a tela de uma leitura desalinhada lida de volta: %d pixels de letra e %d de fundo%s%s",
             instaladas, N_CAUSAS, syscall_livre ? "livre" : "PEGA", brancos, fundo, s_preso ? "; o FIFO do GIF NAO ANDOU" : "", finish ? "" : "; sem o FINISH do GS");
    if (s_preso || !finish) {
        int n = (int)strlen(msg);
        snprintf(msg + n, (size_t)(max - n), " (GIF_STAT %08X no preso, %08X no fim)", (unsigned)s_gif_stat, (unsigned)stat_fim);
    }
#ifdef PS2_DEPURAR
    return syscall_livre && brancos > 500 && fundo > 5000 && !s_preso && finish;
#else
    return instaladas == N_CAUSAS && syscall_livre && brancos > 500 && fundo > 5000 && !s_preso && finish;
#endif
}

/* ------------------------------------------------------------------ P39: as esperas de DMA do quadro com prazo */

/* os registradores de cada canal (EE User's Manual, cap. 5 DMAC): CHCR +0x00, MADR +0x10, QWC +0x20, TADR +0x30 */
static const u32 s_dma_base[5] = { 0x10008000u, 0x10009000u, 0x1000A000u, 0x1000B000u, 0x1000B400u };
static const char *const s_dma_nome[5] = { "VIF0", "VIF1", "GIF", "fromIPU", "toIPU" };
static u32 s_dma_pior_us;
#define DMA_TICKS_US 295u /* o contador do EE (294,912 MHz), como no quadro.c */

int Esperar_DmaEm(volatile const u32 *chcr, u32 limite_us)
{
    if (!(*chcr & 0x100)) return 0;
    u32 t0 = cpu_ticks(), limite = limite_us * DMA_TICKS_US, dt = 0;
    while (*chcr & 0x100) {
        dt = cpu_ticks() - t0;
        if (dt > limite) return -1;
    }
    u32 us = dt / DMA_TICKS_US;
    if (us > s_dma_pior_us) s_dma_pior_us = us;
    return 0;
}

static void DiagnosticoDma(int canal, const char *onde, char *t, int max)
{
    const volatile u32 *r = (const volatile u32 *)s_dma_base[canal];
    snprintf(t, (size_t)max, "DMA %s preso em %s: CHCR %08X MADR %08X QWC %08X TADR %08X", s_dma_nome[canal], onde ? onde : "?",
             (unsigned)r[0], (unsigned)r[4], (unsigned)r[8], (unsigned)r[12]);
}

void Esperar_Dma(int canal, const char *onde)
{
    if (canal < 0 || canal > 4) return;
    if (Esperar_DmaEm((volatile const u32 *)s_dma_base[canal], ESPERAR_DMA_LIMITE_US) == 0) return;
    static char motivo[160];
    DiagnosticoDma(canal, onde, motivo, sizeof motivo);
    Crash_Panico(motivo);
}

u32 Esperar_DmaPiorUs(int zerar)
{
    u32 p = s_dma_pior_us;
    if (zerar) s_dma_pior_us = 0;
    return p;
}

int Esperar_DmaTeste(char *msg, int max)
{
    /* um CHCR de mentira na RAM: com o bit 8 (STR) ligado ele "não para", e a espera tem de desistir no prazo; sem o
     * bit, volta na hora. O diagnóstico do canal de verdade (VIF1, parado agora) tem de sair com os 4 registradores. */
    static volatile u32 falso;
    falso = 0x100;
    u32 t0 = cpu_ticks();
    int preso = Esperar_DmaEm(&falso, 2000);
    u32 us = (cpu_ticks() - t0) / DMA_TICKS_US;
    falso = 0;
    int livre = Esperar_DmaEm(&falso, 2000);
    char d[160];
    DiagnosticoDma(1, "teste", d, sizeof d);
    int ok = preso == -1 && us >= 2000 && us < 4000 && livre == 0 && strstr(d, "CHCR") && strstr(d, "TADR");
    snprintf(msg, (size_t)max, "o canal preso desistiu em %u us (prazo 2000), o livre voltou (%d); o prazo do quadro %u us; %s", (unsigned)us,
             livre, (unsigned)ESPERAR_DMA_LIMITE_US, d);
    return ok;
}
