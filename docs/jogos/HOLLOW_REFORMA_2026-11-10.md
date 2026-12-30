# Reforma do Hollow Creek e regras para todos os jogos (10/11/2026)

Os pedidos do usuário de 10/11 (as fotos do jogo rodando), em /loop até tudo pronto. Cada item: o que ele viu, a causa
achada, a correção e a regra que vale daqui para a frente em todos os jogos (para o mesmo erro não voltar). A fila do
PS2 (o megaprompt) fica parada enquanto isto anda: os dois usam os emuladores e estragariam as medidas de FPS.

Estado: ✅ feito e provado, ◐ feito sem a prova toda, ⏳ a fazer.

## 1. O FPS com a lanterna (20 fps, às vezes 15)

- **A medida (gate `sala`, Quintal):** o quadro sem a lanterna custa 519 linhas; com ela, 585 (FLASHSHADOWTEST, teto 572).
  O orçamento de 30 fps é 526 linhas (regra 16): passou, o quadro leva 3 vblanks, 20 fps.
- **A correção:** ⏳ achar as linhas da lanterna (os contadores FLASH_ETAPA) e cortar pelo menos 60 sem tirar o efeito.
- **O gate do Hollow de 10/11 (depois do terreno, do som e dos acessórios até 9 m):** o pior quadro de jogo foi o começo
  na Estrada com a lanterna: 744 a 794 linhas de CPU (o orçamento é 526): a sala 440 linhas para 232 triângulos desenhados
  (~4.000 ciclos por triângulo: o custo não é o desenho, é o trabalho por vértice e por pedaço, a lanterna e a neblina),
  a Claire 132, o Arthur 104 e o resto (a chuva, a barra) 54. O ROBOTEST reprovou em 5 pontos (sala 4 a 511 linhas,
  sala 10 de 501 a 509; os personagens de 180 a 238 linhas) e o FLASHSHADOWTEST por 1 linha (527 de 526).
- **A medida por eliminação (10/11, a Estrada, o gate `sala` consertado; o pior ponto com a lanterna ~466 linhas, sem ela
  ~300):** sem a divisão dos triângulos grandes 461 (com o desvio, mas sem dividir, 548); a metade do orçamento da divisão
  475; sem o corte da neblina 466; sem a conta exata da intensidade 455; **sem o bloco da luz por canto no laço rápido
  343**; a lanterna acesa sem luz nos modelos 345. O custo é o bloco da luz por canto: ~290 triângulos entram nele por
  quadro e só ~84 acendem; ~790 vértices passam pela conta (o `flash_vertex`, ~135 ciclos cada) e o resto é a volta por
  triângulo. O cronômetro (o contador 2, só no build da medida: `ROBOCICLOS`) confirmou a divisão em ~1/3 do custo.
- **O que não deu certo:** a luz de todos os vértices do pedaço numa passada antes (630 linhas: calcula vértices de
  triângulos de costas e fora da tela que o jeito de hoje pula); o estado da lanterna no scratchpad (468: sem ganho visível;
  fica, não piora, e prepara o próximo passo).
- **Feito (sem commit, 10/11 à tarde):** o teste do cone por triângulo (`flash_tri_cone`) antes da luz por canto (290 → 208
  triângulos e 790 → 544 vértices no ponto mais pesado da Estrada) e o estado da lanterna no scratchpad
  (`RoomRender_ScratchInit` na partida). O gate do Hollow: o FLASHSHADOWTEST passou (526 linhas), o pior quadro de jogo
  caiu de 744 para 696, o ROBOTEST de 5 para 2 pontos lentos (sala 4 a 501 e sala 10 a 508; os personagens de 185 a 227).
