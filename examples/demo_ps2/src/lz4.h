/*
 * O descompressor do formato de bloco do LZ4 (a especificação pública "LZ4 Block Format"; código próprio): o PACOTE.BIN
 * versão 2 guarda as entradas assim (o Studio comprime com o Ps2Lz4.cs). Cada sequência: um token (literais nos 4 bits
 * altos, a cópia menos 4 nos baixos; 15 continua em bytes de 255), os literais, o deslocamento (2 bytes) e o resto da
 * cópia; a última sequência só tem literais. Tudo conferido: nada é lido ou escrito fora dos dois buffers.
 */
#ifndef PS2_LZ4_H
#define PS2_LZ4_H

/* Descomprime src (n bytes) em dst, que tem de dar exatamente max bytes. Devolve max, ou -1 se o bloco estiver quebrado. */
int Lz4_Descomprimir(const unsigned char *src, int n, unsigned char *dst, int max);
/* LZ4TEST: um bloco feito à mão (literais longos, uma cópia que cobre a si mesma, uma cópia de 300 bytes) dá os bytes
 * certos; e 3 blocos quebrados dão -1 sem passar dos buffers. 1 = OK. */
int Lz4_Teste(char *msg, int max);

#endif
