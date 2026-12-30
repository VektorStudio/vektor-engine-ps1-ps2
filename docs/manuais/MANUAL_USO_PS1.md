# Vektor Engine — Manual de Uso da Engine (PlayStation 1)

Este guia completo ensina **como criar um jogo inteiro de PlayStation 1 do zero ao CD-ROM final (`.bin/.cue`)** na **Vektor Engine**, mostrando **exatamente onde clicar em cada menu e aba**, **como funciona a esteira de desenvolvimento passo a passo**, o que configurar em cada etapa, como usar IA local opcional multi-hardware (inclusive offline em viagem) e como validar seu projeto no **DuckStation** e no console real.

> **Edições Alpha e Lite:** Este manual vale tanto para o **Studio Alpha** (`PS1VektorStudio.exe`) quanto para o **Studio Lite** (`PS1VektorStudioLite.exe`). Na versão Lite, os projetos novos partem de `templates/starter/` com `LITE_ENGINE=1` e `LITE_HOME`, compilando contra `libvektor_ps1.a` / `libvektor_ps1_final.a` sem expor código-fonte da engine.

---

## 1. Requisitos, Instalação e Barra Superior do Studio

### 1.1 Requisitos no Windows

- **Toolchain PS1:** `mipsel-none-elf-gcc`, **PSn00bSDK**, `make` e **Python 3** (verifique a qualquer momento em **▶ Testar e lançar → 📀 Compilar e gravar o disco → 🔎 Conferir as ferramentas**). Na versão Lite autocontida (`Distribuicao/PS1/`), os utilitários `bin/elf2exe.exe` e `bin/cdrom_master.py` já acompanham a pasta do executável.
- **Emulador:** **DuckStation** (`duckstation-qt-x64-ReleaseLTCG.exe`, recomendado como padrão), Mednafen PSX, PCSX-Redux ou BizHawk TAS.
- **Módulos de IA (opcionais):** O Studio abre e compila jogos normalmente **sem nenhuma IA instalada**. Quando quiser gerar conceitos, texturas, vozes, malhas, músicas ou código por IA, acesse **Editar → ⚙ Configurações... → 🤖 IAs & Hardware** (ou **Ferramentas → 🧠 Módulos e modelos de IA...**).

### 1.2 Anatomia da Barra de Menus e Barra Superior

Na linha superior da janela do PS1 (`MainWindow`), você tem acesso rápido às funções globais:

| Barra / Menu | O que faz e onde clicar | Atalho |
|---|---|---|
| **Menu `Arquivo`** | **✨ Novo projeto PS1...**, **📁 Abrir projeto...**, **📥 Importar modelo 3D (.OBJ / .TMD)...**, **📀 Capa e manual...**, **💾 Saves do cartão...**, **🖌 Pixel art...**, **🎙 Editor de som...**, **💾 Salvar tudo**, **Salvar como...** | `Ctrl+N`, `Ctrl+O`, `Ctrl+S` |
| **Menu `Editar`** | **↶ Desfazer / ↷ Refazer**, **⚙ Configurações...**, **⚖ Regras do jogo...**, **🎛 Parâmetros do jogo e das salas...**, **🔤 A linguagem do código...**, **🏁 O traçado da pista (corrida)...**, **🎨 Aparência (temas)...**, **🔎 Buscar função...** | `Ctrl+Z`, `Ctrl+Y`, `Ctrl+K` |
| **Menu `Ferramentas`** | Os **4 Laboratórios** (`F7` a `F10`), **🎬 Game Director**, **🌐 Janela web**, **🧠 Módulos e modelos de IA...**, **🤖 Criação autônoma**, **⚙ Configurações...** | `F7`–`F10` |
| **Menu `Ajuda`** | **📖 Manual de uso** e **ℹ Sobre a engine (Capacidades, Limitações e Hardware PS1)** | — |
| **Barra de Ações Rápidas** | `💾 Salvar tudo`, `↶ Desfazer`, `↷ Refazer`, selo `✔ Salvo`, seletor de **Emulador** + **🦆 Só abrir**, botão `🧪 Laboratório` e botão verde **`▶ Jogar (F5)`** | `F5` (compila e abre), `F6` (ao vivo) |

> **Dica de produtividade (`Ctrl+K`):** Pressionando `Ctrl+K`, abre a barra **🔎 Buscar função...** — digite qualquer nome ("neblina", "porta", "IA", "vram", "save", "disco") para saltar direto para a aba ou ferramenta sem decorar menus.

---

## 2. A Esteira Completa de Desenvolvimento (Do Zero ao CD `.bin/.cue`)

A coluna esquerda **ETAPAS DO JOGO** foi organizada exatamente na ordem em que um jogo de PS1 nasce, ganha ativos, mundo, som, direção, lógica e testes finais:

