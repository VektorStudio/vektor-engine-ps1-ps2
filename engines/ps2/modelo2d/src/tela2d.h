/*
 * A parte do PS2 da engine 2D (item 51e): a tela de 640x448 pelo GS, com a tela lógica do núcleo 2D (320x224)
 * desenhada em dobro (cada pixel do jogo vira 2x2, a pixel art fica nítida: o GS lê o texel mais perto), os sons pelo
 * audsrv (SPU2) e o save pelo cartão (cartao.c, o mesmo da engine 3D, com o ícone do navegador da BIOS).
 * As texturas e os sons vêm de src/jogo2d_dados.c (gerado pelo Studio, Jogo2dGerador): atlas de 8 bits com a paleta de
 * 256 cores na ordem CSM1 do GS (a cor 0 transparente, cortada pelo teste de alfa) e os sons no formato APCM do audsrv.
 */
#ifndef TELA2D_H
#define TELA2D_H

#include "nucleo2d.h"

#define T2_TELA_W 320
#define T2_TELA_H 224
#define T2_ESCALA 2
#define T2_GS_W (T2_TELA_W * T2_ESCALA)
#define T2_GS_H (T2_TELA_H * T2_ESCALA)
#define T2_ATLAS_MAX 24

typedef struct { int w, h, bits; const unsigned char *tex; const void *clut; } T2Atlas;
typedef struct { const unsigned char *dados; int tamanho; int taxa; } T2Som;

extern const N2Jogo g_Jogo2d;
extern const T2Atlas g_Atlas2d[];
extern const int g_Atlas2dCount;
extern const T2Som g_Sons2d[];

typedef void (*T2Log)(const char *fmt, ...);

/* liga o GS (as duas telas), sobe as texturas e a fonte; devolve quantos atlas subiram (bytes = VRAM usada) */
int T2_Iniciar(T2Log log, int *bytes);
/* liga o som (o libsd e o audsrv dentro do ELF) e carrega os sons; devolve quantos carregaram (-1 = sem som) */
int T2_Sons(void);
/* o quadro: começar (o pacote, a tela de trás), terminar (manda ao GS, espera o desenho e o VSync, mostra) */
void T2_Comecar(void);
void T2_Terminar(void);
/* um texto em pixels da tela de verdade (640x448), para o FPS */
void T2_TextoGs(int x, int y, const char *s, int r, int g, int b);
/* lê de volta uma faixa da tela que acabou de ser mostrada (640 pixels de 32 bits por linha) */
void T2_LerTela(unsigned int *dst, int y, int linhas);
/* o tamanho do último pacote (qwords) e se faltou espaço */
int T2_Qwords(void);
int T2_Faltou(void);

#endif
