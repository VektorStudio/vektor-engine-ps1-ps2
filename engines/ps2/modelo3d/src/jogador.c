#include "jogador.h"

#include <stdio.h>
#include <math.h>
#include <string.h>

float (*g_JogadorChao)(float x, float z);
float g_JogadorVelocidade = JOG_VELOCIDADE;
float g_JogadorDegrau;
float g_JogadorGravidade = JOG_G, g_JogadorPulo = JOG_PULO, g_JogadorFolego = JOG_FOLEGO_S;

/* CP1: o bloco dos parâmetros (jogador.h). Só ponteiros para dentro do bloco (ele fica no ELF): nada copiado */
static const unsigned char *s_pb;
static unsigned int s_pn, s_ps;

static unsigned int Le16(const unsigned char *p) { return (unsigned int)p[0] | ((unsigned int)p[1] << 8); }
static float LeF32(const unsigned char *p)
{
    union { unsigned int u; float f; } v;
    v.u = (unsigned int)p[0] | ((unsigned int)p[1] << 8) | ((unsigned int)p[2] << 16) | ((unsigned int)p[3] << 24);
    return v.f;
}

int Jogador_ParamBloco(const unsigned char *b, unsigned int n)
{
    s_pb = 0;
    s_pn = s_ps = 0;
    if (!b || n < 12 || b[0] != 'P' || b[1] != 'R' || b[2] != 'M' || b[3] != '1' || Le16(b + 4) != 1 || Le16(b + 10) != 1) return 0;
    unsigned int np = Le16(b + 6), ns = Le16(b + 8);
    if (n < 12u + np * 2u + (ns + 1u) * np * 4u + ns * 16u) return 0;
    s_pb = b;
    s_pn = np;
    s_ps = ns;
    return 1;
}

void Jogador_ParamSala(const char *sala)
{
    if (!s_pb) return;
    const unsigned char *ids = s_pb + 12, *tab = ids + s_pn * 2u, *nomes = tab + (s_ps + 1u) * s_pn * 4u;
    const unsigned char *val = tab; /* a global */
    for (unsigned int s = 0; sala && s < s_ps; s++)
        if (strncmp((const char *)nomes + s * 16u, sala, 16) == 0) {
            val = tab + (s + 1u) * s_pn * 4u;
            break;
        }
    for (unsigned int i = 0; i < s_pn; i++) {
        float v = LeF32(val + i * 4u);
        switch (Le16(ids + i * 2u)) {
        case 1: g_JogadorGravidade = v; break;
        case 3: Jogador_Degrau(v); break;
        case 5: g_JogadorPulo = v; break;
        case 7: Jogador_Velocidade(v); break;
        case 8: g_JogadorFolego = v > 0.0f ? v : JOG_FOLEGO_S; break;
        default: break; /* 6, o raio: fica o JOG_RAIO (a colisão do corpo é feita com a constante) */
        }
    }
}

/* PARAMTEST (CP1): um bloco montado aqui como o Studio grava (a gravidade e o pulo; a sala "sala_b" muda os dois): a
 * global vale na sala sem tabela, a sala_b sobrepõe, um bloco do PS1 (inteiros) é recusado; tudo volta ao padrão no fim */
int Jogador_ParamTeste(char *msg, int max)
{
    static unsigned char b[12 + 4 + 8 + 8 + 16];
    static const unsigned char cab[16] = { 'P', 'R', 'M', '1', 1, 0, 2, 0, 1, 0, 1, 0, 1, 0, 5, 0 };
    const float v[4] = { 9.8f, 4.0f, 20.0f, 6.0f };
    memcpy(b, cab, sizeof cab);
    memcpy(b + 16, v, sizeof v); /* o EE é little-endian como o bloco */
    memset(b + 32, 0, 16);
    memcpy(b + 32, "sala_b", 6);
    int leu = Jogador_ParamBloco(b, sizeof b);
    Jogador_ParamSala("sala_b");
    int sala = g_JogadorGravidade == 20.0f && g_JogadorPulo == 6.0f;
    Jogador_ParamSala("outra");
    int global = g_JogadorGravidade == 9.8f && g_JogadorPulo == 4.0f;
    b[10] = 0; /* inteiros: o bloco do PS1 */
    int recusou = !Jogador_ParamBloco(b, sizeof b);
    Jogador_ParamSala("sala_b");
    int parado = g_JogadorGravidade == 9.8f; /* sem bloco, nada muda */
    g_JogadorGravidade = JOG_G;
    g_JogadorPulo = JOG_PULO;
    g_JogadorFolego = JOG_FOLEGO_S;
    snprintf(msg, (size_t)max, "leu=%d sala_b=%d global=%d recusou_ps1=%d sem_bloco_parado=%d", leu, sala, global, recusou, parado);
    return leu && sala && global && recusou && parado;
}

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

