/* ============================================================================ */
/* PS1 ENGINE - ROLADOR DE CREDITOS FINAIS (AUTOGERADO PELO STUDIO)            */
/* Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK) - Zero Float/Malloc    */
/* ============================================================================ */

#include "credits_data.h"

static const Ps1CreditsLine s_CreditsLines[24] PS1_ALIGNED4 = {
    { "RUMBLE DEX ENGINE", 0, 1, 1572864, 0x7FFF },
    { "Criado para Sony PlayStation 1", 0, 3, 655360, 0x5AD6 },
    { "", 0, 0, 917504, 0x7BEF },
    { "PRODUCAO EXECUTIVA", 0, 2, 1179648, 0x03FF },
    { "Antigravity Games Studio", 0, 0, 917504, 0x7BEF },
    { "", 0, 0, 917504, 0x7BEF },
    { "DIRECAO E ENGENHARIA DE SILICIO", 0, 2, 1179648, 0x03FF },
    { "Samuel Lucas & Equipe MIPS", 0, 0, 917504, 0x7BEF },
    { "", 0, 0, 917504, 0x7BEF },
    { "ARTE 3D E TEXTURAS TIM", 0, 2, 1179648, 0x03FF },
    { "Equipe de Modelagem Retro", 0, 0, 917504, 0x7BEF },
    { "", 0, 0, 917504, 0x7BEF },
    { "TRILHA SONORA E SPU ADPCM", 0, 2, 1179648, 0x03FF },
    { "Compositores de CD-Audio 44.1kHz", 0, 0, 917504, 0x7BEF },
    { "", 0, 0, 917504, 0x7BEF },
    { "GARANTIA DE QUALIDADE DE SILICIO", 0, 2, 1179648, 0x03FF },
    { "Esteira Automatizada de 64 Camadas", 0, 0, 917504, 0x7BEF },
    { "", 0, 0, 917504, 0x7BEF },
    { "AGRADECIMENTOS ESPECIAIS", 0, 2, 1179648, 0x03FF },
    { "Comunidade PlayStation 1 Homebrew", 0, 0, 917504, 0x7BEF },
    { "Emuladores DuckStation e PCSX2", 0, 0, 917504, 0x7BEF },
    { "", 0, 0, 917504, 0x7BEF },
    { "OBRIGADO POR JOGAR!", 0, 1, 1572864, 0x7FFF },
    { "(C) 2026 TODOS OS DIREITOS RESERVADOS", 0, 3, 655360, 0x5AD6 }
};

const Ps1CreditsDefinition g_CreditsDefinition PS1_ALIGNED4 = {
    s_CreditsLines,
    24,
    65536, /* scroll_speed_q16: 1.0 px/frame */
    24903680, /* total_height_q16: ~380 px */
    180, /* auto_return_delay_frames: 3 segundos @ 60 Hz */
    true,
    "assets/audio/credits_cinema.vag",
    1, /* audio_type: CD-DA Track */
    2, /* cd_da_track: Trilha 2 */
    "assets/audio/credits_cinema.vag",
    4096, /* volume_q12: 100% */
    120, /* fade_out_frames: 2 segundos */
    196608 /* fast_forward_mult_q16: 3.0x */
};
