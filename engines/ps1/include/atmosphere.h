/**
 * ==============================================================================
 * PS1 ENGINE - ATMOSFERA: NEBLINA DA GTE, COR DE FUNDO E CAMPO DE VISÃO
 * ==============================================================================
 * Neblina/escuridão por "depth cueing" da GTE (a mesma técnica de Silent Hill e Resident Evil):
 *  - DQA/DQB (registradores de controle 27/28) definem a curva do fator IR0 (0..4096) que a GTE calcula a
 *    cada RTPS/RTPT a partir da profundidade: 0 em Z = near, 4096 em Z = far, linear em 1/Z;
 *  - RFC/GFC/BFC (21..23) guardam a cor distante; a instrução DPCS mistura a cor da primitiva com ela pelo IR0;
 *  - H (26) é a distância da tela: define o campo de visão (FOV) da projeção.
 *
 * Fontes: Sony, Run-time Library Reference p. 8-201 (SetFogNearFar: K = -a*b/(b-a), c = (b<<12)/(b-a),
 * DQA = (K/h)<<8, DQB = c<<12; 0 < a,b < 65536 e b-a >= 100); psx-spx, "GTE" (DQA 1.7.8, DQB com 24 bits
 * de fração, FC em 1.27.4, IR0 = (((H*20000h/SZ)+1)/2 * DQA + DQB) / 1000h com a divisão saturando em
 * 1FFFFh quando SZ < H/2). Por isso near deve ser >= H/2.
 *
 * Os presets são escolhas ARTÍSTICAS (distâncias e cores), não valores de hardware. Unidade: a mesma da
 * profundidade da GTE no jogo (1 metro = ATMO_UNITS_PER_METER).
 * ==============================================================================
 */

#ifndef ATMOSPHERE_H
#define ATMOSPHERE_H

#include <stdint.h>
#include <stdbool.h>
#include <psxgte.h>

#define ATMO_UNITS_PER_METER 1024   /* o jogo posiciona o mundo com metros * 1024 (main.c) */
#define ATMO_SCREEN_HALF_WIDTH 160  /* tela de 320 pixels */

typedef enum {
    ATMOSPHERE_CLEAR = 0,          /* sem neblina; fundo padrão do jogo */
    ATMOSPHERE_SILENT_HILL_FOG,    /* neblina clara e densa, FOV fechado */
    ATMOSPHERE_RESIDENT_EVIL_DARK, /* escuridão quase total */
    ATMOSPHERE_MGS_INDOOR,         /* galpão industrial azulado */
    ATMOSPHERE_COUNT
} AtmospherePreset;

typedef struct {
    int32_t near_z;      /* início da neblina (unidades da GTE); 0 = sem neblina */
    int32_t far_z;       /* neblina total */
    uint8_t fov_deg;     /* campo de visão horizontal; 0 = mantém H padrão */
    uint8_t fog_r, fog_g, fog_b;    /* cor distante (RFC/GFC/BFC) e cor de fundo da tela */
} AtmosphereConfig;

extern const AtmosphereConfig g_AtmospherePresets[ATMOSPHERE_COUNT];

/* H padrão do jogo (SetGeomScreen do main.c): ~64 graus de FOV em 320 pixels */
#define ATMO_DEFAULT_H 256

/* DQA (1.7.8) e DQB (24 bits de fração) do SetFogNearFar da Sony. Devolve false fora da faixa válida. */
bool Atmosphere_ComputeFog(int32_t near_z, int32_t far_z, int32_t h, int16_t *out_dqa, int32_t *out_dqb);

/* H = (largura/2) / tan(FOV/2), com seno/cosseno da GTE (Q12), sem ponto flutuante */
uint16_t Atmosphere_HFromFov(int fov_deg);

/* Grava H, DQA, DQB e a cor distante na GTE. Devolve false se o preset é inválido. */
bool Atmosphere_Apply(AtmospherePreset preset);