1. **Criar / Configurar (`⚙ Projeto`):** Crie o projeto via **Arquivo → ✨ Novo projeto PS1...** escolhendo entre o exemplo completo (*Mansão*) ou o template limpo (*Casa fechada* com início, menu, 2 salas, final e créditos). Valide a BIOS em **📁 Arquivos**, escolha o idioma, ative o emulador em **⚙ Configurações** e defina regras globais (**⚖ Regras do jogo**: lanterna, fôlego, pulo, arma, granulação).
2. **Produzir Modelos e Texturas (`🧱 Modelos`):** Modele o jogador/inimigos por peças no **🧍 Editor de personagem**, desenhe texturas `4/8-bit` em **🖌 Pixel art**, crie sprites em **🎭 Sprites**, inspecione `.TMD`/`.TOD` no **🎨 Ateliê de Ativos** ou gere rascunhos pela **🤖 Criar com IA**.
3. **Montar Salas, Iluminação e Fluxo Espacial (`🗺 Mundo`):** Coloque objetos no **🎮 Viewport 3D**, acione **🎯 Ação do objeto** (portas, chaves, itens, zonas de perigo, inimigos), configure cor da luz/neblina/lanterna em **🌄 Ambientação**, conecte as salas no **🗺 Grafo de Salas** e teste a navegação.
4. **Compor Músicas e Efeitos Sonoros (`🔊 Som`):** Grave ou corte áudio no **🎙 Editor de som**, gerencie sons `.vag` em **🔊 Sons**, monte música por pistas sem peso em CD-DA/MIDI no **🎼 Compositor** ou organize faixas em **🎵 Músicas**.
5. **Dirigir Abertura, Menu, Vídeos e Capa (`🎬 Diretor`):** Monte tela título, menu (*Começar / Continuar / Opções*), créditos e slots do cartão no **🎬 Game Director**, gere/importe fontes em **🔤 Fontes e títulos**, converta vídeos `.STR` em **🎬 Vídeos (FMV)**, edite cutscenes no **🎞 Editor de vídeo** e prepare capa/manual e saves.
6. **Programar Eventos, Comportamento e Controles (`🧠 Lógica`):** Escreva triggers visuais em **🧩 Nós** ou **📜 Scripts**, ajuste patrulha/ataque em **🧠 Comportamento (IA)**, remapeie botões em **🎮 Controles** e edite código avançado em ponto fixo no **📝 Editor C/C++**.
7. **Compilar, Medir e Masterizar o Disco (`▶ Testar e lançar`):** Aperte **`F5`** (`▶ Jogar`) para rodar no DuckStation encaixado observando os **7 gráficos de orçamento**, inspecione memória em **📺 Mapa da VRAM**, use o **🐞 Depurador**, produza um vídeo promocional em **📣 Vitrine** e gere o **Disco de Análise** ou **Disco Final (`output/game.bin` + `output/game.cue`)** em **📀 Compilar e gravar o disco**.

---

## 3. Guia Passo a Passo de Cada Etapa do Studio PS1

### Etapa 1 — `⚙ Projeto`: Estrutura, Conteúdo, BIOS e Regras

Ao entrar em **⚙ Projeto**, você encontra seis sub-abas:

- **📦 Conteúdo:** Mostra todo o inventário ativo do jogo (salas, modelos, personagens, sons, vídeos, scripts) dividido em duas rotas — o que vai para o pacote/disco e a caixa de entrada rápida para arrastar arquivos.
- **📁 Arquivos:** Exibe a árvore de pastas do projeto (`assets/`, `codigo/`, `scripts/`, `projects/<nome>/`), com menu de contexto do botão direito (*Adicionar Ficheiro/Asset*, *Nova Subpasta*, *Abrir no Editor/Viewport*, *Eliminar*). Logo abaixo fica o **Cartão de Auditoria da BIOS Sony**: ele detecta automaticamente imagens de BIOS em `bios/`, **OpenBIOS** embutida ou pasta do DuckStation pelo hash do conteúdo e possui o botão **🦆 Usar no DuckStation** para copiar e configurar a BIOS escolhida automaticamente no emulador.
- **⚙ Configurações:** Atalho direto para abrir a janela modal de Configurações (Emulador, Toolchain, Boot Rápido sem tela Sony, Idioma, IAs & Hardware e Atualização segura da engine).
- **⚖ Regras do jogo:** Ajusta lanterna e sombra dinâmica dela, arma e munição, granulação de filme, velocidades de andar/correr, barra de fôlego, física de pulo e outros finais salvos diretamente em `game_flow.json`.
- **🎨 Aparência:** Escolhe entre os **10 temas de cores do Studio** e avisos flutuantes de conclusão de tarefa.
- **ℹ Sobre e ajuda:** Abre as fichas técnicas de **Capacidades**, **Limitações de Silício**, **Hardware PS1** e o manual completo.

![Etapa Projeto na sub-aba Arquivos mostrando a árvore do projeto e auditoria de BIOS](imagens/ps1_projeto_arquivos.png)

---

### Etapa 2 — `🧱 Modelos`: Personagens Rígidos, IA, Sprites e Ateliê `.TMD`

No PS1, os personagens não usam skinning elástico de vértices — são construídos em **11 peças rígidas hierárquicas** animadas por matriz e quatérnio (`CHARTEST`):

