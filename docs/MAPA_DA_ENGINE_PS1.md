# Mapa da engine de PS1 (por área)

O que cada parte do jogo de PS1 faz, onde ela aparece no Studio e qual autoteste prova que funciona. O jogo de referência é
`projects/MeuJogoPS1` (os outros projetos são cópias dele). O PS2 tem o mapa dele em `docs/ps2/MAPA_DA_ENGINE_PS2.md`;
as duas engines não se misturam.

Os autotestes escrevem `PS1ENGINE:<NOME> OK|FAIL|SKIP` no TTY do DuckStation e o gate `python tools/verify/verify.py emulator`
confere. **Qualquer linha com FAIL reprova o gate**, mesmo de um autoteste que o gate não exige pelo nome.

A auditoria (`python tools/verify/verify.py auditoria`) confere que todo módulo `src/*.c` está aqui, que todo autoteste do
jogo está aqui e é exigido pelo gate (ou está na lista abaixo, com o motivo), e que toda aba do Studio está na tabela das abas.

<!-- fora do gate: `CHARLOAD` e `ROOM` (só escrevem quando falham, e o FAIL reprova); `FONTLOAD` (o registro de cada fonte
carregada: quem prova a fonte na tela é o `FONTTEST`); `PERFTEST` (uma medida do tempo do desenho, sem OK: serve para comparar
antes e depois de mexer no laço de desenho); `XTEST` (texto de teste gravado no diário pelo `DIARIOTEST`, não vai para a saída nem é emitido pelo jogo) -->

Fora do gate pelo nome: `CHARLOAD` e `ROOM` só escrevem quando falham (e o FAIL reprova); `FONTLOAD` é o registro de cada fonte
carregada (o `FONTTEST` prova a fonte na tela); `PERFTEST` é uma medida do tempo do desenho, sem OK, para comparar antes e
depois de mexer no laço de desenho; `XTEST` é um texto de teste gravado no diário pelo `DIARIOTEST` para validar o registro de eventos de texto, não sendo emitido na saída do console.

## 1. O laço do jogo, a memória e o diagnóstico

