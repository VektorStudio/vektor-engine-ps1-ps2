#include "pedacos.h"

#include <stdio.h>
#include <string.h>

#define DT (1.0f / 60.0f)

void Pedacos_Limpar(Pedacos2 *s) { memset(s, 0, sizeof *s); }

int Pedacos_Soltar(Pedacos2 *s, float x, float y, float z, float vx, float vy, float vz, int vidro)
{
    int livre = -1, velho = 0;
    for (int i = 0; i < PEDACOS_MAX; i++) {
        if (!s->p[i].ativo) {
            livre = i;
            break;
        }
        if (s->p[i].nasceu < s->p[velho].nasceu) velho = i;
    }
    int i = livre >= 0 ? livre : velho;
    Pedaco2 *p = &s->p[i];
    p->x = x;
    p->y = y;
    p->z = z;
    p->vx = vx;
    p->vy = vy;
    p->vz = vz;
    p->nasceu = s->relogio;
    p->idade = 0;
    p->ativo = 1;
    p->dormindo = 0;
    p->vidro = (unsigned char)(vidro != 0);
    p->peca = PEDACO_SEM_PECA;
    return i;
}

static float Abs(float v) { return v < 0.0f ? -v : v; }

void Pedacos_Passo(Pedacos2 *s, float g, float chao_y)
{
    s->relogio++;
    for (int i = 0; i < PEDACOS_MAX; i++) {
        Pedaco2 *p = &s->p[i];
        if (!p->ativo) continue;
        if (p->idade < 0xFFFF) p->idade++;
        if (p->vidro && p->idade >= PEDACO_VIDRO_QUADROS) {
            p->ativo = 0;
            continue;
        }
        if (p->dormindo) continue;
        p->vy -= g * DT;
        p->x += p->vx * DT;
        p->y += p->vy * DT;
        p->z += p->vz * DT;
        if (p->y <= chao_y) { /* no chão: quica com metade da velocidade (a lenta para) e escorrega com atrito */
            p->y = chao_y;
            p->vy = p->vy < -2.0f * g * DT ? -p->vy * 0.5f : 0.0f;
            p->vx *= 0.75f;
            p->vz *= 0.75f;
            if (p->vy == 0.0f && Abs(p->vx) < 0.05f && Abs(p->vz) < 0.05f) {
                p->vx = p->vz = 0.0f;
                p->dormindo = 1;
            }
        }
    }
}

int Pedacos_Ativos(const Pedacos2 *s)
{
    int n = 0;
    for (int i = 0; i < PEDACOS_MAX; i++) n += s->p[i].ativo;
    return n;
}

/* F59: os cacos do jogo (a cor e o tamanho de cada um; o chão da última quebra) */
Pedacos2 g_PedacosJogo;
static float s_caco_cor[PEDACOS_MAX][3], s_caco_tam[PEDACOS_MAX], s_caco_chao;

int Pedacos_Quebrar(float x, float y, float z, float raio, float chao, float r, float g, float b, int vidro)
{
    /* 8 direções a 45 graus; 2 m/s para os lados (o seno e o cosseno de 45 = 0,7071) e 3 m/s para cima, um pouco diferente
     * em cada um */
    static const float dir[PEDACOS_CACOS][2] = { { 1, 0 }, { 0.7071f, 0.7071f }, { 0, 1 }, { -0.7071f, 0.7071f },
                                                 { -1, 0 }, { -0.7071f, -0.7071f }, { 0, -1 }, { 0.7071f, -0.7071f } };
    float tam = raio / 3.0f;
    if (tam < 0.03f) tam = 0.03f;
    s_caco_chao = chao;
    for (int k = 0; k < PEDACOS_CACOS; k++) {
        int i = Pedacos_Soltar(&g_PedacosJogo, x, y, z, dir[k][0] * 2.0f, 3.0f + 0.1f * (float)k, dir[k][1] * 2.0f, vidro);
        g_PedacosJogo.p[i].peca = PEDACO_SEM_PECA;
        s_caco_cor[i][0] = r, s_caco_cor[i][1] = g, s_caco_cor[i][2] = b;
        s_caco_tam[i] = tam;
    }
    return PEDACOS_CACOS;
}

