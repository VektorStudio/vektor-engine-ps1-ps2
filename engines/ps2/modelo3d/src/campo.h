/*
 * O campo de direções (o "flow field", item 19 da fila do documento mestre, 8.7a) para os inimigos chegarem ao jogador
 * desviando das paredes. Uma grade de CAMPO_LADO x CAMPO_LADO células sobre uma área do mundo (a da sala); as células
 * com caixa de colisão são paredes. A cada CAMPO_QUADROS quadros, uma busca em largura (8 vizinhos, sem cortar quina de
 * parede) a partir da célula do jogador dá, para cada célula, a vizinha que chega mais rápido. Os inimigos andam para o
 * centro da vizinha da célula deles. Muitos inimigos usam o mesmo campo (uma busca só para todos).
 */
#ifndef PS2_CAMPO_H
#define PS2_CAMPO_H

#define CAMPO_LADO 64
#define CAMPO_QUADROS 10
#define CAMPO_PASSO 1100 /* células por quadro na busca aos pedaços (as 4.096 em ~4 quadros) */

/* A área (x0, z0) até (x0 + lado, z0 + lado), em metros. A padrão: 32 m em volta da origem. */
void Campo_Area(float x0, float z0, float lado);
/* As paredes: as caixas de colisão (min e max de cada; só as que cortam a faixa de altura y0..y1 contam). */
void Campo_Paredes(const float (*mins)[3], const float (*maxs)[3], int n, float y0, float y1);
/* Recalcula a partir do jogador em (x, z). Devolve as células alcançadas. */
int Campo_Calcular(float x, float z);
/* A mesma busca aos pedaços (DT-202: a de uma vez custava ~3 ms num quadro): comecar = 1 começa uma nova se nenhuma está em
 * curso; cada chamada anda até 'orcamento' células. Os inimigos seguem o campo pronto até a nova acabar. Devolve as células
 * alcançadas quando acaba (o campo novo passa a valer), senão 0. */
int Campo_Passo(float x, float z, int comecar, int orcamento);
/* 1 = uma busca aos pedaços está em curso */
int Campo_EmCurso(void);
/* A direção (dx, dz, unitária) para quem está em (x, z) seguir; 0 = sem caminho ou já na célula do jogador. */
int Campo_Direcao(float x, float z, float *dx, float *dz);
/* 1 = a célula de (x, z) é parede */
int Campo_Parede(float x, float z);
/* MV6: o caminho de (x0, z0) até (x1, z1) pela grade, sem parede e sem cortar quina (o A*, até 'orcamento' células
 * abertas): os cantos e, no fim, o próprio ponto, até max pontos (passou de max, os primeiros max cantos: quem anda pede
 * de novo quando chega). 0 = sem caminho (fora da área, o ponto na parede ou o orçamento acabou). Não mexe no campo. */
int Campo_Caminho(float x0, float z0, float x1, float z1, float (*pts)[2], int max, int orcamento);
/* CAMPOTEST: uma parede com uma passagem; quem está atrás dela chega ao jogador pela passagem sem entrar em parede. */
int Campo_Teste(char *msg, int max);

#endif