| Módulo | O que faz | Studio | Autotestes |
|---|---|---|---|
| `main` | O laço do jogo (60 quadros; desde o P08, o `GameplayUpdate` em 8 passos `Quadro_*`), o roteiro dos autotestes e o painel de diagnóstico; os autotestes ficam em `engines/ps1/src/main_autotestes.c` e as tabelas fixas em `engines/ps1/src/main_data.c`, incluídos pelo `engines/ps1/src/main.c` (P08) | ▶ Jogar | `GPUTEST`, `RASTERTEST`, `INTERLACETEST`, `UNALIGNTEST`, `PERFTEST`, `LOADTEST` (a tela de carregamento), `OVERLAYTEST` (o painel de FPS, triângulos e tempos), `PERFBARTEST` (as barras de CPU e GPU no diagnóstico), `TRAVESSIAJOGO` (o voo pelo laço do jogo durante o teste de partida sem atravessar o cenário), `DEBUGMENUTEST` (o menu de depuração: invencibilidade e relato no diário) |
| `stack_guard` | A marca d'água da pilha | 📋 Registro e erros | `STACKTEST` |
| `scene_manager` | A troca de cena com o fade (as fases da curva); a troca de sala pelas portas e o começo do jogo pelo menu, com a tela de carregamento, o escurecer de verdade e o tempo em vblanks (22/10) | — | `PHASETEST`, `TRANSTEST` |
| `ps1_libgte` | A conta 3D pela GTE (implementação própria da API da libgte, com os nomes do manual; sem código da Sony) | — | (pelo desenho: `ROOMDRAW`, `CHARDRAW`) |
| `hotreload` | A atualização ao vivo pelo PCDrv (F6 no Studio) | ▶ Jogar | `HOTRELOADTEST` |
| `bancada_laudo` | A bancada de diagnóstico (P75, 13/11): o motor de laudo comum às duas engines (o mesmo arquivo do `engines/ps2/bancada/src/`): sintomas × componentes com peso, fonte e confiança, texto sem estouro e números com vírgula, sem float. Fora do jogo (não está no `SRCS`): entra na bancada do PS1 (P76) | — | `LAUDOTEST` (no PC, pelo `test_bancada_base` do `pytools`) |
| (`bancada/`) | A bancada de diagnóstico do PS1 (P76, 13/11): um programa à parte (`projects/MeuJogoPS1/bancada`, `make iso` → `output/bancada.cue` com o `BANCADA.EXE` e o `PADRAO.BIN`): `bancada_ps1.c` (a tela com a fonte do SDK e os acentos desenhados, o menu, a fila, a placa, a série, o resultado), `sondas_ps1.c` (identificação, controle e vibração, cartão, RAM, scratchpad, VRAM, leitor com o disco de teste, VSync, vídeo guiado), `relatorio_ps1.c` (o relatório no cartão). Usa o `bancada_laudo`, o `bancada_base_dados` e o `vibra.c` | — | `BANCADA LAUDOTEST`, `CRCTEST`, `MARCHTEST` e as sondas (o gate `bancada`) |
| `bancada_base_dados` | A base da bancada só com as famílias do PS1/PSone, GERADA por `tools/bancada/gerar_base.py` de `dados/bancada/componentes.json` (até 24 KB) | — | `LAUDOTEST` |
| `tape` | A fita: gravar e repetir uma partida; o modo demonstração (item 58: o `DEMO.BIN` tocado com a tela de início parada) | ▶ Jogar (⏺, 🔁 e 🎞), 🏁 Estrutura do jogo | `INPUTPLAY`, `REPLAYTEST`, `DEMOTEST` (gate `fita`) |
| `screen_fx` | Os efeitos de tela (item 58, 23/10): o clarão do relâmpago (o `relampago` do script e o dos sustos), o rastro (a tela anterior por cima, meio transparente, com o bit 15 ligado no quadro), a distorção (faixas da tela numa onda), o escurecimento no corte de câmera, a granulação e a visão pelas frestas ao se esconder | 📜 Scripts | `RELAMPAGOTEST` (a força cai na conta e o clarão desenhado fora da tela soma ao fundo, lido da VRAM), `SCREENFXTEST` (a mistura do rastro e o deslocamento da distorção lidos da VRAM, e o custo da GPU de cada um na tela inteira), `CAMCUTTEST` (o escurecimento na troca de câmera), `GRAINTEST` (a granulação), `HIDETEST` (as frestas da visão ao se esconder e a proteção contra dano) |
| `sea` | O mar (bloco AQ, 17/11/2026): a grade de dois buffers da equação da onda (32 x 32), os pingos, o anel de quem mexe na água e as manchas lentas (chaves 8 x 8 com a curva suave) viram a textura de 32 x 32 em 4 bits refeita e enviada à VRAM a cada quadro (duas áreas em 800/808,400 e a paleta em 800,440); a água OPACA (decisão do usuário) na paleta azul escura (o padrão) ou ciano, a espuma pontilhada em ~25% pelo limiar do histograma (a borda no xadrez de Bayer), desligável; a textura presa no mundo (texel de 12,5 cm) deslizando com a correnteza; a grade de 20 x 20 placas de 1 m em volta da câmera, recortada pela área, com a cor da neblina da GTE; a foto da sala do gate tira do meio do mar | o `rooms.json` ("mar" da sala: área, nível, paleta, espuma e correnteza; `WorldSeaDef` no Core) | `SEATEST` (a espuma ~25% e mudando, o anel, a correnteza e o custo da CPU e da GPU) |
| `weather` | O clima (item 61a, 24/10): chuva (riscos somados com respingo no chão), neve e folhas num pool fixo de 96 partículas, numa caixa de 4 m que dá a volta, centrada 2 m à frente da câmera (a máscara de 12 bits), com o vento da sala; o comando `clima` do script; o raio (item 61b: o clarão, a linha quebrada com um galho, a cor da neblina da GTE piscando e o trovão depois de `(metros × 716) >> 12` quadros) e o laço da chuva (item 61c: a voz do som CHUVA enquanto chove); as poças (item 61e: o brilho somado, as ondas da chuva, o clarão e o raio espelhado, sem redesenhar o cenário) | o `rooms.json` ("clima" da sala); o `eventos.ps1s` (`clima chuva 80`) | `WEATHERTEST` (o vento, a caixa, o respingo e o custo da CPU e da GPU de cada tipo), `BOLTTEST` (o atraso do trovão, o raio e a neblina de volta), `PUDDLETEST` (as poças: o brilho, os anéis, o clarão, o raio espelhado e o custo) |
| `crash` | A tela de erro do console (C3, 27/10): intercepta o vetor de exceção da CPU (0x80000080), mantendo as interrupções e chamadas da BIOS; em caso de falha grave, troca a pilha por uma própria e desenha os registradores (EPC, CAUSE, BADVADDR, RA, SP) direto via GP0 com fonte 5x7 própria; a asserção `AFIRMA` (DB3, 21/11) mostra o arquivo, a linha e a condição e some no disco final | 📋 Registro e erros | `CRASH`, `CRASHSHOT` (gate `erro`) |
| `carro` | KC1 (21/11/2026, o kit de corrida): a física do carro em inteiros (um eixo na frente e um atrás; o pneu agarra pela deriva até a aderência vezes o peso do eixo; tração atrás, freio nos dois, arrasto e rolamento; o círculo do pneu de trás). Ainda fora da lista de arquivos dos jogos: entra com o kit (KC2 a KC7) | — (o KC6 põe a tela) | `CARROTEST` (gate `host`) |
| `pista` | KC2 + KC3 (21/11/2026, o kit de corrida): a pista como a linha do meio fechada com a largura em cada ponto; acha o carro no trecho mais perto (busca de custo fixo a partir do último), o lado, o muro sem caixa nenhuma, as voltas com o tempo e a melhor, a contramão e o atalho que não conta. Fora dos jogos até o kit | — | `PISTATEST` (gate `host`) |
| `rival` | KC4 (21/11/2026, o kit de corrida): o rival dirige o mesmo carro pela mesma pista, sem trapaça: mira um ponto adiante (mais longe quanto mais rápido), a velocidade de cada curva pelo limite do pneu (v² = aderência × g × raio) vezes a agressividade, alivia o acelerador na curva e quando o pneu escorrega. Fora dos jogos até o kit | — | `RIVALTEST` (gate `host`) |
| `camera_carro` | KC5 (21/11/2026, o kit de corrida): a câmera de perseguição (atrás e acima do carro, anda como uma mola, o olhar adiante anda com o dobro da mola). Fora dos jogos até o kit | — | `CAMCARROTEST` (gate `host`) |
| `captura` | A captura de um quadro da GPU (o "RenderDoc do PS1", H7, 27/10): com `-DPS1_CAPTURA_QUADRO=N`, percorre a ordering table pelo DMA2 e despeja cada pacote no TTY em hexadecimal na ordem do desenho, para o `tools/ps1debug/quadro.py` remontar no PC | 🐞 Depurador | `CAPTURAPS1` (o andar do jogador vindo da captura), (remontagem pelo `tools/ps1debug/quadro.py`) |
| `diario` | O diário de testes no cartão de memória (25/10): anota eventos (quadros lentos, saídas da sala, quedas, mortes, relatos e linhas do TTY com falhas) e mapa de calor por sala num arquivo de 1 bloco no cartão ("<código>DIARIO"), convertido em relatório pelo `tools/diario_cartao.py` | 📋 Registro e erros | `DIARIOTEST` (os eventos, o mapa de calor e a gravação/leitura no cartão), `XTEST` (fora do gate: texto de teste gravado no diário) |

