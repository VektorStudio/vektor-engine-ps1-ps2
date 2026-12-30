/* ES5 (29/11/2026): o autoteste da telemetria do PS1 (engines/ps1/src/telemetria.c) rodando no PC, com os detectores
 * do gcc (tools/verify/host_c.py). */
#include <stdio.h>
#include "telemetria.h"

int main(void) {
    char msg[256];
    int ok = Telem_Teste(msg, (int)sizeof msg);
    printf("HOST:TELEMETRIATEST %s %s\n", ok ? "OK" : "FAIL", msg);
    return ok ? 0 : 1;
}
