# libmpeg (cópia do ps2sdk, AFL-2.0)

Cópia do `ee/mpeg` do ps2sdk (Copyright (c) 2006-2007 Eugene Plotnikov, Academic Free License 2.0; ver o LICENSE do
ps2sdk), compilada dentro do jogo pelo Makefile do modelo3d no lugar do `-lmpeg` do ps2dev.

Mudança (2026-10-13), em `libmpeg_core.c`, `_MPEG_CSCImage`: a marca `s_CSCFlag` passa a ser ligada **antes** de
disparar a conversão de cor no IPU. No original ela era ligada depois; se a interrupção do fim chegasse antes, a marca
ficava presa e o `_MPEG_Suspend`/`_MPEG_Destroy` esperavam para sempre.

Limites conhecidos (ver docs/DIVIDAS_TECNICAS.md, DT-89):
- o último quadro do fluxo não sai (N - 1): o conversor do Studio repete o último quadro;
- quadros com mais de 1023 macroblocos (ex.: 640x448 = 1120) travam no caminho em pedaços da conversão de cor: o
  conversor usa no máximo 1023 (ex.: 576x432).
