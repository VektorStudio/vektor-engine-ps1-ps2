# O bloco EF: os essenciais que faltam nas duas engines (21/11/2026)

O pedido do usuário (21/11): olhar as duas engines como um desenvolvedor de jogos de PS1 e PS2, etapa por etapa da
esteira do Studio (1 ⚙ Projeto, 2 🧱 Modelos, 3 🗺 Mundo, 4 🔊 Som, 5 🎬 Diretor, 6 🧠 Lógica, 7 ▶ Testar e lançar), e fazer
a fila do que é essencial e falta. **Nada foi alterado no código.** Esta fila não entrou na fila principal
(`docs/FILA_MEGAPROMPT_2026-11-10.md`): pela regra 21, ela entra lá só com o aval do usuário, e cada item passa pelo
debate da regra 1 antes de começar. O PS2 segue congelado: os itens do PS2 só andam quando o usuário liberar.

Como foi feito: duas auditorias só de leitura, uma por engine, com uma lista de ~60 itens que todo jogo da época tem;
cada item com a prova no código (arquivo e linha). Os itens marcados "não tem" foram conferidos de novo por busca no
código (o menu de pausa do PS1, o SEQ/VAB, o multitap, o `SetVideoMode`, os mipmaps, o estado do leitor do PS2, o roubo
de vozes do PS2, o game over do PS2, a neblina do GS).

**A prioridade:**
- **A**: segura o lançamento (um jogo comercial da época não sai sem isso, ou o jogo quebra no console);
- **B**: o jogador espera, a falta aparece;
- **C**: depende do gênero do jogo ou é acabamento.

**O tamanho:** P (um dia), M (alguns dias), G (uma semana ou mais).

## O que já está bom (para não refazer)

- **PS1:** build de entrega e de teste, orçamento por projeto, multi-disco, esqueleto, LOD, atlas da VRAM,
  semitransparência, reflexo, subdivisão contra a distorção, OT, neblina da GTE, luz assada e dinâmica, câmeras,
  portas e gatilhos, água, sombra, XA, CD-DA, reverb, som 3D com Doppler, roubo de vozes, cinemáticas, STR, legendas,
  título, opções, créditos, script e IA, pathfinding, combate, save com CRC e duas cópias, troca de botões, DualShock,
  depurador, profiler, tela de erro, tampa do CD aberta, controle solto pausa, ISO.
- **PS2:** 480p, entrega e teste, orçamento da RAM, da VRAM e da SPU2, idiomas, skinning na VU1, blend de clipes, LOD,
  PSMT4/8, alfa, envmap, frustum na VU0, guard band, câmeras, portas, partículas, água e mar, bloom, eco, DOF, Lua com
  ~315 funções, IA, inventário, combate, marcas, save com icon.sys e ícone 3D, DualShock 2 com pressão, multitap, USB,
  título, pausa, opções, créditos, legendas, profiler e linha do tempo, crash handler, ISO com SYSTEM.CNF.

## A fila

### Prioridade A (segura o lançamento)

| # | Engine | Etapa | O que falta | Prova de que falta | Tamanho | DT |
|---|---|---|---|---|---|---|
| EF1 | PS1 | 5 Diretor | **Menu de pausa no START** (continuar, opções, voltar ao título, com o jogo parado). Hoje só há pausas automáticas (caderno, controle solto, tampa) | `main.c:5230` (o `paused` não tem menu); nenhum `PAUSE_MENU` | M | nova |
| EF2 | PS1 | 7 Testar | **As mensagens do cartão de memória:** "sem cartão", "não formatado", "cartão cheio", "não tire o cartão", a opção de formatar e a confirmação antes de sobrescrever. Hoje o jogador só vê "FALHOU" | `memcard.h:28-33` tem os códigos; `main.c:3915` mostra só "FALHOU"; o atalho de save só faz `printf` (`main.c:2411`) | M | nova |
| EF3 | PS2 | 6 Lógica / 7 | **As mesmas telas do cartão no PS2**, mais o aviso de cartão retirado no meio do save | `cartao.c:131-137` detecta; o Lua só recebe true/false | M | nova |
| EF4 | PS2 | 7 Testar | **Erro de leitura do disco e tampa aberta:** conferir o estado do leitor, mostrar o aviso e tentar de novo (o PS1 já tem, `cd_stream.c`) | `disco.c:162-203` só abre e lê; nenhum `sceCdStatus`/tray na engine | M | nova |
| EF5 | PS2 | 4 Som | **Prioridade e roubo de vozes:** a 25ª voz é recusada e o som some (o PS1 já rouba a voz mais baixa) | `som.c:329` (`AUDSRV_ERR_NO_MORE_CHANNELS`) | M | nova |
| EF6 | PS2 | 3 Mundo | **Carregar por partes (streaming de áreas):** o `PACOTE.BIN` inteiro fica na RAM, o que limita o tamanho do jogo aos 32 MB | `pacote.c:61` só chamado no boot (`main.c:1520`) | G | DT-488, MODULOS §3 |
| EF7 | PS2 | 2 Modelos | **Texturas por sala na VRAM** (subir só as da sala e das vizinhas), junto do EF6 | tudo sobe no boot; o anel (`anel.c`) só gira as do quadro | G | DT-488 |
| EF8 | os dois | 7 Testar | **O jogo inteiro rodando no console** (o PS1 pela BIOS de verdade, o PS2 a ISO de entrega pelo OPL) | DT-480, DT-483 (PS1); PM5 (PS2) | depende do usuário | DT-94, DT-466, DT-220, DT-480 |

