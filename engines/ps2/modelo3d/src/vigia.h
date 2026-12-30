/*
 * A vigia de trava (MJ1, 24/11/2026): a tela de crash (crash.h) só abre numa exceção da CPU; um laço sem fim, uma espera
 * do IOP que não volta ou um script preso deixam a tela parada sem dizer nada. A vigia conta os VSyncs (um tratador do
 * VBLANK_S no INTC, ao lado do ritmo.c) desde a última batida do laço do jogo; passou do limite, abre a tela de crash
 * com a etapa em que o jogo estava ("trava: sem quadro ha N s na etapa X"). Só a versão de teste (RELATORIO=sim) liga.
 * O que demora de propósito bate ou pausa: a leitura do disco bate a cada pedaço, o vídeo pausa a vigia.
 */
#ifndef PS2_VIGIA_H
#define PS2_VIGIA_H

#include <tamtypes.h>

#define VIGIA_LIMITE_VSYNCS 900u /* 15 s a 60 Hz: acima da maior carga de sala pelo pendrive (USB 1.1, ~1 MB/s) */

/* Liga o tratador do VSync. 1 = ligou. */
int Vigia_Iniciar(u32 limite_vsyncs);
/* A etapa em que o jogo entra (texto fixo, não copiado) e a batida: a contagem volta a zero. */
void Vigia_Etapa(const char *nome);
/* Só a batida (dentro de um laço longo de propósito, como a leitura do disco). */
void Vigia_Bater(void);
/* 1 = pausa (o vídeo, que tem o laço dele); 0 = volta, com a contagem do zero. */
void Vigia_Pausar(int pausa);

/* VIGIATEST: a contagem e o texto da trava sem o tratador (o limite estoura só no VSync certo; a batida e a pausa zeram;
 * o texto tem a etapa e os segundos). 1 = OK. */
int Vigia_Teste(char *msg, int max);

/* F53 (04/12/2026): a soma do código (o .text) conferida aos pedaços, `palavras` por chamada (o laço do jogo chama a
 * cada quadro); a 1ª volta guarda a soma. 1 = a volta que acabou agora deu outra soma (a RAM do código mudou). */
int Vigia_Codigo(int palavras);
/* CODIGOTEST (F53): num buffer, 2 voltas limpas sem mudança, um byte estragado achado e a volta consertada igual. 1 = OK */
int Vigia_TesteCodigo(char *msg, int max);

#endif
