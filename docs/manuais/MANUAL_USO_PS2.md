# Vektor Engine — Manual de Uso da Engine (PlayStation 2)

Este guia completo ensina **como criar, testar, perfilar e publicar um jogo completo de PlayStation 2 (ISO jogável no Play!, PCSX2 e console real via OPL / ps2link)** usando a **Vektor Engine**, com explicações práticas de **cada aba, cada botão, a esteira completa de desenvolvimento**, referência da **API Lua (`ps2.*`)**, módulos opcionais de **IA Multi-Hardware** e atualização segura com rollback.

> **Edições Alpha e Lite:** Este guia cobre tanto o **Studio Alpha PS2** (`PS2VektorStudio.exe`) quanto o **Studio Lite PS2** (`PS2VektorStudioLite.exe`). Na versão Lite, os projetos são criados a partir de `templates/starter/` com `LITE_ENGINE=1` e compilam usando `lib/variantes.json` (9 variantes EE + 4 libs IOP + `vu1_mc.o`) sem precisar do código-fonte da engine.

---

## 1. Requisitos, Abertura e Barra Superior do Studio PS2

### 1.1 Requisitos no Windows

- **Toolchain PS2 (`ps2dev` / `ps2sdk`):** Configurada pela variável `PS2DEV` ou em `%LOCALAPPDATA%\VektorEngineLite\tools\ps2\ps2dev\ps2dev` junto de GNU `make`.
- **Emuladores:** **Play!** (compilação rápida integrada e gravação de fitas `REPLAYTEST`) e **PCSX2** (com suporte a Multitap de 4 controles, placa de rede DEV9/UDP e depurador PINE).
- **Lua 5.4 PC (`tools/ps2/lua_pc/lua.exe`):** Acompanha o pacote Lite para validar sintaxe e contratos dos scripts Lua instantaneamente antes mesmo de compilar o ELF do console.
- **Módulos de IA (opcionais):** Opcionalmente baixados via **⚙ Projeto → 🔧 Ferramentas → 📦 Gerenciar / baixar outras IAs...** para `%LOCALAPPDATA%\VektorEngineLite\tools\ia`. Sem IA instalada, toda a criação manual, edição 3D, Lua, compositor MIDI e build ISO funciona normalmente.

### 1.2 Barra Superior (`Ps2Window`) e Barra de Status

No topo da janela do projeto PS2 (`Vektor Engine — <Nome> (PlayStation 2)`), você encontra sempre à mão:

| Controle | O que faz | Atalho / Observação |
|---|---|---|
| **Selo `● não salvo`** | Fica visível em amarelo sempre que há alterações no `ps2projeto.json` ou `scripts/jogo.lua` | Clique em **💾 Salvar** (`Ctrl+S`) ou **▶ Jogar** para gravar |
| **💾 Salvar** | Grava `ps2projeto.json`, `scripts/jogo.lua` e estado ativo | `Ctrl+S` |
| **▶ Jogar** | Salva tudo, seleciona a variante correta, compila `jogo.elf` + ISO e abre no **Play!** | Veja opções extras do **PCSX2** na aba `▶ Testar e lançar` |
| **🧪 Laboratório** | Abre as 4 calculadoras ao vivo de **VRAM GS**, **SPU2**, **Vídeo IPU** e **Pacote DMA** | Ver *Manual de Hardware PS2* |
| **🔎 Buscar** | Pesquisa qualquer aba, botão ou recurso da janela pelo nome | `Ctrl+K` |
| **🎨 Aparência** | Alterna o visual da engine (*minimalista, branco, neon, guiado...*) | — |
| **❓ Manuais** | Abre a central de manuais em PDF embutida (`docs/ps2/manuais/`) | Gera/atualiza PDFs e abre no leitor |

Na barra inferior de status, além da barra de progresso e mensagens de log, o Studio mostra o selo **`Último teste`** com o **FPS médio e o pior quadro em ms** do último percurso contra a regra dos 60 FPS (58+ fps / <= 20 ms). Você também pode **arrastar arquivos (`.glb`, `.obj`, `.png`, `.mid`, `.vag`, `.mp4`, `.tm2`) diretamente para dentro da janela** para importá-los!

---

## 2. A Esteira Completa de Desenvolvimento no PS2 (Do Zero à ISO Final)

A coluna esquerda **ETAPAS DO JOGO** conduz você por **8 áreas** na sequência exata de produção de um jogo completo para PS2:

