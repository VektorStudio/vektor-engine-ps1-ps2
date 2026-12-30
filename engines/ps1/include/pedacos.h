/* F59 (04/12/2026): os pedaços dos objetos que quebram, no PS1. Um vetor fixo de PEDACOS_MAX (o mais velho é reciclado):
 * cada pedaço cai com a gravidade, quica no chão perdendo metade da velocidade, escorrega com atrito e dorme parado;
 * o de vidro some em PEDACO_VIDRO_QUADROS. Só a lógica (o eixo Y para baixo, como o mundo do PS1); o jogo desenha. */
#ifndef PEDACOS_H
#define PEDACOS_H

#include <stdint.h>

#define PEDACOS_MAX 24
#define PEDACO_VIDRO_QUADROS 150 /* 5 s a 30 fps */
#define PEDACO_SEM_PECA 0xFF
#define PEDACO_Q 4              /* a posição e a velocidade em 1/16 da unidade do mundo */

typedef struct {
    int32_t x, y, z;    /* Q4 */
    int32_t vx, vy, vz; /* Q4 por quadro */
    uint32_t nasceu;    /* o quadro em que saiu (o menor é o reciclado) */
    uint16_t idade;
    uint8_t ativo, dormindo, vidro;
    uint8_t peca; /* F60: a peça do personagem que este pedaço desenha (PEDACO_SEM_PECA = o pedaço do objeto) */
} Pedaco;

typedef struct {
    Pedaco p[PEDACOS_MAX];
    uint32_t relogio;
} Pedacos;

void Pedacos_Limpar(Pedacos *s);
/* solta um pedaço (posição em unidades do mundo, velocidade em Q4 por quadro); devolve o índice usado */
int Pedacos_Soltar(Pedacos *s, int32_t x, int32_t y, int32_t z, int32_t vx, int32_t vy, int32_t vz, int vidro);
/* um quadro: g em Q4 por quadro ao quadrado, chao_y em unidades do mundo */
void Pedacos_Passo(Pedacos *s, int32_t g, int32_t chao_y);
int Pedacos_Ativos(const Pedacos *s);
/* F60 (08/12/2026): os pedaços do jogo. O combate solta a peça atingida (Combat_SoltarPeca), o main.c anda e desenha.
 * A gravidade de 9,8 m/s² a 30 fps em Q4 por quadro ao quadrado. */
#define PEDACO_GRAVIDADE 178
extern Pedacos g_Pedacos;
extern const void *g_PedacoModelo[PEDACOS_MAX]; /* o CharModel da peça (NULL = o caco do objeto) */
/* a peça (do modelo) sai de (x, y, z) para trás do tiro (fx, fz em Q12) a ~2 m/s e para cima a ~3 m/s; o índice */
int Pedacos_SoltarPeca(const void *modelo, int peca, int32_t x, int32_t y, int32_t z, int32_t fx, int32_t fz);
void Pedacos_LimparJogo(void);
/* F59 (08/12): o objeto que quebra vira PEDACOS_CACOS cacos (tetraedros na cor dele, do tamanho de 1/3 do raio) que saem
 * do centro (x, y, z) para os lados a ~1,5 m/s e para cima a ~2,5 m/s; vidro = somem em 5 s. Devolve quantos saíram. */
#define PEDACOS_CACOS 6
extern uint8_t g_PedacoCaco[PEDACOS_MAX][4]; /* r, g, b e o tamanho (unidades / 4) do caco; 0 = não é caco */
int Pedacos_SoltarCacos(int32_t x, int32_t y, int32_t z, int32_t raio, uint8_t r, uint8_t g, uint8_t b, int vidro);
/* o autoteste (PEDACOSTEST, no emulador e no PC). 1 = certo */
int Pedacos_Teste(char *msg, int max);

#endif
