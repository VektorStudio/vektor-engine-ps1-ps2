/*
 * KC5 (28/11/2026, o kit de corrida): o replay, o HUD e o som do motor do carro do PS1, em inteiros.
 * O replay grava o estado do carro a cada quadro num anel que o jogo dá (o tamanho é dele: 1.800 quadros = 60 s a 30 fps
 * em 28,8 KB) e toca do mais velho ao mais novo; o HUD monta o texto da velocidade, da marcha, do rpm e das voltas; o som
 * do motor é o tom da amostra pela rotação (a amostra gravada na marcha lenta toca no tom 0x1000 do SPU).
 */
#ifndef CORRIDA_H
#define CORRIDA_H
#include <stdint.h>
#include "carro.h"
#include "pista.h"

/* Um quadro do replay: a posição, o rumo, a velocidade e o rpm (o bastante para desenhar o carro e tocar o motor). */
typedef struct {
    int32_t x, z;
    int16_t rumo, v_dms; /* v em decímetros por segundo (até 3.276 m/s) */
    int16_t rpm, marcha;
} ReplayQuadro;

typedef struct {
    ReplayQuadro *anel; /* do jogo */
    int32_t cap;        /* quantos quadros cabem */
    int32_t n;          /* quantos foram gravados (até cap) */
    int32_t prox;       /* onde vai o próximo */
} Replay;

void Replay_Comecar(Replay *r, ReplayQuadro *anel, int32_t cap);
/* Grava o quadro de agora (o mais velho sai quando o anel enche). */
void Replay_Gravar(Replay *r, const Carro *c);
/* O quadro i do replay (0 = o mais velho gravado): o carro só com o que o replay guardou. Devolve 0 fora do que há. */
int Replay_Tocar(const Replay *r, int32_t i, Carro *c);

/* O texto do HUD: "123 KM/H  4  6200 RPM" e "VOLTA 2  0:58.12  MELHOR 0:57.40" (os tempos em quadros de 60 Hz). */
void CarroHud_Texto(char *linha1, int max1, char *linha2, int max2, const Carro *c, const PistaEstado *e);
/* O tom do SPU para o som do motor: 0x1000 na rpm_lenta, subindo com a rotação, até o máximo do SPU (0x3FFF). */
uint16_t CarroSom_Tom(int32_t rpm, int32_t rpm_lenta);

/* KC5: o autoteste do replay, do HUD e do som do motor. 1 = passou. */
int Corrida_Teste(char *msg, int max);
#endif
