/* Gerado pelo PS1 Engine Studio (ScreenMode) a partir do game_flow.json. Não edite à mão. */
#ifndef SCREEN_CONFIG_H
#define SCREEN_CONFIG_H

/* resolução da tela: largura 256/320/368/512/640, altura 240 ou 480 (entrelaçado, um framebuffer só) */
#define SCREEN_W 320
#define SCREEN_W_MAX SCREEN_W
#define SCREEN_WIDTH_COUNT 1
#define SCREEN_H 240
#define SCREEN_INTERLACED 0

/* área da fonte da BIOS (FntOpen): 36 colunas (288 px) centradas; na tela de 256, 30 colunas */
#define FNT_W (SCREEN_W >= 304 ? 288 : SCREEN_W - 16)
#define FNT_COLS (FNT_W / 8)
#define FNT_X ((SCREEN_W - FNT_W) / 2)
#define FNT_Y 16
#define FNT_H (SCREEN_H - 32)

#endif