> O EF8 não é código: é o teste no SCPH-90006, que está no FR6. A área de sistema do CD do PS1 (o `LICENSEx.DAT`) é da
> Sony e não vai no projeto (gate `material`); o disco gravado em CD-R pede o console desbloqueado. Isso fica com o
> usuário.

### Prioridade B (o jogador espera)

| # | Engine | Etapa | O que falta | Prova de que falta | Tamanho | DT |
|---|---|---|---|---|---|---|
| EF9 | PS1 | 5 Diretor | **Fim de jogo de verdade:** tela com arte e fonte do jogo, "continuar" e "carregar o save". Hoje é "FIM DE JOGO" na fonte da BIOS e volta ao título | `main.c:5506-5514` | P–M | nova |
| EF10 | PS2 | 5 Diretor | **Game over pronto na engine** (o estado no fluxo, com continuar e carregar); hoje cada jogo faz o seu no Lua | `fluxo.h:15` sem o estado; `COMO_CRIAR_JOGOS_PS2.md:1612` | P–M | nova |
| EF11 | PS1 | 6 Lógica | **Tela de inventário** (ver, usar, examinar e combinar os itens); hoje há só as quantidades | `inventory.c`; nenhuma tela | M | nova |
| EF12 | PS1 | 1 Projeto | **PAL de verdade:** a escolha PAL/NTSC no build, a tela de 256 linhas centrada no PAL e o orçamento do quadro em linhas PAL | `SetVideoMode` não é chamado; `GameFlow.cs:198` conta em linhas NTSC | M | nova |
| EF13 | PS2 | 1 Projeto | **PAL de verdade:** a lógica anda 1/60 por quadro (em 50 Hz o jogo fica 17% mais lento) e a tela fica em 448 linhas | `Ps2Projeto.cs:145`; `doutor.c:448` | M | nova |
| EF14 | PS2 | 2 Modelos | **Mipmaps** (os níveis, o MIPTBP1/2 e o L/K): sem eles as texturas cintilam ao longe | todo `GS_SET_TEX1` com MXL=0 (`mundo.c:973,1089,2707`) | M | DT-320, DT-171 |
| EF15 | PS2 | 3 Mundo | **Ordenar os transparentes de trás para frente** (hoje vão depois dos opacos, mas na ordem em que aparecem) | `mundo.c:1398`; nenhuma ordenação | P–M | nova |
| EF16 | PS2 | 5 Diretor | **Vídeo (FMV) lido do disco aos pedaços:** hoje o arquivo inteiro vai para a RAM e um vídeo longo não cabe | `main.c:2212-2218` (malloc do arquivo todo) | M | DT-489 |
| EF17 | PS2 | 4 Som | **Música lida do disco aos pedaços** (só a voz faz isso hoje; o Vorbis e o MIDI ficam na RAM) | `voz.c:64` só para a voz; `musica_audio.c` pelo pacote | M | nova |
| EF18 | PS1 | 3 Mundo | **As células lidas sem parar o jogo** e a compressão no CD (hoje a célula para o jogo para ler) | `room_render.c:485` | G | DT-433, DT-461, DT-432 |
| EF19 | os dois | 3 Mundo | **Colisão com a malha de triângulos** (rampas, chão torto dentro das salas, objetos com forma) | PS1 `collision.c` só caixas e terreno; PS2 `octree.c` caixas, sem trimesh no ODE | G | DT-492 (PS2) |
| EF20 | PS2 | 6 Lógica | **Caminho para qualquer destino** (navmesh ou A*): hoje o campo de fluxo só leva até o jogador | `campo.c:105` | M | nova |
| EF21 | os dois | 3 Mundo | **Oclusão por portais ou PVS** dentro das salas grandes (hoje só o frustum e o corte pela neblina) | PS1 `room_render.c:249-270`; PS2 sem portal | G | DT-490 (PS2) |
| EF22 | PS1 | 7 Testar | **Mandar o jogo ao console pelo cabo** (Unirom/NOTPSXSerial pela porta serial), sem gravar um CD-R a cada teste. Pede o cabo e o console com o Unirom: decisão e compra do usuário | só CD-R e POPStarter (`docs/TESTE_NO_CONSOLE_PS1.md`) | M | DT-420, DT-419 |

