/**
 * ==============================================================================
 * PS1 ENGINE - RPG, ECONOMIA (OURO/LOJA) E BATALHA POR TURNOS
 * ==============================================================================
 * Modulo opcional para jogos de RPG, Aventura-RPG ou economias em geral:
 *  - Status (ouro, XP, nivel 1..99, MP/MP maximo, ATK, DEF, SPD)
 *  - Magias configuraveis (gasto de MP, cura ou dano)
 *  - Loja interativa de NPC (comprar / vender com estoque e ouro)
 *  - Batalha classica por turnos (ATACAR / MAGIA / ITEM / FUGIR) acionavel por VM
 * ==============================================================================
 */
#ifndef PS1_RPG_LOJA_H
#define PS1_RPG_LOJA_H

#include <stdbool.h>
#include <stdint.h>

#define RPG_MAX_SPELLS 8
#define RPG_MAX_SHOPS  4
#define RPG_SHOP_ITEMS 6

typedef struct {
    int32_t  gold;
    uint32_t xp;
    uint16_t level;
    int16_t  mp;
    int16_t  mp_max;
    int16_t  atk;
    int16_t  def;
    int16_t  spd;
    int16_t  hp_bonus;
} RpgStats;

typedef struct {
    const char *name;
    uint16_t    mp_cost;
    int16_t     power;   /* positivo = dano, negativo = cura no jogador */
    uint8_t     aoe;
    uint8_t     r, g, b;
} RpgSpellDef;

typedef struct {
    const char *title;
    uint8_t     count;
    uint8_t     items[RPG_SHOP_ITEMS];   /* IDs em inventory (1..32) */
    uint16_t    prices[RPG_SHOP_ITEMS];
} RpgShopDef;

extern const RpgStats    g_RpgInitialStats __attribute__((weak));
extern const RpgSpellDef g_RpgSpells[RPG_MAX_SPELLS] __attribute__((weak));
extern const uint8_t     g_RpgSpellCount __attribute__((weak));
extern const RpgShopDef  g_RpgShops[RPG_MAX_SHOPS] __attribute__((weak));
extern const uint8_t     g_RpgShopCount __attribute__((weak));

void Rpg_NewGame(void);
const RpgStats *Rpg_Stats(void);
void Rpg_SetStats(const RpgStats *in);
void Rpg_AddGold(int32_t delta);
/* Soma XP; devolve quantos niveis subiu. */
int  Rpg_AddXp(uint32_t xp);
uint32_t Rpg_XpForNext(uint16_t level);
bool Rpg_CastSpell(int idx, int32_t *out_power);

/* Loja */
void Loja_Open(uint8_t shop_id);
void Loja_Close(void);
bool Loja_IsOpen(void);
bool Loja_Update(uint16_t pressed);
void Loja_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

/* Batalha por turnos */
void Batalha_Start(uint8_t enemy_template, uint8_t win_flag);
bool Batalha_Active(void);
bool Batalha_Update(uint16_t pressed, uint32_t dt_ms);
void Batalha_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

int RpgLoja_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif
