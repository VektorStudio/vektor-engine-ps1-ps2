# Mapa da engine de PS2 (por área)

O mapa de `engines/ps2/modelo3d`: para cada área, os módulos (o `.c` e o `.h` de mesmo nome), o que fazem, como o jogo
usa (o Lua `ps2.*`), onde aparecem no Studio (a janela do PS2) e o autoteste que prova. A linha `TESTE_<ÁREA>` do
registro junta os autotestes da área.

Este arquivo é conferido pelo `python tools/verify/verify.py auditoria`: um módulo novo que não estiver aqui, um
autoteste fora das áreas, uma função do Lua fora do guia ou uma opção do `ps2projeto.json` fora da aba ⚙ Projeto
reprovam. A explicação de cada módulo, em detalhe, está em [MODULOS_DA_ENGINE_PS2.md](MODULOS_DA_ENGINE_PS2.md); o uso,
em [COMO_CRIAR_JOGOS_PS2.md](COMO_CRIAR_JOGOS_PS2.md).

## As abas do Studio (a janela do PS2)

| Aba | Para quê |
|---|---|
| ⚙ Projeto | As escolhas do jogo inteiro, em 4 sub-abas; o 💾 Salvar e o 📂 da pasta |
| 🧭 Estado do projeto | Sub-aba do ⚙ Projeto (DS10, 20/11): o que falta em cada etapa, pela conta do Core (`Ps2Prontidao`), com o "Ir →" de cada pendência; o sinal ✓/✕ na coluna das etapas |
| 📦 Conteúdo | Sub-aba do ⚙ Projeto (CT1 a CT3, 28/11): a lista do que o jogo precisa, com o estado e a origem; cada linha com as duas rotas, gerar pela IA (com o contexto da filosofia) ou trazer de fora pela caixa de entrada, e o aprovar (o mesmo `ConteudoPanel` do PS1) |
| 🖥 Tela e desenho | O desenho (VU1, EE ou ps2gl), o recorte, a tela (32 ou 16 bits), o vídeo (480i/480p), a tela larga, as texturas e a paleta |
| 🧍 Jogador e comandos | O personagem do jogador e os comandos do manual |
| 💿 Disco, menu e texto | A intro, a região e a versão do disco, o menu e a fonte do texto |
| 🔧 Ferramentas | O que o computador tem para compilar e testar |
| 🎛 Build avançado | Sub-aba do ⚙ Projeto (DS11 d, 20/11): as opções do build que só o `ps2projeto.json` mudava (a luz Half-Lambert, o quadro em paralelo, o UCAB) e o 🔬 analisador da rede |
| 🔤 Fontes | A fonte e o tamanho do jogo, com a prévia do atlas real em 640x448 |
| 🎮 Controles | O controle com o nome de cada botão no `ps2.botao`, a pressão, a vibração, os comandos da engine e o texto da página de comandos do manual |
| 🧱 Modelos 3D | Todos os modelos do jogo |
| 📦 Modelos | A lista dos objetos, o modelo aberto na vista 3D (como o PS2 mostra, Y para cima), o 📥 Importar (.obj, .fbx, .gltf, .glb, .ply, .dff; com esqueleto, pergunta: o jogador, um ator ou um objeto), a textura e o UV, tirar do jogo, o jogador e os atores |
| 📐 Criar e otimizar | O OpenStreetMap, a planta baixa, o relevo (GeoTIFF), a redução de faces e o Blender/MeshLab |
| 🤖 Criar com IA | Os objetos, as imagens e as vozes pela IA do PC (a mesma esteira do PS1, com o perfil do PS2) |
| 🧍 Editor de personagem | O personagem por partes e por conversa (item 53): o esqueleto de edição com os dedos, tocar numa parte e pedir a mudança da malha (o Qwen, conferido) ou da textura (o FLUX/SD com máscara), os encaixes, a aparência (cabelo, barba, rosto, cores por faixa), as expressões, as variações de NPC, a biblioteca e o histórico; grava o jogador ou um ator com as paletas por faixa |
| 📱 Captura | A sessão do celular (o ecossistema de captura) |
| 🗺 Mundo | Onde as coisas ficam |
| 🏠 Cena | As salas: os objetos, as paredes, as portas (com a chave do inventário e as mensagens), os itens no chão (pegos com um botão), os gatilhos de área (mensagem, som, marca, vídeo, troca de sala), as lâmpadas (a luz pré-calculada), os sons de ambiente e o orçamento. Os itens, os gatilhos e as chaves viram o Lua do `Ps2Cena.LuaQuadroDaCena`, que roda antes da `function quadro` do jogo (teste `Ps2LogicaCenaTests`, no Lua do PC) |
| 🏔 Terreno | O mapa de altura e o relevo de uma foto pela IA |
| 👾 Spawns | Onde e quando os inimigos aparecem |
| 🎬 Cinemáticas | As cenas de cinema |
| 🎬 Filme 3D | O Filme 3D (itens 54c e 54d): a tomada do app de captura (.PSMOV3D) no personagem com esqueleto (o corpo, os dedos, a mandíbula e as 52 feições nos alvos de morph), a linha do tempo com as 5 pistas, a prévia e a exportação em tempo real (a cena "filme" do `cinematicas.json`), em MPEG-2 e em MP4 |
| 🕸 Grafo de salas | As salas e as portas do `cena.json` em grafo, com as portas sem destino em vermelho |
| 🎞 Editor de vídeo | O editor de vídeo do PS1 em 640x448: pedaços, cortes, legendas e títulos; o 🎬 Gerar grava em `assets/videos` para o `ps2.video` |
| 🎭 Sprites (quadros) | O painel de sprites do PS1 com os limites do PS2: quadros, folhas, animação, pixel art; no jogo por `ps2.sprite` |
| 🎞 Animação | A linha do tempo do personagem (PA2): o clipe, o quadro, as chaves por osso (I/Alt+I) e tocar, gravada no .glb (`Views/Ps2AnimacaoPanel`) |
| 🌫 Sprites no mundo | Os sprites de frente para a câmera |
| 🎬 Diretor | Os créditos, o menu e a pausa: o que o runtime deixa mudar, com a função Lua que chama os créditos |
| 📋 Créditos e menu | Sub-aba do 🎬 Diretor: os créditos, o menu e a pausa (o painel que era a aba Diretor inteira) |
| 🎞 Abertura e telas | Sub-aba do 🎬 Diretor (DS11 b, 20/11): as fases da abertura (logo, vídeo, tela de aviso), o "sem pular" e a demonstração parada |
| 🌐 Idiomas | Sub-aba do 🎬 Diretor (DS11 f, 20/11): o `idiomas.json` (as línguas e os textos do jogo, com os limites da engine), que o build põe no `ps2.idioma_tabela` |
| 🔊 Som | A música e os efeitos |
| 🎵 Música | O compositor e a música pela IA (ACE-Step) |
| 🔈 Sons do jogo | Os sons de `assets/sons`, os bytes ADPCM de cada um contra a RAM de som, ouvir, importar, apagar e a chamada Lua |
| 🎼 Compositor | O piano-roll do PS1 com o SoundFont; ▶ no jogo grava a faixa `assets/musica/<nome>.mid` (o script toca com `ps2.musica("nome")`) |
| 💥 Efeitos e ambiente | Os efeitos do sintetizador e da IA (Stable Audio Open), os laços de ambiente e a lista dos sons |
| 📜 Lógica (Lua) | O `scripts/jogo.lua` (com a geração pela IA) |
| 💻 Código C e Lua | O código do projeto (src/ e scripts/) no editor, com os arquivos gerados pelo build só para leitura |
| 📝 Texto (jogo.lua) | Sub-aba da 📜 Lógica: o texto do `scripts/jogo.lua`, a geração pela IA e a conferência no Lua do PC |
| 🧩 Nós | Sub-aba da 📜 Lógica (item 52c): o script visual por nós, que gera o mesmo `scripts/jogo.lua` (o grafo em `scripts/jogo.nos.json`) |
| ▶ Testar e lançar | Jogar, o disco, o console e os manuais |
| ▶ Jogar | Compilar e jogar no Play! ou no PCSX2, gravar e repetir a fita; embaixo, o orçamento do hardware do PS2 em gráficos (DSU7, 17/11/2026, `Views/Ps2OrcamentoPanel`): as texturas e a sobra da VRAM do GS do jogo inteiro e, quando as salas estão na 🏠 Cena, a pior sala em vértices (VU1), objetos, RAM do EE, entidades, lâmpadas e portas, contra os limites do build, com o estado em palavras |
| 💿 Disco, capa e saves | A ISO, a capa e o manual, os saves do cartão |
| 💾 Cartão de memória | Sub-aba do ▶ Testar e lançar (DS11 e, 20/11): os saves do cartão (ver, apagar, copiar) e o envio pelo ps2link ao console |
| 📣 Vitrine | O vídeo de divulgação do jogo (o painel do PS1): trechos gravados, títulos, música e MP4 |
| 🕹 Jogar aqui dentro | Compila e abre o PCSX2 encaixado na janela (o `EmulatorHost` do ▶ Jogar do PS1, pelo `Ps2Pcsx2.Iniciar`), com o 📡 console do EE ao vivo e o 🐞 Depurador do EE: as variáveis globais do jogo (os nomes do `build/jogo_simbolos.elf`, a cópia que o Makefile guarda antes do strip, lidos pelo `nm`) ao vivo, escrever um valor, ver 128 bytes da RAM e gravar ou carregar o estado, tudo pelo PINE do PCSX2 (`Ps2Pine`, slot 28011, ligado no PCSX2.ini). Sem ponto de parada nem registradores: o PCSX2 2.8 não tem servidor GDB (para isso, o build `DEPURAR=1` com o ps2gdb no console). Teste `Ps2JogarAquiTests`. O mesmo para o Claude Code (DBG1, 27/11): o servidor MCP `ps2-depurador` (`tools/ps2debug/servidor_mcp.py`; o PINE do PCSX2 e o ps2gdb do console; teste `test_ps2debug`) |
| 📊 Hardware e VRAM | O mapa dos 4 MB do GS (páginas de 8 KB), o hardware, o que a engine faz e os limites, das constantes do build |
| 📡 Console | O PS2 de verdade pelo ps2link: mandar o jogo pelo cabo, atualizar ao vivo e, desde 18/11/2026, o console ao vivo (`Views/Ps2ConsoleAoVivoPanel`: os gráficos do FPS por sala, do pior quadro e do EE e a última foto da tela, lidos do `build/` que o `host:` do jogo grava no PC, pelo `Ps2ConsoleAoVivo` do Core) e o GDB dentro do Studio (`Views/Ps2DepurarConsolePanel`: pausar, continuar, um passo, ler a memória pelo nome ou endereço, pontos de parada, pelo stub do ps2gdb em IP:12 e o `GdbRemoto`) |
| 🌐 Rede e jogo online | O jogo online (item 50): ligar o online no projeto, o servidor no PC (a porta, o UPnP, os jogadores e as salas), o REDE.CFG no cartão do PCSX2 e a rede do PCSX2 (o DEV9) |
| 📄 Manuais | Os manuais em PDF (também pelo ❓ do topo) |

