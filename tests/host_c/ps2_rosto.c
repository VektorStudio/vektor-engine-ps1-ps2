/* N22 (29/11/2026): o rosto do personagem do PS2 (rosto.c: o piscar e a expressão) rodando no PC, com os detectores do
 * gcc (tools/verify/host_c.py). O personagem.c entra inteiro e o ligador descarta o resto (-ffunction-sections). */
#include <stdio.h>
#include "rosto.h"

int main(void) {
    char msg[256];
    int ok = Rosto_Teste(msg, (int)sizeof msg);
    printf("HOST:ROSTOTEST %s %s\n", ok ? "OK" : "FAIL", msg);
    return ok ? 0 : 1;
}
