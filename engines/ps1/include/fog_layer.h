/**
 * ==============================================================================
 * PS1 ENGINE - CAMADA DE NEBLINA EM BITMAP ANIMADA (SEMITRANSPARÊNCIA + TEXTURE WINDOW + UV SCROLL)
 * ==============================================================================
 * Uma textura pequena (8..128 texels, potência de 2) é repetida pela tela com o "texture window" da GPU
 * (GP0 E2h) e desenhada com semitransparência; o deslocamento de UV a cada quadro dá o movimento do vento.
 *
 * Regras de hardware usadas (psx-spx, "GPU"):
 *  - ABR (bits 5-6 da página de textura): 0 = B/2+F/2, 1 = B+F, 2 = B-F, 3 = B+F/4 (B = fundo, F = textura);
 *  - em primitiva texturizada, a semitransparência só vale nos texels com o bit 15 (STP) ligado; texel 0000h é
 *    transparente; 8000h é preto (opaco quando a primitiva não é semitransparente);
 *  - texture window: Texcoord = (Texcoord AND NOT(Mask*8)) OR ((Offset AND Mask)*8), em passos de 8 texels;
 *  - polígonos não desenham a última coluna/linha (borda direita/inferior excluída).
 * O enum segue o código ABR do hardware (os prompts numeravam diferente; ver docs/ANALISE_PROMPTS.md).
 * ==============================================================================
 */

#ifndef FOG_LAYER_H
#define FOG_LAYER_H

#include <stdint.h>
#include <stdbool.h>

typedef enum {
    FOG_BLEND_HALF    = 0, /* 0.5B + 0.5F: neblina translúcida padrão */
    FOG_BLEND_ADD     = 1, /* 1.0B + 1.0F: fumaça iluminada */
    FOG_BLEND_SUB     = 2, /* 1.0B - 1.0F: escuridão / sombras */
    FOG_BLEND_QUARTER = 3  /* 1.0B + 0.25F: névoa leve */
} FogBlendMode;

typedef struct {
    bool         active;
    bool         semi_transparent; /* false: desenha opaco (útil para conferir a textura) */
    bool         raw_texture;      /* true: sem modulação de cor (r/g/b ignorados) */
    FogBlendMode blend;
    uint8_t      tex_mode;         /* 0 = 4 bits (CLUT), 1 = 8 bits (CLUT), 2 = 15 bits direto */
    uint16_t     tex_x, tex_y;     /* posição da textura na VRAM (alinhada ao tamanho em texels) */
    uint16_t     clut;             /* getClut(x, y) para 4/8 bits */
    uint8_t      tex_w, tex_h;     /* 8, 16, 32, 64 ou 128 texels */
    int16_t      speed_u_q12;      /* deslocamento por quadro, em texels Q12 (4096 = 1 texel) */
    int16_t      speed_v_q12;
    int32_t      u_q12, v_q12;     /* fase atual (mantida dentro de 0..tex*4096) */
    uint8_t      r, g, b;          /* modulação (128 = cor original da textura) */
    int16_t      x, y, w, h;       /* retângulo na tela */
} FogLayer;

/* Avança o deslocamento de UV um quadro (sem ponto flutuante) */
void FogLayer_Update(FogLayer *f);

/* Bytes de primitivas que FogLayer_Render precisa para o retângulo configurado */
uint32_t FogLayer_PrimBytes(const FogLayer *f);

/*
 * Monta as primitivas no slot da OT (normalmente o mais próximo da câmera, para ficar por cima da cena):
 * janela de textura, quadros POLY_FT4 de até 128x128 e a janela restaurada. Devolve o novo ponteiro livre do
 * buffer de primitivas, ou NULL se não couber (nada é adicionado).
 */
uint8_t *FogLayer_Render(const FogLayer *f, uint32_t *ot_slot, uint8_t *prim, const uint8_t *prim_end);

#endif /* FOG_LAYER_H */
