/*
 * Os testes de estresse do Doutor (item 9 da fila do documento mestre, 7.9). O de disputa no SIF (os pedidos do EE ao
 * IOP): durante 60 quadros (esperando o VSync de cada um), toca sons em vários canais (audsrv), lê o controle (libpad),
 * confere o cartão (libmc, de 15 em 15 quadros) e lê do disco (no build do disco), medindo quanto tempo o EE ficou
 * parado em cada pedido. O documento pede menos de 0,5 ms: o tempo dos emuladores não é o do console, então o teste
 * conta os pedidos acima de 0,5 ms (para conferir no console) e só falha se algum passar de 100 ms (travou).
 * O controle é lido com a vibração ligada (o motor grande mudando de força a cada quadro: um pedido ao IOP por quadro).
 */
#ifndef PS2_ESTRESSE_H
#define PS2_ESTRESSE_H

/* no_disco = 1: o jogo veio do disco (lê o ASSETS/PACOTE.BIN). 1 = OK. */
int Estresse_Sif(int no_disco, char *msg, int max);

#endif
