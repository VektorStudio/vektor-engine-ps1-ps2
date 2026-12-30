# Análise das funcionalidades existentes

**Data:** 2026-10-10 · **Regra que originou este documento:** antes de implementar ou alterar qualquer função, ela é analisada e debatida, e só é implementada com o aval do usuário (ver `CLAUDE.md`).

Cada funcionalidade foi analisada com as mesmas perguntas: **vale a pena?** · **já existe algo igual ou parecido?** · **melhor modificar o que existe?** · **é ruim ou dispensável?** · **pode quebrar algo?** · **dificuldade** (P = até 1 h, M = 1 a 3 h, G = 3 h ou mais).

As evidências vêm do código e do mapa do linker (`output.map`) de 2026-10-10. **Nada aqui foi implementado.** Cada item vira uma pendência que **aguarda debate e aval** (seção 4).

---

## 1. Bugs novos encontrados nesta análise

Estes são correções, não funções novas. Pertencem ao escopo já aprovado no `PLANO_DE_CORRECAO.md` (nenhum botão pode fingir sucesso), mas, pela regra nova, só vou mexer neles com o seu ok.

| ID | Onde | Problema | Impacto | Correção proposta | Dif. |
|---|---|---|---|---|---|
| **R-46** | Studio → Ateliê → "Salvar Malha no Projeto" (`OnSaveTmdToProjectClick`) | Grava `HERO_KNIGHT.TMD` com 128 bytes (cabeçalho + zeros) e diz "✔ TMD salvo" | O asset inválido **faz o build falhar** (o validador o recusa) | Usar o `TmdWriter` com a malha carregada, ou desativar o botão | P |
| **R-47** | Studio → Ateliê → "Salvar Animação no Projeto" (`OnSaveTodToProjectClick`) | Grava `WALK_CYCLE.TOD` com 64 bytes (só cabeçalho) | Asset de animação falso (TOD não é validado, então não quebra o build, mas engana) | Não existe gravador de TOD no Core: **desativar** até existir um (pedido de função nova) | P |
| **R-49** | Studio → Viewport 3D → "Compilar para TMD" (`OnCompileActiveModelToTmdClick`) | Grava um TMD de 32 bytes, sem vértices, em `assets/models` do projeto real e anuncia "TMD compilado com sucesso" | **Quebra o próximo build** do projeto | Usar `ObjReader` + `TmdWriter` com o OBJ importado | P |
| **R-48** | Core → `TimTextureCompiler` | Toda TIM sai com a imagem na posição (320,0) e a paleta em (0,480) da VRAM | Duas texturas carregadas no jogo **se sobrescrevem** na VRAM | Alocar posições de VRAM por projeto (ver D5/F4 abaixo) ou aceitar a posição como parâmetro | M |
| **R-50** | Studio → exportadores de save (`OnExportMenuCSourceClick`, `OnExportSaveMcCSourceClick`, `OnExportSaveMcBinaryClick`) e Core `Ps1SaveMcDirector.GenerateCSource` | Gravam buffers de tamanho fixo (`save_slot0.bin`, `savegame.mcr`); o conteúdo **não foi verificado** | Desconhecido | Auditar: o arquivo bate com o formato de save do PS1? | P |

**Por que escaparam da F8:** a varredura da T8.9 procurava mensagens de "salvo/gerado" **sem nenhuma escrita de arquivo**. Nestes casos o arquivo é escrito de verdade, mas o conteúdo é falso. A lição foi registrada: para assets, a prova é o validador, não a existência do arquivo.

---

## 2. Studio (abas)

