/* O rosto do personagem (N22): o piscar sozinho e a expressão devagar, na camada do morph (rosto.h) */
#include "rosto.h"
#include "personagem.h"
#include <stdio.h>
#include <string.h>

/* quem tem os alvos: o personagem do jogo, ou os de mentira do ROSTOTEST */
static int (*s_alvos)(void) = Personagem_Morphs;
static const char *(*s_nome)(int) = Personagem_MorphNome;
static void (*s_camada)(int, float) = Personagem_MorphCamada;

static int s_ligado, s_npisc, s_pisc[2], s_quadro = -1, s_alvos_vistos = -1;
static float s_intervalo = 4.0f, s_espera = 2.0f;
static unsigned s_semente = 12345u;
static float s_exp[PERS_MAX_MORPHS];
static struct { int i; float de, para, t, dur; } s_tr[ROSTO_EXPRESSOES];
static int s_ntr;

static int TemPiscar(const char *n)
{
    char b[32];
    int k = 0;
    for (; n && n[k] && k < 31; k++) b[k] = (char)(n[k] >= 'A' && n[k] <= 'Z' ? n[k] + 32 : n[k]);
    b[k] = 0;
    return strstr(b, "piscar") || strstr(b, "blink");
}

static void AcharAlvos(void)
{
    int n = s_alvos();
    s_alvos_vistos = n;
    s_npisc = 0;
    for (int i = 0; i < n && s_npisc < 2; i++)
        if (TemPiscar(s_nome(i))) s_pisc[s_npisc++] = i;
}

static float Sorteio(void) /* 0 a 1 */
{
    s_semente = s_semente * 1103515245u + 12345u;
    return (float)((s_semente >> 8) & 0xFFFF) / 65535.0f;
}

int Rosto_Piscar(int ligar, float intervalo)
{
    AcharAlvos();
    s_ligado = ligar && s_npisc > 0;
    s_intervalo = intervalo > 0.0f ? intervalo : 4.0f;
    s_espera = s_intervalo * (0.5f + Sorteio());
    s_quadro = -1;
    if (!s_ligado)
        for (int k = 0; k < s_npisc; k++) s_camada(s_pisc[k], s_exp[s_pisc[k]]);
    return s_npisc;
}

int Rosto_Expressao(int i, float peso, float segundos)
{
    if (i < 0 || i >= s_alvos() || i >= PERS_MAX_MORPHS) return 0;
    peso = peso < 0.0f ? 0.0f : (peso > 1.0f ? 1.0f : peso);
    int k = 0;
    while (k < s_ntr && s_tr[k].i != i) k++;
    if (k == s_ntr) {
        if (s_ntr == ROSTO_EXPRESSOES) k = 0; /* cheio: a mais velha termina já */
        else s_ntr++;
    }
    s_tr[k].i = i;
    s_tr[k].de = s_exp[i];
    s_tr[k].para = peso;
    s_tr[k].t = 0.0f;
    s_tr[k].dur = segundos > 0.0f ? segundos : 0.0f;
    if (s_tr[k].dur == 0.0f) {
        s_exp[i] = peso;
        s_tr[k] = s_tr[--s_ntr];
        s_camada(i, peso);
    }
    return 1;
}

/* a pálpebra no quadro q do piscar: desce em 3, fica 2, sobe em 4 (9 quadros); < 0 = aberta */
static float Palpebra(int q)
{
    if (q < 0 || q >= 9) return 0.0f;
    if (q < 3) return (float)(q + 1) / 3.0f;
    if (q < 5) return 1.0f;
    return 1.0f - (float)(q - 4) / 4.0f;
}

void Rosto_Quadro(float dt)
{
    if (s_alvos_vistos != s_alvos()) { /* o personagem trocou (ou carregou depois do ps2.piscar) */
        int ligado = s_ligado;
        AcharAlvos();
        s_ligado = ligado && s_npisc > 0;
        s_ntr = 0;
        memset(s_exp, 0, sizeof s_exp);
    }
    for (int k = 0; k < s_ntr;) {
        s_tr[k].t += dt;
        float f = s_tr[k].t >= s_tr[k].dur ? 1.0f : s_tr[k].t / s_tr[k].dur;
        int i = s_tr[k].i;
        s_exp[i] = s_tr[k].de + (s_tr[k].para - s_tr[k].de) * f;
        s_camada(i, s_exp[i]);
        if (f >= 1.0f) s_tr[k] = s_tr[--s_ntr];
        else k++;
    }
    if (!s_ligado) return;
    if (s_quadro < 0) {
        s_espera -= dt;
        if (s_espera > 0.0f) return;
        s_quadro = 0;
    }
    float p = Palpebra(s_quadro);
    for (int k = 0; k < s_npisc; k++) {
        int i = s_pisc[k];
        s_camada(i, p > s_exp[i] ? p : s_exp[i]);
    }
    if (++s_quadro >= 9) {
        s_quadro = -1;
        s_espera = s_intervalo * (0.5f + Sorteio());
    }
}

