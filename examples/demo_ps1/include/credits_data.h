/* ============================================================================ */
/* PS1 ENGINE - ROLADOR DE CREDITOS FINAIS (AUTOGERADO PELO STUDIO)            */
/* Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK) - Zero Float/Malloc    */
/* ============================================================================ */

#ifndef CREDITS_DATA_H
#define CREDITS_DATA_H

#include <stdint.h>
#include <stdbool.h>
#include "ps1_opt.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    const char *text;
    uint8_t     alignment;  /* 0=Centro, 1=Esquerda, 2=Direita */
    uint8_t     style;      /* 0=Normal, 1=Titulo, 2=Secao, 3=Nota */
    int32_t     spacing_q16;
    uint16_t    color_bgr555;
} PS1_ALIGNED4 Ps1CreditsLine;

typedef struct {
    const Ps1CreditsLine *lines;
    uint32_t              line_count;
    int32_t               scroll_speed_q16;
    int32_t               total_height_q16;
    int32_t               auto_return_delay_frames;
    bool                  allow_skip;
    const char           *bg_audio_path;
    uint8_t               audio_type;
    uint8_t               cd_da_track;
    const char           *spu_vag_path;
    int32_t               volume_q12;
    int32_t               fade_out_frames;
    int32_t               fast_forward_mult_q16;
} PS1_ALIGNED4 Ps1CreditsDefinition;

extern const Ps1CreditsDefinition g_CreditsDefinition;

#ifdef __cplusplus
}
#endif

#endif /* CREDITS_DATA_H */
