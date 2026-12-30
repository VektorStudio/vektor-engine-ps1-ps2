/* Gerado pelo PS1 Engine Studio (CutsceneCodegen) a partir do cutscenes.json. Não edite à mão. */
#ifndef CUTSCENE_DATA_H
#define CUTSCENE_DATA_H

#include <stdint.h>
#include "world_rooms.h"

#define CUT_TRIGGER_AREA   0
#define CUT_TRIGGER_START  1
#define CUT_TRIGGER_ENDING 2

/* tempos em milissegundos; posições em unidades (1 m = 1024); ângulos em 4096 = 360 graus; ease 0 = linear, 1 = suave */
typedef struct { uint32_t ms; SVECTOR pos; int16_t yaw, pitch; uint8_t ease, pad[3]; } CutCameraKey;
typedef struct { uint32_t ms; SVECTOR pos; int16_t yaw; uint8_t ease, clip; } CutActorKey;   /* clip: CLIP_* do main.c, ou CUT_CLIP_FILME + k */
/* flags (G7): CUT_TEXT_COLOR = a legenda na cor rgb (a de quem fala), CUT_TEXT_SHAKE = o texto treme */
#define CUT_TEXT_COLOR 1
#define CUT_TEXT_SHAKE 2
typedef struct { uint32_t start_ms, end_ms; const char *speaker; const char *lines[2]; uint8_t line_count, flags, pad[2]; uint8_t rgb[4]; } CutText;
typedef struct { uint32_t ms; const char *sound; } CutSound;
typedef struct { uint32_t start_ms, end_ms; uint8_t kind, pad[3]; } CutFade;                /* 0 do preto, 1 para o preto, 2 do branco, 3 para o branco */
typedef struct { uint32_t ms; uint16_t q12; uint16_t pad; } CutShake;                       /* tremor: trauma somado em Q12 (4096 = 1,0) */
typedef struct { uint32_t ms; uint8_t volume; uint8_t pad[3]; } CutMusic;                    /* volume da música (DT-333): % do volume de agora */

typedef struct Cutscene {
    const char *id;
    uint32_t room;
    uint8_t trigger, once, skippable, letterbox;
    RoomAABB area;
    uint32_t duration_ms;
    uint16_t camera_count, actor_count, text_count, sound_count, fade_count;
    int16_t video;         /* vídeo gravado (índice em g_Videos, video_data.h) que a cena toca; -1 = cena do motor */
    const CutCameraKey *camera;
    const CutActorKey *actor;
    const CutText *texts;
    const CutSound *sounds;
    const CutFade *fades;
    /* a trilha "Tremor" (DT-192), no fim: os campos de antes não mudam de lugar */
    uint16_t shake_count, shake_pad;
    const CutShake *shakes;
    /* a trilha "Música" (DT-333, o volume da música nas falas), no fim também */
    uint16_t music_count, music_pad;
    const CutMusic *music;
} Cutscene;

extern const Cutscene g_Cutscenes[];
extern const uint32_t g_CutsceneCount;

/* Os clipes dos filmes da aba Filme 3D (item 54d) que as cenas usam: o clip CUT_CLIP_FILME + k é o clipe g_CutsceneFilms[k]
 * do personagem do jogador (f3d_nome), achado pelo nome. */
#define CUT_CLIP_FILME 100
extern const char *const g_CutsceneFilms[];
extern const uint32_t g_CutsceneFilmCount;

/* Conferência do autoteste: a vista que o Studio calculou para a cena g_CutsceneCheckIndex em 3 instantes (ms), para comparar com a do PS1. */
typedef struct { uint32_t ms; MATRIX view; } CutCheck;
extern const int32_t g_CutsceneCheckIndex; /* a cena conferida (a 1ª do motor; -1 = nenhuma) */
extern const CutCheck g_CutsceneCheck[3];
extern const uint32_t g_CutsceneCheckCount;

#endif
