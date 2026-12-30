/**
 * ==============================================================================
 * PS1 ENGINE - ARSENAL MULTI-ARMAS E INVENTARIO VISUAL INTERATIVO
 * ==============================================================================
 * Suporta ate 8 armas equipaveis (fogo/hitscan, corpo-a-corpo/melee e projetil
 * fisico com arco/explosao), carregador com recarga, metadados PT-BR dos 32
 * itens de inventory.h e tela visual de inventario em grade 4x4 com acoes de
 * USAR/EQUIPAR, COMBINAR e EXAMINAR.
 * ==============================================================================
 */
#ifndef PS1_ARSENAL_H
#define PS1_ARSENAL_H

#include <stdbool.h>
#include <stdint.h>
#include "inventory.h"

#define ARSENAL_MAX_WEAPONS 8

typedef enum {
    ARMA_FOGO = 0,      /* hitscan / arma de fogo */
    ARMA_MELEE = 1,     /* golpe corpo a corpo em cone */
    ARMA_PROJETIL = 2   /* projetil fisico com velocidade/gravidade */
} WeaponKind;

typedef enum {
    ITEM_KIND_CHAVE = 0,
    ITEM_KIND_CURA = 1,
    ITEM_KIND_MUNICAO = 2,
    ITEM_KIND_ARMA = 3,
    ITEM_KIND_MATERIAL = 4
} ItemKind;

typedef struct {
    const char *id;
    const char *name;
    uint8_t     kind;         /* WeaponKind */
    uint8_t     item_id;      /* 0 = sempre disponivel; 1..32 = exige este item no inventario */
    uint8_t     ammo_item;    /* 0 = municao infinita (ex.: faca/espada); 1..32 = consome este item */
    uint8_t     mag_size;     /* 0 = sem pente (gasta direto ou infinita) */
    uint16_t    damage;       /* dano base */
    uint16_t    range_u;      /* alcance em unidades (1024 = 1 m) */
    uint16_t    cooldown_ms;  /* espera entre disparos/golpes */
    uint16_t    reload_ms;    /* tempo de recarga */
    int16_t     arc_deg;      /* abertura do cone melee (graus) ou velocidade vertical inicial de projetil */
    uint16_t    aoe_radius;   /* raio de explosao de projetil (0 = impacto direto) */
    const char *sound_fire;   /* id de som em sound_bank (ou NULL) */
    const char *sound_reload; /* id de som de recarga (ou NULL) */
} WeaponDef;

typedef struct {
    const char *name;
    const char *desc;
    uint8_t     kind;         /* ItemKind */
    uint8_t     heal_hp;      /* se ITEM_KIND_CURA, quanto cura ao usar */
    uint16_t    price_gold;   /* valor na loja */
    uint8_t     r, g, b;      /* cor do cartao do icone na grade */
    uint8_t     pad;
} ItemMetaDef;

/* Tabelas fracas (podem ser sobrescritas por src/arsenal_data.c gerado pelo Studio) */
extern const WeaponDef   g_ArsenalWeapons[ARSENAL_MAX_WEAPONS] __attribute__((weak));
extern const uint8_t     g_ArsenalWeaponCount __attribute__((weak));
extern const ItemMetaDef g_ArsenalItems[INVENTORY_ITEMS] __attribute__((weak));
extern const InventoryRecipe g_ArsenalRecipes[16] __attribute__((weak));
extern const uint8_t     g_ArsenalRecipeCount __attribute__((weak));

void Arsenal_Init(void);
int  Arsenal_WeaponCount(void);
const WeaponDef *Arsenal_GetWeapon(int idx);
int  Arsenal_CurrentIndex(void);
const WeaponDef *Arsenal_Current(void);
bool Arsenal_HasWeapon(int idx);
bool Arsenal_Equip(int idx);
int  Arsenal_Cycle(int dir); /* +1 ou -1: alterna entre armas disponiveis */
uint16_t Arsenal_MagCount(int idx);
bool Arsenal_IsReloading(uint32_t now_ms);
bool Arsenal_Reload(uint32_t now_ms);
/* Tenta disparar/golpear com a arma equipada: consome 1 bala do pente (ou reserva), aplica cooldown. */
bool Arsenal_TryFire(uint32_t now_ms, const WeaponDef **out_w);
/* Usa um item do inventario (cura, arma -> equipa, etc.). Retorna mensagem curta ou NULL. */
const char *Arsenal_UseItem(uint32_t item_id);
const ItemMetaDef *Arsenal_ItemMeta(uint32_t item_id);

/* Tela visual interativa do inventario */
void InvUI_Open(void);
void InvUI_Close(void);
bool InvUI_IsOpen(void);
void InvUI_Toggle(void);
/* Atualiza navegacao e acoes (bordas de botoes PAD_*). Retorna true enquanto permanecer aberto. */
bool InvUI_Update(uint16_t pressed, uint32_t now_ms);
void InvUI_Render(uint32_t *ot, uint32_t ot_len, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

int Arsenal_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif
