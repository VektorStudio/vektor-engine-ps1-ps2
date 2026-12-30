/*
 * Central PRDS (ES16, 19/11/2026): o desenho da tela, no estilo aqua (o vidro, as bolhas, as ondas de luz, os raios).
 *
 * Vem da tela do ps2link do PRDS3 (engines/ps2/prds/ps2link/prds_tela.c, 18/11): o mesmo pacote A+D montado à mão, a
 * mesma fonte 8x8 do libdebug (a msx) com os acentos do português, a mesma textura com o brilho e a bolha de vidro.
 * Mudou: a Central é um programa próprio (não mora dentro do ps2link), então o pacote fica no .bss, o vsync dorme num
 * semáforo (a thread da rede e a do lwIP rodam enquanto a tela espera) e a tela fica só no 480i (NTSC, 640x448).
 */
#ifndef CENTRAL_TELA_H
#define CENTRAL_TELA_H

#include <tamtypes.h>

#define TELA_L 640
#define TELA_A 448

/* Liga o GS (as duas telas, a textura da fonte) e o vsync. 0 = não ligou. */
int Tela_Ligar(void);

/* Começa um quadro (o pacote vazio, o ambiente do GS). */
void Tela_Comecar(void);

/* Manda o quadro, dorme até o vsync e mostra. Devolve os ticks do EE gastos em montar e desenhar (sem a espera). */
u32 Tela_Terminar(void);

/* Quantos vsyncs passaram desde o Tela_Ligar (o relógio da tela, 60 por segundo). */
u32 Tela_Vsyncs(void);

/* As cores: RGBA com o alfa do GS (128 = opaco). */
u32 Tela_RGBA(int r, int g, int b, int a);
u32 Tela_Matiz(float h, int a);

/* O fundo animado (o degradê, os raios, as ondas e as bolhas). */
void Tela_Fundo(float t);

/* Os enfeites. */
void Tela_Painel(float x0, float y0, float x1, float y1);
void Tela_Barra(float x0, float y0, float x1, float y1, float t);
void Tela_Anel(float cx, float cy, float t);
void Tela_Retangulo(float x0, float y0, float x1, float y1, u32 rgba);
/* uma barra de medida: o fundo e a parte cheia (0..1) com o degradê do estilo */
void Tela_Medidor(float x0, float y0, float x1, float y1, float cheio, u32 cor);
/* o LED redondo (o brilho da textura) */
void Tela_Led(float x, float y, float tam, u32 rgba);

/* O texto (UTF-8, com os acentos do português). esc: 1 = 6 pixels por letra, 2 = 12. */
void Tela_Texto(float x, float y, int esc, u32 rgba, const char *s);
void Tela_TextoSombra(float x, float y, int esc, u32 rgba, const char *s);
int Tela_Largura(const char *s, int esc);

/* 1 se o pacote do quadro estourou (o desenho foi cortado) desde o Tela_Comecar. */
int Tela_Estourou(void);

/* Os bytes de VRAM do GS que a Central reservou (as duas telas e a textura): medido pelo alocador do libgraph. */
u32 Tela_VramUsada(void);

/* O endereço da tela que a TV mostra agora (para o leitor do GS, se preciso). */
int Tela_Mostrada(void);

/* ES18, o monitor: a tela que a TV mostra, reduzida pelo próprio GS (o desenho da tela como textura, com o filtro
 * bilinear, em duas passadas de metade: cada ponto é a média de 4x4 pixels) numa área pequena da VRAM em 16 bits, e lida
 * pelo EE. alta = 0: MINI_L x MINI_A (35 KB); alta = 1: MEIO_L x MEIO_A (o modo alta, 140 KB). dst recebe os pixels no
 * formato do GS em 16 bits (5 bits de R, G e B, do bit 0 para cima) e cabe MEIO_L x MEIO_A. Chamar logo depois do
 * Tela_Terminar. Devolve 1 se leu, com a largura e a altura. */
#define MINI_L 160
#define MINI_A 112
#define MEIO_L 320
#define MEIO_A 224
int Tela_Miniatura(u16 *dst, int alta, int *largura, int *altura);

#endif