### Prioridade C (gênero ou acabamento)

| # | Engine | Etapa | O que falta | Tamanho | DT |
|---|---|---|---|---|---|
| EF23 | PS1 | 4 Som | Música por notas na SPU (SEQ/VAB ou sequenciador próprio): gasta menos CD e deixa a música mudar com o jogo. O `Ps1VabSoundBank.cs` existe só no Laboratório | G | nova |
| EF24 | PS2 | 4 Som | As 48 vozes (hoje 24 de ADPCM; o núcleo 0 fica para o PCM) e o Doppler | M | DT-321, DT-482 |
| EF25 | PS1 | 2 Modelos | Animação por vértice (morph): rosto, pano, bandeira | G | nova |
| EF26 | PS1 | 6 Lógica | Multitap (4 controles) | M | nova |
| EF27 | PS1 | 6 Lógica | Pistola de luz (GunCon) e mouse | M | nova |
| EF28 | PS1 | 1 Projeto | Terceiro idioma e a fonte por idioma (hoje só PT e EN) | P–M | nova |
| EF29 | PS1 | 3 Mundo | Emissor de partículas configurável (hoje os tipos são fixos no `impact.c` e no `weather.c`) | M | DT-439 |
| EF30 | PS1 | 5 Diretor | A tela de carregamento com a arte e a fonte do jogo (hoje só o texto da BIOS) | P | nova |
| EF31 | PS1 | 2 Modelos | O conversor do Core gerar texturas de 16 bits (hoje só 4 e 8; 16 só na splash) | P | nova |
| EF32 | PS2 | 3 Mundo | Usar a neblina do próprio GS (FOGCOL e FGE) no lugar das 8 camadas por Z: pode baratear o quadro | P–M | nova |
| EF33 | PS2 | 3 Mundo | Sombra por volume ou shadow map (hoje a de bolha e a planar, que falha na tela de 16 bits) | G | DT-107 |
| EF34 | PS2 | 2 Modelos | Brilho falso (specular por segunda passada ou envmap de brilho) | M | nova |
| EF35 | PS2 | 1 Projeto | O orçamento do IOP inteiro (som, USB, cartão), além da rede | M | DT-162 |
| EF36 | PS2 | 1 Projeto | DVD-9 (duas camadas) e a imagem própria de CD (bin/cue) | M | nova |
| EF37 | PS2 | 6 Lógica | A rede de verdade (adaptador no console) | depende do usuário | DT-160, DT-222 |
| EF38 | PS2 | 7 Testar | O depurador no emulador (o PCSX2 2.8 não tem servidor GDB; o ps2gdb só no console e com licença que não permite vender) | M | DT-94 |

## A ordem sugerida

1. **Os do jogador, nos dois consoles juntos (o mesmo desenho):** EF1, EF2, EF3, EF9, EF10, EF11. São telas que todo jogo
   tem, cabem no PS1 sem mexer na base e no PS2 assim que for liberado.
2. **O que quebra no console:** EF4, EF5, e o EF8 com o usuário.
3. **O tamanho do jogo no PS2:** EF6 e EF7 juntos, depois EF16 e EF17 (tudo o que lê do disco aos pedaços).
4. **A qualidade da imagem:** EF14, EF15, EF12, EF13.
5. **O mundo:** EF18, EF19, EF20, EF21.
6. **A prioridade C**, conforme o jogo pedir.

## O que segura

- O PS2 está congelado (a pausa de 18/11): os itens do PS2 esperam a liberação.
- O EF8, o EF22 e o EF37 pedem o console, um cabo ou um adaptador do usuário.
- Cada item, antes de começar, passa pelo debate da regra 1 (vale a pena, já existe, quebra, dificuldade).

