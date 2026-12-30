/*
 * Nomes no estilo das bibliotecas da Sony (LIBGTE/LIBGPU) usados pelo demo do runtime, implementados com
 * o PSn00bSDK. Antes ficavam enxertados dentro de uma cópia modificada de psxgte.h/psxgpu.h do SDK; com o
 * SDK único em sdk/ (DT-27) eles ficam aqui, sem alterar os headers do SDK.
 */
#ifndef SONY_COMPAT_H
#define SONY_COMPAT_H

#include <psxgte.h>
#include <psxgpu.h>
#include <inline_c.h>

#define SetGeomOffset(x, y) gte_SetGeomOffset(x, y)
#define SetGeomScreen(h)    gte_SetGeomScreen(h)
#define SetRotMatrix(m)     gte_SetRotMatrix(m)
#define SetTransMatrix(m)   gte_SetTransMatrix(m)

/* Transforma e projeta um quadrilátero; devolve o Z médio (OTZ). p recebe o resultado do NCLIP. */
static inline long RotTransPers4(
    const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, const SVECTOR *v3,
    long *sxy0, long *sxy1, long *sxy2, long *sxy3,
    long *p, long *otz, long *flg
) {
    int _flg = 0;
    gte_ldv3(v0, v1, v2);
    gte_rtpt();
    gte_nclip();
    gte_stopz(p);
    gte_stsxy3(sxy0, sxy1, sxy2);
    gte_ldv0(v3);
    gte_rtps();
    gte_avsz4();
    gte_stotz(otz);
    gte_stsxy(sxy3);
    gte_stflg(&_flg);
    if (flg) *flg = (long)_flg;
    return *otz;
}

static inline long NormalClip(long x0, long y0, long x1, long y1, long x2, long y2) {
    return ((x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0));
}

#define SetPolyF4(p) setPolyF4(p)
#define SetPolyG4(p) setPolyG4(p)
#define SetPolyFT4(p) setPolyFT4(p)
#define SetPolyGT4(p) setPolyGT4(p)
#define SetPolyF3(p) setPolyF3(p)
#define SetPolyG3(p) setPolyG3(p)
#define SetPolyFT3(p) setPolyFT3(p)
#define SetPolyGT3(p) setPolyGT3(p)
#define SetSemiTrans(p, abe) setSemiTrans(p, abe)

#endif /* SONY_COMPAT_H */
