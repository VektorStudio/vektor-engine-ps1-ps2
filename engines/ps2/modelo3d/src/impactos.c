#include "impactos.h"
#include "particulas.h"

#include <stdio.h>
#include <string.h>

typedef struct {
    const char *nome;
    int n;
    float velocidade, vida, tamanho, r, g, b;
} Preset;

/* (a quantidade e a velocidade com a força 1; a cor de 0 a 1, 1 = a cor cheia da textura do ponto) */
static const Preset P[IMPACTO_TIPOS] = {
    { "sangue", 18, 2.2f, 0.7f, 0.06f, 0.55f, 0.02f, 0.02f },
    { "faisca", 14, 5.0f, 0.25f, 0.03f, 1.0f, 0.9f, 0.5f },
    { "poeira", 10, 0.9f, 1.2f, 0.18f, 0.55f, 0.52f, 0.48f },
    { "respingo", 16, 2.6f, 0.5f, 0.05f, 0.6f, 0.75f, 1.0f },
    { "labareda", 20, 1.4f, 0.9f, 0.12f, 1.0f, 0.5f, 0.1f },
};

int Impacto_Tipo(const char *nome)
{
    if (!nome) return -1;
    for (int i = 0; i < IMPACTO_TIPOS; i++)
        if (strcmp(nome, P[i].nome) == 0) return i;
    return -1;
}

int Impacto_Criar(int tipo, float x, float y, float z, float forca)
{
    if (tipo < 0 || tipo >= IMPACTO_TIPOS) return 0;
    if (forca < 0.5f) forca = 0.5f;
    if (forca > 3.0f) forca = 3.0f;
    const Preset *p = &P[tipo];
    int n = (int)((float)p->n * forca + 0.5f);
    return Particulas_Explosao(x, y, z, n, p->velocidade * forca, p->vida, p->tamanho, p->r, p->g, p->b);
}

int Impacto_Teste(char *msg, int max)
{
    int ok = 1, menor = 1000;
    Particulas_Limpar();
    for (int i = 0; i < IMPACTO_TIPOS; i++) {
        int k = Impacto_Criar(i, 0.0f, 1.0f, 0.0f, 1.0f);
        if (k <= 0) ok = 0;
        if (k < menor) menor = k;
        Particulas_Limpar();
    }
    int um = Impacto_Criar(IMPACTO_SANGUE, 0.0f, 1.0f, 0.0f, 1.0f);
    Particulas_Limpar();
    int dois = Impacto_Criar(IMPACTO_SANGUE, 0.0f, 1.0f, 0.0f, 2.0f);
    Particulas_Limpar();
    int errado = Impacto_Criar(99, 0.0f, 1.0f, 0.0f, 1.0f) + (Impacto_Tipo("gelo") >= 0);
    if (dois <= um || errado != 0 || Impacto_Tipo("faisca") != IMPACTO_FAISCA) ok = 0;
    if (msg) snprintf(msg, (size_t)max, "%d tipos, o menor com %d particulas; sangue %d com a forca 1 e %d com a 2; tipo errado %d%s", IMPACTO_TIPOS, menor, um,
                      dois, errado, ok ? "" : " (falhou)");
    return ok;
}