1. **Planejar e Configurar o Projeto (`⚙ Projeto`):** Cheque o checklist de prontidão em **🧭 Estado do projeto**, organize ativos em **📦 Conteúdo**, configure modo 3D (VU1/EE), Tela 16 ou 32 bits, `pacoteKb` e Modo Sala em **🖥 Tela e desenho**, escolha jogador e comandos em **🧍 Jogador e comandos**, defina ID (`HABC_123.45`), região, abertura, menu e queda para 30 fps opcional em **💿 Disco, menu e texto** e cheque ferramentas/perfil IA em **🔧 Ferramentas**.
2. **Configurar Tipografia e Controles (`🔤 Fontes` & `🎮 Controles`):** Escolha a fonte gratuita (`tools/fonts/`) e tamanho do atlas `8-bit` (até `256x256`) e configure botões/sensibilidade analógica, vibração e multitap para até 4 lutadores.
3. **Produzir e Otimizar Modelos 3D (`🧱 Modelos 3D`):** Importe ou reduza malhas com LOD automático em **📦 Modelos** e **📐 Criar e otimizar**, crie personagens/props opcionalmente com IA em **🤖 Criar com IA**, desenhe quadros em **🎭 Sprites (quadros)**, anime ossos em **🎞 Animação**, monte rigs modulares em **🧍 Editor de personagem** ou faça escaneamento 3D real por celular/webcam em **📱 Captura**.
4. **Montar Mundo, Terreno e Cenas (`🗺 Mundo`):** Posicione objetos, luzes assadas/vivas, câmeras fixas ou em trilho, zonas de ambiente, portas, poças e água em **🏠 Cena**; gere mapas de altura procedurais ou por IA + texturas sem costura em **🏔 Terreno**; posicione inimigos/NPCs em **👾 Spawns**; ligue salas no **🕸 Grafo de salas**; importe/converta **`.tm2` TIM2** em **🌫 Sprites no mundo**.
5. **Dirigir Menu, Abertura e Cinemáticas (`🎬 Diretor`):** Monte capa do menu e créditos em **📋 Créditos e menu**, configure telas de carregamento/intro em **🎞 Abertura e telas**, dirija cutscenes cronometradas com marcação de falas e música em **🎬 Cinemáticas**, exporte tomadas 3D em **🎬 Filme 3D** e corte vídeos `.m2v` IPU no **🎞 Editor de vídeo**.
6. **Produzir Trilhas e Áudio 3D (`🔊 Som`):** Componha músicas `.mid` sem peso ou gere `.ogg` com **ACE-Step 1.5** em **🎵 Música**, organize **🔈 Sons do jogo**, edite partituras no **🎼 Compositor** e grave/sintetize efeitos `.vag`, gere foley com **Stable Audio Open**, crie laços de ambiente e habilite som abafado atrás de paredes em **💥 Efeitos e ambiente**.
7. **Programar Lógica em Lua 5.4 (`📜 Lógica (Lua)`):** Escreva a lógica de gameplay em **📝 Texto (`jogo.lua`)** (manualmente ou gerando rascunho por IA local conferido com **`✔ Conferir no Lua do PC`**) ou em blocos visuais em **🧩 Nós**, adicione localização em **🌐 Idiomas** e integre hooks avançados em **💻 Código C e Lua**.
8. **Testar, Perfilar, Rodar no Console e Entregar (`▶ Testar e lançar`):** Compile e rode no **Play! / PCSX2** em **▶ Jogar**, grave e repita fitas (`REPLAYTEST`), teste **🕹 Jogar aqui dentro**, confira limites reais de eDRAM/polígonos em **📊 Hardware e VRAM**, envie ao console físico via **📡 Console (`ps2link` + L3+R3 ao vivo)**, configure rede multiplayer em **🌐 Rede e jogo online**, e gere a **ISO de Entrega + arte OPL + vídeo vitrine** em **💿 Disco, capa e saves** e **📣 Vitrine**!

---

## 3. Guia Prático de Cada Aba e Funcionalidade do Studio PS2

### Etapa 1 — `⚙ Projeto`: Prontidão, Desenho, Disco e Ferramentas

1. **🧭 Estado do projeto:** Checklist dinâmico (`Ps2Prontidao`) mostrando o que já está pronto (✓ verde) e o que falta para gerar a ISO final sem erros (ex.: falta tela de carregamento, falta rota `PERCURSO` no `jogo.lua`, estouro de VRAM).
2. **📦 Conteúdo:** Inventário unificado de todos os ativos e pastas do jogo, indicando o que entra no `PACOTE.BIN` do disco.
3. **🖥 Tela e desenho:** O painel mais importante de performance:
   - **Desenho do 3D:** `VU1` (padrão rápido por microprograma), `EE` ou `ps2gl`.
   - **Recorte dos triângulos na borda / Personagem cortado pela borda:** Mantenha ligado na `VU1` para o chão não sumir perto da câmera e para o personagem (~4.500 triângulos) não derrubar o FPS de 60 para 21 ao encostar em paredes.
   - **Pacote do quadro (KB), Cadeia da VU1 (KB) e Personagens iguais na tela:** Ajuste após ler `PACOTEPICO` e `VU1PICO` nos logs do Play! (ex.: `2048 KB` para pacote e `512–1024 KB` para VU1).
   - **Objetos por sala (RAM e VRAM KB):** Deixe `0` e `0` para carregar tudo no boot (jogos médios) ou preencha para streaming por sala em jogos enormes.
   - **Tela (`16 bits` vs `32 bits`), Vídeo (`480i` / `480p`), Tela larga (`16:9`), Texturas (`4 bits PSMT4` automático vs `8 bits`) e Paleta (`RGB` vs `CIELAB`).**
