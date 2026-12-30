/*
 * A fita do PS2 (item 49k): gravar e repetir uma partida, como a fita do PS1 (o tape.c), com código próprio. Só nos
 * builds de fita (o Makefile: FITA=gravar ou FITA=repetir):
 *   - gravar: a cada volta do laço do jogo, o controle inteiro (os botões, os 4 eixos analógicos e as 12 pressões), do
 *     primeiro quadro; quadros iguais seguidos viram uma entrada só (a contagem). Para no quadro FITA_QUADROS, no
 *     Select + Start segurados por 2 s ou no ps2.fita_parar() do Lua, e grava host:FITA.BIN com o resumo do estado do jogo
 *     naquele quadro (o jogador, a sala e as entidades);
 *   - repetir: lê host:FITA.BIN (ou cdrom0:\FITA.BIN no disco) e entrega o controle gravado, quadro a quadro, no lugar do
 *     de verdade; no quadro do fim confere o resumo (REPLAYTEST).
 * Nos dois, o math.random do Lua parte da mesma semente (a partida é a mesma). Arquivo: "PS2FITA2", u32 entradas, u32
 * quadros, u32 quadro final, u32 resumo; depois 32 bytes por entrada (u16 repetições, u16 livre, o FitaQuadro: os botões,
 * os 4 eixos, as 12 pressões e os botões dos 4 lutadores, item 55 E3). A versão 1 ("PS2FITA1", 24 bytes por entrada,
 * sem os lutadores) ainda é lida.
 */
#ifndef PS2_FITA_H
#define PS2_FITA_H

#include <tamtypes.h>

#define FITA_ENTRADAS 8192
#define FITA_MAGICA "PS2FITA2"
#define FITA_MAGICA_V1 "PS2FITA1"
#define FITA_ENTRADA 32 /* bytes por entrada no arquivo (a versão 1: 24) */
#define FITA_SEMENTE 20261015
#ifndef PS2_FITA_QUADROS
#define PS2_FITA_QUADROS 7200 /* 2 min a 60 quadros por segundo */
#endif

enum { FITA_NADA, FITA_GRAVANDO, FITA_REPETINDO };

typedef struct {
    u32 botoes;
    signed char lx, ly, rx, ry;  /* -127..127 */
    unsigned char pressao[12];
    u16 lut[4];                  /* os botões de cada lutador neste quadro (lutador.h; 0 sem lutadores) */
} FitaQuadro;

int Fita_Modo(void);
/* O começo (antes do laço): na repetição, lê a fita. Devolve os quadros dela (0 = sem fita; na gravação, 0). */
int Fita_Iniciar(void);
/* Uma volta do laço, logo depois de ler o controle: grava (q, como o jogo leu) ou troca q pelo gravado. Devolve 1 se a
 * gravação pediu para parar agora (o Select + Start por 2 s ou o limite). */
int Fita_Quadro(FitaQuadro *q);
/* O quadro da fita (as voltas do laço desde o começo). */
int Fita_Atual(void);
/* Gravação: para e grava o arquivo com o resumo. Devolve os bytes gravados ou -1. */
int Fita_Parar(u32 resumo);
/* Pede o fim pelo Lua (ps2.fita_parar): vale no próximo quadro. */
void Fita_PedirFim(void);
/* Repetição: o quadro do fim e o resumo gravados; 1 no quadro em que a fita acabou de ser toda entregue. */
int Fita_QuadroFinal(void);
u32 Fita_ResumoFinal(void);
/* O resumo (FNV-1a de 32 bits) de n palavras. */
u32 Fita_Resumo(const u32 *v, int n);
/* Para os testes: a fita em memória no formato do arquivo (bytes ou -1) e de volta. */
int Fita_Serializar(unsigned char *buf, int max, u32 resumo, int quadro_final);
int Fita_Ler(const unsigned char *buf, int n);
/* O modo demonstração (M12, demo.h): a fita lida de buf passa a repetir do começo, em qualquer build. Devolve os quadros
 * dela (0 = estragada). */
int Fita_Demo(const unsigned char *buf, int n);
/* FITATEST: 600 quadros de mentira (botões, eixos e pressões mudando em trechos) gravados, postos no formato do arquivo,
 * lidos de volta e repetidos iguais, quadro a quadro; a compactação dos quadros iguais; o arquivo estragado recusado. */
int Fita_Teste(char *msg, int max);

#endif
