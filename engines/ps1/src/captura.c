/* H7 (27/10): a captura de um quadro (ver captura.h). Anda pela ordering table como o DMA da GPU anda (psx-spx, "DMA2
 * linked list": cada pacote começa com uma palavra de cabeçalho, os 24 bits de baixo são o endereço do próximo e os 8 de
 * cima quantas palavras de comando vêm; 0xFFFFFF termina) e escreve cada pacote no TTY, em hexadecimal, na ordem em que
 * a GPU vai desenhar. O tools/ps1debug/quadro.py remonta o quadro passo a passo. */
#include "captura.h"
#include <stdio.h>

#define CAPTURA_MAX_PACOTES 24000u

/* uma linha por pacote: "PS1ENGINE:QPKT n w0 w1 ..." (um pacote do jogo tem até 16 palavras; os maiores são cortados e
 * o leitor do PC avisa) */
static char s_linha[16 + 16 * 9 + 24];

static char hex(uint32_t v) { return (char)(v < 10u ? '0' + v : 'a' + v - 10u); }

uint32_t Captura_Despejar(const uint32_t *ot_cabeca, uint32_t quadro) {
    const uint32_t *p = ot_cabeca;
    uint32_t pacotes = 0, palavras = 0;
    printf("PS1ENGINE:QUADRO inicio quadro=%u\n", (unsigned)quadro);
    while (p && pacotes < CAPTURA_MAX_PACOTES) {
        uint32_t h = *p, n = h >> 24, prox = h & 0xFFFFFFu;
        if (n) {
            uint32_t k = 0, m = n > 16u ? 16u : n;
            const char *pre = "PS1ENGINE:QPKT ";
            while (*pre) s_linha[k++] = *pre++;
            s_linha[k++] = hex(n >> 4);
            s_linha[k++] = hex(n & 15u);
            for (uint32_t i = 1; i <= m; i++) {
                uint32_t w = p[i];
                s_linha[k++] = ' ';
                for (int b = 28; b >= 0; b -= 4) s_linha[k++] = hex((w >> b) & 15u);
            }
            s_linha[k++] = '\n';
            s_linha[k] = 0;
            printf("%s", s_linha);
            pacotes++;
            palavras += n;
        }
        if (prox == 0xFFFFFFu) break;
        p = (const uint32_t *)(0x80000000u | prox);
    }
    printf("PS1ENGINE:QUADRO fim pacotes=%u palavras=%u\n", (unsigned)pacotes, (unsigned)palavras);
    return pacotes;
}
