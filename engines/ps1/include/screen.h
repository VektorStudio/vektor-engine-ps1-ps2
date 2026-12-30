/*
 * RESOLUÇÃO DA TELA (o screen_config.h é gerado pelo Studio a partir do game_flow.json).
 *
 * A interface (HUD, menus, caixas, fades) foi desenhada numa tela de 320x240: SX/SY levam essas posições para a tela
 * de verdade (256/320/368/512/640 x 240/480). A fonte da BIOS (8x8, 36 colunas; 30 na tela de 256) fica numa área
 * centrada, da linha 16 até 16 do fim; com 480 linhas sobram 30 linhas de texto, e o que é "de baixo" (mensagens,
 * legendas) ou "do meio" pula elas (Text_BiosPad, font.h).
 *
 * A projeção da GTE (H/Z) é a mesma nas duas direções; numa tela mais larga (ou mais alta) a câmera estica as
 * linhas X/Y da matriz (Screen_SetGteMatrix), e o campo de visão e a proporção 4:3 na TV continuam os mesmos.
 * Com 320x240 tudo isso some na compilação (a tela padrão não paga nada).
 *
 * 480 linhas: entrelaçado, um framebuffer só (dois não cabem na VRAM). O GPU desenha só as linhas do campo que não
 * está na tela (GP0(E1h) bit 10 = 0, o dfe do DRAWENV); por isso o fundo não pode ser o preenchimento do
 * PutDrawEnv (o preenchimento da VRAM apaga os dois campos e a tela pisca) e vira um TILE do tamanho da tela
 * (Screen_PutDrawEnv), que respeita o campo.
 */
#ifndef PS1_SCREEN_H
#define PS1_SCREEN_H

#include <stdint.h>
#include <psxgpu.h>
#include <psxgte.h>
#include "screen_config.h"

#define SX(x) ((x) * SCREEN_W / 320)
#define SY(y) ((y) * SCREEN_H / 240)

/* a área da fonte da BIOS (FNT_X, FNT_W, FNT_COLS...) está no screen_config.h */

#if SCREEN_W == 320 && SCREEN_H == 240
#define Screen_SetGteMatrix(m) \
    do { \
        gte_SetRotMatrix((MATRIX *)(m)); \
        gte_SetTransMatrix((MATRIX *)(m)); \
    } while (0)
#else
static inline void Screen_SetGteMatrix(const MATRIX *m) {
#if SCREEN_WIDTH_COUNT > 1
    if (SCREEN_W == 320 && SCREEN_H == 240) { /* largura escolhida no jogo: na tela padrão, sem a conta */
        gte_SetRotMatrix((MATRIX *)m);
        gte_SetTransMatrix((MATRIX *)m);
        return;
    }
#endif
    MATRIX s = *m;
    for (int c = 0; c < 3; c++) {
        s.m[0][c] = (int16_t)((int32_t)m->m[0][c] * SCREEN_W / 320);
        s.m[1][c] = (int16_t)((int32_t)m->m[1][c] * SCREEN_H / 240);
    }
    s.t[0] = m->t[0] * SCREEN_W / 320;
    s.t[1] = m->t[1] * SCREEN_H / 240;
    /* o asm da GTE só recebe o endereço: sem esta barreira o compilador pode nem gravar a cópia */
    __asm__ volatile("" ::: "memory");
    gte_SetRotMatrix(&s);
    gte_SetTransMatrix(&s);
}
#endif

/* Troca a largura da tela no jogo (Opções, SCREEN_WIDTHS): ambientes de vídeo, centro da GTE e fonte da BIOS. main.c. */
void Screen_ApplyWidth(int16_t w);
/* F51 (08/12/2026): a tela dividida (main.c): ligar com a câmera da metade de baixo (o olho e o alvo, em unidades; 1 m =
 * 1024); a de cima segue a câmera do jogo. Desligar: ligar = 0. A de baixo desenha a sala, o jogador, os inimigos, os NPCs
 * e os sprites; os efeitos e o HUD ficam na de cima e na tela inteira. */
void Tela_Dividida(int ligar, const int32_t olho[3], const int32_t alvo[3]);
/* F59 (08/12): quebra a entidade da sala ativa: ela some do desenho e da colisão e vira PEDACOS_CACOS cacos na cor dela,
 * que caem, quicam e dormem (vidro = somem em 5 s). Devolve quantos cacos saíram (0 = não há ou já quebrada). */
int Objeto_Quebrar(uint32_t entidade, int vidro);

/* Os ambientes de vídeo do jogo: dois buffers W x 240, ou um só W x 480 entrelaçado. */
static inline void Screen_DefaultEnvs(DISPENV disp[2], DRAWENV draw[2]) {
#if SCREEN_INTERLACED
    for (int i = 0; i < 2; i++) {
        SetDefDispEnv(&disp[i], 0, 0, SCREEN_W, SCREEN_H);
        SetDefDrawEnv(&draw[i], 0, 0, SCREEN_W, SCREEN_H);
        disp[i].isinter = 1;
        draw[i].dfe = 0; /* não desenhar no campo que está na tela */
    }
#else
    SetDefDispEnv(&disp[0], 0, 0, SCREEN_W, SCREEN_H);
    SetDefDrawEnv(&draw[0], 0, SCREEN_H, SCREEN_W, SCREEN_H);
    SetDefDispEnv(&disp[1], 0, SCREEN_H, SCREEN_W, SCREEN_H);
    SetDefDrawEnv(&draw[1], 0, 0, SCREEN_W, SCREEN_H);
#endif
}

/* PutDrawEnv com o fundo: no entrelaçado, um TILE do tamanho da tela no lugar do preenchimento da VRAM */
static inline void Screen_PutDrawEnv(DRAWENV *env) {
#if SCREEN_INTERLACED
    uint8_t bg = env->isbg;
    env->isbg = 0;
    PutDrawEnv(env);
    env->isbg = bg;
    if (bg) {
        static TILE t;
        setTile(&t);
        setXY0(&t, 0, 0);
        setWH(&t, SCREEN_W, SCREEN_H);
        setRGB0(&t, env->r0, env->g0, env->b0);
        DrawPrim(&t);
    }
#else
    PutDrawEnv(env);
#endif
}

#endif