4. **🧍 Jogador e comandos:** Selecione o personagem padrão (ou importe um `.glb` com ossos em *Modelos 3D*, que prevalece — use os clipes `parado`/`idle`, `andar`/`walk`, `pular`/`jump`, até `4.500` triângulos e 2 ossos/vértice) e edite os textos da página de comandos do manual do jogo (`Ação = Botão`).
5. **💿 Disco, menu e texto:** Configure vídeo `.m2v`/`.mp4` de introdução, opção de incluir/remover a vinheta da Vektor Engine (`SemMarcaEngine`), Região (`NTSC` / `PAL`), Versão, **ID do jogo (`HABC_123.45` — botão 🎲 Sortear)**, **Ordem dos arquivos no disco (`ASSETS/PACOTE.BIN`, `VIDEO/*` para diminuir seek no leitor óptico)**, **Menu antes do jogo**, **Multitap (até 4 controles)**, **Queda controlada para 30 fps** (`queda30` para jogos pesados mantendo lógica a 60 Hz) e **Fonte padrão**.
6. **🎛 Build avançado:** Ajustes de iluminação, quadro em paralelo, `UCAB`, oclusão por sala e parâmetros finos de terreno.
7. **🔧 Ferramentas:** Diagnóstico completo de `ps2dev`/`make`/emuladores instalados no PC, seletor de **🤖 Perfil de Hardware IA** (`Automático`, `Só CPU`, `GPU Vulkan`, `NVIDIA CUDA`, `AMD ROCm`), botão **📦 Gerenciar / baixar outras IAs...** e **🔄 Atualizar a engine do projeto** (**🔍 Ver o que muda → ⬆ Atualizar → ↩ Restaurar versão anterior**).

![Sub-aba Estado do projeto indicando tudo o que está completo ou pendente para entrega](imagens/ps2_projeto_estado.png)

![Sub-aba Tela e desenho com opções de VU1, recorte, pacote DMA, tela 16/32 bits e texturas](imagens/ps2_projeto_tela.png)

![Sub-aba Ferramentas mostrando diagnóstico da toolchain, perfil de hardware IA e plano de atualização segura](imagens/ps2_projeto_ferramentas.png)

---

### Etapa 2 — `🔤 Fontes` e `🎮 Controles`

- **🔤 Fontes:** Visualize e teste fontes TrueType livres (`tools/fonts/`) que serão rasterizadas em um atlas 8-bit (`até 256x256 px` — se escolher tamanho grande demais, o build avisa antes de cortar acentos!).
- **🎮 Controles:** Configure mapeamento padrão de DualShock 2 (botões digitais, sensibilidade de analógicos, intensidade de vibração e suporte a Multitap).

---

### Etapa 3 — `🧱 Modelos 3D`: Otimização, IA, Animação e Captura 3D Real (`📱 Captura`)

