/* Gerado pelo PS1 Engine Studio (MusicCodegen) a partir do music.json. Não edite à mão. */
#ifndef MUSIC_DATA_H
#define MUSIC_DATA_H

#include <stdint.h>

/* Faixas de música do CD (a 1ª de áudio é a 2): título, capa da sala de som (TIM 96x96 de 16 bits no CD), loop e o
 * tamanho em setores (autoteste MUSICTEST). */
typedef struct {
    const char *id;
    const char *title;
    const char *cover;
    const char *xa_file;        /* formato XA: o arquivo intercalado (\ASSETS\XA\MUSn.XA); CD-DA: 0 */
    uint8_t cd_track, loop;     /* cd_track: faixa do CD (CD-DA) ou o número da música (XA; usos e salas usam ele) */
    uint8_t xa_channel, pad;    /* XA: o canal (0..7) dentro do arquivo */
    uint16_t seconds;
    uint32_t sectors;           /* CD-DA: setores da faixa; XA: setores do arquivo inteiro (2336 bytes) */
} MusicTrack;
#define MUSIC_COVER_SIZE 96
/* 1 = as músicas são XA (CdlSetfilter troca o canal na hora); 0 = faixas de áudio do CD */
extern const uint8_t g_MusicXa;

#define MUSIC_USE_TITLE    0
#define MUSIC_USE_MENU     1
#define MUSIC_USE_ENDING   2
#define MUSIC_USE_CREDITS  3
#define MUSIC_USE_GAMEOVER 4
#define MUSIC_USE_SPLASH   5
#define MUSIC_USE_CHASE    6
#define MUSIC_USE_COUNT    7

/* volume: % (0..200) da música nesta sala; o jogo aplica no volume do CD */
/* tense_track (G1): a variante tensa (0 = nenhuma), a mesma numeração de cd_track */
typedef struct { uint16_t room; uint8_t cd_track, volume, tense_track, pad; } RoomMusic;

#define SCARE_RANDOM 0
#define SCARE_AREA   1
#define SCARE_ENTER  2
#define SCARE_EXAMINE 3  /* Interagir apertado dentro da área */

/* Susto: o som (id do banco de sons), a sala (0 = todas), o tipo, a área (unidades), o intervalo (ms), a chance (%). */
typedef struct {
    const char *sound;
    uint16_t room;
    uint8_t kind, chance, once, flash, volume, vibrato; /* vibrato: tom modulado (PMON) pelo som IDANO */
    int16_t min[3], max[3];
    uint32_t min_ms, max_ms;
} MusicScare;

extern const MusicTrack g_MusicTracks[];
extern const uint32_t g_MusicTrackCount;
extern const uint8_t g_MusicUse[MUSIC_USE_COUNT];   /* faixa do CD de cada uso, 0 = nenhuma */
extern const RoomMusic g_RoomMusic[];
extern const uint32_t g_RoomMusicCount;
extern const MusicScare g_Scares[];
extern const uint32_t g_ScareCount;
extern const uint32_t g_ChaseCalmMs;
/* Autoteste SCARETEST: quantas vezes cada susto toca no roteiro de teste (semente 777, 120 s por sala em passos de
 * 100 ms, o jogador entrando e saindo da 1ª área da sala a cada 10 s e apertando Interagir a cada 2 s lá dentro),
 * calculado pelo Studio (ScareSim). */
extern const uint16_t g_ScareCheck[];
/* Autoteste COVERTEST: a cor média 8x8 do centro da capa da faixa track_index (0..255), calculada pelo Studio. */
typedef struct { int32_t track_index; uint8_t rgb[3]; uint8_t pad; } CoverCheck;
extern const CoverCheck g_CoverCheck;

#endif