## 1. Sistema, memória e diagnóstico — `TESTE_SISTEMA_E_DISCO`, `TESTE_ARENA_MEMORIA`, `TESTE_DMA_QWORD_CACHE`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `main` | Liga o console, o laço do jogo (60 quadros), o registro dos autotestes e o resumo na tela | — | ▶ Jogar | `BOOT_OK`, `RESUMO`, `TESTE_*`; a conta 3D `MATHTEST`, o mapa da VRAM `VRAMTEST`, o remendo do IOP `IOPPATCH`, a BIOS do console `CONSOLE`, `INIDESENHO` |
| `arena` | A memória da sala (a arena que volta ao mesmo byte na troca) | — | 🏠 Cena (o orçamento) | `MEMMAPA`, `SALACICLO` |
| `mapa` (+ o `linkfile`) | O mapa dos 32 MB (DT-105, a seção "O mapa da memória" abaixo): a arena do nível em endereço fixo, o heap limitado por ela, o pico do heap no resumo (`MEMPICO`) | — | — | `MAPATEST` |
| `contadores` | Os contadores de desempenho do EE (COP0: PCCR, PCR0, PCR1): nos builds de teste, os ciclos da lógica de cada quadro e as perdas de cache (o evento 6); o F1 da fila do megaprompt; FR5: o rodízio de 4 pares (ciclos e instruções, desvios, loads e stores, o cache nos dois contadores) com a média de 60 quadros (`CONTRODIZIO`) e o laço do cache de dados para a DT-456 | `ps2.contadores` | ▶ Jogar (o registro) | `CONTADORESTEST`, `CONTADORES` |
| `malloc_conta` | P11: a conta das alocações dentro do laço do jogo (o `--wrap=malloc` do Makefile): os lugares que alocam, com o endereço de volta, e o resumo no quadro 330 (MALLOCQUADRO, lido pelo ps2.py com o nome da função) | — | — | `MALLOCQUADRO` |
| `doutor` | O Doutor: os tempos do quadro (EE, DMA, VU1, GS), o validador das cadeias de DMA, o mapa da VRAM; a linha do tempo de um quadro (FR5: o DMA, a VU1 e o GIF a cada 5 µs, em `host:linha.csv`) | `ps2.tempos` | ▶ Jogar (o registro) | `DOUTORTEST`, `DOUTORTEMPO`, `DOUTOR`, `LINHATEMPO` |
| `crash`, `crash_fonte` | A tela de crash na TV com os registradores e o TPC da VU1 (DT-101: lido pela VU0 em 0x43A0); a versão do commit (ED5, 21/11); a asserção `AFIRMA` (DB3) e a guarda no fundo da pilha (`Crash_GuardaPor`/`Crash_GuardaConferir`, DB2), as duas só no build de teste | — | — | `CRASHTEST`, `VU1TPC`, `DMAESPERA` |
| `vigia` | A vigia de trava (MJ1, 24/11): um tratador do VSync conta desde a última batida do laço do jogo (`Vigia_Etapa`, `Vigia_Bater`; o vídeo pausa com `Vigia_Pausar`); passou do limite (900 VSyncs, 15 s), abre a tela de crash com a etapa em que o jogo estava. Só a versão de teste (RELATORIO=sim) liga. F53: a soma do `.text` conferida 4 KB por quadro (`Vigia_Codigo`), uma volta a cada ~10 s; mudou, `CODIGOMUDOU FAIL` uma vez | — | — | `VIGIATEST` (a contagem e o texto, em todos os builds), `VIGIA` (a vigia ligada na versão de teste), `CODIGOTEST` (um byte estragado achado) |
| `cobertura` | AE7 (28/11): a cobertura do percurso do gate, só no build COBERTURA=sim (nunca na entrega): depois do RESUMO, o `Cobertura_Gravar` escreve os contadores do gcov em `host:cobertura.bin`; no PC, o `tools/verify/cobertura_ps2.py` conta as linhas que nunca rodaram | — | — | — |
| `estresse` | Os testes de estresse do DMA, do GS, da VU1 e do SIF | — | — | `ESTRESSEDMA`, `ESTRESSEGS`, `ESTRESSEFLOAT`, `ESTRESSESIF` |
| `fps` | O FPS em tempo real (a regra de teste do percurso) | `ps2.fps`, `ps2.fps_mostrar` | ▶ Jogar (o FPS na tela) | `FPSTEST` |
| `ritmo` | A queda segura para 30 fps fixos (item 55, E5): 8 de 60 quadros acima de 13 ms desenham a 30 (2 VSyncs por quadro, a lógica a 60 Hz) até 3 janelas limpas; o contador de VSyncs pelo INTC. Só com `"queda30": true` (o `QUEDA30=sim`) | — | ⚙ Projeto (`queda30`) | `RITMOTEST`, `RITMO30` (o build `QUEDA30_TESTE` do gate) |
| `pose_ao_vivo` | A pose ao vivo do celular no personagem (só nos builds de teste: lê o `host:pose_ao_vivo.bin` a cada 4 quadros, no lugar do clipe) | — | 🧱 Modelos 3D → 📱 Captura (🎮 Pose no jogo) | `POSEVIVO` |
| `simd` | A VU0 em macro e a MMI nas contas pesadas | — | — | `SIMDTEST` |
| `lz4` | A descompressão do PACOTE.BIN; F53: em fatias (`Lz4_FatiasIniciar`/`Lz4_FatiasPasso`, até N bytes por passo, parada no meio do literal ou da cópia) | — | — | `LZ4TEST`, `LZ4FATIAS` |
| `pacote` | Os assets pelo disco (o PACOTE.BIN v2) ou embutidos; os lotes prontos da VU1 dos objetos parados (item 8, `"lotePronto"`) | — | ⚙ Projeto (o disco) | `PACOTETEST`, `LOTEPRONTO` |
| `persia_carga` | O personagem do jogador fora do ELF (com os alvos de morph, DT-102) | — | ⚙ Projeto (o personagem) | `PERSIA`, `MORPHJOGO` |
| `disco` | Os arquivos do `cdrom0:` e do `host:` (a recarga, DT-103); fora do disco (item 55, E6: a aba Apps do OPL), a pasta do `argv[0]` (`mass:`, `host:`, `pfs0:`), com a pilha USB de armazenamento do ps2sdk no build do disco EF4 (21/11): a tampa aberta pelo `sceCdStatus` (libcdvd) e o erro de leitura do DVD tentam de novo, com o aviso na tela (`Disco_TampaAberta`, `Disco_AvisoFuncao`, o `Crash_Aviso`). | — | ⚙ Projeto (o disco); `ps1cli ps2 opl` | `DISCOTEST`, `PASTATEST`, `PASTALIDA` |
| `leitura` | A leitura grande do disco sem esperar (F25): o iomanX e o fileXio dentro do ELF, o pedido no FXIO_NOWAIT e a consulta a cada quadro; só no build do disco | — | — | `LEITURATEST` |
| `gs_leitor` | O leitor próprio da VRAM (Local → Host; o zbuffer de 16 bits) | — | — | `LEITORGS` |
| `inspetor` | O inspetor da VRAM na tela | `ps2.inspetor_vram` | — | `INSPETORVRAM` |

