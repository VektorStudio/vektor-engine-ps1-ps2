/* F49 e F50 (04/12/2026): as combinações de itens, o segredo da inspeção e os enigmas do PS1 no PC (os mesmos
 * COMBINATEST e ENIGMATEST do emulador). */
#include <stdio.h>
#include "enigma.h"
#include "fantasma.h"
#include "inventory.h"
#include "pedacos.h"

int main(void) {
    char msg[200];
    int ok = Inventory_CombineTest(msg, (int)sizeof msg);
    printf("HOST:COMBINATEST %s %s\n", ok ? "OK" : "FAIL", msg);
    int ok2 = Enigma_Teste(msg, (int)sizeof msg);
    printf("HOST:ENIGMATEST %s %s\n", ok2 ? "OK" : "FAIL", msg);
    int ok3 = Fantasma_Teste(msg, (int)sizeof msg);
    printf("HOST:FANTASMATEST %s %s\n", ok3 ? "OK" : "FAIL", msg);
    int ok4 = Pedacos_Teste(msg, (int)sizeof msg);
    printf("HOST:PEDACOSTEST %s %s\n", ok4 ? "OK" : "FAIL", msg);
    int ok5 = Fantasma_TesteTv(msg, (int)sizeof msg);
    printf("HOST:FANTASMATVTEST %s %s\n", ok5 ? "OK" : "FAIL", msg);
    return ok && ok2 && ok3 && ok4 && ok5 ? 0 : 1;
}
