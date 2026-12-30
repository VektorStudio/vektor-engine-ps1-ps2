#include "idioma.h"

#include <stdio.h>
#include <string.h>

static const IdiomaTabela *s_tab[IDIOMA_MAX]; /* o 0 fica vazio: o português */
static int s_n = 1, s_atual;

unsigned int Idioma_Hash(const char *s)
{
    unsigned int h = 2166136261u;
    if (s)
        for (; *s; s++) h = (h ^ (unsigned char)*s) * 16777619u;
    return h;
}

int Idioma_Registrar(const IdiomaTabela *t)
{
    if (!t || s_n >= IDIOMA_MAX || t->n < 0 || (t->n > 0 && !t->pares)) return 0;
    for (int i = 1; i < t->n; i++)
        if (t->pares[i - 1].hash > t->pares[i].hash) return 0; /* a busca binária precisa da ordem */
    s_tab[s_n] = t;
    return s_n++;
}

void Idioma_Escolher(int id) { s_atual = id > 0 && id < s_n ? id : 0; }

int Idioma_Atual(void) { return s_atual; }

const char *Idioma_Nome(int id)
{
    if (id == 0) return "Português";
    if (id < 0 || id >= s_n || !s_tab[id]->nome) return "";
    return s_tab[id]->nome;
}

const char *Idioma_Texto(const char *s)
{
    if (!s || s_atual == 0) return s;
    const IdiomaTabela *t = s_tab[s_atual];
    unsigned int h = Idioma_Hash(s);
    int a = 0, b = t->n - 1;
    while (a <= b) {
        int m = (a + b) / 2;
        if (t->pares[m].hash == h) return t->pares[m].texto ? t->pares[m].texto : s;
        if (t->pares[m].hash < h) a = m + 1;
        else b = m - 1;
    }
    return s;
}

/* Tira os idiomas registrados (volta ao português só). */
static void Idioma_Limpar(void)
{
    s_n = 1;
    s_atual = 0;
}

int Idioma_Teste(char *msg, int max)
{
    /* o estado do jogo fica guardado: o teste registra as suas tabelas e devolve tudo como estava */
    const IdiomaTabela *antes[IDIOMA_MAX];
    int n_antes = s_n, atual_antes = s_atual;
    memcpy(antes, s_tab, sizeof antes);
    Idioma_Limpar();

    static IdiomaPar par[3];
    static const char *const pt[3] = { "Novo jogo", "Continuar", "Opções" }, *const en[3] = { "New game", "Continue", "Options" };
    for (int i = 0; i < 3; i++) {
        par[i].hash = Idioma_Hash(pt[i]);
        par[i].texto = en[i];
    }
    for (int a = 1; a < 3; a++)
        for (int b = a; b > 0 && par[b - 1].hash > par[b].hash; b--) {
            IdiomaPar x = par[b];
            par[b] = par[b - 1];
            par[b - 1] = x;
        }
    static const IdiomaTabela ingles = { "English", par, 3 };
    static IdiomaPar fora[2];
    fora[0].hash = 20u;
    fora[0].texto = "b";
    fora[1].hash = 10u;
    fora[1].texto = "a";
    static const IdiomaTabela errada = { "Errado", fora, 2 };

    int portugues = Idioma_Texto("Continuar") == (const char *)0 ? 0 : strcmp(Idioma_Texto("Continuar"), "Continuar") == 0;
    int id = Idioma_Registrar(&ingles);
    int recusou = Idioma_Registrar(&errada) == 0;
    Idioma_Escolher(id);
    const char *t1 = Idioma_Texto("Continuar"), *t2 = Idioma_Texto("Opções"), *t3 = Idioma_Texto("Sem tradução");
    int achou = strcmp(t1, "Continue") == 0 && strcmp(t2, "Options") == 0 && strcmp(t3, "Sem tradução") == 0;
    int nome = strcmp(Idioma_Nome(id), "English") == 0 && strcmp(Idioma_Nome(0), "Português") == 0 && Idioma_Nome(5)[0] == 0;
    Idioma_Escolher(6); /* não existe: volta ao português */
    int volta = Idioma_Atual() == 0 && strcmp(Idioma_Texto("Novo jogo"), "Novo jogo") == 0;
    int hash = Idioma_Hash("") == 2166136261u && Idioma_Hash("a") == 0xE40C292Cu;

    memcpy(s_tab, antes, sizeof antes);
    s_n = n_antes;
    s_atual = atual_antes;
    int ok = portugues && id == 1 && recusou && achou && nome && volta && hash;
    if (msg)
        snprintf(msg, (size_t)max, "portugues direto %d, idioma %d \"%s\" -> \"%s\" e \"%s\", sem par igual, nomes %d, fora de ordem recusada %d, numero errado volta %d, hash %d%s",
                 portugues, id, "Continuar", t1, t2, nome, recusou, volta, hash, ok ? "" : " falhou");
    return ok;
}
