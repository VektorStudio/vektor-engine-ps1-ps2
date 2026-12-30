/**
 * ==============================================================================
 * PS1 ENGINE - BARRA DE VIDA (HUD) COM 4 ESTILOS
 * ==============================================================================
 * Quatro "drivers" visuais; o jogo usa só o estilo escolhido no Studio (🗺️ Estrutura do jogo, hud.json →
 * hud_data.c). Os autotestes desenham os quatro:
 *   ECG     monitor cardíaco (terror): traçado procedural por tabela inteira; ritmo normal, acelerado com pouca
 *           vida, lento e com ruído envenenado, linha reta morto;
 *   BARRA   barra segmentada metálica (tático): 12 blocos com degradê (POLY_G4) e o rastro do dano que drena;
 *   ROSTO   retrato reativo (ação): SPRT 32x32 de uma TIM com 4 quadros (normal, ferido, crítico, morto) e
 *           tremor quando apanha;
 *   ORBE    frasco arcano (fantasia): esfera em faixas com o líquido cortado na altura exata da vida.
 * O estado do jogador (vida, máximo, veneno) vem de game_combat.c: aqui só ficam o rastro, o piscar e o relógio.
 * Tudo em inteiros, sem malloc; as primitivas vão para o buffer do quadro com conferência de espaço, em ot[0]
 * (na frente de tudo), no canto de baixo à esquerda (o texto da BIOS ocupa o alto da tela).
 * ==============================================================================
 */
#ifndef HEALTH_HUD_H
#define HEALTH_HUD_H

#include <stdint.h>
#include "world_rooms.h"

typedef struct {
    int16_t hp_x, hp_y;
    int16_t ammo_x, ammo_y;
    uint8_t minimap_on;
    int16_t minimap_x, minimap_y;
    uint8_t minimap_size;
    uint8_t show_rpg;
    uint8_t pad;
} HudLayoutConfig;

extern const HudLayoutConfig g_HudLayout __attribute__((weak));

typedef enum {
    HUD_STYLE_ECG = 0,
    HUD_STYLE_BARRA,
    HUD_STYLE_ROSTO,
    HUD_STYLE_ORBE,
    HUD_STYLE_COUNT
} HealthHudStyle;

/* Estado mostrado: as cores e o ritmo mudam com ele */
#define HUD_STATE_FINE    0   /* 60% ou mais */
#define HUD_STATE_CAUTION 1   /* 30% a 59% */
#define HUD_STATE_DANGER  2   /* abaixo de 30% */
#define HUD_STATE_POISON  3   /* envenenado (vale mais que a vida) */
#define HUD_STATE_DEAD    4

typedef struct {
    int32_t  hp_current;
    int32_t  hp_max;
    int32_t  hp_ghost_q8;        /* rastro do dano (vida x 256): fica parado e depois drena até a vida */
    uint32_t ghost_hold_ms;      /* espera antes do rastro drenar */
    uint8_t  is_poisoned;
    uint8_t  state;              /* HUD_STATE_* */
    uint16_t damage_flash_ms;    /* piscar / tremor depois de um golpe */
    uint32_t tick_ms;            /* relógio do HUD (animações) */
} PlayerStatus;

/* Onde desenhar: OT, buffer de primitivas do quadro, posição livre e tamanho do buffer */
typedef struct {
    uint32_t *ot;
    uint8_t  *pool;
    uint32_t *offset;
    uint32_t  pool_size;
} HudTarget;

typedef struct {
    const char *name;
    /* desenha o estilo; devolve quantas primitivas entraram */
    uint32_t (*draw)(const PlayerStatus *st, HudTarget *t);
} HUDStyleDriver;

/* Estilo inicial (gerado pelo Studio em src/hud_data.c) */
extern const uint8_t g_HudDefaultStyle;

/* Carrega o retrato (\ASSETS\TEXTURES\HUD_ROST.TIM) e põe o estilo inicial. */
void HUD_Init(void);
void HUD_SetStyle(HealthHudStyle style);
HealthHudStyle HUD_GetStyle(void);
const char *HUD_StyleName(HealthHudStyle style);

/* Lê vida/veneno do combate e passa o tempo (rastro, piscar, relógio). */
void HUD_Update(uint32_t ms);
/* Igual, com valores dados (autoteste). */
void HUD_UpdateStatus(PlayerStatus *st, int32_t hp, int32_t hp_max, int poisoned, uint32_t ms);
const PlayerStatus *HUD_Status(void);

/* Desenha o estilo atual. Devolve o número de primitivas (0 se não couber). */
uint32_t HUD_Draw(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
/* Desenha um estilo dado com um estado dado (autoteste). */
uint32_t HUD_DrawWith(HealthHudStyle style, const PlayerStatus *st, uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

/* Contas usadas no desenho (conferidas pelo HUDTEST) */
int HUD_StateOf(int32_t hp, int32_t hp_max, int poisoned);
int HUD_SegmentsLit(int32_t hp, int32_t hp_max);                 /* 0..12, arredonda para cima */
int HUD_FaceFrame(int32_t hp, int32_t hp_max);                   /* 0 normal, 1 ferido, 2 crítico, 3 morto */
int32_t HUD_OrbFillTop(int32_t hp, int32_t hp_max, int32_t y0, int32_t y1); /* y da superfície do líquido */
int HUD_EcgPeriod(int state);                                    /* largura de um batimento em pixels */

#define HUD_SEGMENTS 12

/* Desenha o minimapa em tempo real no canto da tela se g_HudLayout.minimap_on != 0 (ou force != 0). */
uint32_t HUD_DrawMinimap(const RoomDefinition *room, int32_t px, int32_t pz, int16_t yaw, int force,
                         uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
/* Desenha indicadores de ouro / nivel RPG caso g_HudLayout.show_rpg esteja ativo. */
uint32_t HUD_DrawRpgBar(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
int HUD_LayoutSelfTest(uint32_t *ot, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif /* HEALTH_HUD_H */
