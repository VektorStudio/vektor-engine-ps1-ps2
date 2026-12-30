#include "sustos.h"

#include <stdio.h>

typedef struct {
    int usado, sala, gatilho, efeitos, som, marca;
    float entrar, x0, z0, x1, z1, tremor;
    int armado;
} Susto;

static Susto s_s[SUSTOS_MAX];
static int s_sala = -1;
static float s_tempo; /* segundos desde a entrada na sala */

int Sustos_Por(int sala, int gatilho, float entrar_s, float x0, float z0, float x1, float z1, int efeitos, int som, float tremor, int marca)
{
    if (gatilho != SUSTO_AO_ENTRAR && gatilho != SUSTO_AREA) return -1;
    for (int i = 0; i < SUSTOS_MAX; i++) {
        Susto *s = &s_s[i];
        if (s->usado) continue;
        s->usado = 1;
        s->sala = sala;
        s->gatilho = gatilho;
        s->entrar = entrar_s < 0.0f ? 0.0f : entrar_s;
        /* o retângulo em ordem, qualquer que seja o canto dado primeiro */
        s->x0 = x0 < x1 ? x0 : x1;
        s->x1 = x0 < x1 ? x1 : x0;
        s->z0 = z0 < z1 ? z0 : z1;
        s->z1 = z0 < z1 ? z1 : z0;
        s->efeitos = efeitos;
        s->som = som;
        s->tremor = tremor;
        s->marca = marca;
        s->armado = sala == s_sala; /* posto na sala em que o jogador já está: vale a partir de agora */
        return i;
    }
    return -1;
}

void Sustos_Limpar(void)
{
    for (int i = 0; i < SUSTOS_MAX; i++) s_s[i].usado = 0;
}

void Sustos_EntrarSala(int sala)
{
    s_sala = sala;
    s_tempo = 0.0f;
    for (int i = 0; i < SUSTOS_MAX; i++) s_s[i].armado = s_s[i].usado && s_s[i].sala == sala;
}

int Sustos_Quadro(float dt, float x, float z, int (*marca_ligada)(int), void (*ligar_marca)(int), SustoDisparo *out, int max)
{
    s_tempo += dt;
    int n = 0;
    for (int i = 0; i < SUSTOS_MAX && n < max; i++) {
        Susto *s = &s_s[i];
        if (!s->usado || !s->armado || s->sala != s_sala) continue;
        int dispara = s->gatilho == SUSTO_AO_ENTRAR ? s_tempo >= s->entrar : (x >= s->x0 && x <= s->x1 && z >= s->z0 && z <= s->z1);
        if (!dispara) continue;
        s->armado = 0;
        if (s->marca > 0 && marca_ligada) {
            if (marca_ligada(s->marca)) continue; /* já disparou numa outra vez do jogo */
            if (ligar_marca) ligar_marca(s->marca);
        }
        if (out) {
            out[n].indice = i;
            out[n].tipo_efeitos = s->efeitos;
            out[n].som = s->som;
            out[n].tremor = s->tremor;
        }
        n++;
    }
    return n;
}

/* as marcas de mentira do teste */
static int s_marcas_teste[8];
static int MarcaTeste(int m) { return m > 0 && m < 8 && s_marcas_teste[m]; }
static void LigarTeste(int m)
{
    if (m > 0 && m < 8) s_marcas_teste[m] = 1;
}

int Sustos_Teste(char *msg, int max)
{
    Susto antes[SUSTOS_MAX];
    int sala_antes = s_sala;
    float tempo_antes = s_tempo;
    for (int i = 0; i < SUSTOS_MAX; i++) antes[i] = s_s[i];
    Sustos_Limpar();
    for (int i = 0; i < 8; i++) s_marcas_teste[i] = 0;

    const float dt = 1.0f / 60.0f;
    SustoDisparo d[4];
    int a = Sustos_Por(10, SUSTO_AO_ENTRAR, 1.0f, 0, 0, 0, 0, SUSTO_SOM | SUSTO_CLARAO, 3, 0.0f, 0);
    int b = Sustos_Por(10, SUSTO_AREA, 0.0f, 4.0f, 4.0f, 2.0f, 2.0f, SUSTO_TREMOR, -1, 0.6f, 0); /* cantos trocados */
    int c = Sustos_Por(20, SUSTO_AO_ENTRAR, 0.0f, 0, 0, 0, 0, SUSTO_VIBRAR, -1, 0.0f, 5);
    int errado = Sustos_Por(10, 7, 0.0f, 0, 0, 0, 0, 0, -1, 0.0f, 0) == -1;

    /* sala 10, o jogador parado longe da área: o de entrar dispara em 1 s (no quadro 60), só ele e só uma vez */
    Sustos_EntrarSala(10);
    int quadro_a = -1, disparos = 0, efeitos_a = 0;
    for (int q = 1; q <= 120; q++) {
        int n = Sustos_Quadro(dt, 0.0f, 0.0f, MarcaTeste, LigarTeste, d, 4);
        if (n > 0 && quadro_a < 0) {
            quadro_a = q;
            efeitos_a = d[0].tipo_efeitos;
        }
        disparos += n;
    }
    int entrar = quadro_a >= 59 && quadro_a <= 61 && disparos == 1 && efeitos_a == (SUSTO_SOM | SUSTO_CLARAO);
    /* pisa na área: o tremor */
    int na = Sustos_Quadro(dt, 3.0f, 3.0f, MarcaTeste, LigarTeste, d, 4);
    int area = na == 1 && d[0].indice == b && d[0].tremor > 0.5f && Sustos_Quadro(dt, 3.0f, 3.0f, MarcaTeste, LigarTeste, d, 4) == 0;
    /* a sala 20 com a marca: dispara na primeira entrada e não na segunda */
    Sustos_EntrarSala(20);
    int m1 = Sustos_Quadro(dt, 0.0f, 0.0f, MarcaTeste, LigarTeste, d, 4);
    Sustos_EntrarSala(10);
    Sustos_EntrarSala(20);
    int m2 = Sustos_Quadro(dt, 0.0f, 0.0f, MarcaTeste, LigarTeste, d, 4);
    int marca = m1 == 1 && m2 == 0 && s_marcas_teste[5] == 1;
    /* de volta à sala 10: rearma */
    Sustos_EntrarSala(10);
    int volta = 0;
    for (int q = 0; q < 70; q++) volta += Sustos_Quadro(dt, 0.0f, 0.0f, MarcaTeste, LigarTeste, d, 4);

    for (int i = 0; i < SUSTOS_MAX; i++) s_s[i] = antes[i];
    s_sala = sala_antes;
    s_tempo = tempo_antes;
    int ok = a >= 0 && b >= 0 && c >= 0 && errado && entrar && area && marca && volta == 1;
    if (msg)
        snprintf(msg, (size_t)max, "ao entrar no quadro %d (%d disparo), area %d, marca uma vez %d (%d e %d), rearma na volta %d, gatilho errado recusado %d%s", quadro_a,
                 disparos, area, marca, m1, m2, volta, errado, ok ? "" : " falhou");
    return ok;
}