/* F22: o corpo é um círculo de JOG_RAIO no chão. O ponto da caixa (em X e Z) mais perto do centro. */
static void MaisPerto(float x, float z, const Caixa *c, float *px, float *pz)
{
    *px = x < c->min[0] ? c->min[0] : (x > c->max[0] ? c->max[0] : x);
    *pz = z < c->min[2] ? c->min[2] : (z > c->max[2] ? c->max[2] : z);
}

/* MJ5: a altura do topo sob o corpo: a caixa comum é chata; na rampa, o ponto mais alto sob o círculo (a borda do lado
 * que sobe), que leva os pés à altura do patamar no alto da rampa */
static float Topo(const Caixa *c, float x, float z)
{
    if (c->rampa == JOG_RAMPA_NADA) return c->max[1];
    if (c->rampa == JOG_RAMPA_MAIS_X) x += JOG_RAIO;
    else if (c->rampa == JOG_RAMPA_MENOS_X) x -= JOG_RAIO;
    else if (c->rampa == JOG_RAMPA_MAIS_Z) z += JOG_RAIO;
    else z -= JOG_RAIO;
    float px, pz, t;
    MaisPerto(x, z, c, &px, &pz);
    if (c->rampa <= JOG_RAMPA_MENOS_X) {
        float l = c->max[0] - c->min[0];
        t = l > 0.0f ? (px - c->min[0]) / l : 1.0f;
    } else {
        float l = c->max[2] - c->min[2];
        t = l > 0.0f ? (pz - c->min[2]) / l : 1.0f;
    }
    if (c->rampa == JOG_RAMPA_MENOS_X || c->rampa == JOG_RAMPA_MENOS_Z) t = 1.0f - t;
    return c->min[1] + t * (c->max[1] - c->min[1]);
}

/* o corpo está na altura da caixa: os pés abaixo do topo (menos 1 cm) e a cabeça acima da base */
static int NaAltura(const Jogador *j, const Caixa *c) { return j->y < Topo(c, j->x, j->z) - 0.01f && j->y + JOG_ALTURA > c->min[1]; }

/* o círculo está por cima/dentro da caixa em X e Z; encostar (até JOG_FOLGA) não conta: depois de empurrado para fora o
 * corpo fica encostado, e o arredondamento do float não pode fazê-lo "entrar" de novo */
static int DentroXZ(float x, float z, const Caixa *c)
{
    float px, pz, r = JOG_RAIO - JOG_FOLGA;
    MaisPerto(x, z, c, &px, &pz);
    return (x - px) * (x - px) + (z - pz) * (z - pz) < r * r;
}

/* F22: empurra o centro para fora da caixa pelo ponto mais perto (desliza na parede e contorna a quina); com o centro
 * dentro da caixa (a distância 0), pelo lado de menor penetração, como o PS1 */
static void Empurrar(Jogador *j, const Caixa *c)
{
    float px, pz;
    MaisPerto(j->x, j->z, c, &px, &pz);
    float ex = j->x - px, ez = j->z - pz, d2 = ex * ex + ez * ez;
    if (d2 > 1e-10f) {
        float k = JOG_RAIO / sqrtf(d2);
        j->x = px + ex * k;
        j->z = pz + ez * k;
        return;
    }
    float e[4] = { j->x - c->min[0], c->max[0] - j->x, j->z - c->min[2], c->max[2] - j->z };
    int lado = 0;
    for (int i = 1; i < 4; i++)
        if (e[i] < e[lado]) lado = i;
    if (lado == 0) j->x = c->min[0] - JOG_RAIO;
    else if (lado == 1) j->x = c->max[0] + JOG_RAIO;
    else if (lado == 2) j->z = c->min[2] - JOG_RAIO;
    else j->z = c->max[2] + JOG_RAIO;
}

/* R3: o jogador no chão sobe na caixa c que o bloqueou? O topo até g_JogadorDegrau acima dos pés, e o corpo cabe com os
 * pés no topo: com a mesma regra da colisão (NaAltura e DentroXZ), nenhuma caixa ocupa o corpo nessa altura (um teto baixo
 * ou uma parede mais alta logo atrás recusam). Subindo, os pés vão para o topo e o passo segue. */
