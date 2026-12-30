#include "gs_leitor.h"

#include <kernel.h>
#include <dma.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <stdio.h>
#include <string.h>
#include <screenshot.h>

/* os registradores (GS User's Manual 7.2, EE User's Manual: o mapa de endereços e o Dn_CHCR) */
#define GS_CSR ((volatile u64 *)0x12001000)    /* FINISH = bit 1 (escrever 1 limpa o evento antigo e liga) */
#define GS_BUSDIR ((volatile u64 *)0x12001040) /* 0 = host -> local, 1 = local -> host */
#define VIF1_STAT ((volatile u32 *)0x10003C00) /* FDR = bit 23: a direção do FIFO da VIF1 (1 = VIF1 -> memória) */
#define D1_CHCR ((volatile u32 *)0x10009000)   /* DIR = bit 0 (0 = para a memória), STR = bit 8 */
#define D1_MADR ((volatile u32 *)0x10009010)
#define D1_QWC ((volatile u32 *)0x10009020)
#define ESPERA_MAX 20000000
/* o dma_channel_wait do ps2sdk conta voltas: com 0 ele volta na hora (-1) se o canal estiver ocupado e não espera nada; um
 * número grande espera de verdade, com limite (o baixo 9 da revisão final da bancada, 13/11) */
#define DMA_VOLTAS 20000000

/* Os bytes por pixel do formato do GS (o SPSM do BITBLTBUF); 0 = formato que este leitor não aceita (os de 4 bits). */
static int GsLer_BytesPorPixel(int psm)
{
    switch (psm) {
    case GS_PSM_32:
    case GS_PSMZ_32:
        return 4;
    case GS_PSM_24:
    case GS_PSMZ_24:
        return 3;
    case GS_PSM_16:
    case GS_PSM_16S:
    case GS_PSMZ_16:
    case GS_PSMZ_16S:
        return 2;
    case GS_PSM_8:
        return 1;
    default:
        return 0;
    }
}

static qword_t *AD(qword_t *q, u64 dado, u64 reg)
{
    q->dw[0] = dado;
    q->dw[1] = reg;
    return q + 1;
}