## 2. Desenho, salas e atmosfera

| Módulo | O que faz | Studio | Autotestes |
|---|---|---|---|
| `room_render` | O desenho da sala (o TMD do CD na arena), o corte, o LOD, a subdivisão das texturas, as luzes pontuais e a lanterna; a oclusão de ambiente e o rebote de cor (item 52a: o bloco "AOC1" no fim do TMD, calculado no PC pelo `WorldBuilder`, multiplicado na luz pronta uma vez, na entrada da sala); a luz suavizada (item 60d: o bloco "SMN1" depois do da oclusão, a normal suave de cada canto pela média das faces vizinhas até o ângulo de corte, usada só na luz pronta); a luz assada (A1/A2, 26/10: o bloco "LUZ1" por último, a luz de cada canto calculada no PC pelo `Luz/LuzAssada.cs` com sombra das lâmpadas e do sol e rebatimento; a luz pronta usa a cor do PC e só soma as lâmpadas "ligáveis"); o reflexo de metal das entidades marcadas (item 60e: a 2ª passada somada com a textura `tex_refl`, a UV pela normal suave do canto vista da câmera); as câmeras com gatilho da sala (item 6, 23/10)| 🎮 Viewport 3D, 🗺 Grafo de Salas; o `rooms.json` ("oclusao": ligada por projeto; "suavizacao": {"ligada": true, "angulo": 55}; "luzAssada": {"ligada": true, "raios": 128, "rebatimentos": 2}; a lâmpada com "ligavel": true fica em tempo real); a sombra da lanterna (as caixas de colisão no caminho do facho tapam a luz, 23/10) | `ROOM`, `ROOMDRAW`, `CULLTEST`, `LODTEST`, `TEXDRAW`, `TEXSUBTEST`, `POINTTEST` (os postes), `FLASHTEST` (a lanterna), `AOTEST` (a oclusão: a conta, os vértices escurecidos e a imagem lida da VRAM), `PROBETEST` (A4: a grade de sondas da luz dos personagens lida entre os pontos), `VARIANTTEST` (B3: a mesma textura desenhada pela GPU com a paleta da linha 0 e da linha 1 e lida da VRAM: a variante é só o CBA da face), `LUZTEST` (A2: o bloco LUZ1 de um TMD feito à mão, a cor = base x byte do PC + só a lâmpada ligável; a sala com a luz assada muda a imagem sem custar linhas), `SMOOTHTEST` (item 60d: o bloco lido de um TMD feito à mão e a luz igual dos dois lados da aresta suavizada), `REFLEXOTEST` (item 60e: a UV do reflexo de metal pela normal vista e a 2ª passada somada, na página e na paleta da textura de reflexo), `SEMITRANSTEST` (DT-421: o triângulo misturado do TMD desenhado pelo caminho do jogo e lido da VRAM: o fundo aparece com a mistura e some sem ela), `SHAKETEST` (o tremor da câmera por trauma, item 52d: só a vista desenhada treme, a câmera da sala não muda), `CAMZONETEST`, `FLASHSHADOWTEST`, `PALCYCLETEST` (a paleta animada da sala, item 58: a faixa gira na VRAM no tempo certo), `TEXFARTEST` (a "textura até", item 58: longe, o cenário com textura sai liso na cor média e o desenho não fica mais caro), `SEAMLESSTEST` (item 59a: a sala do outro lado da porta sem tela de carregamento, desenhada pela abertura e recortada nela, e a passagem sem ler o CD), `SEAMLESS2TEST` (item 59b: o vizinho pela porta mais perto, lido em segundo plano, nenhum quadro do trabalho acima de 60 linhas), `SEAMLESS3TEST` (item 59c: o fundo da abertura no lugar da sala de lá quando o quadro está caro, ela está além da neblina ou ainda está sendo lida) |
| `world_rooms`, `world_rooms_data` (gerado) | O grafo das salas, as portas e os pontos de entrada | 🗺 Grafo de Salas (e a porta solta na parede, que recorta o vão: item 52c) | `ROOMTEST`, `PORTALTEST`, `STARTROOMTEST`, `PORTAPASSA` |
| `atmosphere` | A neblina da GTE, a cor de fundo e o FOV por sala; a cor livre da sala (`fog_color`, 23/10) | 🎮 Viewport 3D (a sala; "Cor livre da neblina") | `ATMOTEST`, `FOGCOLORTEST` (a cor livre), `FOGCULLTEST` (o corte pela neblina) |
| `fog_layer` | A camada de neblina em imagem animada; até 3 camadas por sala com a mesma textura, cada uma no seu vento (item 61d, `fogImage.camadas` no `rooms.json`) | 🎮 Viewport 3D (a neblina em imagem) | `FOGTEST`, `FOGROOMTEST`, `FOGLAYERSTEST` (o vento de cada camada e o custo das três) |
| `sprite3d`, `sprites_data` (gerado) | Os sprites 2D no mundo (estilo Doom); com `direcoes` 8 (ou 2) no atlas, a direção desenhada sai do ângulo entre a câmera e a frente do sprite (DT-340, 23/10) | 🎭 Sprites, 🎨 Ateliê de Ativos | `SPRITETEST`, `SPRDIRTEST` |
| `assets` | A leitura das texturas e dos sons do CD | 🎨 Ateliê de Ativos | `TEXLOAD`, `SFXLOAD`, `CDRETRYTEST` (as tentativas de releitura do CD após falhas até o limite) |
| `options` | As opções do jogador (brilho, resolução, volumes, mono, dificuldade) | 🎬 Game Director | `OPTIONSTEST`, `OPTSAVETEST`, `RESTEST` |

