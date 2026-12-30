/* PROVA.EXE (BC25): o programa de prova do menu Ferramentas da bancada do PS1. Só entra no disco do gate (BANCADA_TESTE):
 * a bancada o abre pelo mesmo caminho das ferramentas de verdade (o LoadExec da BIOS), e ele escreve uma linha no TTY que
 * o gate procura. Não mexe em nada: escreve a linha e para. */
#include <psxapi.h>
#include <stdio.h>

int main(void)
{
    printf("PS1ENGINE:BANCADA FERRAMENTA PROVA abriu pelo menu (LoadExec da BIOS)\n");
    for (;;) {
    }
    return 0;
}
