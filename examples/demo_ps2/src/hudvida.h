/*
 * A vida na tela (o porte dos 4 estilos de barra do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18). Monta
 * retângulos chapados para a camada 2D (camada2d.c) desenhar, dentro da caixa (x, y, l, a) em pixels:
 *   - HUD_BARRA: o fundo escuro, o preenchimento da largura da vida e a moldura;
 *   - HUD_SEGMENTOS: 10 blocos com um vão entre eles, os acesos pela vida;
 *   - HUD_ECG: a linha do batimento correndo da direita para a esquerda (mais depressa com a vida baixa);
 *   - HUD_ORBE: um círculo em faixas que enche de baixo para cima.
 * A cor vai do verde (vida cheia) ao amarelo e ao vermelho (menos de 25%). Um jogo usa um estilo só.
 */
#ifndef PS2_HUDVIDA_H
#define PS2_HUDVIDA_H

enum { HUD_BARRA, HUD_SEGMENTOS, HUD_ECG, HUD_ORBE };

typedef struct {
    int x, y, l, a;
    int r, g, b, alfa; /* a cor de 0 a 255 e o alfa do GS (128 = opaco) */
} HudRet;

/* Monta o estilo com a vida de 0 a 1 e o tempo em segundos (o ECG anda com ele); põe até max retângulos em out e
 * devolve quantos. */
int HudVida_Montar(int estilo, float vida, float tempo, int x, int y, int l, int a, HudRet *out, int max);
/* HUDTEST: cada estilo cabe na caixa, a barra e os segmentos seguem a vida, o ECG anda com o tempo, o orbe enche de
 * baixo, a cor fica vermelha com a vida baixa e o limite de retângulos é respeitado. */
int HudVida_Teste(char *msg, int max);

#endif
