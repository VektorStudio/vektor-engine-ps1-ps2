/*
 * KC2 + KC3 (21/11/2026, o kit de corrida): a pista e as voltas do PS1, em inteiros.
 * A pista é a linha do meio fechada (os pontos que o Studio tira da curva, em unidades do mundo) com a largura em cada
 * ponto. O carro é achado no trecho mais perto (a busca anda poucos trechos a partir do último: custo fixo por quadro),
 * com a distância para o lado; o muro segura o carro dentro da largura sem caixa nenhuma; a volta conta quando o carro
 * passa pela chegada (o ponto 0) andando para a frente, com o tempo da volta e a melhor; andar para trás é contramão.
 */
#ifndef PISTA_H
#define PISTA_H

#include <stdint.h>

typedef struct {
    int32_t x, z;     /* unidades do mundo (1024 = 1 m) */
    int32_t largura;  /* a largura da pista neste ponto (unidades) */
} PistaPonto;

typedef struct {
    const PistaPonto *pontos;
    int32_t n;        /* a pista fecha: depois do último vem o 0 */
} Pista;

typedef struct {
    int32_t trecho;        /* o trecho de agora (do ponto trecho ao seguinte) */
    int32_t t;             /* onde no trecho, Q12 (0 = no ponto, 4096 = no seguinte) */
    int32_t lado;          /* a distância da linha do meio (unidades; + = à direita de quem anda no sentido da pista) */
    int32_t volta;         /* as voltas completas */
    int32_t quadros_volta; /* o tempo da volta de agora (quadros) */
    int32_t melhor;        /* a melhor volta (quadros; 0 = nenhuma ainda) */
    int32_t ultima;        /* a última volta fechada (quadros) */
    int32_t passou_meio;   /* 1 = passou da metade nesta volta (a chegada só conta depois: cortar caminho não vale) */
    uint8_t contramao;     /* 1 = andando para trás na pista */
} PistaEstado;

/* Começa na chegada. */
void Pista_Comecar(PistaEstado *e);
/* Um quadro: acha o carro na pista (a partir do trecho de antes), segura no muro (raio = meia largura do carro) e conta a
 * volta. Devolve 1 se bateu no muro neste quadro (x e z já corrigidos). */
int Pista_Passo(const Pista *p, PistaEstado *e, int32_t *x, int32_t *z, int32_t raio);
/* KC2/KC3: o autoteste (uma pista redonda: as voltas, o tempo, o muro, a contramão, o atalho). 1 = passou. */
int Pista_Teste(char *msg, int max);

#endif