## 3. Personagens, combate e inimigos

| Módulo | O que faz | Studio | Autotestes |
|---|---|---|---|
| `character`, `characters_data` (gerado) | Os personagens animados: o jogador e os inimigos, lidos do CD; a mistura de animações por velocidade e direção (parado, andar, correr e os lados) e a inclinação nas curvas, em Q12 (item 52d; as mesmas contas do `AnimationBlend` e do `CharPoseCodec.Blend` do Studio); a sombra no chão do jogador e dos monstros (a mancha no modo de subtrair, 23/10) | 🎮 Viewport 3D (o perfil), 🎨 Ateliê, 🧍 Editor de personagem (as variações de cor por faixa: o pad do triângulo é a faixa e cada inimigo do modelo nasce com uma variação, item 53f; ou a escolhida no perfil do inimigo, o campo "cor (variação)", DT-232) | `CHARLOAD`, `CHARLOADTEST`, `CHARTEST`, `CHARDRAW`, `JUMPANIMTEST`, `BLENDTEST`, `PALETATEST` (a cor da faixa pela mesma conta do Studio), `INIMIGOCORTEST` (a variação escolhida para cada inimigo da sala, DT-232), `ROSTOTEST` (o rosto com textura: a TIM das expressões na VRAM e o U de cada célula, DT-233), `IKPESTEST` (o IK dos pés de 2 juntas, DT-190: a tabela das pernas que o Studio acha e grava no characters_data.c), `SHADOWBLOBTEST`, `PELETEST` (a pele com textura do personagem), `PELEVARTEST` (as variações de textura na pele dos personagens), `CAPTURAPS1` (o andar do jogador vindo da captura: poses, fps, laço e passos) |
| `collision` | A colisão com o cenário, o pulo e o passo; o jogador preso nos limites da sala (`Collision_KeepInRoom`, como os inimigos: o robô achou que ele saía pelo lado da câmera, sem parede); o robô de QA (item 52a, no `main.c`): anda por todas as salas com a mesma colisão e anota por ponto as linhas do quadro e as falhas (atravessou, dentro, saiu da sala; os spawns, as interações e as portas); num vão mais estreito que o círculo (os empurrões não acham lugar), quem anda fica onde estava (`Collision_Penetra`, DT-414, 23/10); KR3 (21/11): a caixa lida como círculo ou linha pelo `item_id` 0xC1 a 0xC3, só com o `PS1_COLISAO_FORMAS` (`FORMASTEST` no gate `host`) | 🎮 Viewport 3D (a colisão; 🤖 Robô: o mapa de calor do `cache/robo_qa.txt`) | `COLLISIONTEST`, `PHYSTEST`, `JUMPTEST`, `STEPTEST`, `WALKTEST`, `ROBOTEST` (o robô) |
| `game_combat` | A vida, o dano, as zonas de perigo, o veneno, os inimigos e os spawns; o inimigo fora da câmera, parado e longe dorme (pensa a cada 8 quadros, item 41d); o combate com armas de fogo e munição, golpes sincronizados e zonas de acerto no corpo | 🎮 Viewport 3D (o perfil do inimigo) | `LIFETEST`, `HAZARDTEST`, `POISONTEST`, `ENEMYTEST`, `ENEMYDRAW`, `SPAWNTEST`, `DORMETEST`, `IKINIMIGOTEST` (o IK dos pés num inimigo com pernas, DT-361: as pernas sobem no chão de 20 cm e o custo de 6 inimigos em linhas), `SYNCTEST` (a finalização sincronizada no inimigo atordoado), `WEAPONTEST` (o uso da arma com munição do inventário e descarte ao esgotar), `ZONETEST` (as zonas de dano por parte do corpo), `ZONACLIPTEST` (os clipes de reação por membro atingido), `FOGOTEST` (o inimigo pegando fogo com dano contínuo e grito), `AIMTEST` (o raio da mira da arma e o acerto de cabeça), `AISENSETEST` (a percepção do inimigo: cobertura, tiro e perseguição) |
| `camera_follow` | A câmera que segue o jogador (amortecimento, olhar adiante, o braço que encosta na parede) e o modo foto (a ação FOTO: o jogo congela e a câmera gira em volta do jogador), DT-191 | 🎮 Viewport 3D → sala: "seguir (m)"; 🎮 Controles: Modo foto | `CAMSEGUETEST` |
| `nav` | A navegação dos inimigos (a malha em grade); o caminho até o jogador e, num segundo campo, até um ponto qualquer (`Nav_DirectionTo`, item 7, 23/10) | 🎮 Viewport 3D (a navegação) | `NAVTEST`, `NAV3TEST`, `NAVFLOORTEST`, `NAVTOTEST` |
| `ai_vm`, `ai_data` (gerado) | A IA por script dos inimigos | 🧠 Comportamento (IA) | `AITEST`, `AIVMTEST`, `AISCRIPTTEST` |
| `interaction` | Pegar itens, abrir portas e falar; a regra da conversa (parado na mensagem e travado até soltar) | 🎮 Viewport 3D (as interações) | `ITEMTEST`, `TALKTEST` |
| `inventory` | O inventário (gravado no cartão) | 🎬 Game Director | `INVSAVETEST` |
| `health_hud`, `hud_data` (gerado) | A barra de vida em 4 estilos | 🎮 Controles (o HUD) | `HUDTEST`, `HUDSHOT` |
| `npc` | Os NPCs da sala (Bloco 3, 29/10): personagens neutros que ficam parados ou patrulham na caixa, viram a cabeça para o jogador e conversam ao interagir com voz por fonema; corpo sólido que empurra o jogador; seguidor que acompanha pela navegação e visibilidade por flags do roteiro | 🎮 Viewport 3D, 🧍 Editor de personagem | `NPCTEST` (patrulha, rotação da cabeça e diálogo), `NPCSOLIDOTEST` (o corpo sólido empurrando o jogador), `NPCSEGUETEST` (o seguidor acompanhando pela navegação), `NPCFLAGTEST` (as flags que mostram ou escondem o NPC) |
| `impact` | As partículas de impacto (G6, 27/10): sangue, faíscas no metal, poeira de passos, respingos e labaredas de fogo em corpos; brilho da mira no cano ao mirar em ponto vital; desenhadas via TILE na OT com projeção GTE relativa à câmera | 🎮 Viewport 3D, 🎬 Game Director | `IMPACTTEST` (o nascimento, a vida útil e o desenho das partículas na OT), `FOGOTEST` (as labaredas do fogo) |
| `ganchos_jogo` | Os ganchos do código do jogo (CP5, 04/12): a versão fraca de cada ponto da API (`GanchosDoJogo`), que não muda nada; o `codigo/*.c` do projeto entra no link pelo Makefile e o gancho que ele define vence. Chamados: `jogo_iniciar` (main), `jogo_quadro` (GameplayRender), `jogo_entrar_sala`/`jogo_sair_sala` (troca de sala), `jogo_pegar_item` e `jogo_interagir` (interaction), `jogo_bater`, `jogo_levar_golpe` e `jogo_morrer` (game_combat). `jogo_salvar`/`jogo_carregar` esperam a área do jogo no save. Prova: `GANCHOSTEST` (o `codigo/jogo.c` do MeuJogoPS1) | 🧩 Linguagens (a conferência do `codigo/`, CP7) | `GANCHOSTEST` |
| `caderno` | O caderno do jogador (G9, 27/10): visualizado com SELECT, exibe na página 1 o mapa 2D da sala com piso, caixas de colisão, portas e a seta do jogador, na 2 lista as salas visitadas e nas seguintes as notas lidas; salvo no cartão de memória (bloco CADR) | 🎬 Game Director | `CADERNOTEST` (as salas visitadas, notas lidas e recusa de notas inválidas), `MAPATEST` (o desenho do mapa da sala e a seta) |