## A segunda rodada (21/11): a física, os sistemas de jogo, o som, as opções e o Studio

O usuário pediu, depois da primeira rodada: "Verifique mais coisas que poderiam ser adicionadas, e que está em falta
dentro de ambas as engines!" e perguntou pela física. Mais duas auditorias só de leitura, com outra lista (a física em
detalhe, os gráficos, a animação, os sistemas de jogo, o som, as opções, o Studio). Conferidos de novo no código: o
`play_time_sec` sempre 0 no PS1 (`main.c:2409` e `:3895`), a queda máxima de 80 u por quadro (`collision.h:36`), o
jogador do PS2 só pelo direcional (`mundo.c:5102-5106`) e o ODE só com as juntas de contato (`fisica.c:269`).

**Uma correção da auditoria:** o PS2 tem o teto para quem anda (o autoteste da escada para sob o teto de 1,2 m,
`jogador.c:204-254`); falta conferir só o teto no meio do pulo.

### Como está a física hoje

- **PS1:** um controlador de survival horror, em inteiros e passo fixo por VSync (determinístico: o replay e o DEMOTEST
  provam). Cilindro de 25 cm contra caixas alinhadas aos eixos, terreno em grade, degraus de 35 cm, gravidade de ~10,5
  m/s², água com empuxo e fôlego, separação entre inimigos, tiro instantâneo contra esferas por parte do corpo. Os
  pontos fracos: a queda máxima de ~4,7 m/s (a queda de 3 m chegaria a ~7,7 m/s e parece flutuar), o pulo sem teto, a
  sala sem piso volta ao `rest_y`, nenhuma inclinação máxima, o jogador atravessa os inimigos, o raio só no plano XZ.
- **PS2:** o jogador é um controlador próprio (caixa contra caixa, gravidade 9,8, pulo de 4 m/s, degrau desligado por
  padrão, nado com fôlego); os objetos usam o ODE 0.5 (até 32 corpos de esfera, caixa e cápsula, passo de 1/60 com 4
  subpassos, sono). Os pontos fracos: o jogador não usa o analógico (nem aceleração, nem inércia), o pulo repete
  segurando o X, nenhuma inclinação máxima, o jogador não toca os corpos do ODE, o Lua não sabe quando um corpo bate,
  nenhuma junta (sem ragdoll nem veículo), o terreno entra no ODE só por correção (DT-492) e o passo fixo de 1/60 anda
  mais devagar a 30 fps ou em PAL.

### A fila da segunda rodada

**A física**

| # | Engine | O que falta | Prioridade | Tamanho | DT |
|---|---|---|---|---|---|
| EF39 | PS1 | A queda: a velocidade máxima realista, o teto no pulo e o chão da sala sem piso (`collision.c:408-412`). Muda a sensação do jogo: com o aval | A | P | nova |
| EF40 | PS1 | O jogador separado dos inimigos (hoje atravessa; só os NPCs o empurram) | A | P | nova |
| EF41 | PS1 | O recuo (knockback) do jogador e do inimigo pelo golpe e pelo tiro, com colisão, e o hit stop de 2 a 4 quadros | B | M | nova |
| EF42 | PS1 | Projéteis com velocidade e gravidade (granada, flecha, ácido) e o raio 3D (hoje só no plano XZ) | B | M | nova |
| EF43 | PS1 | A rampa com a inclinação máxima e o escorregar | B | M | nova |
| EF44 | PS1 | Objetos que caem, quicam e se empurram (a lata, a caixa empurrável), em inteiros como o resto | B | M | nova |
| EF45 | os dois | A escada de mão e a beirada (pendurar e subir) | B | M–G | nova |
| EF46 | PS1 | A aceleração e a inércia como opção do projeto (o controle tanque segue o padrão) | C | P | nova |
| EF47 | PS2 | **O jogador pelo analógico**, com aceleração e inércia (hoje só o direcional) | A | P–M | nova |
| EF48 | PS2 | O controlador: o pulo pelo aperto novo (hoje repete segurando), a altura pelo tempo do botão, a inclinação máxima e o escorregar, o teto no meio do pulo (a conferir) | A | M | nova |
| EF49 | PS2 | `ps2.raio` no Lua, contra o terreno, as entidades e os corpos (hoje só a lanterna usa o raio) | B | M | nova |
| EF50 | PS2 | Projéteis com balística e o tiro por raio contra a hitbox | B | M | nova |
| EF51 | PS2 | A separação entre os personagens, o recuo das entidades e o hit stop fora dos lutadores | B | M | nova |
| EF52 | PS2 | O jogador empurrando os corpos do ODE, o aviso de batida ao Lua (som, poeira, dano), os corpos que boiam e o passo da física pelo tempo real (30 fps e PAL) | B | M–G | DT-492 (parte) |
| EF53 | PS2 | As juntas do ODE e o ragdoll simples (6 a 10 corpos) ou a queda do tronco por física | C | G | nova |
| EF54 | PS2 | O veículo (raio por roda e mola, ou o hinge2 do ODE) | C | G | nova |
| EF55 | PS2 | Capa, cabelo e corda por cadeia de molas (Verlet) | C | M | nova |
| EF56 | PS2 | Objetos que quebram em pedaços | C | M | nova |