/* ------------------------------------------------------------------ ROSTOTEST */

static const char *const s_falsos[3] = { "eyeBlinkLeft", "eyeBlinkRight", "sorriso" };
static float s_falso_peso[3];
static int FalsosN(void) { return 3; }
static const char *FalsoNome(int i) { return i >= 0 && i < 3 ? s_falsos[i] : 0; }
static void FalsaCamada(int i, float p)
{
    if (i >= 0 && i < 3) s_falso_peso[i] = p;
}

int Rosto_Teste(char *msg, int max)
{
    /* guarda o estado do jogo e troca os alvos pelos de mentira */
    int (*a)(void) = s_alvos;
    const char *(*nm)(int) = s_nome;
    void (*cm)(int, float) = s_camada;
    int lig = s_ligado;
    float itv = s_intervalo;
    s_alvos = FalsosN;
    s_nome = FalsoNome;
    s_camada = FalsaCamada;
    s_alvos_vistos = -1;
    memset(s_falso_peso, 0, sizeof s_falso_peso);
    s_semente = 777u;
    int npisc = Rosto_Piscar(1, 1.0f);
    /* 10 s a 60 quadros: o intervalo de 0,5 a 1,5 s dá de 6 a 20 piscadas; cada uma sobe a 1 e volta a 0 em 9 quadros */
    int piscadas = 0, fechado = 0, maior_fechado = 0, iguais = 1, aberto_fim = 1;
    float antes = 0.0f;
    for (int q = 0; q < 600; q++) {
        Rosto_Quadro(1.0f / 60.0f);
        float p = s_falso_peso[0];
        iguais &= p == s_falso_peso[1];
        if (p > 0.0f && antes == 0.0f) piscadas++, fechado = 0;
        if (p > 0.0f && ++fechado > maior_fechado) maior_fechado = fechado;
        antes = p;
    }
    while (s_quadro >= 0) Rosto_Quadro(1.0f / 60.0f); /* termina a piscada em curso */
    aberto_fim = s_falso_peso[0] == 0.0f;
    /* a expressão: o sorriso a 0,8 em 0,5 s (30 quadros): 0,4 no meio, 0,8 no fim e fica; o piscar não mexe nele */
    Rosto_Expressao(2, 0.8f, 0.5f);
    for (int q = 0; q < 15; q++) Rosto_Quadro(1.0f / 60.0f);
    float meio = s_falso_peso[2];
    for (int q = 0; q < 45; q++) Rosto_Quadro(1.0f / 60.0f);
    float fim = s_falso_peso[2];
    int fora = !Rosto_Expressao(3, 1.0f, 0.0f);
    /* desligado: nada pisca em 10 s */
    Rosto_Piscar(0, 1.0f);
    int parado = 1;
    for (int q = 0; q < 600; q++) {
        Rosto_Quadro(1.0f / 60.0f);
        parado &= s_falso_peso[0] == 0.0f;
    }
    /* devolve o estado do jogo */
    s_alvos = a;
    s_nome = nm;
    s_camada = cm;
    s_ntr = 0;
    memset(s_exp, 0, sizeof s_exp);
    Rosto_Piscar(lig, itv);
    int ok = npisc == 2 && piscadas >= 6 && piscadas <= 20 && maior_fechado == 8 && iguais && aberto_fim &&
             meio > 0.38f && meio < 0.42f && fim > 0.799f && fim < 0.801f && fora && parado;
    snprintf(msg, (size_t)max,
             "%d alvos de piscar (os 2 olhos juntos: %s); %d piscadas em 10 s (6 a 20), cada uma %d quadros fechando (8), aberto no fim %s; o sorriso a 0.8 em 0.5 s: %.3f no meio e %.3f no fim; o alvo fora recusado %s; desligado parado %s; o personagem do jogo: %d alvos, %d de piscar",
             npisc, iguais ? "sim" : "NAO", piscadas, maior_fechado, aberto_fim ? "sim" : "NAO", (double)meio, (double)fim,
             fora ? "sim" : "NAO", parado ? "sim" : "NAO", s_alvos(), s_npisc);
    return ok;
}
