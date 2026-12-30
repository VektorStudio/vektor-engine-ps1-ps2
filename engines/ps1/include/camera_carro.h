/*
 * KC5 (21/11/2026, o kit de corrida): a câmera de perseguição do carro do PS1. Fica atrás e acima do carro, anda para o
 * lugar dela como uma mola (atrasa na curva e na arrancada, sem tremer) e olha um pouco à frente dele. Em inteiros.
 */
#ifndef CAMERA_CARRO_H
#define CAMERA_CARRO_H

#include "carro.h"
#include "fantasma.h" /* o CameraTv_Foco (F63) */

typedef struct {
    int32_t x, y, z;          /* onde a câmera está (unidades; y para cima, como a altura do carro) */
    int32_t alvo_x, alvo_y, alvo_z; /* para onde ela olha */
    int32_t distancia, altura, adiante; /* atrás, acima e quanto à frente do carro ela olha (unidades) */
    int32_t mola;             /* Q12: quanto do caminho até o lugar dela anda por quadro (4096 = gruda) */
    uint8_t pronta;           /* 0 = o 1º quadro põe a câmera direto no lugar */
    int32_t foco;             /* F63: a distância de projeção da GTE (H) que a câmera de TV pede; 0 = a do jogo */
} CameraCarro;

/* F63: o autoteste (TVFOCOTEST): o FOV e o H em duas distâncias e no meio. 1 = passou. */
int CameraTv_FocoTeste(char *msg, int max);

/* Os valores de partida (5 m atrás, 1,8 m acima, olha 6 m à frente, mola de 12%). */
void CameraCarro_Comecar(CameraCarro *c);
/* Um quadro: segue o carro (y = a altura do chão onde o carro está). */
void CameraCarro_Passo(CameraCarro *c, const Carro *carro, int32_t y_chao);
/* KC5: o autoteste (parado cola no lugar; na curva fica atrás e atrasa sem passar). 1 = passou. */
int CameraCarro_Teste(char *msg, int max);

/* KC5 (28/11): a câmera de dentro, nos olhos do piloto (0,3 m atrás do centro, 1,1 m acima), olhando 20 m à frente, sem
 * mola (presa no carro). */
void CameraCarro_Dentro(CameraCarro *c, const Carro *carro, int32_t y_chao);
/* KC5 (28/11): a câmera de TV: os postes da pista (x, y, z em unidades; y = a altura acima do chão) e a câmera no poste
 * mais perto do carro, olhando para ele; só troca quando outro poste fica 20% mais perto (não pula entre dois). *poste
 * guarda o de agora (-1 no começo). */
void CameraCarro_Tv(CameraCarro *c, const Carro *carro, int32_t y_chao, const int32_t (*postes)[3], int32_t n, int32_t *poste);
/* KC5: o autoteste das câmeras de dentro e de TV. 1 = passou. */
int CameraCarro_ModosTeste(char *msg, int max);

#endif
