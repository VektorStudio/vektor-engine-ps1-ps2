/* Central PRDS: as medidas do hardware (ver central_medidas.h). */
#include <tamtypes.h>
#include <kernel.h>
#include <timer.h>
#include <stdio.h>
#include <stdlib.h>
#include <malloc.h>
#include <string.h>
#include <fcntl.h>
#include <unistd.h>
#include <dma.h>
#include <draw.h>
#include <gs_psm.h>
#include <libcdvd.h>
#include <iopheap.h>
#include <gs_privileged.h>

#include "central_medidas.h"

#define TICKS_S 294912000.0f /* o relógio do EE: 294,912 MHz */

extern char _end[];

/* as memórias das VU vistas pelo EE (o mapa do EE: VU0 dados em 0x11004000, 4 KB; VU1 dados em 0x1100C000, 16 KB) */
#define VU0_DADOS ((volatile u32 *)0x11004000)
#define VU0_DADOS_BYTES 4096
#define VU1_DADOS ((volatile u32 *)0x1100C000)
#define VU1_DADOS_BYTES 16384
#define VIF1_FBRST ((volatile u32 *)0x10003C10)

const char *Medidas_Classe(int c)
{
    switch (c) {
    case CLASSE_MEDIDO: return "medido";
    case CLASSE_CALCULADO: return "calculado";
    case CLASSE_INDISPONIVEL: return "indisponivel";
    }
    return "nao_medido";
}

static float Segundos(u32 t0)
{
    return (float)(cpu_ticks() - t0) / TICKS_S;
}

/* ------------------------------------------------------------------ a BIOS e a RAM */

static void Bios(Medidas *m)
{
    m->romver_classe = CLASSE_INDISPONIVEL;
    strcpy(m->romver, "?");
    int fd = open("rom0:ROMVER", O_RDONLY);
    if (fd < 0) return;
    char b[16];
    int n = read(fd, b, 14);
    close(fd);
    if (n < 14) return;
    for (int i = 0; i < 14; i++)
        if (b[i] < 32 || b[i] > 126) return;
    memcpy(m->romver, b, 14);
    m->romver[14] = 0;
    m->romver_classe = CLASSE_MEDIDO;
}

static void Ram(Medidas *m)
{
    m->ram_fim_programa = (u32)_end & 0x0FFFFFFFu;
    /* o maior bloco: a busca binária pelo malloc (liberado na hora), de 64 KB em 64 KB, até o fim do heap do linkfile (o
     * EndOfHeap, como o Doutor da engine faz): o malloc do newlib não recusa um pedido maior que a RAM sozinho (a 1ª
     * rodada no PCSX2 deu os 32 MB inteiros, 19/11) */
    u32 heap_fim = (u32)EndOfHeap() & 0x0FFFFFFFu;
    u32 livre = heap_fim > m->ram_fim_programa ? heap_fim - m->ram_fim_programa : 0;
    u32 lo = 0, hi = livre / 65536u;
    while (lo < hi) {
        u32 meio = (lo + hi + 1u) / 2u;
        void *p = malloc((size_t)meio * 65536u);
        if (p) {
            free(p);
            lo = meio;
        } else hi = meio - 1u;
    }
    m->ram_maior_bloco = lo * 65536u;
    m->ram_classe = CLASSE_MEDIDO;
}

/* ------------------------------------------------------------------ o EE */

static void Ee(Medidas *m)
{
    const int n = 2000000;
    u32 x = 12345u;
    u32 t0 = cpu_ticks();
    for (int i = 0; i < n; i++) x = x * 1664525u + 1013904223u;
    float s = Segundos(t0);
    volatile u32 guarda = x; /* o resultado é usado: o compilador não tira o laço */
    (void)guarda;
    m->ee_mips = s > 0.0f ? (float)n * 2.0f / s / 1e6f : 0.0f;

    float f = 1.0f;
    t0 = cpu_ticks();
    for (int i = 0; i < n; i++) f = f * 0.9999f + 0.5f;
    s = Segundos(t0);
    volatile float guardaf = f;
    (void)guardaf;
    m->ee_mflops = s > 0.0f ? (float)n * 2.0f / s / 1e6f : 0.0f;
    m->ee_classe = CLASSE_MEDIDO;
}