1. **📦 Modelos:** Lista e visualiza todas as malhas do jogo (`.glb`, `.obj`, `.dff` RenderWare), contagem de vértices/triângulos/ossos e slot de textura.
2. **📐 Criar e otimizar:** Importe arquivos externos, converta para o formato binário do PS2, gere faixas de triângulos (*triangle strips*), LOD automático e converta terreno a partir de arquivos GeoTIFF reais.
3. **🤖 Criar com IA:** Mesma esteira modular do PS1 conectada ao perfil do PS2 (`IaPerfil`): personagens até ~`2.000`–`4.500` faces, texturas `8 bits` (`256` cores) e áudio de voz `24.000 Hz`.
4. **🎭 Sprites (quadros) & 🎞 Animação & 🧍 Editor de personagem:** Monte sprites quadro a quadro, ajuste keyframes por osso diretamente na linha do tempo (`I` / `Alt+I`, salvo no `.glb`) ou construa um ator modular no Editor de Personagem.
5. **📱 Captura (Exclusivo PS2 — `PS2Scan3D` + Fotogrametria + FreeMoCap):**
   - Compile e instale no celular o app Android **PS2Scan3D** pelos botões **🔨 Gerar o APK novo**, **📲 Instalar no celular pelo cabo** (com Depuração USB) ou **📂 Abrir a pasta do APK**.
   - Receba sessões offline pela rede local usando IP + PIN de 6 dígitos (ou **🔎 Achar o celular** via mDNS, ou **👀 Vigiar Quick Share/Bluetooth**) conferidos por SHA-256 para `assets/captura`.
   - Processe em **🧍 Gerar personagem** (rig rápido de `25` ossos) ou **📐 Modelo 3D exato** (fotogrametria offline CPU via **COLMAP + OpenMVS**, incluindo opção **Recortar fundo com MediaPipe**, remoção de marcadores de caneta no rosto e gravação direta pela **📷 Webcam → sessão** com contagem falada em pt-BR!), convertendo depois em **🧍 Exato → jogador (`4.500` triângulos)** ou **🧑 Exato → ator (`2.000` triângulos)**.
   - Integre ao **FreeMoCap** e ligue **📡 Prévia ao vivo / 🎮 Pose no jogo** para movimentar seu personagem no PS2 em tempo real via `host:pose_ao_vivo.bin`!

![Lista e visualizador de Modelos 3D na aba Modelos 3D do PS2](imagens/ps2_modelos_lista.png)

![Painel Criar com IA no PS2 respeitando limites de triângulos, paleta e áudio do console](imagens/ps2_modelos_ia.png)

![Aba Captura com app PS2Scan3D, fotogrametria exata, webcam e pose ao vivo no PS2](imagens/ps2_modelos_captura.png)

---

### Etapa 4 — `🗺 Mundo`: Cena, Terreno Procedural/IA, Spawns, Grafo e TIM2

1. **🏠 Cena (`Ps2CenaPanel`):** Construa a ambientação completa da sala — posicione objetos, ajuste `por_dentro` para túneis, configure cor de neblina por metro, luzes pré-assadas e **Luz Viva**, crie **câmeras fixas ou em trilho**, adicione água/ondas, poças, decals e zonas de som ambiente.
2. **🏔 Terreno:** Ferramenta riquíssima com três modos:
   - **Mapa de altura manual ou 🤖 Relevo de uma foto (IA):** Converte qualquer foto em mapa de altura tons de cinza (`branco = alto`) e aceita `cor.png` para pintar automaticamente.
   - **🎲 Gerar o terreno por regra (`Ps2TerrenoGerador`):** Defina semente, morros (`%`), largura dos morros (`m`), vale central, barranco nas bordas (para nunca haver vazio preto!), inclinação máxima em graus, praia (`lado, nível, linha, largura, fundo`), lugares planos para portas e **clique diretamente na prévia 256×256** para desenhar a estrada abaulada com valetas (`Shift+clique` coloca pátio plano)! Também gera automaticamente `cor.png` pintada (estrada, valeta, areia, grama, terra, pedra) preservando backup `altura_anterior_*.png`.
   - **🧱 Texturas por regra:** Gera texturas `tileable` (sem costura) verificadas em grade `2x2` usando semente determinística em 4 ou 8 bits sem precisar de GPU ou IA!
3. **👾 Spawns:** Coloque jogador, patrulhas de inimigos, chefes, NPCs conversáveis e pontos de multidão.
4. **🕸 Grafo de salas:** Conecte todas as salas e teste passagens de porta (inclusive portas trancadas por marcas do mundo e folhas de porta que giram na dobradiça).
5. **🌫 Sprites no mundo:** Converta imagens para **`.tm2` TIM2** de 8 bits com paleta ordenada para o GS (**📥 Importar TIM2**, **📤 Gravar TIM2**, **🔍 Ver TIM2**, **🖼 TIM2 para PNG**).

![Sub-aba Cena para posicionar objetos, câmeras, luzes e propriedades da sala PS2](imagens/ps2_mundo_cena.png)

![Sub-aba Terreno mostrando gerador procedural por semente, relevo por IA e texturas sem costura](imagens/ps2_mundo_terreno.png)

---

### Etapa 5 — `🎬 Diretor`: Menu, Abertura, Cinemáticas e Vídeos IPU

- **📋 Créditos e menu:** Configure telas `assets/telas/carregando.png`, arte 2D do menu principal (`ps2.imagem2d`), opções visuais e lista de créditos finais.
- **🎞 Abertura e telas:** Controle a sequência de entrada, escolha de vídeo 480i/480p (Triângulo + X) e telas de boot.
- **🎬 Cinemáticas:** Linha do tempo com câmera animada, entrada de falas (lip-sync automático no personagem falando), troca de música e efeitos de corte.
- **🎬 Filme 3D e 🎞 Editor de vídeo:** Converta sequências para `.m2v` compatível com o decodificador IPU do hardware do PS2 (+ som `.ogg`).

