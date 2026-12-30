#include "dados.h"
#include "disco.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define DADOS_LIDOS 16

static struct {
    char nome[32];
    int tam;
    unsigned char *bytes;
} s_lidos[DADOS_LIDOS];
static int s_n_lidos;

static int Igual(const char *a, const char *b)
{
    for (; *a && *b; a++, b++) {
        char x = *a >= 'a' && *a <= 'z' ? (char)(*a - 32) : *a, y = *b >= 'a' && *b <= 'z' ? (char)(*b - 32) : *b;
        if (x != y) return 0;
    }
    return *a == *b;
}

const unsigned char *Dados_Ler(const char *nome, int *tam)
{
    if (!nome || !*nome || strlen(nome) >= 32 || strchr(nome, '/') || strchr(nome, '\\')) return 0;
    for (int k = 0; k < g_DadosIaCount; k++)
        if (Igual(g_DadosIa[k].nome, nome)) {
            if (tam) *tam = g_DadosIa[k].tam;
            return g_DadosIa[k].bytes;
        }
    for (int k = 0; k < s_n_lidos; k++)
        if (Igual(s_lidos[k].nome, nome)) {
            if (tam) *tam = s_lidos[k].tam;
            return s_lidos[k].bytes;
        }
#ifdef PS2_ASSETS_DISCO
    /* do disco (ou da pasta do ELF): DADOS/<NOME> */
    if (s_n_lidos >= DADOS_LIDOS) return 0;
    char c[48];
    snprintf(c, sizeof c, "DADOS/%s", nome);
    int t = Disco_Tamanho(c);
    if (t <= 0) return 0;
    unsigned char *b = (unsigned char *)malloc((size_t)t);
    if (!b) return 0;
    if (Disco_Ler(c, b, t) != t) {
        free(b);
        return 0;
    }
    snprintf(s_lidos[s_n_lidos].nome, sizeof s_lidos[s_n_lidos].nome, "%s", nome);
    s_lidos[s_n_lidos].tam = t;
    s_lidos[s_n_lidos].bytes = b;
    s_n_lidos++;
    if (tam) *tam = t;
    return b;
#else
    return 0;
#endif
}

int Dados_Teste(char *msg, int max)
{
    if (g_DadosIaCount <= 0) {
        snprintf(msg, (size_t)max, "o projeto nao tem a pasta dados/ (ou os dados vem do disco)");
        return -1;
    }
    char baixo[32];
    snprintf(baixo, sizeof baixo, "%s", g_DadosIa[0].nome);
    for (char *c = baixo; *c; c++)
        if (*c >= 'A' && *c <= 'Z') *c = (char)(*c + 32);
    int t1 = 0, t2 = 0;
    const unsigned char *a = Dados_Ler(g_DadosIa[0].nome, &t1), *b = Dados_Ler(baixo, &t2);
    int nada = Dados_Ler("NAOEXISTE.BIN", 0) == 0 && Dados_Ler("../X", 0) == 0;
    int ok = a && a == b && t1 == g_DadosIa[0].tam && t2 == t1 && nada;
    snprintf(msg, (size_t)max, "%d arquivo(s) de dados no ELF; %s (%d bytes) achado pelo nome e em minusculas; o que nao existe recusado: %d",
             g_DadosIaCount, g_DadosIa[0].nome, t1, nada);
    return ok;
}
