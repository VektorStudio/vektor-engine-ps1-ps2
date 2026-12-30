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

/* o bloco do teste: 20 literais "abcdefghijklmnopqrst" (15 + 5), cópia de 10 do deslocamento 3 ("rst" repetido), depois
 * 3 literais "XYZ" e cópia de 300 do deslocamento 1 (o "Z" 300 vezes), e 5 literais finais "12345" */
static const unsigned char bloco[] = {
    0xF6, 5, 'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't', 3, 0,
    0x3F, 'X', 'Y', 'Z', 1, 0, 255, 26, /* cópia 15 + 255 + 26 + 4 = 300 */
    0x50, '1', '2', '3', '4', '5',
};

/* os bytes que o bloco do teste dá; devolve quantos */
static int Esperado(unsigned char *esp)
{
    int ne;
    memcpy(esp, "abcdefghijklmnopqrst", 20);
    ne = 20;
    for (int k = 0; k < 10; k++, ne++) esp[ne] = esp[ne - 3];
    memcpy(esp + ne, "XYZ", 3);
    ne += 3;
    for (int k = 0; k < 300; k++, ne++) esp[ne] = 'Z';
    memcpy(esp + ne, "12345", 5);
    return ne + 5;
}

int Lz4_Teste(char *msg, int max)
{
    static unsigned char saida[400], esp[400];
    int ne = Esperado(esp);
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

/* ------------------------------------------------------------------ F53: em fatias */

void Lz4_FatiasIniciar(Lz4Fatias *f, const unsigned char *src, int n, unsigned char *dst, int max)
{
    memset(f, 0, sizeof *f);
    f->src = src;
    f->n = n;
    f->dst = dst;
    f->max = max;
}

/* o comprimento estendido (15 + bytes até um diferente de 255); -1 se o bloco acaba no meio */
static int Estendido(Lz4Fatias *f, int v)
{
    if (v != 15) return v;
    int b;
    do {
        if (f->i >= f->n) return -1;
        b = f->src[f->i++];
        v += b;
    } while (b == 255);
    return v;
}

int Lz4_FatiasPasso(Lz4Fatias *f, int cota)
{
    int feito = 0;
    for (;;) {
        if (f->fase == 0) {
            if (f->i >= f->n) return f->j == f->max ? 1 : -1;
            int token = f->src[f->i++];
            int lit = Estendido(f, token >> 4);
            if (lit < 0 || lit > f->n - f->i || lit > f->max - f->j) return -1;
            f->copia_tok = token & 15;
            f->resta = lit;
            f->fase = 1;
        }
        if (f->fase == 1) {
            int k = f->resta < cota - feito ? f->resta : cota - feito;
            memcpy(f->dst + f->j, f->src + f->i, (size_t)k);
            f->i += k;
            f->j += k;
            f->resta -= k;
            feito += k;
            if (f->resta) return 0; /* a cota acabou no meio do literal */
            if (f->i >= f->n) return f->j == f->max ? 1 : -1; /* a última sequência só tem literais */
            if (f->n - f->i < 2) return -1;
            f->desloc = f->src[f->i] | f->src[f->i + 1] << 8;
            f->i += 2;
            int copia = Estendido(f, f->copia_tok);
            if (copia < 0) return -1;
            copia += 4;
            if (f->desloc == 0 || f->desloc > f->j || copia > f->max - f->j) return -1;
            f->resta = copia;
            f->fase = 2;
        }
        int k = f->resta < cota - feito ? f->resta : cota - feito;
        for (int c = 0; c < k; c++, f->j++) f->dst[f->j] = f->dst[f->j - f->desloc]; /* byte a byte: cobre a si mesma */
        f->resta -= k;
        feito += k;
        if (f->resta) return 0; /* a cota acabou no meio da cópia */
        f->fase = 0;
        if (feito >= cota) return f->i >= f->n ? (f->j == f->max ? 1 : -1) : 0;
    }
}

int Lz4_TesteFatias(char *msg, int max)
{
    static unsigned char saida[400], esp[400];
    int ne = Esperado(esp);
    static const int cotas[3] = { 1, 7, 64 };
    int certos = 0, passou_cota = 0, passos[3] = { 0, 0, 0 };
    for (int c = 0; c < 3; c++) {
        Lz4Fatias f;
        memset(saida, 0xEE, sizeof saida);
        Lz4_FatiasIniciar(&f, bloco, (int)sizeof bloco, saida, ne);
        int r = 0;
        while (r == 0 && passos[c] < 1000) {
            int antes = f.j;
            r = Lz4_FatiasPasso(&f, cotas[c]);
            passou_cota += f.j - antes > cotas[c];
            passos[c]++;
        }
        certos += r == 1 && memcmp(saida, esp, (size_t)ne) == 0;
    }
    /* o bloco cortado no meio da cópia longa: -1 em algum passo, sem escrever fora */
    Lz4Fatias f;
    Lz4_FatiasIniciar(&f, bloco, 30, saida, ne);
    int r = 0, n = 0;
    while (r == 0 && n++ < 1000) r = Lz4_FatiasPasso(&f, 7);
    snprintf(msg, (size_t)max, "%d de 3 cotas (1, 7, 64 bytes) com os %d bytes certos em %d, %d e %d passos; %d passo(s) acima da cota; o bloco cortado %s",
             certos, ne, passos[0], passos[1], passos[2], passou_cota, r < 0 ? "recusado" : "NAO recusado");
    return certos == 3 && passou_cota == 0 && r < 0;
}
