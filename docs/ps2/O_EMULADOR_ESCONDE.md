# O emulador esconde (o ES4, 28/11/2026)

Cada diferença entre o PCSX2 e o console de teste (o SCPH-90006, regra 24) que já custou uma ida ao aparelho vira uma
regra. A conferência fica em `tools/verify/emulador_esconde.py` e roda no gate `auditoria`: a violação nova reprova; a
conhecida, com a dívida aberta, sai como aviso; a regra que só o console prova aparece na lista, sem aprovar nada.

| Regra | O que o emulador esconde | Visto no console | A conferência no gate |
|---|---|---|---|
| `480p` | O `graph_set_mode` do libgraph põe o 480p com 1440 de largura: a tela de 640 sai com a ampliação errada e a imagem anda para o lado. O PCSX2 mostra certo | 18/11 (a tela do PRDS no ps2link) | Todo `.c` de `engines/ps2` que liga o `GRAPH_MODE_HDTV_480P` acerta o `DISPLAY` com a largura de 1280 (2 x 640, centrada nos 1440), como o `prds_tela.c`. Conhecidos: o `modelo3d/src/main.c` e o `bancada/src/bancada.c` (DT-495) |
| `host` | O PCSX2 abre o `host:` (a pasta do PC); o console sem o ps2link não tem. O jogo de teste lia e gravava pelo `host:` e travou no aparelho | 17/11 (o Ponto Morto) | O build do disco do Studio e do ps1cli passa o `ENTREGA=sim` (`Ps2Projeto.cs`), sem os autotestes (regra 27) |
| `sif0` | O tratador do SIF0 que o `initCmdRpc` do ps2link instala come a resposta de um `SifLoadModule` pedido depois: a tela travava no PADMAN. No PCSX2 às vezes passava | 18/11 | No `ps2link_prds.patch`, o `Prds_ControlePreparar()` vem antes do `initCmdRpc()` |
| `pilha` | O ELF que passa do espaço antes da pilha (o ps2link em 0xF8000) roda no PCSX2 e cai no console (a TLB store exception) | 18/11 | A trava de memória (ES1, `trava_memoria.py`) no `ps2link.sh`, no `montar_central.py` e no gate da Central |
| `video` | O vídeo (a marca da engine) parou no 1º quadro no console; no PCSX2 andava | 17/11 | Nenhuma: só o console prova. Todo vídeo do jogo é conferido no aparelho (`REGRAS_DO_PS2.md`, seção 11) |

**Regra nova:** quando o console mostrar uma diferença, ela entra nesta tabela e no `REGRAS` do
`emulador_esconde.py` com a conferência (ou "só o console prova"), no mesmo commit da correção. O teste
`tools/verify/tests/test_emulador_esconde.py` prova que a conferência reprova o caso ruim.