/* O preset com a neblina da sala (near/far em unidades; 0 e 0 = a do preset): mesmo FOV e cor do preset. */
bool Atmosphere_ApplyWithFog(AtmospherePreset preset, int32_t near_z, int32_t far_z);
/* A cor livre da sala (23/10): o bit ATMO_FOG_COLOR_SET com 0xRRGGBB troca a cor do preset na neblina (FC da GTE) e no
 * fundo da tela; 0 = a cor do preset (o fog_color do RoomDefinition). */
#define ATMO_FOG_COLOR_SET 0x01000000u
bool Atmosphere_ApplyWithFogColor(AtmospherePreset preset, int32_t near_z, int32_t far_z, uint32_t color);

/* Onde a neblina atual fecha (unidades; 0 = sem neblina): o que está inteiro além não aparece e não é desenhado. */
int32_t Atmosphere_FogFar(void);
/* F63: troca o H da GTE (o zoom da câmera de TV do replay) e refaz a neblina do preset para ele; h <= 0 volta ao H do
 * preset. false = a neblina não cabe no H pedido (nada muda) */
bool Atmosphere_TrocarH(int32_t h);

/* Preset ativo e a cor de fundo correspondente (o main.c usa no DRAWENV) */
AtmospherePreset Atmosphere_Current(void);
/* Distância de projeção (H) da GTE do preset atual (o recorte pela câmera usa o mesmo campo de visão). */
int32_t Atmosphere_CurrentH(void);
void Atmosphere_GetClearColor(uint8_t *r, uint8_t *g, uint8_t *b);
/* Atualiza dinamicamente a cor distante (FC) e cor de fundo da tela (ex.: ciclo dia/noite). */
void Atmosphere_SetDynamicClearColor(uint8_t r, uint8_t g, uint8_t b);

/* Aplica a neblina a uma cor com o IR0 da ÚLTIMA RTPS/RTPT (instrução DPCS). Chamar logo após a projeção. */
void Atmosphere_FogColor(const CVECTOR *in, CVECTOR *out);

/*
 * Item 13/15 (PS1): Dithering (bit 9 DTD de GP0(E1h) / DRAWENV.dtd) e precisao visual (correcao afim de textura)
 * controlaveis por sala. 100% ponto fixo inteiro, zero float/double, zero malloc.
 */
typedef enum {
    ATMO_VISUAL_CLASSICO_PS1 = 0, /* dither=1, correcao afim desligada (estetica PS1 pura) */
    ATMO_VISUAL_EQUILIBRADO  = 1, /* dither=1, correcao de textura media (4 px) */
    ATMO_VISUAL_NITIDO       = 2, /* dither=0, correcao de textura alta (2 px) */
    ATMO_VISUAL_RETRO_SUAVE  = 3, /* dither=1, correcao leve (8 px) */
    ATMO_VISUAL_COUNT
} AtmoVisualPreset;

typedef struct {
    uint8_t dither_on;    /* 0 = desligado, 1 = dither 4x4 da GPU (GP0(E1h) bit 9 DTD) */
    uint8_t tex_corr_px;  /* 0 = afim nativo, >0 = erro maximo em px p/ RoomRender_SetTextureCorrection */
    uint8_t dfe_on;       /* 0/1 = desenhar na area visivel (GP0(E1h) bit 10 DFE) */
    uint8_t pad;
} AtmoVisualConfig;

void     Atmosphere_SetRoomVisual(uint8_t dither_on, uint8_t tex_corr_px, uint8_t dfe_on);
void     Atmosphere_SetVisualPreset(AtmoVisualPreset preset);
void     Atmosphere_GetRoomVisual(uint8_t *out_dither, uint8_t *out_tex_corr_px, uint8_t *out_dfe);
uint32_t Atmosphere_BuildDrawModeE1(uint16_t base_tpage);
void     Atmosphere_ApplyDitherFlag(uint8_t *drawenv_dtd_field);
int      Atmosphere_VisualSelfTest(char *msg, int max);

#endif /* ATMOSPHERE_H */
