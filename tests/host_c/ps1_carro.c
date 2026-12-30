/* KC1-KC5 (21/11/2026): os autotestes do kit de corrida do PS1 (o carro, a pista, as voltas, o rival e a câmera)
 * rodando no PC, com os detectores do gcc (tools/verify/host_c.py). */
#include <stdio.h>
#include "carro.h"
#include "pista.h"
#include "rival.h"
#include "camera_carro.h"
#include "corrida.h"

int main(void) {
    char msg[512];
    int ok = Carro_Teste(msg, (int)sizeof msg);
    printf("HOST:CARROTEST %s %s\n", ok ? "OK" : "FAIL", msg);
    int ok2 = Pista_Teste(msg, (int)sizeof msg);
    printf("HOST:PISTATEST %s %s\n", ok2 ? "OK" : "FAIL", msg);
    int ok3 = Rival_Teste(msg, (int)sizeof msg);
    printf("HOST:RIVALTEST %s %s\n", ok3 ? "OK" : "FAIL", msg);
    int ok4 = CameraCarro_Teste(msg, (int)sizeof msg);
    printf("HOST:CAMCARROTEST %s %s\n", ok4 ? "OK" : "FAIL", msg);
    int ok5 = Carro_SuspensaoTeste(msg, (int)sizeof msg);
    printf("HOST:SUSPENSAOTEST %s %s\n", ok5 ? "OK" : "FAIL", msg);
    int ok6 = CameraCarro_ModosTeste(msg, (int)sizeof msg);
    printf("HOST:CAMMODOSTEST %s %s\n", ok6 ? "OK" : "FAIL", msg);
    int ok7 = Corrida_Teste(msg, (int)sizeof msg);
    printf("HOST:CORRIDATEST %s %s\n", ok7 ? "OK" : "FAIL", msg);
    int ok8 = CameraTv_FocoTeste(msg, (int)sizeof msg); /* F63 */
    printf("HOST:TVFOCOTEST %s %s\n", ok8 ? "OK" : "FAIL", msg);
    return ok && ok2 && ok3 && ok4 && ok5 && ok6 && ok7 && ok8 ? 0 : 1;
}
