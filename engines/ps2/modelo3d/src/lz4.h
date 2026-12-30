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

/* F53 (04/12/2026): a descompressão em fatias, parada e retomada a cada quadro: cada passo escreve no máximo `cota` bytes
 * e guarda o ponto no meio de um literal ou de uma cópia. Os cabeçalhos (o token, o deslocamento, os bytes 255) não
 * contam na cota: são poucos bytes de entrada. */
typedef struct {
    const unsigned char *src;
    unsigned char *dst;
    int n, max, i, j;
    int fase;       /* 0 = o próximo token; 1 = copiando os literais; 2 = copiando a cópia */
    int resta;      /* o que falta do literal ou da cópia em andamento */
    int copia_tok;  /* os 4 bits baixos do token (a cópia que vem depois dos literais) */
    int desloc;
} Lz4Fatias;
void Lz4_FatiasIniciar(Lz4Fatias *f, const unsigned char *src, int n, unsigned char *dst, int max);
/* Um passo de até cota bytes de saída. 1 = acabou (deu exatamente max bytes), 0 = falta, -1 = o bloco está quebrado. */
int Lz4_FatiasPasso(Lz4Fatias *f, int cota);
/* LZ4FATIAS (F53): o bloco do LZ4TEST em fatias de 1, 7 e 64 bytes dá os mesmos bytes que de uma vez, nenhum passo
 * passa da cota, e o bloco quebrado dá -1. 1 = OK. */
int Lz4_TesteFatias(char *msg, int max);

#endif