1. **🧍 Editor de personagem:** Monte cabeça, tronco, braços e pernas por peças individuais ou descreva o personagem para ajuste assistido. As peças são gravadas em `characters/` com hierarquia pronta para exportar matrizes Q12 para a GTE.
2. **🤖 Criar com IA:** Pipeline completo em abas para gerar **Conceito/Prompt (Qwen2.5)** → **Imagem 2D (FLUX.1 / SD 1.5)** → **Malha 3D (TripoSR)** → **Voz (Kokoro)** → **Música/Áudio** → **Montagem pronta para o projeto** respeitando automaticamente o orçamento de polígonos do PS1 (`~300–600` triângulos por personagem e textura `4/8-bit`).
3. **🎭 Sprites:** Editor de folhas de quadros para objetos 2D no mundo (estilo *Doom* / *Duke Nukem* sempre voltados para a câmera) ou HUD/interface 2D (`ENGINE_2D.md`).
4. **🖌 Pixel art:** Janela dedicada para desenhar texturas pixel a pixel já restritas às paletas de **16 cores (4 bits)** ou **256 cores (8 bits)** do PS1, com **prévia repetida lado a lado (`tiling`)** para verificar imediatamente se a emenda do piso ou parede não mostra costura visível.
5. **🎨 Ateliê de Ativos:** Três colunas técnicas para inspecionar e converter formatos nativos Sony: **Malhas 3D `.TMD`** (`Magic 0x00000041`, com órbita/zoom/pan 3D interativa usando botão do meio/roda), **Animações `.TOD`** (`Magic 0x00000050`) e **Texturas `.TIM`** / paletas CLUT.

![Editor de personagem em 11 peças rígidas do Studio PS1](imagens/ps1_modelos_personagem.png)

![Esteira de Produção por IA dentro da aba Modelos para geração opcional de assets](imagens/ps1_modelos_ia.png)

![Ateliê de Ativos exibindo inspetor TMD 3D, animações TOD e TIM](imagens/ps1_modelos_atelie.png)

---

### Etapa 3 — `🗺 Mundo`: Viewport 3D, Ações, Ambientação e Grafo de Salas

É aqui que você constrói a geometria espacial do jogo e interliga os cômodos:

- **🎮 Viewport 3D:**
  - **Navegação:** Arraste com o botão direito ou do meio para orbitar; **Roda do mouse** dá zoom; **Shift+Botão do meio** move a câmera (`pan`); **`Shift+A`** adiciona primitivas; **`Tab`** entra/sai do **Modo Edição de malha** (`1` Vértice, `2` Aresta com chanfro `Ctrl+B` / corte em laço `Ctrl+R`, `3` Face); **`Ctrl+Alt+Q`** alterna entre **1 vista** e **4 vistas** (Topo, Frente, Direita e Livre).
  - **Transformação estilo Blender:** Escolha um objeto na lista **Cena (objetos)** à direita e use **G** (Mover), **R** (Girar), **S** (Escalar), **F2** (Renomear) e **X / Delete** (Apagar), ou ajuste valores exatos em metros (**Y para baixo** é a convenção PS1!).
  - **Inspetor de Modelos (à esquerda):** Alterne **Prévia PS1** (resolução `320x240`, cores de 15 bits, Dithering ON/OFF, ordem aproximada da OT), **Luz assada**, cores de wireframe e **Lado único** (`backface culling`).
  - **Barra de Sala e Câmera:** Escolha a sala ativa no topo (`Sala`), clique em **Olhar por ela / Gatilho** para configurar **câmeras fixas por zona** (estilo *Resident Evil*) ou gatilhos de troca de câmera.
  - **🎯 Ação do objeto e 🌄 Ambientação:** Transforme qualquer malha em porta normal/trancada, item coletável, chave, ponto de save (máquina de escrever/memória), inimigo ou zona de perigo; ajuste neblina **GTE `DPCS`** e camadas **fog em imagem** (~54 linhas GPU cada), luz ambiente, luzes pontuais de postes e **Pré-calculo de Oclusão / Luz Assada (`AOTEST`)**.
- **🗺 Grafo de Salas:** Visão visual de todo o mapa em nós conectados! Crie novas salas, ligue portas entre uma sala e outra, configure se uma porta usa **transição sem tela de carregamento** (`SEAMLESS3TEST`), atribua o campo **`disco`** em projetos Multi-CD e garanta que nenhuma sala externa viole a Regra 19 (relevo mínimo `1,5 m`, máximo `24°`).
- **🎬 Filme 3D e 🌄 Céu, mar e luz:** Crie sequências 3D e ajuste o degradê do céu com estrelas (`sky_top`, `sky_mid`), poças com reflexo e clima (`chuva`/`neve`/`relâmpago`).

![Viewport 3D da Vektor Engine PS1 com Inspetor à esquerda, cena no centro e propriedades à direita](imagens/ps1_viewport_principal.png)

![Grafo de Salas mostrando conexões e portas entre os cômodos do jogo](imagens/ps1_mundo_grafo.png)

---

### Etapa 4 — `🔊 Som`: Compositor, Efeitos SPU VAG e CD-DA

Para soar autêntico sem desperdiçar os `512 KB` da Sound RAM da SPU:
- **🔊 Sons:** Adicione, ouça e converta áudios `.wav` em **Sony VAG** (ADPCM 4:1), vendo exatamente o intervalo ocupado entre `0x1800` e `0x60000`, além de opções de som em laço e samplers clássicos (E-mu / Fairlight / Roland).
- **🎵 Músicas:** Gerencie faixas musicais para **CD-DA** (áudio de CD padrão) ou **CD-XA**, sem consumir RAM do sistema.
- **🎼 Compositor:** Piano Roll e gerador de trilhas integrado do Studio — escolha estilo, compassos, tonalidade e edite notas por canal sem precisar de software externo.
- **🎙 Editor de som:** Grave diretamente pelo microfone, corte silêncios, normalize o ganho e exporte pronto como efeito `.vag` para o jogo.

