# Arquitetura da Vektor Engine

**Nome (22/11/2026):** a engine de PS1 e de PS2 se chama **Vektor Engine** (antes, de 07/11 a 22/11, Rumble Dex Engine; no começo, PS1 Engine Studio). A troca foi só no que aparece, a pedido do usuário: o Studio, os executáveis da raiz (`PS1VektorStudio.exe` e `PS2VektorStudio.exe`), os jogos, o vídeo da marca e os documentos. Os nomes internos continuam: as pastas e os projetos `Ps1Engine.*`, o `ps1cli`, os marcadores `PS1ENGINE:`/`PS2ENGINE:` que os gates leem e os comentários do código gerado.

**Atualizado em:** 2026-10-10 (capítulos 1 a 5 da documentação externa; antes: tarefa T10.1 do [PLANO_DE_CORRECAO.md](PLANO_DE_CORRECAO.md))
**Documentação para usuários:** guia `docs/GUIA_PASSO_A_PASSO.md` e referência completa `docs/DOCUMENTACAO_TECNICA_COMPLETA.md` (hardware, módulos, formatos).
**Como foi gerado:** a árvore vem de `python tools/verify/arvore.py` (a partir de `git ls-files`), não de memória. Todo caminho citado entre crases neste documento é conferido por `python tools/verify/verify.py docs`.
**Estado de cada parte:** [PROGRESS.md](PROGRESS.md). **Histórico:** a versão anterior deste documento descrevia módulos inexistentes ou de fachada; ela está no histórico do git (commit `c4aee3a`).

---

## 1. Visão geral

Uma engine para criar jogos de **PlayStation 1** (o suporte a PS2 está **fora do escopo**). Manual de uso: `docs/MANUAL_DE_USO.md`. O fluxo de ponta a ponta, todo verificado:

```
 Studio Avalonia (C#)        ps1cli (C#, saída --json)
        │                          │
        └────────────┬─────────────┘
                     ▼
            Ps1Engine.Core (C#)
   ┌─────────────────┼──────────────────────────────┐
   │ AssetCdStager   │ Ps1ProjectBuilder             │ conversores: TIM / VAG / TMD
   │ valida assets e │ make all iso no projeto:      │ (BMP / WAV / OBJ → formatos PS1)
   │ copia p/ cd/    │  mipsel-none-elf-gcc → ELF    │
   └─────────────────┤  elf2exe → PS-X EXE           │
                     │  tools/cdrom_master.py → ISO  │
                     │ lê output.map real, valida    │
                     │ EXE e imagem de CD            │
                     └──────────────┬────────────────┘
                                    ▼
                  projects/<Jogo>/output/game.bin + game.cue
                                    ▼
                 DuckStation (BIOS real) → boot e renderização
```

O mesmo fluxo é auditado pela esteira `tools/verify/verify.py` (gates em [GATES.md](GATES.md)).

## 2. Árvore do repositório (ativa)

Gerada por `python tools/verify/arvore.py --depth 2 --exclude _arquivado --exclude docs/historico`, com comentários:

```text
vektor-engine-ps1-ps2/
├── projects/MeuJogoPS1/      Jogo de referência (C99, MIPS). Ver 3.1
├── engines/ps2/              Engine de PS2, separada do PS1 (modelo3d em C com o ps2sdk). Ver 3.9
├── projects_ps2/             Projetos de PS2 (marca ps2projeto.json). Ver 3.9
├── runtime/                  Demo do runtime (cubo 3D: HAL de vídeo, áudio, câmera, física). Ver 3.2
├── sdk/                      SDK único (subconjunto clean-room do PSn00bSDK) usado pelo jogo e pelo runtime. Ver 3.8
├── src/Ps1Engine.Studio/     Interface oficial (Avalonia 11). Ver 3.3
├── src/Ps1Engine.Core/       Biblioteca .NET: build, assets, conversores. Ver 3.4
├── src/Ps1Engine.Cli/        ps1cli: CLI com --json para automação e IA. Ver 3.5
├── tests/Ps1Engine.Tests/    os testes xUnit do PS1 (inclui builds reais em cópias temporárias e o Studio sem janela)
├── tests/Ps2Engine.Tests/    os testes xUnit do PS2, separados (a engine de PS2, a janela de PS2 do Studio, ISO, cartão, RenderWare)
├── tests/Comum/              o que os dois usam (o executor falso das IAs da Produção IA)
├── tools/                    cdrom_master.py, verify/, docsearch/, launcher/, env.ps1/.sh, elf2exe.exe
├── cd/                       Conteúdo do CD do demo do runtime (SYSTEM.CNF, ASSETS/)
├── config/                   specs.json (limites de hardware), engine_settings.ini
├── docs/                     MANUAL_DE_USO.md, automação do emulador, revisão dos handlers, linha de base, historico/
├── skills/                   Diretrizes para agentes de IA (texto)
├── claude/                   O plugin do Claude Code da engine (item 56a): skills de PS1/PS2; cópia em .claude/skills
├── docker/linux-ci/            O container da engine para o servidor Linux (compilar e testar, com o Claude Code dentro)
├── _arquivado/               Fachadas e artefatos falsos retirados (ver o README de lá)
├── Ps1EngineStudio.sln       Solution .NET (Core, Cli, Studio, Tests)
├── Directory.Build.props     net8.0, TreatWarningsAsErrors, analisadores
├── Makefile                  Atalho: make -C projects/MeuJogoPS1
├── ps1engine.exe             Lançador (fonte em tools/launcher/Launcher.cs)
└── GATES.md, PROGRESS.md, PLANO_DE_CORRECAO.md, AVALIACAO_ESTADO_REAL.md
```

## 3. Subsistemas

### 3.1 Jogo de referência: `projects/MeuJogoPS1/`

