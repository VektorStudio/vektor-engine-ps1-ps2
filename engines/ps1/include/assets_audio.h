/**
 * assets_audio.h - Constantes de Audio e Deslocamento na SPU RAM
 * Gerado automaticamente pelo Desktop Studio AssetBinder
 */

#ifndef ASSETS_AUDIO_H
#define ASSETS_AUDIO_H

#include <stdint.h>

#define SPU_RAM_GLOBAL_SFX_START  0x1000

#define AUDIO_OFFSET_DOOR_OPEN  0x1000
#define AUDIO_SIZE_DOOR_OPEN    2048
#define AUDIO_RATE_DOOR_OPEN    22050

#define SPU_RAM_GLOBAL_SFX_END    0x1800

#define TOTAL_GLOBAL_SOUNDS 1

typedef enum {
    SOUND_ID_DOOR_OPEN = 0,
    SOUND_ID_COUNT = 1
} SpuSoundId;

typedef struct {
    const char *name;
    const char *filename;
    uint32_t spu_offset;
    uint32_t size_bytes;
    uint32_t sample_rate;
} SpuSoundEntry;

static const SpuSoundEntry g_SpuSoundTable[TOTAL_GLOBAL_SOUNDS] = {
    { "DOOR_OPEN", "door_open.vag", 0x1000, 2048, 22050 }
};

#endif /* ASSETS_AUDIO_H */