![Diretor na sub-aba Créditos e menu para configurar a apresentação inicial e final do jogo PS2](imagens/ps2_diretor_menu.png)

---

### Etapa 6 — `🔊 Som`: Música MIDI / ACE-Step e Efeitos SPU2

1. **🎵 Música:**
   - **🎼 Compor (sem IA):** Gere instantaneamente faixas `.mid` em laço perfeito (`Estilo`, `Tom`, `BPM`, `Compassos`, `Semente`), salvas em `assets/musica/nome.mid` e trocadas com fade via `ps2.musica("nome")` sem gastar a memória de áudio Ogg.
   - **🤖 Gerar com IA (ACE-Step 1.5, licença MIT comercial):** Descreva clima, instrumentos e ritmo em inglês; gera faixas `.ogg` Vorbis decodificadas pelo EE (respeitando o teto total de `8 MB` em RAM).
2. **🔈 Sons do jogo e 🎼 Compositor:** Inspecione todos os `.vag` em `assets/sons/`, edite sequências musicais manualmente no Piano Roll e ouça prévias.
3. **💥 Efeitos e ambiente:**
   - **🎙 Editor de som:** Grave pelo microfone, recorte e exporte em `.vag` mono `22.050 Hz`.
   - **🎛 Sintetizador do Studio:** Crie passos, impactos, portas, tiros e interface sem amostras de terceiros.
   - **🤖 Efeito pela IA (Stable Audio Open 1.0):** Gere efeitos complexos localmente em `.vag` mantendo o WAV mestre em `assets/sons_ia`.
   - **🌧 Laços de ambiente:** Insira vento, chuva, fogo, caverna ou água emendando sem buraco.
   - **CheckBox `Abafado atrás da parede`:** Cria automaticamente uma cópia filtrada passa-baixa (`1 kHz`) tocada pelo `ps2.som3d` sempre que houver parede entre o jogador e a fonte sonora!

![Aba Som -> Música com compositor MIDI sem IA e gerador ACE-Step 1.5](imagens/ps2_som_ia.png)

![Aba Som -> Efeitos e ambiente com microfone, síntese, Stable Audio IA e som abafado por parede](imagens/ps2_som_efeitos.png)

---

### Etapa 7 — `📜 Lógica (Lua)` e Referência da API `ps2.*`

Em **📝 Texto (`jogo.lua`)**, todo script define principalmente `function iniciar()`, `function quadro(n)` (e opcionalmente `novo_jogo()`, `continuar(dados)` quando usar menu). Você pode digitar o código diretamente, montar blocos na aba **🧩 Nós**, pedir rascunho em linguagem natural na caixa **🤖 Gerar com IA (Qwen2.5 / Qwen3)** e clicar sempre em **✔ Conferir no Lua do PC** para validar imediatamente contra `tools/ps2/lua_pc/lua.exe` + `validar.lua`!

| Categoria | Principais funções `ps2.*` (em português) | Exemplo prático de uso |
|---|---|---|
| **Texto, HUD & Idioma** | `ps2.texto`, `ps2.legenda`, `ps2.vida_hud`, `ps2.idioma`, `ps2.traduzir` | `ps2.legenda("— Quem está aí?", 2)` / `ps2.idioma("en")` |
| **Câmera & Efeitos de Tela** | `ps2.camera_suave`, `ps2.camera_parede`, `ps2.tremor`, `ps2.brilho`, `ps2.vinheta`, `ps2.grao`, `ps2.clarao`, `ps2.corte`, `ps2.eco`, `ps2.gradacao`, `ps2.tela_larga` | `ps2.vinheta(0.6, 0.4)` / `ps2.clarao(1, 0, 0, 0.5, 15)` |
| **Luz, Clima & Decals** | `ps2.luz_assada`, `ps2.luz_viva`, `ps2.lanterna`, `ps2.lanterna_viva`, `ps2.neblina`, `ps2.clima`, `ps2.poca`, `ps2.relampago`, `ps2.decal` | `ps2.clima("chuva", 0.8, 1.5, 0)` / `ps2.lanterna(true, 7, 30, 0.9, 0.95, 1, false)` |
| **Salas, Portas & Objetos** | `ps2.objeto`, `ps2.objeto_mover`, `ps2.porta`, `ps2.porta_modelo`, `ps2.depurar_sala`, `ps2.sala_vista`, `ps2.rw_instancias`, `ps2.rw_sombra` | `ps2.porta(0,0,9, 2,3,10, "corredor", 1,0,1, 0, 120)` |
| **Áudio 3D, Voz & Música** | `ps2.musica`, `ps2.musica_parar`, `ps2.som`, `ps2.som_id`, `ps2.som3d`, `ps2.som_mover`, `ps2.doppler`, `ps2.ambiente`, `ps2.voz`, `ps2.falante` | `ps2.som3d(id, x, y, z, 80, 30)` / `ps2.falante("jogador")` |
| **NPCs, Multidão & Física** | `ps2.ia_faixas`, `ps2.multidao`, `ps2.multidao_promover`, `ps2.tensao`, `ps2.corpo_material`, `ps2.corpo_empurrar` | `ps2.tensao(10)` / `ps2.corpo_empurrar(lata, 3, 1, 0)` |
| **Jogador, Save & Controles** | `ps2.folego`, `ps2.envenenar`, `ps2.zona_perigo`, `ps2.esconder`, `ps2.salvar`, `ps2.carregar`, `ps2.lutadores`, `ps2.trocar_botao` | `ps2.salvar("fase=" .. fase)` / `ps2.esconder(true)` |