/* ------------------------------------------------------------------ a VU0 (o modo macro, as instruções COP2 do EE) */

static void Vu0SomarUma(const float *a, const float *b, float *r)
{
    __asm__ __volatile__("lqc2 $vf1, 0(%0)\n"
                         "lqc2 $vf2, 0(%1)\n"
                         "vadd.xyzw $vf3, $vf1, $vf2\n"
                         "sqc2 $vf3, 0(%2)\n"
                         :
                         : "r"(a), "r"(b), "r"(r)
                         : "memory");
}

static void Vu0(Medidas *m)
{
    static float a[4] __attribute__((aligned(16))) = { 1.5f, -2.0f, 3.25f, 100.0f };
    static float b[4] __attribute__((aligned(16))) = { 0.5f, 4.0f, -1.25f, 0.125f };
    static float r[4] __attribute__((aligned(16)));
    memset(r, 0, sizeof r);
    Vu0SomarUma(a, b, r);
    m->vu0_ok = r[0] == 2.0f && r[1] == 2.0f && r[2] == 2.0f && r[3] == 100.125f;
    /* a velocidade: 100.000 voltas de 8 somas de vetor dependentes */
    const int voltas = 100000;
    int conta = voltas;
    u32 t0 = cpu_ticks();
    __asm__ __volatile__("lqc2 $vf1, 0(%1)\n"
                         "lqc2 $vf2, 0(%2)\n"
                         "1:\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "vadd.xyzw $vf1, $vf1, $vf2\n"
                         "addiu %0, %0, -1\n"
                         "bgtz %0, 1b\n"
                         "nop\n"
                         : "+r"(conta)
                         : "r"(a), "r"(b)
                         : "memory");
    float s = Segundos(t0);
    m->vu0_mvec = s > 0.0f ? (float)voltas * 8.0f / s / 1e6f : 0.0f;
    m->vu0_classe = CLASSE_MEDIDO;
}

/* ------------------------------------------------------------------ as memórias das VU e o DMA da VIF1 */

static int TestarMemoria(volatile u32 *mem, int bytes, u32 semente)
{
    int n = bytes / 4, ok = 1;
    for (int i = 0; i < n; i++) mem[i] = semente ^ (u32)(i * 2654435761u);
    for (int i = 0; i < n; i++)
        if (mem[i] != (semente ^ (u32)(i * 2654435761u))) ok = 0;
    for (int i = 0; i < n; i++) mem[i] = 0;
    return ok;
}

/* 1024 quadwords (16 KB) de dados, em 4 blocos de 256: cada um com o STCYCL e o UNPACK V4-32 na frente */
#define VIF_BLOCOS 4
#define VIF_QW_BLOCO 256
static qword_t s_vif[VIF_BLOCOS * (VIF_QW_BLOCO + 1)] __attribute__((aligned(64)));

static void Vu1(Medidas *m)
{
    m->vu0_mem_ok = TestarMemoria(VU0_DADOS, VU0_DADOS_BYTES, 0xA5A5F00Du);
    m->vu1_mem_ok = TestarMemoria(VU1_DADOS, VU1_DADOS_BYTES, 0x5EEDC0DEu);

    /* o caminho do jogo até a VU1: o DMA do canal 1 pela VIF1, com o UNPACK para a memória de dados */
    for (int b = 0; b < VIF_BLOCOS; b++) {
        qword_t *q = &s_vif[b * (VIF_QW_BLOCO + 1)];
        u32 *w = (u32 *)q;
        w[0] = 0;                                         /* NOP */
        w[1] = 0;                                         /* NOP */
        w[2] = 0x01000101u;                               /* STCYCL: CL = 1, WL = 1 */
        w[3] = 0x6C000000u | (u32)(b * VIF_QW_BLOCO);     /* UNPACK V4-32, NUM = 256 (o 0), endereço em quadwords */
        u32 *d = (u32 *)(q + 1);
        for (int i = 0; i < VIF_QW_BLOCO * 4; i++) d[i] = 0xC0DE0000u ^ (u32)(b * VIF_QW_BLOCO * 4 + i);
    }
    *VIF1_FBRST = 1; /* a VIF1 zerada antes (o RST) */
    dma_channel_initialize(DMA_CHANNEL_VIF1, NULL, 0);
    FlushCache(0);
    u32 t0 = cpu_ticks();
    dma_channel_send_normal(DMA_CHANNEL_VIF1, s_vif, VIF_BLOCOS * (VIF_QW_BLOCO + 1), 0, 0);
    int espera = dma_channel_wait(DMA_CHANNEL_VIF1, 1000000);
    float s = Segundos(t0);
    int ok = espera >= 0;
    for (int i = 0; ok && i < VU1_DADOS_BYTES / 4; i++)
        if (VU1_DADOS[i] != (0xC0DE0000u ^ (u32)i)) ok = 0;
    m->vif1_ok = ok;
    m->vif1_mbs = ok && s > 0.0f ? (float)VU1_DADOS_BYTES / s / (1024.0f * 1024.0f) : 0.0f;
    for (int i = 0; i < VU1_DADOS_BYTES / 4; i++) VU1_DADOS[i] = 0;
    m->vu1_classe = CLASSE_MEDIDO;
}

