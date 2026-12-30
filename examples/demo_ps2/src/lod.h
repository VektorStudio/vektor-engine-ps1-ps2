/*
 * O LOD automático (item 6 da fila do documento mestre, 7.4b): cada objeto da Produção IA ganha, ao carregar, até 2
 * versões mais simples, feitas pelo EE por agrupamento de vértices numa grade (os vértices que caem na mesma célula
 * viram um só: o da célula mais longe do centro do objeto, para a silhueta não encolher; os triângulos que ficam com 2
 * cantos iguais somem). A cor, o S/T e a normal de cada canto vêm do vértice original daquele canto. A cada quadro, o tamanho do objeto na tela escolhe a versão:
 *   nível 0 (o original) com o raio na tela >= LOD_PX_0; nível 1 com >= LOD_PX_1; nível 2 abaixo disso.
 * Um nível só existe se tirar pelo menos 25% dos triângulos do anterior (senão vale o anterior).
 */
#ifndef PS2_LOD_H
#define PS2_LOD_H

#include <tamtypes.h>
#include <math3d.h>

#define LOD_NIVEIS 3
#define LOD_PX_0 48.0f
#define LOD_PX_1 16.0f
/* o lado da célula de cada nível, em frações do maior lado da caixa do objeto */
#define LOD_CELULA_1 (1.0f / 16.0f)
#define LOD_CELULA_2 (1.0f / 6.0f)

/* A versão reduzida de n vértices soltos (3 por triângulo) com células de lado "celula": escreve a posição nova de cada
 * vértice de saída em pos_saida e, em origem, o vértice de entrada de onde vêm a cor, o S/T e a normal. Devolve quantos
 * vértices de saída (múltiplo de 3; até max; -1 = sem memória). */
int Lod_Reduzir(const VECTOR *pos, int n, float celula, VECTOR *pos_saida, int *origem, int max);
/* O nível pelo raio do objeto na tela (pixels). */
int Lod_Nivel(float raio_px);
/* LODTEST: uma grade ondulada de 32x32 quadrados (2048 triângulos) reduzida nos 2 níveis: os triângulos caem, nenhum
 * degenerado, a caixa fica até 1 célula da original; e o nível pelo raio na tela. 1 = OK. */
int Lod_Teste(char *msg, int max);

#endif