- **Feito (sem commit, 10/11 à noite), medido no gate de sala da Sala de estar (sala 4):**
  - **A causa nas salas de dentro:** o TMD vinha com 3 vértices por triângulo (3.342 vértices em 1.114 triângulos) e a luz
    de cada vértice era feita 3 vezes. O `TmdWriter` do Core agora solda os vértices de mesma posição em unidades (todos os
    jogos; teste `TmdSoldaTests`): a Sala de estar ficou com 720. Lanterna: 1.172 → 980 linhas.
  - **A luz por canto sem chamada no laço:** a luz dos vértices de cada pedaço num laço curto antes do desenho dele
    (`flash_prepass`, pela faixa de vértices que o pedaço traz, `s_chunk_vfim`), e o laço só lê a tabela; a cor da lanterna
    por tabela no scratchpad (`flash_mix_tabelas`, sem as 9 multiplicações); o teste do cone só para a divisão. A medida
    por eliminação (`RR_SEM_CRONO`, sem o peso do cronômetro): sem lanterna 358, laço dos vértices +167, bloco do laço +214,
    divisão +18; com tudo, o cenário do pior ponto 739 → 684. O pior ponto da sala com a lanterna fica em ~860 (o cenário sem
    lanterna já custa ~360 e os personagens 160 a 260).
  - **Os personagens:** o conjunto de vértices a 128 (a profundidade em 2 bytes) cobre o tronco do Arthur (98).
  - **O gate de sala** recompila tudo quando as opções de medida mudam (`PS1_SALA_CFLAGS`), e o `ROBOPERS` mostra o custo do
    jogador, do NPC e da barra em cada ponto.
- **O que não deu certo (desfeito):** o laço antes do desenho pelos triângulos de frente (684 → 718); o `-Os` no laço rápido
  (sem ganho); a grade de colisão da engine (F6) no Hollow (derrubou o STACKTEST: 8,8 KB a menos de pilha, sem ganho na
  sala); a busca do lugar bom espalhada, as pegadas guardadas e a linha livre sem divisões no NPC (o `Npc_Update` mede
  0 a 5 linhas por dentro); a leitura do controle pela BIOS (sem efeito).
- **O gate do Hollow (10/11 à noite):** STACKTEST OK (26 KB livres). ROBOTEST reprova por 1 ponto: a sala 4 no 1o ponto
  (x=-3072, z=-1894) dá de 501 a 510 linhas para o limite de 500 do próprio jogo (`certificacao.json`, a folga do P4; o
  quadro de 30 fps é 526). A medida oscila ~9 linhas com a posição do código. **Em aberto:** entre o fim do jogador e o fim
  do `Npc_Update` aparecem de 52 a 95 linhas que nenhuma função medida explica (o `Npc_Update` mede 0 a 5); não é a
  leitura do controle; falta achar se é uma interrupção.
- **Onde parei (antes):** o cronômetro dos personagens (`ROBOCICLOS` pose/prep/tri; os tiques do `Character_PoseMatrix` e do
  `RoomRender_DrawTrisTex`) dá zero no robô porque ele desenha os personagens numa passada à parte e o
  `RoomRender_SetFlashlight` zera as somas: ler o cronômetro na passada dos personagens (`robo_room_lines` e a dos
  personagens no `main.c`). O personagem custa ~1.200 ciclos por triângulo (o cenário ~400): a suspeita é o preparo por
  peça (13 peças: a pose, a matriz, o `memset` do `DrawCtx`, a luz local e os pontos), não o laço do triângulo.
- **O próximo corte (antigo):** tirar os triângulos que não acendem antes do bloco (um teste do cone por triângulo, barato, no lugar
  da caixa só em X e Z), e medir; depois os personagens (236 linhas para 2 personagens no começo da Estrada).
- **Os próximos passos (antigos):** (1) o gate `sala` não chega ao robô no Hollow (o build da sala roda os autotestes e cai no jogo):
  consertar para medir sala por sala; (2) os contadores das etapas da lanterna e do desenho em todo build de teste; (3)
  cortar onde os números mandarem (a ordem provável: a lanterna por vértice no cenário, os personagens pelo mesmo caminho,
  a chuva e a barra).
- **Regra:** ⏳ toda sala de todo jogo de PS1 passa pelo gate `sala` com a lanterna acesa no pior ponto, e o build de teste
  avisa quando o quadro passa de 526 linhas.

## 2. O chão: as pernas afundam, a poça vira um bloco branco, as paredes do limite saem da terra

- **A causa:** o chão desenhado tem morros (até 50 cm), e o jogo tirava a altura dos pés de caixas planas de 6 m na altura
  média. A poça ficava sempre em y = 0, enterrada; as paredes do limite iam do zero a 2,8 m, com o morro passando por dentro.