/* ------------------------------------------------------------------ o GIF: uma imagem até a VRAM */

#define GIF_L 256
#define GIF_A 128

static void Gif(Medidas *m, int vram_teste)
{
    m->gif_classe = CLASSE_INDISPONIVEL;
    if (vram_teste <= 0) return;
    u32 *img = (u32 *)memalign(64, GIF_L * GIF_A * 4);
    qword_t *cab = (qword_t *)memalign(64, 64 * sizeof(qword_t));
    if (!img || !cab) {
        free(img);
        free(cab);
        return;
    }
    for (int i = 0; i < GIF_L * GIF_A; i++) img[i] = 0x80000000u | (u32)i;
    qword_t *q = draw_texture_transfer(cab, img, GIF_L, GIF_A, GS_PSM_32, vram_teste, GIF_L);
    q = draw_texture_flush(q);
    FlushCache(0);
    u32 t0 = cpu_ticks();
    dma_channel_send_chain(DMA_CHANNEL_GIF, cab, (int)(q - cab), 0, 0);
    dma_wait_fast();
    float s = Segundos(t0);
    m->gif_mbs = s > 0.0f ? (float)(GIF_L * GIF_A * 4) / s / (1024.0f * 1024.0f) : 0.0f;
    m->gif_classe = CLASSE_MEDIDO;
    free(img);
    free(cab);
}

/* ------------------------------------------------------------------ a temperatura do Mechacon
 * A mesma consulta da bancada (engines/ps2/bancada/src/sondas.c, Bancada_Temperatura; vem do PS2Temps e da libxcdvd do
 * PS2Ident): o comando S 0x03 com o subcomando 0xEF, só leitura. A resposta: o stat no byte 0 (0 = certo) e a
 * temperatura em 1/128 de grau nos bytes 1 e 2. O Mechacon sem o sensor (o do PCSX2) devolve outro stat: "sem sensor".
 * É a única chamada de comando S cru da Central, sempre com o 0xEF. */
__attribute__((noinline)) static int Temperatura(Medidas *m)
{
    static const u8 consulta[1] = { 0xEF };
    /* até 3 tentativas (o PS2Temps pergunta várias vezes seguidas); guarda o retorno e o stat da última */
    for (int k = 0; k < 3; k++) {
        u8 r[16];
        memset(r, 0xFF, sizeof r);
        int ret = sceCdApplySCmd(0x03, consulta, sizeof consulta, r);
        m->temp_tentativas = k + 1;
        m->temp_retorno = ret;
        m->temp_stat = r[0];
        if (ret != 1 || r[0] != 0) continue;
        u32 t = (u32)r[1] * 256u + r[2];
        if (t > 100u * 128u) continue; /* só o que um console ligado pode ter (0 a 100 graus) */
        m->temperatura = (float)t / 128.0f;
        return 1;
    }
    return 0;
}

/* a versão do Mechacon pela sceCdMV do ps2sdk, como a bancada lê (sondas.c): o comando cru 0x03/0x00 do PS2Temps não
 * respondeu no SCPH-90006 (20/11). O buffer começa com 0xFF; o CDVDMAN antigo escreve 3 bytes (maior, menor, tipo), o
 * novo escreve 4 (região, maior, menor, tipo) */