## 4. Entrada, script e cenas

| Módulo | O que faz | Studio | Autotestes |
|---|---|---|---|
| `input_map`, `controls_data` (gerado) | Os botões e o analógico viram ações | 🎮 Controles | `INPUTTEST`, `REMAPTEST` (a troca de botões nas opções e restauração do padrão), `PADSOLTOTEST` (o pause automático com aviso na tela quando o controle desconecta) |
| `vibra` | A vibração do DualShock (C1, 27/10): comunicação direta com o controle pela porta serial SIO0 nos registradores de hardware (~250 kHz), substituindo o leitor da BIOS quando ligada nas opções; controla motores pequeno e grande por pulso e duração | 🎮 Controles, 🎬 Game Director | `VIBRATEST` (a inicialização, destravamento dos dois motores e leitura dos botões via SIO0) |
| `script_vm`, `scripts_data` (gerado) | A VM dos scripts de eventos (o `tremer N` pede o tremor da câmera, DT-192; o `expressao` troca o rosto do jogador, DT-312) | 📜 Scripts, 🧩 Nós | `VMTEST`, `TREMERTEST` (o `tremer 50` do script e a trilha de tremor da cena somam o trauma certo e a vista treme), `EXPRTEST` (o `expressao "sorriso"` no rosto do herói editado, na rodada do editor de personagem) |
| `room_state` | O que o script muda nas salas (22/10): as entidades escondidas (o desenho e a colisão delas somem), o giro de cada uma em volta do eixo de pé e as luzes pontuais apagadas (a luz pronta é refeita na hora); vale a partida, não vai no save | 📜 Scripts, 🧩 Nós (esconder, mostrar, girar, apagar_luz, acender_luz) | `SCRIPTOBJTEST` (o "Bau" da sala 1 some do desenho e libera a linha, gira 90 graus em 30 quadros, a luz 2 da sala 3 apaga e acende) |
| `cutscene`, `cutscene_data` (gerado) | As cenas de cinema (com a trilha 📳 Tremor, DT-192); a trilha 🔉 Música abaixa a música nas falas (DT-333, o volume do CD com rampa de ~0,25 s; volta no fim da cena) | 🎬 Game Director | `CUTSCENETEST`, `TREMERTEST`, `DUCKTEST`, `CUTTEXTTEST` (as legendas coloridas na cena ou a fonte da BIOS) |
| `game_flow_data`, `title_menu_data`, `credits_data` (gerados) | O fluxo do jogo: a abertura, o título, o menu e os créditos | 🎬 Game Director | `FLOWTEST`, `MENUTEST`, `SPLASHTEST`, `ENDINGTEST` (os finais alternativos do roteiro configurados no game_flow) |
| `font`, `font_data` (gerado) | As fontes e os títulos na tela | 🔤 Fontes e títulos | `FONTLOAD`, `FONTTEST` |
| `lang`, `lang_data` (gerado), `lang_vazio` | Os idiomas do jogo (E3, 27/10): tradução em tempo real (`Lang_Text`) por busca binária do hash FNV-1a de 32 bits dos textos em português; `lang_vazio.c` provê a tabela fraca padrão quando o projeto ainda não tem tradução | 🌐 Idioma (Localization) | `LANGTEST` (ordem dos hashes, busca binária das traduções e fallback para o português) |

## 5. Som, música, CD e vídeo