**Os sistemas de jogo, o som, as opções e o Studio**

| # | Engine | O que falta | Prioridade | Tamanho | DT |
|---|---|---|---|---|---|
| EF57 | PS1 | **O tempo de jogo do save grava sempre 0** (`main.c:2409` e `:3895`): é defeito, não função nova | A | P | nova |
| EF58 | os dois | O autosave e os pontos de salvar (ao entrar na sala ou no checkpoint) | B | M | nova |
| EF59 | os dois | O diálogo com escolhas (a VM do PS1 e o `dialogo.c` do PS2 só avançam) e o retrato na caixa | B | M | nova |
| EF60 | os dois | Os eventos no clipe de animação (som, partícula, o golpe que acerta) e, no PS2, os passos por material (o PS1 tem 9) | B | M | nova |
| EF61 | PS1 | A munição no HUD (contada e nunca desenhada) | B | P | nova |
| EF62 | os dois | O reset suave pelo controle (L1+L2+R1+R2+START+SELECT) que volta ao título | B | P | nova |
| EF63 | PS1 | Centralizar a tela e o tamanho da legenda nas opções (o PS2 já tem) | B | P | nova |
| EF64 | PS1 | Abaixar a música nas falas fora das cenas | B | P | nova |
| EF65 | PS1 | A migração do save de uma versão para a outra (os blocos exigem a versão 1) | B | P–M | nova |
| EF66 | os dois | Os objetivos no caderno e a dificuldade além do dano (vida do inimigo, munição, IA) | C | M | nova |
| EF67 | PS1 | Decalques de bala e de sangue na parede e no chão (o PS2 tem) | C | M | nova |
| EF68 | PS1 | Um gerador aleatório central com semente (hoje um por módulo) | C | P | nova |
| EF69 | os dois | A textura que rola e o flipbook nas superfícies da sala (cachoeira, tela de TV) | C | M | nova |
| EF70 | os dois | As transições (wipe, íris, cortina, dissolver) | C | P | nova |
| EF71 | os dois | A barra e as fases do chefe prontas | C | M | nova |
| EF72 | PS2 | A projeção do mundo para a tela no Lua (números de dano, marcadores, minimapa que gira) | C | P | nova |
| EF73 | PS2 | O ciclo do dia (a luz, a neblina e o céu pelo relógio) e o AA1 do GS nas bordas (medir o custo) | C | M | nova |
| EF74 | Studio | O desfazer nas abas de dados do PS1, o relatório do disco por asset nos dois (o que vai no CD e no `PACOTE.BIN`), o prefab ligado | C | M | DT-415 (parte) |
| EF75 | os dois | O resto do acabamento: lens flare, distorção do calor, loja, trapaças, kerning, Pro Logic II, IK das mãos, números de dano no PS1 | C | conforme o jogo | nova |

### O que o bloco HE (o porte do HL2) já cobre

O prompt da sessão do porte (21/11) leva à engine do PS2 itens desta fila. Para não fazer duas vezes, ficam com o HE:

| Desta fila | No bloco HE/HL | Observação |
|---|---|---|
| EF7 (texturas por sala) | HE3 | Igual |
| EF15 (transparentes em ordem) | HE4 | Igual |
| EF16 (vídeo do disco aos pedaços) | HE7 | Igual |
| EF19, a parte do PS2 (colisão com forma) | HE9 | Convexos por planos, não trimesh: o trimesh do ODE segue na DT-492 |
| EF21, a parte do PS2 (portais) | HL5, HL9 | Pelos `areaportal` do BSP |
| EF6 (carregar por partes) | HL9 | Só em parte: o HL9 carrega por áreas, o `PACOTE.BIN` inteiro segue no EF6 |
| O céu do PS2 (achado nesta rodada) | HE8 | Igual |
