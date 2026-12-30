#ifndef PS1_FUNDO_PRE_H
#define PS1_FUNDO_PRE_H

#include <stdint.h>

/**
 * Fundo pré-renderizado geral com câmera fixa e recortes de primeiro plano (estilo Resident Evil),
 * desenhado diretamente pela GPU usando duas tiras na VRAM (256+64 px) + até 16 máscaras ordenadas na OT.
 * Zero float, zero malloc.
 */
#define FUNDO_PRE_MAX_MASKS 16
#define FUNDO_MASK_FLAG_SEMI 0x01u /* semitransparencia (STP) da GPU do PS1 */
#define FUNDO_MASK_FLAG_POLY 0x02u /* quad/poligono recortado (POLY_FT4) */

typedef struct {
    int16_t  x;
    int16_t  y;
    uint16_t w;
    uint16_t h;
    uint16_t otz;
    uint8_t  u;
    uint8_t  v;
    uint16_t tpage;
    uint16_t clut;
    uint8_t  flags;
    uint8_t  pad;
    int16_t  px[4]; /* usado quando FUNDO_MASK_FLAG_POLY esta ativo */
    int16_t  py[4];
    uint8_t  pu[4];
    uint8_t  pv[4];
    uint16_t pad2;
} Ps1FundoMask;

_Static_assert(sizeof(Ps1FundoMask) % 4 == 0, "Ps1FundoMask deve ser multiplo de 4 bytes");

void FundoPre_Reset(void);
void FundoPre_SetBackground(uint16_t tpage_left, uint16_t tpage_right, uint16_t clut,
                            uint8_t u0, uint8_t v0, uint8_t is_15bit);
int FundoPre_AddMask(int16_t x, int16_t y, uint16_t w, uint16_t h, uint16_t otz,
                     uint8_t u, uint8_t v, uint16_t tpage, uint16_t clut);
int FundoPre_AddMaskEx(int16_t x, int16_t y, uint16_t w, uint16_t h, uint16_t otz,
                       uint8_t u, uint8_t v, uint16_t tpage, uint16_t clut, uint8_t semi_trans);
/** Mascara poligonal/recortada (POLY_FT4) com transparencia por cor-chave (RGB 0,0,0) e STP opcional. */
int FundoPre_AddPolyMask(const int16_t xs[4], const int16_t ys[4], const uint8_t us[4], const uint8_t vs[4],
                         uint16_t otz, uint16_t tpage, uint16_t clut, uint8_t semi_trans);
void FundoPre_SetActive(int on);
int FundoPre_IsActive(void);
uint32_t FundoPre_MaskCount(void);

/** Emite o fundo (no slot mais distante da OT) e as máscaras de profundidade configuradas. */
uint32_t FundoPre_Draw(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool,
                       uint32_t *prim_offset, uint32_t pool_size);

/** FUNDOPRETEST: verifica emissão do plano 320x240 e das máscaras na OT esperada. Devolve 1 se passou. */
int FundoPre_SelfTest(char *msg);

#endif /* PS1_FUNDO_PRE_H */
