/*
 * O leitor próprio da memória do GS (DT-104): uma área retangular da VRAM vai para a RAM do EE pelo caminho "Local ->
 * Host" do GS User's Manual (seção 4.2.2): os parâmetros (BITBLTBUF, TRXPOS, TRXREG), o FINISH, a espera do CSR, o
 * BUSDIR = 1, a VIF1 virada para a memória (o FDR do VIF1_STAT, EE User's Manual) e o canal 1 do DMA com DIR = 0.
 * Diferente do ps2_screenshot do libdebug, conta os bytes por pixel de cada formato (o PSMZ16 tem 2), então lê o
 * zbuffer de 16 bits. Toda espera tem limite: se o GS não responder, devolve 0 e põe tudo de volta.
 */
#ifndef PS2_GS_LEITOR_H
#define PS2_GS_LEITOR_H

#include <tamtypes.h>

/* Os bytes por pixel do formato do GS (o SPSM do BITBLTBUF); 0 = formato que este leitor não aceita (os de 4 bits). */
int GsLer_BytesPorPixel(int psm);

/*
 * Lê a área (x, y, w, h) do buffer com a base em palavras/64 (o endereço do graph_vram_allocate / 64), a largura em
 * pixels (a do buffer) e o formato, para dst (alinhado a 64; w * h * bytes por pixel, múltiplo de 128: o FIFO do
 * host só devolve em blocos de 128 bytes no DMA). Os dados vêm empacotados (GS User's Manual, 4.3). 1 = leu.
 */
int GsLer_Area(void *dst, u32 base, int largura, int psm, int x, int y, int w, int h);

/*
 * Uma linha do zbuffer de 16 bits (PSMZ16): copiada antes, dentro da VRAM, para uma área PSMCT16 de mesma largura
 * (transmissão local -> local, GS User's Manual 4.2.3: a mesma profundidade de bits, o GS refaz o arranjo) e lida de lá.
 * tmp_base: a área de cópia (palavras/64, ao menos largura x 1 em PSMCT16). 1 = leu.
 */
int GsLer_LinhaZ16(u16 *dst, u32 z_base, u32 tmp_base, int largura, int y);

/* LEITORGS: uma linha da tela pelo leitor próprio igual, byte a byte, à do ps2_screenshot (no formato da tela). */
#include <draw.h>
int GsLer_Teste(const framebuffer_t *tela, char *msg, int max);

#endif