![Editor Lua jogo.lua com gerador assistido por IA local e botão de verificação imediata](imagens/ps2_logica_lua.png)

---

### Etapa 8 — `▶ Testar e lançar`: Emulador, Fitas, Hardware, Console Real (`ps2link`) e Entrega

1. **▶ Jogar:**
   - **🔨 Compilar**, **▶ Jogar no Play!** ou **▶ Jogar no PCSX2** (com checkboxes **🎮 4 controles (multitap)** e **🌐 Com a rede**).
   - **⏺ Gravar partida (Play!) & 🔁 Repetir a última fita:** Grava seus comandos de controle (segure `Select + Start` por 2 s para finalizar) e repete a fita automaticamente validando determinismo (`REPLAYTEST`).
   - Abaixo do log filtrável (`LogFiltroBox` + **📋 Copiar o erro**), o gráfico **Orçamento PS2** resume RAM, VRAM, CPU e VU1 do último build.
2. **🕹 Jogar aqui dentro:** Roda uma janela interativa rápida embutida para conferência imediata.
3. **📊 Hardware e VRAM:** Mostra o **Mapa da memória de vídeo (4 MB do GS)**, capacidades/limites conferidos (30.000 vértices/sala, 64 objetos/sala, texturas vs anel, 8 atlas de sprite 8-bit) e o gasto detalhado do projeto ativo.
4. **📡 Console (Teste no PS2 físico pela rede ou OPL):**
   - **Via rede (`ps2link`):** Informe o **IP do PS2**, clique em **💾 Gravar o ps2link numa pasta (pendrive)...**, abra no PS2 pelo *uLaunchELF*, e clique em **📡 Mandar o jogo ao PS2**. Use **↻ Atualizar ao vivo** para trocar texturas e microprograma `VU1` via `L3 + R3` sem reiniciar o jogo, ou **🐞 GDB no terminal** para breakpoints reais! Marque **✔ Testei no console** para registrar qual commit já rodou no aparelho e **🔍 O que mudou desde o console** antes do próximo teste.
   - **Via pendrive/OPL sem rede:** Clique em **💿 Gerar a ISO de teste do console** (opcionalmente escolhendo os personagens de um projeto existente) para rodar no *Open PS2 Loader* gravando resultados e fotos na saída `mc0:/PS2ENGINE/REGISTRO.TXT` e `RELATORIO/`.
5. **💿 Disco, capa e saves / 💾 Cartão de memória / 📣 Vitrine / 🌐 Rede e jogo online / 📄 Manuais:** Monte a **ISO de entrega** (`vu1_*_disco`), gere a capa do OPL (`ART/<ID>_COV.png`), edite saves `.ps2`, grave vídeo vitrine e configure partidas em rede (`vu1_t32_rede_disco` + `libvektor_ps2_iop_rede.a`).

![Aba Testar e lançar -> Jogar com botões de build, Play!, PCSX2, fitas de teste e orçamento](imagens/ps2_testar_jogar.png)

![Aba Testar e lançar -> Console mostrando ps2link, atualização ao vivo L3+R3 e histórico de testes no aparelho](imagens/ps2_testar_console.png)

---

## 4. Módulos Opcionais de IA Multi-Hardware, Download Hugging Face e Atualização Segura

A gestão de IA no Studio PS2 segue exatamente a mesma arquitetura robusta do PS1 (`IaHardwareDetector`, `IaModelosUsuario`, `AtualizarEngine`):

