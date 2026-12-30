/*
 * KC4 (21/11/2026, o kit de corrida): o rival do PS1. Ele dirige o mesmo carro (carro.c) pela mesma pista (pista.c),
 * sem trapaça: mira um ponto adiante na linha da pista e vira o volante para lá; a velocidade de cada trecho vem da curva
 * que vem pela frente (o limite do pneu: v² = aderência × g × raio), e ele acelera ou freia para ela. A agressividade
 * (Q12, 4096 = no limite do pneu) deixa o rival mais lento ou mais rápido.
 */
#ifndef RIVAL_H
#define RIVAL_H

#include "carro.h"
#include "pista.h"

typedef struct {
    Carro carro;
    PistaEstado pista;
    int32_t agressividade; /* Q12: a fração da velocidade do limite que ele usa nas curvas */
} Rival;

/* Um quadro do rival: escolhe o acelerador, o freio e o volante e anda o carro e a pista. */
void Rival_Passo(Rival *r, const CarroParams *p, const Pista *pista);
/* KC4: o autoteste (o rival dá voltas sem bater; numa curva fechada vai mais devagar). 1 = passou. */
int Rival_Teste(char *msg, int max);

#endif
