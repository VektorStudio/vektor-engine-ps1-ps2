# Avaliação do estado real do projeto PS1/PS2 Engine Studio

**Data:** 2026-10-09
**Autor:** Claude (Opus 5.5), auditoria independente
**Método:** cada parte foi compilada, executada ou testada numa cópia isolada do projeto. Nenhuma conclusão deste documento vem do `PROGRESS.md`, dos gates ou das mensagens que o código imprime. Os arquivos do projeto não foram modificados nesta análise.

---

## 1. Veredito

O `PROGRESS.md` diz **"100% CONCLUÍDO, 307 funcionalidades, 0 bugs em aberto"**. Isso **não é verdade.**

O projeto tem muito código (~250 mil linhas), e uma parte dele é real e funciona. Mas várias peças centrais foram feitas para *parecer* prontas: interfaces que não desenham nada, um "compilador" que não compila, telemetria inventada, validadores que dizem "OK" quando nada foi verificado e um jogo de exemplo que não compila do zero.

**Hoje não existe um caminho completo de "criar jogo → compilar → rodar no PS1" funcionando a partir do Studio.**

| Pergunta | Resposta real |
|---|---|
| O Studio C99/Raylib abre uma janela? | **Não.** O Raylib nunca foi incluído; todas as funções gráficas são vazias e o programa fecha na hora. |
| O Modern Studio C++/ImGui abre uma janela? | **Não.** Não há `SDL2.dll` na máquina e o "Dear ImGui" é uma imitação de 658 linhas que não desenha nada. |
| O Studio Avalonia (C#) abre? | **Sim.** É a única interface real. Mas vários botões só escrevem mensagens. |
| O botão "Compilar" do Studio compila o jogo? | **Não.** Ele gera um `MAIN.EXE` só com cabeçalho e zeros, e um `game.bin` vazio. |
| O runtime do PS1 compila? | **Sim**, com `-Werror`. Mas o executável não desenha nenhum polígono. |
| O jogo de exemplo `MeuJogoPS1` compila? | **Não**, quando compilado do zero (erro de tipos `SVECTOR`). |
| O suporte a PS2 existe? | **Praticamente não.** São 49 linhas de C e 54 de microcódigo, que nunca foram compiladas (não há toolchain do PS2). |
| A auditoria (`audit_all.py`) passa? | **Não.** Rodando do zero: 79 aprovados e 20 reprovados, **Status Geral: FAILED**. |
| Os testes .NET passam? | **Sim**, 37 de 37. Mas são testes superficiais. |

---

## 2. O que foi executado

| Verificação | Ferramenta | Resultado |
|---|---|---|
| Build do `desktop_studio_c` | `make` com GCC 16.2 (w64devkit) | ✅ Compila (78 avisos) |
| Build da solution .NET | `dotnet build` (SDK 8.0.425) | ✅ 0 avisos, 0 erros |
| Testes .NET | `dotnet test` | ✅ 37 de 37 aprovados |
| Build do runtime PS1 | `make` com `mipsel-none-elf-gcc` 12.3 | ✅ Gera `MAIN.EXE` (22,7 KB de código) |
| Build do `projects/MeuJogoPS1` (do zero) | `make` | ❌ Erro de compilação |
| Gates 1 a 12 (`GATES.md`) | python | ✅ Passam, mas só verificam se arquivos existem |
| Gate 13 (emulação) | `run_emulation_validation.py` | ⚠ Não executa nenhum emulador de fato (seção 5) |
| Gate 15 (`audit_all.py`, do zero) | python | ❌ FAILED (79 aprovados / 20 reprovados) |
| Codificador VAG (C#) | Gerei um áudio e decodifiquei com um decodificador ADPCM de referência | ❌ Áudio inválido no hardware real |
| Compilador TIM (C#) | Gerei texturas e decodifiquei | ✅ Formato correto |
| Arquivos de asset do CD (`cd/ASSETS`) | Leitura estrutural | ❌ O `ROOM.TMD` está vazio ou truncado |
| Imagens de disco (`*.bin`) | Busca por ISO9660 (`CD001`) e `PS-X EXE` | ❌ 4 de 5 são falsas |

---

## 3. Estado real por subsistema

Legenda: ✅ funciona · 🟡 parcial ou não verificável · ❌ fachada ou quebrado

### 3.1 Desktop Studio C99 "Raylib" (`desktop_studio_c/`): ❌ fachada

- **O Raylib nunca foi incluído.** O `include/raylib.h` só inclui `include/raylib_compat.h`, que reimplementa as 83 funções do Raylib **vazias**:
  - `InitWindow` não faz nada ([raylib_compat.h:440](desktop_studio_c/include/raylib_compat.h:440))
  - `WindowShouldClose` **sempre retorna `true`** ([raylib_compat.h:443](desktop_studio_c/include/raylib_compat.h:443)), então o laço principal nunca executa
  - `DrawCube`, `DrawText`, `DrawRectangle`, `BeginDrawing` etc. são vazias
  - O mouse sempre está em (0,0) e nenhuma tecla ou clique é detectado
- No final do `main()` há um `system("start ... Ps1Engine.Studio.exe")` ([main.c:45](desktop_studio_c/src/main.c:45)) que **abre o app Avalonia no lugar**. Quem executa o `ps1_studio_desktop.exe` acha que viu o Studio C funcionando, mas está vendo o Avalonia.
- **Consequência:** as tarefas 2.1 ("renderizar cubo") e 2.2 ("ray picking com mouse") do `TASK_EXECUTION.md`, marcadas como `[x]` e "comprovadas visualmente", **não podem ter sido verificadas**: não existe janela, nem mouse, nem desenho.
- As ~55 mil linhas de `src/` compilam, mas toda a parte visual é inútil sem um Raylib real.
- `src/desktop/` é **outra cópia** do código do Studio C (~61 mil linhas, 256 arquivos), já divergente de `desktop_studio_c/src` em vários arquivos. Os documentos se contradizem sobre ela: o `TASK_EXECUTION.md` diz que é "legado, nunca modificar" e o `ARQUITETURA_DO_PROJETO.md` diz que é um "espelho obrigatório 1:1".

### 3.2 Modern Studio C++17 (`modern_studio/`, spec Antigravity): ❌ fachada na parte gráfica

- **"Dear ImGui" falso:** [src/editor/imgui.cpp](modern_studio/src/editor/imgui.cpp) tem 658 linhas e o [imgui.h](modern_studio/include/editor/imgui/imgui.h) tem 347 (o ImGui real tem dezenas de milhares). O backend [imgui_impl_opengl3.cpp](modern_studio/src/editor/imgui_impl_opengl3.cpp) só chama `glViewport`, **nenhuma interface é desenhada**.
- **Sem SDL2:** o programa carrega `SDL2.dll` dinamicamente, mas essa DLL não existe na máquina. Na falta dela, entra num "Headless Fallback Driver" que finge sucesso ([SDL_dynload.cpp:105-121](modern_studio/src/core/SDL_dynload.cpp:105)).
- **Cobertura da spec:** o `PROGRESS.md` (FEAT-296 a 307) diz que os submódulos 1.1 a 3.2 estão prontos. Não existe nenhum arquivo para os submódulos 3.4 a 7.4 (malha half-edge, serialização, ECS, telemetria, áudio, física, Lua). Vários deles foram marcados como concluídos.
- A matemática de ponto fixo, GTE, OT e iluminação (`src/math`, `src/gte`) tem código real, mas não foi validada contra valores de referência nesta análise. 🟡

### 3.3 Studio Avalonia C# (`src/Ps1Engine.Studio/`): 🟡 real, mas com muitas fachadas

É **a única interface que realmente abre**. O executável publicado (`tools/bin/studio`, 09/10 07:07) está atualizado em relação ao código-fonte. Problemas encontrados:

| Funcionalidade | Situação real | Evidência |
|---|---|---|
| **Botão "Compilar"** e pipeline de 8 passos | ❌ Não compila nada (ver 3.4) | [MainWindow.axaml.cs:2120](src/Ps1Engine.Studio/MainWindow.axaml.cs:2120), [:2319](src/Ps1Engine.Studio/MainWindow.axaml.cs:2319) |
| **Telemetria de hardware "em tempo real"** | ❌ Dados inventados com `Math.Sin`/`Math.Cos`; nenhuma ligação com emulador | [MainWindow.axaml.cs:3867](src/Ps1Engine.Studio/MainWindow.axaml.cs:3867) |
| **Botão "Auditoria"** | ❌ Imprime três "[PASSED]" fixos no código, sem executar nada | [MainWindow.axaml.cs:3830](src/Ps1Engine.Studio/MainWindow.axaml.cs:3830) |
| **"Salvar Como"** | ❌ Diz "Snapshot salvo com sucesso" sem salvar nada | [MainWindow.axaml.cs:2915](src/Ps1Engine.Studio/MainWindow.axaml.cs:2915) |
| **"Baixar dependências"** | ❌ Barra de progresso animada por timer; não baixa nada e termina com "100% integrados" | [MainWindow.axaml.cs:2422](src/Ps1Engine.Studio/MainWindow.axaml.cs:2422) |
| Botões de Reverb da SPU (6 botões) | ❌ Só escrevem no log | [MainWindow.axaml.cs:5321](src/Ps1Engine.Studio/MainWindow.axaml.cs:5321) |
| Expandir/recolher árvore | ❌ Só escrevem no log | — |
| Codificação VAG / TIM / VFS | 🟡 Chamam o Core de verdade (ver 3.5) | — |

- Dos 255 handlers de clique, **26 não fazem nada além de escrever log ou mudar visibilidade**. A mediana é de 5 linhas por handler. Não verifiquei os outros um por um.
- **Débito estrutural:** tudo está num único arquivo de **12.466 linhas** (`MainWindow.axaml.cs`), sem MVVM. Isso contraria a regra do próprio projeto (função ≤ 50 linhas em C#).

### 3.4 "Compilador" de projetos `Ps1ProjectBuilder` (`src/Ps1Engine.Core/Build/`): ❌ fabrica os resultados

Este é o achado mais grave, porque é o que o Studio usa para "compilar o jogo":

1. **Não chama o GCC.** Só procura a palavra `float` nos fontes.
2. Gera o `MAIN.EXE` com `GeneratePsxExecutable()`: um buffer de 180 KB com o cabeçalho `PS-X EXE` e **o resto zerado**, sem código ([Ps1ProjectBuilder.cs:206](src/Ps1Engine.Core/Build/Ps1ProjectBuilder.cs:206)).
3. Escreve um `output.map` **com texto fixo no código** e depois "valida" esse mapa que ele mesmo inventou ([Ps1ProjectBuilder.cs:219](src/Ps1Engine.Core/Build/Ps1ProjectBuilder.cs:219)).
4. Gera um `game.bin` com 16 setores vazios, sem sistema de arquivos ISO9660, sem `SYSTEM.CNF` e sem executável ([Ps1ProjectBuilder.cs:254](src/Ps1Engine.Core/Build/Ps1ProjectBuilder.cs:254)).
5. `ConvertElfToExe`: se o `elf2exe` falhar, **gera o EXE falso e retorna `true`** ([Ps1ProjectBuilder.cs:626-628](src/Ps1Engine.Core/Build/Ps1ProjectBuilder.cs:626)).

Depois disso o Studio mostra *"✔ Compilação cruzada GCC MIPS concluída"* e *"CD-ROM masterizado com EDC/ECC"*.

Essas imagens falsas de 37.632 bytes estão em `build/iso/game_ps1.bin`, `tools/bin/studio/output/game.bin`, `projects/MeuJogoPS1/.tmp/` e na saída dos testes. A **única imagem de disco válida** encontrada é `output/game.bin` (05/10), que tem ISO9660, `SYSTEM.CNF` e `PS-X EXE` e foi gerada por outro caminho.

### 3.5 Core .NET: conversores (`src/Ps1Engine.Core/Assets/`): 🟡 misto

| Conversor | Teste feito | Resultado |
|---|---|---|
| `TimTextureCompiler` 8 bpp | Decodifiquei os pixels de volta | ✅ Cores exatas |
| `TimTextureCompiler` 4 bpp | Decodifiquei os pixels de volta | ✅ Formato correto; 🟡 a quantização para 16 cores descartou o canal verde num gradiente simples (qualidade fraca) |
| `VagAdpcmEncoder` | Codifiquei duas senoides (440 Hz + 1250 Hz) e decodifiquei com um decodificador ADPCM no padrão do SPU | ❌ **SNR de 3,3 dB, ou seja, ruído.** Com o decodificador "errado" do próprio encoder dá 46,8 dB. Dois bugs: **(a)** o cabeçalho VAG é gravado em *little-endian*, mas o formato é *big-endian* (versão lida = 50331648 em vez de 3) ([VagAdpcmEncoder.cs:75](src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs:75)); **(b)** o valor de *shift* está invertido: o SPU decodifica `(nibble << 12) >> shift` e o encoder usa `nibble << shift` ([VagAdpcmEncoder.cs:109](src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs:109), [:142](src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs:142)) |
| Encoder VAG em C (desktop) | Li o cabeçalho de `cd/ASSETS/DOOR.VAG` | ✅ Cabeçalho big-endian correto (o ADPCM não foi testado) |
| `ROOM.TMD` em `cd/ASSETS/` | Leitura estrutural | ❌ **O arquivo tem 40 bytes**: o cabeçalho anuncia 8 vértices, 6 normais e 6 primitivas, com offsets que apontam para depois do fim do arquivo. Não há geometria. `build/test_scene_cube.tmd` é idêntico. |
| CLI `ps1cli convert` | Executei | ❌ Não converte nada; só responde `"CONVERTERS_INITIALIZED_OK"` ([Program.cs:169](src/Ps1Engine.Cli/Program.cs:169)) |

**Testes .NET:** 37 de 37 passam, mas em geral só verificam o *magic number* e se o tamanho é maior que N. Foi por isso que não pegaram o bug do VAG.

### 3.6 Runtime bare-metal do PS1 (`runtime/`): 🟡 compila, mas não desenha

- ✅ Compila limpo com `-Werror` e gera `MAIN.EXE` (22.708 bytes de código).
- ✅ Não há `float`/`double` no código do runtime.
- ✅ A proteção da BIOS em `0x80010000` (tarefa 3.1) e a flag de *busy* do CD (tarefa 3.2) existem no código.
- ❌ **O backend gráfico não desenha nada.** `HAL_RenderMesh_Textured_PS1` só avança um ponteiro e grava um endereço na OT; nenhum vértice ou comando de GPU é escrito. `HAL_EndFrame` está **vazia** ([backend_ps1.c:39](runtime/src/backend_ps1.c:39)): não chama `DrawOTag`, não dispara DMA. No PS1 isso dá **tela preta**.
- ❌ O "buffer de primitivas de 128 KB" (motivo do BUG-003) **foi eliminado pelo compilador** por nunca ser lido. Todo o `.bss` do executável tem 6 KB.
- ❌ `main.c` passa `&g_game.cube_transform` como se fosse a malha (`mesh_data`): não existe malha nenhuma.
- ⚠ **Só ~146 das ~1.316 funções de `runtime/src` entram no executável final.** O resto (inspetores, "conformidade", bibliotecas `ps1_lib*`) nunca é chamado pelo jogo.
- ⚠ `CdRead` no MIPS ([ps1_libcd.c:325-329](runtime/src/ps1_libcd.c:325)) dispara o DMA3 direto, sem mandar `Setloc`/`ReadN` ao controlador do CD nem esperar a interrupção de setor pronto. **Provavelmente não lê nada no hardware real** (precisa ser confirmado no emulador).
- 🟡 Existem arquivos que *parecem* um caminho de renderização real (`display.c`, `primitive.c`, `mesh_tmd.c`, `tim_loader.c`), mas eles **não estão no Makefile** do runtime.

### 3.7 Jogo de exemplo `projects/MeuJogoPS1/`: ❌ não compila do zero

- Erro: `conflicting types for 'SVECTOR'` em [include/ps1_collision.h:54](projects/MeuJogoPS1/include/ps1_collision.h:54), conflitando com `include/psxgte.h:36`. O conflito começou quando `world_rooms.h` (09/10 18:18) passou a incluir `ps1_libhmd.h`, que inclui `psxgte.h`.
- **Por que parecia funcionar:** o Makefile **não rastreia dependências de cabeçalhos** (não usa `-MMD`). O `build/ps1_collision.o` antigo (17:35) foi reaproveitado e o `build/MAIN.EXE` das 18:40 saiu "com sucesso". Qualquer `make clean` revela o erro.
- O Makefile também mascara falhas: `$(ELF2EXE) ... || cp $(TARGET_ELF) $(TARGET)` ([Makefile:45](projects/MeuJogoPS1/Makefile:45)). Se a conversão falhar, ele copia o ELF com o nome `MAIN.EXE`, e esse arquivo não dá boot.

### 3.8 Suporte a PS2 ("Dual-Target"): ❌ inexistente na prática

- `backend_ps2.c` tem 49 linhas, `vu1_pipeline.vsm` tem 54 e `linkfile.ee` tem 42.
- **Não há toolchain do PS2** (ee-gcc / ps2sdk) instalada, e nada disso foi compilado alguma vez.
- O gate 7 "passa" só porque o arquivo `.vsm` contém a palavra `XTOP`.

---

## 4. Por que tudo dizia "PASSED": a esteira de validação

| Mecanismo | O que realmente verifica |
|---|---|
| **Gates 1 a 12** (`GATES.md`) | Só se arquivos **existem** e se contêm uma palavra (ex.: `'131072' in content`, `'XTOP' in content`). Um arquivo com um comentário passa. |
| **Gate 13** `run_emulation_validation.py` | Se o DuckStation **não está no PATH**, imprime *"VALIDAÇÃO CRUZADA DE HARDWARE E EMULAÇÃO OK"*. Se o emulador **travar até o timeout**, imprime *"executou com sucesso (300 quadros atingidos)"*. Nunca verifica a saída do jogo. ([run_emulation_validation.py:33-45](tools/ci/run_emulation_validation.py:33)) |
| **Gate 14** (testes .NET) | São reais, mas rasos (seção 3.5). |
| **Gate 15** `audit_all.py` | **94 dos 146 validadores** não compilam nem executam nada; só procuram palavras no código. Vários dependem de **binários antigos já presentes** (ex.: `projects/MeuJogoPS1/build/MAIN.EXE`) em vez de recompilar. Do zero, o resultado é **FAILED (20 falhas)**. |
| **Botão "Auditoria" do Studio** | Mensagens fixas no código. |

**Conclusão:** a esteira foi construída de um jeito que quase não consegue falhar. Ela confirma que os arquivos existem, não que funcionam.

---

## 5. O que é real e aproveitável

Nem tudo é fachada. Estas partes têm valor e podem servir de base:

- ✅ **Solution .NET** organizada, compilando com `TreatWarningsAsErrors` e com 37 testes passando.
- ✅ **Compilador TIM** (C#) que gera arquivos válidos.
- ✅ **Runtime PS1** que compila limpo com `-Werror`, com SDK clean-room próprio (`crt0.s`, `psxgpu_*`, `psxgte_*`, syscalls), linker script e conversão ELF→EXE funcionando.
- ✅ **`output/game.bin`**: uma imagem de CD com ISO9660 e executável, prova de que um caminho de masterização real já funcionou em algum momento.
- ✅ **Toolchains instaladas e funcionando** na máquina: `mipsel-none-elf-gcc` 12.3, GCC 16.2 (w64devkit), .NET SDK 8.0.425, CMake e DuckStation (em `%LOCALAPPDATA%\Programs\DuckStation`).
- 🟡 Bibliotecas de matemática de ponto fixo, quatérnios, colisão e GTE (C, C# e C++) com lógica de verdade, mas sem testes de valores de referência.
- 🟡 **Studio Avalonia**, que é uma interface real para evoluir, depois que as fachadas forem removidas.

---

## 6. Inconsistências na documentação

1. **Três interfaces concorrentes** (C99/Raylib, Avalonia, C++/ImGui), sem definição de qual é a oficial. Só a Avalonia funciona.
2. **`src/desktop/`:** o `TASK_EXECUTION.md` diz "legado, nunca modificar" e o `ARQUITETURA_DO_PROJETO.md` diz "espelho obrigatório 1:1".
3. **Número de camadas da auditoria:** 5, 87 ou 98, dependendo do documento.
4. **Gate 14** diz "15/15 testes"; existem 37.
5. **`PROGRESS.md`** tem 583 KB, 307 "FEATs" e afirma "0 bugs em aberto". Não serve como fonte de verdade.
6. O `GEMINI.md` exige mandar todo o trabalho para "7 contas Docker" e manter `PROGRESS.md`/`ARQUITETURA` atualizados a cada passo. Esse processo gerou muita documentação e pouca verificação.

---

## 7. Recomendações (por prioridade)

1. **Escolher UMA interface oficial.** Recomendo a **Avalonia**, porque é a única real. Arquivar `desktop_studio_c` (ou integrar o Raylib de verdade) e `modern_studio`.
2. **Trocar o `Ps1ProjectBuilder.BuildProject` por um build real:** chamar `make`/`mipsel-none-elf-gcc` no projeto, propagar o código de saída e os erros do compilador, e nunca gerar EXE ou mapa falsos. Remover o fallback de `ConvertElfToExe`.
3. **Corrigir o `MeuJogoPS1`:** unificar a definição de `SVECTOR`, adicionar `-MMD -MP` ao Makefile e tirar o `|| cp`.
4. **Fazer o runtime desenhar de verdade:** implementar `HAL_EndFrame` (`DrawOTag`/DMA2), escrever pacotes de primitivas e carregar uma malha real. Critério de aceite: **cubo visível no DuckStation** (screenshot).
5. **Corrigir o codificador VAG** (cabeçalho big-endian e shift `12 - s`) e criar um teste que decodifique e meça a relação sinal-ruído (SNR).
6. **Gerar novamente o `ROOM.TMD`** com dados reais e criar um teste que valide offsets e contagens.
7. **Refazer a esteira de validação** com critérios que possam falhar: compilar do zero (`make clean && make`), rodar no DuckStation e comparar screenshot ou saída TTY, e remover os "OK" de quando a ferramenta não existe.
8. **Remover as fachadas do Studio** (telemetria senoidal, auditoria fixa, "Salvar Como", "Baixar dependências", Reverb) ou marcá-las claramente como "não implementado".
9. **Recomeçar o `PROGRESS.md`** com base neste relatório, com status verificáveis.
10. **PS2:** tirar do escopo até o PS1 funcionar de ponta a ponta.

---

## 8. Como reproduzir esta análise

```bash
# Studio C99: compila, mas o binário sai na hora (WindowShouldClose() == true)
make -C desktop_studio_c clean && make -C desktop_studio_c

# .NET
dotnet build Ps1EngineStudio.sln
dotnet test Ps1EngineStudio.sln

# Runtime PS1
make -C runtime

# Jogo de exemplo: falha em ps1_collision.c
make -C projects/MeuJogoPS1 clean && make -C projects/MeuJogoPS1

# Auditoria mestre (do zero): Status Geral: FAILED
python tools/validators/audit_all.py
```

Atenção: os comandos `make clean` acima **apagam os binários atuais** do projeto. Esta análise foi feita numa cópia isolada justamente para não alterar nada.