- **A correção:** ◐ a sala do PS1 tem terreno (`RoomDefinition.terrain_*`, `WorldTerrainDef` no Core): a mesma grade e o
  mesmo corte da malha; o `Collision_GroundY` tira a altura do triângulo certo (TERRAINTEST). O `gerar_mundo.py` do Hollow grava
  o terreno das 6 salas abertas, tira as caixas "só chão" e faz as paredes do limite seguirem o morro (a base 40 cm abaixo,
  o topo 2,8 m acima). A poça fica na altura do chão de verdade e brilha menos no facho (era um bloco branco).
- **Regra:** ✅ a regra 19 do CLAUDE.md (12/11): a sala de céu aberto tem o terreno com pelo menos 1,5 m de desnível e encosta até 24 graus, recusada no Core (`WorldTerrainDef.ValidarRelevo`); o alinhador (item 4) reprova o objeto enterrado ou flutuando.
- **A conferir (11/11):** na foto do quadro 240 do gate (a Estrada, a Claire de costas com a lanterna) o chão aceso pelo facho aparece como um retângulo claro de borda dura, dos dois lados dela (provavelmente a poça). Não é da subdivisão nova da lanterna (a prova A/B dá a mesma foto, pixel a pixel). Fica para o usuário ver no jogo antes de mexer.

## 3. A câmera do Arthur some da mão

- **A causa:** os acessórios presos no osso não eram desenhados a mais de 4 m da câmera, e a câmera que segue fica 3 m atrás e
  3 m acima: o Arthur ao lado da Claire já passava dos 4 m.
- **A correção:** ◐ o limite em 9 m (a neblina) no Hollow e no MeuJogoPS1 (`CHAR_LOD_LONGE`).
- **Regra:** ⏳ o limite do nível de detalhe nunca abaixo do fim da neblina da sala.

## 4. O corvo dentro da placa; um alinhador para todos os jogos

- **A causa:** o pé do corvo estava fixo em 1,80 m; o relevo subiu a placa para 1,91 m.
- **A correção:** ◐ o `gerar_mundo.py` pousa cada sprite no topo do objeto embaixo dele (ou no terreno).
- **Pedido:** ⏳ um alinhador geral (`ps1cli alinhar <projeto>`): em todos os jogos de PS1, cada objeto, item, inimigo, NPC e
  sprite conferido contra o chão (o terreno e as caixas de piso) e o apoio dele; o que flutua ou está enterrado é assentado
  (com `--aplicar`) ou listado; o que é de propósito (pendurado, voando) fica marcado na cena. Vira conferência do gate.

## 5. O pedaço do carro nítido no escuro (a lanterna "só ilumina uma parte")

- **A causa:** a lanterna tira a neblina do triângulo pelo canto mais iluminado: um canto no facho e o triângulo inteiro
  saía nítido, longe, no meio do resto apagado.
- **A correção:** ◐ pela média dos 3 cantos (`room_render.c` do Hollow).

## 6. As caixas no lugar dos modelos

- **A medida:** ~520 objetos de 16 triângulos ou menos nas 17 salas. As paredes, o teto, o rodapé e o batente são caixas
  de propósito; os objetos (a árvore morta, o moinho, a escotilha, o espantalho, o trator, a banheira, a caldeira, a
  cadeira, a estante...) não.
- **A correção:** ⏳ primeiro os da biblioteca que já servem (as árvores secas, as cercas, a lenha); depois os modelos novos
  pelo caminho das regras 6, 7, 13, 14 e 15 (a imagem pelo ChatGPT com o usuário, o TRELLIS.2, o modelo peça por peça).
- **Regra:** ⏳ o alinhador e o gate avisam do objeto de cena que ainda é caixa.

## 7. Os pontos claros nos personagens

- ⏳ Achar a causa (as frestas entre as peças rígidas mostrando o chão iluminado atrás) e fechar.

## 8. O som

- **Pedido:** o barulho contínuo estranho; sem ambientação; a chuva de verdade; os passos na lama e na água; refazer todos os
  sons de forma humana e real; o cansaço da personagem ao correr com a voz do gênero do modelo (feminina na Claire).
