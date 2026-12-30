/*
 * ES5 (29/11/2026): a telemetria do jogo no PS1, as mesmas linhas do PS2 (engines/ps2/modelo3d/src/telemetria.h), para
 * o mesmo tools/prds/telemetria.py e a Cena do Studio lerem:
 *   PRDS:POS q=<quadro> sala=<sala> x= y= z= cam=<graus> chao=<0/1> ms=<tempo do quadro>     (10 vezes por segundo)
 *   PRDS:EVT q=<quadro> tipo=<sala|salto|lento|queda|preso> sala=<sala> x= y= z= ...           (quando acontece)
 * Em inteiros (o PS1 não tem FPU): a posição em milímetros com o Y para cima (o x, y, z do registro saem em metros
 * com 2 casas), o tempo do quadro em décimos de ms. Só a conta: o laço do jogo passa tudo a cada quadro e o texto vai
 * para a função de saída (o printf do TTY no jogo; o autoteste conta as linhas). Liga no build com make TELEMETRIA=1.
 */
#ifndef PS1_TELEMETRIA_H
#define PS1_TELEMETRIA_H

#include <stdint.h>

typedef void (*TelemLog)(const char *linha);

typedef struct {
    int32_t quadro;
    int32_t ms10;      /* o tempo deste quadro em décimos de ms (2 vblanks do NTSC = 334) */
    int32_t lento_ms10; /* o limite do "lento" (o orçamento do quadro do jogo mais a folga) */
    const char *sala;  /* o nome da sala; NULL = sem sala */
    int32_t x, y, z;   /* os pés do jogador em mm, o Y para cima */
    int32_t cam;       /* a direção da câmera em graus */
    int32_t no_chao;
    int32_t tem_chao;  /* 1 se chao_y vale */
    int32_t chao_y;    /* a altura do chão embaixo dos pés, em mm, o Y para cima */
    int32_t quer_andar;
} TelemQuadro;

void Telem_Iniciar(TelemLog log);
void Telem_Quadro(const TelemQuadro *q);
/* 1 = os 600 quadros simulados dão as linhas certas (as mesmas contas do TELEMETRIATEST do PS2) */
int Telem_Teste(char *msg, int max);

#endif