- **Trocar hardware antes de viajar (`⚙ Projeto → 🔧 Ferramentas`):** Escolha **Automático**, **Só CPU (Notebook leve)** (força `-ngl 0` em `Ps2ScriptIa` e habilita runtime Python universal CPU), **GPU Vulkan**, **NVIDIA CUDA** (`env.python-cuda-312`) ou **AMD ROCm**.
- **Baixar outros modelos ou versão leve (`📦 Gerenciar / baixar outras IAs...`):**
  - Baixe `Qwen2.5 Coder 3B Q4` (~`1,93 GiB`) para ter geração de scripts Lua offline no notebook em viagem.
  - Use a **Seção 5** do gerenciador para pesquisar e baixar qualquer modelo `.gguf` no **Hugging Face**, acompanhar progresso/retomada e definir qual modelo responde pelos scripts Lua e qual responde pela ideação.
  - Use **📤 Exportar IAs (pendrive)...** e **📥 Importar IAs (pendrive)...** (com manifesto `vektor-ia-pacote.json` e verificação SHA-256 + medidor de espaço livre em disco) para levar os pesos offline entre estações de trabalho.
- **Diagnóstico & Integridade Lite (`⚙ Projeto → 🔧 Ferramentas → 🛡 Diagnóstico & Integridade Lite...`):** Valida em um clique `lite-manifesto.json`, `lib/variantes.json`, `ee-gcc`, `make`, emuladores `Play!`/`PCSX2`, `lua.exe` PC, suporte **2D Lite** (`libvektor_ps2_2d.a` + `templates/starter_2d/`) e hardware de IA.
- **Jogos 2D no PS2 Lite (`templates/starter_2d`):** Projetos 2D vinculam-se diretamente a `libvektor_ps2_2d.a` e `libvektor_ps2_iop_base.a`, gerando `build/jogo.elf` sem depender dos arquivos C internos da engine.
- **Atualizar projeto antigo (`🔍 Ver o que muda → ⬆ Atualizar → ↩ Restaurar versão anterior`):** Atualiza apenas scripts/linkfile seguros (`Makefile`, `linkfile`) preservando `assets/`, `scripts/`, `codigo/` e mantendo cópia de restauração em `engine_anterior/`.

---

## 5. Comandos da Linha de Comando (`ps1cli ps2`)

```powershell
# Criar, compilar, gerar ISO de entrega, testar rota no Play!/PCSX2
ps1cli ps2 novo MeuJogoPS2
ps1cli ps2 build projects_ps2\MeuJogoPS2
ps1cli ps2 entrega projects_ps2\MeuJogoPS2
ps1cli ps2 entrega projects_ps2\MeuJogoPS2 --teste
ps1cli ps2 run projects_ps2\MeuJogoPS2

# Utilitários de música, TIM2, orçamento NPCs e atualização
ps1cli ps2 compor projects_ps2\MeuJogoPS2 --estilo sombrio --nome trilha1
ps1cli ps2 npcs projects_ps2\MeuJogoPS2
ps1cli ps2 atualizar-engine projects_ps2\MeuJogoPS2
ps1cli manual pdf
```


---

## 6. Roteiro Prático Passo a Passo: Seu Primeiro Jogo PS2 em 10 Passos

