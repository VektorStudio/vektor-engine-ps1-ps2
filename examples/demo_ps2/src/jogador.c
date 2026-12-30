#include "jogador.h"

#include <stdio.h>

float (*g_JogadorChao)(float x, float z);
float g_JogadorVelocidade = JOG_VELOCIDADE;
float g_JogadorDegrau;

float Jogador_Degrau(float d)
{
    if (d >= 0.0f) g_JogadorDegrau = d > JOG_DEGRAU_MAX ? JOG_DEGRAU_MAX : d;
    return g_JogadorDegrau;
}

float Jogador_Velocidade(float v)
{
    if (v >= 0.0f) g_JogadorVelocidade = v > JOG_CORRER ? JOG_CORRER : v;
    return g_JogadorVelocidade;
}

void Jogador_Iniciar(Jogador *j, float x, float y, float z)
{
    j->x = x;
    j->y = y;
    j->z = z;
    j->vy = 0.0f;
    j->no_chao = 1;
    j->na_agua = j->submerso = 0;
    j->folego = 1.0f;
}

float (*g_JogadorAgua)(float x, float z);

/* o corpo está na altura da caixa: os pés abaixo do topo (menos 1 cm) e a cabeça acima da base */
static int NaAltura(const Jogador *j, const Caixa *c) { return j->y < c->max[1] - 0.01f && j->y + JOG_ALTURA > c->min[1]; }

/* o corpo está por cima/dentro da caixa em X e Z; encostar (até JOG_FOLGA) não conta: depois de empurrado para fora o
 * corpo fica encostado, e o arredondamento do float não pode fazê-lo "entrar" de novo */
static int DentroXZ(float x, float z, const Caixa *c)
{
    return x + JOG_RAIO > c->min[0] + JOG_FOLGA && x - JOG_RAIO < c->max[0] - JOG_FOLGA && z + JOG_RAIO > c->min[2] + JOG_FOLGA &&
           z - JOG_RAIO < c->max[2] - JOG_FOLGA;
}

/* R3: o jogador no chão sobe na caixa c que o bloqueou? O topo até g_JogadorDegrau acima dos pés, e o corpo cabe com os
 * pés no topo: com a mesma regra da colisão (NaAltura e DentroXZ), nenhuma caixa ocupa o corpo nessa altura (um teto baixo
 * ou uma parede mais alta logo atrás recusam). Subindo, os pés vão para o topo e o passo segue. */
static int SubirDegrau(Jogador *j, const Caixa *c, const Caixa *caixas, int n)
{
    if (g_JogadorDegrau <= 0.0f || !j->no_chao) return 0;
    float subida = c->max[1] - j->y;
    if (subida <= 0.0f || subida > g_JogadorDegrau) return 0;
    Jogador em_cima = *j;
    em_cima.y = c->max[1];
    for (int k = 0; k < n; k++)
        if (NaAltura(&em_cima, &caixas[k]) && DentroXZ(em_cima.x, em_cima.z, &caixas[k])) return 0;
    j->y = c->max[1];
    j->vy = 0.0f;
    return 1;
}

void Jogador_Passo(Jogador *j, const Caixa *caixas, int n, float dx, float dz, int pular)
{
    float passo = g_JogadorVelocidade * JOG_DT;
    /* AQ10: o quanto os pés estão abaixo da superfície no começo do passo (na água o passo fica mais lento e o pulo, na
     * água funda, vira o mergulho) */
    float imersao0 = g_JogadorAgua ? g_JogadorAgua(j->x, j->z) - j->y : -1.0f;
    int mergulhar = 0;
    if (imersao0 > 0.0f) {
        float f = imersao0 / JOG_BOIA;
        passo *= 1.0f - 0.5f * (f > 1.0f ? 1.0f : f);
        if (imersao0 > 0.6f) {
            mergulhar = pular;
            pular = 0;
        }
    }
    /* X */
    j->x += dx * passo;
    for (int i = 0; i < n && dx != 0.0f; i++) {
        const Caixa *c = &caixas[i];
        if (!NaAltura(j, c) || !DentroXZ(j->x, j->z, c)) continue;
        if (SubirDegrau(j, c, caixas, n)) continue;
        j->x = dx > 0.0f ? c->min[0] - JOG_RAIO : c->max[0] + JOG_RAIO;
    }
    /* Z */
    j->z += dz * passo;
    for (int i = 0; i < n && dz != 0.0f; i++) {
        const Caixa *c = &caixas[i];
        if (!NaAltura(j, c) || !DentroXZ(j->x, j->z, c)) continue;
        if (SubirDegrau(j, c, caixas, n)) continue;
        j->z = dz > 0.0f ? c->min[2] - JOG_RAIO : c->max[2] + JOG_RAIO;
    }
    /* pulo e gravidade */
    if (pular && j->no_chao) j->vy = JOG_PULO;
    float antes = j->y;
    j->vy -= JOG_G * JOG_DT;
    /* AQ10: o empuxo, o mergulho e a resistência da água */
    float sup = g_JogadorAgua ? g_JogadorAgua(j->x, j->z) : JOG_SEM_AGUA, imersao = sup - j->y;
    if (imersao > 0.0f) {
        float emp = imersao / JOG_BOIA;
        if (emp > 1.6f) emp = 1.6f;
        j->vy += JOG_G * JOG_DT * emp;
        if (mergulhar) j->vy -= 1.5f * JOG_G * JOG_DT;
        j->vy -= j->vy * 3.0f * JOG_DT;
    }
    j->y += j->vy * JOG_DT;
    float chao = g_JogadorChao ? g_JogadorChao(j->x, j->z) : 0.0f;
    for (int i = 0; i < n; i++) {
        const Caixa *c = &caixas[i];
        if (DentroXZ(j->x, j->z, c) && c->max[1] <= antes + 0.01f && c->max[1] > chao) chao = c->max[1];
    }
    if (j->y <= chao) {
        j->y = chao;
        j->vy = 0.0f;
        j->no_chao = 1;
    } else {
        j->no_chao = 0;
    }
    /* AQ10: o estado na água e o fôlego */
    if (g_JogadorAgua) {
        imersao = g_JogadorAgua(j->x, j->z) - j->y;
        j->na_agua = imersao > 0.05f;
        j->submerso = imersao > JOG_ALTURA - 0.15f;
        j->folego += j->submerso ? -JOG_DT / JOG_FOLEGO_S : JOG_DT / 3.0f;
        j->folego = j->folego < 0.0f ? 0.0f : j->folego > 1.0f ? 1.0f : j->folego;
    } else {
        j->na_agua = j->submerso = 0;
        j->folego = 1.0f;
    }
}