__attribute__((noinline)) static void VersaoMechacon(Medidas *m)
{
    u8 mv[4] = { 0xFF, 0xFF, 0xFF, 0xFF };
    u32 st = 0;
    if (sceCdMV(mv, &st) != 1) return;
    m->mecha_ok = 1;
    if (mv[3] != 0xFF) {
        m->mecha_maior = mv[1];
        m->mecha_menor = mv[2];
    } else {
        m->mecha_maior = mv[0];
        m->mecha_menor = mv[1];
    }
}

/* ------------------------------------------------------------------ PRDS8: o IOP, o SIF, o GS e a SPU2 */

#define IOP_RAM (2u * 1024u * 1024u)

static void IopSifGs(Medidas *m)
{
    /* o maior bloco que o IOP ainda dá (a busca binária pelo SifAllocIopHeap, de 4 em 4 KB; cada pedido é uma chamada
     * pelo SIF, e o tempo médio delas é a medida do SIF). Tudo o que é pego é devolvido na hora */
    u32 lo = 0, hi = IOP_RAM, chamadas = 0, t0 = cpu_ticks();
    while (hi - lo > 4096u) {
        u32 meio = (lo + hi) / 2u & ~4095u;
        if (meio <= lo) break;
        void *p = SifAllocIopHeap((int)meio);
        chamadas++;
        if (p) {
            SifFreeIopHeap(p);
            chamadas++;
            lo = meio;
        } else {
            hi = meio;
        }
    }
    float s = Segundos(t0);
    m->iop_maior_bloco = lo;
    m->sif_rpc_us = chamadas ? s * 1.0e6f / (float)chamadas : 0.0f;
    m->sif_chamadas = (int)chamadas;
    m->iop_classe = chamadas ? CLASSE_MEDIDO : CLASSE_NAO_MEDIDO;
    /* o GS: o registrador CSR (só leitura aqui): os bits 16 a 23 são a revisão, 24 a 31 o id (gs_privileged.h) */
    u64 csr = *GS_REG_CSR;
    m->gs_rev = (int)((csr >> 16) & 0xFFu);
    m->gs_id = (int)((csr >> 24) & 0xFFu);
}

/* ------------------------------------------------------------------ os passos e tudo */

static const char *const s_nomes[MEDIDAS_PASSOS] = {
    "a BIOS e a RAM", "o EE (as contas)", "a VU0", "as memórias das VU e o DMA da VIF1", "o DMA do GIF", "o Mechacon (a versão)",
    "o IOP, o SIF e o GS", "o Mechacon (a temperatura)",
};

const char *Medidas_NomePasso(int i)
{
    return i >= 0 && i < MEDIDAS_PASSOS ? s_nomes[i] : NULL;
}

void Medidas_Passo(Medidas *m, int i, int vram_teste)
{
    switch (i) {
    case 0:
        memset(m, 0, sizeof *m);
        Bios(m);
        Ram(m);
        break;
    case 1: Ee(m); break;
    case 2: Vu0(m); break;
    case 3: Vu1(m); break;
    case 4: Gif(m, vram_teste); break;
    case 5: VersaoMechacon(m); break;
    case 6: IopSifGs(m); break;
    case 7:
        m->temperatura_classe = Temperatura(m) ? CLASSE_MEDIDO : CLASSE_INDISPONIVEL;
        printf("PS2ENGINE:CENTRAL MEDIDAS bios=%s ram_livre=%u ee=%.1fMIPS vu0=%s vu1mem=%s vif1=%s gif=%.1fMB/s mecha=%s%d.%d temp=%s "
               "(retorno %d stat 0x%02X em %d tentativa(s))\n",
               m->romver, (unsigned)m->ram_maior_bloco, (double)m->ee_mips, m->vu0_ok ? "ok" : "ERRO", m->vu1_mem_ok ? "ok" : "ERRO",
               m->vif1_ok ? "ok" : "ERRO", (double)m->gif_mbs, m->mecha_ok ? "" : "?", m->mecha_maior, m->mecha_menor,
               m->temperatura_classe == CLASSE_MEDIDO ? "medida" : "sem_resposta", m->temp_retorno, (unsigned)m->temp_stat & 0xFFu,
               m->temp_tentativas);
        break;
    }
}

