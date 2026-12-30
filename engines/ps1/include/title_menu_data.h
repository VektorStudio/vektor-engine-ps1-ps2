/**
 * @file title_menu_data.h
 * @brief Definições de silício da Tela de Título e Menu Principal (PS1 Target).
 *
 * Mapeamento em ponto fixo Q12 e tabelas em ROM para PSn00bSDK clean-room.
 * Zero Float, Zero Double, Zero Malloc no loop de menu.
 */

#ifndef TITLE_MENU_DATA_H
#define TITLE_MENU_DATA_H

#include <stdint.h>
#include <stdbool.h>
#include "ps1_opt.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef enum {
    TITLE_MENU_ACTION_NONE = 0,
    TITLE_MENU_ACTION_NEW_GAME = 1,
    TITLE_MENU_ACTION_LOAD_GAME = 2,
    TITLE_MENU_ACTION_OPTIONS = 3,
    TITLE_MENU_ACTION_CREDITS = 4,
    TITLE_MENU_ACTION_EXIT = 5,
    TITLE_MENU_ACTION_SOUND_TEST = 6 /* sala de som: ouvir as músicas do jogo (music.json) */
} TitleMenuAction;

typedef struct {
    const char *label;
    uint8_t     action;
    int16_t     pos_x_q12;
    int16_t     pos_y_q12;
    int16_t     target_scene_id;
} PS1_ALIGNED4 TitleMenuButtonEntry;

extern const char g_MenuBackgroundTim[];
extern const char g_MenuFontTim[];
extern const char g_MenuCursorSfx[];
extern const char g_MenuConfirmSfx[];

extern const uint32_t g_TitleMenuButtonCount;
extern const TitleMenuButtonEntry g_TitleMenuButtons[];

#ifdef __cplusplus
}
#endif

#endif /* TITLE_MENU_DATA_H */
