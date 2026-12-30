/* O agente do jogo, o SDK de instrumentação do PRDS (PRDS10, 28/11/2026).
 *
 * O jogo chama estas funções nos pontos que importam e o agente escreve as linhas PRDS: (as mesmas do telemetria.c da
 * engine: "PRDS:<tipo> chave=valor ..."), que a função de envio dada pelo jogo leva ao PC (a rede da telemetria, o
 * printf do host:, o REGISTRO.TXT). O motor de análise do PC (tools/prds/analise.py) lê as linhas.
 *
 * Não pesa o jogo: nada de malloc nem conta em double (só o snprintf promove o float, como no telemetria.c); no máximo PRDS_AG_LINHAS_POR_QUADRO linhas por quadro (o resto é
 * contado em "cortadas"); cada entidade sai no máximo a cada PRDS_AG_ENT_A_CADA quadros; o custo (o tempo gasto aqui,
 * pelo relógio que o jogo dá) é medido e vai na linha PRDS:AG.
 *
 * C puro (stdint), compila no EE e no PC (o teste tools/verify/tests/test_prds_agente.py). */
#ifndef PRDS_AGENTE_H
#define PRDS_AGENTE_H

#include <stdint.h>

#define PRDS_AG_LINHAS_POR_QUADRO 4
#define PRDS_AG_ENT_A_CADA 10
#define PRDS_AG_RESUMO_A_CADA 60 /* quadros entre duas linhas PRDS:AG */
#define PRDS_AG_ENT_MAX 64

typedef void (*PrdsEnviar)(const char *linha, int critica, void *ctx);
typedef uint32_t (*PrdsRelogio)(void); /* um contador que sobe (no EE, o cpu_ticks) */

/* liga o agente: a função de envio, o relógio e quantos tiques dele há em 1 ms (no EE: 294912) */
void PrdsAg_Iniciar(PrdsEnviar enviar, void *ctx, PrdsRelogio relogio, uint32_t tiques_por_ms);

/* no fim de cada quadro: o número e o tempo dele em ms. A cada PRDS_AG_RESUMO_A_CADA quadros sai a PRDS:AG (o FPS, o
 * tempo médio e o pior, as linhas cortadas, o custo do agente) */
void PrdsAg_Quadro(uint32_t q, float ms);

/* as entidades (o jogador, os NPCs, os objetos): a posição, o estado da IA e a animação */
void PrdsAg_Entidade(int id, const char *tipo, float x, float y, float z, const char *estado, const char *anim);

/* os eventos */
void PrdsAg_Colisao(int a, int b, float x, float y, float z);
void PrdsAg_Hitbox(int atacante, int alvo, float dano);
void PrdsAg_Audio(const char *evento, int canal);
void PrdsAg_Recurso(const char *tipo, const char *nome, uint32_t bytes); /* uma textura, um modelo, um som carregado */
void PrdsAg_Memoria(uint32_t usado, uint32_t livre, uint32_t alocacoes);
void PrdsAg_Desenho(uint32_t triangulos, uint32_t lotes, uint32_t texturas_kb);
void PrdsAg_Fisica(uint32_t corpos, uint32_t testes, float ms);
/* a exceção (crítica: passa na frente na fila da rede, o PROTOCOLO_V1.md) */
void PrdsAg_Excecao(uint32_t codigo, uint32_t pc, const char *texto);

/* o que o agente gastou até agora, em ms, e as linhas que ele cortou */
float PrdsAg_CustoMs(void);
uint32_t PrdsAg_Cortadas(void);

#endif
