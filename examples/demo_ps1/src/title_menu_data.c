/* Gerado pelo PS1 Engine Studio (TitleMenuCodegen). Não edite à mão. */
#include "title_menu_data.h"

const char g_MenuBackgroundTim[] = "assets/textures/menu_bg.tim";
const char g_MenuFontTim[]       = "assets/textures/menu_font.tim";
const char g_MenuCursorSfx[]     = "assets/audio/cursor_move.vag";
const char g_MenuConfirmSfx[]    = "assets/audio/menu_confirm.vag";

const uint32_t g_TitleMenuButtonCount = 5;

const TitleMenuButtonEntry g_TitleMenuButtons[5] = {
    { "NOVO JOGO", TITLE_MENU_ACTION_NEW_GAME, 2048, 1800, 0 },
    { "CONTINUAR", TITLE_MENU_ACTION_LOAD_GAME, 2048, 2200, 0 },
    { "OPCOES", TITLE_MENU_ACTION_OPTIONS, 2048, 2600, 0 },
    { "CREDITOS", TITLE_MENU_ACTION_CREDITS, 2048, 3000, 0 },
    { "SALA DE SOM", TITLE_MENU_ACTION_SOUND_TEST, 2048, 3400, 0 }
};