| Item | Papel |
|---|---|
| `projects/MeuJogoPS1/Makefile` | `make all` compila com `-Werror -msoft-float` e dependências de headers (`-MMD -MP`); `make iso` masteriza `cd/` com `tools/cdrom_master.py`, gravando as músicas de `music/*.wav` como faixas CD-DA e, se existir, o `license/LICENSE*.DAT` do usuário na área de sistema. Falha do `elf2exe` derruba o build. |
| `engines/ps1/src/main_autotestes.c`, `engines/ps1/src/main_autotestes.h`, `engines/ps1/src/main_data.c` | P08 (21/11/2026): os autotestes (e as funções que só eles usam) e as tabelas fixas, tirados do `engines/ps1/src/main.c` sem mudar nenhuma linha. O `engines/ps1/src/main.c` os inclui (os autotestes no fim, as tabelas no lugar delas): é o mesmo arquivo compilado, as `static` continuam `static`, e o build de entrega sai com o mesmo código. Não entram no `ENGINE_C` (um `#error` impede compilar sozinho) |
| `engines/ps1/src/main.c` | Laço principal (desde o P08, o `GameplayUpdate` em 8 passos `Quadro_*`) com double buffering, OT e `POLY_F4` (cores com a neblina da GTE). Imprime marcadores TTY (`PS1ENGINE:INIT_*`, `BOOT_OK`, `FRAME n`, `PERF`), roda os autotestes da esteira (CD, textura, Sound RAM, reverb, sons, CD-DA, atmosfera, raster, desalinhado, neblina em bitmap, memory card) e a sonda de framebuffer (`FB_PROBE`, lê a VRAM com `StoreImage`) |
| `engines/ps1/src/assets.c` | Escrito à mão: carrega TIM, HMD e os sons VAG **do CD em tempo de execução** (`CdSearchFile` + `CdRead`), conferindo os sons por leitura da Sound RAM |
| `engines/ps1/src/spu_audio.c` | Sound RAM (blocos de 64 bytes), vozes, pitch pela taxa do VAG, reverb oficial por sala |
| `engines/ps1/src/cd_audio.c` | Música de CD: `CdlGetTD` → `CdlSetloc` → `CdlPlay` sem parâmetro; repetição no `CdlDataEnd`; fades em ponto fixo |
| `engines/ps1/src/atmosphere.c` | Neblina pela GTE (`SetFogNearFar` da Sony, DPCS), cor de fundo e FOV por sala |
| `engines/ps1/src/fog_layer.c` | Camada de neblina em bitmap: semitransparência ABR, texture window e UV scroll |
| `engines/ps1/include/ps1_profiler.h` | Custo do quadro em linhas de varredura (Timer 1 em Hblank, só leitura) |
| `engines/ps1/src/memcard.c` | Save e load reais pela BIOS (`bu00:`); autoteste `MCTEST` nos builds da esteira |
| `projects/MeuJogoPS1/include/world_rooms.h` | API do grafo de salas (canônica, igual à gerada pelo Core) |
| `engines/ps1/src/world_rooms.c` | Implementação do runtime de salas (escrita à mão; nunca gerada) |
| `projects/MeuJogoPS1/src/world_rooms_data.c` | Dados das salas (gerados pelo `WorldBuilder` a partir do `projects/MeuJogoPS1/rooms.json`; só sobrescreve se o arquivo tiver o marcador do gerador) |
| `projects/MeuJogoPS1/rooms.json` | Mundo do jogo: salas (limites em metros, cena, atmosfera, áudio) e portais (área e chegada). Fonte única; editado pelo Grafo de Salas e pelo Viewport 3D |
| `projects/MeuJogoPS1/scenes/sala_<id>.ps1scene.json` | Cena do Viewport 3D de cada sala (cenário, entidades, câmera do jogo) |
| `engines/ps1/src/room_render.c` | Desenho da sala no PS1: TMD da sala e das entidades lidos do CD, câmera da sala, NCLIP, OT, luz, neblina e divisão dos triângulos que estouram a tela |
| `src/Ps1Engine.Core/Scene/MeshEditing.cs` | Modo Edição do Viewport: seleção de vértices/faces, operações de malha (extrudar, criar face, mesclar, apagar, duplicar, subdividir, virar, pintar), escolha com o mouse e G/R/S de vértices |
| `src/Ps1Engine.Core/Scene/Animation.cs` | Clipes de animação (chaves, interpolação linear/esférica) e `CharacterRig` (raiz, peças, pose, espaço do personagem) |
| `src/Ps1Engine.Core/Scene/CharacterPresets.cs` | Personagens prontos de peças rígidas (Soldado, Humano) com 7 clipes |
| `src/Ps1Engine.Core/World/CharacterBuilder.cs` | Grava personagens em `projects/MeuJogoPS1/characters/` e gera `projects/MeuJogoPS1/src/characters_data.c` (malhas e poses por quadro em matrizes da GTE) |
| `src/Ps1Engine.Core/Audio/SoundLibrary.cs` | Catálogo da biblioteca de sons local (cabeçalhos WAV, família/tipo/uso/estilo, medição, relatório) |
| `src/Ps1Engine.Core/Audio/GameSounds.cs` | Espaços de som do jogo, `projects/MeuJogoPS1/sounds.json`, conversão (taxa com filtro, corte, VAG) e o banco gerado |
| `engines/ps1/src/sound_bank.c` | Banco de sons no PS1: VAG do CD para a Sound RAM (conferido) e `Sound_Play` pelo nome; banco vazio em `engines/ps1/src/sound_bank_default.c` |
| `src/Ps1Engine.Core/Input/GameControls.cs` | Controles do jogo: ações, botões, analógico, `projects/MeuJogoPS1/controls.json`, conferência de conflitos, a conta do controle e o gerador de `projects/MeuJogoPS1/src/controls_data.c` |
| `engines/ps1/src/input_map.c` | Mapa de botões e analógico no PS1 (mesma conta do Studio), lido uma vez por quadro (`engines/ps1/include/input_map.h`) |
| `src/Ps1Engine.Core/Scene/Props.cs` | Objetos prontos de cenário (paredes, porta, escada, casa, móveis, poste, árvore, cerca), leves e sem textura |
| `src/Ps1Engine.Core/World/PointLight.cs` | Luzes pontuais (postes): definição, tipos prontos, exportação para o C e a conta inteira do jogo (`PointLightMath`) |
| `src/Ps1Engine.Core/World/WorldLight.cs` | Luz da sala (direção, cor e ambiente por canal, predefinições) e a mesma conta do jogo para a Prévia PS1 |
| `src/Ps1Engine.Core/Textures/TextureLibrary.cs` | Biblioteca de texturas do projeto (`tex_*.tim`), exemplos gerados, decodificação de TIM e importação |
| `src/Ps1Engine.Core/Textures/TextureMapping.cs` | UV por projeção em caixa e corte por repetição (cada pedaço usa a textura uma vez) |
| `src/Ps1Engine.Core/Textures/TexturePlan.cs` | Lugar das texturas na VRAM (igual ao estágio do CD) e a malha com UV/TSB/CBA para o TMD |
| `src/Ps1Engine.Studio/MainWindow.Texturas.cs` | Painel de textura do Viewport (escolher, repetição, importar) |
| `src/Ps1Engine.Core/World/Ps1Budget.cs` | Regra padrão de peso do PS1 (processador pelo custo medido no jogo, buffer, personagens, RAM, VRAM, Sound RAM) |
| `src/Ps1Engine.Studio/RasterDrawOperation.cs` | Entrega cada quadro do rasterizador ao compositor do Avalonia com a sua própria cópia dos pixels |
| `src/Ps1Engine.Studio/MainWindow.EditorCodigo.cs` | O editor de código da aba 📝 Editor C/C++: o `TextEditor` do **AvaloniaEdit** (pacote `Avalonia.AvaloniaEdit` 11.0.6, licença MIT; só desenha as linhas à vista, com os números de linha), o desfazer por arquivo (o Ctrl+Z/Ctrl+Y é pego antes do desfazer do AvaloniaEdit) e a conferência das regras de silício, 0,4 s depois da última tecla e só com a aba à vista |
| `engines/ps1/src/health_hud.c` | Barra de vida com 4 estilos (ECG, barra segmentada, retrato, orbe), rastro do dano e troca de estilo (`engines/ps1/include/health_hud.h`) |
| `src/Ps1Engine.Core/Hud/GameHud.cs` | `projects/MeuJogoPS1/hud.json` (o estilo do jogo, um só) → `projects/MeuJogoPS1/src/hud_data.c` e o retrato provisório `projects/MeuJogoPS1/assets/textures/hud_rosto.tim` |
| `src/Ps1Engine.Core/Scene/StickFigure.cs` | Boneco palito de um personagem de peças (aba Controles) |
| `engines/ps1/src/game_combat.c` | Vida do jogador, zonas de perigo, inimigos (perseguir, atacar, voar), tiro e barra de vida (`engines/ps1/include/game_combat.h`) |
| `src/Ps1Engine.Core/Scene/CharacterProfile.cs` | Perfil de jogo do personagem (papel, movimento, vida, dano, velocidades, visão, alcance) |
| `src/Ps1Engine.Core/World/CText.cs` | Texto para literais C gerados (UTF-8 escapado, igual em todos os geradores) |
| `engines/ps1/src/character.c` | Personagens no PS1: tocar clipe, avançar pelo tempo de vídeo, desenhar as peças (`engines/ps1/include/characters.h`) |
| `src/Ps1Engine.Core/World/WorldBuilder.cs` | Gera o mundo do jogo (TMD por sala, entidades, câmera, orçamento, `projects/MeuJogoPS1/src/world_rooms_data.c`); chamado pelo F5, pelo `ps1cli assets` e pelo `Ps1ProjectBuilder` |
| `projects/MeuJogoPS1/assets/` | Fontes dos assets (textures/*.tim, models/*.tmd, audio/*.vag); OBJ/WAV de origem em `projects/MeuJogoPS1/assets/source/` |
| `projects/MeuJogoPS1/cd/` | Conteúdo do CD: SYSTEM.CNF (gerado pelo Makefile), MAIN.EXE (copiado), `projects/MeuJogoPS1/cd/ASSETS/` (preparado pelo AssetCdStager) |
| `projects/MeuJogoPS1/ps1_custom.ld` | Linker script (RAM a partir de `0x80010000`) |

Executável atual: `.text` 73.468 B, `.rodata` 13.408 B, `.bss` 949.024 B. Boot verificado no DuckStation (gate G7).

### 3.2 Runtime: `runtime/`

| Item | Papel |
|---|---|
| `runtime/src/backend_ps1.c` + `runtime/include/engine_hal.h` | HAL de vídeo: double buffering 320x240, OT de 4096 entradas, pool de 128 KB por buffer, `HAL_RenderMeshF4` (projeção GTE, culling NCLIP, `POLY_F4`), `HAL_EndFrame` (`DrawSync` / `VSync` / `DrawOTag`) |
| `runtime/src/main.c` | Demo: cubo colorido posicionado pela física Q16.16, girando; mesmos marcadores TTY e sonda de framebuffer |
| `runtime/ps1_custom.ld` | Linker script; o `.sbss` fica junto do `.sdata` (alcance do `$gp`) |
| `runtime/Makefile` | `make all` e `make iso` (usa `cd/` da raiz e o SDK de `sdk/`) |
| `runtime/src/audio_spu.c`, `runtime/src/camera.c`, `runtime/src/physics.c` | Áudio, câmera orbital e física Q16.16 do demo (os únicos módulos além do HAL que entram no executável) |
| `runtime/include/sony_compat.h` | Nomes estilo Sony (`SetGeomOffset`, `RotTransPers4`, `SetPolyF4`...) implementados com o PSn00bSDK |

Os ~100 módulos que compilavam sem entrar no executável (provado por executável idêntico byte a byte) estão em `_arquivado/runtime_nao_usado/` (DT-19).

### 3.3 Studio: `src/Ps1Engine.Studio/`

| Item | Papel |
|---|---|
| `src/Ps1Engine.Studio/ProjectContext.cs` | Fixa o diretório de trabalho na raiz do repositório e guarda o projeto ativo (`--project` ou `projects/MeuJogoPS1`) |
| `src/Ps1Engine.Studio/MainWindow.axaml` / `src/Ps1Engine.Studio/MainWindow.axaml.cs` | Interface. O code-behind foi dividido (DT-26) em arquivos `partial` por tema: MainWindow.Build.cs (build real, F5, toolchain, ISO), MainWindow.Projeto.cs, MainWindow.Emulador.cs, MainWindow.Malhas.cs, MainWindow.Salas.cs, MainWindow.Silicio.cs, MainWindow.EditorCodigo.cs, MainWindow.Log.cs, MainWindow.Estado.cs, MainWindow.Ativos.cs e MainWindow.Director*.cs (introdução, menu, mundo, créditos, memory card). F5 = salvar → grafo de salas → assets no CD → build real → emulador |
| `docs/STUDIO_HANDLERS.md` | Revisão dos 324 handlers de botão |
| `src/Ps1Engine.Studio/ViewModels/` + `src/Ps1Engine.Studio/Views/` | Padrão MVVM (T11.2, com `CommunityToolkit.Mvvm`), uma parte por vez. A **view** (`src/Ps1Engine.Studio/Views/*.axaml`) só liga campos com `{Binding}` compilado (`x:DataType`). O **view model** (`ViewModels/*ViewModel.cs`, `ObservableObject`) guarda a regra e recebe por funções o que precisa da janela (ler e gravar), então é testado sem janela. O `MainWindow.<Tema>.cs` só cria os dois e os liga. Prontos: a lanterna (`FlashlightViewModel` + `FlashlightPanel`), a Estrutura do jogo do Game Director (`GameStructureViewModel` + `GameStructurePanel`, com as Opções e as larguras), a neblina em imagem da sala (`FogImageViewModel` + `FogImagePanel`), girar a seleção (`RotateViewModel` + `RotatePanel`), a aba IA (`AiScriptViewModel` + `AiPanel`) a aba ▶ Jogar (`PlayViewModel` + `PlayPanel`, com `src/Ps1Engine.Studio/Play/` para encaixar o DuckStation) e a aba 🤖 Produção IA (`IaProducaoViewModel` + `IaProducaoPanel`; o orquestrador fica em `src/Ps1Engine.Core/Producao/`). As outras abas continuam em code-behind e migram uma por vez (DT-82) | Para cada um: o view model testado sem janela e a tela de verdade ligada nos dois sentidos (`FlashlightViewModelTests`/`FlashlightTests`, `GameStructureTests`, `FogImageViewModelTests`/`FogImageTests`, `RotateSelectionTests`, `AiCompilerTests`) |
| `src/Ps1Engine.Studio/Viewport3DControl.cs` + `src/Ps1Engine.Studio/MainWindow.Viewport.cs` | Viewport 3D: desenho da cena (rasterizador próprio em paralelo em `src/Ps1Engine.Studio/SoftRaster.cs`: z-buffer na edição; na prévia PS1, 240 linhas, 15 bits e pintor como a Ordering Table; luz simples, arame), navegação com os atalhos do Blender, arrastar e soltar, painel de limites e conversão para TMD. Plano dos capítulos em `docs/VIEWPORT_3D.md` | `Viewport3DTests`, `ViewportEditingUiTests` (Studio headless: cliques, arrastos, teclas e imagens) |

Publicação: `dotnet publish src/Ps1Engine.Studio -c Release -o tools/bin/studio`. O lançador `ps1engine.exe` abre `tools/bin/studio/Ps1Engine.Studio.exe` e falha com código 1 se ele não existir (sem *fallback*).

### 3.4 Core: `src/Ps1Engine.Core/`

| Pasta / arquivo | Papel | Testado por |
|---|---|---|
| `src/Ps1Engine.Core/Build/Ps1ProjectBuilder.cs` | Build real: toolchain → lint de float → assets → `make all iso` → `output.map` real → valida EXE e ISO. Diagnósticos do GCC estruturados | `CliContractsTests` (builds reais de cópias temporárias) |
| `src/Ps1Engine.Core/Build/ToolchainManager.cs` | Localiza e **executa** GCC MIPS, make, python e elf2exe; `WorkspaceLocator` acha a raiz | `ToolchainManagerTests` |
| `src/Ps1Engine.Core/Build/ProcessRunner.cs` | Processos externos com timeout e captura | Usado pelos acima |
| `src/Ps1Engine.Core/Assets/AssetCdStager.cs` | Valida assets e copia para cd/ASSETS/&lt;TIPO&gt;/ (nomes 8.3); gera include/assets_cd_paths.h no projeto | `AssetCdStagerTests` |
| `src/Ps1Engine.Core/Assets/AssetValidator.cs` | Validação estrutural TIM/TMD/VAG | `AssetCdStagerTests` |
| `src/Ps1Engine.Core/Assets/Textures/TimTextureCompiler.cs` | TIM 4/8 bpp com paleta por *median cut* | `TimQualityTests`, `AssetPipelineTests` |
| `src/Ps1Engine.Core/Sprites/SpriteFerramentas.cs` | O `ps1cli sprite` (item 56b): recorte do fundo, aparar, encaixar sem borrar, pixelar numa paleta (as k-médias no CIELAB do `Ps2Paleta`), contorno, folha e fatiamento, animação simples, textura que emenda, prévia; grava os quadros em `assets/sprites/<nome>/` para o PS1 e o PS2 | `SpriteFerramentasTests` |
| `src/Ps1Engine.Core/Video/Vitrine.cs` | O `ps1cli vitrine` (item 56e): grava a janela do emulador (gdigrab, só no Windows) e monta o MP4 do roteiro (o vitrine.json: títulos, fusões, música, créditos, marca) pelo FFmpeg do projeto | `VitrineTests` |
| `src/Ps1Engine.Core/Assets/Textures/BmpReader.cs` | BMP 24/32 bits | via CLI |
| `src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs` | VAG (cabeçalho big-endian, ADPCM do SPU; SNR 48,3 dB) | `VagRoundTripTests` |
| `src/Ps1Engine.Core/Assets/Audio/WavReader.cs` | WAV PCM 16 bits | via CLI |
| `src/Ps1Engine.Core/Assets/Compilers/TmdWriter.cs` | TMD (F3 com luz, normais Q12, cor por face) | `TmdWriterTests` |
| `src/Ps1Engine.Core/Scene/` | Leitura de modelos para o viewport e para a conversão: OBJ, glTF/GLB, FBX binário, PLY e TMD em metros nos eixos do PS1 (`ModelLoader`), limites do TMD (`ModelReport`), câmera orbital (`OrbitCamera`), cena editável com histórico e hierarquia (`SceneDocument`), G/R/S do Blender (`TransformSession`), primitivas (`Primitives`) e arquivo de cena com extensão .ps1scene.json (`SceneFile`) | `ModelLoaderTests` (arquivos exportados pelo Blender), `OrbitCameraTests`, `SceneEditingTests` |
| `src/Ps1Engine.Core/Assets/Model/ObjReader.cs` | Wavefront OBJ | `TmdWriterTests` |
| `src/Ps1Engine.Core/Silicon/Ps1AtmospherePresets.cs` + `src/Ps1Engine.Core/Silicon/Ps1GteDepthQueuing.cs` | Presets de atmosfera (espelho da tabela do jogo) e neblina da GTE no formato dos registradores (DQA 1.7.8, DQB 24 bits, saturação da divisão) | `AtmospherePresetsTests`, `ReferenceMathTests` + `ATMOTEST` no emulador |
| `src/Ps1Engine.Core/Audio/SpuReverbPresets.cs` | Presets oficiais de reverb da SPU (tamanhos da Sony + 32 registradores do psx-spx); fonte única do Core e do Studio, igual à tabela em C do jogo | `SpuReverbPresetsTests` (inclui comparação com o `engines/ps1/src/spu_audio.c`) + `REVERBTEST` no emulador |
| `src/Ps1Engine.Core/Assets/Save/MemoryCardFormat.cs` | Memory card do PS1: cabeçalho "SC" (título Shift-JIS, ícone), imagem de cartão de 128 KB, validação e código C do save | `MemoryCardFormatTests` + `.mcd` gravado pelo jogo no DuckStation (gate `emulator`, validado por `tools/verify/memcard_check.py`) |
| `src/Ps1Engine.Core/World/WorldRoomsCodegen.cs` | Header canônico e dados do grafo de salas | `WorldRoomsCodegenTests` (+ compilação MIPS manual) |
| `src/Ps1Engine.Core/Director/` (16 arquivos) | Exportadores do "Game Director" (intro, menu, créditos, save, mundo, FMV etc.) | **Não auditados** nesta correção |
| `src/Ps1Engine.Core/Silicon/`, `src/Ps1Engine.Core/Physics/`, `src/Ps1Engine.Core/MathFix/`, `src/Ps1Engine.Core/CdRom/`, `src/Ps1Engine.Core/Controllers/`, `src/Ps1Engine.Core/Audio/` | Cálculos de apoio usados pelos inspetores do Studio | Testes de bloco existentes (valores não conferidos contra referência; T11.3) |

### 3.5 CLI: `src/Ps1Engine.Cli/`

`ps1cli` (publicado em `tools/bin/ps1cli.exe`; atalho `ps1cli.cmd`). Todos os comandos aceitam `--json` e devolvem código de saída diferente de 0 em erro:

| Comando | Faz |
|---|---|
| `ps1cli toolchain` | Executa cada ferramenta e lista versões ou o que falta |
| `ps1cli convert texture <in.bmp> <out.tim> [--bpp 4\|8]` | BMP → TIM |
| `ps1cli convert audio <in.wav> <out.vag>` | WAV → VAG |
| `ps1cli convert mesh <in.obj> <out.tmd> [--scale 1024]` | OBJ → TMD |
| `ps1cli assets [projeto]` | Valida os assets e prepara `cd/ASSETS` |
| `ps1cli build [projeto]` | Build real; erros do GCC estruturados (arquivo, linha, coluna) |
| `ps1cli sprite <comando>` | As ferramentas de sprite do item 56b (`src/Ps1Engine.Cli/ProgramSprite.cs`); `projeto` grava em `assets/sprites/<nome>/` |
| `ps1cli vitrine gravar\|modelo\|conferir\|montar` | O vídeo vitrine do item 56e (`src/Ps1Engine.Cli/ProgramVitrine.cs`) |

### 3.6 Ferramentas e verificação: `tools/`

| Item | Papel |
|---|---|
| `tools/cdrom_master.py` | Masterizador ISO9660 Mode 2 Form 1 (path tables; EDC/ECC validados contra um disco real), faixas CD-DA (`--audio-track`) e área de sistema com a licença do usuário (`--system-area`). Testes em `tools/verify/tests/test_cdrom_master.py` |
| `tools/docsearch/docsearch.py` | Busca (RAG, SQLite FTS5/BM25) na documentação externa (Sony, psx-spx) e nos docs e headers do projeto; o índice fica em `DocumentaçãoExterna/` (não versionado) |
| `tools/verify/verify.py` | Esteira de gates (build do zero em cópia limpa; SKIP não aprova) |
| `tools/verify/emulator.py` | Boot no DuckStation com leitura do log TTY (método em `docs/EMULADOR_AUTOMACAO.md`); qualquer `PS1ENGINE:X FAIL` reprova |
| `tools/ps1debug/` | O depurador do PS1: o servidor MCP (`tools/ps1debug/servidor_mcp.py`, 36 ferramentas) sobre o GDB do DuckStation (`tools/ps1debug/gdb.py`), a leitura das portas de E/S e da VRAM por rotina injetada (`tools/ps1debug/injetor.py`), o desmontador MIPS (`tools/ps1debug/mips.py`), o ELF (`tools/ps1debug/elf.py`), os decodificadores do psx-spx (`tools/ps1debug/hardware.py`) e o diagnóstico (`tools/ps1debug/diagnostico.py`); registrado no `.mcp.json`. Ver `docs/DEPURADOR_PS1.md` |
| `tools/verify/depurador.py` | O gate `depurador`: o jogo compilado numa cópia limpa e o servidor MCP chamado pelo protocolo |
| `tools/verify/auditoria.py` | O gate `auditoria`: o código das duas engines contra a aplicação (os mapas `docs/MAPA_DA_ENGINE_PS1.md` e `docs/ps2/MAPA_DA_ENGINE_PS2.md`, o guia do Lua, as áreas dos autotestes, as opções do projeto e as abas do Studio) |
| `tools/verify/arvore.py` | Árvore do repositório a partir do git |
| `tools/claude/sincronizar_skills.py` | Copia as skills do plugin (`claude/plugin-engine-ps/skills/`) para `.claude/skills/`; o gate `docs` confere que estão iguais (item 56a) |
| `docs/notas_de_campo/LEIAME.md` | As notas de campo locais do hardware (item 56d), uma por assunto, com a prova de cada fato |
| `tools/launcher/Launcher.cs` | Fonte do `ps1engine.exe` (`csc.exe -target:winexe`) |
| `tools/env.ps1`, `tools/env.sh` | PATH da sessão (GCC MIPS, w64devkit, .NET do usuário) |
| `tools/elf2exe.exe` | Conversor ELF → PS-X EXE (PSn00bSDK) |
| `_arquivado/blender_harness/` | Script do Blender arquivado em 2026-10-11 (o JSON dele não era lido por nada; o Studio importa glTF/FBX/OBJ do Blender direto) |
| `tools/verify/memcard_check.py` | Verificador independente de imagens de memory card (usado pelo gate do emulador) |

### 3.7 Cópias antigas (resolvido no DT-27)

As cópias que existiam na raiz (pastas include, src/sdk e src/shared, arquivos src/*.c e o linker script), no runtime (src/sdk, include/sdk e headers duplicados) e o script que as espalhava (integrate_sdk.py) estão em `_arquivado/sdk_duplicado/`.

### 3.8 SDK único: `sdk/`

| Item | Papel |
|---|---|
| `sdk/src/` | Fontes do subconjunto clean-room do PSn00bSDK (MPL-2.0): crt0, GPU, GTE, SPU, interrupções, driver de CD `psxcd_*`, chamadas da BIOS, libc mínima |
| `sdk/include/` | Headers do SDK (psxgpu.h, psxgte.h, psxcd.h, psxapi.h...) |

Cada projeto compila os fontes do SDK nos **próprios** objetos (`build/sdk_*.o`), com as próprias flags (o runtime usa `-G16`, o jogo não). O caminho é a variável `SDK_DIR` do Makefile (padrão ../../sdk nos projetos e ../sdk no runtime).

### 3.9 Engine de PS2: `engines/ps2/` (separada do PS1)

PS1 e PS2 **nunca se misturam**. Nada do C do PS1 (`projects/`, `runtime/`, `sdk/`) entra num jogo de PS2. O projeto de PS2 abre na janela própria (`src/Ps1Engine.Studio/Views/Ps2Window.axaml`), nunca na do PS1. Guias: `docs/ps2/COMO_CRIAR_JOGOS_PS2.md` (uso), `docs/ps2/MODULOS_DA_ENGINE_PS2.md` (cada módulo) e `docs/ps2/MAPA_DA_ENGINE_PS2.md` (os módulos por área, com o Lua, a aba e os autotestes).

| Item | Papel |
|---|---|
| `engines/ps2/modelo3d/` | O modelo de jogo 3D em C com o ps2sdk (AFL-2.0):<br>• tela 640x448 com zbuffer;<br>• chão, cubo Gouraud e o jogador (`engines/ps2/modelo3d/src/jogador.c`) com a câmera atrás dele;<br>• objetos da Produção IA com textura de 8 bits (`engines/ps2/modelo3d/src/modelos_ia.c`, gerado no build);<br>• som no SPU2 pelo `audsrv` (`engines/ps2/modelo3d/src/som.c`; os sons em `engines/ps2/modelo3d/src/sons_ia.c`, gerado);<br>• memory card (`engines/ps2/modelo3d/src/cartao.c`);<br>• arquivos do disco (`engines/ps2/modelo3d/src/disco.c`);<br>• texto na tela com a fonte do projeto (`engines/ps2/modelo3d/src/texto.c`; o atlas em `engines/ps2/modelo3d/src/fonte_ps2.c`, gerado);<br>• o desenho pela VU1 (`engines/ps2/modelo3d/src/vu1.vsm`, microprograma próprio, e `engines/ps2/modelo3d/src/vu1.c`), pelo EE (`engines/ps2/modelo3d/src/recorte.c`) ou pelo ps2gl (`mundo_gl.cpp`), escolhido no `projects_ps2/MeuJogoPS2/ps2projeto.json`;<br>• o personagem animado (`engines/ps2/modelo3d/src/personagem.c`: o boneco ou o importado com esqueleto de `engines/ps2/modelo3d/src/personagem_ia.c`, gerado);<br>• scripts Lua (`engines/ps2/modelo3d/src/script.c`), teclado e mouse USB (`engines/ps2/modelo3d/src/usb.c`);<br>• vídeo Theora no EE (`engines/ps2/modelo3d/src/video.c`, `engines/ps2/modelo3d/src/tela_video.c`) e MPEG-2 no IPU (`engines/ps2/modelo3d/src/mpeg.c` com a cópia corrigida do `libmpeg` em `engines/ps2/modelo3d/src/libmpeg`), com o som em Vorbis (`engines/ps2/modelo3d/src/som_video.c`; o Ogg por `engines/ps2/modelo3d/src/ogg_leitor.c`);<br>• o Lua numa memória fixa (`engines/ps2/modelo3d/src/arena.c`: nada de malloc no laço do jogo);<br>• o build de depuração com o ps2gdb (`make DEPURAR=1`, licença só não comercial);<br>• música MIDI com SoundFont (`engines/ps2/modelo3d/src/musica.c`; os dados em `engines/ps2/modelo3d/src/musica_ia.c`, gerado);<br>• autotestes em `host:ps2engine.log`, entre eles o `TELATEST`, que lê a tela da VRAM |
| `projects_ps2/MeuJogoPS2/` | Projeto de PS2 padrão (criado por `ps1cli ps2 novo`) |
| `src/Ps1Engine.Core/Ps2/` | `Ps2Ferramentas` (onde estão o ps2dev e o Play!, caminho curto sem espaços, ambiente do make) e `Ps2Projeto` (criar, gerar o C dos modelos da IA, compilar, rodar no Play! e ler o registro) |
| `src/Ps1Engine.Core/Ps2/Ps2Iso.cs` | Gravador próprio de ISO9660 (o disco do jogo de PS2, boot pelo SYSTEM.CNF) |
| `src/Ps1Engine.Core/Ps2/RwDff.cs`, `src/Ps1Engine.Core/Ps2/RwTxd.cs`, `src/Ps1Engine.Core/Ps2/RwTxdPs2.cs`, `src/Ps1Engine.Core/Ps2/Ps2GsTabelas.cs`, `src/Ps1Engine.Core/Ps2/Ps2Importar.cs` | Leitores próprios de modelos (`.dff`) e de texturas (`.txd` de PC e de PS2; o mapa da memória do GS medido no GS) RenderWare, e o importador para a pasta assets/ia de um projeto de PS2 |
| `src/Ps1Engine.Core/Ps2/Ps2Cartao.cs`, `src/Ps1Engine.Core/Ps2/Ps2Pcsx2.cs`, `src/Ps1Engine.Core/Ps2/Ps2Console.cs`, `src/Ps1Engine.Core/Ps2/Ps2Musica.cs`, `src/Ps1Engine.Core/Ps2/Ps2Personagem.cs` | O cartão de memória do PS2 no PC (mymc reescrito), o PCSX2 como 2º emulador, o jogo num PS2 de verdade pelo ps2link (e o GDB pelo ps2gdb), o MIDI + SoundFont da música (geradores e moduladores), e o personagem com esqueleto (GLB com skin ou um personagem pronto do Studio) |
| `src/Ps1Engine.Core/Common/StudioInicio.cs`, `src/Ps1Engine.Studio/Views/InicioWindow.axaml`, `src/Ps1Engine.Studio/Views/Ps2Window.axaml` (+ `InicioViewModel`, `Ps2ProjetoViewModel`) | A tela inicial do Studio (continuar, abrir, novo com os blocos PS1 e PS2) e a janela do projeto de PS2 (projeto, conteúdo, script, jogar, console), separada da do PS1 |
| `src/Ps1Engine.Cli/ProgramPs2.cs`, `src/Ps1Engine.Cli/ProgramPs2Cartao.cs`, `src/Ps1Engine.Cli/ProgramPs2Console.cs` | `ps1cli ps2 status`, `novo`, `build`, `iso`, `run` (com `--emulador pcsx2`), `importar`, `cartao` e `console` |
| `src/Ps1Engine.Core/Producao/IaTipos.cs` | `IaPerfil`: os limites da esteira de IA por console. O PS2 tem mais faces, textura de 256 cores e voz a 24000 Hz |
| `src/Ps1Engine.Core/Producao/IaHumano.cs`, `src/Ps1Engine.Core/Producao/IaRig.cs`, `src/Ps1Engine.Core/Producao/IaGlb.cs` | O personagem humano por IA do PS2 (DT-122): a malha da IA de modelagem reduzida a 4.500 triângulos, a textura 256 da vista, o esqueleto do personagem pronto ajustado à malha (código próprio, até 2 ossos por vértice), as animações dele e o `.glb` que o jogador e os atores leem |
| `tools/ps2_setup/` | `tools/ps2_setup/instalar.sh` (ps2dev v2.0.0 e Play! 0.72, com SHA-256), `tools/ps2_setup/msys_dlls.py` (DLLs de 32 bits do MinGW), `tools/ps2_setup/ps2link.sh` (o ps2link) e `tools/ps2_setup/athenaenv.sh` |
| `tools/ps2_gs/`, `tools/ps2_musica/`, `tools/ps2_personagem/` | A sonda do mapa da memória do GS e o gerador das tabelas; o gerador da música de teste; o gerador do personagem de teste (GLB com skin) |
| `tools/ps2_setup/soundfont.py`, `tools/ps2_setup/ps2gdb.sh`, `tools/soundfonts/` | O SoundFont livre FluidR3_GM (MIT, do pacote oficial do Debian, conferido pelo SHA-256; fora do git) e o stub do ps2gdb (só para depurar) |
| `engines/ps2/modelo3d/src/terreno.c`, `src/Ps1Engine.Core/Ps2/Ps2Terreno.cs`, `src/Ps1Engine.Core/Ps2/Ps2Relevo.cs`, `tools/ia_workers/relevo_depth.py` | O terreno por mapa de altura (a grade em setores: os setores inteiros na tela pela VU1, os de fora não desenhados, o resto pelo recorte do EE) e o relevo de uma foto pelo Depth-Anything V2 Small (Apache-2.0, ONNX) |
| `engines/ps2/modelo3d/src/vu1.vsm` (`VU1Motor_Skin`) | O skin do personagem na VU1: a paleta de 30 ossos fica fixa em 896..1015 da memória de dados da VU1, a luz SH em 1016..1020, e o buffer duplo usa 0..895 |
| `engines/ps2/modelo3d/src/luz.c` (`VU1Motor_CorLuz`, `VU1Motor_TexLuz` e `VU1Motor_SkinLuz`) | A luz: 3 direcionais + ambiente somadas pelo EE numa matriz de harmônicos esféricos (4 colunas); a VU1 ilumina cada vértice pela normal, e o EE faz a mesma conta (`Luz_Cores`) para o recorte e o ps2gl. Ilumina os objetos da IA e o personagem |
| `src/Ps1Engine.Core/Ps2/Ps2ScriptIa.cs`, `src/Ps1Engine.Core/Ps2/Ps2TesteConsole.cs` | O script Lua pelo Qwen2.5-Coder-14B, conferido no Lua 5.4.6 do PC (`tools/ps2_lua/validar.lua`), e a ISO de teste do console (`ps1cli ps2 iso-teste`, o registro no cartão) |
| `tools/verify/ps2.py` | O gate `ps2`, escrito em Python, sem usar o C# |

As ferramentas ficam em `tools/ps2/`, fora do git.

## 4. Regras de hardware que o código cumpre (e que a esteira verifica)

| Regra | Onde é verificada |
|---|---|
| Sem `float`/`double` no código do PS1 | `-msoft-float -Werror` nos Makefiles; lint do `Ps1ProjectBuilder` |
| RAM do programa ≤ 1984 KB, scratchpad ≤ 1 KB | `ParseAndValidateMemoryMap` sobre o `output.map` real; `ASSERT` nos linker scripts |
| EXE válido (PS-X EXE coerente, corpo não vazio, não é ELF renomeado) | `verify.py runtime/game`, `Ps1ProjectBuilder.ValidatePsxExe` |
| Imagem de CD ISO9660 com BOOT válido e EDC correto | `verify.py iso`, `tools/cdrom_master.py` |
| Assets estruturalmente válidos | `verify.py assets`, `AssetValidator` |
| Boot, renderização e leitura de CD no hardware emulado | `verify.py emulator` |

Outras regras citadas em documentos antigos (limite de 256 bytes de pilha por função, CCN ≤ 10 etc.) **não são verificadas** automaticamente.

## 5. O que não está implementado

(Revisto em 2026-10-22 contra o PROGRESS e as dívidas: o 2D, o vídeo STR, o Multi-CD, a neblina em bitmap por sala, o
`.dff` com skin no PS2 e o fim da última faixa do disco já existem e têm prova; ver o PROGRESS.)

- **PS2:** a fase 1 e as rodadas seguintes estão feitas (ver `docs/ps2/`). Falta o teste num PS2 de verdade (o caminho
  existe: `ps1cli ps2 console` e a aba Console do Studio; falta o console do usuário: `docs/ps2/TESTE_NO_CONSOLE.md`).

  O código antigo de PS2 (backend, microprograma VU1, compiladores de malha e textura) e o formato PMDL continuam em `_arquivado/ps2_e_pmdl/` (DT-23/DT-24): a engine nova não usa nada deles.
- **Telemetria ao vivo do emulador:** os painéis CPU/GPU/FPS do Studio não leem o jogo rodando (mostram a RAM e o
  scratchpad do último build, lidos do `output.map`). O ▶ Jogar e o 🔴 Ao vivo (F6) existem; o desempenho medido vem do
  `PERF` no TTY dos autotestes.
- **Multi-CD:** existe (o campo "disco" da sala, um disco por vez e o `game.m3u`); a troca de disco pela tampa no
  DuckStation instalado precisa do menu dele (DT-150).
- **Download automático da toolchain:** os scripts procuram o GCC MIPS nas pastas conhecidas; não baixam sozinhos.
  **Verificação online de atualizações:** tirada a pedido (DT-119: não há servidor).
- **Game Director** (`src/Ps1Engine.Core/Director/`): o menu, os créditos e os gatilhos exportados compilam no jogo; a
  introdução exportada não é usada pelo jogo.
- **Áudio no jogo:** sons e música são carregados e tocados de verdade (autotestes `SFXTEST`, `CDDATEST` e `MUSICTEST`
  leem registradores e a posição do leitor); a audição humana não é verificada automaticamente.
- **HMD completo:** arquivado; o personagem do PS1 é de peças rígidas.

## 6. Material arquivado

Ver `_arquivado/README.md`: Studio C99/Raylib de fachada, Modern Studio C++ com ImGui falso, esteira antiga de validadores, imagens de CD vazias, TMD sem geometria e o driver de CD quebrado. O `PROGRESS.md` antigo está em `docs/historico/`.

## 7. Riscos conhecidos

| Risco | Mitigação atual |
|---|---|
| Código C triplicado (raiz × runtime × jogo) divergia com o tempo | Resolvido (DT-27): SDK único em `sdk/`; cópias em `_arquivado/sdk_duplicado/` |
| Code-behind do Studio com 12 mil linhas num arquivo | Resolvido em parte (DT-26): dividido em arquivos por tema; o MVVM (T11.2) começou pela lanterna (`src/Ps1Engine.Studio/ViewModels/`, `src/Ps1Engine.Studio/Views/`) e as outras abas migram uma por vez |
| Módulos do runtime compilam, mas não são exercitados em execução | Cada módulo novo deve entrar no demo ou ganhar teste no emulador |
| Gate do emulador depende das configurações de log do DuckStation do usuário | `verify.py emulator` devolve SKIP (que não aprova) explicando o que falta |
