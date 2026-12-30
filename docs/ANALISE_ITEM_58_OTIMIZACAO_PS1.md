# Item 58: o prompt de otimização do PS1 (análise de 23/10/2026)

O usuário colou em 23/10 um "prompt mestre de otimização avançada e detalhe visual PS1" com 4 blocos e pediu para
conferir o que conflita com a engine do PS1, o que precisa melhorar e pôr na fila. Aqui está a conferência item por
item contra o código (`projects/MeuJogoPS1`, Studio C#) e a análise da regra 1 do `CLAUDE.md` para o que é novo.
**Nada foi implementado; cada item novo espera o aval.**

## O que vale para o texto inteiro

- O texto pede `desktop_studio_c/` e `runtime/` (Raylib): só existem no `_arquivado/`, que não se usa. Tudo vai no
  Studio C# e no `projects/MeuJogoPS1` (e passa para os outros jogos pelo `ps1cli atualizar-engine`).
- O texto manda parar depois de cada bloco "compilado". Aqui cada parte só termina com o gate do emulador e os números
  do quadro (regra 2 e a regra do FPS do PS1).
- Os números do texto não medidos não entram; cada item mede o custo em linhas do quadro (o orçamento é 263 linhas a
  60 fps e 526 a 30, `ps1_profiler.h`).

## A tabela

| # | Item do texto | Na engine hoje | Situação |
|---|---|---|---|
| 1a | LOD: textura vira cor lisa (Gouraud) com a distância | LOD1–3 só das entidades (`lod_assets`/`lod_dist` em `world_rooms.h`); o cenário é sempre desenhado com textura até a neblina | **Falta** (no cenário) |
| 1b | Sombra planar subtrativa (ABR 2) | A mancha redonda subtrativa embaixo do jogador e dos monstros (`Character_DrawShadow`, 23/10) e a sombra da lanterna | **Conflita com a escolha de 23/10** ("Mancha no chão"); a planar fica como opção só se o usuário quiser |
| 1c | Ciclo de paleta (fogo, água, neon) e relâmpago | As texturas da sala são de 4 bits com paleta (`ROOM.TIM`); o editor de paleta por faixas está no Studio (`Producao/Editor/PaletaFaixas.cs`); nada anima a paleta no jogo e não há relâmpago | **Falta** |
| 2a | Rastro de movimento (motion blur) | Não existe | **Falta** |
| 2b | Distorção da tela (calor, água) | Não existe (a "onda" do `font.c` é só do texto) | **Falta** |
| 2c | Fundo congelado do inventário | Não existe tela de inventário nem de pausa: o inventário é só a contagem (`inventory.c`) e os estados do jogo não têm pausa | **Falta a tela antes** (sem ela o efeito não tem onde ficar) |
| 3a | LZSS com o descompressor no scratchpad | Nada é comprimido; o scratchpad (1 KB) só é usado pelo vídeo (`fmv.c`, a tabela do MDEC) | **Conflita como está escrito**: a janela clássica do LZSS é de 4 KB e o scratchpad tem 1 KB. E o ganho não está provado (ver abaixo) |
| 3b | Os arquivos no disco na ordem das salas vizinhas (sem procurar) | O índice do disco já lê pela posição (`CDINDEX.BIN`, DT-418), mas os arquivos vão em ordem alfabética (`tools/cdrom_master.py`) | **Falta a ordem**; o índice já existe |
| 3c | Funções quentes juntas (`.text.hot`, menos de 4 KB) | O `ps1_custom.ld` põe todo o código num `.text` só; o perfilador mede as linhas por etapa | **Falta** |
| 4a | Walkmesh 2.5D com o som do passo por superfície | A colisão por caixas com pisos e andares (`collision.c`), a grade de navegação com andares (`nav.c`) e o terreno por área com o som do passo (`surfaces`, `SURFACE_*`) | **Já existe**; trocar por walkmesh de triângulos quebraria colisão, navegação, robô de QA e Studio sem ganho |
| 4b | Gravador e reprodutor de controle (modo demonstração) | A fita existe (`tape.c`) e é provada no gate, mas só nos builds de teste (`PS1_RECORD`/`PS1_HOTRELOAD`); não há modo demonstração na tela de início | **Falta só o modo demonstração** |

## Uma medida que muda a ordem: o tempo da troca de sala

No gate de 23/10, a troca da sala 1 para a 2 levou `carregar=117` vblanks (quase 2 s). O maior modelo de sala do jogo
de exemplo tem 35 KB (`SALA001.TMD`). Antes de comprimir (3a) ou reordenar o disco (3b), é preciso saber em que esses
117 vblanks vão (procura no disco, leitura, texturas para a VRAM, preparação da sala). Se o tempo for da procura, o 3b
resolve; se for da leitura de arquivos grandes, o 3a ajuda; se for da preparação, nenhum dos dois.

## A análise da regra 1, item por item

### 0. Medir as fases da troca de sala (novo, recomendado primeiro)
- **Vale?** Sim: decide se 3a e 3b valem a pena, com números.
- **Já existe?** A troca já mede as fases em vblanks (`PS1ENGINE:TRANS`), mas a fase "carregar" é um bloco só.
- **Modificar o existente?** Sim: abrir a fase "carregar" em procura, leitura, texturas e preparação.
- **Quebra?** Não; é só medida no build de teste.
- **Dificuldade:** P. **Riscos:** nenhum.

### 1a. Textura vira cor lisa com a distância (cenário)
- **Vale?** Sim: os triângulos com textura custam mais à GPU; longe, perto da neblina, o detalhe da textura já some.
- **Já existe?** LOD só das entidades; a neblina já recorta o que fica além dela (`FOGCULLTEST`).
- **Modificar o existente?** Sim: o `room_render.c` escolhe a primitiva sem textura passada uma distância; o Studio
  guarda a cor média da textura de cada triângulo no build.
- **Quebra?** O TMD ganha dados; o desenho perto não muda. As salas antigas sem a distância continuam iguais.
- **Dificuldade:** M. **Riscos:** o salto visível na troca (precisa ficar dentro da neblina); provar com a medida das
  linhas com e sem.

### 1b. Sombra planar
- **Vale?** Pouco agora: em 23/10 o usuário escolheu a mancha no chão; a planar desenha a malha do personagem de novo
  (o dobro de triângulos do personagem).
- **Recomendação:** não fazer, a não ser que o usuário peça a planar como opção.

### 1c. Ciclo de paleta e relâmpago
- **Vale?** Sim: água, fogo e luz piscando quase de graça (16 cores mandadas para a VRAM por quadro).
- **Já existe?** As texturas de 4 bits com paleta e o editor de faixas de paleta no Studio.
- **Modificar o existente?** O Studio marca a faixa da paleta e a velocidade; o jogo gira a faixa na VRAM. O relâmpago
  clareia a paleta (ou a cor da neblina) por alguns quadros, pelo script.
- **Quebra?** Não; texturas sem a marca não mudam.
- **Dificuldade:** M. **Riscos:** a paleta compartilhada entre texturas (girar uma gira as outras); provar lendo a VRAM.

### 2a. Rastro de movimento e 2b. distorção da tela
- **Vale?** Como efeito de momento (susto, veneno, calor), sim; ligado o tempo todo, não.
- **Já existe?** Não.
- **Como:** copiar a tela anterior e desenhar por cima, meio transparente (rastro), ou em tiras deslocadas (distorção).
- **Quebra?** Não, se for só pelo script e desligado por padrão. No modo de 480 linhas o custo dobra.
- **Dificuldade:** M cada. **Riscos:** o custo de encher a tela inteira na GPU; só entra com o FPS medido (a regra do
  FPS do PS1) e com o espaço da VRAM conferido.

### 2c. Fundo congelado do inventário
- **Vale?** Só depois de existir uma tela de inventário ou de pausa, que hoje não há.
- **Como, quando houver:** parar de trocar as telas e desenhar o menu sobre a última imagem, sem cópia extra na VRAM.
- **Dificuldade:** a tela de inventário é G (função nova grande, com o Studio); o fundo congelado em si é P.
- **Recomendação:** perguntar ao usuário se quer a tela de inventário e pausa; o fundo vem junto.

### 3a. Compressão (LZSS)
- **Vale?** Só se a medida (item 0) mostrar que a leitura pesa. Os arquivos das salas são pequenos (até 35 KB).
- **Conflito:** o texto põe a janela de 4 KB no scratchpad de 1 KB, o que não cabe; a janela teria de ficar na RAM ou
  ser de 1 KB (comprime menos).
- **Dificuldade:** M (o compressor no `ps1cli`, o descompressor no jogo, o teste de ida e volta). **Riscos:** o tempo
  da CPU para descomprimir pode comer o que se ganha na leitura.

### 3b. Ordem dos arquivos no disco pelas salas vizinhas
- **Vale?** Se a procura pesar (item 0): as salas vizinhas ficam perto no disco e a cabeça anda menos.
- **Já existe?** O índice pela posição (DT-418); falta só a ordem no `cdrom_master.py`, a partir do grafo de salas.
- **Quebra?** Não; o índice já acha cada arquivo onde ele estiver.
- **Dificuldade:** P. **Riscos:** nenhum além de provar o ganho com a medida.

### 3c. Funções quentes juntas
- **Vale?** Talvez: o cache de instruções do R3000A é de 4 KB; juntar as funções do laço de desenho pode tirar trocas
  do cache. O ganho só se sabe medindo.
- **Como:** marcar as funções mais usadas pelo perfilador com uma seção própria e o `ps1_custom.ld` as põe juntas.
- **Quebra?** Não muda a lógica; o mapa do `output.map` mostra o tamanho.
- **Dificuldade:** P/M. **Riscos:** nenhum ganho; aí volta como estava.

### 4b. Modo demonstração
- **Vale?** Sim, como nos jogos da época: na tela de início parada, o jogo se joga sozinho.
- **Já existe?** A fita (`tape.c`) com a conferência do estado; falta tocá-la no build normal, a fita no disco e a
  gravação pelo Studio.
- **Quebra?** Precisa que tudo no jogo dependa só da fita e da semente (a conferência do `TAPEHASH` já prova isso no
  build de teste).
- **Dificuldade:** M. **Riscos:** algo fora da fita mudar o resultado (tempo do CD); a conferência do estado avisa.

## A ordem recomendada

1. **0**, medir as fases da troca (P).
2. **3b**, a ordem no disco, se a procura pesar (P).
3. **1c**, o ciclo de paleta e o relâmpago (M).
4. **1a**, a textura que vira cor lisa longe (M).
5. **3c**, as funções quentes juntas, com a medida (P/M).
6. **4b**, o modo demonstração (M).
7. **2a/2b**, o rastro e a distorção como efeitos do script (M cada).
8. **3a**, a compressão, só se o item 0 mostrar ganho (M).

**Não fazer sem pedir de novo:** 1b (a sombra planar; a escolha foi a mancha), 4a (trocar a colisão por walkmesh).
**Depende de uma decisão:** 2c (precisa da tela de inventário e pausa, que não existe).

## O que foi feito e medido (aval de 23/10, na ordem recomendada)

| # | Resultado | Prova |
|---|---|---|
| 0 | ✅ A troca de sala medida por fase (`PS1ENGINE:TRANSFASES`, "TROCA (fases)" no gate). Sala 1 → 2: carregar = 117 vblanks = ler **94** (14 KB, 1 leitura) + texturas 17 + modelos 0 + resto 27 + espera 0. Os 14 KB levam ~3 vblanks no drive 2x: a leitura é a procura, não o tamanho | gate `emulator` |
| 3b | ✅ A ordem do disco pelas salas (`build/cd_order.txt`, `cdrom_master.py --ordem`). Ler foi de 94 para **92** vblanks: quase nada, porque a demora é a cabeça voltando da faixa de música (CD-DA) para os dados, não as procuras entre arquivos | gate `emulator`, `test_cdrom_master`, `DiscOrderTests` |
| 1c | ✅ A paleta animada por sala (`PALCYCLETEST`) e o comando `relampago` do script (`RELAMPAGOTEST`). **Correção da análise:** o relâmpago já existia nos sustos (`music.json`, a tela pisca de branco); agora o susto usa o mesmo `screen_fx` (18 quadros, força 127: a mesma curva de antes) e o desenho repetido saiu do `music.c` | gate `emulator` |
| 1a | ✅ A "textura até" por sala (`TEXFARTEST`, com a CPU e a GPU medidas). Ganho pequeno: na sala 1 do jogo de exemplo, a 4 m, CPU 183 → 177 e GPU 61 → 57 linhas; na CasaFechada, nada. Com o cache simulado, a CPU do mesmo desenho foi de 186 para 197 (mais que o ganho da GPU). Fica opcional por sala (desligada por padrão); vale em salas grandes e abertas, com a neblina longe | gate `emulator` |
| 3c | ❌ **Medido e desfeito.** O laço do cenário (`draw_prims_fast`) sozinho tem 3,5 KB; com o emissor liso, a seção quente ficou em 3.964 bytes. Com o cache simulado: desenho 190 → 192, lanterna 303 → 294, robô 336 → 337, pior quadro 472 → 462. Nada fora da variação de uma rodada; voltou como estava | medida com o cache simulado |
| 3a | ❌ **Cancelado pela medida do item 0**: os arquivos das salas são pequenos e o tempo da leitura é a procura | item 0 |
| 4b | ✅ O modo demonstração: a fita vira `cd/DEMO.BIN` ("🎞 Usar como demonstração" no ▶ Jogar) e o jogo a toca com a tela de início parada (`demoSeconds`, 20 s por padrão). `DEMOTEST OK`: 600 quadros, o mesmo estado da gravação | gate `fita` |
| 2a/2b | ✅ O rastro (`rastro quadros`) e a distorção (`distorcer quadros [força]`) do script, no `screen_fx`. Custo da GPU na tela inteira: rastro **98 linhas**, distorção **64** (um quadro a 60 fps tem 263): efeitos curtos, de susto ou de cena, não para ficar ligados | gate `emulator` (`SCREENFXTEST`) |

**A nota do cache de instruções:** o DuckStation deste computador roda com `RecompilerICache = false` (não simula o tempo
do cache de instruções), então os gates medem a CPU como se o cache sempre acertasse. Para o 3c e o 1a, a opção foi
ligada só durante a medição e voltou ao valor de antes no mesmo comando. Com ela ligada, os testes do memory card
(`MCTEST`, `MCDIR`, `INVSAVETEST`, `OPTSAVETEST`) falham, e com ela desligada passam: o caso ficou registrado na DT-423.
