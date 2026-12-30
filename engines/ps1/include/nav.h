/*
 * NAVEGAÇÃO DOS INIMIGOS: grade de células do piso, com até NAV_LEVELS lugares em pé por célula (o chão e os pisos:
 * escada, plataforma, laje de andar), e campo de fluxo até o jogador (busca em largura). Ver nav.c. A mesma conta, em
 * C#, é o NavLevels do Studio (prévia 🧭 e testes).
 */
#ifndef NAV_H
#define NAV_H

#include <stdbool.h>
#include <stdint.h>
#include "world_rooms.h"

#define NAV_CELL 512      /* lado da célula em unidades (0,5 m) */
#define NAV_MAX  64       /* até 64 x 64 células (32 m x 32 m) */
#define NAV_FAR  0xFFFFu  /* célula sem caminho até o jogador */
#define NAV_LEVELS 3      /* lugares em pé por célula: o chão e até dois pisos em cima (1º e 2º andares) */

/* Monta a grade da sala (ao entrar nela). */
void Nav_EnterRoom(const RoomDefinition *room);
/* O alvo (o jogador, pés em y): refaz o campo de fluxo quando ele muda de célula ou de andar. */
void Nav_SetGoal(int32_t x, int32_t y, int32_t z);
/* Direção (Q12) para a próxima célula do caminho até o alvo, para quem tem os pés em y; false = sem grade, sem
 * caminho ou já no lugar do alvo. */
bool Nav_Direction(int32_t x, int32_t y, int32_t z, int32_t *dir_x, int32_t *dir_z);
/* Passos de célula até o alvo (NAV_FAR = sem caminho). */
uint16_t Nav_DistanceAt(int32_t x, int32_t y, int32_t z);
int Nav_Width(void);
int Nav_Height(void);
bool Nav_Blocked(int cx, int cz);
uint32_t Nav_BlockedCount(void);
uint32_t Nav_Builds(void);
/* Lugares em pé da grade (o chão livre e os pisos). */
uint32_t Nav_NodeCount(void);

/* Item 7 (23/10): o caminho até um alvo qualquer (uma porta, um ponto de patrulha, o lugar de uma cena), sem mexer no
 * campo do jogador. Um segundo campo de fluxo (a mesma busca em largura, ~24 KB) é refeito só quando o alvo muda de
 * nó; quem vai para o mesmo alvo usa o mesmo campo. Direção (Q12) para a próxima célula; false = sem caminho ou já lá. */
bool Nav_DirectionTo(int32_t x, int32_t y, int32_t z, int32_t tx, int32_t ty, int32_t tz, int32_t *dir_x, int32_t *dir_z);
/* Passos de célula de (x, y, z) até o alvo de Nav_DirectionTo (NAV_FAR = sem caminho). */
uint16_t Nav_DistanceTo(int32_t x, int32_t y, int32_t z, int32_t tx, int32_t ty, int32_t tz);
/* 03/11: a linha reta de (x0, z0) a (x1, z1) só tem chão livre perto da altura y (sem busca: barata). */
bool Nav_LineFree(int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t y);

#endif /* NAV_H */