| Módulo | O que faz | Studio | Autotestes |
|---|---|---|---|
| `spu_audio` | A Sound RAM e os canais da SPU, o reverb | 🔊 Sons | `SPUTEST`, `SPUGROUPTEST`, `REVERBTEST`, `PMODTEST` (a modulação de uma voz por outra) |
| `sound_bank`, `sound_bank_data` (gerado), `sound_bank_default` | Os sons do jogo (o banco vazio quando o projeto não tem sons); as falas da Produção IA no banco (`FAL01`...) e o som atrás da parede: 1 raio por som contra a colisão da sala (até 4 por quadro), com 40% do volume (item 52b) | 🔊 Sons; 🔊 Sons → reverb `Auto` (o reverb pelo volume da sala no build) | `SOUNDTEST`, `SFXTEST`, `SOUNDROOMTEST`, `OCLUSAOTEST` (atrás da parede mais baixo que à vista, o limite de raios e o custo em linhas), `SOMLONGOTEST` (o som longo com o volume e o raio refeitos a cada quadro, DT-182), `ABAFADOTEST` (a cópia abafada atrás da parede, DT-181), `SOUNDROOFTEST` (o teto de eco na SPU: a área de trabalho do reverb não invade os sons carregados e recusa modos grandes demais) |
| `lipsync` | O lip-sync das falas (item 52b): a tabela de visemas a 15 por segundo, feita no build (`Core/Audio/LipSync.cs`), segue os quadros desde o começo da fala; a peça "Mandíbula" de quem fala gira (Q12) | 🤖 Criar com IA (as falas) | `LIPSYNCTEST` (o passo no quadro certo, o giro da mandíbula e a boca que fecha quando a voz para) |
| `voz` | A voz por fonema dos NPCs (Bloco 3, 29/10): sintetiza falas a partir de 16 fonemas VAG no banco de sons, com pitch modulado pelo timbre do personagem (homem, mulher, idoso, monstro, rádio), entonação de pergunta e sincronia com a mandíbula (lip-sync) | 🔊 Sons, 🤖 Criar com IA | `VOZTEST` (os 16 fonemas, o pitch por timbre, entonação de pergunta e modulação da mandíbula) |
| `music`, `music_data` (gerado) | As músicas, a música dinâmica e os sustos | 🎵 Músicas | `MUSICTEST`, `MUSICRESUME`, `SCARETEST`, `COVERTEST` (as capas das músicas), `TENSIONTEST` (o som de tensão dinâmico pela proximidade de inimigos), `MUSICLAYERTEST` (as camadas dinâmicas da música) |
| 🎼 Compositor | Compor a música do jogo (22/10): as faixas com os instrumentos do SoundFont, o piano-roll, a ideia pronta por estilo, ouvir (o sintetizador do PS2 passado para o PC, `SintetizadorSf2`), o MIDI e o pôr no jogo (o WAV de CD e a faixa do `music.json`) |
| `cd_audio` | A música do CD (CD-DA e XA); um passo do fade por quadro (DT-417, 23/10) | 🎵 Músicas | `CDDATEST`, `CDDAFADE` |
| `cd_stream` | A leitura do CD em segundo plano; o índice do disco (`CDINDEX.BIN`, DT-418): as leituras por nome vão direto à posição, sem procurar no diretório | — | `CDTEST`, `CDINDEXTEST`, `STREAMTEST` |
| `filme_q12` | O quatérnio em Q12 do Filme 3D (DT-229, o item 54a no console): o Nlerp em inteiros pelo caminho curto, a normalização pela raiz inteira e a matriz da GTE, as mesmas contas do `Ps1QuatQ12` do Studio; o filme da cena (o clipe `f3d_nome` no jogador, `CUT_CLIP_FILME` + k no `cutscene_data`) | 🎬 Filme 3D | `FILMEQ12` (a tabela do Studio e a versão errada reprovada), `FILMEPS1` (o clipe do filme no jogador, no gate emulator) |
| `discos` | Multi-CD: que disco está no leitor (o `DISCO.ID`) e a troca pela tampa ("INSIRA O DISCO N"; o bit ShellOpen pelo CdlNop) | 🗺 Cenários (o campo "disco" da sala), ⚡ Build (💿 Multi-CD: os discos) | `DISCTEST` (no gate emulator, com um boot por disco) |
| `fmv`, `video_data` (gerado) | O vídeo gravado (STR pelo MDEC) | 🎬 Vídeos (FMV), 🎞 Editor de vídeo | `STRTEST` |
| `memcard`, `save_mc_data` (gerado) | O cartão de memória pela BIOS | 🎬 Game Director (o save) | `MCTEST`, `MCDIR`, `SAVEVERTEST` (a versão do save no bloco VERS e correção de coordenadas fora da sala), `FLAGSAVETEST` (as flags do roteiro gravadas e lidas no bloco FLG2) |

## As abas do Studio (a janela do PS1)

As abas fazem o jogo. As calculadoras de estudo (os blocos F7 a F10) ficam na janela própria **🧪 Laboratório**
(decisão D4, 2026-10-16), e cada número delas tem um teste contra uma fonte independente: ver [LABORATORIO.md](LABORATORIO.md).

**As 7 etapas (DSU8, 16/11/2026).** As abas moram dentro de 7 etapas, na coluna da esquerda, na ordem de fazer um jogo
(as mesmas da janela do PS2; a análise em [ANALISE_UX_STUDIO.md](ANALISE_UX_STUDIO.md)). O conteúdo de cada aba não
mudou, só o lugar. As janelas à parte têm uma sub-aba na etapa delas, com o botão que as abre.

