/**
 * ==============================================================================
 * PS1 ENGINE - COLISÃO COM O CENÁRIO E TERRENO DO PISO
 * ==============================================================================
 * As caixas vêm do Studio (RoomCollision: a geometria na altura do corpo, juntada numa grade de 10 cm; as áreas das
 * portas e do final ficam livres). O jogador e os inimigos são círculos no chão: cada caixa empurra o círculo para
 * fora pelo ponto mais perto (2 passadas, para os cantos), então eles deslizam encostados nas paredes. A caixa de um
 * item some quando o jogador pega o item. Contas em inteiros, iguais às do RoomCollision.ResolveUnits do Studio.
 * ==============================================================================
 */
#ifndef COLLISION_H
#define COLLISION_H

#include <stdint.h>
#include "world_rooms.h"

/* Raio do jogador e dos inimigos no chão (0,25 m) */
#define COLLISION_RADIUS 256

/* KR3 (21/11/2026, a colisão por formas do kit RE2): o item_id da caixa (de 1 a 32 são os itens) com estes códigos faz a
 * caixa ser lida como outra forma dentro dela (a caixa segue como o envelope da busca rápida):
 * - o círculo inscrito (a coluna, o barril, a árvore): o centro da caixa e o raio de meia largura;
 * - a linha de (x0, z0) a (x1, z1), ou de (x0, z1) a (x1, z0) (a parede torta, o balcão na diagonal), com uma espessura
 *   pequena; o retângulo girado são 4 linhas. Só paredes (nunca COLLIDER_PISO). */
#define COLLIDER_FORMA_CIRCULO   0xC1
#define COLLIDER_FORMA_LINHA     0xC2
#define COLLIDER_FORMA_LINHA2    0xC3
/* F23: a caixa de chão (COLLIDER_PISO) com estes item_id é rampa: o topo sobe de y1 (o lado baixo) a y0 (o alto) no
 * sentido dela (o RoomCollision.RampaBase do Studio) */
#define COLLIDER_RAMPA_MAIS_X    0xB1
#define COLLIDER_RAMPA_MENOS_X   0xB2
#define COLLIDER_RAMPA_MAIS_Z    0xB3
#define COLLIDER_RAMPA_MENOS_Z   0xB4
#define COLLIDER_QUEDA           0xB5
#define COLLIDER_E_RAMPA(b) ((b)->item_id >= COLLIDER_RAMPA_MAIS_X && (b)->item_id <= COLLIDER_RAMPA_MENOS_Z)
#define COLLIDER_LINHA_ESPESSURA 64 /* ~6 cm de cada lado da linha */

/* Empurra (x, z) para fora das caixas da sala (unidades); foot_y = altura dos pés (Y para baixo). Devolve 1 se mexeu. */
int Collision_Resolve(const RoomDefinition *room, int32_t *x, int32_t *z, int32_t foot_y, int32_t radius);
/* O jogador não sai dos limites da sala (rooms.json "boundsMin/boundsMax", a 1ª caixa: os gatilhos das portas ficam
 * dentro dela), como os inimigos (game_combat.c). Achado pelo robô de QA (item 52a): no lado da câmera, sem parede, o
 * jogador andava para o vazio. Devolve 1 se segurou. */
int Collision_KeepInRoom(const RoomDefinition *room, int32_t *x, int32_t *z);
/* O círculo em (x, z) ainda entra em alguma caixa (mais de 4 unidades)? DT-414 (23/10): num vão mais estreito que o
 * jogador (a parede e um móvel a 41 cm, o jogador com 51 cm) os dois empurrões do Collision_Resolve brigam e o círculo
 * acaba dentro de uma das caixas; quem chama volta para a posição de antes (não cabe: não passa). */
int Collision_Penetra(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y, int32_t radius);

/* Degraus e quedas (caixas COLLIDER_PISO): o degrau mais alto que se sobe andando (35 cm), quanto se sobe por quadro,
 * a gravidade (por quadro²) e a queda máxima por quadro. Iguais às do RoomCollision do Studio. */
#define STEP_UP_PADRAO    358
#define STEP_RISE_PADRAO  60
#define GRAVITY_PADRAO    3
#define FALL_MAX_PADRAO   160 /* EF39 (21/11): ~9,4 m/s (era 80, ~4,7 m/s: a queda de mais de 1,5 m parecia flutuar) */
#define JUMP_SPEED_PADRAO 55 /* velocidade de saída do pulo (unidades por quadro): sobe ~52 cm e fica ~0,6 s no ar */
/* CP3 (03/12/2026): os valores que valem agora (os padrões acima, ou os do PARAM.BIN da sala: Param_Sala os põe aqui, uma
 * vez na troca de sala; o laço só lê a variável) */
