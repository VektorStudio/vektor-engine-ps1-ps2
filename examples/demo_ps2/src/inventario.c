#include "inventario.h"
#include "cartao.h"

#include <stdio.h>
#include <string.h>

static unsigned short s_id[INV_MAX], s_qtd[INV_MAX];
static int s_n;

void Inv_Limpar(void) { s_n = 0; }

static int Achar(int n)
{
    for (int i = 0; i < s_n; i++)
        if (s_id[i] == n) return i;
    return -1;
}

int Inv_Adicionar(int n, int qtd)
{
    if (n < 1 || n > 65535 || qtd <= 0) return 0;
    int i = Achar(n);
    if (i < 0) {
        if (s_n >= INV_MAX) return 0;
        i = s_n++;
        s_id[i] = (unsigned short)n;
        s_qtd[i] = 0;
    }
    int t = s_qtd[i] + qtd;
    s_qtd[i] = (unsigned short)(t > 65535 ? 65535 : t);
    return 1;
}

int Inv_Remover(int n, int qtd)
{
    int i = Achar(n);
    if (i < 0 || qtd <= 0) return 0;
    int tirou = qtd < s_qtd[i] ? qtd : s_qtd[i];
    s_qtd[i] = (unsigned short)(s_qtd[i] - tirou);
    if (s_qtd[i] == 0) {
        for (int k = i; k + 1 < s_n; k++) {
            s_id[k] = s_id[k + 1];
            s_qtd[k] = s_qtd[k + 1];
        }
        s_n--;
    }
    return tirou;
}

int Inv_Qtd(int n)
{
    int i = Achar(n);
    return i < 0 ? 0 : s_qtd[i];
}

int Inv_Itens(int *ids, int *qtds, int max)
{
    for (int i = 0; i < s_n && i < max; i++) {
        if (ids) ids[i] = s_id[i];
        if (qtds) qtds[i] = s_qtd[i];
    }
    return s_n;
}

/* o INVENT.BIN: "PS2I", a versão 1, quantos (little-endian, como o EE) e os pares */
static unsigned char s_buf[12 + INV_MAX * 4] __attribute__((aligned(16)));

int Inv_Salvar(void)
{
    memcpy(s_buf, "PS2I", 4);
    unsigned int v = 1, n = (unsigned int)s_n;
    memcpy(s_buf + 4, &v, 4);
    memcpy(s_buf + 8, &n, 4);
    for (int i = 0; i < s_n; i++) {
        memcpy(s_buf + 12 + i * 4, &s_id[i], 2);
        memcpy(s_buf + 14 + i * 4, &s_qtd[i], 2);
    }
    int tam = 12 + s_n * 4;
    return Cartao_Salvar("INVENT.BIN", s_buf, tam) == tam;
}

/* lê o INVENT.BIN do cartão para o s_buf; devolve quantos itens (-1 = não tem ou não vale) */
static int LerCartao(void)
{
    int t = Cartao_Carregar("INVENT.BIN", s_buf, (int)sizeof s_buf);
    unsigned int v = 0, n = 0;
    if (t >= 12) {
        memcpy(&v, s_buf + 4, 4);
        memcpy(&n, s_buf + 8, 4);
    }
    if (t < 12 || memcmp(s_buf, "PS2I", 4) != 0 || v != 1 || n > INV_MAX || (int)(12 + n * 4) > t) return -1;
    return (int)n;
}

int Inv_Carregar(void)
{
    int n = LerCartao();
    if (n < 0) {
        Inv_Limpar();
        return 0;
    }
    s_n = n;
    for (int i = 0; i < s_n; i++) {
        memcpy(&s_id[i], s_buf + 12 + i * 4, 2);
        memcpy(&s_qtd[i], s_buf + 14 + i * 4, 2);
    }
    return 1;
}

int Inv_PrimeiroDoCartao(int *id, int *qtd)
{
    unsigned short a = 0, b = 0;
    if (LerCartao() < 1) return 0;
    memcpy(&a, s_buf + 12, 2);
    memcpy(&b, s_buf + 14, 2);
    *id = a;
    *qtd = b;
    return 1;
}

int Inv_Teste(char *msg, int max)
{
    unsigned short gid[INV_MAX], gqtd[INV_MAX];
    int gn = s_n;
    memcpy(gid, s_id, sizeof gid);
    memcpy(gqtd, s_qtd, sizeof gqtd);
    Inv_Limpar();
    int erros = 0;
    erros += !Inv_Adicionar(1, 3) || !Inv_Adicionar(7, 1) || !Inv_Adicionar(1, 2);
    erros += Inv_Qtd(1) != 5 || Inv_Qtd(7) != 1 || Inv_Qtd(2) != 0;
    erros += Inv_Adicionar(0, 1) || Inv_Adicionar(70000, 1) || Inv_Adicionar(3, 0);
    erros += Inv_Remover(1, 2) != 2 || Inv_Qtd(1) != 3;
    erros += Inv_Remover(7, 5) != 1 || Inv_Qtd(7) != 0 || Inv_Itens(0, 0, 0) != 1; /* o 7 acabou e saiu */
    Inv_Adicionar(9, 65000);
    Inv_Adicionar(9, 1000);
    erros += Inv_Qtd(9) != 65535;
    /* cheio */
    for (int k = 100; k < 100 + INV_MAX; k++) Inv_Adicionar(k, 1);
    int cheio = Inv_Itens(0, 0, 0);
    erros += cheio != INV_MAX || Inv_Adicionar(500, 1);
    /* o cartão: dois itens, grava, limpa, lê de volta */
    Inv_Limpar();
    Inv_Adicionar(4, 2);
    Inv_Adicionar(12, 30);
    int gravou = Inv_Salvar(), leu = 0, iguais = 0;
    if (gravou) {
        Inv_Limpar();
        leu = Inv_Carregar();
        int ids[4], qtds[4];
        iguais = Inv_Itens(ids, qtds, 4) == 2 && ids[0] == 4 && qtds[0] == 2 && ids[1] == 12 && qtds[1] == 30;
    }
    s_n = gn;
    memcpy(s_id, gid, sizeof gid);
    memcpy(s_qtd, gqtd, sizeof gqtd);
    snprintf(msg, (size_t)max, "somar, tirar e o limite de 65535 certos; cheio em %d; no cartao (INVENT.BIN): %s", cheio,
             !gravou ? "NAO gravou" : (!leu ? "gravou e NAO leu" : (iguais ? "gravado e lido igual" : "lido DIFERENTE")));
    return erros == 0 && gravou && leu && iguais;
}