| Etapa | As abas dentro dela |
|---|---|
| ⚙ Projeto | 📦 Conteúdo (CT1 a CT3, 28/11: a lista do que o jogo precisa, com o estado e a origem; gerar pela IA com o contexto da filosofia ou trazer de fora pela caixa de entrada, e o aprovar; o `ConteudoPanel`, o mesmo do PS2), 📁 Arquivos (era o painel da direita), ⚙ Configurações (o emulador, a BIOS, o idioma e a atualização da engine), ⚖ Regras do jogo, 🎨 Aparência, ℹ Sobre e ajuda |
| 🧱 Modelos | 🧍 Editor de personagem, 🤖 Criar com IA, 🎭 Sprites, 🖌 Pixel art, 🎨 Ateliê de Ativos |
| 🗺 Mundo | 🎮 Viewport 3D (a Cena; a janela abre nela), 🗺 Grafo de Salas, 🎬 Filme 3D, 🌄 Céu, mar e luz |
| 🔊 Som | 🔊 Sons, 🎵 Músicas, 🎼 Compositor, 🎙 Editor de som |
| 🎬 Diretor | 🎬 Game Director, 🔤 Fontes e títulos, 🎬 Vídeos (FMV), 🎞 Editor de vídeo, 📀 Capa e manual, 💾 Saves do cartão |
| 🧠 Lógica | 📜 Scripts, 🧩 Nós, 🧠 Comportamento (IA), 🎮 Controles, 📝 Editor C/C++ |
| ▶ Testar e lançar | ▶ Jogar, 🐞 Depurador, 📀 Compilar e gravar o disco, 📋 Registro e erros, 📺 Mapa da VRAM, 📣 Vitrine, 🧰 Ferramentas do jogo, 🧪 Laboratório |

| Aba | Para quê |
|---|---|
| 🎮 Viewport 3D | A cena da sala: objetos, personagens, perfis, colisão, luzes, navegação. A barra em grupos (DSU8 c, 16/11/2026): Sala; ➕ Adicionar (forma, modelo do PC, prefab, biblioteca) e 📄 Cena (nova, abrir, salvar, prefab) em menus; desfazer e refazer; Ferramenta; Malha; Ver (👁 Exibir em menu: sólido, arame, as vistas; Prévia PS1, Luz assada); Câmera do jogo; 🧪 Conferir a sala em menu (colisão, navegação, robô); A sala no jogo (ação do objeto, ambientação, cenas). O painel do objeto em seções que abrem e fecham (Cena, Objeto ativo, No jogo, Números, Exportar, Atalhos), e a linha do tempo do personagem recolhe |
| ▶ Jogar | O jogo no DuckStation encaixado, o F6 ao vivo, a fita e os autotestes; embaixo, os 7 gráficos do orçamento do hardware (DSU8 d, 16/11/2026: CPU, GPU, SPU, RAM, VRAM, scratchpad e FPS, com o limite tracejado e o estado em palavras; a barra de status resume e leva até eles) |
| 🤖 Criar com IA | A esteira de assets por IA (ideia, imagens, modelagem, áudio, montagem) |
| 🧍 Editor de personagem | O personagem por partes e por conversa (item 53): o esqueleto de edição, a conversa da malha e da textura, os encaixes, a aparência, as variações de cor por faixa; grava as peças rígidas do PS1 em `characters/` |
| 🎭 Sprites | Os sprites 2D (22/10): os quadros de cada `assets/sprites/<nome>/` (o quadro vazio desenhado no 🖌 Pixel art, as imagens do PC recortadas e pixeladas, a folha fatiada, a animação simples), o `sprite.json`, a prévia e o atlas, e o 📍 pôr o sprite numa sala (o `"sprites"` do `rooms.json`) |
| 🔊 Sons | Os sons do jogo |
| 🎬 Vídeos (FMV) | Os vídeos STR |
| 🐞 Depurador | Pausar o jogo no DuckStation, os registradores, a memória e os pontos de parada por endereço ou pelo nome da função (item 8, 23/10): o servidor GDB do DuckStation (`[Debug] EnableGDBServer`) pelo `GdbRemoto` (o mesmo protocolo do `tools/ps1debug`) e os nomes do `build/MAIN.ELF` (`ElfSimbolos`) |
| 📣 Vitrine | O vídeo vitrine para postar (item 9, 23/10): grava a janela do emulador, os trechos com o corte e o título, a música, os créditos e a marca, confere e monta o MP4 (`vitrine/vitrine.json` e `vitrine/vitrine.mp4` do projeto), pelo mesmo `Vitrine` do `ps1cli vitrine` |
| 🧰 Ferramentas do jogo | (FR3, 20/11) Um botão para cada ferramenta do `ps1cli` que só existia no terminal (`Ps1FerramentasCli`): a prova do final, o simulador, as regras clássicas, o alinhador (conferir e corrigir), as animações dos personagens, as paletas das salas, as texturas padrão e a tradução (juntar os textos e traduzir pela IA local). Roda o `ps1cli` de `tools/bin` com o projeto aberto e mostra a saída; a que grava arquivos reabre o projeto |
| 🎬 Filme 3D | O Filme 3D (itens 54c e 54d): a tomada do app de captura no personagem do jogador (as peças), a linha do tempo, a prévia e a exportação em tempo real (a cena do `cutscenes.json` com o clipe `f3d_nome`, a câmera e o som), em STR (o `videos.json`) e em MP4 |
| 🌄 Céu, mar e luz | (DS12 e GP11, 20/11) O que o build já lia do `rooms.json` e só se mudava à mão: o céu, o mar, os limites da subdivisão e o terreno de cada sala (com a regra 19 e o 🎲 gerar o terreno por regra, que faz o terreno e a malha do chão juntos); no jogo todo, a luz assada, a oclusão, a suavização e os quads |
| 🎵 Músicas | As músicas (CD-DA, XA, a dinâmica e os sustos) |
| 🎞 Editor de vídeo | Cortar e juntar os vídeos antes do STR |
| 🔤 Fontes e títulos | As fontes do jogo e os títulos |
| 📜 Scripts | Os scripts de eventos |
| 🧠 Comportamento (IA) | A IA por script dos inimigos |
| 🧩 Nós | Os scripts visuais por nós (item 52c): geram o `eventos.ps1s` ou a IA de um personagem (`ia/<nome>.ps1ia`) |
| 🎮 Controles | Os botões, o analógico e o HUD |
| 🗺 Grafo de Salas | As salas, as portas e os pontos de entrada |
| 📝 Editor C/C++ | O código do jogo |
| 🎨 Ateliê de Ativos | As texturas, os sprites e os modelos |
| 📺 Mapa da VRAM | A VRAM do último build |
| 📀 Compilar e gravar o disco | O build e a ISO |
| 📋 Registro e erros | O registro do build e do jogo |
| 🎬 Game Director | O fluxo do jogo, em 6 abas na ordem em que o jogador vê (DSU8 b, 16/11/2026; antes, botões que escondiam painéis): 🎬 Abertura, 📺 Menu de título, 🗺 Estrutura do jogo, 📜 Créditos, 💾 Cartão de memória, 🧭 Roteiro |
| 🎬 Abertura | Os logos e a introdução: o boot e os modelos prontos, a conta do CD 2x, a linha do tempo, os títulos, as medidas e o .STR |
| 📺 Menu de título | A tela de título e o menu (as opções, o cursor, os sons) |
| 🗺 Estrutura do jogo | O menu → destino, a sala do Novo jogo, a tela de Opções, a barra de vida e os mapas |
| 📜 Créditos | O rolar dos créditos finais |
| 💾 Cartão de memória | O save no cartão: o ícone 16×16, a paleta e o texto do bloco |
| 🧭 Roteiro | O game_flow.json: o título, o início, os finais e a tela de carregamento |
| 📁 Arquivos | Os arquivos do projeto |
| 💻 Código C | O código C gerado |
| 📐 Propriedades | As propriedades do objeto escolhido |
| 🌐 Idioma (Localization) | Os textos em cada idioma |
| 🔄 Atualizar a engine | Copia o código do jogo de referência para um projeto antigo, sem tocar no que o build gera nem nos assets (DT-125) |
| 🕹 Emulador &amp; Silício | O emulador e a BIOS |
| ✅ Capacidades (O que PODE fazer) | O que o PS1 faz (referência) |
| ⛔ Limitações de Silício (O que NÃO PODE) | O que o PS1 não faz (referência) |
| 📊 Hardware PS1 | Os números do console (referência) |