![Compositor de músicas integrado na aba Som do Studio PS1](imagens/ps1_som_compositor.png)

---

### Etapa 5 — `🎬 Diretor`: Game Director, Fontes, FMV e Capa do CD

O **🎬 Game Director** concentra a identidade e a narrativa completa do jogo em **6 sub-abas**:
1. **🎬 Abertura:** Configure a marca do estúdio, tela de aviso de conteúdo e sequência animada inicial.
2. **📺 Menu de título:** Defina arte de fundo, posição do logo, música do título e as opções (*Começar*, *Continuar*, *Opções*).
3. **🗺 Estrutura do jogo:** Fluxograma completo de início → salas/atos → chefe → final.
4. **📜 Créditos:** Editor de créditos rolantes ao concluir o jogo (incluindo atribuições automáticas se usar módulos IA como Stability AI).
5. **💾 Cartão de memória:** Defina o **ícone de `16x16` pixels** e o título em **Shift-JIS** que aparecem na BIOS oficial do PS1 ao gerenciar os saves (**1 bloco de 8 KB** no Memory Card).
6. **🧭 Roteiro:** Valide condições de múltiplos finais, chaves e diálogos principais.

Nas demais sub-abas de **🎬 Diretor**, você encontra **🔤 Fontes e títulos** (atlas de texto nítido sem dithering, `FONTTEST`), **🎬 Vídeos (FMV)** (conversão de `.mp4`/`.avi` para `.STR` MDEC decodificado em hardware), **🎞 Editor de vídeo** (faixas de corte de cutscenes), **📀 Capa e manual** (exporta capa frontal/traseira e encarte para impressão/emulador) e **💾 Saves do cartão** (inspeciona e edita arquivos `.mcr` de Memory Card).

![Game Director na sub-aba Menu de título para configurar a tela inicial do jogo PS1](imagens/ps1_diretor_menu.png)

---

### Etapa 6 — `🧠 Lógica`: Nós Visuais, Scripts, IA e Código C/C++

Você escolhe o nível de controle desejado:
- **🧩 Nós:** Programação visual em grafo de caixas ligadas (*Quando entrar na sala X* → *Se tem a chave Y* → *Tocar som Z e destrancar porta*), gerando automaticamente código C em ponto fixo sem precisar digitar sintaxe!
- **📜 Scripts:** Editor focado nos roteiros de eventos, gatilhos de diálogo e falas de porta.
- **🧠 Comportamento (IA):** Ajuste raio de visão/audição de inimigos, velocidade de patrulha, alcance de ataque, pontos de fuga e caminho (`pathfinding`) entre nós da sala.
- **🎮 Controles:** Mapeie botões do controle Digital/DualShock, ação de correr, mirar, interagir, lanterna e inventário.
- **📝 Editor C/C++:** Acesso direto ao código C da fase em ponto fixo **Q12** (`4096 = 1.0`), com conferência automática de compilação e aviso caso algo proibido (como `float`/`malloc`) apareça no arquivo.

![Editor visual de Scripts por Nós na aba Lógica do PS1](imagens/ps1_logica_nos.png)

---

### Etapa 7 — `▶ Testar e lançar`: Jogar (F5), Ao Vivo (F6), VRAM, Depurador e Disco

Esta é a etapa onde tudo é medido e entregue:
- **▶ Jogar:** Exibe o **DuckStation encaixado dentro do Studio** (ou em janela externa). Clique em **▶ Jogar (`F5`)** para salvar, regerar dados do mundo, compilar `MAIN.EXE` + ISO e iniciar imediatamente. Use **`F6` (Ao Vivo)** para injetar ajustes sem refazer toda a ISO do zero. Na parte inferior, confira em tempo real os **7 medidores de orçamento** (`CPU`, `GPU`, `SPU`, `RAM`, `VRAM`, `DRAM`, `FPS`). Também permite gravar e repetir **fitas de partida** para testes determinísticos de QA.
- **🐞 Depurador:** Conecta-se ao servidor GDB do emulador para inspecionar variáveis Q12, pontos de parada e estado das salas sem recompilar.
- **📀 Compilar e gravar o disco:** Verifica dependências com **🔎 Conferir as ferramentas**, acompanha os 5 passos do pipeline (`BuildPipelineProgressBar`), executa etapas individuais (**1. Compilar C MIPS**, **2. Masterizar ISO 2352B**, **3. Rodar DuckStation**, **💿 Multi-CD: os discos**, **🧪 4. Testar Colisão Q12**) e diferencia **Disco de Análise** (com robô/HUD de FPS para testar no aparelho) do **Disco Final (`output/game.bin` + `.cue`)** pronto para distribuir!
- **📋 Registro e erros:** Filtra logs do compilador `mipsel-none-elf-gcc`, do `cdrom_master.py` e saídas de console `PS1ENGINE:` emitidas durante a execução.
- **📺 Mapa da VRAM:** Visualizador completo da grade `1024x512` mostrando exatamente cada página de textura e paleta CLUT na memória de vídeo.
- **📣 Vitrine & 🧰 Ferramentas do jogo:** Gere vídeos de divulgação e ative ferramentas extras por jogo.