1. **Crie o projeto e cheque a toolchain:** Clique em **Novo projeto PS2** na tela inicial, nomeie o projeto (ex.: `ProjetoIlha`), vá em **⚙ Projeto → 🔧 Ferramentas** e confirme se `PS2DEV`, `make`, `lua.exe` e `Play!` estão verdes.
2. **Defina o orçamento de vídeo logo no início:** Abra **⚙ Projeto → 🖥 Tela e desenho**, escolha **Desenho: VU1**, **Recorte na VU1: Ligado**, **Personagem cortado pela borda: VU1**, **Tela: 16 bits (PSMCT16)** (garante `~2,4 MB` de VRAM livre!) e **Texturas: Automático (4 bits)**.
3. **Configure ID do disco e menu:** Em **⚙ Projeto → 💿 Disco, menu e texto**, clique em **🎲 Sortear** no ID do disco (ex.: `HILH_100.01`), marque **Menu antes do jogo** e selecione uma fonte livre em tamanho `14–16` px.
4. **Crie ou importe o terreno e cenário:** Abra **🗺 Mundo → 🏔 Terreno**, ajuste a semente no gerador por regra, desenhe sua estrada clicando direto na prévia `256x256` (`Shift+clique` para criar pátio plano para casas/portas), marque **Pintar o chão também (`cor.png`)** e clique em **🎲 Gerar terreno**.
5. **Monte iluminação, água e spawns:** Em **🗺 Mundo → 🏠 Cena**, posicione casas e árvores nas laterais (evitando bordas vazias abertas!), gere luz pré-assada e defina neblina. Em **👾 Spawns**, marque o ponto inicial do jogador e pontos de inimigos.
6. **Importe ou crie o protagonista:** Em **🧱 Modelos 3D → 📦 Modelos** (ou **📱 Captura** pelo app `PS2Scan3D`/webcam), confirme se o jogador possui `<= 4.500` triângulos e os clipes `parado`, `andar`, `pular`.
7. **Gere uma trilha leve e efeitos SPU2:** Em **🔊 Som → 🎵 Música**, clique em **🎼 Compor e gravar** para criar `assets/musica/tema.mid` sem peso no heap `.ogg`; em **💥 Efeitos e ambiente**, adicione um laço de vento/chuva e ligue `Abafado atrás da parede` no som principal.
8. **Escreva e valide a lógica em Lua (`jogo.lua`):** Em **📜 Lógica (Lua) → 📝 Texto (`jogo.lua`)**, inicialize música, luz e HUD em `iniciar()`, atualize gameplay em `quadro(n)`, adicione seu `PERCURSO` para validação automática de FPS e clique em **✔ Conferir no Lua do PC**.
9. **Compile, jogue e confira métricas (`▶ Testar e lançar`):** Clique em **▶ Jogar no Play!** (ou **`▶ Jogar`** no topo). Leia no log as linhas `PACOTEPICO`, `VU1PICO` e o selo `Último teste` no rodapé garantindo `>= 58 fps` (`<= 20 ms`). Visite **📊 Hardware e VRAM** para ver quanto sobrou dos **4 MB** do GS.
10. **Entregue para emulador ou console real:**
    - Para testar na TV com **ps2link**: abra **📡 Console**, grave o `ps2link` no pendrive, informe o IP do PS2 e envie direto da rede (use **↻ Atualizar ao vivo** + `L3+R3`).
    - Para jogar pelo pendrive no **Open PS2 Loader (OPL)**: gere a **ISO de Entrega** em **💿 Disco, capa e saves** (`ENTREGA=sim`, sem autotestes `dev`), copie o `.iso` para `DVD/` e a capa gerada (`ART/<ID>_COV.png`) para `ART/` do pendrive!

---

## 7. Novos Módulos Universais no Studio PS2 e Referência RenderWare

1. **🧱 Blocos Orgânicos (`🧱 Modelos 3D → 📐 Criar e otimizar`):**
   - Gere bases anatômicas **Humanoide (16 peças)**, **Criatura/Monstro quadrúpede** ou peças avulsas (cápsula, torso, cabeça, membro afunilado, mão/pata, cauda, garra, toro) com suavização Taubin anti-quadradão direto em `assets/ia/`.
2. **🎙 Estúdio de Dublagem & Voz DSP (`🔊 Som → 🔈 Sons do jogo`):**
   - Transforme gravações `.wav` (ou efeitos selecionados) em voz feminina doce, voz de criança, máscara de gás, rádio militar, monstro, robô, fantasma ou idoso e grave direto em `.vag` (`assets/sons/`) pronto para `ps2.voz("sons/<nome>")`.
3. **🚪 Passagens em Fundos Pré-Renderizados e RenderWare (`🗺 Mundo → 🏠 Cena`):**
   - Em **🖼 Fundo pré-renderizado**, adicione **Passagens** (portas, estradas ou caminhos) gerando `ps2.porta(...)` em `scripts/fundos_gerado.lua` para interligar telas de câmera fixa sem cortes.
   - Em **🧱 Sala RenderWare**, configure textura até `256×256 px` (`PSMT8` + CLUT em `512 KB` VRAM), velocidades **UVAnim (`ps2.rw_uv_anim`)** e **MatFX (`ps2.rw_matfx`)** por modelo.
4. **🧩 Sistemas Universais (`📜 Lógica (Lua) → 🧩 Sistemas Universais`):**
   - Configure visualmente (sem escrever código manual) o **Ciclo 24h**, **Partículas Flipbook**, **Tentáculos Morpha**, **Física Interativa 1-clique** (caixa empurrável + placa, elevador, escada, água com oxigênio), **7 tipos de Enigmas**, **Arsenal + Loja NPC + Batalhas por Turnos**, **Layout do HUD + Minimapa** e **Árvore de Diálogos**, gerando `sistemas_ps2.json` e `scripts/sistemas_ps2_gerado.lua`.
5. **🚀 Publicador Final PS2 (`▶ Testar e lançar → 💿 Disco, capa e saves`):**
   - Use **🚀 Conferir prontidão e publicar pacote OPL + ISO** para validar erros com `Ps2Prontidao`, compilar a variante de entrega e empacotar ELF + ISO + estrutura OPL.