/* ------------------------------------------------------------------ AGUATEST do jogador (AQ10) */

static float s_teste_nivel, s_teste_amp, s_teste_t;
static float AguaDeTeste(float x, float z)
{
    (void)z;
    /* a onda de teste: 15 cm de amplitude, um ciclo a cada 2 s, a fase pelo x */
    float u = s_teste_t * 3.14159265f + x;
    float s = u - (float)(int)(u / 6.2831853f) * 6.2831853f - 3.14159265f; /* em [-pi, pi) */
    float sen = s * (1.27323954f - 0.40528473f * (s < 0.0f ? -s : s));     /* o seno de parábola */
    return s_teste_nivel + s_teste_amp * -sen;
}

int Jogador_TesteAgua(char *msg, int max)
{
    /* um mar de 4 m de fundo sobre o chão em y = 0: o jogador cai nele, boia, mergulha 3 s segurando o botão, solta e
     * volta; depois fica 20 s embaixo (segurando) e o fôlego acaba */
    float (*antes)(float, float) = g_JogadorAgua, vel = g_JogadorVelocidade;
    g_JogadorAgua = AguaDeTeste;
    g_JogadorVelocidade = JOG_VELOCIDADE;
    s_teste_nivel = 4.0f;
    s_teste_amp = 0.15f;
    s_teste_t = 0.0f;
    Jogador j;
    Jogador_Iniciar(&j, 0.0f, 6.0f, 0.0f);
    /* 1. cai, assenta e boia: nos últimos 2 s, a distância dos pés à superfície e o quanto o corpo sobe e desce */
    float dmin = 99.0f, dmax = -99.0f, ymin = 99.0f, ymax = -99.0f;
    for (int q = 0; q < 600; q++) {
        s_teste_t = (float)q * JOG_DT;
        Jogador_Passo(&j, 0, 0, 0.0f, 0.0f, 0);
        if (q >= 480) {
            float d = AguaDeTeste(j.x, j.z) - j.y;
            dmin = d < dmin ? d : dmin;
            dmax = d > dmax ? d : dmax;
            ymin = j.y < ymin ? j.y : ymin;
            ymax = j.y > ymax ? j.y : ymax;
        }
    }
    int boia = dmin > JOG_BOIA - 0.35f && dmax < JOG_BOIA + 0.35f && !j.submerso && ymax - ymin > 0.1f;
    /* 2. mergulha 3 s segurando o botão: chega ao fundo */
    for (int q = 0; q < 180; q++) Jogador_Passo(&j, 0, 0, 0.0f, 0.0f, 1);
    float fundo = j.y;
    int afundou = fundo < 0.05f && j.submerso;
    /* 3. solta: em 4 s volta a boiar */
    for (int q = 0; q < 240; q++) Jogador_Passo(&j, 0, 0, 0.0f, 0.0f, 0);
    float volta = s_teste_nivel - j.y;
    int voltou = !j.submerso && volta > JOG_BOIA - 0.4f && volta < JOG_BOIA + 0.4f;
    float folego_volta = j.folego;
    /* 4. 20 s embaixo: o fôlego acaba (15 s) */
    for (int q = 0; q < 1200; q++) Jogador_Passo(&j, 0, 0, 0.0f, 0.0f, 1);
    int afoga = j.folego <= 0.0f && j.submerso;
    float folego_fim = j.folego;
    /* 5. andando na água rasa (0,5 m) o passo é mais lento: em 1 s anda menos de 3 m */
    s_teste_nivel = 0.5f;
    s_teste_amp = 0.0f;
    Jogador_Iniciar(&j, 0.0f, 0.0f, 0.0f);
    for (int q = 0; q < 60; q++) Jogador_Passo(&j, 0, 0, 1.0f, 0.0f, 0);
    int lento = j.x > 1.5f && j.x < 2.9f && j.na_agua && !j.submerso;
    g_JogadorAgua = antes;
    g_JogadorVelocidade = vel;
    snprintf(msg, (size_t)max,
             "boia com os pes %.2f a %.2f m abaixo da superficie (alvo %.2f), subindo e descendo %.2f m; mergulhou ate %.2f m (o fundo 0); "
             "soltou e voltou a %.2f m (folego %.2f); 20 s embaixo: folego %.2f; na agua rasa andou %.2f m em 1 s",
             (double)dmin, (double)dmax, (double)JOG_BOIA, (double)(ymax - ymin), (double)fundo, (double)volta, (double)folego_volta,
             (double)folego_fim, (double)j.x);
    return boia && afundou && voltou && afoga && lento;
}