int GsLer_Area(void *dst, u32 base, int largura, int psm, int x, int y, int w, int h)
{
    Quadro_Esperar(); /* DT-303: o barramento do GS virado para a leitura com um quadro em voo travaria o desenho */
    int bpp = GsLer_BytesPorPixel(psm);
    u32 bytes = (u32)(w * h * bpp);
    if (!dst || ((u32)dst & 63u) || bpp == 0 || w <= 0 || h <= 0 || largura < 64 || (bytes & 127u) || x < 0 || y < 0) return 0;
    /* 1. os parâmetros, o FINISH e o início (TRXDIR = 1: local -> host), pelo GIF (PATH3) */
    static qword_t pac[8] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    q = AD(q, GS_SET_BITBLTBUF(base, (u32)largura / 64u, (u32)psm, 0, 0, 0), GS_REG_BITBLTBUF);
    q = AD(q, GS_SET_TRXPOS(x, y, 0, 0, 0), GS_REG_TRXPOS);
    q = AD(q, GS_SET_TRXREG(w, h), GS_REG_TRXREG);
    q = AD(q, 1, GS_REG_FINISH);
    q = AD(q, GS_SET_TRXDIR(1), GS_REG_TRXDIR);
    tag->dw[0] = GIF_SET_TAG(5, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    dma_channel_wait(DMA_CHANNEL_GIF, DMA_VOLTAS);
    dma_channel_wait(DMA_CHANNEL_VIF1, DMA_VOLTAS); /* o canal 1 vai ser usado ao contrário: nada da VU1 pode estar indo */
    *GS_CSR = 2;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_channel_wait(DMA_CHANNEL_GIF, DMA_VOLTAS);
    /* 2 a 4. a espera do FINISH (o FIFO do GS vazio) e o evento limpo */
    int voltas = 0;
    while (!(*GS_CSR & 2) && ++voltas < ESPERA_MAX)
        ;
    *GS_CSR = 2;
    if (voltas >= ESPERA_MAX) return 0;
    /* 5. a VIF1 e o barramento ao contrário; 6. o canal 1 do DMA traz os dados para dst */
    *VIF1_STAT = 1u << 23;
    *GS_BUSDIR = 1;
    *D1_MADR = (u32)dst & 0x1FFFFFFFu;
    *D1_QWC = bytes / 16u;
    *D1_CHCR = 0x100u; /* STR = 1, DIR = 0 (para a memória), modo normal */
    voltas = 0;
    while ((*D1_CHCR & 0x100u) && ++voltas < ESPERA_MAX)
        ;
    int leu = voltas < ESPERA_MAX;
    if (!leu) *D1_CHCR = 0; /* não terminou: para o canal antes de virar o barramento de volta */
    /* 7. tudo de volta ao normal (o GIF manda para o GS de novo) */
    *GS_BUSDIR = 0;
    *VIF1_STAT = 0;
    InvalidDCache(dst, (u8 *)dst + bytes - 1);
    return leu;
}

int GsLer_LinhaZ16(u16 *dst, u32 z_base, u32 tmp_base, int largura, int y)
{
    Quadro_Esperar(); /* DT-303: o barramento do GS virado para a leitura com um quadro em voo travaria o desenho */
    if (!dst || largura < 64 || largura > 1024 || y < 0) return 0;
    static qword_t pac[8] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    q = AD(q, GS_SET_BITBLTBUF(z_base, (u32)largura / 64u, GS_PSMZ_16, tmp_base, (u32)largura / 64u, GS_PSM_16), GS_REG_BITBLTBUF);
    q = AD(q, GS_SET_TRXPOS(0, y, 0, 0, 0), GS_REG_TRXPOS);
    q = AD(q, GS_SET_TRXREG(largura, 1), GS_REG_TRXREG);
    q = AD(q, GS_SET_TRXDIR(2), GS_REG_TRXDIR); /* 2 = local -> local */
    q = AD(q, 1, GS_REG_FINISH);
    tag->dw[0] = GIF_SET_TAG(5, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    dma_channel_wait(DMA_CHANNEL_GIF, DMA_VOLTAS);
    *GS_CSR = 2;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_channel_wait(DMA_CHANNEL_GIF, DMA_VOLTAS);
    int voltas = 0;
    while (!(*GS_CSR & 2) && ++voltas < ESPERA_MAX)
        ;
    *GS_CSR = 2;
    if (voltas >= ESPERA_MAX) return 0;
    return GsLer_Area(dst, tmp_base, largura, GS_PSM_16, 0, 0, largura, 1);
}

int GsLer_Teste(const framebuffer_t *tela, char *msg, int max)
{
    int w = (int)tela->width, bpp = GsLer_BytesPorPixel((int)tela->psm);
    static u32 a[1024] __attribute__((aligned(64))), b[1024] __attribute__((aligned(64)));
    if (bpp < 2 || w > 1024) {
        snprintf(msg, (size_t)max, "a tela no formato %d nao e lida", (int)tela->psm);
        return 0;
    }
    int linhas[3] = { 100, (int)tela->height / 2, (int)tela->height - 20 }, dif = 0, lidas = 0;
    for (int k = 0; k < 3; k++) {
        memset(a, 0x5A, sizeof a);
        memset(b, 0xA5, sizeof b);
        lidas += GsLer_Area(a, tela->address / 64, w, (int)tela->psm, 0, linhas[k], w, 1);
        ps2_screenshot(b, tela->address / 64, 0, (unsigned)linhas[k], (unsigned)w, 1, tela->psm);
        if (memcmp(a, b, (size_t)(w * bpp)) != 0) dif++;
    }
    snprintf(msg, (size_t)max, "3 linhas da tela (%d bits) pelo leitor proprio: %d lidas, %d diferente(s) do ps2_screenshot", bpp * 8, lidas, dif);
    return lidas == 3 && dif == 0;
}