## 2. Desenho 3D e efeitos — `TESTE_DESENHO_E_EFEITOS`, `TESTE_VU1_MICROCODIGO`, `TESTE_GS_VRAM_16_32`, `TESTE_CENA_OBJETOS`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `mundo` | O mundo: a câmera, a montagem dos objetos e das salas, o pacote de cada quadro, o corte pela neblina, as paredes, a recarga de uma textura pela rede (DT-103) e os objetos dos lotes prontos (item 8) ED1/EF47/EF48/ED4b (21/11): a sensibilidade e o inverter da câmera (`Mundo_CameraOpcoes`), o analógico esquerdo anda e o direito gira, o pulo pelo aperto novo, a câmera livre do build de teste (`Mundo_Livre`, SELECT+L3; 04/12: com o SELECT, o Triângulo é a câmera lenta, o Quadrado para o mundo e a Bola avança um quadro; `LIVRETEST`). | `ps2.objeto`, `ps2.objeto_mover`, `ps2.objeto_esconder`, `ps2.objetos_limpar`, `ps2.parede`, `ps2.paredes_limpar`, `ps2.texto`, `ps2.mira`, `ps2.tela_larga`, `ps2.girar_camera` | 🏠 Cena, ⚙ Projeto | `DRAWTEST`, `TELATEST`, `OBJETOTEST`, `PAREDETEST`, `NEBLINACORTE`, `MIRAJOGO`, `RECARGATEX`, `PACOTE`, `LINHA3DTEST`, `TRANSPTEST` |
| `vu1` (+ `vu1.vsm`) | O desenho pela VU1 (o microprograma próprio, com a tabela de entradas no começo): objetos, skin, luz, faixas, partículas, água, reflexo, recorte, o morph (DT-102), os lotes prontos (item 8) e a troca do microprograma pela rede (DT-103) | — | ⚙ Projeto (o desenho) | `VU1TEST`, `SKINVU`, `FAIXAVU`, `RECORTEVU`, `SKINRECORTEVU`, `REFLEXOVU`, `UCABTEST`, `VU1TPC`, `MORPHVU`, `RECARGAVU`, `SKIN4VU`, `VU1PREFIXO`, `ROLAUVTEST` (a textura que corre, ROLAUV) |
| `recorte` | O recorte dos triângulos no EE (o plano próximo e a borda do GS) | — | ⚙ Projeto (o recorte) | `RECORTETEST`, `RECORTETELA` |
| `faixa` | As faixas de triângulos (TRISTRIP) | — | — | `FAIXATEST` |
| `lod` | Os 3 níveis de detalhe dos objetos | — | 🧱 Modelos 3D → 📦 Modelos | `LODTEST`, `LODTELA` |
| `luz` | A luz de 3 direcionais + ambiente | `ps2.luz`, `ps2.luz_ambiente`, `ps2.luz_padrao`, `ps2.luz_neutra`, `ps2.luz_modo` (P12: o Half-Lambert opcional) | — | `LUZTEST`, `LUZHLTEST` |
| `luz_assada` | A luz pré-calculada nos vértices (as lâmpadas da sala) | `ps2.luz_assada`, `ps2.luz_assada_ambiente`, `ps2.luzes_assadas_limpar` | 🏠 Cena (as lâmpadas) | `LUZASSADATEST`; `SONDATEST` (F55: a grade de sondas a cada 2 m sobre o alcance das lâmpadas, montada com a sala; a cor das 8 em volta do peito do jogador e de cada ator soma na ambiente dele pelo `Vu1_LuzSoma`); `LUZPC` (MJ6: com a oclusão ligada, o PC assa as lâmpadas de cada versão de sala na tabela do `colisoes_ia.c` (`Ps2LuzAssada.Assar`) e o `mundo.c` copia a cor quando a chave das lâmpadas, das caixas e dos objetos achados confere; o autoteste refaz a conta do console nesses objetos e compara, uma vez por sala, com o tempo da cópia e o da pintura) |
| `luz_viva` | A luz viva (RV19): 2 luzes por setor (com o piscar) e a lanterna calculadas por vértice, só nos objetos dentro do alcance (a esfera da luz, o cone da lanterna); a cor refeita no `LuzVivaAplicar` do `mundo.c`, até 3 000 vértices por passo, em rodízio | `ps2.luz_viva`, `ps2.lanterna_viva`, `ps2.luzes_vivas_limpar`, `ps2.luzes_vivas` | 🏠 Cena | `LUZVIVATEST` |
| `mundo` (a oclusão, item 52a) | A oclusão de ambiente e o rebote de cor: calculados no PC no build (`Ps2Oclusao`: o `entrar_sala` de cada sala no Lua do PC, também com as marcas de cada ponto do `PERCURSO` (DT-200: as versões da sala por marca), os raios no PC) e gravados na tabela do `colisoes_ia.c`; na montagem da sala o `mundo.c` acha cada objeto (a sala, o modelo, o lugar) e multiplica as cores dos vértices uma vez (custo zero por quadro). O terreno (DT-200): a mesma conta nos vértices da grade, numa tabela do `terreno_ia.c` por versão de sala; o `mundo.c` acha a versão (a sala e a assinatura dos objetos achados) e refaz as cores do terreno só quando ela muda (`Terreno_Recolorir`, na troca de sala). A linha `OCLUSAO sala=...` a cada sala montada | — | ⚙ Projeto (o "oclusao" do `ps2projeto.json`); 🏠 Cena (a prévia) | `OCLUSAOTEST` (as corridas, a grade do terreno, o achar e o escuro lido da VRAM), `OCLUSAOTERRENO` (na troca de sala: o vértice do terreno mais escuro com a cor que o PC calculou) |
| `anel` | O anel de texturas na VRAM | — | — | `ANELTEST` |
| `terreno` | O terreno por mapa de altura, em setores de 8 x 8 células (DT-202: o setor que cruza a borda vira pedaços de 4 x 4 e 2 x 2; os inteiros na tela vão para a VU1 e só os que cruzam passam pelo recorte do EE); a menor altura de um retângulo (a água embaixo do chão não é desenhada) | — | 🗺 Mundo → 🏔 Terreno; 🧱 Modelos 3D → 📐 Criar e otimizar (relevo GeoTIFF) | `TERRENO`, `TERRENOJOGO`, `TERRPEDACOS` |
| `detalhe` | GP3: o detalhe miúdo do chão (o capim e as pedrinhas), gerado no console por setor do terreno pela semente da sala, no máximo 1 setor por quadro num cache de setores; a troca de sala refaz o cache | `ps2.detalhe` | — | `DETALHETEST` (pela semente, no chão, 1 setor por passo e o cache que cede o lugar) |
| `agua` | A água com ondas, desenhada em blocos de 8 x 8 quadrados (DT-202: o bloco inteiro na tela pela VU1, os vizinhos da fileira num lote; o que cruza a borda dividido em 4 até 2 x 2, e só esses pedaços pelo recorte do EE; o que está fora da tela ou além da neblina não vai) | `ps2.agua`, `ps2.agua_desligar` | — | `AGUATEST`, `AGUATELA`, `AGUABLOCOS`, `AGUAZ` |
| `mar` | A água do mar e da praia (bloco AQ, 17/11/2026), o jeito simples: a grade de dois buffers da equação da onda (64 x 64, os pingos e o anel de quem anda na água) e as manchas lentas (chaves 8 x 8 e 16 x 16 com a curva suave) viram a textura de 64 x 64 refeita a cada quadro (a espuma `#bec0b1` em ~25% pelo limiar do histograma, a borda no xadrez de Bayer); a malha plana em blocos de 8 x 8 (VU1 inteiro na tela, recorte do EE na borda), a textura presa no mundo (1 m por texel) deslizando com a correnteza, o raso transparente e o fundo escuro pela profundidade do terreno, o tom da luz da sala | `ps2.mar`, `ps2.mar_jogar`, `ps2.boia`, `ps2.boia_ler`, `ps2.boias_limpar` (AQ9: os blocos que boiam, 4 pontos de apoio) | — | `MARTEST`, `GERSTNERTEST` (AQ8: as ondas da malha numa janela que acompanha a câmera; a beira, o brilho, o céu refletido, os anéis na malha), `BOIATEST`, `AGUAJOGTEST` (o jogador na água, `jogador.c`) |
| a água com a foto (no `mundo.c`) | RV32 (08/12/2026): a malha do mar (a janela de 40 m que acompanha a câmera, em placas de 1,25 m) com a textura de 8 bits (até 128 x 128) de um modelo do jogo, subida uma vez para as duas áreas do mar na VRAM; o S/T anda com a correnteza (dois buffers, um por quadro); a cor de cada ponto é o tom vezes as lâmpadas assadas, mais a luz viva (a lanterna) a cada quadro; sem a espuma, os anéis e a física do mar | `ps2.agua_foto` | — | `AGUAFOTOTEST` |
| `reflexo` | O reflexo pelo mapa de esfera | `ps2.reflexo` | — | `REFLEXOTELA` |
| `luz_mapa` (no `mundo.c`) | F54: o lightmap das lâmpadas por objeto, assado no PC (`Ps2LuzMapa`: cada triângulo numa célula de 4 a 32 texels, ~0,25 m por texel, a luz em 128 = 1,0, só a luminância); o console junta os da sala num atlas de 256 x 256 em 8 bits (a CLUT de alfa) e desenha o 2º passe Cd * As sem gravar o Z, com a malha inteira (sem LOD, faixa nem lote pronto) | `ps2.luz_mapa` | ⚙ Projeto (a caixa do lightmap na oclusão) | `LUZMAPATEST`; o `LUZPC` da sala_a na rodada do robô (`lightmap=`) |
| `mundo` (o filtro e o jogador, RV9) | O filtro bilinear nas texturas dos objetos do mundo (desligado por padrão; o 2D, as partículas e os sprites seguem sem filtro) e o jogador sem desenho (o jogo que ainda não tem o modelo dele) | `ps2.textura_filtro`, `ps2.jogador_mostrar` | — | as fotos do Raveltown no Play! (`projects_ps2/Raveltown/tools/fotos.py`); sem autoteste |
| `sombra` | A sombra do jogador e a sombra planar | `ps2.sombra_luz`, `ps2.rw_sombra` | — | `SOMBRATEST`, `SOMBRATELA`, `SOMBRAPLANAR` |
| `particulas` | As partículas | `ps2.particulas` | — | `PARTICULATEST`, `PARTICULATELA` |
| `decal` | As marcas no chão e nas paredes | `ps2.decal`, `ps2.decals_limpar` | — | `DECALTEST`, `DECALTELA` |
| `lanterna` | A lanterna do jogador: o facho no ar e a mancha onde bate (mistura aditiva, o porte do PS1) | `ps2.lanterna`, `ps2.lanterna_ligada`, `ps2.lanterna_bateu` | — | `LANTERNATEST`, `LANTERNASOMBRA` (N21: a sombra projetada) |
| `telafx` | Os efeitos de tela: o brilho, a vinheta, o grão, o clarão colorido, o escurecer no corte (o porte do PS1) e o eco de quadro (G2: a outra tela misturada por cima) | `ps2.grao`, `ps2.vinheta`, `ps2.brilho`, `ps2.corte`, `ps2.clarao`, `ps2.eco`, `ps2.gradacao` | — | `TELAFXTEST`, `ECOTELA`, `GRADACAOTELA`, `VINHETATELA` |
| `diario` | O diário de testes: os últimos 64 eventos (sala, quadro lento, morte, save, erro) gravados no cartão (o porte do PS1) | `ps2.diario`, `ps2.diario_gravar` | — | `DIARIOTEST` |
| `idioma` | Os idiomas: as tabelas de tradução pelo hash do texto em português; o texto, a legenda e o diálogo saem no idioma escolhido (o porte do PS1) | `ps2.idioma_tabela`, `ps2.idioma`, `ps2.traduzir` | — | `LANGTEST` |
| `sustos` | Os sustos por sala: ao entrar (com atraso) ou numa área, com som, clarão, tremor e vibração, uma vez no jogo pela marca (o porte do PS1) | `ps2.susto`, `ps2.sustos_limpar` | — | `SCARETEST` |
| `caderno` | O caderno: as notas achadas, as salas vistas e o mapa da sala na camada 2D, gravados no cartão (o porte do PS1) | `ps2.nota`, `ps2.notas`, `ps2.sala_vista`, `ps2.caderno_salvar`, `ps2.caderno_carregar`, `ps2.caderno_mapa` | — | `CADERNOTEST` |
| `combate` | O combate de terror do jogador: o fôlego, o veneno, as zonas de perigo e o esconder-se (o inimigo só vê a menos de 1 m) (o porte do PS1) | `ps2.folego`, `ps2.folego_valor`, `ps2.envenenar`, `ps2.curar`, `ps2.envenenado`, `ps2.zona_perigo`, `ps2.zonas_perigo_limpar`, `ps2.esconder`, `ps2.escondido`, `ps2.dano_pendente` | — | `COMBATETEST` |
| `hudvida` | A barra de vida em 4 estilos (barra, segmentos, eletrocardiograma, orbe) pela camada 2D (o porte do PS1) | `ps2.vida_hud` | — | `HUDTEST` |
| `pilha` | A marca d'água da pilha do EE: pinta a parte livre e mede o fundo usado (o porte do PS1) | — | — | `PILHATEST` |
| `depurar` | O menu de depuração dos builds de teste (L1 + L2 + R1 + R2 + Select). Os itens: ir para uma sala conhecida, invencível, todos os itens (pelo `depurar("itens")` do Lua), pular a cena, gravar o relato no diário e no cartão, capturar o quadro. Desenhado pelo doutor por cima do quadro (o M13 do porte do PS1) | `ps2.depurar`, `ps2.depurar_sala`, a função `depurar(acao)` do jogo | — | `DEPURARTEST`, `DEPURARTELA` |
| `captura` | A captura de um quadro: a cadeia de DMA inteira (VIF1 ou GIF), já conferida pelo doutor, em `host:<nome>.bin`, e a tela em `.ppm`. O `tools/ps2debug/quadro.py` lê as tags, os comandos VIF, os pacotes do GIF e as texturas (o M13 do porte do PS1) | `ps2.capturar_quadro` | — | `CAPTURACADEIA`, `CAPTURATEST` |
| `impactos` | Os impactos prontos: sangue, faísca, poeira, respingo e labareda pelas partículas (o porte do PS1) | `ps2.impacto` | — | `IMPACTOTEST` |
| `fisica` | Os corpos rígidos pelo ODE 0.5 sem mudança (TJ5a, 17/11; a física do AthenaEnv; BSD; `tools/ps2_setup/ode.sh` instala): esfera, caixa e cápsula com giro, quique, atrito, o chão, as caixas do mundo e a batida entre eles; até 32, dormem parados | `ps2.corpo`, `ps2.corpo_material`, `ps2.corpo_empurrar`, `ps2.corpo_posicao`, `ps2.corpo_colocar`, `ps2.corpo_apagar`, `ps2.corpos_limpar` | — | `FISICATEST` |
| `fonemas` | A fala por fonemas: o texto em português vira os fonemas e a boca de quem fala mexe sem áudio (o porte do PS1) | `ps2.fala` | — | `FONEMASTEST` |
| `savever` | A versão do save: o cabeçalho `PS2V<versão>` no `SAVE.BIN` e o lugar bom (a posição de um save de outra versão sai de dentro da parede; o porte do H4 do PS1) | `ps2.salvar`, `ps2.carregar`, `ps2.lugar_bom` | — | `SAVEVERTEST` |
| `clima` | A chuva ou a neve em volta da câmera, as poças com os respingos, o relâmpago e o trovão (o porte do PS1) | `ps2.clima`, `ps2.relampago`, `ps2.relampagos`, `ps2.poca`, `ps2.pocas_limpar` | — | `CLIMATEST` |
| `efeitos` | O bloom, a neblina, a profundidade de campo (por camadas, ou pelo Z lido como textura: DT-102, o jeito `"z"`) e a leitura do Z | `ps2.bloom`, `ps2.neblina`, `ps2.neblina_desligar`, `ps2.profundidade`, `ps2.profundidade_desligar` | — | `BLOOMTEST`, `NEBLINATEST`, `DOFTESTE`, `DOFZ`, `MIRATEST`, `NEVOATEST` |
| `main` (os objetos da IA) | Monta os objetos da Produção IA e as texturas deles (8, 4 bits e PSMT4 pelo GS) | — | 🧱 Modelos 3D → 📦 Modelos | `MODELTEST`, `OBJETOS`, `TEXTEST`, `TEX4TEST`, `TEXGS`, `MIPTELA` (F24: os mipmaps do `CarregarMips`, `"mipmap": true`) |
| `sprite3d` | Os sprites 2D no mundo (estilo Doom) | `ps2.sprite`, `ps2.sprite_quadro`, `ps2.sprite_animar`, `ps2.sprite_mover`, `ps2.sprite_modo`, `ps2.sprite_apagar` | 🗺 Mundo → 🌫 Sprites 2D | `SPRITETEST`, `SPRITETELA` |

