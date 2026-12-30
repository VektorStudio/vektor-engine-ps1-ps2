#include "pedacos.h"

#include <stddef.h>
#include <stdio.h>
#include <string.h>

void Pedacos_Limpar(Pedacos *s) { memset(s, 0, sizeof *s); }

int Pedacos_Soltar(Pedacos *s, int32_t x, int32_t y, int32_t z, int32_t vx, int32_t vy, int32_t vz, int vidro) {
    int livre = -1, velho = 0;
    for (int i = 0; i < PEDACOS_MAX; i++) {
        if (!s->p[i].ativo) {
            livre = i;
            break;
        }
        if (s->p[i].nasceu < s->p[velho].nasceu) velho = i;
    }
    int i = livre >= 0 ? livre : velho;
    Pedaco *p = &s->p[i];
    p->x = x * (1 << PEDACO_Q);
    p->y = y * (1 << PEDACO_Q);
    p->z = z * (1 << PEDACO_Q);
    p->vx = vx;
    p->vy = vy;
    p->vz = vz;
    p->nasceu = s->relogio;
    p->idade = 0;
    p->ativo = 1;
    p->dormindo = 0;
    p->vidro = (uint8_t)(vidro != 0);
    p->peca = PEDACO_SEM_PECA;
    return i;
}

Pedacos g_Pedacos;
const void *g_PedacoModelo[PEDACOS_MAX];

int Pedacos_SoltarPeca(const void *modelo, int peca, int32_t x, int32_t y, int32_t z, int32_t fx, int32_t fz) {
    /* 2 m/s = 68 unidades por quadro (1092 em Q4); 3 m/s para cima (Y para baixo) = 102 (1638) */
    int i = Pedacos_Soltar(&g_Pedacos, x, y, z, (fx * 1092) >> 12, -1638, (fz * 1092) >> 12, 0);
    g_Pedacos.p[i].peca = (uint8_t)peca;
    g_PedacoModelo[i] = modelo;
    g_PedacoCaco[i][3] = 0;
    return i;
}

uint8_t g_PedacoCaco[PEDACOS_MAX][4];

int Pedacos_SoltarCacos(int32_t x, int32_t y, int32_t z, int32_t raio, uint8_t r, uint8_t g, uint8_t b, int vidro) {
    /* 6 direções a 60 graus (Q12); 1,5 m/s = 51 unidades por quadro (819 em Q4); 2,5 m/s para cima = 85 (1365) */
    static const int16_t dir[PEDACOS_CACOS][2] = { { 4096, 0 }, { 2048, 3547 }, { -2048, 3547 }, { -4096, 0 }, { -2048, -3547 }, { 2048, -3547 } };
    int32_t tam = raio / 3 / 4;
    if (tam < 4) tam = 4;
    if (tam > 255) tam = 255;
    for (int k = 0; k < PEDACOS_CACOS; k++) {
        int i = Pedacos_Soltar(&g_Pedacos, x, y, z, (dir[k][0] * 819) >> 12, -1365 + k * 64, (dir[k][1] * 819) >> 12, vidro);
        g_Pedacos.p[i].peca = PEDACO_SEM_PECA;
        g_PedacoModelo[i] = 0;
        g_PedacoCaco[i][0] = r, g_PedacoCaco[i][1] = g, g_PedacoCaco[i][2] = b, g_PedacoCaco[i][3] = (uint8_t)tam;
    }
    return PEDACOS_CACOS;
}

void Pedacos_LimparJogo(void) {
    Pedacos_Limpar(&g_Pedacos);
    memset(g_PedacoModelo, 0, sizeof g_PedacoModelo);
    memset(g_PedacoCaco, 0, sizeof g_PedacoCaco);
}

static int32_t Abs(int32_t v) { return v < 0 ? -v : v; }

void Pedacos_Passo(Pedacos *s, int32_t g, int32_t chao_y) {
    int32_t chao = chao_y * (1 << PEDACO_Q);
    s->relogio++;
    for (int i = 0; i < PEDACOS_MAX; i++) {
        Pedaco *p = &s->p[i];
        if (!p->ativo) continue;
        if (p->idade < 0xFFFF) p->idade++;
        if (p->vidro && p->idade >= PEDACO_VIDRO_QUADROS) {
            p->ativo = 0;
            continue;
        }
        if (p->dormindo) continue;
        p->vy += g;
        p->x += p->vx;
        p->y += p->vy;
        p->z += p->vz;
        if (p->y >= chao) { /* no chão: quica com metade da velocidade e escorrega com atrito */
            p->y = chao;
            p->vy = p->vy > 2 * g ? -p->vy / 2 : 0;
            p->vx = p->vx * 3 / 4;
            p->vz = p->vz * 3 / 4;
            if (p->vy == 0 && Abs(p->vx) < 2 && Abs(p->vz) < 2) {
                p->vx = p->vz = 0;
                p->dormindo = 1;
            }
        }
    }
}

int Pedacos_Ativos(const Pedacos *s) {
    int n = 0;
    for (int i = 0; i < PEDACOS_MAX; i++) n += s->p[i].ativo;
    return n;
}

int Pedacos_Teste(char *msg, int max) {
    Pedacos s;
    Pedacos_Limpar(&s);
    /* um pedaço de pedra solto 400 unidades acima do chão (y = 0), andando em x, e um caco de vidro */
    int a = Pedacos_Soltar(&s, 0, -400, 0, 40, -16, 0, 0);
    int b = Pedacos_Soltar(&s, 100, -100, 0, 0, 0, 0, 1);
    int quiques = 0, abaixo = 0, vidro_ate = -1;
    int32_t vy_antes = 0;
    for (int q = 0; q < 300; q++) {
        Pedacos_Passo(&s, 2, 0);
        const Pedaco *p = &s.p[a];
        if (p->y > 0) abaixo++;
        if (vy_antes > 0 && p->vy < 0) quiques++;
        vy_antes = p->vy;
        if (vidro_ate < 0 && !s.p[b].ativo) vidro_ate = q + 1;
    }
    const Pedaco *p = &s.p[a];
    int parou = p->dormindo && p->y == 0 && p->vx == 0;
    int32_t x_fim = p->x / (1 << PEDACO_Q);
    /* o limite: 30 pedaços soltos deixam 24 ativos, e o 25º toma o lugar do mais velho */
    Pedacos_Limpar(&s);
    int lugar25 = -1, primeiro = -1;
    for (int k = 0; k < 30; k++) {
        int i = Pedacos_Soltar(&s, k, -50, 0, 0, 0, 0, 0);
        if (k == 0) primeiro = i;
        if (k == 24) lugar25 = i;
        Pedacos_Passo(&s, 2, 0);
    }
    int ativos = Pedacos_Ativos(&s);
    snprintf(msg, (size_t)max, "quicou %d, acima do chao %s, dormiu em x=%d %s; vidro sumiu no quadro %d de %d; 30 soltos: %d ativos, o 25o no 1o %s",
             quiques, abaixo ? "NAO" : "sim", (int)x_fim, parou ? "sim" : "NAO", vidro_ate, PEDACO_VIDRO_QUADROS, ativos,
             lugar25 == primeiro ? "sim" : "NAO");
    return quiques >= 1 && !abaixo && parou && x_fim > 0 && vidro_ate == PEDACO_VIDRO_QUADROS && ativos == PEDACOS_MAX &&
           lugar25 == primeiro;
}
