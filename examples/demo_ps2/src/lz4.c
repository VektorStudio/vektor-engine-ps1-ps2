#include "lz4.h"

#include <stdio.h>
#include <string.h>

int Lz4_Descomprimir(const unsigned char *src, int n, unsigned char *dst, int max)
{
    int i = 0, j = 0;
    while (i < n) {
        int token = src[i++];
        int lit = token >> 4;
        if (lit == 15) {
            int b;
            do {
                if (i >= n) return -1;
                b = src[i++];
                lit += b;
            } while (b == 255);
        }
        if (lit > n - i || lit > max - j) return -1;
        memcpy(dst + j, src + i, (size_t)lit);
        i += lit;
        j += lit;
        if (i >= n) break; /* a última sequência só tem literais */
        if (n - i < 2) return -1;
        int desloc = src[i] | src[i + 1] << 8;
        i += 2;
        int copia = token & 15;
        if (copia == 15) {
            int b;
            do {
                if (i >= n) return -1;
                b = src[i++];
                copia += b;
            } while (b == 255);
        }
        copia += 4;
        if (desloc == 0 || desloc > j || copia > max - j) return -1;
        for (int k = 0; k < copia; k++, j++) dst[j] = dst[j - desloc]; /* byte a byte: a cópia pode cobrir a si mesma */
    }
    return j == max ? max : -1;
}

int Lz4_Teste(char *msg, int max)
{
    /* o bloco: 20 literais "abcdefghijklmnopqrst" (15 + 5), cópia de 10 do deslocamento 3 ("rst" repetido), depois 3
     * literais "XYZ" e cópia de 300 do deslocamento 1 (o "Z" 300 vezes), e 5 literais finais "12345" */
    static const unsigned char bloco[] = {
        0xF6, 5, 'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't', 3, 0,
        0x3F, 'X', 'Y', 'Z', 1, 0, 255, 26, /* cópia 15 + 255 + 26 + 4 = 300 */
        0x50, '1', '2', '3', '4', '5',
    };
    static unsigned char saida[400], esp[400];
    int ne = 0;
    memcpy(esp, "abcdefghijklmnopqrst", 20);
    ne = 20;
    for (int k = 0; k < 10; k++, ne++) esp[ne] = esp[ne - 3];
    memcpy(esp + ne, "XYZ", 3);
    ne += 3;
    for (int k = 0; k < 300; k++, ne++) esp[ne] = 'Z';
    memcpy(esp + ne, "12345", 5);
    ne += 5;
    int r = Lz4_Descomprimir(bloco, (int)sizeof bloco, saida, ne);
    int certo = r == ne && memcmp(saida, esp, (size_t)ne) == 0;
    /* quebrados: cortado no meio, deslocamento antes do começo, cópia passando do fim */
    static const unsigned char q1[] = { 0xF6, 5, 'a', 'b' };
    static const unsigned char q2[] = { 0x14, 'a', 9, 0 };
    static const unsigned char q3[] = { 0x1F, 'a', 1, 0, 200 };
    int quebrados = (Lz4_Descomprimir(q1, (int)sizeof q1, saida, 30) < 0) + (Lz4_Descomprimir(q2, (int)sizeof q2, saida, 30) < 0) +
                    (Lz4_Descomprimir(q3, (int)sizeof q3, saida, 30) < 0);
    snprintf(msg, (size_t)max, "bloco feito a mao: %d de %d bytes %s; %d de 3 blocos quebrados recusados", r, ne, certo ? "certos" : "ERRADOS", quebrados);
    return certo && quebrados == 3;
}