| Funcionalidade | O que faz hoje (real) | Vale a pena? | Já existe parecido? | Recomendação | Pode quebrar algo? | Dif. |
|---|---|---|---|---|---|---|
| **Pipeline & ISO Master / F5** | Build real, ISO real, emulador | ✅ Essencial | — | **Manter** | — | — |
| **Editor C/C++** | Edita `src/*.c`, `include/*.h` e Makefile; Ctrl+S grava; lints simples | ✅ Sim | — | **Manter e melhorar:** mostrar os erros do GCC na linha certa (os diagnósticos já vêm estruturados do build) | Não | M |
| **Grafo de Salas** | Edita salas e portais; gera `world_rooms_data.c` (só se o arquivo for dele); cache em JSON | ✅ Sim, é o "mapa" do jogo | O jogo tem dados de salas exportados pela ferramenta antiga | **Manter.** Hoje o grafo não sobrescreve os dados atuais do jogo (sem marcador), então editar o grafo não tem efeito até você autorizar a troca. Também validar se os TMD/TIM citados nas salas existem | Trocar os dados muda o mundo do jogo | P–M |
| **Viewport 3D** | **Não renderiza 3D**: é uma caixa 2D com textos fixos ("Vertex Jittering GTE: ATIVO") e o botão R-49 | 🟡 Um preview 3D é útil, mas o atual engana | O Ateliê tem um visualizador TMD com polígonos fixos; o "mini-monitor" tem um cubo decorativo | **Unificar** num único preview que desenha o TMD de verdade (projeção inteira, wireframe/flat, com polígonos 2D do Avalonia, sem OpenGL) e remover os textos falsos | Não | M |
| **Ateliê de Ativos** (TMD / TOD / VAG) | Visualizadores com polígonos e ondas **fixos**; botões R-46 e R-47 | 🟡 Visualizar assets é útil | `ps1cli convert` faz a conversão de verdade | **Reaproveitar:** os botões chamam os conversores reais; o visualizador lê o arquivo real | Não | M |
| **Visualizador VRAM** | Texto fixo com o layout teórico | ✅ Seria **muito útil** se fosse real (mostraria o R-48) | — | **Modificar:** desenhar onde cada TIM do projeto cai na VRAM e alertar sobreposições | Não | M |
| **Logs & Diagnóstico** | Log real em disco | ✅ | — | Manter | — | — |
| **Telemetria** | Só RAM e scratchpad do último build | ✅ Com dados ao vivo seria ótima | Mecanismo TTY já existe nos testes | Ver D5 (telemetria por TTY) | Não | M |
| **Blocos de silício F7–F10** (Física & Manifolds, Fog & VAB, CD-XA & STR, Controles & PAL/CD, 15 sub-abas) | Calculadoras educativas em C#; **não conversam com o jogo**; valores nunca conferidos contra referência | ❌ Pouco valor para **produzir** jogos | Duplicam módulos C do runtime (ex.: `ps1_collision_manifold.c`), com risco de divergência | **Decisão sua (D4):** (a) remover ou levar para um "Laboratório" opcional; (b) manter e criar testes de referência | Remover não afeta o jogo | P (remover) / G (validar) |
| **Game Director** (Intro, Menu, Mundo, Créditos, Save, linha do tempo FMV, encoder STR) | Gera arquivos C de dados. O jogo **usa** o menu (`title_menu_data.c`) e o save (`save_mc_data.c`). Intro, câmeras cinemáticas, diálogos, navmesh, partículas e SFX **compilam, mas contribuem 0 bytes** ao executável | 🟡 A ideia (conteúdo por dados) é boa | — | **Auditar exportador por exportador:** cada um só fica se o jogo usar o que ele gera, com prova no emulador. O **encoder STR/MDEC** é de altíssima complexidade: verificar se é real antes de investir | Mudar os exportadores pode alterar os dados que o jogo usa | G |
| **Idioma (Localization)** | Não auditado | ? | — | Auditar | ? | P |
| **Atualizações** | "Não implementado" (honesto) | ❌ Sem servidor, não faz sentido | — | **Remover a aba** ou manter como informativa | Não | P |
| **Capacidades / Limitações / Hardware PS1** | Textos informativos | 🟡 Úteis como referência | `config/specs.json` tem os mesmos dados | **Manter**, carregando de `config/specs.json` (fonte única) | Não | P |
| **Mini-monitor** | Cubo decorativo animado | ❌ Decorativo | Viewport | **Remover** ou ligar ao preview real do Viewport | Não | P |
| **Novo Projeto (scaffold)** | Cria pastas e arquivos a partir dos textos dos editores; recusa sobrescrever | 🟡 O projeto criado **não foi testado** (o Makefile do modelo pode não compilar) | `ps1cli new` (D2) faria o mesmo | **Trocar** por "copiar um template testado" (o mesmo do D2) | Não | M |

