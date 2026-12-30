/*
 * PS2 ENGINE - OTIMIZACOES SEGURAS DE HARDWARE (CLEAN-ROOM, ZERO MALLOC NO LOOP)
 *
 * Complementa efeitos.c (bloom 1/4 res 160x112) e simd.c (frustum AABB VU0 + MMI PCM):
 *   1) Arena Scratchpad RAM 16 KB (0x70000000 no EE, 0 cache miss de D-Cache).
 *   2) Culling e distancias^2 em lote via VU0 macro-mode SIMD (4-float) com fallback C99 exato no host.
 *   3) Field Rendering opcional (640x224 em 480i com offset vertical de 0,5 px por campo,
 *      economia de ate ~50% do fillrate do GS em cenas pesadas; estilo Silent Hill 2 / MGS2).
 *   4) Orcamento e verificacao de seguranca de eDRAM para Z-buffer (PSMZ32 vs PSMZ24 vs PSMZ16 vs .FND).
 */
#ifndef PS2_HW_OPT_H
#define PS2_HW_OPT_H

#include <stdint.h>

#ifdef _EE
#include <tamtypes.h>
#include <draw.h>
#endif

#define PS2_SPR_ADDR       0x70000000u
#define PS2_SPR_CAP_BYTES  (16u * 1024u)

#define PS2_ZSM_32  0x00 /* GS_PSMZ_32 / GS_ZBUF_32 */
#define PS2_ZSM_24  0x01 /* GS_PSMZ_24 */
#define PS2_ZSM_16  0x02 /* GS_PSMZ_16 / GS_ZBUF_16 */

/* Inicializa o subsistema (ativa Field Rendering se compilado com -DPS2_FIELD_RENDER). */
void Ps2Hw_Iniciar(void);

/* ---- 1) Scratchpad RAM 16 KB (0x70000000 no EE, buffer alinhado no host) ---- */
void  Ps2Spr_Reset(void);
void *Ps2Spr_Alloc(uint32_t bytes, uint32_t align);
void  Ps2Spr_Stats(uint32_t *out_usado, uint32_t *out_pico, uint32_t *out_cap);

/* ---- 2) Batch VU0 macro-mode SIMD (distancia^2 e culling de esferas) ---- */
/* Cada esfera = { x, y, z, raio } alinhada em 16 bytes. */
void Ps2Hw_DistSqLote(const float cam[3], const float (*esferas)[4], int n, float *out_dist_sq);
int  Ps2Hw_CullEsferasLote(const float cam[3], float max_dist, const float (*esferas)[4], int n,
                           int *out_idx, int max_out);

/* ---- 3) Field Rendering 480i (offset subpixel 0,5 px por campo + letterbox GS opcional) ---- */
void Ps2Hw_FieldRender(int ligar);
int  Ps2Hw_FieldAtivo(void);
int  Ps2Hw_FieldParidade(void);
void Ps2Hw_FieldAlternar(void);
/* Barras verticais de recorte no GS (0 = cheio 640x448, 32 = 640x384 [-14% fillrate], 48 = 640x352 [-21% fillrate]). */
void Ps2Hw_Letterbox(int linhas_barra);
int  Ps2Hw_LetterboxAtual(void);

#ifdef _EE
qword_t *Ps2Hw_FieldAplicar(qword_t *q, const framebuffer_t *frame);
qword_t *Ps2Hw_FieldRestaurar(qword_t *q, const framebuffer_t *frame);
#endif

/* ---- 4) Orcamento de eDRAM para Z-buffer e compatibilidade com .FND ---- */
uint32_t Ps2Hw_ZBudgetBytes(int largura, int altura, int zsm);
int      Ps2Hw_ZCompativelFundo(int zsm);

/* Autoteste HWOPTTEST: valida SPR 16KB, VU0 vs C99, Field parity e Z-buffer eDRAM. */
int Ps2Hw_Teste(char *msg, int max);

#endif /* PS2_HW_OPT_H */
