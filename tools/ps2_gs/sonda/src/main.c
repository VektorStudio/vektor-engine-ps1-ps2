/*
 * Sonda do arranjo da memória do GS: escreve uma página em PSMT8 (128x64) e uma em PSMT4 (128x128) com o índice de cada
 * texel (em passadas de 8 ou 4 bits) e lê a mesma memória de volta em PSMCT32 (64x32). O arquivo host:sonda_gs.bin
 * fica com 2 passadas de 8 KB (T8) e 4 de 8 KB (T4), na ordem dos pixels de 32 bits lidos (linha a linha).
 */
#include <kernel.h>
#include <stdio.h>
#include <string.h>
#include <fcntl.h>
#include <unistd.h>
#include <sifrpc.h>
#include <dma.h>
#include <packet.h>
#include <draw.h>
#include <gs_psm.h>
#include <screenshot.h>

#define BASE (256 * 2048) /* em palavras: a página 256 (2 MB) */

static unsigned char s_t8[128 * 64] __attribute__((aligned(64)));
static unsigned char s_t4[128 * 128 / 2] __attribute__((aligned(64)));
static u32 s_lido[64 * 32] __attribute__((aligned(64)));

static void Enviar(void *dados, int l, int a, int psm)
{
    packet_t *p = packet_init(64, PACKET_NORMAL);
    qword_t *q = p->data;
    q = draw_texture_transfer(q, dados, l, a, psm, BASE, 128);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
    packet_free(p);
}

int main(void)
{
    SifInitRpc(0);
    dma_channel_initialize(DMA_CHANNEL_GIF, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_GIF);
    int fd = open("host:sonda_gs.bin", O_WRONLY | O_CREAT | O_TRUNC);
    for (int k = 0; k < 2; k++) {
        for (int i = 0; i < 128 * 64; i++) s_t8[i] = (unsigned char)((i >> (8 * k)) & 0xFF);
        Enviar(s_t8, 128, 64, GS_PSM_8);
        ps2_screenshot(s_lido, BASE / 64, 0, 0, 64, 32, GS_PSM_32);
        if (fd >= 0) write(fd, s_lido, sizeof s_lido);
    }
    for (int k = 0; k < 4; k++) {
        memset(s_t4, 0, sizeof s_t4);
        for (int i = 0; i < 128 * 128; i++) s_t4[i >> 1] |= (unsigned char)(((i >> (4 * k)) & 0xF) << (4 * (i & 1)));
        Enviar(s_t4, 128, 128, GS_PSM_4);
        ps2_screenshot(s_lido, BASE / 64, 0, 0, 64, 32, GS_PSM_32);
        if (fd >= 0) write(fd, s_lido, sizeof s_lido);
    }
    if (fd >= 0) close(fd);
    printf("PS2ENGINE:SONDA OK\n");
    SleepThread();
    return 0;
}