static int SubirDegrau(Jogador *j, const Caixa *c, const Caixa *caixas, int n)
{
    /* MJ5: na rampa o passo sobe pouco a cada quadro (até JOG_RAMPA_PASSO, cerca de 60° a 3 m/s), mesmo sem o degrau */
    float limite = c->rampa != JOG_RAMPA_NADA && g_JogadorDegrau < JOG_RAMPA_PASSO ? JOG_RAMPA_PASSO : g_JogadorDegrau;
    if (limite <= 0.0f || !j->no_chao) return 0;
    float topo = Topo(c, j->x, j->z), subida = topo - j->y;
    if (subida <= 0.0f || subida > limite) return 0;
    Jogador em_cima = *j;
    em_cima.y = topo;
    for (int k = 0; k < n; k++)
        if (NaAltura(&em_cima, &caixas[k]) && DentroXZ(em_cima.x, em_cima.z, &caixas[k])) return 0;
    j->y = topo;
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
    /* F22: o passo inteiro e o círculo empurrado para fora de cada caixa que ele toca (até 3 voltas: entre duas caixas o
     * empurrão de uma pode pôr na outra) */
    j->x += dx * passo;
    j->z += dz * passo;
    for (int volta = 0; volta < 3 && (dx != 0.0f || dz != 0.0f); volta++) {
        int bateu = 0;
        for (int i = 0; i < n; i++) {
            const Caixa *c = &caixas[i];
            if (!NaAltura(j, c) || !DentroXZ(j->x, j->z, c)) continue;
            if (SubirDegrau(j, c, caixas, n)) continue;
            Empurrar(j, c);
            bateu = 1;
        }
        if (!bateu) break;
    }
    /* pulo e gravidade */
    if (pular && j->no_chao) j->vy = g_JogadorPulo;
    float antes = j->y;
    j->vy -= g_JogadorGravidade * JOG_DT;
    /* AQ10: o empuxo, o mergulho e a resistência da água */
    float sup = g_JogadorAgua ? g_JogadorAgua(j->x, j->z) : JOG_SEM_AGUA, imersao = sup - j->y;
    if (imersao > 0.0f) {
        float emp = imersao / JOG_BOIA;
        if (emp > 1.6f) emp = 1.6f;
        j->vy += g_JogadorGravidade * JOG_DT * emp;
        if (mergulhar) j->vy -= 1.5f * g_JogadorGravidade * JOG_DT;
        j->vy -= j->vy * 3.0f * JOG_DT;
    }
    j->y += j->vy * JOG_DT;
    float chao = g_JogadorChao ? g_JogadorChao(j->x, j->z) : 0.0f;
    int na_rampa = 0;
    for (int i = 0; i < n; i++) {
        const Caixa *c = &caixas[i];
        float topo = Topo(c, j->x, j->z);
        if (DentroXZ(j->x, j->z, c) && topo <= antes + 0.01f && (topo > chao || (c->rampa != JOG_RAMPA_NADA && topo >= chao))) {
            chao = topo;
            na_rampa = c->rampa != JOG_RAMPA_NADA;
        }
    }
    /* MJ5: descendo a rampa andando, os pés ficam nela (sem isso o passo sai no ar e o jogador desce aos saltos); no pé da
     * rampa, o último degrau (até 5 cm) também */
    if (j->no_chao && j->vy <= 0.0f && j->y > chao && (na_rampa ? chao >= antes - JOG_RAMPA_PASSO : chao >= antes - 0.05f)) j->y = chao;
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
        j->folego += j->submerso ? -JOG_DT / g_JogadorFolego : JOG_DT / 3.0f;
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
        c[n].rampa = JOG_RAMPA_NADA;
        n++;
    }
    if (teto) {
        c[n].rampa = JOG_RAMPA_NADA;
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

/* ------------------------------------------------------------------ RAMPATEST (MJ5) */

int Jogador_TesteRampa(char *msg, int max)
{
    static const Caixa cx[2] = { { { 0.0f, 0.0f, -1.0f }, { 4.0f, 2.0f, 1.0f }, JOG_RAMPA_MAIS_X },
                                 { { 4.0f, 0.0f, -1.0f }, { 6.0f, 2.0f, 1.0f }, JOG_RAMPA_NADA } };
    float vel = g_JogadorVelocidade, degrau = g_JogadorDegrau;
    float (*chao)(float, float) = g_JogadorChao, (*agua)(float, float) = g_JogadorAgua;
    g_JogadorVelocidade = JOG_VELOCIDADE;
    g_JogadorDegrau = 0.0f;
    g_JogadorChao = 0;
    g_JogadorAgua = 0;
    Jogador j;
    /* 1. sobe: de x = -1, 120 quadros (6 m) para +X: no patamar, a 2 m */
    Jogador_Iniciar(&j, -1.0f, 0.0f, 0.0f);
    float meio_y = -1.0f;
    for (int q = 0; q < 120; q++) {
        Jogador_Passo(&j, cx, 2, 1.0f, 0.0f, 0);
        if (q == 59) meio_y = j.y; /* x = 2: os pés no ponto mais alto sob o corpo (x = 2,3), 1,15 m */
    }
    float sx = j.x, sy = j.y;
    int sobe = sy > 1.999f && sy < 2.001f && sx > 4.5f && meio_y > 1.1f && meio_y < 1.2f;
    /* 2. desce: 120 quadros para -X, sem nenhum quadro no ar, até o chão */
    int no_ar = 0;
    for (int q = 0; q < 120; q++) {
        Jogador_Passo(&j, cx, 2, -1.0f, 0.0f, 0);
        if (!j.no_chao) no_ar++;
    }
    int desce = j.y == 0.0f && j.x < -0.5f && no_ar == 0;
    float dx = j.x, dy = j.y;
    /* 3. a lateral: de z = -2 em x = 3 (o topo ali a 1,5 m) para +Z: barra na face, no chão */
    Jogador_Iniciar(&j, 3.0f, 0.0f, -2.0f);
    for (int q = 0; q < 40; q++) Jogador_Passo(&j, cx, 2, 0.0f, 1.0f, 0);
    int barra = j.y == 0.0f && fabsf(j.z - (-1.0f - JOG_RAIO)) < 1e-3f;
    snprintf(msg, (size_t)max, "subiu: x %.3f y %.3f (meio %.3f) %s; desceu: x %.3f y %.3f, %d quadros no ar %s; lateral: z %.3f y %.3f %s",
             (double)sx, (double)sy, (double)meio_y, sobe ? "sim" : "NAO", (double)dx, (double)dy, no_ar, desce ? "sim" : "NAO",
             (double)j.z, (double)j.y, barra ? "barrou" : "NAO barrou");
    g_JogadorVelocidade = vel;
    g_JogadorDegrau = degrau;
    g_JogadorChao = chao;
    g_JogadorAgua = agua;
    return sobe && desce && barra;
}

/* ------------------------------------------------------------------ QUINATEST (F22) */

int Jogador_TesteQuina(char *msg, int max)
{
    static const Caixa cubo = { { 0.0f, 0.0f, 0.0f }, { 2.0f, 2.0f, 2.0f }, 0 };
    float vel = g_JogadorVelocidade, degrau = g_JogadorDegrau;
    float (*chao)(float, float) = g_JogadorChao, (*agua)(float, float) = g_JogadorAgua;
    g_JogadorVelocidade = JOG_VELOCIDADE;
    g_JogadorDegrau = 0.0f;
    g_JogadorChao = 0;
    g_JogadorAgua = 0;
    Jogador j;
    /* 1. a quina: andando +X rente à face de baixo (z = -0,1, o círculo pega a quina em (0, 0)), contorna e segue a face
     * a 0,3 m dela; a caixa de antes parava em x = -0,3 */
    Jogador_Iniciar(&j, -1.0f, 0.0f, -0.1f);
    for (int q = 0; q < 60; q++) Jogador_Passo(&j, &cubo, 1, 1.0f, 0.0f, 0);
    float qx = j.x, qz = j.z;
    int contorna = qx > 1.5f && fabsf(qz + JOG_RAIO) < 1e-3f;
    /* 2. a parede na diagonal: contra a face x = 0 andando (+X, +Z) desliza em Z e fica a 0,3 m da face */
    Jogador_Iniciar(&j, -0.5f, 0.0f, 0.5f);
    for (int q = 0; q < 20; q++) Jogador_Passo(&j, &cubo, 1, 0.7071f, 0.7071f, 0);
    float dx = j.x, dz = j.z;
    int desliza = fabsf(dx + JOG_RAIO) < 1e-4f && dz > 1.1f;
    /* 3. o centro dentro da caixa (a distância 0): sai pelo lado de menor penetração (x = 0,15 -> a face x = 0) */
    Jogador_Iniciar(&j, 0.1f, 0.0f, 1.0f);
    Jogador_Passo(&j, &cubo, 1, 1.0f, 0.0f, 0);
    float sx = j.x, sz = j.z;
    int sai = fabsf(sx + JOG_RAIO) < 1e-4f && fabsf(sz - 1.0f) < 1e-4f;
    g_JogadorVelocidade = vel;
    g_JogadorDegrau = degrau;
    g_JogadorChao = chao;
    g_JogadorAgua = agua;
    snprintf(msg, (size_t)max, "a quina: (%.3f, %.3f) depois de 1 s rente (contornou: %s); a parede na diagonal: (%.4f, %.3f) (deslizou: %s); "
             "o centro dentro: (%.4f, %.4f) (saiu pela face mais perto: %s)",
             (double)qx, (double)qz, contorna ? "sim" : "NAO", (double)dx, (double)dz, desliza ? "sim" : "NAO", (double)sx, (double)sz,
             sai ? "sim" : "NAO");
    return contorna && desliza && sai;
}
