/* O .txd nativo de PS2 (DT-106): as texturas que já vêm no arranjo do GS, lidas para RGBA. Código próprio, portado do
 * ps2raster.cpp do librw (MIT, github.com/aap/librw): o transferMinSize, o arranjo dos níveis com os pacotes GIF e o
 * unswizzleRaster. O mesmo leitor do Studio (src/Ps1Engine.Core/Ps2/RwTxdPs2.cs); os dois conferidos contra .txd
 * gravados e relidos pelo próprio librw (tools/ps2_gs/rw_nativo/gera_referencias_rw.py). C puro: compila também no PC. */
#ifndef RW_TXDPS2_H
#define RW_TXDPS2_H

#include <stddef.h>
#include <stdint.h>

/* as flags do arranjo (as do librw) */
#define RWTXDPS2_NOVO 0x1     /* com os pacotes GIF da transferência (a versão 2 do raster) */
#define RWTXDPS2_ARRUMADO8 0x2 /* os 8 bits enviados como 32 */
#define RWTXDPS2_ARRUMADO4 0x4 /* os 4 bits enviados como 16 */

/* O raster de PS2 como está no struct de 64 bytes do .txd (o orwf_native_texture.ps2 da orwf) e a versão do RenderWare
 * do bloco (a 3.1 não arruma os 4 bits; as novas, sim). */
typedef struct {
    int largura, altura, prof;
    int formato; /* o formato do raster (os bits de cor, de paleta e de mipmap) */
    int versao;  /* a versão do arranjo (0, 1 ou 2) */
    uint32_t versao_rw;
    uint32_t tam_texels, tam_paleta;
    const unsigned char *dados;
    size_t tam_dados;
} RwTxdPs2Raster;

/* A versão do RenderWare guardada no cabeçalho de um bloco (antiga, direta, ou empacotada). */
uint32_t RwTxdPs2_Versao(uint32_t marca);

/* As flags do arranjo pela regra do librw (a versão do raster, o tamanho e a versão do RenderWare). */
int RwTxdPs2_Flags(const RwTxdPs2Raster *r);

/* O nível 0 em RGBA (largura x altura x 4; o alfa do PS2, de 0 a 128, vira 0 a 255). 0 = certo; senão o erro em erro. */
int RwTxdPs2_Rgba(const RwTxdPs2Raster *r, unsigned char *rgba, char *erro, int max);

/* O FNV-1a de 32 bits (a soma usada no autoteste RWTXDPS2). */
uint32_t RwTxdPs2_Soma(const unsigned char *d, size_t n);

#endif