![Aba Jogar (F5) com o painel do emulador e os 7 medidores de orçamento de hardware embaixo](imagens/ps1_jogar_build.png)

![Sub-aba Compilar e gravar o disco mostrando toolchain, pipeline 1-clique e masterização Multi-CD](imagens/ps1_testar_disco.png)

---

### Recursos Avançados do Mundo PS1 (Pré-Render, Céu OoT, Morpha, Poeira 8×32 e BIOS Vektor 32)

#### A. Modelagem Orgânica & Blocos Articulados
No **Viewport 3D** e no menu **+ Adicionar → Blocos Orgânicos**, é possível montar personagens, monstros, animais e cenários combinando cápsulas, membros afináveis, torsos orgânicos, simetria em X/Z, edição por vértice/aresta/face (`Tab`), extrusão (`E`), chanfro (`Ctrl+B`), corte em laço (`Ctrl+R`) e preenchimento suave — sem limitar modelos a cubos duros.

#### B. Fundos Pré-Renderizados `320×240`, Câmera Fixa Editável, Oclusores 3D com Fade & Walkmesh
Inspirado em *Resident Evil* e no **Mercado da Cidade do Castelo de *Ocarina of Time***:
1. Posicione uma **Câmera do jogo** usando **📍 Trazer para vista** / **🎯 Mirar no alvo**, ajuste `FOV` e escolha **📷 Assar fundo 320×240** (gera par de TIMs em 8-bit CLUT ou 15-bit direto em área segura de VRAM).
2. Marque móveis/paredes pintadas à frente do caminho como **Oclusor 3D Pré-Render** (`CollisionMode.OclusorPreRender`): eles não bloqueiam fisicamente nem entram no `.TMD` final, e ao clicar em **Auto-gerar máscaras dos Oclusores 3D** são projetados em recortes da Ordering Table (`fundo_pre.c`) para esconder heróis/NPCs quando passam atrás de barracas, postes e muretas.
3. Arraste o slider **Fade fundo** no painel direito (`0%` a `100%`) e ative **🩻 Raio-X Pré-Render** para revelar em tempo real a geometria 3D verde ocultadora e o walkmesh invisível (`SoArea`, `SoChao`, `ImpedimentoInvisivel`, `EscadaRampaInvisivel`, `ZonaQueda`) configuráveis por sala em `PARAM.BIN` (espaço aberto/fechado, permitir pulo, proteção de borda e altura de dano de queda).

![Mercado Pré-Renderizado com Fade de Painéis e Oclusores 3D Verdes no Studio PS1](imagens/02_mercado_oclusor_prerender_hd.png)

#### C. Interligação de Salas e Céu estilo *Ocarina of Time* (Ciclo 24h)
- **Interligar salas sem corte:** conecte salas pré-renderizadas ou 3D no **🗺 Grafo de Salas** usando **Porta com animação**, **Passagem / Estrada / Caminho (automático)** ou **Corte Pré-Render rápido (automático)** com **Yaw de chegada (`SpawnYaw`)**, **Zona de câmera destino** e validação anti-loop automática.
- **Céu OoT & Ciclo Dia/Noite (`sky_oot.c`):** no painel **🌤 Céu OoT & Ciclo Dia/Noite**, escolha predefinições (*Campo Aberto OoT 24h*, *Pôr do Sol Fixo*, *Noite Estrelada + Lua*, *Amanhecer Suave*), ative **skybox rotativo com nuvens**, **Sol (*Day → Evening* + *lens flare*) & Lua oposta**, estrelas noturnas e sincronização automática de luz direcional/neblina.

#### D. Tentáculos Procedurais Híbridos (Morpha OoT)
Adicione via **+ Adicionar → Tentáculo Procedural** (5 presets: *Água Morpha*, *Monstro*, *Cobra / Cauda*, *Cipó / Planta*, *Chicote / Corrente*). No painel **🐙 Tentáculo Procedural (Morpha)** ajuste segmentos (`6..18`), comprimento, raios base/ponta, amplitude e o slider **Pose alvo/curl** para misturar balanço senoidal em ponto fixo **Q12** com bote/espiral na ponta. Clique em **▶ Animar ao vivo** para testar no Viewport ou **❄ Congelar malha** para gravar estático; mesmo sem congelar, os tentáculos são exportados para o `world_rooms_data.c` e animados em tempo real no PS1 via `tentaculo.c`!

![Tentáculo Procedural estilo Morpha editável no Viewport 3D do PS1 Engine Studio](imagens/01_morpha_tentaculos_hd.png)

#### E. Poeira Flipbook `8×(32×32)` (Epona OoT) & Tela de BIOS VEKTOR 32
- **Poeira 8×(`32×32`) (`impact.c`):** atlas **4-bit CLUT `256×32`** (`VRAM (960, 64)`) onde o **quadro 0** é mais denso/opaco (reservado para impactos pesados) e a poeira de corrida/montaria começa no **quadro 1 (`1..7`)**. No inspetor da sala (**💨 Poeira & Partículas 8×(32×32)**) visualize a tira dos 8 quadros ao vivo, ligue **Destacar poeira em magenta (debug)**, emita no Viewport ou exporte o atlas PNG `256×32`.
- **Tela de Boot `VEKTOR 32 Open System BIOS` (`bios_boot.c`):** ao ligar o jogo sem BIOS comercial da Sony (ou em `OpenBIOS`), o console exibe imediatamente uma tela de boot limpa com emblema prismático 3D em Gouraud, ZERO nomes ou marcas da Sony e barra de progresso ao vivo enquanto CD 2x, índice `CDINDEX.BIN`, texturas e SPU inicializam — eliminando telas pretas no arranque.

