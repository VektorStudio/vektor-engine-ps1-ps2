/*
 * As partículas (item 4 da fila do documento mestre, 7.1): faíscas, poeira, fumaça, sangue. O EE cuida da física (uma
 * área fixa de PART_MAX partículas, sem malloc no laço: posição, velocidade, gravidade, vida, tamanho e cor que some
 * com a vida) e a VU1 desenha cada uma como um SPRITE de 2 vértices (a entrada VU1Motor_Particula do vu1.vsm): uma
 * textura de um ponto suave de 16x16, misturada pelo alfa, com o Z testado e sem gravar (não tapa o que vem atrás).
 * No desenho "ee", a mesma conta (Particulas_Projetar) vai pelo EE; no ps2gl as partículas não aparecem.
 * No Lua: ps2.particulas(x, y, z, quantas, r, g, b [, velocidade, vida, tamanho]).
 */
#ifndef PS2_PARTICULAS_H
#define PS2_PARTICULAS_H

#include <tamtypes.h>
#include <math3d.h>

#define PART_MAX 512
#define PART_METADE_MAX 128.0f /* a metade do lado na tela, no máximo (pixels): a partícula colada na câmera */
#define PART_TEX_LADO 16       /* a textura do ponto suave (32 bits) */

/* Apaga todas. */
void Particulas_Limpar(void);
/* A gravidade (m/s² para baixo; padrão 9,8). */
void Particulas_Gravidade(float g);
/* Uma partícula: posição, velocidade (m/s), vida (s), tamanho (o lado, em metros) e cor (1 = normal). -1 = cheio. */
int Particulas_Emitir(float x, float y, float z, float vx, float vy, float vz, float vida, float tamanho, float r, float g, float b);
/* Uma explosão de n partículas para todos os lados (para cima mais que para baixo), com a velocidade, a vida e o tamanho
 * dados (as direções saem de um sorteio fixo: o mesmo resultado a cada vez). Devolve quantas couberam. */
int Particulas_Explosao(float x, float y, float z, int n, float velocidade, float vida, float tamanho, float r, float g, float b);
/* Um quadro: a física (v.y -= g*dt; p += v*dt; vida -= dt) e a lista das vivas para o desenho. */
void Particulas_Passo(float dt);
/* As vivas depois do último passo: pos (x, y, z, tamanho) e cor (R, G, B, A inteiros; A = 128 * vida que falta). */
int Particulas_Vivas(const VECTOR **pos, const u32 (**cor)[4]);
/* A textura do ponto suave (PART_TEX_LADO x PART_TEX_LADO, RGBA de 32 bits, R = G = B = 0x80, o alfa cai do meio para a
 * borda). */
const u32 *Particulas_Textura(void);
/* A mesma conta da VU1 para uma partícula: m = local -> tela, tam = (sx, sy, metade máxima, -1e6) (a metade do lado na
 * tela = tamanho * (sx, sy) / w; o 4º faz a de trás da câmera cair fora). Escreve os 6 qwords que vão ao GS (UV, RGBAQ,
 * XYZ2 do canto de cima; o mesmo do de baixo), com o ADC ligado se o centro está fora do volume. z16 = 1: o Z da tela de
 * 16 bits. */
void Particulas_Projetar(MATRIX m, const float *tam, const VECTOR pos, const u32 *cor, int z16, u32 saida[6][4]);
/* PARTICULATEST (a física): uma partícula lançada, 30 passos de 1/60 s, igual à fórmula (até 1 mm), o alfa pela vida e a
 * explosão sem passar de PART_MAX. 1 = OK. */
int Particulas_Teste(char *msg, int max);

/* Folha flipbook multi-quadro (ex.: poeira 8x32x32 com quadro_ini = 1 pulando quadro 0 opaco) */
typedef struct {
    int ativo, atlas, colunas, linhas, quadro_ini, total_quadros;
} PartFlipCfg;

void Particulas_Flipbook(int atlas, int cols, int rows, int quadro_ini, int total);
PartFlipCfg Particulas_FlipCfg(void);
int Particulas_QuadroAtual(float vida_norm, int quadro_ini, int total);
int Particulas_TesteFlip(char *msg, int max);

#endif