int Medidas_Linha(const Medidas *m, int i, char *l, int max)
{
    switch (i) {
    case 0: snprintf(l, (size_t)max, "PRDS:HW bios %s %s", m->romver, Medidas_Classe(m->romver_classe)); return 1;
    case 1: snprintf(l, (size_t)max, "PRDS:HW ram_fim_programa %u medido", (unsigned)m->ram_fim_programa); return 1;
    case 2: snprintf(l, (size_t)max, "PRDS:HW ram_maior_bloco %u %s", (unsigned)m->ram_maior_bloco, Medidas_Classe(m->ram_classe)); return 1;
    case 3: snprintf(l, (size_t)max, "PRDS:HW vram_usada %u calculado", (unsigned)m->vram_usada); return 1;
    case 4: snprintf(l, (size_t)max, "PRDS:HW ee_mips %.1f %s", (double)m->ee_mips, Medidas_Classe(m->ee_classe)); return 1;
    case 5: snprintf(l, (size_t)max, "PRDS:HW ee_mflops %.1f %s", (double)m->ee_mflops, Medidas_Classe(m->ee_classe)); return 1;
    case 6: snprintf(l, (size_t)max, "PRDS:HW vu0_conta %s %s", m->vu0_ok ? "ok" : "erro", Medidas_Classe(m->vu0_classe)); return 1;
    case 7: snprintf(l, (size_t)max, "PRDS:HW vu0_mvec %.1f %s", (double)m->vu0_mvec, Medidas_Classe(m->vu0_classe)); return 1;
    case 8: snprintf(l, (size_t)max, "PRDS:HW vu0_memoria %s %s", m->vu0_mem_ok ? "ok" : "erro", Medidas_Classe(m->vu1_classe)); return 1;
    case 9: snprintf(l, (size_t)max, "PRDS:HW vu1_memoria %s %s", m->vu1_mem_ok ? "ok" : "erro", Medidas_Classe(m->vu1_classe)); return 1;
    case 10: snprintf(l, (size_t)max, "PRDS:HW vif1_dma %s %.1f %s", m->vif1_ok ? "ok" : "erro", (double)m->vif1_mbs, Medidas_Classe(m->vu1_classe)); return 1;
    case 11: snprintf(l, (size_t)max, "PRDS:HW gif_dma %.1f %s", (double)m->gif_mbs, Medidas_Classe(m->gif_classe)); return 1;
    case 12:
        if (m->temperatura_classe == CLASSE_MEDIDO) snprintf(l, (size_t)max, "PRDS:HW temperatura %.1f medido", (double)m->temperatura);
        else
            snprintf(l, (size_t)max, "PRDS:HW temperatura - indisponivel retorno=%d stat=0x%02X tentativas=%d", m->temp_retorno,
                     (unsigned)m->temp_stat & 0xFFu, m->temp_tentativas);
        return 1;
    case 13:
        if (m->mecha_ok) snprintf(l, (size_t)max, "PRDS:HW mechacon_versao %d.%d medido", m->mecha_maior, m->mecha_menor);
        else snprintf(l, (size_t)max, "PRDS:HW mechacon_versao - indisponivel");
        return 1;
    /* PRDS8 (28/11) */
    case 14: snprintf(l, (size_t)max, "PRDS:HW iop_maior_bloco %u %s", (unsigned)m->iop_maior_bloco, Medidas_Classe(m->iop_classe)); return 1;
    case 15: snprintf(l, (size_t)max, "PRDS:HW sif_rpc_us %.1f %s chamadas=%d", (double)m->sif_rpc_us, Medidas_Classe(m->iop_classe), m->sif_chamadas); return 1;
    case 16: snprintf(l, (size_t)max, "PRDS:HW gs_revisao 0x%02X medido id=0x%02X", (unsigned)m->gs_rev, (unsigned)m->gs_id); return 1;
    /* a SPU2 só se lê pelo IOP com um módulo de som (o libsd ou o audsrv), que a Central não carrega: parada, ela não
     * mexe no som. A captura do som fica UNSUPPORTED na Central (docs/prds/MONITOR_DO_HARDWARE.md) */
    case 17: snprintf(l, (size_t)max, "PRDS:HW spu2 - indisponivel motivo=sem_modulo_de_som"); return 1;
    }
    return 0;
}
