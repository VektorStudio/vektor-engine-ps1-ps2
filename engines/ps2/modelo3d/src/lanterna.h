/*
 * A lanterna do jogador (o porte da lanterna do PS1, 07/11/2026; o pedido de 03/11 do Hollow Creek): o facho sai do
 * peito, 25 cm à frente do corpo, inclinado 12 graus para baixo, balança com o passo e vai até o alcance (5 m de fábrica)
 * num cone de 25 graus. Como no PS1 com o funil ligado, a luz não muda a cor dos vértices do cenário (no PS2 a luz por
 * vértice da VU1 só vale para os objetos e os personagens): ela é desenhada por cima, em mistura aditiva do GS
 * (Cs * As + Cd, sem gravar o Z):
 *   - o funil: um cone de LANTERNA_SEGS triângulos da mão até onde o facho bate, claro na mão e sumindo no fim;
 *   - a mancha: onde o facho bate (o raio contra as caixas do mundo e contra o chão), dois quadrados com a textura
 *     redonda dos decals, virados para a normal da face batida: o miolo forte e o halo largo, do tamanho do cone ali.
 * Tudo é refeito a cada quadro (Lanterna_Quadro), no espaço do mundo (Y para cima), e vai pelo mesmo caminho dos
 * decals (a VU1 quando cabe inteiro na tela; senão o recorte do EE).
 */
#ifndef PS2_LANTERNA_H
#define PS2_LANTERNA_H

#include <tamtypes.h>
#include <math3d.h>

#define LANTERNA_SEGS 12                                 /* os lados do cone do funil */
#define LANTERNA_VERTS (LANTERNA_SEGS * 3 + 2 * 6)       /* o funil e os 2 quadrados da mancha */
#define LANTERNA_INCLINA 0.2094395f                      /* 12 graus para baixo */
#define LANTERNA_ALTURA 1.25f                            /* o peito, acima dos pés */
#define LANTERNA_FRENTE 0.25f                            /* à frente do corpo */

/* Liga ou desliga (0/1). Desligada, Lanterna_Montar não dá nenhum vértice. */
void Lanterna_Ligar(int ligar);
int Lanterna_Ligada(void);
/* O alcance (m), o ângulo do cone (graus, o cone inteiro), a cor (0 a 1) e o funil (0 = só a mancha). Valores fora da
 * faixa ficam presos (alcance 1 a 20 m, ângulo 5 a 90 graus). */
void Lanterna_Config(float alcance, float angulo, float r, float g, float b, int funil);
/* O quadro: os pés do jogador (x, y, z), para onde ele olha (yaw, 0 = +Z), se está andando (o balanço do passo), o chão
 * (y) e o raio contra o mundo (raio(de, dir, max, normal) devolve a distância até a 1ª caixa ou < 0). */
void Lanterna_Quadro(float x, float y, float z, float yaw, int andando, float chao_y,
                     float (*raio)(const float *de, const float *dir, float max, float *normal));
/* Onde o facho bateu no último quadro: a distância (< 0 = não bateu em nada até o alcance), o ponto e a normal. */
float Lanterna_Bateu(float *ponto, float *normal);
/* N21: a origem do facho neste quadro (o peito) */
void Lanterna_Origem(float *o);
/* A direção do facho neste quadro (unitária). */
void Lanterna_Direcao(float *d);
/* N21: a esfera (centro c, raio r) está dentro do cone, à frente do peito e antes de onde o facho bateu? (a sombra dela
 * cai na mancha; a regra 29: só o que está perto do facho faz sombra). 0 com a lanterna desligada ou sem batida. */
int Lanterna_NoFacho(const float *c, float r);
/* Os triângulos do funil e da mancha (pos x, y, z, 1; st de 0 a 1; as cores inteiras 128 = 1,0 para a VU1 e em float
 * para o recorte do EE). Devolve os vértices; mn/mx recebem a caixa. */
int Lanterna_Montar(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx);
/* LANTERNATEST: a origem e a direção (o peito, a inclinação), a batida numa parede de teste e no chão (a distância e a
 * normal certas), o cone do tamanho certo no fim, a mancha virada para a normal e nada desligada. 1 = certo. */
int Lanterna_Teste(char *msg, int max);

#endif