int Pedacos_Quadro(float (*pos)[4], unsigned (*cor)[4], int max)
{
    if (!Pedacos_Ativos(&g_PedacosJogo)) return 0;
    Pedacos_Passo(&g_PedacosJogo, 9.8f, s_caco_chao);
    int n = 0;
    for (int i = 0; i < PEDACOS_MAX && n < max; i++) {
        const Pedaco2 *p = &g_PedacosJogo.p[i];
        if (!p->ativo || s_caco_tam[i] <= 0.0f) continue;
        pos[n][0] = p->x, pos[n][1] = p->y + s_caco_tam[i] * 0.5f, pos[n][2] = p->z, pos[n][3] = s_caco_tam[i];
        for (int e = 0; e < 3; e++) {
            float c = s_caco_cor[i][e] * 128.0f;
            cor[n][e] = c > 255.0f ? 255u : (c < 0.0f ? 0u : (unsigned)c);
        }
        /* o vidro some pelo alfa no último segundo */
        int resta = p->vidro ? PEDACO_VIDRO_QUADROS - (int)p->idade : 60;
        cor[n][3] = resta >= 60 ? 128u : (resta <= 0 ? 0u : (unsigned)(resta * 128 / 60));
        n++;
    }
    return n;
}

int Pedacos_SoltarMembro(int osso, float x, float y, float z, float tam, float chao, float r, float g, float b)
{
    /* F60: o membro sai da junta para trás e para cima (~1,5 m/s e ~3 m/s) */
    int i = Pedacos_Soltar(&g_PedacosJogo, x, y, z, 0.0f, 3.0f, -1.5f, 0);
    g_PedacosJogo.p[i].peca = (unsigned char)(osso & 0x7F);
    s_caco_cor[i][0] = r, s_caco_cor[i][1] = g, s_caco_cor[i][2] = b;
    s_caco_tam[i] = tam < 0.05f ? 0.05f : tam;
    s_caco_chao = chao;
    return i;
}

void Pedacos_LimparJogo(void)
{
    Pedacos_Limpar(&g_PedacosJogo);
    memset(s_caco_tam, 0, sizeof s_caco_tam);
}

int Pedacos_Teste(char *msg, int max)
{
    static Pedacos2 s;
    Pedacos_Limpar(&s);
    /* uma pedra solta a 2 m do chão (y = 0) andando 1,5 m/s em x e subindo 0,5 m/s, e um caco de vidro */
    int a = Pedacos_Soltar(&s, 0.0f, 2.0f, 0.0f, 1.5f, 0.5f, 0.0f, 0);
    int b = Pedacos_Soltar(&s, 1.0f, 0.5f, 0.0f, 0.0f, 0.0f, 0.0f, 1);
    int quiques = 0, abaixo = 0, vidro_ate = -1;
    float vy_antes = 0.0f;
    for (int q = 0; q < 600; q++) {
        Pedacos_Passo(&s, 9.8f, 0.0f);
        const Pedaco2 *p = &s.p[a];
        if (p->y < 0.0f) abaixo++;
        if (vy_antes < 0.0f && p->vy > 0.0f) quiques++;
        vy_antes = p->vy;
        if (vidro_ate < 0 && !s.p[b].ativo) vidro_ate = q + 1;
    }
    const Pedaco2 *p = &s.p[a];
    int parou = p->dormindo && p->y == 0.0f && p->vx == 0.0f;
    float x_fim = p->x;
    /* o limite: 110 pedaços soltos deixam 96 ativos, e o 97º toma o lugar do mais velho */
    Pedacos_Limpar(&s);
    int lugar97 = -1, primeiro = -1;
    for (int k = 0; k < 110; k++) {
        int i = Pedacos_Soltar(&s, (float)k, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0);
        if (k == 0) primeiro = i;
        if (k == PEDACOS_MAX) lugar97 = i;
        Pedacos_Passo(&s, 9.8f, 0.0f);
    }
    int ativos = Pedacos_Ativos(&s);
    snprintf(msg, (size_t)max, "quicou %d, abaixo do chao %s, dormiu em x=%.2f %s; vidro sumiu no quadro %d de %d; 110 soltos: %d ativos, o 97o no 1o %s",
             quiques, abaixo ? "SIM" : "nao", (double)x_fim, parou ? "sim" : "NAO", vidro_ate, PEDACO_VIDRO_QUADROS, ativos,
             lugar97 == primeiro ? "sim" : "NAO");
    return quiques >= 1 && !abaixo && parou && x_fim > 0.0f && vidro_ate == PEDACO_VIDRO_QUADROS && ativos == PEDACOS_MAX &&
           lugar97 == primeiro;
}