## 3. RenderWare — `TESTE_RENDERWARE`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `rw` | Os modelos .dff/.bsp e as texturas .txd no jogo | `ps2.rw_modelo`, `ps2.rw_instancias`, `ps2.rw_mover`, `ps2.rw_apagar`, `ps2.rw_texturas`, `ps2.rw_sombra` | 🧱 Modelos 3D → 📦 Modelos (importar .dff) | `RWTEST`, `RWTELA`, `RWTXDTEST`, `RWTXDTELA`, `RWINSTTEST`, `RWALFATEST`, `RWCICLO`, `RWSETOR` |
| `orwf_core`, `orwf_clump`, `orwf_world`, `orwf_txd`, `orwf_anim` | A orwf (MIT): os leitores do RenderWare | — | — | (pelo `rw`) |
| `rw_nativo_teste` | O .dff nativo de PS2 de teste | — | — | `RWNATIVO` |
| `rw_txdps2` | O .txd nativo de PS2 (DT-106): as texturas no arranjo do GS (os pacotes GIF, os 4 e 8 bits arrumados, a paleta CSM1) lidas para RGBA, portado do librw (MIT) | (pelo `ps2.rw_texturas`) | 🧱 Modelos 3D → 📦 Modelos (o .txd ao lado do .dff) | `RWTXDPS2` |
| `rw_txdps2_teste` | Os .txd nativos de PS2 de teste, gravados pelo librw, e as somas do que ele leu | — | — | `RWTXDPS2` |

## 4. Texto, 2D e menu — `TESTE_TEXTO_2D_E_MENU`, `TESTE_IPU_MPEG_FLUXO`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `texto` (+ `fonte_ps2`, gerado) | O texto na tela pela fonte do projeto | `ps2.texto` | ⚙ Projeto (a fonte) | `TEXTOLOAD`, `TEXTOTEST` |
| `camada2d` | O HUD: retângulos, barras e imagens | `ps2.retangulo`, `ps2.barra`, `ps2.imagem2d`, `ps2.camada2d_apagar`, `ps2.camada2d_limpar` | — | `CAMADA2DTEST`, `CAMADA2DTELA` |
| `relatorio` | A versão de teste (18/11): o `RELATORIO/` ao lado do ELF (no pendrive, pela aba Apps do OPL) com o registro, os marcos do boot, o FPS por sala e as fotos da tela; só no `RELATORIO=sim` | — | `ps1cli ps2 entrega --teste`; `tools/ps2_relatorio/montar_relatorio.py` | `RELATORIOTEST` |
| `telemetria` | A telemetria do jogo (PRDS): na versão de teste, as linhas PRDS:POS e PRDS:EVT (a sala, o quadro lento, a queda) no registro, para o PC achar o que houve pela posição | — | — | `TELEMETRIATEST` |
| `prds_agente` | O agente do jogo (PRDS10, 04/12: dentro da engine): o resumo do quadro (PRDS:AG a cada 60 quadros: o FPS, o tempo médio e o pior, o custo dele) e as funções das entidades, colisões, golpes, som, recursos, memória, desenho, física e exceção, sem malloc; ligado pela telemetria | — | — | `TELEMETRIATEST` (o caminho das linhas); `test_prds_agente.py` no PC |
| `imagem` | As imagens da IA (MPEG de um quadro) como textura ou tela; o pacote do envio da textura do tamanho da imagem (DT-454) | — | 🧱 Modelos 3D → 🤖 Criar com IA | `IMAGEMTEST`, `TELACARREGANDO`, `IMAGEMPACOTE` |
| `dialogo` | Os diálogos e as legendas; a regra da conversa (o jogador parado na fala e travado até soltar os botões) | `ps2.dialogo`, `ps2.dialogo_aberto`, `ps2.legenda`, `ps2.dialogo_retrato` | 🎬 Cinemáticas (as falas) | `DIALOGOTEST`, `DIALOGOTELA`, `DIALOGOPARADO`, `DIALOGOESCOLHA` (a fala com escolhas, EF59), `DIALOGOTAGS` (F42: as tags `\c[cor]`, `\p[quadros]`, `\s[1..4]` e `[X]` no texto; a pausa no ponto e na vírgula; o texto.c troca a cor) |
| `creditos` | Os créditos subindo | `ps2.creditos`, `ps2.creditos_ativos`, `ps2.creditos_parar` | — | `CREDITOSTEST`, `CREDITOSTELA` |
| `pausa` | A pausa com a tela congelada e o modo foto (Triângulo, item 52d) | `ps2.pausa`, `ps2.pausa_item`, `ps2.pausado`, `ps2.modo_foto` | — | `PAUSATEST`, `PAUSATELA`, `FOTOTEST`, `FOTOJOGO` |
| `fluxo` | O título, o menu, as opções e o carregamento ED1/ED2 (21/11): as opções VOZ, CAMERA (inverter) e SENSIBILIDADE; EF62: o reset L1+L2+R1+R2+START+SELECT volta ao título. | `ps2.opcoes`, `ps2.salvar`, `ps2.carregar` | ⚙ Projeto (o menu) | `FLUXOTEST`, `FLUXOJOGO`, `FLUXOOPCOES`, `RESETTEST` |

