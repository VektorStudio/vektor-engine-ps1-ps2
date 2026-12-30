#ifndef AUDIO_SPU_H
#define AUDIO_SPU_H

#include <stdint.h>
#include "math_fix.h"

#define SPU_NUM_CHANNELS 24

typedef struct {
    int is_active;
    int is_stopping;
    uint32_t priority;
    uint32_t volume;
    uint32_t time_remaining;
    Vec3Fix position;
} SpuChannel;

void SpuAudio_Init(void);
int SpuAudio_PlaySound3D(uint32_t sample_id, uint32_t priority, uint32_t volume, const Vec3Fix* sound_pos, const Vec3Fix* listener_pos);
void SpuAudio_UpdateFrame(void);
uint32_t SpuAudio_ApproxDistance(int32_t dx, int32_t dy, int32_t dz);

#endif // AUDIO_SPU_H