## 3. Core, CLI, runtime e ferramentas

| Funcionalidade | Situação | Vale a pena? | Recomendação | Pode quebrar? | Dif. |
|---|---|---|---|---|---|
| `Ps1ProjectBuilder`, `ToolchainManager`, `AssetCdStager`, conversores TIM/VAG/TMD, `ObjReader`, `BmpReader`, `WavReader`, `WorldRoomsCodegen` | Reais e testados | ✅ | Manter | — | — |
| `Ps1MeshCompiler` (formato próprio "PMDL") | Funciona, mas **nenhum código do PS1 lê PMDL** | ❌ Hoje | **Remover/arquivar**, ou só manter se você quiser um formato próprio mais compacto que o TMD (aí precisa de um loader no runtime) | Remover: não | P |
| `Ps2MeshCompiler`, `Ps2TextureSwizzler` | PS2 fora do escopo | ❌ | **Arquivar** | Testes do PS2 seriam removidos junto | P |
| `VfsPakBuilder` (pacote `ASSETS.PAK`) | Existe; o runtime tem `vfs.c`, mas **nada usa** | 🟡 Útil para jogos com muitos arquivos (leitura mais rápida que buscar no ISO9660) | **Adiar:** o ISO9660 + `assets_cd_paths.h` já resolve. Rever se o CD ficar grande | Não | M |
| `MemoryCard` / exportadores de save | Ver R-50 | ? | Auditar | ? | P |
| `ps1cli` | Real: `toolchain`, `convert`, `assets`, `build` | ✅ | Expandir (D2) | — | — |
| Runtime: 80 módulos `.c` | Só 6 módulos próprios entram no demo (`backend_ps1`, `main`, `audio_spu`, `camera`, `physics` + SDK). Vários são "simulações" de hardware (`ps1_cpu.c`, `ps1_soc_bus.c`, `ps1_dma_arbiter.c`...) que **não fazem sentido rodando dentro do próprio PS1** | ❌ para as simulações; ✅ para os módulos de jogo | **D1 + D3:** arquivar as simulações; trazer para a biblioteca só o que for provado no emulador | Arquivar não afeta os executáveis (contribuem 0 bytes) | G |
| Jogo: módulos linkados com 0 bytes de código | `math_fix`, `ps1_collision`, `cinematic_cameras_data`, `game_dialogue_system`, `director_navmesh`, `ai_controller`, `director_particles`, `director_sfx_catalog`, `ps1_math_fixed`, `ps1_libpress`, `ps1_libgpu`, `ps1_libgs`, `ps1_libds`, `ps1_libpad`, `ps1_libsio`, `ps1_libsnd`, `ps1_libsio_ext`, `ps1_libmcx`, `ps1_libmcgui`, `ps1_bios_guard`, `ps1_silicon_quirks` | — | Compilam, mas nada os chama (o controle, por exemplo, é lido direto do buffer da BIOS, não pelo `ps1_libpad`) | Ligar ao jogo os úteis (com prova), arquivar o resto (D1) | Não | M–G |
| HMD (animação esquelética) | Arquivado em 2026-10-11 (`_arquivado/hmd/`): o carregador não interpretava o HMD e não havia nenhum .HMD; os personagens usam o sistema próprio do Studio (characters/, poses compactas) | ✅ | Arquivado (DT-37) |
| Script do Blender (harness) | Arquivado em 2026-10-11 (`_arquivado/blender_harness/`): o Studio importa glTF/FBX/OBJ exportados pelo Blender | ✅ | Arquivado |
| `tools/scripts/integrate_sdk.py` | Copia o SDK para vários lugares (causa da triplicação) | ❌ | **Aposentar** quando o runtime virar biblioteca (D3) | Não | P |
| `ps1engine.cmd`, `ps1engine.bat`, `ps1studio.cmd` | Três atalhos que fazem a mesma coisa | ❌ Redundantes | Manter só o `ps1engine.exe` | Não | P |
| `skills/` e `GEMINI.md` | Regras antigas: mandam rodar o auditor arquivado e delegar a contas Docker | ❌ Desatualizadas | T10.5: reescrever com o seu aval | Não | P |

