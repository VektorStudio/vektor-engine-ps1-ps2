/* SW2 (21/11/2026): os autotestes da colisão do PS1 rodando no PC, com as salas do MeuJogoPS1. Os mesmos números do
 * TERRAINTEST e do GRIDTEST do emulador; aqui com os detectores do gcc (tools/verify/host_c.py). */
#include <stdio.h>
#include <stdint.h>
#include "collision.h"

/* o que a colisão pergunta ao resto do jogo: nenhum item pego, nenhuma entidade escondida */
uint32_t Interaction_Items(void) { return 0; }
int RoomState_Hidden(uint16_t room, uint32_t ent) { (void)room; (void)ent; return 0; }

static int Rodar(const char *nome, int (*t)(char *, int)) {
    char msg[256];
    int ok = t(msg, (int)sizeof msg);
    printf("HOST:%s %s %s\n", nome, ok ? "OK" : "FAIL", msg);
    return ok;
}

int main(void) {
    int ok = Rodar("TERRAINTEST", Collision_TerrainTest);
    ok &= Rodar("GRIDTEST", Collision_GridTest);
    ok &= Rodar("FORMASTEST", Collision_FormasTest);
    ok &= Rodar("RECUOTEST", Collision_RecuoTest);
    return ok ? 0 : 1;
}