- **A causa do barulho contínuo (medida em 10/11):** a música "MILHO" das 6 salas abertas é um "drone de vento" feito pela
  IA (`gerar_musicas.py`: "eerie windy dark ambient drone, rustling..."): 80 s em loop, a energia quase toda nos agudos
  (centro em 4.452 Hz; o tema fica em 1.014 Hz) e 8 dB mais alta que a chuva. Por baixo, a "chuva" `a_chuva.wav` é um trecho
  de 8 s também feito pela IA, em loop. Os dois juntos são o chiado que não para.
- **A correção:** ⏳ lá fora, a música sai do loop contínuo (o silêncio com a chuva, o vento e os sustos, como nos jogos de
  terror da época; a música entra em momentos); a chuva, o trovão, os passos (lama, água, madeira, terra) e a respiração de
  cansaço vêm de gravações reais com licença livre (CC0), que precisam do aval do usuário para baixar; a respiração pela voz
  do gênero do modelo (`CharacterProfile`).
- **Regra:** ⏳ nenhum som em loop contínuo sem a conferência do espectro (o chiado de IA) e do volume (o F8 da fila).

## 9. A corrida e o mundo grande

- **Pedido:** a Claire corre por mais tempo; neblina nos lugares abertos de todos os jogos de PS1; o mapa grande carregando
  à frente e esvaziando o que fica para trás, sem travar, com 28 a 30 fps; tudo como regra da produção.
- ⏳ O fôlego da corrida (o `folego`); a regra da neblina e do carregamento (a engine já tem o mundo sem carregamento, o
  item 59: conferir no Hollow e escrever a regra).

## 10. Os capítulos do megaprompt de 10/11 (1 a 6)

Cada um vai para a fila do megaprompt depois de conferido contra o que existe; só entra o que falta (o que já existe fica
anotado e não é refeito). Os repetidos foram ignorados (o capítulo 6 veio duas vezes).
- **Cap. 1, o pipeline Blender para a engine:** já existem o TIM com a paleta, o LOD por QEM, o TMD, o TM2, a limpeza da malha
  (F19) e a recarga ao vivo. A falta: a paleta perceptual (Oklab, item 6 do PSoXide abaixo) e o vigia da pasta `assets/raw`.
- **Cap. 2, a telemetria e a caixa-preta:** já existem a tela de pânico com os registradores (F30), o menu de depuração e o
  FPS na tela. A falta: o vigia de travamento (15 s sem sinal), o relatório no cartão e o QR na tela (itens 1 e 2 do PSoXide).
- **Cap. 3, o som (prioridades, sem estalo, 3D, reverb por zona):** já existem as prioridades e os grupos de vozes, o som 3D
  e o reverb por sala. A falta: conferir o roubo de voz pelo volume e o tempo, a rampa curta antes do Key Off e a troca do
  reverb pelo retorno zerado no portal.
- **Cap. 4, a física e as câmeras:** já existem o tiro por raio, a câmera em trilho, a câmera que não atravessa a parede e o
  degrau. A falta: o teste do tiro a 15 fps contra a parede de 10 cm e o subir na mureta (0,5 a 1,2 m).
- **Cap. 5, a máquina de eventos:** já existem o `eventos.ps1s` e o `script_vm`, com flags, itens, diálogos e o grafo de nós no
  Studio. A falta: conferir o teto de instruções por quadro e os gatilhos de entrar, ficar e sair.
- **Cap. 6, as fontes com acento e os modelos de gênero:** já existem as fontes com acento, o diálogo com as tags (F42) e a
  troca de idioma. A falta: a largura de cada letra (a fonte proporcional) e os 3 modelos de jogo prontos.

## 11. O PSoXide (o SDK em Rust, GPL; só as ideias, reescritas)

A leitura de 10/11 achou 16 ideias úteis que a engine não tem; em ordem de valor: o vigia de travamento com o painel, o
resultado por QR na tela, a pilha no scratchpad para os trechos quentes, a ordem das funções pela cache de instruções, o
ADPCM melhor com a taxa por som, a paleta perceptual, a animação com a taxa de chave por osso, a música sequenciada na SPU
(que não para quando o CD lê, a DT-433), a fila de leituras do CD, o save sem congelar, os pacotes de GPU prontos, a paisagem
distante assada, os destrutíveis, o simulador de rota de leitura, os overlays de código e as medidas do console. ⏳ Uma por
vez, depois da reforma do Hollow; a GPL impede copiar o código, então cada uma é escrita do zero.

