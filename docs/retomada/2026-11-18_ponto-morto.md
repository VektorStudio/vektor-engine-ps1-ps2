# Retomada: o Ponto Morto (a sessão do teste no console, 18/11/2026)

O retrato completo do PS2 inteiro (as outras sessões, a fila, as 43 dívidas) está em
`docs/ps2/PAUSA_DO_PS2_2026-11-18.md` (commit `5473c681`). Aqui, só o desta sessão.

## O que eu estava fazendo

O bloco PM da fila (`docs/FILA_MEGAPROMPT_2026-11-10.md`, seção 3): o Ponto Morto depois do teste no SCPH-90006.
Parei entre itens: o PM4a commitado e o PM5 a PM12 sem começar. Nenhum gate, build ou emulador meu está rodando.

## Commitado (os hashes)

- `79d9ef27` PM1: a entrega para o console (sem os autotestes; o ID `HPON_559.96`)
- `ac850cd5`, `c663666a` PM2: o menu (a arte, NOVO JOGO, o vídeo 480i/480p, a música, o carregamento)
- `e61d1368` PM2b: a marca em 16:9 e o `semMarcaEngine`
- `2c656464`, `ac76c8a7` PM3: a versão de teste com o relatório no pendrive (e nas demos)
- `e688ac64` PM4a: o mapa mais fechado, parte 1
- `69eaad90` o bloco PM na fila; `5f192a0b`, `6bc3a365` o falso positivo L1/L2 no `fila_estado.py`
- `5473c681` o retrato da pausa

## Sem commit (meu)

- Nada de código. A entrega em `projects_ps2/PontoMorto/entrega/OPL/` (`DVD/`, `APPS/`, `ART/`) é saída do build (fora do
  git), feita às 02:24 com tudo acima.
- Os `projects_ps2/PontoMorto/src/atores_ia.c`, `icone_ia.c` e `personagem_ia.c` mudados são de antes desta sessão (gerados
  pelo build): ficam como estão.

## Os gates

- `docs`: passa (o último às 05:46).
- `ps2` completo: **reprova por coisa de fora**: o `engines/ps2/modelo3d/src/fisica.c` da sessão do Three.js (TJ5a) não
  compila (`-Werror=double-promotion` nas linhas 344, 359, 375 e 421) e quebra 7 testes .NET. O meu trabalho foi provado
  pelos testes do disco (`Ps2IsoTests`), pelo `FLUXOTEST`, pelo `RELATORIOTEST` e pelo Ponto Morto no PCSX2 (feito numa
  cópia em `%TEMP%\pm_copia`: dentro do repositório o indexador do Windows prende os `.c` gerados).

## O próximo passo exato

1. Antes de qualquer gate: o `fisica.c` corrigido ou fora da engine (quem é dono: a sessão do Three.js).
2. O PM6 (o texto quebrado e centralizado na tela) ou o PM7 (a praça menor, o relevo, o fundo com os morros), no
   `projects_ps2/PontoMorto/scripts/jogo.lua`; depois de cada um, a `entrega` e a `entrega --teste` refeitas.

## Esperam o usuário

- PM5: testar as duas entregas no console e trazer a pasta `APPS/PONTO_MORTO_TESTE/RELATORIO/` do pendrive.
- PM8: o aval das ideias da escuridão (o recomendado: 1, 2, 3 e 5).
- A proposta de vários vídeos de abertura dos estúdios (`assets/video/logos/`): sem aval.
- Tirar a pasta do projeto da indexação do Windows (Configurações → Pesquisando no Windows).