![Poeira 8x(32x32) Epona com Tira dos 8 Quadros e Debug Magenta sob Céu OoT no PS1 Engine Studio](imagens/03_poeira_epona_8x32_hd.png)

---

## 4. Módulos Opcionais de IA Multi-Hardware, Viagem e Hugging Face

Pensado para quem desenvolve tanto em um workstation potente com GPU dedicada quanto **viajando com notebook só na CPU**:

### 4.1 Perfis de Hardware (`Editar → ⚙ Configurações → 🤖 IAs & Hardware`)

O `IaHardwareDetector` identifica automaticamente núcleos da CPU, RAM livre e GPUs **NVIDIA (CUDA)**, **AMD (ROCm)** ou **Vulkan** e permite escolher entre 5 perfis em **Perfil preferido de execução**:
- **Automático (recomendado):** Seleciona NVIDIA CUDA → AMD ROCm → GPU Vulkan → CPU conforme o PC atual.
- **Só CPU (Notebook leve / viagem):** Força todos os runtimes `llama.cpp` a executarem com **`-ngl 0`** (zero camadas na GPU) e habilita o ambiente Python universal `env.python-gpu-cpu-312` para que geração de código, ideação, síntese de voz e música rodem mesmo sem GPU dedicada!
- **GPU Vulkan / NVIDIA CUDA / AMD ROCm:** Trava um backend específico (com catálogo dedicado `env.python-cuda-312` para placas NVIDIA RTX/GTX).

![Aba IAs & Hardware em Configurações mostrando hardware detectado e perfil de execução](imagens/ps1_config_ias_hardware.png)

### 4.2 Gerenciador Unificado e Busca Direta no Hugging Face

Ao clicar em **📦 Gerenciar / baixar outras IAs...** (ou em **Ferramentas → 🧠 Módulos e modelos de IA...**):
1. **Seção 1 (Estado dos módulos):** Mostra os **7 recursos** (Ideação, Imagens/Capa, Voz Kokoro, Modelagem 3D TripoSR, Música ACE-Step, Efeitos Stable Audio e Código `Qwen2.5-Coder` `14B` ou **`3B` Leve para Viagem** ~`1,93 GiB`).
2. **Filtro por compatibilidade:** Marque **Filtrar apenas compatíveis com este perfil** para esconder modelos pesados que não cabem no notebook.
3. **Seção 5 — Baixar outro modelo (Hugging Face / URL customizada):** Digite termos como `"qwen2.5 coder 3b gguf"` ou `"bartowski/Qwen2.5"`, clique em **🔎 Buscar no Hugging Face**, escolha o arquivo `.gguf` desejado (mostrando nome e tamanho em GiB), clique em **⬇ Baixar** (com retomada de download parcial e `HF_TOKEN` opcional para repositórios privados) e **Ativar por etapa** (`Texto/Ideação` ou `Código`) em `IaModelosUsuario`!
4. **Espaço em disco e Exportar/Importar para pendrive (`IaPacoteOffline`):** O topo da janela exibe automaticamente o espaço livre na unidade de destino. Antes de viajar, clique em **📤 Exportar IAs (pendrive)...** para copiar os pesos já baixados junto com `vektor-ia-pacote.json` (hashes SHA-256); no notebook sem internet, clique em **📥 Importar IAs (pendrive)...** para validar integridade e restaurar os modelos localmente sem redownload.
5. **Rollback de IA:** Se qualquer download/atualização de módulo falhar ou não agradar, clique em **↩ Restaurar backup de módulo IA** (snapshot automático em `.vektor-rollback/`).

![Janela Gerenciador de Módulos de IA mostrando perfil detectado e status dos 7 módulos](imagens/ia_modulos_gerenciador.png)

![Seção 5 do Gerenciador de Módulos permitindo buscar e baixar modelos GGUF do Hugging Face](imagens/ia_modulos_custom_hf.png)

### 4.3 Manuais PDF no Studio, Diagnóstico Lite e Jogos 2D na Edição Lite

- **Central de Manuais (`Ajuda → 📖 Manuais em PDF...`):** Abre diretamente a janela `Ps1ManuaisWindow` listando `Manual_Hardware_PS1.pdf`, `Manual_Uso_PS1.pdf` e `Manual_Principal_PS1_e_PS2.pdf` em alta definição tanto no Workspace Alpha quanto na edição empacotada Lite.
- **Diagnóstico & Integridade Lite (`Ajuda → 🛡 Diagnóstico & Integridade Lite...`):** Confere SHA-256 contra `lite-manifesto.json`, estado de `mipsel-none-elf-gcc`, `make`, `python`, `elf2exe`, disponibilidade do SDK **2D Lite** (`libvektor_ps1_2d.a`), hardware de IA e espaço livre em disco.
- **Jogos 2D no PS1 Lite (`templates/starter_2d`):** Projetos 2D compilam fora do workspace contra `libvektor_ps1_2d.a` (`LITE_ENGINE=1`), gerando `MAIN.EXE` e imagem `.bin/.cue` completa usando apenas `src/jogo2d_dados.c` e `src/video_data.c`.