## 13. Os vídeos e os artigos (o Yume Nikki PS, o Crash Bandicoot, o Silent Hill), só a parte técnica

Fontes (10/11): o vídeo "I made a real PS1 game in 1.5 months" (o Yume Nikki PS), o "War Stories" da Ars Technica sobre o
Crash Bandicoot, e as matérias da Polygon e da Game Developer sobre o Silent Hill e o Crash. Resumo das técnicas e o que a
engine faz com cada uma (só a do PS1):

| # | A técnica | A engine hoje | O que entra |
|---|---|---|---|
| V1 | O polígono pequeno na tela sem textura: o Crash media ~1,2 pixel por polígono do personagem e desenhava sombreado sem textura, o dobro da velocidade | A sala tira a textura além de 4 m (o TEXFARTEST); o personagem não | ⏳ O triângulo com área pequena na tela (sala e personagem) sai liso na cor média da textura; medido no gate `sala` |
| V2 | A visibilidade e a ordem pré-calculadas por posição da câmera (no trilho), sem custo de recorte e ordenação no jogo | O recorte por pedaço, a neblina, a oclusão por raios e as zonas de câmera | ⏳ Nas câmeras fixas e zonas: a lista dos pedaços visíveis de cada zona, feita no Studio; o jogo pula o teste dos outros |
| V3 | A memória virtual do nível: páginas de 64 KB, no máximo 16 na RAM, a ordem calculada pela rota (um pedaço pode ir em mais de uma página); o CD lendo o tempo todo | O mundo sem carregamento (item 59: as salas vizinhas lidas antes, as células) | ⏳ O empacotador de páginas pela rota (o PSoXide tem o simulador de rota, a ideia 14) |
| V4 | A animação por vértice comprimida pelo alcance de cada componente (os bits de cada um medidos na animação; ~50:1) | 11 peças rígidas, uma pose por peça a cada quadro | ⏳ Os bits de cada canal pela variação medida, e a taxa de chave por osso (a ideia 7 do PSoXide) |
| V5 | A música em loop dentro da RAM de som (mono, comprimida): o loop perfeito, sem o CD voltar e sem parar quando o CD lê | A música é CD-DA ou XA (para nas leituras: a DT-433) | ⏳ A faixa curta em loop na SPU, a escolha por faixa |
| V6 | O cenário de blocos num formato compacto (cada face: um ponto, a direção e a cor; 10 bytes no lugar de 36) com a luz assada pela direção da face | O TMD genérico | ⏳ Para as caixas alinhadas (paredes, rodapés, batentes: centenas no Hollow) |
| V7 | A transição pixelizada (o quadro copiado para a VRAM e reduzido várias vezes) e a íris (triângulos por cima, sem stencil) | O fade, o rastro e a distorção (`screen_fx`) | ⏳ As duas transições |
| V8 | O brilho por quadriláteros semitransparentes; o mundo que se repete escondido pela neblina | Partes já existem | Anotado |
| V9 | A neblina do Silent Hill: o limite do desenho escondido e o que não foi feito (os telhados) fica dentro dela | A neblina por sala | Vira regra (o item 9) |

## 14. O megaprompt dos 8 capítulos e o dossiê dos estúdios (10/11, à noite)

Conferido contra o runtime do PS1 (projects/MeuJogoPS1). O que já existe não é refeito; os nomes de pessoas e as histórias
dos estúdios ficam fora (só a técnica). Os repetidos com o item 13 (o LOD sem textura, a animação comprimida, as páginas do
CD) não entram de novo.

