/* SW2 (21/11/2026): os autotestes da lógica do PS2 que não usam o hardware (o LZ4 do pacote, a versão do save, o campo
 * de fluxo) rodando no PC, com os detectores do gcc (tools/verify/host_c.py). */
#include <stdio.h>
#include "lz4.h"
#include "savever.h"
#include "campo.h"
/* AE6 (29/11/2026): mais módulos sem hardware: o pacote da rede (o que chega de fora), o jogador e o IK */
#include "rede_pacote.h"
#include "jogador.h"
#include "ik.h"
#include "fantasma.h"
#include "pedacos.h"
/* F55 (07/12/2026): a luz assada e as sondas de luz */
#include "luz_assada.h"
/* F61 e F50 (07/12/2026): o corpo mole (a conta em C) e os enigmas */
#include "ragdoll.h"
#include "enigma.h"

static int Rodar(const char *nome, int (*t)(char *, int)) {
    char msg[256];
    int ok = t(msg, (int)sizeof msg);
    printf("HOST:%s %s %s\n", nome, ok ? "OK" : "FAIL", msg);
    return ok;
}

int main(void) {
    int ok = Rodar("LZ4TEST", Lz4_Teste);
    ok &= Rodar("SAVEVERTEST", Save_Teste);
    ok &= Rodar("CAMPOTEST", Campo_Teste);
    ok &= Rodar("PACOTETEST", Rede_TestePacote);
    ok &= Rodar("LOTETEST", Rede_TesteLote);
    ok &= Rodar("DEGRAUTEST", Jogador_TesteDegrau);
    ok &= Rodar("QUINATEST", Jogador_TesteQuina);
    ok &= Rodar("RAMPATEST", Jogador_TesteRampa);
    ok &= Rodar("FANTASMATEST", Fantasma_Teste);
    ok &= Rodar("FANTASMATVTEST", Fantasma_TesteTv);
    ok &= Rodar("PEDACOSTEST", Pedacos_Teste);
    ok &= Rodar("AGUATEST", Jogador_TesteAgua);
    ok &= Rodar("IKTEST", Ik_Teste);
    ok &= Rodar("LUZASSADATEST", LuzAssada_Teste);
    ok &= Rodar("SONDATEST", LuzAssada_TesteSondas);
    ok &= Rodar("RAGDOLLTEST", Ragdoll_Teste);
    ok &= Rodar("ENIGMATEST", Enigma_Teste);
    return ok ? 0 : 1;
}
