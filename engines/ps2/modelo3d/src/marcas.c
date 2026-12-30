#include "marcas.h"
#include "cartao.h"

#include <stdio.h>
#include <string.h>

static unsigned char s_marcas[MARCAS_BYTES];

int Marcas_Ler(int n) { return n >= 0 && n < MARCAS_TOTAL ? (s_marcas[n >> 3] >> (n & 7)) & 1 : 0; }

int Marcas_Gravar(int n, int valor)
{
    if (n < 0 || n >= MARCAS_TOTAL) return 0;
    unsigned char antes = s_marcas[n >> 3];
    if (valor) s_marcas[n >> 3] |= (unsigned char)(1u << (n & 7));
    else s_marcas[n >> 3] &= (unsigned char)~(1u << (n & 7));
    return s_marcas[n >> 3] != antes;
}

void Marcas_Zerar(void) { memset(s_marcas, 0, sizeof s_marcas); }

/* quantas estão ligadas */
static int Marcas_Contar(void)
{
    int n = 0;
    for (int i = 0; i < MARCAS_BYTES; i++)
        for (unsigned char b = s_marcas[i]; b; b &= (unsigned char)(b - 1)) n++;
    return n;
}

int Marcas_Salvar(void) { return Cartao_Salvar("MARCAS.BIN", s_marcas, MARCAS_BYTES) == MARCAS_BYTES; }

int Marcas_Carregar(void)
{
    static unsigned char tmp[MARCAS_BYTES];
    if (Cartao_Carregar("MARCAS.BIN", tmp, MARCAS_BYTES) != MARCAS_BYTES) {
        Marcas_Zerar();
        return 0;
    }
    memcpy(s_marcas, tmp, MARCAS_BYTES);
    return 1;
}

int Marcas_Teste(char *msg, int max)
{
    static unsigned char guarda[MARCAS_BYTES];
    memcpy(guarda, s_marcas, MARCAS_BYTES); /* as do jogo voltam no fim */
    static const int lig[] = { 0, 7, 8, 4095, 12345, 32766, 32767 };
    const int nl = (int)(sizeof lig / sizeof lig[0]);
    Marcas_Zerar();
    int erros = 0;
    for (int i = 0; i < nl; i++) erros += !Marcas_Gravar(lig[i], 1);
    erros += Marcas_Gravar(lig[0], 1); /* de novo: não muda */
    erros += Marcas_Gravar(-1, 1) + Marcas_Gravar(MARCAS_TOTAL, 1); /* fora: recusadas */
    erros += Marcas_Ler(-1) + Marcas_Ler(MARCAS_TOTAL);
    int contadas = Marcas_Contar();
    erros += contadas != nl;
    Marcas_Gravar(12345, 0);
    erros += Marcas_Ler(12345) != 0 || Marcas_Ler(12344) != 0 || Marcas_Ler(32767) != 1;
    /* o cartão: grava, zera, lê de volta */
    int gravou = Marcas_Salvar(), leu = 0, iguais = 0;
    if (gravou) {
        Marcas_Zerar();
        leu = Marcas_Carregar();
        iguais = Marcas_Contar() == nl - 1 && Marcas_Ler(0) && Marcas_Ler(32767) && Marcas_Ler(4095) && !Marcas_Ler(12345);
    }
    memcpy(s_marcas, guarda, MARCAS_BYTES);
    snprintf(msg, (size_t)max, "%d marcas ligadas nas bordas e no meio (%d contadas), 1 desligada, as de fora recusadas; no cartao: %s",
             nl, contadas, !gravou ? "NAO gravou" : (!leu ? "gravou e NAO leu" : (iguais ? "gravadas e lidas iguais" : "lidas DIFERENTES")));
    return erros == 0 && gravou && leu && iguais;
}