## 4. Lista de pendências (todas aguardando debate e aval)

### Correções de fachadas e bugs (escopo do plano aprovado)
- [ ] **R-49** "Compilar para TMD" do Viewport grava TMD inválido e quebra o build
- [ ] **R-46** "Salvar Malha no Projeto" grava TMD falso
- [ ] **R-47** "Salvar Animação" grava TOD falso (desativar)
- [ ] **R-48** TIMs sempre na mesma posição da VRAM
- [ ] **R-50** Auditar os exportadores de save
- [ ] **T10.5** Reescrever as regras do `GEMINI.md` e das `skills/`
- [ ] Confirmação manual do F5 no Studio

### Temas discutidos (D1–D5)
- [ ] **D1. Funcionalidades essenciais provadas no emulador:** modelo TMD texturizado carregado do CD, controle movendo o personagem, som VAG tocando, troca de sala, save no memory card. O resto dos módulos vai para "experimental" ou para o arquivo. (G)
- [ ] **D2. CLI para IA (F12):** `ps1cli new` (template testado), `ps1cli run --json` (emulador + marcadores), `ps1cli describe`, receitas de código testadas, guia `docs/IA_CRIANDO_JOGOS.md`. (G)
- [ ] **D3. Runtime como biblioteca única** (`libps1runtime.a`) e fim do código triplicado (T11.1); aposentar o `integrate_sdk.py`. (G)
- [x] **D4 (decidida em 2026-10-16: o Laboratório separado, com testes que provam os números; ver docs/LABORATORIO.md). Foco do Studio:** produção (recomendado) × laboratório de hardware; decidir o destino das 15 sub-abas de "silício", do mini-monitor e da aba de atualizações; dividir o `MainWindow.axaml.cs` (T11.2). (M–G)
- [ ] **D5. Integrações:** importar PNG; importar glTF (com cores e UV); texturas no TMD (FT3/GT3); áudio SPU provado; telemetria real por TTY (FPS e polígonos lidos do emulador). (M cada)

### Melhorias propostas por esta análise
- [ ] **A1.** Preview 3D real e único (Viewport + Ateliê + mini-monitor) desenhando TMD de verdade (M)
- [ ] **A2.** Visualizador de VRAM real, com alerta de sobreposição (M), ligado ao R-48
- [ ] **A3.** Erros do GCC na linha certa do editor (M)
- [ ] **A4.** Auditoria do Game Director, exportador por exportador; investigar se o encoder STR/MDEC é real (G)
- [ ] **A5.** Arquivar o que não tem uso: `Ps1MeshCompiler` (PMDL)?, `Ps2MeshCompiler`, `Ps2TextureSwizzler`, as simulações de hardware do runtime, os atalhos `.cmd`/`.bat` duplicados (P)
- [ ] **A6.** "Novo Projeto" passa a copiar um template testado (junto com o D2) (M)
- [ ] **A7.** Grafo de salas: validar se os assets citados existem; decidir quando os dados do grafo passam a substituir os dados atuais do jogo (P)
- [ ] **A8.** Abas informativas carregando de `config/specs.json` (P)
- [ ] **A9.** Auditar a aba Idioma (Localization) (P)
- [ ] **A10.** Decidir sobre o `VfsPakBuilder` e a animação HMD (adiar ou planejar) (debate)

## Regras clássicas e analisador de rede (07/11/2026)

A comparação de cada regra das páginas de gráficos clássicos, do NDK da SN Systems e do P.C.Engine com as engines, o que foi feito e o que ficou de fora com o motivo: [REGRAS_GRAFICOS_CLASSICOS.md](REGRAS_GRAFICOS_CLASSICOS.md).
