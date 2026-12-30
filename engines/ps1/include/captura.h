/* H7 (27/10): a captura de um quadro, o "RenderDoc do PS1". No build com -DPS1_CAPTURA_QUADRO=N, o quadro N do jogo
 * (contado desde o começo da partida) sai inteiro no TTY antes de ir para a GPU: cada pacote da ordering table na ordem
 * do desenho. O tools/ps1debug/quadro.py compila, roda, lê e remonta o quadro passo a passo (o desenho, a sobreposição
 * e o custo de cada primitiva). Fora desse build, nada disso existe no jogo. */
#ifndef CAPTURA_H
#define CAPTURA_H

#include <stdint.h>

/* Escreve no TTY os pacotes a partir da cabeça da ordering table (ot + tamanho - 1, com ClearOTagR). Devolve quantos. */
uint32_t Captura_Despejar(const uint32_t *ot_cabeca, uint32_t quadro);

#endif /* CAPTURA_H */
