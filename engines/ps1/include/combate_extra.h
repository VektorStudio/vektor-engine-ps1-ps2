/**
 * ==============================================================================
 * PS1 ENGINE - COMBATE AVANCADO: MELEE, ESQUIVA/DEFESA, PROJETEIS E CHEFES
 * ==============================================================================
 * Complementa game_combat.c para qualquer genero de acao/aventura/RPG/tiro:
 *  - Golpe corpo-a-corpo (espada/faca) em cone Q12 com deteccao de alcance
 *  - Esquiva com i-frames (280 ms) e bloqueio/defesa (30% do dano)
 *  - Pool de 12 projeteis fisicos (flechas, magias, granadas com gravidade e AoE)
 *  - Sistema de Chefe (Boss): barra dedica, rastreio de fases e sinal para scripts
 * ==============================================================================
 */
#ifndef PS1_COMBATE_EXTRA_H
#define PS1_COMBATE_EXTRA_H

#include <stdbool.h>
#include <stdint.h>
#include "world_rooms.h"

#define PROJ_MAX 12

/* Calcula se alvo (tx, tz) esta dentro do cone centrado em (px, pz) olhando em yaw (0..4095) */
bool Melee_ConeHit(int32_t px, int32_t pz, int16_t yaw, int32_t tx, int32_t tz, int32_t range_u, int32_t arc_deg);
/* Executa ataque corpo-a-corpo nos inimigos vivos da sala. Devolve quantos inimigos atingiu. */
int Melee_Swing(int32_t px, int32_t py, int32_t pz, int16_t yaw, int32_t range_u, int32_t arc_deg, int32_t damage);

/* Defesa e esquiva do jogador */
void Defense_Reset(void);
void Defense_SetBlock(bool on);
bool Defense_IsBlocking(void);
bool Defense_StartDodge(int16_t yaw, uint32_t now_ms);
bool Defense_IsDodging(uint32_t now_ms);
/* Ajusta velocidade do pulo/passo de esquiva em (vx, vz) Q12/unidades */
void Defense_StepDodgeMove(uint32_t now_ms, uint32_t dt_ms, int32_t *px, int32_t *pz);
/* Reduz dano recebido conforme esquiva (0) ou defesa (30%). */
int32_t Defense_ScaleDamage(uint32_t now_ms, int32_t dmg);

/* Projeteis fisicos (velocidades em unidades por segundo) */
void Proj_Reset(void);
int  Proj_Spawn(int32_t x, int32_t y, int32_t z,
                int32_t vx, int32_t vy, int32_t vz,
                int32_t grav, int32_t dmg, int32_t aoe_r,
                bool from_player, uint8_t r, uint8_t g, uint8_t b);
int  Proj_ActiveCount(void);
/* Avanca fisica dos projeteis; out_player_dmg recebe eventual dano de projeteis inimigos. */
void Proj_Update(const RoomDefinition *room, uint32_t dt_ms, int32_t px, int32_t py, int32_t pz, int32_t *out_player_dmg);
uint32_t Proj_Render(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

/* Sistema de Chefe (Boss) */
void Boss_Clear(void);
void Boss_Bind(int enemy_idx, const char *name, uint8_t p2_pct, uint8_t p3_pct);
bool Boss_Active(void);
int  Boss_Phase(void);
int  Boss_EnemyIndex(void);
void Boss_Update(int32_t hp, int32_t hp_max, uint32_t dt_ms);
void Boss_UpdateFromCombat(uint32_t dt_ms);
uint32_t Boss_RenderHud(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

int CombateExtra_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif
