/*
 * O som 3D (item 29a do Anexo C, blueprint E): o volume e o lado (o pan do audsrv, de -100 a 100) de um som que está
 * num ponto do mundo, pela câmera do quadro. Até 1 m, o volume é cheio; cai em linha reta até 0 no alcance. O lado é o x
 * do ponto no espaço da câmera dividido pela distância: +100 todo à direita da tela, -100 todo à esquerda, 0 na frente
 * ou atrás. Esta parte só faz a conta; o som.c guarda os canais com posição e refaz o volume e o lado a cada quadro.
 */
#ifndef PS2_SOM3D_H
#define PS2_SOM3D_H

#define SOM3D_PERTO 1.0f     /* metros com o volume cheio */
#define SOM3D_ALCANCE 20.0f  /* o alcance padrão (onde chega a 0) */

/* v = o ponto no espaço da câmera (x para a direita da tela); volume_base de 0 a 100. */
void Som3d_Conta(const float *v, float alcance, int volume_base, int *vol, int *pan);
/* 09/11 (a opção mono): 1 = o lado sai sempre 0 (o som no meio); o volume pela distância continua. */
void Som3d_Mono(int mono);
/* SOM3DTEST: perto, longe, fora do alcance, à direita, à esquerda, na frente e atrás. 1 = certo. */
int Som3d_Teste(char *msg, int max);

#endif
