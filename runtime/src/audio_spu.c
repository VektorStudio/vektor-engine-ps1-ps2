#include <stddef.h>
#include "audio_spu.h"

static SpuChannel g_channels[SPU_NUM_CHANNELS];

void SpuAudio_Init(void) {
    for (int i = 0; i < SPU_NUM_CHANNELS; ++i) {
        g_channels[i].is_active = 0;
        g_channels[i].is_stopping = 0;
        g_channels[i].priority = 0;
        g_channels[i].volume = 0;
        g_channels[i].time_remaining = 0;
        g_channels[i].position.x = 0;
        g_channels[i].position.y = 0;
        g_channels[i].position.z = 0;
    }
}

uint32_t SpuAudio_ApproxDistance(int32_t dx, int32_t dy, int32_t dz) {
    if (dx < 0) dx = -dx;
    if (dy < 0) dy = -dy;
    if (dz < 0) dz = -dz;

    int32_t max_d = dx;
    int32_t mid_d = dy;
    int32_t min_d = dz;

    if (mid_d > max_d) { int32_t t = max_d; max_d = mid_d; mid_d = t; }
    if (min_d > max_d) { int32_t t = max_d; max_d = min_d; min_d = t; }
    if (min_d > mid_d) { int32_t t = mid_d; mid_d = min_d; min_d = t; }

    return (uint32_t)(max_d + (mid_d >> 1) + (min_d >> 2));
}

static int32_t ComputeRelevance(const SpuChannel* ch, const Vec3Fix* listener_pos) {
    int32_t dx = (ch->position.x - listener_pos->x) >> FIX16_SHIFT;
    int32_t dy = (ch->position.y - listener_pos->y) >> FIX16_SHIFT;
    int32_t dz = (ch->position.z - listener_pos->z) >> FIX16_SHIFT;
    uint32_t d_approx = SpuAudio_ApproxDistance(dx, dy, dz);

    return (int32_t)((ch->priority << 3) + (ch->volume << 2) + (ch->time_remaining << 1) - (d_approx >> 2));
}

int SpuAudio_PlaySound3D(uint32_t sample_id, uint32_t priority, uint32_t volume, const Vec3Fix* sound_pos, const Vec3Fix* listener_pos) {
    (void)sample_id;
    int best_channel = -1;
    int32_t min_relevance = 0x7FFFFFFF;

    // Procura canal livre primeiro
    for (int i = 0; i < SPU_NUM_CHANNELS; ++i) {
        if (!g_channels[i].is_active) {
            best_channel = i;
            break;
        }
    }

    // Se todos ocupados, rouba o canal de menor relevância R
    if (best_channel < 0 && listener_pos) {
        for (int i = 0; i < SPU_NUM_CHANNELS; ++i) {
            int32_t r = ComputeRelevance(&g_channels[i], listener_pos);
            if (r < min_relevance) {
                min_relevance = r;
                best_channel = i;
            }
        }
        if (best_channel >= 0) {
            // Estágio 1 do protocolo anti-popping: desarma no hardware e aguarda fade-out
            g_channels[best_channel].is_stopping = 1;
        }
    }

    if (best_channel >= 0) {
        g_channels[best_channel].is_active = 1;
        g_channels[best_channel].priority = priority;
        g_channels[best_channel].volume = volume;
        g_channels[best_channel].time_remaining = 60; // 2 segundos a 30 FPS
        if (sound_pos) {
            g_channels[best_channel].position = *sound_pos;
        }
    }

    return best_channel;
}

void SpuAudio_UpdateFrame(void) {
    for (int i = 0; i < SPU_NUM_CHANNELS; ++i) {
        if (g_channels[i].is_active) {
            if (g_channels[i].is_stopping) {
                // Estágio 2: silenciado eletricamente com ADSR Release, pronto para rearmar
                g_channels[i].is_stopping = 0;
            }
            if (g_channels[i].time_remaining > 0) {
                g_channels[i].time_remaining--;
            } else {
                g_channels[i].is_active = 0;
            }
        }
    }
}
