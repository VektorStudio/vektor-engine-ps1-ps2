#ifndef SCREEN_FX_H
#define SCREEN_FX_H
/*
 * EFEITOS DE TELA (item 58, 23/10): o relâmpago, um clarão branco que soma à tela inteira (modo 1 da GPU, B + F) e
 * apaga em linha reta. Pedido pelo script (relampago <quadros> [força]) ou pelo jogo; desenhado na raiz da OT, por
 * cima de tudo, como o escurecer das trocas de sala.
 */
#include <stdint.h>

/* Começa um clarão: dura quadros vblanks (1 a 120) e começa na força (0 a 255, o que soma a cada canal). */
void ScreenFx_Lightning(uint32_t frames, uint8_t peak);

/* A força do clarão agora (0 = apagado) e anda vblanks. */
uint8_t ScreenFx_Tick(uint32_t vblanks);

/* O clarão de agora sobre a área (x, y, w, h) na raiz da OT; devolve as primitivas postas (0 sem clarão). */
uint32_t ScreenFx_Draw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t x, int16_t y,
                       int16_t w, int16_t h);

/* RELAMPAGOTEST: a força apaga em linha reta e o clarão desenhado fora da tela soma ao fundo (lido da VRAM). */
void ScreenFx_SelfTest(void);

/*
 * O rastro (item 58, 2a): a tela anterior desenhada por cima da atual, meio transparente (modo 0, B/2 + F/2), por
 * quadros vblanks (0 desliga). A mistura de uma textura só vale nos pontos com o bit 15 ligado: com o rastro ligado, o
 * quadro inteiro é desenhado com o bit 15 (GP0 E6), que a saída de vídeo ignora.
 *
 * A distorção (item 58, 2b): a tela atual em faixas de 2 linhas deslocadas para a esquerda numa onda que anda (calor,
 * água), de 0 a 2 x força pixels (1 a 16), por quadros vblanks. A faixa é lida da própria tela, à frente do que a GPU
 * escreve (da esquerda para a direita), e por isso só anda para a esquerda.
 */
void ScreenFx_Trail(uint32_t frames);
void ScreenFx_Distort(uint32_t frames, uint8_t amp);

/*
 * Os efeitos de quadro inteiro sobre a OT do quadro (o raiz em ot, o fim em ot + ot_len - 1). draw_y: a linha da VRAM
 * da tela que está sendo desenhada; prev_y: a da tela anterior (-1 = não há, no entrelaçado). Anda vblanks. Devolve as
 * primitivas postas.
 */
uint32_t ScreenFx_FrameFx(uint32_t *ot, uint32_t ot_len, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                          int16_t draw_y, int16_t prev_y, int16_t w, int16_t h, uint32_t vblanks);

/* SCREENFXTEST: a mistura do rastro e o deslocamento da distorção desenhados fora da tela e lidos da VRAM, e o custo da
 * GPU de cada um na tela inteira (em linhas). */
void ScreenFx_FrameSelfTest(int16_t draw_y, int16_t prev_y, int16_t w, int16_t h);

/*
 * G5 (27/10): a granulação de filme (como em Silent Hill): a cada quadro, pontos de 1 e 2 pixels espalhados ao acaso,
 * metade somando (modo 1 da GPU, B + F) e metade tirando (modo 2, B - F), um leve tremor de brilho do projetor e, de vez
 * em quando, um risco vertical. Força de 0 (desligada) a 100: a quantidade de pontos (até GRAIN_MAX) e a intensidade.
 * Devolve as primitivas postas (na raiz da OT, por cima da cena).
 */
/*
 * G2 (27/10): a troca entre as câmeras fixas da sala com "escurecer rápido": a tela some no preto (subtração, modo 2 da
 * GPU, força 255) e volta em linha reta em frames vblanks. CutDraw anda vblanks e desenha (2 primitivas, ou 0 apagado).
 */
void ScreenFx_CutDark(uint32_t frames);
uint8_t ScreenFx_CutLevel(void);
uint32_t ScreenFx_CutDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t w, int16_t h,
                          uint32_t vblanks);

/* G8: a vista de dentro do armário: a tela preta com 3 frestas na altura dos olhos (o que se vê entre as tábuas), com
 * a luz que entra variando um pouco. Devolve as primitivas (4 faixas pretas). */
uint32_t ScreenFx_SlitsDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t w, int16_t h);

#define GRAIN_MAX 48
void ScreenFx_Grain(uint8_t strength);
uint8_t ScreenFx_GrainStrength(void);
uint32_t ScreenFx_GrainDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, int16_t w, int16_t h);

/*
 * Item 14/15 (PS1): Pos-processamento leve de 2D/UI (100% inteiro/Q12, zero float/double, zero malloc):
 *   - transicoes wipe horizontal/vertical, iris (4 TILEs sem overdraw) e dissolve (Bayer 4x4 sem textura);
 *   - shake deterministico de HUD/UI em pixels com decaimento linear;
 *   - faixa de alto contraste atras de legendas (0=desligada, 1=translucida, 2=alto contraste opaco).
 */
typedef enum {
    SFX_TRANS_NONE     = 0,
    SFX_TRANS_WIPE_H   = 1,
    SFX_TRANS_WIPE_V   = 2,
    SFX_TRANS_IRIS     = 3,
    SFX_TRANS_DISSOLVE = 4
} ScreenFxTransMode;

void     ScreenFx_TransStart(ScreenFxTransMode mode, uint32_t frames, int abrir);
int      ScreenFx_TransActive(void);
int32_t  ScreenFx_TransProgressQ12(void);
void     ScreenFx_TransTick(uint32_t vblanks);
uint32_t ScreenFx_TransDraw(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                            int16_t w, int16_t h);

void     ScreenFx_HudShake(uint8_t amp_px, uint32_t frames);
void     ScreenFx_HudShakeTick(uint32_t vblanks, int16_t *out_dx, int16_t *out_dy);

uint32_t ScreenFx_SubtitleBox(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                              int16_t x, int16_t y, int16_t w, int16_t h, uint8_t contrast_mode);

int      ScreenFx_UiSelfTest(char *msg, int max);

#endif
