/**
 * ==============================================================================
 * SONY PLAYSTATION 1 - EXTENDED GRAPHICS LIBRARY (libgs.lib)
 * ==============================================================================
 * Conformidade Canónica com o Manual Sony Run-Time Library 4.6 (LIBREF46)
 * Páginas 9-3 a 9-112: Gestão de Objetos 3D, Grafo de Cena e Ordering Tables.
 *
 * Silício Target: MIPS R3000A / Coprocessador 2 (GTE) / GPU CXD8514Q.
 * Regras Invioláveis: Ponto Fixo Q12/Q16, Zero Float, Zero Double, Zero Malloc,
 * Estruturas alinhadas a 4 bytes (__attribute__((aligned(4)))).
 * ==============================================================================
 */

#ifndef PS1_LIBGS_H
#define PS1_LIBGS_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>

#ifndef _PSXGTE_NO_INLINE_NORMALCLIP
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#endif
#include "psxgte.h"

#ifdef __cplusplus
extern "C" {
#endif

#ifndef _U_TYPES_DEFINED
#define _U_TYPES_DEFINED
typedef unsigned char  u_char;
typedef unsigned short u_short;
typedef unsigned long  u_long;
#endif

/* ========================================================================= */
/* 1. CONSTANTES DE ATRIBUTOS E SINALIZADORES DE RENDERIZAÇÃO                */
/* ========================================================================= */

#define GS_FLAT          0x00000000u  /* Shading constante (Flat Shading) */
#define GS_GOURAUD       0x00000001u  /* Shading suave (Gouraud Shading) */
#define GS_ALON          0x00000000u  /* Iluminação ativa (Light On) */
#define GS_ALOFF         0x00000002u  /* Iluminação desativada (Light Off) */
#define GS_TEX           0x00000004u  /* Textura mapeada ativa */
#define GS_NOTEX         0x00000000u  /* Sem textura / cor sólida */
#define GS_FOG           0x00000008u  /* Atenuação por neblina / Depth Cueing */
#define GS_SEMITRANS     0x00000010u  /* Semi-transparência ativa (GPU ABE) */
#define GS_DIV           0x00000020u  /* Subdivisão analítica de polígonos */

#define GS_COORD_CLEAN   0x00000000u  /* Matriz de coordenadas sincronizada */
#define GS_COORD_DIRTY   0x00000001u  /* Matriz local alterada (precisa recalcular) */

/* ========================================================================= */
/* 2. ESTRUTURAS CANÓNICAS DA LIBGS (PÁGINAS 9-3 A 9-30)                     */
/* ========================================================================= */

/* Nó de Coordenadas e Grafo de Cena Hierárquico */
typedef struct GsCOORDINATE2 {
    unsigned long flg;                 /* Flag: GS_COORD_CLEAN ou GS_COORD_DIRTY */
    MATRIX        coord;               /* Matriz local de transformação relativa ao pai */
    MATRIX        work;                /* Matriz de mundo computada combinada */
    struct GsCOORDINATE2 *super;       /* Ponteiro para o nó pai (NULL para raiz) */
} __attribute__((aligned(4))) GsCOORDINATE2;

/* Entrada / Tag da Ordering Table */
typedef struct GsOT_TAG {
    unsigned long p;                   /* Endereço / apontador da tag seguinte */
} __attribute__((aligned(4))) GsOT_TAG;

/* Estrutura da Ordering Table Multicamada */
typedef struct GsOT {
    unsigned long length;              /* Número de entradas (ex: 256, 1024, 4096) */
    struct GsOT_TAG *org;              /* Início da área de memória física da OT */
    unsigned long offset;              /* Deslocamento de escala Z */
    unsigned long point;               /* Ponto de divisão para planos próximos */
    struct GsOT_TAG *tag;              /* Entrada ativa / corrente */
} __attribute__((aligned(4))) GsOT;

/* Descritor de Objeto 3D TMD */
typedef struct GsDOBJ2 {
    unsigned long *tmd;                /* Ponteiro de memória para o binário TMD */
    struct GsCOORDINATE2 *coord2;      /* Nó de coordenadas que rege o objeto */
    unsigned long attribute;           /* Atributos de renderização (GS_FLAT, etc.) */
} __attribute__((aligned(4))) GsDOBJ2;

/* Descritor de Câmara 3D e Projeção */
typedef struct GsVIEW2 {
    VECTOR vview;                      /* Posição da câmara no mundo */
    VECTOR vtarget;                    /* Ponto de mira da câmara */
    long   rz;                         /* Ângulo Roll em radianos Q12 */
    struct GsCOORDINATE2 *super;       /* Nó de coordenada do pai (caso atrelada) */
    MATRIX view;                       /* Matriz de visão combinada calculada */
} __attribute__((aligned(4))) GsVIEW2;

/* Sistema de Iluminação Global (3 Luzes Direcionais + Ambiente) */
typedef struct GsGLIGHT {
    SVECTOR light[3];                  /* 3 vetores direcionais normalizados em Q12 */
    CVECTOR color[3];                  /* Cores RGB das 3 fontes direcionais */
    uint8_t ambient_r;                 /* Componente ambiente R */
    uint8_t ambient_g;                 /* Componente ambiente G */
    uint8_t ambient_b;                 /* Componente ambiente B */
    uint8_t pad;
} __attribute__((aligned(4))) GsGLIGHT;

/* ========================================================================= */
/* 3. SUBSISTEMAS E FUNÇÕES DO GRAFO DE CENA E OT (PÁGINAS 9-31 A 9-108)     */
/* ========================================================================= */

/* Gestão de Coordenadas Hierárquicas */
void GsInitCoordinate2(struct GsCOORDINATE2 *super, struct GsCOORDINATE2 *base);
void GsGetLw(struct GsCOORDINATE2 *coord, MATRIX *lw);
void GsGetLs(struct GsCOORDINATE2 *coord, MATRIX *ls);
void GsSetCoordDirty(struct GsCOORDINATE2 *coord);

/* Ordering Tables Multicamada */
void GsClearOt(int offset, int point, GsOT *ot);
void GsSortOt(GsOT *ot_src, GsOT *ot_dst);
void GsDrawOt(GsOT *ot);

/* Processamento de Objetos TMD */
int  GsLinkObject4(unsigned long *tmd, GsDOBJ2 *obj, int obj_no);
void GsSortObject4(GsDOBJ2 *obj, GsOT *ot, int shift, unsigned long *scratchpad);

/* Configuração de Câmara e Iluminação */
void GsSetView2(GsVIEW2 *view);
void GsSetLightMode(int mode);
void GsSetAmbient(long r, long g, long b);
void GsSetFlatLight(int id, const SVECTOR *dir, const CVECTOR *col);
GsVIEW2* GsGetCurrentView2(void);
GsGLIGHT* GsGetCurrentLight(void);

#ifdef __cplusplus
}
#endif

#endif /* PS1_LIBGS_H */
