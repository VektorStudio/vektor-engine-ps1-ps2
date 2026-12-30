/*
 * O IK dos pés e o "olhar para" (item 14 da fila do documento mestre, 8.5). Contas no EE, em float, nas matrizes dos
 * ossos do quadro (3 linhas de 4: saída = M x [x y z 1], no espaço do jogo em volta dos pés):
 * - Ik_DoisOssos: a cadeia de 2 ossos (quadril H, joelho K, tornozelo A) até o alvo T pela lei dos cossenos: os
 *   comprimentos da coxa e da canela não mudam, o joelho dobra no mesmo plano de antes, e o alvo longe demais deixa a
 *   perna esticada na direção dele. Devolve as 2 rotações (a da coxa em volta de H e a da canela em volta do joelho novo);
 * - Ik_Olhar: a direção para o alvo vira um giro (para os lados e para cima/baixo) amortecido a cada quadro e limitado;
 * - Ik_Girar: aplica uma rotação em volta de um ponto numa matriz de osso.
 */
#ifndef PS2_IK_H
#define PS2_IK_H

/* A rotação (3x3, linha a linha) que leva a direção a para a direção b (as duas unitárias). */
void Ik_Rotacao(const float *a, const float *b, float *r);
/* A cadeia de 2 ossos. r1: a rotação da coxa (em volta de h); r2: a da canela (em volta de k_novo, depois de r1). */
void Ik_DoisOssos(const float *h, const float *k, const float *a, const float *t, float *r1, float *r2, float *k_novo);
/* Gira a matriz de osso m (12 floats) com r em volta do ponto p (o osso passa a ser girado depois do que já era). */
void Ik_Girar(float *m, const float *r, const float *p);
/* O "olhar para": dir = do olho ao alvo (no espaço do personagem, olhando +Z); o giro atual (yaw, pitch, em radianos)
 * anda a fração amortecimento em direção ao desejado (limitado a max_ang); r recebe a rotação. alvo = 0: volta a 0. */
void Ik_Olhar(const float *dir, int alvo, float max_ang, float amortecimento, float *yaw, float *pitch, float *r);
/* IKTEST: o alvo ao alcance (o tornozelo chega a menos de 1 mm, os ossos com o mesmo comprimento), o alvo longe (a
 * perna esticada para ele), a rotação de uma direção para outra e o "olhar para" amortecido e limitado. 1 = OK. */
int Ik_Teste(char *msg, int max);
/* IKRAMPA (ik_rampa.c, item 48f): rampas de 0 a 60 graus, degraus de -40 a +40 cm e os casos degenerados (o alvo no
 * quadril, a perna reta, longe demais): sem NaN, sem osso esticado, o tornozelo no alvo e o joelho sem inverter. */
int Ik_TesteRampa(char *msg, int max);
/* IKSPRTEST (I4 da fila, 11/11/2026): o IK de 16 entidades (os dados de entrada e saída de cada uma) com os dados na RAM
 * (o cache de dados esvaziado antes, como no começo de um quadro) e no scratchpad do EE (0x70000000, a área do MPEG:
 * guardada antes e devolvida depois, porque o libmpeg mantém o estado dele ali entre os vídeos), medidos pelos contadores do EE (os ciclos e as perdas de cache, o melhor de 8 rodadas). As
 * saídas têm de ser iguais. O IK do jogo passa para o scratchpad só se o ganho for de 10% ou mais (medido no console:
 * os emuladores não contam as perdas de cache). 1 = OK, 2 = SKIP (o aparelho não conta), 0 = saídas diferentes. */
int Ik_TesteScratchpad(char *msg, int max);

#endif
