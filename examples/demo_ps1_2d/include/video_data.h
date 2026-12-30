/* Gerado pelo PS1 Engine Studio (VideoCodegen) a partir do videos.json. Não edite à mão. */
#ifndef VIDEO_DATA_H
#define VIDEO_DATA_H

#include <stdint.h>

typedef struct {
    const char *id;
    const char *cd_path;   /* \ASSETS\VIDEO\<ID>.STR;1 */
    uint16_t frames;       /* quadros do .STR */
    uint16_t width, height;
    uint8_t skippable;     /* START/X pula */
    uint8_t pad;
} FmvVideo;

extern const FmvVideo g_Videos[];
extern const uint32_t g_VideoCount;

/* Vídeo de abertura (depois do logo da BIOS, antes da tela de início): índice em g_Videos, ou -1. */
extern const int32_t g_IntroVideo;

/* 07/11/2026: o vídeo da Rumble Dex Engine, o último da abertura (índice em g_Videos, ou -1), e se a abertura do jogo é a
 * cartela gerada pelo Studio (ela só toca nos autotestes). */
extern const int32_t g_EngineVideo;
extern const uint8_t g_IntroDaEngine;

/* Conferência do autoteste: a cor média (8x8) de 4 pontos do último quadro do vídeo original (calculada pelo Studio),
 * para comparar com a VRAM depois do MDEC. video = -1: sem conferência (vídeo de fora, que o Studio não decodifica). */
typedef struct {
    int32_t video;
    uint16_t x[4], y[4];
    uint8_t rgb[4][3];
} FmvCheck;
extern const FmvCheck g_VideoCheck;

#endif