### A janela 🧪 Laboratório (F7 a F10)

| Aba | Para quê |
|---|---|
| ⚛️ Física &amp; Manifolds (F7) | 🔴 Esfera vs Esfera, 📦 AABB vs AABB (Min-Axis), 📦🔴 Caixa vs Esfera, ⚡ CCD Swept Sphere (Anti-Tunneling), 🔄 Quatérnios Q12 &amp; GTE 3x3, 📟 Registradores de Silício PS1 (os endereços e os bits do psx-spx; nada é lido do console) |
| 🌫️ Fog &amp; VAB SPU (F8) | 🌫️ GTE Fog &amp; Depth Queuing, 🎵 Banco VAB &amp; SPU RAM, 💾 Memory Card Save ('SC') |
| 💿 CD-XA &amp; STR (F9) | 💿 CD-XA &amp; CdlFILTER, 🎬 Cinema STR &amp; MDEC (lê o .str real do projeto), ⚡ I-Cache &amp; Scratchpad |
| 🎮 Controles &amp; PAL/CD (F10) | 🕹️ DualShock &amp; NeGcon, 💿 CD Speed Switch Guard, 📺 PAL vs NTSC &amp; Delta, 🎵 SPU RAM &amp; Reverb |
| 📜 Provas | Cada número do Laboratório, a fonte e o teste que confere |

## O jogo 2D do PS1 (item 51d, `projects/MeuJogoPS1_2D`)

Um projeto separado do jogo 3D: o núcleo 2D (a regra, a mesma do PS2; cópia de `engines/nucleo2d`, conferida por teste) e
a parte do PS1. O guia: [ENGINE_2D.md](ENGINE_2D.md).

| Arquivo | O que faz | Autotestes (TTY, `-DPS1_SELFTEST_2D`) |
|---|---|---|
| `projects/MeuJogoPS1_2D/src/nucleo2d.c` | Os 4 gêneros, o mapa e a colisão, as caixas, a câmera, o menu e o save | — |
| `projects/MeuJogoPS1_2D/src/nucleo2d_teste.c` | Os testes do núcleo e o robô que joga as fases | `2DMAPA`, `2DPLATAFORMA`, `2DCIMA`, `2DNAVINHA`, `2DLUTA`, `2DPARALAXE`, `2DANIM`, `2DSAVE`, `2DROBO` |
| `projects/MeuJogoPS1_2D/src/tela2d_ps1.c` | O desenho pela GPU (SPRT, POLY_FT4, TILE, a fonte do SDK), o som pelo SPU e o save pela BIOS | `2DTEXTURA`, `2DSOM`, `2DCARTAO` |
| `projects/MeuJogoPS1_2D/src/main2d.c` | O laço de 60 quadros e os autotestes | `2DTELA`, `2DJOGO`, `2DRESUMO` |
| `projects/MeuJogoPS1_2D/src/jogo2d_dados.c` | Gerado pelo build (Jogo2dGerador): as fases, os sprites, as texturas e os sons | — |