---

## 5. Atualizador Seguro de Engine & CLI (`ps1cli`)

### 5.1 Atualizando um projeto sem perder nada

Ao abrir um projeto criado em uma versão mais antiga da engine, acesse **Editar → ⚙ Configurações... → 🔄 Atualizar a engine**:
1. Clique primeiro em **🔍 Visualizar atualização (`Planejar`)** para ver a lista exata de arquivos seguros de build/SDK que serão atualizados (`Makefile`, `ps1_custom.ld`). O planejador valida compatibilidade de plataforma e `codigo/API_VERSAO`.
2. Clique em **⬆ Aplicar atualização**. Os arquivos anteriores são preservados com checksum SHA-256 em `engine_anterior/<data>/rollback-manifesto.json` — você **nunca perde** suas pastas `assets/`, `scripts/`, `codigo/` ou `*_data.c`.
3. Se quiser voltar atrás, clique em **↩ Restaurar versão anterior**.

![Aba Atualizar a engine mostrando plano de atualização segura com rollback](imagens/ps1_config_atualizar_engine.png)

### 5.2 Comandos rápidos da CLI (`ps1cli`)

Você também pode automatizar builds e validações fora da interface gráfica:

```powershell
# Criar projeto, compilar e rodar no DuckStation
ps1cli new MeuJogo
ps1cli build projects\MeuJogo
ps1cli run projects\MeuJogo

# Atualizar engine e gerar todos os manuais em PDF
ps1cli atualizar-engine projects\MeuJogo
ps1cli manual pdf

# Gates de verificação do projeto (workspace completo)
python tools/verify/verify.py emulator
python tools/verify/verify.py rota
```


---

## 6. Roteiro Prático Passo a Passo: Seu Primeiro Jogo PS1 em 10 Passos

Para sair do zero e ver um cômodo jogável no DuckStation em poucos minutos sem se perder nas abas:

1. **Crie o projeto limpo:** Clique em **Arquivo → ✨ Novo projeto PS1...**, digite `MinhaPrimeiraCasa`, escolha **Casa fechada (jogo pronto: início, menu, 2 salas, final e créditos)** e confirme.
2. **Conferir BIOS & Emulador:** Vá em **⚙ Projeto → 📁 Arquivos**, veja o cartão **BIOS** em verde (ou escolha **OpenBIOS** / clique em **🦆 Usar no DuckStation**). Em **Editar → ⚙ Configurações**, confirme se o caminho de `duckstation-qt-x64-ReleaseLTCG.exe` está válido.
3. **Configurar IAs antes de modelar (opcional):** Ainda em **⚙ Configurações → 🤖 IAs & Hardware**, deixe **Automático** (ou **Só CPU** em notebook sem GPU) e baixe apenas os módulos que pretende usar no **Gerenciador de Módulos de IA**.
4. **Explorar e editar a primeira sala:** Abra **🗺 Mundo → 🎮 Viewport 3D**, mude para a **Sala 1** no seletor superior e ligue **Prévia PS1** para enxergar as texturas já quantizadas com dithering de 15 bits e ordenação por OT. Use **W/R/S** (ou clique **Mover / Girar / Escalar** + `G`/`R`/`S`) para posicionar uma caixa ou mesa nova (`+ Adicionar`).
5. **Transformar um objeto em ação (`🎯 Ação do objeto`):** Selecione o objeto recém-criado, clique em **🎯 Ação do objeto** na barra do Viewport e defina se ele é um **Item coletável**, **Documento de texto** ou **Porta trancada**.
6. **Ajustar clima e luz da sala (`🌄 Ambientação`):** Clique em **🌄 Ambientação**, reduza a luz ambiente para criar clima de suspense, ligue a **Neblina GTE** a `4–12 m` e clique em **Luz assada** para pré-iluminar os vértices do cômodo.
7. **Checar texturas e personagem:** Em **🧱 Modelos → 🖌 Pixel art**, desenhe ou importe uma textura `64x64` (`16 cores`) e teste o botão de prévia repetida (`2x2`). Em **🧍 Editor de personagem**, inspecione as 11 peças rígidas do protagonista.
8. **Personalizar título e save:** Em **🎬 Diretor → 🎬 Game Director**, revise a sub-aba **📺 Menu de título** e desenhe o ícone `16x16` na sub-aba **💾 Cartão de memória**.
9. **Testar no emulador (`F5`):** Aperte **`F5`** (`▶ Jogar`) em qualquer tela! Acompanhe na sub-aba **▶ Jogar** os 7 gráficos na base da janela garantindo que **FPS >= 26–30** e **RAM < 1984 KB**. Em seguida abra **📺 Mapa da VRAM** para ver suas texturas alocadas no mapa `1024x512`.
10. **Gerar o CD final:** Vá em **▶ Testar e lançar → 📀 Compilar e gravar o disco**, confira a toolchain e clique em **💿 2. Masterizar ISO (2352B)** para obter `output/game.bin` e `output/game.cue` prontos para distribuição!

