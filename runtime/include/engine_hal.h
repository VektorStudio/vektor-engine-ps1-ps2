#ifndef ENGINE_HAL_H
#define ENGINE_HAL_H

#include <stdint.h>
#include <psxgpu.h>
#include <psxgte.h>
#include "engine_types.h"

/*
 * Camada de abstração de hardware de vídeo do runtime PS1.
 * Double buffering 320x240, Ordering Table de HAL_OT_LENGTH entradas e pool de primitivas
 * de HAL_PRIM_POOL_SIZE bytes por buffer (memória estática, sem malloc).
 */
#define HAL_OT_LENGTH       4096
#define HAL_PRIM_POOL_SIZE  (128 * 1024)

/* Malha de quads com cor sólida por face (POLY_F4). Vértices em unidades GTE (1 m = 1024). */
typedef struct {
    const SVECTOR  *vertices;
    const uint8_t (*quads)[4];      /* índices em vertices, ordem horária vista de fora */
    const uint32_t *colors;         /* uma cor por quad: 0x00BBGGRR */
    uint16_t        quad_count;
    uint16_t        vertex_count;   /* P06: quantos vértices: o quad com índice >= isso é descartado (e contado) */
} HalMeshF4;

/* Inicializa GPU (ResetGraph, ambientes, saída de vídeo) e GTE. Retorna 0 em sucesso. */
int HAL_Init(void);

/* Limpa a OT e o pool do buffer de desenho atual. */
void HAL_BeginFrame(void);

/* Espera a GPU e o V-Blank, troca os buffers e envia a OT do quadro por DMA (DrawOTag). */
void HAL_EndFrame(void);

/* Projeta a malha com a GTE e insere os quads visíveis na OT. Retorna quantos foram submetidos. */
int HAL_RenderMeshF4(const HalMeshF4 *mesh, const Transform3D *tf);

/* Bytes do pool de primitivas usados / livres no buffer atual. */
uint32_t HAL_GetAllocatedPrimitives(void);
uint32_t HAL_GetFreeMemory(void);

/* P06: quantos quads o HAL_RenderMeshF4 descartou por índice de vértice >= vertex_count (desde o começo) */
uint32_t HAL_GetBadIndexCount(void);

/* Ambiente de desenho do último quadro enviado à GPU (usado pela sonda de framebuffer). */
const DRAWENV *HAL_GetLastDrawEnv(void);

#endif // ENGINE_HAL_H