extern int32_t g_FisDegrau, g_FisSubida, g_FisGravidade, g_FisQuedaMax, g_FisPulo;
extern int32_t g_FisPermitirPulo, g_FisImpedirQuedaBorda, g_FisAlturaDanoQueda;
#define STEP_UP    g_FisDegrau
#define STEP_RISE  g_FisSubida
#define GRAVITY    g_FisGravidade
#define FALL_MAX   g_FisQuedaMax
#define JUMP_SPEED g_FisPulo

/* Altura do chão em (x, z) para quem tem os pés em foot_y: o topo mais alto das caixas de chão que contêm o ponto e
 * estão até um degrau acima dos pés (0 = o chão da sala). Devolve 0 se a sala não tem caixa de chão. */
int Collision_GroundY(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y, int32_t *ground);

/* Um quadro de altura: sobe o degrau aos poucos (STEP_RISE), cai com gravidade (*fall = a velocidade da queda,
 * negativa = subindo num pulo) e para no chão. Numa sala sem caixa de chão, o chão é rest_y (a altura em que estava
 * antes de pular) e, parado no chão, não mexe em nada. */
void Collision_StepY(const RoomDefinition *room, int32_t x, int32_t z, int32_t *foot_y, int32_t *fall, int32_t rest_y);

/* Pulo: só se estiver parado no chão (sem cair). Começa a subida e devolve 1; no ar, devolve 0. */
int Collision_TryJump(const RoomDefinition *room, int32_t x, int32_t z, int32_t *foot_y, int32_t *fall, int32_t rest_y);

/* Impede saída acidental por borda com queda maior que STEP_UP quando g_FisImpedirQuedaBorda != 0. Devolve 1 se travou. */
int Collision_BordaSegura(const RoomDefinition *room, int32_t old_x, int32_t old_z, int32_t *x, int32_t *z, int32_t foot_y);

/* Terreno embaixo de (x, z): a menor área de piso que contém o ponto, ou o terreno da sala (SURFACE_*). */
uint8_t Collision_SurfaceAt(const RoomDefinition *room, int32_t x, int32_t z);

/* Linha de visão (IA "ve"): 1 se o segmento de (x0,z0) a (x1,z1), na altura y (negativo = para cima), não passa por
 * nenhuma caixa de colisão da sala que ocupa essa altura (a caixa de um item já pego some). Sem sala: 1. */
int Collision_LineOfSight(const RoomDefinition *room, int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t y);

/* Raiz quadrada inteira (para baixo), a mesma do Studio. */
uint32_t Collision_Isqrt(uint32_t v);

/* F6 (10/11, a fila do megaprompt): a grade das caixas da sala (células de 4 m, 16 x 16, montada na 1ª consulta de
 * cada sala) para o Collision_Resolve, o Collision_Penetra e o Collision_GroundY testarem só as caixas perto, com o
 * MESMO resultado da varredura de antes (as caixas na mesma ordem de índice; um empurrão que leva o ponto para longe
 * das células consultadas faz o resto da passada pela varredura). Sala com caixas demais para a grade: a varredura.
 * COLLGRIDTEST: em cada sala com caixas, milhares de pontos dão o mesmo resultado pela grade e pela varredura. Devolve
 * 1 certo, 2 SKIP (nenhuma sala com caixas), 0 errado; msg com os números. */
int Collision_GridTest(char *msg, int max);
/* KR3: o círculo e a linha empurram como a forma deles, não como a caixa (FORMASTEST). 1 = passou. */
int Collision_FormasTest(char *msg, int max);
/* EF41 (28/11/2026): o recuo de quem leva o golpe. Anda (*vx, *vz) unidades por vblank (até 8 vblanks por chamada),
 * perde 1/4 a cada um, com a colisão da sala; na parede o recuo acaba (*vx = *vz = 0). */
void Collision_Recuo(const RoomDefinition *room, int32_t *x, int32_t *z, int32_t foot_y, int32_t radius, int32_t *vx, int32_t *vz,
                     uint32_t vblanks);
/* EF41: o recuo no aberto e contra a parede (RECUOTEST, só no gate host). 1 = passou. */
int Collision_RecuoTest(char *msg, int max);

/* TERRAINTEST (10/11/2026): a altura do terreno da sala aberta (os cantos, os dois cortes da placa, fora da grade).
 * 1 = certo; msg com o que deu. */
int Collision_TerrainTest(char *msg, int max);

/* RAMPATEST (F23): uma rampa de 4 m que sobe 2 m em +X e o patamar: o meio, a subida e a descida andando (sem quadro
 * no ar) e a lateral que barra. 1 = certo; msg com o que deu. */
int Collision_RampaTest(char *msg, int max);

#endif
