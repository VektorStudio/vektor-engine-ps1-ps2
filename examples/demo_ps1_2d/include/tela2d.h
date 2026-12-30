/*
 * A parte do PS1 da engine 2D (item 51d): a tela de 320x240 pela GPU, os sons pelo SPU e o save pelo cartão (a BIOS).
 * As texturas, os sons e o cabeçalho do save vêm de src/jogo2d_dados.c (gerado pelo Studio, Jogo2dGerador/Ps1Jogo2d).
 * A VRAM: as duas telas em (0,0) e (0,240); cada atlas numa coluna de 64 palavras a partir de x = 320 (10 colunas, em
 * y = 0 e 256); as paletas nas linhas 480 a 495 (x = 0); a fonte do SDK em (960, 0).
 */
#ifndef TELA2D_H
#define TELA2D_H

#include "nucleo2d.h"

#define T2_TELA_W 320
#define T2_TELA_H 240
#define T2_ATLAS_MAX 16

/* um atlas: w x h texels de 4 ou 8 bits, os índices como a GPU lê e a paleta (16 ou 256 cores BGR555) */
typedef struct { int w, h, bits; const unsigned char *tex; const void *clut; } T2Atlas;
/* um som: os blocos ADPCM do SPU (o VAG sem o cabeçalho) e a taxa */
typedef struct { const unsigned char *dados; int tamanho; int taxa; } T2Som;

extern const N2Jogo g_Jogo2d;
extern const T2Atlas g_Atlas2d[];
extern const int g_Atlas2dCount;
extern const T2Som g_Sons2d[];
extern const char g_Save2dNome[];
extern const unsigned char g_Save2dCab[512];

/* liga a tela, o controle, o som e o cartão e sobe as texturas */
void T2_Iniciar(void);
/* os botões de agora (N2B_*) */
unsigned int T2_Botoes(void);
/* o quadro: começar (limpa a lista), terminar (espera o VSync e manda desenhar) */
void T2_Comecar(void);
void T2_Terminar(void);
/* espera o desenho acabar e lê de volta uma linha da tela que acabou de ser desenhada (320 pixels BGR555) */
void T2_LerLinha(int y, unsigned short *px);
/* lê de volta da VRAM a 1ª linha do atlas a; 1 = igual à do jogo */
int T2_ConferirAtlas(int a);
/* lê de volta da RAM do SPU o começo do som s; 1 = igual ao do jogo */
int T2_ConferirSom(int s);
/* quantos primitivos o último quadro usou (e se faltou espaço) */
int T2_Primitivos(void);
int T2_Faltou(void);

#endif