## 5. Personagens, salas e jogo — `TESTE_SPAWN_COLISAO_IK`, `TESTE_ATORES_ANIMADOS`, `TESTE_CINEMATICAS`, `TESTE_MUNDO_DO_JOGO`, `TESTE_ROBO_QA`, `TESTE_MATEMATICA_GEOMETRIA_ALINHADA`, `TESTE_FILME3D_TEMPO_REAL`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `jogador` | O corpo do jogador: andar, pular, colidir; a velocidade de andar ou correr (DT-193: de 0 a 6 m/s); o degrau subido andando (R3: de 0 a 0,5 m, recusado sob um teto baixo) | `ps2.jogador`, `ps2.teleportar`, `ps2.velocidade`, `ps2.degrau` | — | `JOGADORTEST`, `DEGRAUTEST`, `QUINATEST` (o círculo contorna a quina da caixa e desliza na parede, F22) |
| `rosto` | O rosto do jogador (N22): o piscar sozinho e a expressão devagar, na camada do morph do personagem | `ps2.piscar`, `ps2.expressao` | — | `ROSTOTEST` |
| `personagem` | O personagem animado do jogador (o boneco ou o importado), com as formas (morph, DT-102); a mistura dos clipes por velocidade e direção e a inclinação nas curvas (item 52d); a paleta por faixas (item 53f: a CLUT de cada variação na VRAM; no ps2gl a textura refeita com a CLUT da variação, DT-234); as pontas do cabelo recortadas pelo alfa da paleta (DT-230: o teste de alfa no desenho do jogador e dos atores); um clipe pelo nome por cima do estado (DT-313) | `ps2.morph`, `ps2.morph_pesos`, `ps2.morphs`, `ps2.paleta`, `ps2.clipe`, `ps2.clipe_parar`, `ps2.clipe_tocando` (P28: `ps2.clipe(nome, laco, "tronco" | "pernas")`, a máscara por osso; o clipe sem laço que anda move o jogador, o root motion) | ⚙ Projeto (o personagem); 🧱 Modelos 3D → 🧍 Editor de personagem | `ANIMTEST`, `IKJOGO`, `MORPHJOGO`, `MISTURATEST`, `CLIPETEST`, `MASCARATEST`, `RAIZTEST`, `PALETATELA`, `CABELOTELA`, `DEDOSJOGO` (os dedos animados do editor, DT-236) |
| `mundo` (o robô de QA, item 52a) | O robô que anda sozinho (o `teste/robo.lua`, depois do percurso do FPS): aperta o direcional, confere o jogador contra as caixas (atravessou, dentro, caiu), as entidades e as portas, e anota o tempo de cada ponto | `ps2.robo_botoes`, `ps2.robo_conferir`, `ps2.robo_entidades`, `ps2.robo_portas`, `ps2.robo_porta` | 🗺 Mundo → 🏠 Cena (🤖 Robô de QA: o mapa de calor do `cache/robo_qa.txt`) | `ROBOTEST` (o detector) |
| `fantasma` | F62: a fita de posições do fantasma do contra o tempo (uma chave a cada 8 quadros, a posição e o giro interpolados); o `mundo.c` grava o jogador e desenha o boneco do fantasma (a pose do jogador no lugar e no giro da fita, misturado pela metade e sem gravar o Z; só com o skin pela VU1) | `ps2.fantasma` | — | `FANTASMATEST`; a fita e os desenhos na rodada do robô. F63: as câmeras de TV do replay (`Fantasma_TvEscolher`, a mais perto; `Fantasma_TvFov`, 75° até 3 m e 25° de 24 m em diante), o `mundo.c` troca a câmera e a escala da projeção tocando a fita (`ps2.fantasma_tv`); o `FANTASMATVTEST` (no emulador e no PC) |
| `pedacos` | F59: os pedaços dos objetos que quebram (o `pedacos.c` do PS1 em float): 96 no vetor fixo (o mais velho é reciclado), a gravidade, o quique com metade da velocidade, o atrito e o dormir parado; o vidro some em 5 s (300 quadros). No jogo (08/12): `Mundo_ObjetoQuebrar`/`ps2.quebrar` esconde o objeto (sai das caixas) e solta 8 cacos (`Pedacos_Quebrar`, a cor média e 1/3 do raio), que o `Particulas_Passo` anda (`Pedacos_Quadro`) e põe no fim da lista das partículas (vu1 e ee). F60 (08/12): `Pedacos_SoltarMembro` (o membro solto do jogador, pelo `Mundo_JogadorMembro`/`ps2.soltar_membro`, que esconde os triângulos do osso no `personagem.c` e no skin da VU1); o `MEMBROPS2TEST` (`Personagem_TesteMembro`); o `PEDACOSTEST` no emulador e no PC (`host_c`, `ps2_logica`) |
| `cascas` (no `mundo.c`) | F39: as cascas (pelos e grama) dos objetos postos: a malha repetida em até 8 cascas pela normal na montagem, o S/T plano pelo eixo maior da normal, a textura de ruído 128 x 128 em 8 bits com uma CLUT por casca (o cinza clareando, o alfa = o índice / 2) e o teste "alfa maior que" subindo por casca; o vento desloca as de fora pela matriz. Só na VU1. `ps2.cascas`; o `CASCASTEST` lê a casca do meio da tela (40 a 60% dos pixels) |
| tela dividida (no `mundo.c`) | F51: o `Mundo_Desenhar` faz o 3D duas vezes no mesmo quadro (a cadeia da VIF1 é uma só): a metade de cima com a câmera do jogo e a de baixo com a 2ª câmera do Lua, cada uma com o SCISSOR dela (0..221 e 226..447, inclusivos) e o centro da projeção deslocado um quarto da altura; a limpeza, o relógio da água, a fita do fantasma e o começo da cadeia uma vez; o HUD e os efeitos de tela uma vez, na tela toda. O LOD desce um nível. Só na VU1. `ps2.tela_dividida`; o robô liga na sala_b (2 vistas no quadro e o PERCURSO) |
| `ragdoll` | F61: o corpo mole (6 pontos com Verlet, as hastes pela VU0 em modo macro, o chão; os ossos do ator seguem os pontos pelo mapa osso → haste, as mãos pelo nome) | `ps2.ragdoll` | — | `RAGDOLLTEST` |
| `enigma` | F50: o cofre de mostrador e a grade de tubos com a busca em largura (a lógica do PS1) | `ps2.cofre`, `ps2.cofre_girar`, `ps2.cofre_confirmar`, `ps2.cofre_valor`, `ps2.tubos`, `ps2.tubos_girar`, `ps2.tubos_casa`, `ps2.tubos_ligado` | — | `ENIGMATEST` |
| `ik`, `ik_rampa` | O IK dos pés e o "olhar para" | `ps2.olhar`, `ps2.olhar_parar` | — | `IKTEST`, `IKRAMPA`, `IKSPRTEST` |
| `filme_mat` | A matemática do Filme 3D (item 54a), igual à do Studio (`Filme3dMatematica.cs`): o SLERP pelo caminho curto, a grade de 59,94/50 Hz pelas amostras do áudio, o Verlet com passo fixo e limite (cabelo, roupa) e o centro de massa pela tabela de Dempster (Winter 2009, Tabela 4.1) | — | (a aba 🎬 Filme 3D vem no 54c) | `FILMEMAT` |
| `filme3d`, `filme3d_ia` (gerado) | O Filme 3D em tempo real (item 54d): o filme no jogador (o clipe `f3d_nome` no lugar do clipe do estado, os pesos do rosto, a câmera do filme pela âncora, o áudio `VOZ/F3Dnn.VAG` em fluxo), no tempo da TV (um quadro do filme a cada 2 VSyncs: 29,97 por segundo); a marca "filme" da cena cinematográfica | `ps2.filme`, `ps2.filme_tocando`, `ps2.filme_parar` | 🗺 Mundo → 🎬 Filme 3D | `FILME3DTEST`, `FILMEJOGO` |
| `ator` | Os atores animados (inimigos e NPCs com esqueleto); a troca suave de clipe na troca de estado (item 52d); as variações de cor de cada ator pela CLUT (item 53f); o IK dos pés do ator com 2 pernas (DT-164: o jogador remoto sempre, os outros quando o jogo liga; só quem aparece na tela); no desenho pelo ps2gl, a textura de cada tipo e variação de cor (DT-310) | `ps2.entidade_ator`, `ps2.hitbox_osso`, `ps2.atores`, `ps2.entidade_paleta`, `ps2.entidade_ik`, `ps2.atores_ik` | 🧱 Modelos 3D → 📦 Modelos (atores); 🧍 Editor de personagem | `ATORTEST`, `ATORJOGO`, `PALETAJOGO`, `ATORIK`, `GLATORTEX`, `ATORSONSTEST` (os sons nos quadros do clipe, F7) |
| `entidade` | NPC, mob e chefe com as hitboxes; o `"remoto"` (um outro jogador sem a rede, posto pelo jogo: o percurso do FPS com os remotos, DT-164); o filme da aba Filme 3D tocando num ator (DT-330); a percepção (a parede tapa a visão, o som atrai; o porte do AISENSE do PS1) | `ps2.entidade`, `ps2.entidade_config`, `ps2.entidade_info`, `ps2.entidade_apagar`, `ps2.entidade_mover`, `ps2.patrulha`, `ps2.hitbox`, `ps2.dano`, `ps2.acertar`, `ps2.entidade_filme`, `ps2.entidade_filme_tocando`, `ps2.visao_paredes`, `ps2.ouvir`, `ps2.entidades_longe` (P28: além de 48 m a entidade para), `ps2.tiro` (RV2, 08/12: o tiro pela linha do laser, `Ent_Raio`: o raio contra as hitboxes dos vivos, a 1ª atingida leva o dano x o multiplicador; o laser para nela) | 👾 Spawns | `ENTIDADETEST`, `ENTFILMETEST`, `AISENSETEST`, `ENTLONGETEST`, `COMPANHEIROTEST`, `IAFAIXASTEST`, `VAGASTEST`, `RAIOENTTEST` |
| `multidao` | A multidão (U2): até MULT_MAX NPCs leves num vetor fixo, andando por um laço de pontos pelas faixas da IA; os 32 mais perto viram entidades de desenho e o Mult_Promover põe um como entidade de verdade | `ps2.multidao`, `ps2.multidao_info`, `ps2.multidao_promover`, `ps2.multidao_limpar` | — | `MULTIDAOTEST` |
| `campo` | O campo de direções (o caminho até o jogador); no jogo a busca anda aos pedaços (`Campo_Passo`, ~4 quadros) num 2º campo e os inimigos seguem o pronto até ela acabar, e as paredes só olham as células perto de cada caixa (DT-202: as duas coisas custavam até 4 ms num quadro) | `ps2.campo` | — | `CAMPOTEST` |
| `octree` | A colisão por octree | — | — | `OCTREETEST` |
| `spawn` | Os spawns (quando e onde nascem) | `ps2.spawn`, `ps2.spawn_info`, `ps2.spawns_limpar` | 👾 Spawns | `SPAWNTEST` |
| `sala` | As salas e as portas com o fade; a folha da porta gira 90 graus na troca (M7) | `ps2.ir_para`, `ps2.porta`, `ps2.porta_trancada`, `ps2.porta_modelo`, `ps2.sala_atual` | 🏠 Cena (as salas e as portas; a porta solta na parede recorta o vão, item 52c; 🚪 Folha da porta e 🔐 Cadeado, M7) | `SALATEST`, `SALACICLO`, `PORTAPASSA`, `PORTAGIRO` |
| `camera` | As câmeras por zona e em trilho; a que segue com o amortecimento, o olhar adiante, o braço que encosta na parede, o tremor por trauma e a câmera solta do modo foto (item 52d); a primeira pessoa (HE18: os olhos do jogador, a mira pelo analógico direito com inércia, o jogador e a sombra escondidos); a câmera sobre o ombro (RV1, 08/12: `ps2.camera_modo("ombro", distancia, altura, lado)`, a mira pelo analógico direito, o braço encolhe na parede sem mudar a mira) e o laser da mira (a linha do cano até onde a câmera aponta, parando no 1º colisor do mundo; ainda não para nas entidades) | `ps2.camera_fixa`, `ps2.camera_trilho`, `ps2.camera_limpar`, `ps2.camera_suave`, `ps2.camera_parede`, `ps2.tremor`, `ps2.camera_modo`, `ps2.laser`, `ps2.laser_ponto` | — | `CAMERATEST`, `SUAVETEST`, `BRACOTEST`, `PRIMEIRATEST`, `OMBROTEST` |
| `fundo` (HE17) | O fundo pré-renderizado com câmera fixa: o `.FND` (a imagem de 640x448 em 256 cores, o Z e a câmera) na zona da câmera; a imagem na VRAM e o Z subido a cada quadro no lugar da limpeza | `ps2.fundo` | `ps1cli ps2 fundo` (`Ps2Fundo.cs`, o Blender) | `FUNDOTEST`, `FundoTests` |
| `ceu` (HE8) | O céu da sala: o `.CEU` (6 faces de 32, 64 ou 128 px em 256 cores) num cubo centrado na câmera, desenhado logo depois da limpeza, sem gravar o Z e sem neblina; a VRAM das faces pedida uma vez (até 102 KB) | `ps2.ceu` | `ps1cli ps2 ceu` (`Ps2Ceu.cs`) | `CEUTEST`, `CeuTests`, `CEUVIVOTEST` (o céu próprio: o degradê, as nuvens no vento e o céu fechado pela chuva, N3) |
| `marcas` | As marcas do mundo (no cartão) | `ps2.marca`, `ps2.marcas_salvar`, `ps2.marcas_zerar` | — | `MARCASTEST` |
| `inventario` | O inventário (no cartão) | `ps2.inventario`, `ps2.inventario_adicionar`, `ps2.inventario_remover`, `ps2.inventario_qtd`, `ps2.inventario_limpar`, `ps2.inventario_salvar`, `ps2.inventario_carregar`; F49: `ps2.receita`, `ps2.receitas_limpar`, `ps2.combinar`, `ps2.revelar` | — | `INVTEST`, `COMBINATEST` |
| `cinematica` | As cenas de cinema | `ps2.cinematica`, `ps2.cinematica_tocando`, `ps2.cinematica_pular` | 🎬 Cinemáticas | `CINEMATEST`, `CINEJOGO` |

