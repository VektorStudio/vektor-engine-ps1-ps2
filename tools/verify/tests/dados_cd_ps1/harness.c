/*
 * AU5 (16/11/2026): o teste da leitura em segundo plano do CD (engines/ps1/src/cd_stream.c) no PC.
 *
 * Fora do console, o cd_stream.c usa a imitação do leitor que ele mesmo traz (o arquivo de 65.536 bytes, o leitor que
 * aceita os pedidos e a tampa sempre fechada). Confere os achados PS1-A05-* do registro docs/ps1/AUDITORIA_PS1.md:
 *   - ERR-001: o arquivo que não cabe em setores inteiros no buffer é recusado (antes passava do buffer);
 *   - ERR-003: a troca de disco com a tampa que nunca abre termina em erro (antes dizia "sucesso");
 *   - a leitura que cabe segue até o fim.
 * Cada falha sai numa linha "FALHA ..."; o código de saída é o número de falhas.
 */
#include <stdint.h>
#include <stdio.h>

#include "cd_stream.h"

void Music_CdBusy(void) {}

static int falhas = 0, conferidos = 0;
static void confere(int ok, const char *o)
{
    conferidos++;
    if (!ok) {
        falhas++;
        printf("FALHA %s\n", o);
    }
}

static uint8_t s_buf[65536 + 4096] __attribute__((aligned(4)));

int main(void)
{
    CdStream_Init();
    /* o arquivo da imitação tem 65.536 bytes: 32 setores */
    confere(CdStream_StartRead("\\A.BIN;1", s_buf, 65536), "a leitura que cabe exatamente foi recusada");
    for (int i = 0; i < 20 && CdStream_IsBusy(); i++) CdStream_Update();
    confere(CdStream_GetState() == CD_STREAM_COMPLETED, "a leitura que cabe não chegou ao fim");

    confere(!CdStream_StartRead("\\A.BIN;1", s_buf, 65535), "65.535 bytes de buffer: os 32 setores passariam do fim");
    confere(CdStream_GetState() == CD_STREAM_ERROR, "a leitura recusada deveria deixar o estado de erro");
    confere(!CdStream_StartRead("\\A.BIN;1", s_buf, 4096), "4.096 bytes de buffer: o arquivo de 65.536 não cabe");
    confere(!CdStream_IsBusy(), "a leitura recusada não pode deixar o leitor ocupado");

    confere(CD_HandleDiscSwap(1) == 0, "a troca de disco com a tampa que nunca abre deveria falhar");
    confere(CdStream_GetSwapStep() == CD_SWAP_ERROR, "a troca que falhou deveria marcar CD_SWAP_ERROR");

    printf("CONFERIDOS %d FALHAS %d\n", conferidos, falhas);
    return falhas;
}
