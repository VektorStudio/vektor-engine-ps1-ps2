#ifndef IMPACT_H
#define IMPACT_H
/*
 * G6 (27/10): as partículas de impacto, o retorno visual do combate: o sangue do tiro que acerta e do golpe no jogador
 * (gotas vermelhas que espirram e caem), as faíscas no metal (amarelas, somando na tela, rápidas) e a poeira dos passos
 * na terra (cinza, meio transparente, sobe devagar). Um conjunto só de IMPACT_MAX pontos no mundo; o mais velho cede o
 * lugar. Cada ponto é um TILE de 2 pixels (o de perto, 3) na profundidade dele na OT.
 */
#include <stdint.h>
#include <psxgte.h>

#define IMPACT_MAX 48 /* 29/10: 32 + o fogo de um corpo queimando */
#define IMPACT_SANGUE 0
#define IMPACT_FAISCA 1
#define IMPACT_POEIRA 2
#define IMPACT_RESPINGO 3 /* a água e o chão molhado */
#define IMPACT_FOGO 4     /* 29/10: as línguas de fogo de um corpo queimando: sobem, do amarelo ao vermelho, somando na tela */
#define IMPACT_FUMACA 5      /* Item 15/15: fumaca flipbook billboard (reusa o atlas 4-bit, zero VRAM extra) */
#define IMPACT_IMPACTO_LUZ 6 /* Item 15/15: clarao/flash de impacto ou disparo (aditivo, curto) */
#define IMPACT_ESTILHACOS 7  /* Item 15/15: estilhacos de madeira/concreto com gravidade e quique no chao */
#define IMPACT_TIPOS 8

/* Item 15/15: teto de particulas simultaneas por sala (4..IMPACT_MAX) sem malloc */
void     Impact_SetRoomBudget(uint8_t max_alive);
uint8_t  Impact_GetRoomBudget(void);
uint32_t Impact_SpawnVfx(uint8_t kind, int32_t x, int32_t y, int32_t z, uint8_t count,
                         uint8_t escala, uint8_t r, uint8_t g, uint8_t b);
int      Impact_VfxSelfTest(char *msg, int max);

/* espalha as partículas do tipo no ponto (x, y, z em unidades, y para baixo) */
void Impact_Spawn(uint8_t kind, int32_t x, int32_t y, int32_t z);
/* Poeira flipbook 8x(32x32) configurável (frame_ini = 1 pula o quadro 0 denso, estilo Epona OoT; 0 = puff denso) */
void Impact_SpawnPoeiraEx(int32_t x, int32_t y, int32_t z, uint8_t frame_ini, uint8_t escala, uint8_t r, uint8_t g, uint8_t b);
/* anda vblanks quadros e desenha pela vista; devolve as primitivas postas */
uint32_t Impact_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                     uint32_t vblanks);
/* quantas estão vivas (o autoteste) */
uint32_t Impact_Alive(void);
/* quantas do tipo estão vivas (o FOGOTEST) */
uint32_t Impact_AliveKind(uint8_t kind);
void Impact_Clear(void);

/* Bloco 1 (29/10): o brilho de 2x2 no cano da arma (o ponto do mundo x, y, z) quando a mira passa por um ponto vital */
void Impact_DrawCabo(const MATRIX *view, int32_t x0, int32_t y0, int32_t z0, int32_t x1, int32_t y1, int32_t z1, uint32_t *ot, uint32_t ot_len,
                     uint8_t *pool, uint32_t *offset, uint32_t pool_size);
/* F3 (28/11): uma linha de cor entre dois pontos do mundo (o arame do menu de depuração). 1 = desenhou. */
int Impact_DrawLinha(const MATRIX *view, int32_t x0, int32_t y0, int32_t z0, int32_t x1, int32_t y1, int32_t z1, uint8_t cr, uint8_t cg,
                     uint8_t cb, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
uint32_t Impact_DrawGlint(const MATRIX *view, int32_t x, int32_t y, int32_t z, uint32_t *ot, uint32_t ot_len, uint8_t *pool,
                          uint32_t *offset, uint32_t pool_size);
int Impact_PoeiraSelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg);

#endif