### Atalhos Indispensáveis do Studio PS1

| Atalho | Onde funciona | Ação |
|---|---|---|
| `Ctrl+N` / `Ctrl+O` / `Ctrl+S` | Global | Novo projeto / Abrir projeto / **Salvar tudo** |
| `Ctrl+Z` / `Ctrl+Y` | Global / Viewport | Desfazer / Refazer |
| `Ctrl+K` | Global | **Buscar função...** (salta para qualquer aba ou janela) |
| `F5` / `F6` | Global | **Compilar e Jogar** / **Atualização Ao Vivo** |
| `F7` / `F8` / `F9` / `F10` | Global | Abrir os **4 Laboratórios do Silício PS1** |
| `G` / `R` / `S` / `Tab` / `X` | Viewport 3D | Mover / Girar / Escalar / Modo Edição (`1` Vértice, `2` Aresta, `3` Face) / Apagar |
| `Ctrl+Alt+Q` / `Shift+A` | Viewport 3D | Alternar **4 vistas (Ortho + Perspectiva)** / Adicionar malha |

---

## 7. Módulos Avançados de Produção, Gêneros Universais & Publicação

Além do ciclo básico de terror/aventura, o **PS1 Studio** integra ferramentas visuais para qualquer gênero de jogo (ação, RPG, plataforma, quebra-cabeça, luta e 2D nativo):

1. **Estúdio de Dublagem & Voz DSP (`VozDsp` / `DublagemCutscene`):**
   - Grave falas pelo microfone (ou importe WAV) e aplique efeitos em tempo real: *Mascarado de Gás*, *Voz Feminina Doce*, *Voz de Criança*, *Monstro/Abissal*, *Robô/Android*, *Rádio/Walkie-Talkie*, *Fantasma/Eco* e *Sussurro*.
   - Exporte direto para bancos **SPU ADPCM (`.vag`)** sincronizados com os comandos `falar` e movimento automático de boca (*lipsync*).
2. **Árvore de Diálogos com Escolhas e Retratos (`DialogoTreePanel`):**
   - Monte conversas ramificadas com múltiplos nós, retratos `TIM` e condições por flag (`se_flag` / `escolha`). O compilador sincroniza tudo automaticamente em `eventos.ps1s`.
3. **Arsenal de Armas, Loja NPC, Turnos e Inventário Visual (`ArsenalRpgPanel`):**
   - Configure até `16` armas (melee e distância), preços de loja, inimigos de batalha por turnos e chefes com fases (`chefe N "NOME"`). No jogo, os scripts usam `dar_ouro`, `dar_xp`, `abrir_loja`, `batalha_turno` e `abrir_inventario`.
4. **Física Interativa no Viewport 3D (`+ Adicionar → ⚙️ Física Interativa`):**
   - Adicione com 1 clique: **Caixa Empurrável (com placa de pressão)**, **Plataforma Móvel / Elevador**, **Escada Vertical** e **Volume de Água (com nado e O2)**.
   - Posicione e escale com `G` / `S` no Viewport 3D; o `WorldBuilder` gera `src/fisica_mundo_data.c` automaticamente e o PS1 carrega os volumes por sala em runtime.
5. **Modo 2 Jogadores com Modelo 3D (`coop2p`):**
   - Ative com `coop2p 1` (Co-op) ou `coop2p 2` (Versus) no roteiro. O Segundo Jogador lê o Controle 2 e renderiza um personagem **`CharModel` 3D animado** com sombra e barra de HUD dedicada.
6. **Editor Visual de HUD e Minimapa (`HudEditorPanel`):**
   - Posicione e ative/desative barra de vida, munição, ouro/XP, minimapa em tempo real e estilo de fontes em uma prévia `320×240` idêntica à TV.
7. **Editor 2D & Motor 2D Nativo PS1 (`Editor2dWindow` + `modo_2d`):**
   - Pinte fases de plataforma ou configure golpes de luta 2D e clique em **🎮 Exportar Motor 2D PS1** na barra superior do Editor 2D para gerar `motor2d.json` e `src/motor2d_data.c`. Acione em qualquer evento com `modo_2d 1 [flag]` (plataforma) ou `modo_2d 2 [flag]` (luta 2D).
8. **Puzzles com Textura Editável & Captura 3D (`PS2Scan3D`):**
   - Todos os 7 quebra-cabeças (Cofre, Painel Elétrico, Sequência de Luzes, Deslize, Genius, Código/Senha e Anagrama) aceitam `enigma_tex "CAMINHO_TIM"` para usar arte própria do seu jogo.
   - No app complementar **PS2Scan3D**, capture objetos reais e personagens selecionando **`Jeito.OBJETO`** para exportação direta em `.OBJ`/malha pronta para o Studio.
9. **Teste no PlayStation 2 via POPStarter & Publicador Final (`PublicadorFinalWindow`):**
   - Na janela de lançamento/disco, converta sua ISO de PS1 (`game.cue`/`game.bin`) em imagem **`.VCD`** (`CUE2POPS`) pronta para rodar no PS2 via **OPL / USB / HD / POPStarter**, ou empacote a entrega final com capas, cheats desativados (`FINAL=1`) e checksum verificado no **Publicador Final**.