| # | A técnica | A engine hoje | O que entra |
|---|---|---|---|
| M1 | O scratchpad (1 KB, 0x1F800000) como o coração do desenho: o contexto, o ponteiro do pacote e os vértices transformados; a pilha nele nos trechos quentes | Só o FMV usa; `ps1_opt.h` tem as macros sem uso (o PSoXide também apontou) | ⏳ Medir antes: o contexto do `room_render` e a pilha do laço quente no scratchpad, com o número de linhas antes e depois |
| M2 | A sub-OT por personagem (256 entradas) ligada num balde da OT do mundo: o rosto e a roupa sem briga de ordem | Não existe (a OT única de 4096) | ⏳ Junto com os pontos claros dos personagens (o item 7): pode ser a mesma causa |
| M3 | A transformação pelo conjunto de vértices únicos (o mesmo pixel nas bordas comuns, metade das chamadas à GTE) | A sala marca o vértice já feito (`s_flash_mark`); conferir o personagem | ⏳ Conferir no personagem (as frestas do item 7) |
| M4 | A GTE intercalada com a CPU (ler UV e cor enquanto o RTPT calcula) | O `room_render` usa a GTE direto (lwc2/swc2) | ⏳ Conferir o laço do personagem |
| M5 | A interpolação de poses pela GTE (GPF0/GPL0) | Não usa | ⏳ Junto com a V4 (a animação comprimida) |
| M6 | A camuflagem e a refração: o UV de tela apontando para o quadro já desenhado, com um deslocamento | O reflexo e o rastro usam o quadro anterior | ⏳ O efeito de refração (o vidro, a água, o calor) |
| M7 | O LZ4 em paralelo com a leitura do CD | O PS2 tem; o runtime do PS1 não | ⏳ Os pacotes da sala em LZ4 lidos e abertos juntos |
| M8 | O pacote por LBA sem o ISO9660 | O `CDINDEX.BIN` (DT-418) | Feito |
| M9 | O dithering ligado, a subdivisão perto da câmera, a luz pontual e a sombra plana, o mapa de ambiente, a paleta por instância | Já existem | Feito |

## 15. A IA do bloco 5 (patrulha, suspeita, cerco, esquiva, moral) e o compêndio (10/11, à noite)

- **A IA:** ⏳ conferir antes o que a `ai_vm` e o `game_combat` já têm (a IA que ouve, a cobertura, a perseguição entre salas,
  a patrulha do PS2) e só então os números novos: as funções a partir de 20 e as ações a partir de 16, os campos novos no fim
  de `AiSense`, `AiIntent` e `Enemy` (os scripts .ps1ia de hoje não mudam), os pontos de patrulha da sala, a suspeita de 0 a
  100, o lugar no cerco (frente, esquerda, direita, retaguarda: o leque de ±45°), a esquiva da mira e a moral. Prova: o
  cerco com 3 inimigos (nenhum em fila), a esquiva, os scripts antigos iguais e o custo de 8 inimigos medido.
- **O compêndio:** quase tudo já existe ou repete os itens 13 e 14. Erros do texto que não entram: o scratchpad tem 1 KB (não
  4 KB) e a cache de instruções tem 4 KB (não 1 KB) — o texto troca os dois; a GTE não projeta um vértice em 1 a 2 ciclos
  (RTPS: 15, RTPT: 23); a GPU do PS1 não tem sub-pixel.

## 8b. O som: o que já foi feito (10/11)

- ✅ 10 pacotes CC0 do OpenGameArt em `biblioteca/sons_cc0/` (cada um com o FONTE.txt).
- ✅ `ferramentas/sons_reais.py`: a chuva de fora (2 gravações de chuva e o vento, laço de 30 s emendado), a chuva no telhado
  dentro (cortada acima de 900 Hz), o celeiro (telhado de zinco e vento), o porão (a água e o zumbido de 60 Hz), os passos de
  lama, madeira e água, o trovão e o cansaço feminino e masculino (a respiração 3 semitons acima ou 2 abaixo).
- ✅ Lá fora sem música contínua (o "MILHO" saiu das 6 salas abertas e do celeiro: só a chuva real a 100%); dentro, a música
  mais baixa por cima da chuva no telhado; a chuva sintética da engine (a vaga CHUVA) desligada no Hollow.
- ⏳ A vaga CANSA (o cansaço da corrida) no Core e no runtime, pela voz do gênero do jogador; o build e o gate do Hollow.

## 12. Os modelos do pizzadoggy.com

- **Decisão do usuário (10/11):** só os de licença pública, para vender o jogo. A licença do Pizza Doggy proíbe redistribuir,
  pôr em projetos abertos e usar com IA: não é pública. Nada foi baixado de lá; os modelos vêm de fontes CC0.

- **Pedido:** baixar os modelos de licença livre para qualquer jogo e pôr no Hollow para a ambientação.
- ⏳ Conferir a licença de cada pacote, baixar só os livres, passar pela regra 10 (a filosofia do jogo) e pelo alinhador.
