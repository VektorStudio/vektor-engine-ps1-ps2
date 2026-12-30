# O guia das 8 etapas: de um jogo novo ao disco (F11, 28/11/2026)

Liga cada etapa da produção de um jogo às ferramentas e aos gates que já existem nesta engine. Cada comando e cada
função daqui foi conferido rodando em 28/11 (a ajuda do `ps1cli`, a do `verify.py` e a lista das funções do Lua no
`script.c`). O que ainda não existe aponta o item da fila (`docs/FILA_MEGAPROMPT_2026-11-10.md`), sem fingir que existe.

O jogo de PS1 fica em `projects/<nome>` e o de PS2 em `projects_ps2/<nome>`. O jogo leva uma cópia da engine; o que é
função de todos os jogos entra na engine e no Core, com autoteste e gate. No projeto fica só o que é daquele jogo: as
salas, os scripts, os assets e o roteiro.

## As etapas

| Etapa | O que fazer | Como (conferido) | A prova |
|---|---|---|---|
| 1. O projeto | O GDD, o perfil do console e o projeto novo | PS1: `ps1cli new <nome>` (`--modelo referencia` ou `casa`). PS2: `ps1cli ps2 novo <nome>` (não `ps2 new`; `--modelo modelo3d` ou `modelo2d`) | PS1: `verify.py game`. PS2: `verify.py ps2` |
| 2. As salas | O mapa, as portas e o carregamento | PS1: o `rooms.json` (as salas acima de ±32 m pelas células, o R6). PS2: o modo sala do pacote (`"pacoteSalaKb"` e `"vramSalaKb"` no `ps2projeto.json`), o `ps2.ir_para` e o `ps2.porta` | PS1: `verify.py sala --sala <id>` (o gate rápido de uma sala) e `verify.py rota`. PS2: o `PERCURSO` do `jogo.lua` no `verify.py ps2` |
| 3. O protagonista | O modelo, o esqueleto e os clipes | O Editor de personagem do Studio (PS1 e PS2) e o `ps1cli ps2 personagem`; no PS1, o `ps1cli animacoes` acrescenta os clipes novos do personagem pronto. Os sons nos quadros do clipe são o F7 | `SKINVU` e `MISTURATEST` (PS2), o `PERSIA` (o vértice do jogo contra o do Studio) |
| 4. Os inimigos | A IA, os estados e o combate | PS1: as IAs em script (`.ps1ia`, `Ai_Tick`). PS2: `ps2.entidade`, `ps2.entidade_ator` e `ps2.spawn`. As vagas de ataque são o E3; os membros que soltam, o F59 e o F60 | `ENTIDADETEST`, `ATORTEST` e `ATORJOGO` (PS2) |
| 5. Os enigmas | Os itens, as marcas e as travas | `ps2.marca` e `ps2.marcas_salvar` (PS2), o inventário (`ps2.inventario_adicionar`). O cofre e o circuito são o F50; a inspeção com segredo, o F49 | O autoteste de cada função e o robô de QA do gate |
| 6. A narrativa | O diálogo, a fala e as cenas | `ps2.dialogo`, `ps2.legenda`, `ps2.cinematica`, `ps2.video("nome")` (os vídeos de `assets/videos/`, só no disco). As tags do diálogo são o F42; a trava da direção no corte, o F48 | `CINEMATEST`, `VIDEOLUA` e `BOCATEST` (PS2) |
| 7. A luz e o som | A luz assada, a sombra e a mistura | PS2: `ps2.luz_assada` e `ps2.luz_modo` (a luz é pintada: regra 29). PS1: `RoomRender_ProbeLight`. As sondas do PS2 são o F55; a sombra pela altura, o F56; o pico e o RMS dos sons, o F8 | `LUZASSADA` e o `SOM3DTEST` (PS2); as fotos como na tela (regra 20) |
| 8. A estabilidade e o disco | A memória, a pilha, o FPS e a ISO | PS1: `ps1cli pilha` (o pior caminho da pilha) e `ps1cli build` (o disco pelo `cdrom_master.py` e a ordem por sala). PS2: o `MEMMAPA` e `python tools/verify/memoria_modulos.py`; a ISO pelo `ps1cli ps2 entrega` (`PS2_ENTREGA`, o Game ID da regra 27). A trava da física é o F29; a ordem do disco do PS2, o F27 | PS1: `verify.py game` + `emulator` (e `rota` para o FPS, regra 16). PS2: `verify.py ps2` com o `PERCURSO` (regra 5) |

## Os gates, conferidos (`python tools/verify/verify.py --help`)

- **PS1:** `rapido` e `sala` acham erro cedo, mas não aprovam o commit; aprovam o `game` e o `emulator` (o `rota` para o
  FPS). O `sala` mede uma sala pelo `--sala <id>` do `rooms.json`; o `--project` escolhe o jogo de `projects/`.
- **PS2:** `ps2 --rodadas auto` (o padrão: só as rodadas do que mudou), `todas` (antes de uma entrega) ou os nomes
  separados por vírgula (`"modelo3d,ps2gl"`).
- **Os testes do C#:** `dotnet` (o Core e o Studio).

## As funções do Lua que o texto antigo trazia com outro nome

- `ps2.pausa` (não `ps2.pausar`): a pausa do jogo.
- `ps2.log` existe: escreve no registro (`host:ps2engine.log`).
- O `ps1cli convert mesh` recebe a saída como o 2º argumento (`ps1cli convert mesh <in.obj> <out.tmd> [--scale 1024]`):
  não há `--out`.

## O que o texto antigo trazia errado (e o certo)

| Ponto | O texto dizia | O certo |
|---|---|---|
| A lanterna do PS1 | `flash_intensity_direto`: a intensidade pelo `along` e o `lat` que a GTE já deu | Não é exata no estilo 1 (a lanterna inclinada e o eixo de lado sem comprimento 1); a conta fica a do `RoomRender_FlashIntensity` (o bloco B da fila, R2) |
| O limite de uma sala do PS1 | "teto de 6.553 triângulos (128 KB / POLY_F3)" | As salas usam primitivas com textura e Gouraud, maiores que o POLY_F3; o limite que vale é o das linhas de varredura (regra 16), que o painel do viewport mostra pelo `Ps1Budget` |
| O comando do projeto do PS1 | `ps1cli novo` | `ps1cli new` |
| O SPU2 | 24 canais pelo `audsrv` | 48 vozes; a engine usa o `audsrv` e o `libsd` e mistura a música no EE |
| O `malloc` | "zero `malloc` no laço" | No PS1 o runtime não chama `malloc`; no PS2 as alocações por sala vão na `arena.c` |
| O disco do PS1 | `tools/build_iso.py`, 2352 bytes | O `ps1cli build` (o `cdrom_master.py` e a `cd_order.txt`), conferido pelo gate `game` |