## 5b. O mundo que se mexe (o bloco MV, 28/11) — `TESTE_MUNDO_QUE_SE_MEXE`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `veiculo` (MV1) | O veículo, só a lógica: o corpo rígido em 4 rodas por raio e mola (o chão empurra pela normal), o pneu pela tabela de deriva no círculo de atrito, o motor pela curva de torque com as marchas e a troca automática, o freio, o freio de mão (a traseira travada desliza) e o ar; os 8 cantos do corpo contra o chão e as caixas do mundo por impulso (capotar, ficar de teto, o `Veiculo_Desvirar`) e o dano pelo impulso da batida acima do limiar. Os números são do jogo (`VeiculoParams`); a engine não traz carro. MV2: a porta do motorista (`Veiculo_PodeEntrar`, `Veiculo_Saida`), o DualShock no carro (`Veiculo_DoControle`: R2, L2 e a ré, R1, o analógico) e o yaw da câmera que segue (`Veiculo_CameraYaw`, para o `Camera_Calcular`) | — (o MV9) | — | `VEICULOTEST`, `VEICULOBATIDA`, `VEICULOENTRA` |
| `transito` (MV4) | O trânsito da IA, só a lógica: lê o `RUA1` do `Ps2Malha` no lugar (as faixas, as ligações e os semáforos prontos), cada carro um ponto na faixa com a distância do da frente pelo IDM (Treiber 2000), o semáforo de 2 fases (o amarelo para quem consegue frear) e a curva que desfaz o salto entre as faixas; vagas fixas (`TRANSITO_MAX`). MV4b: um carro por vez no cruzamento sem semáforo (a reserva), os obstáculos em círculo (a troca para a faixa ao lado ou a parada atrás) e o `Transito_Povoar` (some longe, nasce no anel fora da vista). MV7: as zonas do jogo com os carros e as pessoas por hora (`Transito_Zonas`, `Transito_Orcamento`), o povoar que esvazia fora da vista quando o orçamento cai e o `Transito_Ticks` (o EE do passo) | — (o MV9) | — | `TRANSITOTEST`, `TRANSITOCRUZA`, `TRANSITOORC` |
| `entidade` + `campo` + `script_mundo` (MV6) | A IA de quem se mexe sobre a máquina de estados das entidades: o cone da visão (`Ent_Cone`, só para achar), fugir com pouca vida (`Ent_Fuga`, `EST_FUGIR`), procurar onde o jogador sumiu ou o som (`EST_PROCURAR`) pelo caminho do A* da grade do campo (`Campo_Caminho`, com orçamento de células, sem mexer no campo de direções) e o Lua `ps2.ia.*` (cone, fuga, ouvir, estado; a subtabela registrada no `script_mundo.c`) | `ps2.ia.*` | — | `ENTIA` |
| `script_mundo` (MV9) | O Lua do mundo que se mexe, em subtabelas da `ps2` registradas aqui: `ps2.veiculo.*` (criar com todos os números do jogo, dirigir pelo DualShock, passo, info, desvirar, pode_entrar, saida, camera_yaw; 4 vagas) e `ps2.transito.*` (malha do RUA1, params do IDM, zonas por hora, passo, carro, quantos, us) | `ps2.veiculo.*`, `ps2.transito.*` | — | `LUAMUNDO` |

## 6. Som e música — `TESTE_SPU2_VOZES_REVERB`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `som` | Os efeitos (ADPCM na SPU2) e o fluxo de PCM | `ps2.som`, `ps2.som_id` | 🔊 Som → 💥 Efeitos e ambiente | `SOMTEST`, `SOMLOAD`, `SPU2CHEIO`, `PRIOSOMTEST` (F33: a voz roubada pela prioridade), `DOPPLERTEST` (o Doppler pela voz, DT-482) |
| `som3d` | O som pelo lugar (volume e lado pela câmera); o som atrás da parede: até 4 raios por quadro da câmera até o som contra as caixas (pela octree, `Mundo_Linha`), 40% do volume, e nos pontos de ambiente também o passa-baixa (item 52b) | `ps2.som3d`, `ps2.som_mover` | — | `SOM3DTEST`, `SOM3DJOGO`, `OCLUSAOSOM`, `ABAFADOSOM` (a cópia abafada do som 3D, DT-181) |
| `reverb` | O eco da sala; sem o `ps2.reverb` no `entrar_sala`, o automático pelo volume das caixas da sala (item 52b) | `ps2.reverb` | 🏠 Cena | `REVERBTEST`, `REVERBAUTO` |
| `boca`, `boca_ia` (gerado) | O lip-sync das falas (item 52b): a tabela de visemas a 15 por segundo, feita no build (`Ps2Projeto.GerarBoca`), segue as amostras da voz tocadas (ou os quadros do som); o osso da mandíbula de quem fala gira (um ator ou o jogador, DT-180: o osso dele vem do Studio no `PersIa.mandibula1`) | `ps2.falante` (`"jogador"` também), `ps2.boca` | 🤖 Criar com IA (as falas); 🧍 Editor de personagem (a mandíbula) | `BOCATEST`, `BOCAJOGO` |
| `voz` | As falas longas do disco em fluxo ED2 (21/11): o volume geral da voz (`Voz_VolumeGeral`). | `ps2.voz`, `ps2.voz_parar`, `ps2.voz_tocando` | — | `VOZTEST`, `VOZDISCO` |
| `musica` | A música: MIDI com SoundFont e as faixas | `ps2.musica`, `ps2.musica_parar`, `ps2.musica_atual`, `ps2.musica_faixas` | 🔊 Som → 🎵 Música | `MUSICATEST`, `MUSICAFAIXA`, `MUSICA`, `MUSICACAMADAS`, `MUSICACOMPASSO` |
| `musica_audio` | As faixas em áudio (Vorbis) | — | 🔊 Som → 🎵 Música (a IA) | `MUSICAUDIO` |
| `musica_combate` | A música de combate automática (item 50g): a faixa de combate da sala entra quando um inimigo persegue e a de antes volta com o fade | `ps2.musica_combate`, `ps2.em_combate` | 📜 Lógica (Lua) | `MUSICACOMBATE` |
| `ambiente` | Os sons de ambiente por zona e por ponto | `ps2.ambiente`, `ps2.ambiente_ponto`, `ps2.ambiente_apagar`, `ps2.ambientes_limpar` | 🗺 Mundo → 🏠 Cena; 🔊 Som → 💥 Efeitos e ambiente | `AMBTEST`, `AMBJOGO` |

## 7. Vídeo — `TESTE_IPU_MPEG_FLUXO`, `TESTE_ENTRADA_E_VIDEO`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `mpeg` (+ `libmpeg/`) | O vídeo MPEG pelo IPU; a imagem parada na VRAM da abertura em fases (`Mpeg_ImagemAbrir`/`Desenhar`) | — | ⚙ Projeto → 💿 Disco, menu e texto (a intro) | `MPEGTEST`, `MPEGGRANDE`, `INTRO`, `MPEGFLUXO` |
| `demo` | O modo demonstração: o título parado pelos segundos do `"demonstracao"` toca a fita `DEMO.BIN` do disco (o `Fita_Demo` do `fita.c`); um botão ou o fim dela volta ao título pelo reinício do programa (o `LoadExecPS2` com o argumento `titulo`, que pula a abertura e a intro; o registro continua) (o M12 do porte do PS1) | — | ▶ Jogar (a fita) | `DEMOTEST`; a rodada "demonstracao pelo disco", `DEMO` |
| `abertura` (+ `abertura_ia.c`, gerado) | A abertura em fases antes da intro: a cor, a imagem de `assets/telas`, o aparecer, o ficar e o sumir pela curva (o M12 do porte do PS1; o `"abertura"` do `ps2projeto.json`, lido pelo `Ps2Abertura` do Core) | — | — (no `ps2projeto.json`) | `ABERTURATEST` |
| `video` | O vídeo Theora no EE | — | ⚙ Projeto (o formato da intro) | `VIDEOTEST` |
| `video_intro` (gerado), `tela_video` | A intro do projeto e os vídeos de `assets/videos` | `ps2.video` | ⚙ Projeto → 💿 Disco, menu e texto | `INTRO`, `VIDEOLUA` |
| `main` (o modo de vídeo) | 480i/480p e a tela larga 16:9 | — | ⚙ Projeto (o vídeo) | `VIDEOMODO`, `TELALARGA` |
| `som_video`, `ogg_leitor` | O som dos vídeos (Vorbis) | — | — | `VIDEOSOM` |

## 8. Entrada, cartão e fita — `TESTE_ENTRADA_E_VIDEO`, `TESTE_CARTAO_ICONE`, `TESTE_LUA_GC_RECARGA`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `controle` | O DualShock 2: pressão, analógicos e vibração; a troca de botões e a pausa quando o controle sai (07/11) | `ps2.botao`, `ps2.pressao`, `ps2.analogico`, `ps2.vibrar`, `ps2.trocar_botao`, `ps2.botoes_padrao` | — | `PADTEST`, `CONTROLE`, `CONTROLETEST`, `REMAPTEST`, `PADSOLTOTEST` |
| `usb` | O teclado e o mouse USB | `ps2.tecla`, `ps2.mouse` | — | `USBTEST` |
| `cartao` | O cartão de memória e o ícone do save EF3 (21/11): a frase de cada erro (`Cartao_Mensagem`), devolvida pelo `ps2.salvar`/`ps2.carregar` e mostrada na legenda. | `ps2.salvar`, `ps2.carregar` | ▶ Testar e lançar → 💿 Disco, capa e saves | `CARTAOTEST`, `CARTAOPC`, `SAVEICONE`, `CARTAOABTEST` |
| `fita` | Gravar e repetir uma partida | `ps2.fita_modo`, `ps2.fita_parar` | ▶ Jogar (⏺ e 🔁) | `FITATEST`, `FITAGRAVOU`, `REPLAYTEST` |

