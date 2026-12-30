/*
 * A água com ondas (item 13 da fila do documento mestre, 8.4b). Um retângulo de água na altura "nivel", dividido numa
 * grade; a VU1 monta os vértices sozinha (a entrada VU1Motor_Agua: nenhum vértice vem do EE) com a altura
 *     y = A/2 * (sen(kx*x + t) + cos(kz*z + 1,3*t))
 * (o seno pela série de Taylor de 4 termos, com o argumento reduzido a [-pi, pi]) e a cor = a base + y * hk (as cristas
 * mais claras). Cada fileira da grade vai como uma faixa de triângulos. O que cruza a borda da tela (e o desenho "ee")
 * vai pelo recorte do EE com a mesma conta (Agua_Vertice). No ps2gl a água não aparece.
 * No Lua: ps2.agua(x, z, largura, profundidade, nivel [, amplitude, r, g, b]) e ps2.agua_desligar().
 */
#ifndef PS2_AGUA_H
#define PS2_AGUA_H

#include <tamtypes.h>
#include <math3d.h>

#define AGUA_MAX_COLUNAS 64 /* por fileira (o lote da VU1 cabe até 108) */
#define AGUA_MAX_FILEIRAS 64
/* o desenho vai em blocos de AGUA_BLOCO x AGUA_BLOCO quadrados (mundo.c): inteiro na tela pela VU1, cruzando a borda pelo
 * recorte do EE, fora da tela ou além da neblina não vai */
#define AGUA_BLOCO 8
/* o bloco que cruza a borda vira 4 pedaços, até AGUA_BLOCO_MIN (na VU1: os pedaços inteiros na tela vão para ela, só os que
 * cruzam vão pelo EE); os lotes de água da VU1 num quadro e a pilha da divisão */
#define AGUA_BLOCO_MIN 2
#define AGUA_BLOCOS_MAX 256
#define AGUA_PILHA ((AGUA_MAX_COLUNAS / AGUA_BLOCO) * (AGUA_MAX_FILEIRAS / AGUA_BLOCO) + 32)

typedef struct Agua_s {
    int ativa;
    float x0, z0, largura, profundidade, nivel;
    int colunas, fileiras;
    float kx, kz, amplitude, hk;
    float cor[4]; /* a cor base em 0..255 (o w é o alfa: 128 = cheio) */
    int mar;          /* 1 = a água do mar do bloco AQ (mar.h: a textura da espuma, o raso transparente); 0 = a de antes */
    float corr[2];    /* a correnteza do mar (m/s em x e z) */
    float vel;        /* RV10: a velocidade das ondas (1 = a de sempre; as cristas andam para -x e -z) */
    /* RV32: a água com a foto do jogo (ps2.agua_foto, com mar = 1): foto = o modelo + 1 cuja textura cobre a água (0 = o
     * mar de sempre) e azulejo = de quantos em quantos metros ela repete. A correnteza (corr) leva a imagem e a cor é o
     * tom (128 = a cor da textura) */
    int foto;
    float azulejo;
} Agua;

/* Uma água com os valores padrão das ondas (o passo da grade de ~0,5 m). */
void Agua_Padrao(Agua *a, float x0, float z0, float largura, float profundidade, float nivel);
/* O seno da VU1 (a redução a [-pi, pi] e a série de Taylor de 4 termos), no EE. */
float Agua_Seno(float u);
/* A altura (no espaço da água, sem o nível) e a cor (0..255) do ponto (x, z) no tempo t: a mesma conta da VU1. */
void Agua_Vertice(const Agua *a, float t, float x, float z, float *y, float cor[4]);
/* Os triângulos soltos da água (6 vértices por quadrado; posição com o nível, cor em 0..2 como o recorte usa). Devolve
 * quantos vértices (até max). */
int Agua_Malha(const Agua *a, float t, VECTOR *pos, VECTOR *cor, int max);

#endif
