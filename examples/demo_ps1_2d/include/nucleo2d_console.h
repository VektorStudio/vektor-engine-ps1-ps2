/*
 * O que cada console faz para o núcleo 2D (nucleo2d.h). O PS1 implementa em src/tela2d_ps1.c e o PS2 em
 * src/tela2d_ps2.c. Coordenadas: pixels da tela lógica (o 0,0 em cima à esquerda).
 */
#ifndef NUCLEO2D_CONSOLE_H
#define NUCLEO2D_CONSOLE_H

/* o bloco de lado "tam" que está em (u, v) no atlas, na tela em (sx, sy) */
void C2_Bloco(int atlas, int u, int v, int tam, int sx, int sy);
/* o retângulo r do atlas com o canto de cima à esquerda em (sx, sy); espelho = virado na horizontal; pisca = meio apagado */
void C2_Sprite(int atlas, int u, int v, int w, int h, int sx, int sy, int espelho, int pisca);
/* um retângulo cheio (o HUD, o fundo) */
void C2_Retangulo(int x, int y, int w, int h, int r, int g, int b);
/* um texto (a fonte do console) */
void C2_Texto(int x, int y, const char *s);
/* um som do núcleo (N2S_*) */
void C2_Som(int som);
/* o save: 1 = gravou / leu; 0 = sem cartão ou sem save */
int C2_Salvar(const unsigned char *dados, int n);
int C2_Carregar(unsigned char *dados, int n);

#endif
