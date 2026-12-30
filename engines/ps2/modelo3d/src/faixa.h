/*
 * Faixas de triângulos (triangle strips, item 3.2 do documento mestre): uma lista de triângulos soltos (3 vértices por
 * triângulo) vira uma faixa só, em que cada vértice novo forma um triângulo com os 2 anteriores. As faixas separadas se
 * ligam repetindo o último vértice de uma e o primeiro da outra (4 triângulos degenerados, de área zero: o GS não
 * desenha nada neles). Na VU1 isso manda ~1,5 vértice por triângulo em vez de 3 (menos dados pela VIF1, menos contas na
 * VU1 e menos vértices para o GS). É montada uma vez, ao carregar; o recorte do EE e o ps2gl continuam com a lista.
 * Os vértices iguais são os que têm a mesma chave (a posição, a cor, o S/T e a normal: o caller junta numa chave).
 */
#ifndef PS2_FAIXA_H
#define PS2_FAIXA_H

/* A faixa de n vértices soltos (n múltiplo de 3): cada vértice tem "passo" floats de chave. Escreve em saida os índices
 * (dos vértices soltos) na ordem da faixa e devolve quantos (até max; -1 = não coube ou sem memória). Os triângulos
 * degenerados da lista (2 vértices iguais) saem (não desenhariam nada). */
int Faixa_Montar(const float *chave, int passo, int n, int *saida, int max);
/* Confere: os triângulos da faixa (sem os degenerados) são os mesmos da lista (sem os degenerados), cada um uma vez.
 * 1 = iguais. */
int Faixa_Conferir(const float *chave, int passo, int n, const int *faixa, int n_faixa);
/* FAIXATEST: uma grade de 4x4 quadrados (32 triângulos, 96 vértices soltos) vira faixa e é conferida. msg diz quantos
 * vértices ficaram. 1 = OK. */
int Faixa_Teste(char *msg, int max);

#endif
