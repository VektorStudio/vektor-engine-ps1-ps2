/*
 * AU7 (16/11/2026): o teste do som do PS1 (engines/ps1/src/spu_audio.c) no PC.
 *
 * Fora do console o spu_audio.c não fala com a SPU (as funções dela são vazias e o ENDX é 0); este arquivo confere a
 * parte que é conta: o PS1-A07-ERR-001 (a amostra que passaria do fim da RAM de som de 512 KB é recusada). O
 * PS1-A07-ERR-002 (o SPU_PlaySound sem o quadro do KEY_ON) depende do ENDX da SPU: quem prova é o SPUGROUPTEST do gate
 * do emulador.
 */
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "spu_audio.h"

void Options_ScaleVoice(int16_t *l, int16_t *r) { (void)l; (void)r; }

static int falhas = 0, conferidos = 0;
static void confere(int ok, const char *o)
{
    conferidos++;
    if (!ok) {
        falhas++;
        printf("FALHA %s\n", o);
    }
}

static uint8_t s_dados[256] __attribute__((aligned(4)));

int main(void)
{
    SPU_Init();
    confere(SPU_UploadSample(0x1000, s_dados, 64), "a amostra que cabe foi recusada");
    confere(SPU_UploadSample(SPU_RAM_TOTAL_SIZE - 64, s_dados, 64), "a amostra que termina no fim da RAM foi recusada");
    confere(!SPU_UploadSample(SPU_RAM_TOTAL_SIZE - 48, s_dados, 64), "a amostra que passa do fim da RAM de som foi aceita");
    confere(!SPU_UploadSample(0xFFFFFFF0u, s_dados, 64), "o endereço perto de 2^32 foi aceito (a soma dava a volta)");
    printf("CONFERIDOS %d FALHAS %d\n", conferidos, falhas);
    return falhas;
}
