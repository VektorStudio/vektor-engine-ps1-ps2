/* PRDS10: o jogo de demonstração do agente, no PC (o teste tools/verify/tests/test_prds_agente.py compila com o gcc e
 * passa a saída ao tools/prds/analise.py). 600 quadros: o jogador e 3 NPCs andando, as colisões, um golpe, o som, as
 * cargas, a memória, o desenho, a física e uma exceção no quadro 500. As linhas saem no stdout, como no host: do PS2. */
#include <stdio.h>
#include <time.h>

#include "prds_agente.h"

static void Enviar(const char *l, int critica, void *ctx)
{
    (void)ctx;
    (void)critica; /* no PC tudo sai na ordem; no console a crítica passa na frente na fila da rede */
    printf("%s\n", l);
}

static uint32_t Relogio(void) { return (uint32_t)clock(); }

int main(void)
{
    PrdsAg_Iniciar(Enviar, NULL, Relogio, (uint32_t)(CLOCKS_PER_SEC / 1000 ? CLOCKS_PER_SEC / 1000 : 1));
    PrdsAg_Recurso("textura", "chao.tm2", 32768);
    PrdsAg_Recurso("modelo", "npc.mdl", 18000);
    static const char *const ia[] = {"patrulha", "alerta", "ataque"};
    for (uint32_t q = 1; q <= 600; q++) {
        for (int i = 0; i < 4; i++) {
            float x = (float)(i * 2) + (float)q * 0.01f;
            PrdsAg_Entidade(i, i == 0 ? "jogador" : "npc", x, 0.0f, (float)i, i == 0 ? "-" : ia[(q / 200) % 3], q % 60 < 30 ? "andar" : "parado");
        }
        if (q % 120 == 0) PrdsAg_Colisao(0, 1, 1.0f, 0.0f, 2.0f);
        if (q == 300) PrdsAg_Hitbox(0, 2, 12.5f);
        if (q % 150 == 0) PrdsAg_Audio("passos", 3);
        if (q % 60 == 0) {
            PrdsAg_Memoria(9000000u + q * 10u, 20000000u, 120u + q / 60u);
            PrdsAg_Desenho(4200u, 14u, 900u);
            PrdsAg_Fisica(5u, 40u, 0.42f);
        }
        if (q == 500) PrdsAg_Excecao(7u, 0x00123456u, "teste_da_demo");
        PrdsAg_Quadro(q, q >= 400 && q < 410 ? 24.0f : 16.6f);
    }
    printf("DEMO custo_ms=%.3f cortadas=%u\n", (double)PrdsAg_CustoMs(), (unsigned)PrdsAg_Cortadas());
    return 0;
}