## 9. Script — `TESTE_LUA_GC_RECARGA`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `script` (+ `script_jogo`, gerado) | O Lua 5.4: a tabela `ps2`, o `iniciar`/`quadro`/`entrar_sala` e a recarga (o L3 + R3 também troca as texturas e o microprograma do `host:`, DT-103) | `ps2.log`, `ps2.quadro`, `ps2.foto` e o resto da tabela | 📜 Lógica (Lua) | `LUATEST`, `LUAJOGO`, `LUAQUADRO`, `RECARGATEST`, `RECARGA` |

## 9b. Lutadores (item 55, o Mesh Depth) — `TESTE_SPAWN_COLISAO_IK`, `TESTE_ENTRADA_E_VIDEO`, `TESTE_LUA_GC_RECARGA`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `lutador` | De 2 a 4 lutadores pelos botões de cada um (a porta 1 e a 2, ou o multitap pelo libmtap no `MULTITAP=sim`); o corpo de ator numa entidade `ENT_LUTADOR`; a física em ponto fixo (mm, mm/quadro), as plataformas de mão única e os limites da arena; o clipe no quadro exato, o hitstop, o virar sem misturar; a soma do estado (a fita grava os botões dos 4) | `ps2.lutadores`, `ps2.lutador_corpo`, `ps2.lutador_botoes`, `ps2.lutador_por_botoes`, `ps2.lutador_pos`, `ps2.lutador_vel`, `ps2.lutador_empurrar`, `ps2.lutador_lado`, `ps2.lutador_fisica`, `ps2.lutador_hitstop`, `ps2.lutador_clipe`, `ps2.lutador_quadro`, `ps2.lutador_hitbox_osso`, `ps2.lutador_hitbox`, `ps2.lutador_estado`, `ps2.lutadores_soma`, `ps2.lutador_portas`, `ps2.arena`, `ps2.plataforma`, `ps2.plataformas_limpar`, `ps2.chao_em`, `ps2.plano`, `ps2.lutadores_tela` | ⚙ Projeto (`multitap`) | `LUTADORTEST` (o gate refaz a conta em Python), `LUTAPITEST` (E4: o golpe no quadro exato, a hitbox no osso, o hitstop, o virar, o empurrão), `MULTITAP` (no build `MULTITAP=sim`); o `ps2.lutador_hitbox` com o estado (DT-224: a esfera onde estaria naquele clipe e quadro, sem mexer no corpo) e o `MESH OSSOS` do Mesh Depth |
| `script_luta` | A parte da tabela `ps2` dos lutadores e dos dados | `ps2.dados`, `ps2.relogio`, `ps2.us` | 📜 Lógica (Lua) | — |
| `luta_rede` | A luta pela rede (E8): os botões de cada quadro (o RP_BOTOES com os 8 últimos), o atraso de 2 quadros, a previsão, o quadro para onde voltar (o rollback do script, até 8 quadros), a espera e as somas a cada 30 quadros; a rede de mentira do teste | `ps2.luta_rede`, `ps2.luta_meu`, `ps2.luta_local`, `ps2.luta_pode`, `ps2.luta_entradas`, `ps2.luta_rodou`, `ps2.luta_rodado`, `ps2.luta_volta`, `ps2.luta_final`, `ps2.luta_soma`, `ps2.luta_info`, `ps2.luta_teste`, `ps2.luta_trocar`, `ps2.luta_numeros` | 🌐 Rede & Jogo Online | o `MESH REDELUTA` do Mesh Depth (a rodada do gate) |
| `mundo` (o visual de anime, E1) | A luz em faixas (as entradas CorCel, TexCel e SkinCel da VU1) por ator, objeto e jogador; o contorno dos atores (DT-225: o casco inflado pela normal sem as faces da frente, pela entrada SkinCasco da VU1 e pelo `Recorte_Descarte` do EE, com as linhas de dentro; também na tela de 16 bits; as faixas também pelo recorte do EE, `Luz_CoresCel`) | `ps2.cel`, `ps2.cel_faixas`, `ps2.contorno` | — | `CELVU`, `VU1CASCO`, `CONTORNOTELA`, `CONTORNOTEST` |
| `camera` (a da luta, E2) | A câmera lateral do 2.5D que enquadra os lutadores (a distância pelo espalhamento deles, entre os limites) | `ps2.camera_luta` | — | `CAMERALUTA` |
| `dados` | Os arquivos da pasta `dados/` do projeto: no ELF (`dados_ia.c`) ou no disco (`DADOS/`) | `ps2.dados` | — | `DADOSTEST` |
| `param_ia` | CP1: os parâmetros do jogo (`parametros.json`) no ELF; o `jogador.c` lê e troca a gravidade, o degrau, o pulo, a velocidade e o fôlego na entrada de cada sala | — | — | `PARAMTEST` |

## O mapa da memória (DT-105)

O 2.2 do documento mestre pedia o código em 0x00100000–0x004FFFFF e a Level Arena em 0x00500000. Não cabe: o ELF do Farol,
com os objetos e os sons embutidos, já tem 6,5 MB de código e dados; o heap do newlib tem de começar no `_end` (o `crt0` do
ps2sdk chama o `SetupHeap(_end, _heap_size)`) e guardar os 2 pacotes do quadro (2 x 5,3 MB) e o PACOTE.BIN, mais que as
zonas de 8 + 4 MB do documento. O mapa ajustado (o `linkfile` da engine, conferido na hora de montar o ELF com `ASSERT` e no
jogo pelo `MAPATEST`):

| Endereço | O quê |
|---|---|
| `0x00000000`–`0x000FFFFF` | O kernel do EE (a BIOS) |
| `0x00100000`–`_end` | O ELF: o código, os dados (com os assets embutidos, fora do build do disco) e o bss pequeno (~1,8 MB) |
| `_end`–`0x015F7FFF` | O heap do newlib (os pacotes do quadro, o packet2, o som, o vídeo, o PACOTE.BIN), limitado pelo `_heap_size = 0x015F8000 - _end`: o `sbrk` recusa passar dele |
| `0x015F8000`–`0x01FDFFFF` | A arena do nível: os vetores grandes do mundo (as saídas do recorte, os objetos, o terreno, o jogador), o `Mundo`, a memória do Lua e os vetores de teste (marcados com `ARENA_NIVEL` no `mapa.h`; ~10,1 MB de 10,2) |
| `0x01FE0000`–`0x01FFFFFF` | A pilha (os 128 KB do `_stack_size`) |

A arena fica fora dos segmentos do ELF (o carregador não escreve nela) e o `main` a zera no começo. O `MEMPICO` do resumo
mostra quanto do heap o jogo usou (o `sbrk`; o "heap livre" da linha `SALA` é só o que está solto dentro do que o `sbrk` já
deu, e não o que sobra até a arena).

Os 2 pacotes do quadro (DT-143) são o maior gasto do heap. O tamanho vem do projeto: o `"pacoteKb"` do `ps2projeto.json`
(o `PACOTE_KB` do make, o `PS2_PACOTE_KB` da engine); sem ele, o pior caso de todos os limites (`MUNDO_QWORDS`, ~5 MB cada).
O `PACOTE` do boot diz o tamanho; o que passa da parte fixa (`MUNDO_QWORDS_FIXO`: o texto, os efeitos, os cabeçalhos) vira o
orçamento dos vértices do recorte em cada quadro (o `orcamento` da `Saida`, `recorte.h`), dividido pela saída sem textura
(1 qword por vértice) e com textura (2): o triângulo que não cabe fica de fora (`PACOTECHEIO` no registro) em vez de passar
do fim do pacote. `PACOTEPICO` anota cada pico novo (a medida para o `"pacoteKb"`). O pacote nunca fica abaixo do mínimo dos personagens
(`Mundo_PacoteMinimoPersonagens`): o jogador e `"personagensNaTela"` cópias de cada tipo de ator (o `PERSONAGENS` do make;
1 sem ele) inteiros pelo recorte, 2 qwords por vértice com textura e o dobro do recorte, mais a parte fixa. Medido no Farol (18/10, o percurso e o
robô por todas as salas): o pico é ~400 KB (a casa); com `"pacoteKb": 2048` o heap ganha ~6 MB e o pico dele ficou em
~7,8 MB de 13,8 MB.

A arena (10.137 de 10.144 KB) tem o tamanho exato dos vetores fixos: o `Mundo` (1,4 MB), as saídas do recorte (4,2 MB, pelo
pior caso), os objetos (1,9 MB), o Lua (1 MB), o terreno e o jogador (~1 MB) e o rascunho (300 KB). Ela não muda com o
`"pacoteKb"`.

O personagem com esqueleto cortado pela borda da tela (DT-130): com o `"skinNaBorda": "vu1"` do projeto (`SKINBORDA=vu1`,
`-DPS2_SKIN_BORDA_VU1`), o jogador e os atores cuja caixa cruza a borda vão pela VU1 com o skin (o ADC apaga o triângulo
com um vértice fora do volume) e o que está todo fora da tela não passa pelo EE; sem ele, o skin e o recorte exato do EE. Com o
`"vu1recorte"` (DT-300, `SKINBORDA=vu1recorte`, `-DPS2_SKIN_BORDA_RECORTE`), esse triângulo é cortado na VU1 pela entrada
`SkinRecorte` (`Vu1_ObjetoSkinRecorte`, autoteste `SKINRECORTEVU`), mais caro na VU1. O quadro em paralelo (DT-303,
`SOBREPOR=sim`, o padrão `nao`; `quadro.c`/`quadro.h`): o EE monta o quadro seguinte enquanto o anterior desenha; `ps2.sobrepor()`.

## 10. Rede (o jogo online, item 50 e o pedido 52) — `TESTE_REDE_PACOTE_E_ORCAMENTO`, `TESTE_LOBBY_25_SALAS`, `TESTE_REDE_CAOS`, `TESTE_AUDIO_LOBBY_E_LOOP_SALA`

