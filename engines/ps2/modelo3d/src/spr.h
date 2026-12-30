#ifndef SPR_H
#define SPR_H

/*
 * P39 (13/11/2026): o mapa do scratchpad (SPR) do EE: 16 KB em 0x70000000, sem espera. Como o ps1_spad_map.h do PS1
 * (P20), um lugar só para as faixas de cada fase, conferidas na compilação, e uma variável de fase que quem escreve
 * confere antes (Spr_Pegar) e devolve depois (Spr_Soltar).
 *
 *   fase VÍDEO  0x0000..0x3BFF  o libmpeg (os 2 conjuntos de Blk/Res/MC do m_MC, libmpeg.c; auditoria A22)
 *   fase JOGO   0x0000..0x3FFF  livre fora dos vídeos (hoje só o autoteste IKSPRTEST, ik_rampa.c)
 *
 * As duas fases usam a mesma área: o vídeo e o jogo não rodam juntos, e a fase garante isso. O libmpeg deixa o estado
 * dele na área entre um vídeo e outro, então quem usa na fase JOGO guarda e devolve o que estava (como o IKSPRTEST).
 */

#define SPR_BASE          0x70000000u
#define SPR_TAMANHO       16384u

#define SPR_VIDEO_INICIO  0x0000u
#define SPR_VIDEO_FIM     0x3C00u /* exclusivo */
#define SPR_JOGO_INICIO   0x0000u
#define SPR_JOGO_FIM      0x4000u /* exclusivo */

#define SPR_PTR(desloc)   ((void *)(SPR_BASE + (desloc)))

_Static_assert(SPR_VIDEO_FIM <= SPR_TAMANHO, "a faixa do video passa do scratchpad");
_Static_assert(SPR_JOGO_FIM <= SPR_TAMANHO, "a faixa do jogo passa do scratchpad");
_Static_assert((SPR_JOGO_INICIO & 15u) == 0 && (SPR_VIDEO_INICIO & 15u) == 0, "as faixas do scratchpad alinhadas a 16");

enum { SPR_FASE_LIVRE = 0, SPR_FASE_VIDEO = 1, SPR_FASE_JOGO = 2 };

extern volatile int g_spr_fase; /* em mpeg.c */

/* 1 = a área é desta fase agora; 0 = está com a outra (não escreva) */
static inline int Spr_Pegar(int fase)
{
    if (g_spr_fase != SPR_FASE_LIVRE && g_spr_fase != fase) return 0;
    g_spr_fase = fase;
    return 1;
}

static inline void Spr_Soltar(int fase)
{
    if (g_spr_fase == fase) g_spr_fase = SPR_FASE_LIVRE;
}

#endif /* SPR_H */
