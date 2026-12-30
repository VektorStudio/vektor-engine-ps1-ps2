#include "ogg_leitor.h"

#include <stdio.h>
#include <string.h>
#include <malloc.h>

/*
 * Por que própria: o libogg do ps2sdk-ports recusa as páginas cujo número de série tem o bit 31 ligado no PCSX2 com a
 * BIOS de verdade, e o ffmpeg escolhe o número de série ao acaso. A causa: o compilador junta os 4 bytes do número de
 * série numa leitura desalinhada (LWL/LWR), e o valor de 32 bits com o bit 31 ligado não fica com o sinal estendido do
 * jeito que a comparação de 64 bits espera. Aqui o número de série é comparado byte a byte.
 * Uma página: "OggS", versão (0), flags (1 = continua o pacote da anterior, 2 = começo do fluxo, 4 = fim), posição
 * (64 bits), número de série, número da página, CRC, n segmentos e a tabela de n tamanhos (0 a 255); um pacote é a soma
 * dos segmentos até o primeiro menor que 255 (ele pode continuar na página seguinte).
 */

int Ogg_Iniciar(OggLeitor *l, const unsigned char *dados, int tamanho, int pac_max)
{
    memset(l, 0, sizeof *l);
    l->dados = dados;
    l->tam = tamanho;
    l->pac_max = pac_max;
    l->pac = (unsigned char *)malloc((size_t)pac_max);
    if (!l->pac) {
        snprintf(l->erro, sizeof l->erro, "sem memoria para o pacote do Ogg");
        return 0;
    }
    return 1;
}

/* vai para a próxima página do fluxo escolhido (ou de qualquer fluxo, se qualquer); 0 = acabou o arquivo */
static int ProximaPagina(OggLeitor *l, int qualquer)
{
    while (l->pos + 27 <= l->tam) {
        const unsigned char *p = l->dados + l->pos;
        if (memcmp(p, "OggS", 4) != 0 || p[4] != 0) {
            l->pos++; /* procura o próximo "OggS" */
            continue;
        }
        int n = p[26];
        if (l->pos + 27 + n > l->tam) return 0;
        int corpo = 0;
        for (int i = 0; i < n; i++) corpo += p[27 + i];
        if (l->pos + 27 + n + corpo > l->tam) return 0;
        l->pos += 27 + n + corpo;
        if (!qualquer && memcmp(p + 14, l->serie, 4) != 0) continue; /* outro fluxo: pula */
        l->pag = p;
        l->seg_n = n;
        l->seg_i = 0;
        l->dado_pos = 27 + n;
        return 1;
    }
    return 0;
}

int Ogg_ProximoFluxo(OggLeitor *l, ogg_packet *op)
{
    for (;;) {
        if (!ProximaPagina(l, 1)) return 0;
        if (!(l->pag[5] & 2)) continue; /* só as páginas que começam um fluxo */
        memcpy(l->serie, l->pag + 14, 4);
        l->pacotes = 0;
        if (Ogg_Pacote(l, op)) return 1;
    }
}

int Ogg_Pacote(OggLeitor *l, ogg_packet *op)
{
    if (!l->pag) return 0;
    l->pac_n = 0;
    for (;;) {
        while (l->seg_i < l->seg_n) {
            int t = l->pag[27 + l->seg_i++];
            if (l->pac_n + t > l->pac_max) {
                snprintf(l->erro, sizeof l->erro, "pacote do Ogg maior que %d bytes", l->pac_max);
                return 0;
            }
            memcpy(l->pac + l->pac_n, l->pag + l->dado_pos, (size_t)t);
            l->pac_n += t;
            l->dado_pos += t;
            if (t < 255) { /* fim do pacote */
                memset(op, 0, sizeof *op);
                op->packet = l->pac;
                op->bytes = l->pac_n;
                op->b_o_s = l->pacotes == 0;
                op->granulepos = -1;
                op->packetno = l->pacotes++;
                return 1;
            }
        }
        if (!ProximaPagina(l, 0)) return 0;
    }
}

void Ogg_Fechar(OggLeitor *l)
{
    /* (free) sem a barreira do quadro em paralelo (quadro.h, DT-303): o buffer da música não está na cadeia do desenho, e
     * a barreira aqui parava o quadro em montagem no vsync (o percurso do Farol: quadros de 27 ms na troca de faixa) */
    if (l->pac) (free)(l->pac);
    l->pac = 0;
    l->pag = 0;
}