/* ------------------------------------------------------------------ DEGRAUTEST */

/* anda +X por 50 quadros (2,5 m a 3 m/s, ainda em cima do 3º degrau, que vai até x = 4) numa escada de 3 degraus de 0,3 m (de x = 1 a 4, cada um 0,4 m mais para
 * dentro), com o degrau dado; teto: uma caixa de 1,2 m a 3 m de altura sobre o 2º degrau */
static void Escada(float degrau, int teto, float *x, float *y)
{
    Caixa c[4];
    int n = 0;
    for (int k = 0; k < 3; k++) {
        c[n].min[0] = 1.0f + 0.4f * (float)k;
        c[n].max[0] = 4.0f;
        c[n].min[1] = 0.0f;
        c[n].max[1] = 0.3f * (float)(k + 1);
        c[n].min[2] = -1.0f;
        c[n].max[2] = 1.0f;
        n++;
    }
    if (teto) {
        c[n].min[0] = 1.4f;
        c[n].max[0] = 4.0f;
        c[n].min[1] = 1.2f;
        c[n].max[1] = 3.0f;
        c[n].min[2] = -1.0f;
        c[n].max[2] = 1.0f;
        n++;
    }
    float antes = g_JogadorDegrau, vel = g_JogadorVelocidade;
    Jogador_Degrau(degrau);
    g_JogadorVelocidade = JOG_VELOCIDADE;
    Jogador j;
    Jogador_Iniciar(&j, 0.0f, 0.0f, 0.0f);
    for (int q = 0; q < 50; q++) Jogador_Passo(&j, c, n, 1.0f, 0.0f, 0);
    *x = j.x;
    *y = j.y;
    g_JogadorDegrau = antes;
    g_JogadorVelocidade = vel;
}

int Jogador_TesteDegrau(char *msg, int max)
{
    float x35, y35, x0, y0, x20, y20, xt, yt;
    Escada(0.35f, 0, &x35, &y35);
    Escada(0.0f, 0, &x0, &y0);
    Escada(0.2f, 0, &x20, &y20);
    Escada(0.35f, 1, &xt, &yt);
    /* subiu os 3 (no alto, 0,9 m, e passou do 3º degrau, que começa em 1,8); desligado e com 0,2 m parou na face do 1º
     * (x = 1 - 0,3); com o teto, subiu o 1º e parou na face do 2º (o corpo de 1,7 m não cabe sob o teto de 1,2 m) */
    int sobe = y35 > 0.899f && y35 < 0.901f && x35 > 2.2f;
    int para0 = y0 == 0.0f && x0 > 0.699f && x0 < 0.701f;
    int para20 = y20 == 0.0f && x20 > 0.699f && x20 < 0.701f;
    int teto = yt > 0.299f && yt < 0.301f && xt > 1.099f && xt < 1.101f;
    snprintf(msg, (size_t)max, "degrau 0,35 m: x %.3f y %.3f (subiu os 3 degraus de 0,3 m andando: %s); desligado: x %.3f y %.3f; 0,2 m: x %.3f y %.3f (param na face: %s, %s); teto a 1,2 m: x %.3f y %.3f (parou no 1o: %s)",
             (double)x35, (double)y35, sobe ? "sim" : "NAO", (double)x0, (double)y0, (double)x20, (double)y20, para0 ? "sim" : "NAO",
             para20 ? "sim" : "NAO", (double)xt, (double)yt, teto ? "sim" : "NAO");
    return sobe && para0 && para20 && teto;
}