| Módulo | O que faz | Lua | Studio | Autotestes |
|---|---|---|---|---|
| `ps1cli ps2 analisador` (no PC, `Ps2RedeAnalisador`) | Fica entre o jogo e o servidor: conta os pacotes, os tipos, os reenvios e a banda, e simula perda, atraso, ordem trocada, repetidos, bit trocado e banda limitada ([REGRAS_GRAFICOS_CLASSICOS.md](../REGRAS_GRAFICOS_CLASSICOS.md)) | - | - | `Ps2RedeAnalisadorTests` |
| `rede_pacote` | O pacote fixo de 32 bytes (o CRC-32, a sequência, o ack), o canal com os confiáveis reenviados, o de-jitter (a curva de Hermite entre os retratos) e o lote (a troca juntada a cada 3 quadros, num bloco alinhado a 64 bytes); o mesmo formato do servidor do PC (`src/Ps1Engine.Core/Ps2/Rede/Ps2RedePacote.cs`, `ps1cli ps2 servidor`) | — | — | `REDEPACOTE`, `REDECAOS`, `REDELOTE` |
| `rede` | A placa de rede pelo ps2sdk (ps2dev9, netman, smap, o TCP/IP ps2ip-nm no IOP e a ponte ps2ips), ligada só quando o jogo pede; o DHCP ou o IP fixo; reaproveita a rede do ps2link; o cabo desligado (o link do netman); o `REDE.CFG`; o maior bloco livre do IOP antes e depois (o orçamento de 384 KB). No ELF só com `"online": true` (o `REDE=sim`) | — | ⚙ Projeto (`online`) | `REDECFG`, `REDEIOP` (só no build `REDE_TESTE`: a rodada opcional do PCSX2 com rede) |
| `enet_jogo` | O ENet nas partidas (RM4, 23/11/2026): o ENet 1.3 do ps2dev (MIT) sobre a rede do `rede` (os sockets do libcglue pela RPC do IOP; o socket sem espera pelo FIONBIO, porque o O_NONBLOCK do fcntl não vale no lwIP do IOP). Cliente (um servidor) ou servidor (até 4 jogadores), 2 canais (0 confiável e em ordem, 1 rápido), a fila do que chegou (16 KB, mensagens de até 1 KB). Em todo build com `REDE=sim`; sem, `ENETJOGO_SEM_SUPORTE` | `ps2.enet_conectar`, `ps2.enet_servir`, `ps2.enet_estado`, `ps2.enet_mandar`, `ps2.enet_receber`, `ps2.enet_sair` | — | `ENETTEST` (a rodada `https` do gate), o Lua `gate9` |
| `https` | O HTTPS dos jogos (RM1, 23/11/2026): o cliente HTTP/1.1 e HTTPS (TLS 1.2 e 1.3) pelo curl 8.17 e pelo wolfSSL 5.8.2 do ps2dev, sobre a rede do `rede` (o TCP/IP no IOP: o curl passa pelos sockets do libcglue; o DNS pelo `ps2ipc_gethostbyname` do IOP, entregue ao curl pelo CURLOPT_RESOLVE). Sem travar o quadro: o `curl_multi` anda um passo por `Https_Quadro` (sockets sem espera pelo FIONBIO). A hora pelo SNTP antes do primeiro pedido (o console não guarda a data; acerta o relógio do libcglue que o wolfSSL usa). As raízes da Mozilla (`src/raizes_mozilla.pem`, certifi 2026.10.23, MPL-2.0) conferidas dez por quadro. Só no build `HTTPS=sim` (com `REDE=sim`); sem, as funções devolvem `HTTPS_SEM_SUPORTE`. O wolfSSL é GPLv3 | `ps2.rede_ligar`, `ps2.rede_estado`, `ps2.https_pedir`, `ps2.https_estado`, `ps2.https_corpo`, `ps2.https_soltar` (RM2), `ps2.ws_abrir`, `ps2.ws_mandar`, `ps2.ws_receber`, `ps2.ws_fechar` (RM3, o WebSocket ws:// e wss:// pelo curl, no modo só conectar) | a caixa "HTTPS no jogo" da aba 🌐 Rede & Jogo Online (o `"https"` do projeto) | `HTTPSTEST` (a rodada `https` do gate), `HTTPSREDE`, `WSTEST`, o Lua `gate5` a `gate8` |
| `lobby` | O lobby (item 50d): a configuração da rede com o teclado na tela, a lista das salas (3 por página, L1/R1, os filtros), a senha de 4 botões, a sala de espera (o pronto pelo Start, a roda de frases, o item do cartão de cada jogador, DT-163) e o começo da partida; no menu (o JOGAR ONLINE do `fluxo`) e na pausa (o Select) | `ps2.online_lobby`, `ps2.musica_lobby`, `ps2.online_item`, `ps2.online_itens`, `ps2.online_item_modo` | ⚙ Projeto (`online`); 🌐 Rede & Jogo Online (a música do lobby, as falas da roda, o item na sala de espera: texto, 3D ou os dois) | `LOBBYTEST`, `LOBBYREDETEST` (RM5: o DNS, a velocidade da placa e o TESTAR na tela da rede) |
| `online` | A partida (item 50d/50f): o estado do jogador 20 vezes por segundo, os outros como entidades `ENT_REMOTO` (o ator escolhido) pela interpolação, só na mesma sala do mapa; os eventos do jogo; a troca do líder. A música do lobby (entra com o fade, não recomeça na troca de página, sai com o fade quando a sala da partida não tem faixa) e as falas gravadas da roda (`VOZ/RODA1.VAG` a `RODA8.VAG` do disco, pelo `voz`; DT-163) | `ps2.online`, `ps2.online_evento`, `ps2.online_ator`, `ps2.online_sair`, `ps2.online_falas`, `ps2.online_item_modelo` | 🌐 Rede & Jogo Online (🗣 Gravar as falas da roda; `ps1cli ps2 falas-roda`) | `COOPTEST`, `LOBBYMUSICA`, `FALARODA`, `FALARODADISCO`, `ITEM3DTEST` |

## Os arquivos gerados pelo build (`*_ia.c`)

`modelos_ia.c`, `colisoes_ia.c`, `sons_ia.c`, `musica_ia.c`, `atores_ia.c`, `personagem_ia.c`, `terreno_ia.c`, `imagens_ia.c`,
`sprites_ia.c`, `icone_ia.c`, `avisos_ia.c`, `fonte_ps2.c`, `script_jogo.c` e `video_intro.c` saem dos assets e dos
`.json` do projeto em cada build (`ps1cli ps2 build`); o `vazio_ia.c` é o do build do disco.

## A bancada de diagnóstico (P77/P78, `engines/ps2/bancada`, 13/11/2026)

Um programa à parte do jogo (`make` em `engines/ps2/bancada` → `build/BANCADA.ELF`), aberto pela aba Apps do OPL. Usa da engine, sem cópia: `texto.c`, `fonte_ps2.c`, `controle.c`, `gs_leitor.c`, `disco.c`, `usb.c`, `quadro.c` e `icone_ia.c`. Prova: o gate `bancada` (G14).

| Módulo | O que faz | Autotestes |
|---|---|---|
| `bancada` | A tela, o menu dos modos (Rápido, Checkup geral, Escolher; o Geral + deriva espera a temperatura), a fila com o tempo restante (CÍRCULO pula, SELECT cancela salvando o parcial), a confirmação da família, a placa e a série digitadas, o destino do relatório | `BANCADA LAUDOTEST`, `CRCTEST`, `MARCHTEST`, `ORIGEMTEST` |
| `sondas` | Identificação (ROMVER, Mechacon, modelo, i.LINK, PRId, FCR0, CSR do GS), controle (modo, pressão, motores, centro e variação dos analógicos), cartão (os 2 slots e o teste de 16 KB), RDRAM (March C- sem cache na área livre), scratchpad, VRAM do GS (página a página pelo `gs_leitor.c`), leitor (tempo até pronto, busca longa, 3 zonas, dupla leitura com CRC, o modo jogo do OPL) | `BANCADA IDENT`, `CONTROLE`, `CARTAO`, `RDRAM`, `SCRATCHPAD`, `GS`, `LEITOR` |
| `sondas_geral` | O Checkup geral: as memórias das VUs pelo EE (64 bits) e o cálculo da VU0 (o `matrix_multiply`, modo macro) e da FPU em duas execuções; o DEV9 (o retorno do `ps2dev9.irx`) e o USB; o SIF (300 pedidos ao IOP: mínimo, mediana, p95, máximo); a vibração guiada com o 2º controle; o vídeo guiado (barras, grade, cabo) | `BANCADA VU`, `EXPANSAO`, `SIF`, `VIBRACAO`, `VIDEO` |
| `bancada_relatorio` | O relatório no cartão e na pasta grande, sempre em `BANCADA/` (`docs/bancada/FORMATO_RELATORIO.md`), o índice regravado com segurança, o comparativo antes × depois, o HTML | `BANCADA SALVAR`, `SESSAO` |
| `bancada_laudo` + `bancada_base_dados` | O motor de laudo e a base do P75 (os mesmos do PS1) | `LAUDOTEST` |

## A engine 2D do PS2 (item 51e, `engines/ps2/modelo2d`)

Um modelo à parte (o projeto novo de PS2 com o tipo 2D): o núcleo 2D (a regra, a mesma do PS1; cópia de
`engines/nucleo2d`, conferida por teste) e a parte do PS2. Reaproveita da engine 3D, copiados: o `controle.c`, o `fps.c`, o
`texto.c` (sem o Doutor), o `cartao.c` e o `arena.c`. O guia: [../ENGINE_2D.md](../ENGINE_2D.md). Os autotestes vão para o
`host:ps2engine.log` e a rodada "2D: Quatro Mundos (modelo2d)" do gate `ps2` confere todos e o percurso do FPS.

| Arquivo | O que faz | Autotestes |
|---|---|---|
| `engines/ps2/modelo2d/src/nucleo2d.c` | Os 4 gêneros, o mapa e a colisão, as caixas, a câmera, o menu e o save | — |
| `engines/ps2/modelo2d/src/nucleo2d_teste.c` | Os testes do núcleo e o robô que joga as fases | `2DMAPA` … `2DSAVE`, `2DROBO` |
| `engines/ps2/modelo2d/src/tela2d_ps2.c` | O GS (o SPRITE com a textura de 8 bits, em dobro), o audsrv e o save | `2DVRAM`, `2DSOM`, `2DCARTAO` |
| `engines/ps2/modelo2d/src/script2d.c` | O Lua do `jogo.lua` (as funções do 2D estão no `src/script.h` do modelo; são outras que as da engine 3D) | `LUATEST`, `LUAJOGO` |
| `engines/ps2/modelo2d/src/main2d.c` | O laço, o FPS na tela e os autotestes | `2DTELA`, `2DJOGO`, `FPSTEST`, `RESUMO` |
| `engines/ps2/modelo2d/teste/percurso2d.lua` | A rodada do FPS (o gate junta no `jogo.lua`): a câmera pelos pontos da tabela `PERCURSO` | `PERCURSO <fase> x 0 fps pior_ms`, `PERCURSO FIM` |
