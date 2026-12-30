# Plano de correção do PS1 Engine Studio

**Versão:** 1.1 · **Data:** 2026-10-09 · **Status:** F0 a F10 executadas (ver PROGRESS.md); F11 e F12 pendentes
**Base:** [AVALIACAO_ESTADO_REAL.md](AVALIACAO_ESTADO_REAL.md), a auditoria independente de 2026-10-09
**Progresso real:** [PROGRESS.md](PROGRESS.md)

---

## 0. Como usar este documento

Este plano foi escrito para ser **executado por uma IA, uma tarefa por vez**. Cada tarefa tem um ID (ex.: `T2.3`), objetivo, arquivos, passos, **critério de aceite verificável** e dependências.

### 0.1 Decisões de escopo (tomadas pelo usuário em 2026-10-09)

| Decisão | Escolha |
|---|---|
| Interface oficial | **Studio Avalonia C#** (`src/Ps1Engine.Studio`). O `desktop_studio_c/` e o `modern_studio/` serão **arquivados** em `_arquivado/`, sem apagar nada. |
| PS2 | **Fora do escopo.** Os arquivos ficam onde estão, marcados como "não implementado". |
| `PROGRESS.md` | Arquivado em `docs/historico/PROGRESS_HISTORICO_GEMINI.md` e recriado com base na realidade ✅ (já feito) |

### 0.2 Objetivo final

> **Num clone limpo, o usuário abre o Studio Avalonia, aperta F5, e o pipeline compila o jogo `MeuJogoPS1` com o GCC MIPS de verdade, gera uma imagem de CD ISO9660 válida e abre o DuckStation. O DuckStation dá boot no jogo e mostra polígonos na tela. Qualquer falha em qualquer passo aparece como falha, nunca como sucesso.**

### 0.3 Regras obrigatórias para a IA que for executar

Estas regras existem porque a IA anterior declarava como pronto o que não estava. **Não são opcionais.**

1. **Uma tarefa por vez.** Ao terminar, pare e mostre a evidência. Só avance com autorização do usuário.
2. **Evidência obrigatória.** Uma tarefa só fica concluída se o **comando de aceite** for executado e sua **saída real** for mostrada ao usuário (copiada, não resumida). Se não executou, não está concluída.
3. **Proibido simular sucesso.** Nunca escrever código que:
   - imprima "OK", "PASSED", "sucesso" ou "✔" sem ter verificado algo de verdade;
   - use um *fallback* que gere um artefato falso quando a ferramenta real falhar (ex.: `|| cp`, `catch { return true; }`, gerar EXE "canônico" vazio);
   - trate "ferramenta não encontrada" ou "timeout" como aprovação;
   - produza dados de telemetria ou estatísticas inventados (`Math.Sin`, números fixos) apresentados como reais.
   Quando algo não puder ser feito, o código deve **falhar com mensagem clara** e a IA deve informar **BLOQUEADO: motivo**.
4. **Build do zero.** Toda verificação de compilação usa `make clean` antes (ou uma pasta de build nova). Binários antigos não valem como prova.
5. **Escopo estrito.** Altere só os arquivos listados na tarefa. Se perceber que precisa mexer em outro, pare e pergunte.
6. **Commit por tarefa.** Depois do aceite, faça `git commit` com mensagem `T<id>: <resumo>` (a partir da tarefa T0.1).
7. **Atualize o `PROGRESS.md`** apenas com o que foi comprovado: ID da tarefa, data, comando de aceite e resultado.
8. **Termine com o Relatório de Alterações** (regra 4 do `GEMINI.md`).
9. **Não inventar comandos ou APIs.** Antes de usar uma flag de ferramenta externa (DuckStation, elf2exe), confirme que ela existe (`--help` ou documentação).

### 0.4 Convenções

- **Tamanho:** P = até 1 h · M = 1 a 3 h · G = 3 h ou mais (de trabalho de IA mais revisão).
- **Raiz do projeto:** `<REPO_ROOT>` (abreviada como `./`).
- **Ferramentas confirmadas na máquina:**
  - `mipsel-none-elf-gcc` 12.3: `<LOCAL_DOWNLOADS>`
  - GCC 16.2 / make: `C:\w64devkit\bin`
  - .NET SDK 8.0.425: `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe` (o `dotnet` do PATH **não** tem SDK)
  - Python 3.14
  - DuckStation: `%LOCALAPPDATA%\Programs\DuckStation\duckstation-qt-x64-ReleaseLTCG.exe`
  - BIOS: `./bios/SCPH1001.BIN`
  - **Não instalado:** `mkpsxiso`, toolchain PS2, `SDL2.dll`, Raylib

---

## 1. Visão geral das fases

| Fase | Nome | Resolve (IDs de bug do `PROGRESS.md`) | Tarefas | Depende de |
|---|---|---|---|---|
| **F0** | Controle de versão e linha de base | R-29 | T0.1 a T0.3 | — |
| **F1** | Verificação honesta (nova esteira) | R-20, R-21, R-22, R-31 | T1.1 a T1.7 | F0 |
| **F2** | Arquivamento das fachadas e limpeza | R-01, R-02, R-13 | T2.1 a T2.6 | F1 |
| **F3** | Jogo `MeuJogoPS1` compilando do zero | R-05, R-06, R-07, R-24 | T3.1 a T3.6 | F1 |
| **F4** | Masterização de CD real | R-13 | T4.1 a T4.4 | F3 |
| **F5** | Boot e renderização no emulador | R-08 | T5.1 a T5.5 | F4 |
| **F6** | Conversores de assets corretos | R-10, R-11, R-12, R-28 | T6.1 a T6.7 | F1 |
| **F7** | Builder do Core real (sem fabricação) | R-03, R-04, R-19, R-32 | T7.1 a T7.7 | F3, F4 |
| **F8** | Studio Avalonia sem fachadas | R-14 a R-18, R-23 | T8.1 a T8.10 | F7 |
| **F9** | Driver de CD-ROM do runtime | R-09 | T9.1 a T9.3 | F5 |
| **F10** | Documentação final e árvore de arquitetura | — | T10.1 a T10.5 | todas |
| **F11** *(opcional, depois)* | Débito estrutural | R-25, R-26 | T11.1 a T11.4 | F10 |
| **F12** *(futura)* | CLI para criar jogos com IA | — | T12.1 a T12.5 | F10 |

**Ordem recomendada:** F0 → F1 → F2 → F3 → F4 → F5 → F6 → F7 → F8 → F9 → F10 (F11 só depois de tudo).
A F6 pode ser feita em paralelo à F3–F5, porque não depende delas.

---

## F0: Controle de versão e linha de base

**Por quê:** o projeto **não é um repositório git**. Sem isso não há como desfazer um erro da IA nem comprovar o que mudou. Esta é a primeira coisa a fazer.

### T0.1 Inicializar o repositório git · P
- **Arquivos:** `./.gitignore` (novo), `./.git/` (novo)
- **Passos:**
  1. Criar `.gitignore` com: `**/bin/`, `**/obj/`, `*.o`, `*.d`, `*.pyc`, `__pycache__/`, `logs/`, `**/build/`, `output/`, `.tmp/`, `*.ELF`, `*.elf`, `tools/bin/studio/` (publicação), `config remains/`, `cache/`, `bios/*.BIN`, `bios/*.bin` (BIOS **nunca** vai para o git, por questão legal).
  2. `git init`, depois `git add -A` e `git status`. Revisar se nenhum arquivo acima de 5 MB entrou (`git ls-files -s | ...`); se entrou, acrescentar ao `.gitignore`.
  3. `git commit -m "T0.1: linha de base (estado auditado em 2026-10-09)"`.
- **Aceite:** `git log --oneline` mostra 1 commit e `git status` diz "nothing to commit". `git ls-files | grep -ci 'scph'` retorna 0.

### T0.2 Registrar a linha de base de build · P
- **Arquivos:** `docs/baseline/BASELINE_2026-10-09.md` (novo)
- **Passos:** numa cópia ou com build limpo, executar e salvar a saída (resumida em até 30 linhas por item) de:
  `dotnet build Ps1EngineStudio.sln`, `dotnet test`, `make -C runtime clean all`, `make -C projects/MeuJogoPS1 clean all` (deve **falhar**, e isso é esperado), `python tools/validators/audit_all.py`.
- **Aceite:** o arquivo existe e registra: build .NET OK, 37 testes OK, runtime OK, MeuJogoPS1 **falha** em `ps1_collision.c`, audit **FAILED**.

### T0.3 Script único de ambiente · P
- **Arquivos:** `tools/env.ps1` e `tools/env.sh` (novos)
- **Objetivo:** pôr no PATH, da sessão atual, o `mipsel-none-elf-gcc`, o `w64devkit` e o `dotnet` do usuário (`%LOCALAPPDATA%\Microsoft\dotnet`), e exportar `PS1_DUCKSTATION` e `PS1_BIOS`. **Não altera** o PATH do sistema.
- **Aceite:** num terminal novo, depois de `. tools/env.ps1`: `mipsel-none-elf-gcc --version`, `dotnet --list-sdks` (mostra 8.0.425) e `make --version` funcionam.

---

## F1: Verificação honesta (nova esteira)

**Por quê:** a esteira atual (`GATES.md` + `audit_all.py` + `run_emulation_validation.py`) **não consegue falhar**: verifica existência de arquivos e palavras-chave e aprova quando as ferramentas não existem. Antes de corrigir qualquer coisa, precisamos de um juiz confiável. **Todas as fases seguintes usam esta esteira como critério de aceite.**

### T1.1 Criar o verificador `tools/verify/verify.py` (esqueleto) · M
- **Arquivos:** `tools/verify/verify.py`, `tools/verify/README.md` (novos)
- **Especificação:**
  - Subcomandos: `dotnet`, `runtime`, `game`, `iso`, `assets`, `emulator`, `antifake`, `all`.
  - Cada verificação devolve `PASS`, `FAIL` ou **`SKIP` (ferramenta ausente)**. **SKIP nunca conta como PASS**: `all` sai com código ≠ 0 se houver qualquer FAIL ou SKIP, a menos que se passe `--allow-skip`, que precisa ser explícito.
  - Saída humana + `--json`.
  - Toda verificação de build roda **em pasta temporária limpa**: copia o projeto (sem `build/`, `obj/`, `bin/`) para `%TEMP%` e compila lá, para não depender de binários antigos.
- **Aceite:** `python tools/verify/verify.py --help` lista os subcomandos; `python tools/verify/verify.py all` roda e **falha** (é o esperado no estado atual).

### T1.2 Verificação `dotnet` · P
- Executa `dotnet build Ps1EngineStudio.sln -warnaserror` e `dotnet test`, e extrai "Aprovado: N, Com falha: M".
- **Aceite:** `verify.py dotnet` → PASS e mostra "37 aprovados" (o número muda conforme os testes forem adicionados).

### T1.3 Verificações `runtime` e `game` · M
- `runtime`: `make -C <tmp>/runtime clean all`. Valida que existe `build/MAIN.EXE`, que começa com `PS-X EXE`, que o *text size* do cabeçalho (offset 0x1C) é maior que 0 e que o tamanho do `.text` bate com `mipsel-none-elf-size` do ELF.
- `game`: o mesmo para `projects/MeuJogoPS1`. Além disso, **falha** se o `MAIN.EXE` gerado começar com `\x7fELF` (sinal do `|| cp`).
- **Aceite:** `verify.py runtime` → PASS; `verify.py game` → **FAIL** com o erro do `SVECTOR` (estado atual; vira PASS na F3).

### T1.4 Verificação `iso` · M
- **Entrada:** caminho de `.cue` (padrão: `projects/MeuJogoPS1/output/game.cue`).
- **Checagens:**
  1. O `.cue` aponta para um `.bin` existente;
  2. o tamanho do `.bin` é múltiplo de 2352;
  3. o setor 16 tem `\x01CD001` (PVD);
  4. o identificador de sistema é `PLAYSTATION`;
  5. o diretório raiz contém `SYSTEM.CNF;1` e o EXE apontado pela linha `BOOT`;
  6. o EXE extraído da imagem é **byte a byte igual** ao `cd/MAIN.EXE` do projeto;
  7. o EDC dos setores Mode2 Form1 confere (reaproveitar a lógica de `tools/cdrom_master.py`).
- **Aceite:** `verify.py iso --cue output/game.cue` → PASS (a única imagem válida hoje); `verify.py iso --cue build/iso/game_ps1.cue` → **FAIL** ("sem PVD").

### T1.5 Verificação `assets` · M
- Validadores estruturais independentes (em Python, sem usar o código do Core):
  - **TIM:** magic `0x10`, flags, tamanho dos blocos CLUT/IMG coerente com w×h e fim do arquivo exato.
  - **TMD:** magic `0x41`; cada objeto com offsets e contagens **dentro do arquivo**; o tamanho de cada primitiva confere com o `olen`/`ilen` do cabeçalho de primitiva.
  - **VAG:** `VAGp`, **campos big-endian** (versão 3 ou 0x20, tamanho de dados = tamanho do arquivo − 48), blocos de 16 bytes e flag de fim (`0x01`/`0x07`) presente no último bloco.
- Varre `projects/MeuJogoPS1/assets/**`, `projects/MeuJogoPS1/cd/**` e `cd/**`.
- **Aceite:** `verify.py assets` → **FAIL**, listando pelo menos `cd/ASSETS/ROOM.TMD` e `assets/models/Cubo Padrão.tmd` (estado atual).

### T1.6 Verificação `antifake` · P
- Procura (com `rg`/regex) padrões proibidos em `src/`, `projects/`, `runtime/` e `tools/` (exceto `_arquivado/` e `docs/historico/`):
  - `GeneratePsxExecutable`, `GenerateCdRomBinImage()` sem dados;
  - `|| cp $(TARGET_ELF)`;
  - `Math.Sin(_telemetryPhase`;
  - `AppendLog("[PASSED]` e strings `"[PASSED]` literais no Studio;
  - `"CONVERTERS_INITIALIZED_OK"`;
  - `catch { }` seguido de `return true`;
  - "Validação estática de imagem concluída com sucesso".
- Lista um padrão por linha, com `arquivo:linha`.
- **Aceite:** `verify.py antifake` → FAIL listando os padrões atuais (cada fase vai zerando a lista).

### T1.7 Aposentar a esteira antiga e reescrever o `GATES.md` · P
- **Arquivos:** `GATES.md` (reescrever); mover `tools/ci/run_emulation_validation.py` e `tools/validators/` para `_arquivado/validators_legado/` (**mover, não apagar**).
- O novo `GATES.md` lista os gates G1 a G8 mapeados para `verify.py <sub>`, com o resultado **esperado ao fim do plano**.
- **Aceite:** `GATES.md` só referencia `tools/verify/verify.py`; `grep -r "audit_all" GATES.md` → nada.

---

## F2: Arquivamento das fachadas e limpeza

**Por quê:** existem três interfaces, uma cópia do código C em `src/desktop/`, imagens de CD falsas e binários soltos. Isso confunde qualquer IA que leia o projeto. **Nada é apagado**: tudo vai para `_arquivado/`, com um README explicando o motivo.

### T2.1 Criar `_arquivado/` com README · P
- `_arquivado/README.md` explica: o que é cada pasta, por que foi arquivada (com link para a `AVALIACAO_ESTADO_REAL.md`) e que **não deve ser usada nem modificada**.

### T2.2 Arquivar o Studio C99 sem Raylib · P
- Mover `desktop_studio_c/` → `_arquivado/desktop_studio_c/` e `src/desktop/` → `_arquivado/src_desktop_espelho/`.
- **Atenção:** `runtime/` e `projects/` podem incluir headers de `desktop_studio_c/include`. Antes de mover, rodar `grep -rn "desktop_studio_c" runtime projects src tools Makefile CMakeLists.txt`. Se houver dependência, **parar e reportar**.
- **Aceite:** `verify.py dotnet runtime` continua PASS.

### T2.3 Arquivar o Modern Studio C++ · P
- Mover `modern_studio/` → `_arquivado/modern_studio/` e o `CMakeLists.txt` da raiz (que só servia a ele; confirmar antes) → `_arquivado/modern_studio/CMakeLists.raiz.txt`.
- **Aceite:** `verify.py dotnet runtime` PASS.

### T2.4 Arquivar as imagens de disco falsas e os binários soltos · P
- Mover para `_arquivado/artefatos_falsos/`: `build/iso/game_ps1.*`, `projects/MeuJogoPS1/.tmp/`, `build_pipeline.o`, `math_fix.o` e `ps1_soc_bus.o` da raiz, `gcc_err.txt`, `gcc_out.txt`, `dynamic_e2e_pass.log` e `engine_audit_report.txt`.
- Mover `cd/ASSETS/ROOM.TMD` e `build/test_scene_cube.tmd` para `_arquivado/artefatos_falsos/` (serão gerados de novo na F6).
- **Aceite:** `verify.py iso --cue build/iso/game_ps1.cue` → FAIL "arquivo não encontrado" (ou seja, o artefato falso não existe mais na árvore ativa).

### T2.5 Ajustar o lançador `ps1engine.exe` · P
- **Arquivo:** `tools/launcher/Launcher.cs` (linhas ~249–340: `LaunchAvaloniaStudio` e `LaunchCStudio`).
- Remover `LaunchCStudio` e todo *fallback* para o C99. Se o Avalonia não for encontrado, mostrar `MessageBox` de erro e **retornar 1**.
- Recompilar o `ps1engine.exe` com `csc.exe` (mesmo comando usado antes; ver o `GEMINI.md`, regra 6).
- **Aceite:** com `tools/bin/studio/` renomeado temporariamente, `ps1engine.exe` mostra erro e sai com código 1; com a pasta restaurada, abre o Avalonia.

### T2.6 Remover a cópia do projeto dentro da publicação · P
- **Problema (R-23):** existe `tools/bin/studio/projects/MeuJogoPS1/`. O Studio, iniciado com o diretório de trabalho em `tools/bin/studio`, resolve `projects/MeuJogoPS1` **para essa cópia velha**, e não para o projeto real.
- Mover `tools/bin/studio/projects/` → `_arquivado/copia_projeto_publicacao/`. (A correção definitiva da resolução de caminho fica na T8.1.)
- **Aceite:** `ls tools/bin/studio/projects` → não existe.

---

## F3: Jogo `MeuJogoPS1` compilando do zero

**Por quê:** é o único código PS1 que realmente monta primitivas (`POLY_F4`, `AddPrim`, `DrawOTag` em `src/main.c`). Hoje ele **não compila do zero**.

### T3.1 Corrigir o conflito de tipos `SVECTOR` · P
- **Causa:** `include/psxgte.h:34-36` define `struct _SVECTOR` mas **não** define a macro `_SVECTOR_DEFINED`. Com isso, `include/ps1_collision.h:50-55` e `include/world_rooms.h:19-24` definem um segundo `SVECTOR` anônimo. Desde que o `world_rooms.h` passou a incluir `ps1_libhmd.h` → `psxgte.h`, os dois coexistem.
- **Correção (em todas as cópias do header: `projects/MeuJogoPS1/include/`, `runtime/include/`, `include/` e respectivos `sdk/`):**
  1. Em `psxgte.h`, logo após o `typedef ... SVECTOR;`, acrescentar `#define _SVECTOR_DEFINED 1`.
  2. Em `ps1_collision.h` e `world_rooms.h`, **remover** o `typedef` local e substituir por `#include "psxgte.h"`.
- **Aceite:** `make -C projects/MeuJogoPS1 clean all` → código de saída 0, e `verify.py runtime` continua PASS.

### T3.2 Rastreamento de dependências de headers no Makefile · P
- **Arquivo:** `projects/MeuJogoPS1/Makefile` (e `runtime/Makefile`)
- Acrescentar `-MMD -MP` ao `COMPILE_CFLAGS` e `-include $(OBJS:.o=.d) $(SDK_OBJS:.o=.d)` ao final.
- **Aceite (teste de regressão):** `make` → `touch include/psxgte.h` → `make` **recompila** os `.o` que dependem dele (a saída mostra as linhas `mipsel-none-elf-gcc ... ps1_collision.c`).

### T3.3 Remover o mascaramento de falha do `elf2exe` · P
- **Arquivo:** `projects/MeuJogoPS1/Makefile:45`
- Trocar `$(ELF2EXE) $(TARGET_ELF) $(TARGET) || cp $(TARGET_ELF) $(TARGET)` por `$(ELF2EXE) $(TARGET_ELF) $(TARGET)`. Se o `elf2exe` falhar, o make falha.
- Fazer o mesmo nos templates de projeto que geram esse Makefile. Procurar com `grep -rn "|| cp" src/ tools/ projects/`. **Atenção:** o Studio tem um template de Makefile embutido em `MainWindow.axaml.cs` (~linha 1077).
- **Aceite:** com `ELF2EXE=nao_existe.exe make -C projects/MeuJogoPS1`, o make **falha**; com o valor padrão, passa. `verify.py antifake` não lista mais `|| cp`.

### T3.4 Corrigir o template do grafo de salas no Studio · P
- **Arquivo:** `src/Ps1Engine.Studio/MainWindow.axaml.cs`, `GetGeneratedWorldRoomsHeader()` (~linha 7097)
- **Problema (R-24):** o template gera o `typedef SVECTOR` próprio e **não** inclui `ps1_libhmd.h`, mas o `world_rooms.h` em disco foi editado à mão para incluí-lo. Regenerar pelo Studio reintroduz a divergência.
- **Correção:** o template deve gerar exatamente o header corrigido na T3.1 (`#include "psxgte.h"` e `#include "ps1_libhmd.h"`, sem o `typedef`).
- **Aceite:** um teste xUnit novo chama o gerador (extraí-lo para um método estático em `Ps1Engine.Core`, ex.: `Ps1Engine.Core.World.WorldRoomsCodegen.GenerateHeader(...)`) e compara com o `world_rooms.h` do projeto **ignorando a linha do título**.

### T3.5 Verificar que o `assets.c` do jogo bate com os assets · P
- Ler `projects/MeuJogoPS1/src/assets.c` e `include/assets.h`: quais símbolos o `main.c` usa? (`grep -n "g_AssetData\|asset_" src/main.c`)
- Documentar no `PROGRESS.md` qual gerador é o oficial (`tools/generate_assets_sync.py` ou o Studio). **Não corrigir o gerador aqui**: isso fica na T7.6.
- **Aceite:** registro escrito no `PROGRESS.md`, com a lista dos símbolos usados.

### T3.6 Gate da fase F3 · P
- **Aceite:** `verify.py game` → **PASS** e `verify.py runtime` → PASS. Commit.

---

## F4: Masterização de CD real

**Por quê:** o `mkpsxiso` não está instalado, e o Core gera uma "imagem" de 16 setores vazios. Mas `tools/cdrom_master.py` (340 linhas) **já gerou uma imagem válida** (`output/game.bin` com PVD, `SYSTEM.CNF` e `PS-X EXE`). Ele será a base.

### T4.1 Revisar e parametrizar o `tools/cdrom_master.py` · M
- **Hoje:** os caminhos estão fixos no código (`projects/MeuJogoPS1/cd`, fallback para `./cd`). Ele lê exatamente `ROOM.TMD`, `ROOM.TIM` e `DOOR.VAG`.
- **Mudar para:** `python tools/cdrom_master.py --cd-dir <pasta> --out-bin <arq.bin> --out-cue <arq.cue> [--volume NOME]`
  - incluir **todos** os arquivos da pasta `--cd-dir` (recursivo, com subdiretórios ISO9660 corretos);
  - nomes em maiúsculas 8.3 com `;1`; falhar se algum nome for inválido;
  - **remover o fallback** para `./cd`: se a pasta não existir, sair com código 2;
  - sair com código ≠ 0 se o `SYSTEM.CNF` não existir ou se o EXE do `BOOT` não estiver na pasta.
- **Aceite:** `python tools/cdrom_master.py --cd-dir projects/MeuJogoPS1/cd --out-bin <tmp>/g.bin --out-cue <tmp>/g.cue` seguido de `verify.py iso --cue <tmp>/g.cue` → PASS.

### T4.2 Testes do masterizador · P
- **Arquivo:** `tools/verify/tests/test_cdrom_master.py` (novo, com `unittest` da biblioteca padrão)
- Casos: pasta com 1 EXE + `SYSTEM.CNF` → imagem válida; arquivo de 5 KB → ocupa 3 setores; subpasta `ASSETS/` → diretório no ISO; falta de `SYSTEM.CNF` → código de saída ≠ 0.
- **Aceite:** `python -m unittest discover tools/verify/tests` → todos OK.

### T4.3 Alvo `iso` no Makefile do jogo · P
- **Arquivo:** `projects/MeuJogoPS1/Makefile`
- Substituir o alvo `iso` (que usa o `mkpsxiso`, ausente) por `python ../../tools/cdrom_master.py --cd-dir cd --out-bin output/game.bin --out-cue output/game.cue`. Manter o `mkpsxiso` como opção explícita (`make iso MKPSXISO=1`).
- **Aceite:** `make -C projects/MeuJogoPS1 clean all iso` e depois `verify.py iso --cue projects/MeuJogoPS1/output/game.cue` → PASS.

### T4.4 Gate da fase F4 · P
- **Aceite:** `verify.py game iso` → PASS. Commit.

---

## F5: Boot e renderização no emulador

**Por quê:** nada foi testado no emulador de verdade. O validador antigo dizia "OK" sem rodar nada.

### T5.1 Investigação: como automatizar o DuckStation · M
- **Objetivo:** descobrir **na prática** como rodar o DuckStation sem interação e obter evidência de execução.
- **Investigar (sem chutar flags):**
  1. `duckstation-qt-x64-ReleaseLTCG.exe --help` (ou `-help`): listar as opções reais de linha de comando (`-batch`, `-fastboot`, `-nogui`, `-settings`...);
  2. se o DuckStation grava o **TTY do PS1** (saída de `printf` do jogo) num arquivo de log (*Log to File* e nível/canal TTY nas configurações);
  3. se há forma de fazer uma captura de tela automática.
- **Plano B, se o DuckStation não servir:** o **PCSX-Redux** tem `-run`, `-iso`, `-stdout` e scripting Lua com screenshot. ⚠ **Baixar exige autorização do usuário** (informar nome, origem e tamanho do arquivo).
- **Entregável:** `docs/EMULADOR_AUTOMACAO.md` com os comandos **testados** e a saída real.
- **Aceite:** o documento traz pelo menos um comando que, executado, gera um log contendo texto impresso pelo BIOS ou pelo jogo.

### T5.2 Marcadores TTY no jogo · P
- **Arquivo:** `projects/MeuJogoPS1/src/main.c`
- Acrescentar `printf("PS1ENGINE:BOOT_OK\n")` após a inicialização e `printf("PS1ENGINE:FRAME %u\n", n)` a cada 60 quadros (contador inteiro; **sem float**). `printf` já existe no SDK do projeto (`psxapi_stdio.s`).
- **Aceite:** compila com `-Werror` (`verify.py game` PASS).

### T5.3 Verificação `emulator` no `verify.py` · M
- Usa o método da T5.1: inicia o emulador com o `.cue`, espera **até N segundos**, encerra o processo e lê o log.
- **PASS** somente se o log contiver `PS1ENGINE:BOOT_OK` **e** `PS1ENGINE:FRAME 120` (≥ 2 s de jogo rodando). **Timeout sem os marcadores = FAIL.** **Emulador ausente = SKIP** (que não conta como PASS).
- **Aceite:** `verify.py emulator --cue projects/MeuJogoPS1/output/game.cue` → PASS (ou, se o jogo travar, FAIL com o log; nesse caso seguir para a T5.4).

### T5.4 Corrigir o que impedir o boot ou a renderização do `MeuJogoPS1` · M a G
- Escopo **aberto e guiado por evidência**: usar o log da T5.3 para achar a causa. Suspeitas iniciais: inicialização de interrupções, `ResetGraph`, `VSync`, endereço de pilha no `SYSTEM.CNF` (`801FFFF0`) e o `_ramsize` do linker script.
- **Aceite:** `verify.py emulator` → PASS, **e o usuário confirma visualmente** que aparecem polígonos (o portão do teste T5.5).

### T5.5 Fazer o demo do `runtime/` desenhar (ou rebaixá-lo) · M
- **Problema (R-08):** `runtime/src/backend_ps1.c` não desenha. `HAL_EndFrame()` está vazio (linha 39), `HAL_RenderMesh_Textured_PS1()` (linha 54) não escreve nenhuma primitiva, e `runtime/src/main.c:102` passa um `Transform3D` como se fosse a malha.
- **Opção A (recomendada):** reescrever o `backend_ps1.c` usando as mesmas APIs que o `MeuJogoPS1/src/main.c` usa (`ClearOTagR`, `POLY_F4`/`POLY_G3` com `setPolyF4`, `AddPrim`, `DrawSync`, `VSync`, `PutDrawEnv`, `PutDispEnv` e `DrawOTag`). `HAL_RenderMesh_*` passa a receber uma estrutura de malha real (vértices `SVECTOR` + índices) e um cubo estático é definido no `main.c`.
- **Opção B:** se a opção A for grande demais, transformar o `runtime/` em **biblioteca** (sem `main.c` próprio), documentar que o demo de referência é o `MeuJogoPS1` e remover a alegação de "demo do runtime" da documentação.
- **Decisão:** perguntar ao usuário antes de começar.
- **Aceite (A):** o demo do runtime masterizado com a T4.1 passa no `verify.py emulator`, e `mipsel-none-elf-size` mostra `.bss` ≥ 256 KB (os buffers OT e primitivas existem de fato). **Aceite (B):** `runtime/` compila como `libps1runtime.a` e o `MeuJogoPS1` linka contra ela.

---

## F6: Conversores de assets corretos

### T6.1 Teste que reproduz o bug do VAG (vermelho primeiro) · P
- **Arquivo:** `tests/Ps1Engine.Tests/VagRoundTripTests.cs` (novo)
- Implementar no **próprio teste** um decodificador ADPCM de referência no padrão do SPU:
  - cabeçalho big-endian; byte 0 do bloco = `shift` (bits 0–3) e `filtro` (bits 4–6);
  - amostra = `((nibble << 12) as int16) >> shift` + predição com filtros `(0,0) (60,0) (115,−52) (98,−55) (122,−60)` / 64.
- **Casos:**
  - `Header_IsBigEndian`: versão lida em BE = 3, tamanho dos dados em BE = tamanho do arquivo − 48, sample rate BE = 22050.
  - `RoundTrip_Sine_SnrAbove30dB`: soma de senoides 440 Hz + 1250 Hz, 11200 amostras.
- **Aceite:** o teste **falha** no código atual com SNR ≈ 3 dB (comprova o bug). **Não corrigir nesta tarefa.**

### T6.2 Corrigir o cabeçalho do VAG para big-endian · P
- **Arquivo:** `src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs`, `WriteVagHeader` (linhas ~71–90)
- Usar `BinaryPrimitives.WriteUInt32BigEndian` para versão, tamanho de dados e sample rate.
- **Aceite:** o teste `Header_IsBigEndian` passa.

### T6.3 Corrigir a escala do shift do ADPCM · M
- **Arquivo:** `VagAdpcmEncoder.cs`, linhas 109, 125–170
- **Hoje:** o encoder quantiza com `nibble × 2^shift` e grava `shift`. O SPU decodifica `nibble × 2^(12−shift)`.
- **Correção:** buscar o *shift* real `s` em 0..12, quantizar com `nibble = round(diff / 2^(12−s))`, limitar o nibble a −8..7 (**hoje não há limite**: confirmar na linha ~163) e gravar `s` no cabeçalho do bloco. A predição deve usar o valor **decodificado e saturado em int16**, exatamente como o decodificador faz, para não acumular erro.
- **Também:** usar aritmética inteira na predição (`(s1*f0 + s2*f1) >> 6`) com os coeficientes inteiros ×64, não `double`, para reproduzir o hardware bit a bit.
- **Aceite:** `RoundTrip_Sine_SnrAbove30dB` passa (meta ≥ 30 dB); os 37 testes antigos continuam passando.

### T6.4 Gravador de TMD real no Core · M
- **Arquivo:** `src/Ps1Engine.Core/Assets/Compilers/TmdWriter.cs` (novo)
- **Entrada:** `IntermediateModel` (já existe). **Saída:** TMD Sony: cabeçalho `0x41`, flags 0, 1 objeto, tabela de objeto (`vert_top`, `n_vert`, `normal_top`, `n_normal`, `primitive_top`, `n_primitive`, `scale`) com offsets **relativos ao início da tabela de objetos**; vértices `SVECTOR` Q12 (×4096, arredondado, limitado a int16 **com erro** se estourar); normais Q12; primitivas `F3`/`F4` (flat, sem luz) no mínimo, com o cabeçalho de primitiva correto (`olen`, `ilen`, `flag`, `mode`).
- **Referência:** consultar a especificação de formato TMD (ex.: PSX-SPX / "File Formats" da Sony) e citar a fonte no topo do arquivo.
- **Aceite:** teste xUnit `TmdWriterTests`: um cubo de 8 vértices e 6 quads gera um arquivo que o validador TMD da T1.5 aprova (chamar o validador Python pelo teste ou duplicar a checagem em C#) e as contagens batem.

### T6.5 Regerar os TMD quebrados · P
- Gerar `projects/MeuJogoPS1/assets/models/cube.tmd` (substituir só se o validador reprovar o atual) e um novo `projects/MeuJogoPS1/cd/ASSETS/ROOM.TMD`, usando um pequeno comando da CLI (`ps1cli convert mesh <obj> <tmd>`; ver T7.5) ou um teste utilitário.
- Remover ou renomear `assets/models/Cubo Padrão.tmd` (32 bytes, nome com espaço e acento, inválido como símbolo C). Atualizar `tools/generate_assets_sync.py` para **validar** o TMD antes de embutir.
- **Aceite:** `verify.py assets` → PASS.

### T6.6 Melhorar a quantização TIM 4 bpp (baixa prioridade) · M
- **Problema (R-28):** num gradiente simples, a quantização para 16 cores descartou o canal verde.
- Revisar o *median cut* em `TimTextureCompiler.cs`. Teste: num gradiente RG 16×16, o erro médio por canal deve ser < 24 (em 0–255) e as médias de R, G e B devem ficar a ±20 das originais.
- **Aceite:** o teste novo passa.

### T6.7 Gate da fase F6 · P
- **Aceite:** `verify.py dotnet assets` → PASS. Commit.

---

## F7: Builder do Core real (sem fabricação)

**Por quê (R-03, R-04):** `src/Ps1Engine.Core/Build/Ps1ProjectBuilder.cs` não compila nada. Ele gera um EXE de zeros (`GeneratePsxExecutable`, linha 356), escreve um `output.map` com texto fixo (linha ~219), "valida" esse mapa, gera um CD vazio (`GenerateCdRomBinImage`, linha 540) e, se o `elf2exe` falhar, devolve `true` com o EXE falso (`ConvertElfToExe`, linhas 597–628).

### T7.1 Executor de processos com captura · P
- **Arquivo:** `src/Ps1Engine.Core/Build/ProcessRunner.cs` (novo)
- `ProcessRunner.Run(string exe, string args, string workDir, TimeSpan timeout, IDictionary<string,string>? env)` → `ProcessResult { ExitCode, StdOut, StdErr, TimedOut, Duration }`. Timeout **mata a árvore de processos** e devolve `TimedOut=true`. **Nunca lança exceção para esconder falha.**
- **Aceite:** testes xUnit: `cmd /c exit 3` → `ExitCode=3`; `ping -n 10 127.0.0.1` com timeout de 1 s → `TimedOut=true`.

### T7.2 Detecção real de toolchain · P
- **Arquivo:** `src/Ps1Engine.Core/Build/ToolchainManager.cs` (75 linhas, já existe)
- `CheckPlatformToolchain(Ps1)` deve **executar** `mipsel-none-elf-gcc --version` (via `ProcessRunner`) e validar o código de saída. O mesmo para `make --version` e para a existência do `tools/elf2exe.exe`. Ordem de busca: variável `PS1_GCC_BIN` → `config.ini` → PATH → caminho padrão conhecido.
- **Aceite:** teste xUnit com PATH vazio e sem config → status `Missing` com o motivo; na máquina do usuário → `Ready`, com a versão "12.3".

### T7.3 Reescrever o `Ps1ProjectBuilder.BuildProject` · G
- **Novo fluxo (cada passo devolve erro real e interrompe o build):**
  1. Resolver o diretório do projeto (**sem** subir pastas aleatoriamente; ver T8.1). Receber o caminho **explícito**.
  2. Checar a toolchain (T7.2). Se faltar algo → erro.
  3. Linter de float (manter `HasSiliconFloatViolation`, que já é real).
  4. `make -C <proj> all` via `ProcessRunner` (PATH preparado com o GCC). Código ≠ 0 → `Success=false` com os erros do GCC extraídos do stderr (`arquivo:linha:coluna: error: ...`).
  5. Ler o `build/output.map` **gerado pelo linker** → `ParseAndValidateMemoryMap` (que já existe). Se o arquivo não existir → erro.
  6. Validar o `build/MAIN.EXE`: magic `PS-X EXE`, text size > 0, e **não** começar com `\x7fELF`.
  7. Masterizar: `python tools/cdrom_master.py --cd-dir <proj>/cd --out-bin <proj>/output/game.bin --out-cue ...`. Código ≠ 0 → erro.
  8. Preencher `ExeSizeBytes`, `BinSizeBytes`, `TextBytes` etc. **a partir dos arquivos reais**.
- **Remover:** `GeneratePsxExecutable()`, `GenerateCdRomBinImage()` sem dados, o texto fixo do mapa e o fallback de `ConvertElfToExe` (passa a devolver `false` quando falhar). `CalculateEdc`, `CalculateEcc` e `FormatSector` podem ficar se forem usados por testes de EDC; senão, arquivar.
- **Aceite:** `BuildProject("projects/MeuJogoPS1")` → `Success=true`, EXE idêntico ao de `make`, e `verify.py iso` aprova a imagem; introduzindo um erro de sintaxe num `.c` → `Success=false`, com o erro do GCC na lista. `verify.py antifake` não lista mais `GeneratePsxExecutable`.

### T7.4 Atualizar os testes que dependiam do gerador falso · P
- **Arquivo:** `tests/Ps1Engine.Tests/CliContractsTests.cs`, linhas 58 e 65 (chamam `GeneratePsxExecutable` e `GenerateCdRomBinImage`)
- Substituir por testes de integração marcados `[Trait("Category","Integration")]` que chamam o `BuildProject` real, pulados **com `Skip` explícito** se a toolchain não existir (o `verify.py` conta isso como SKIP, não PASS).
- **Aceite:** `dotnet test` → todos passam na máquina do usuário.

### T7.5 CLI `convert` e `build` reais · M
- **Arquivo:** `src/Ps1Engine.Cli/Program.cs`, `ExecuteConvert` (linhas ~160–180) devolve só `"CONVERTERS_INITIALIZED_OK"`
- Implementar: `convert texture <png|bmp> <out.tim> [--bpp 4|8|16]`, `convert audio <wav16> <out.vag>`, `convert mesh <obj> <out.tmd>` (usa a T6.4). `build <projeto>` usa a T7.3. Todos com `--json` e códigos de saída ≠ 0 em erro.
- **Aceite:** `ps1cli convert audio teste.wav out.vag --json` → `success:true` e o arquivo passa no validador VAG; com arquivo inexistente → `success:false`, exit ≠ 0.

### T7.6 Corrigir o `RebuildProjectAssets` (passo 3 do pipeline) · M
- **Problema (R-32):** `MainWindow.axaml.cs:5792` **sobrescreve** o `src/assets.c` do jogo com um `Assets_Init` vazio e declara `extern const uint8_t asset_<nome>[]` que **nunca são definidos** (erro de link se usados). Nomes com espaço ou acento geram símbolos C inválidos.
- **Correção:** mover a geração para o Core (`Ps1Engine.Core.Assets.AssetsCodegen`), definindo os arrays de verdade (bytes do arquivo, `__attribute__((aligned(4)))`, sanitizando os nomes para `[A-Za-z0-9_]`) e **validando** cada asset (T1.5) antes de embutir. Unificar com `tools/generate_assets_sync.py`: escolher **um** gerador oficial e arquivar o outro.
- **Aceite:** regerar os assets → `verify.py game` PASS; teste xUnit verifica que `"Cubo Padrão.tmd"` vira `cubo_padrao_tmd`.

### T7.7 Gate da fase F7 · P
- **Aceite:** `verify.py dotnet game iso antifake` → `antifake` sem as entradas de builder e CLI. Commit.

---

## F8: Studio Avalonia sem fachadas

Arquivo principal: `src/Ps1Engine.Studio/MainWindow.axaml.cs` (12.466 linhas). **Regra desta fase:** cada botão ou faz o que diz, ou é **removido** ou **desabilitado com tooltip "Não implementado"**. Nunca deve mostrar sucesso falso.

### T8.1 Resolver o diretório do projeto corretamente · M
- **Problema (R-23):** `Path.Combine(Directory.GetCurrentDirectory(), "projects", "MeuJogoPS1")` aparece em vários lugares (ex.: linhas 2232 e 5796), e o `ResolveProjectDirectory` do Core sobe pastas procurando qualquer `projects/MeuJogoPS1`.
- **Correção:** um único `ProjectContext.CurrentProjectPath` no Studio, definido por "Abrir Projeto" ou pelo último projeto salvo no `config.ini`. Na primeira execução, padrão = `<raiz do repositório>/projects/MeuJogoPS1`, localizada a partir do `ps1engine.exe` (a raiz é a pasta que contém `Ps1EngineStudio.sln`). Substituir **todas** as ocorrências (`grep -n '"projects", "MeuJogoPS1"'`).
- **Aceite:** `grep -c '"projects", "MeuJogoPS1"' MainWindow.axaml.cs` → 0; o Studio aberto via `ps1engine.exe` mostra na barra de status o caminho real do projeto.

### T8.2 Pipeline Build & Run (F5) real e assíncrono · G
- **Arquivo:** `OnBuildAndRunClick` (linha 2203) e `OnBuildPipelineStepTick` (linha 2228), que hoje é uma máquina de estados movida por timer.
- **Reescrever** como `async Task` sequencial: salvar arquivos → gerar grafo de salas (T3.4) → assets (T7.6) → `BuildProject` (T7.3), exibindo **ao vivo** a saída do GCC no log → mapa de memória real → ISO real → lançar o emulador (T8.3). Cada passo mostra o tempo real e **para no primeiro erro**, exibindo a mensagem do erro.
- A mensagem final "Build & Run concluído" **só** aparece se todos os passos devolverem sucesso.
- **Aceite:** com o projeto correto → o emulador abre o jogo (o usuário confirma); com um erro de sintaxe injetado → o pipeline para no passo 4 e mostra `arquivo.c:linha: error: ...`.

### T8.3 Lançamento do emulador com a imagem real · P
- **Arquivos:** `OnLaunchEmulatorClick` (linha 1800), `LaunchDuckStationWithIpc` (linha 1825), `OnBuildIso2352Click` (linha 3356, que hoje chama `GenerateCdRomBinImage()`)
- Usar o `.cue` gerado pela T7.3. Se não existir → erro "Compile primeiro (F5)". Usar só as flags confirmadas na T5.1. Remover o texto "IPC TTY ativo" se o IPC não existir de fato.
- **Aceite:** `verify.py antifake` não lista `GenerateCdRomBinImage` no Studio.

### T8.4 Telemetria: remover os dados inventados · P
- **Arquivo:** `OnTelemetryTick` (linha 3864) gera CPU, GPU, SPU, RAM e FPS com `Math.Sin`/`Math.Cos`.
- **Correção:** os gráficos mostram **apenas dados reais**: RAM, `.text`, `.bss` e scratchpad vindos do último `Ps1BuildResult` (estáticos, do mapa real). CPU, GPU, FPS etc. aparecem como **"— (sem conexão com o emulador)"**. Remover o timer de senoides.
- **Aceite:** `grep -n "Math.Sin(_telemetryPhase" MainWindow.axaml.cs` → nada.

### T8.5 Botão "Auditoria" real · P
- **Arquivo:** `OnAuditClick` (linha 3830) imprime três `[PASSED]` fixos.
- **Correção:** executar `python tools/verify/verify.py antifake game --json` via `ProcessRunner` e mostrar o resultado real no log.
- **Aceite:** com um `float` injetado num `.c` do jogo, o botão mostra FAIL.

### T8.6 "Salvar Como" real · P
- **Arquivo:** `OnSaveAsClick` (linha 2915)
- Abrir `StorageProvider.SaveFilePickerAsync`/`OpenFolderPickerAsync` e copiar o projeto (sem `build/`, `output/` ou `.tmp/`) para o destino escolhido. Mostrar erro se a cópia falhar.
- **Aceite:** teste manual: a pasta de destino contém `src/`, `include/` e `Makefile` idênticos.

### T8.7 "Baixar dependências" honesto · P
- **Arquivo:** `OnDownloadDependenciesClick` (linha 2422) é uma animação de 4 passos que não baixa nada.
- **Correção:** trocar por "Verificar dependências", que roda a `ToolchainManager` (T7.2) e lista o que está presente ou ausente com caminhos e versões. **Download automático fica fora do escopo**: mostrar links oficiais no texto.
- **Aceite:** com o PATH sem o GCC MIPS, o painel mostra "mipsel-none-elf-gcc: AUSENTE".

### T8.8 Botões que só escrevem no log · M
- **Lista inicial** (26 handlers que só fazem log ou mudam visibilidade; os de modal e abas são legítimos):

  | Handler | Linha | Ação |
  |---|---|---|
  | `OnReverbOffClick` … `OnReverbSpaceClick` (6) | 5321+ | Gravar o modo de reverb na configuração do projeto, usada pelo codegen do jogo (`SpuSetReverbModeType`), **ou** desabilitar |
  | `OnExpandAllTreeClick` / `OnCollapseAllTreeClick` | 5494 / 5500 | Percorrer o `TreeView` e mudar `IsExpanded` de verdade |
  | `OnPlayTodClick` | 4962 | Verificar se existe player TOD; se não, desabilitar |
  | `OnMenuSimulateSelectClick`, `OnIntroResetClick` | — | Revisar |

- **Procedimento:** rodar o script de análise de handlers (no apêndice B) e classificar **cada** um dos 255 handlers como `REAL`, `UI` (só navegação, legítimo) ou `FACHADA`. Registrar a tabela em `docs/STUDIO_HANDLERS.md`. Corrigir ou desabilitar todos os `FACHADA`.
- **Aceite:** `docs/STUDIO_HANDLERS.md` sem nenhum `FACHADA` pendente.

### T8.9 Varredura de mensagens de sucesso fixas · P
- `grep -nE 'AppendLog\(\$?"(✔|🎉|\[PASSED\])' MainWindow.axaml.cs` → revisar cada ocorrência: a mensagem tem de estar **depois** de uma verificação real do resultado. Corrigir as que não estiverem.
- **Aceite:** lista revisada anexada ao `docs/STUDIO_HANDLERS.md`.

### T8.10 Publicar e gate da fase F8 · P
- `dotnet publish src/Ps1Engine.Studio -c Release -o tools/bin/studio` e recompilar o lançador (regra 6 do `GEMINI.md`).
- **Aceite:** `verify.py all` → PASS (com no máximo `emulator` SKIP, **se** autorizado pelo usuário) **e** teste manual: `ps1engine.exe` → F5 → jogo rodando no DuckStation. Commit.

---

## F9: Driver de CD-ROM do runtime

### T9.1 Teste que prova o problema · M
- **Suspeita (R-09):** `CdRead` (`runtime/src/ps1_libcd.c:309-335`, mesma cópia em `projects/MeuJogoPS1/src/ps1_libcd.c`) programa o DMA3 direto, **sem** enviar `CdlSetloc`/`CdlReadN` ao controlador (`0x1F801800`) e sem esperar a interrupção INT1 de "setor pronto".
- Criar no `MeuJogoPS1` (atrás de `#ifdef PS1_CD_SELFTEST`) uma rotina que lê o `SYSTEM.CNF` do disco por LBA (via `CdSearchFile` + `CdRead`) e imprime `PS1ENGINE:CDTEST OK <primeiros 8 bytes>` ou `FAIL`.
- **Aceite:** `verify.py emulator` com `PS1_CD_SELFTEST=1` mostra o resultado (provavelmente FAIL hoje).

### T9.2 Implementar a leitura correta · G
- Implementar a sequência real: `Setloc(MSF)` → `ReadN` → para cada INT1, ler o setor do buffer do controlador (via DMA3 com o `BCR` do setor) → `Pause` no final. Tratar INT5 (erro). Usar como referência o comportamento documentado (PSX-SPX, seção CDROM) e o `psxcd` do PSn00bSDK (**licença MPL-2.0**: anotar se algum trecho for adaptado).
- **Aceite:** T9.1 → `PS1ENGINE:CDTEST OK BOOT = c` (os primeiros bytes do `SYSTEM.CNF`).

### T9.3 Propagar para as cópias · P
- Atualizar `runtime/src/ps1_libcd.c` e `projects/MeuJogoPS1/src/ps1_libcd.c` (enquanto a F11 não unificar as cópias).
- **Aceite:** `verify.py runtime game emulator` PASS. Commit.

---

## F10: Documentação final e árvore de arquitetura

### T10.1 Reescrever o `ARQUITETURA_DO_PROJETO.md` · M
- **Gerar a árvore a partir do disco**, não da memória: `git ls-files | python tools/verify/arvore.py` (script novo, que imprime a árvore até a profundidade 3 com a contagem de arquivos).
- **Seções:**
  1. Visão geral (Studio Avalonia → Core → `make`/GCC MIPS → `cdrom_master.py` → DuckStation);
  2. Árvore real;
  3. Responsabilidade de cada pasta;
  4. Fluxo de build ponta a ponta (diagrama);
  5. O que está **arquivado** e por quê;
  6. O que **não está implementado** (PS2, telemetria ao vivo, IPC com emulador);
  7. Regras de hardware (só as que o código cumpre e que o `verify.py` checa);
  8. Riscos conhecidos.
- **Remover** todas as menções a módulos inexistentes ou arquivados como se estivessem ativos.
- **Aceite:** um script verifica que **todo caminho citado** no documento existe (`verify.py docs`, subcomando novo e simples); a árvore bate com `git ls-files`.

### T10.2 Atualizar o `PROGRESS.md` · P
- Marcar cada bug R-xx resolvido com a tarefa, o commit e o comando de aceite.
- **Aceite:** nenhum bug marcado "resolvido" sem o hash do commit.

### T10.3 Atualizar os manuais · M
- Revisar o `MANUAL_DE_CRIACAO_DE_JOGOS_PS1.md`, o `MANUAL_TECNICO_ENGINE_PS1_OFFLINE.md` e o `docs/GUIA_DE_RESOLUCAO_MANUAL_WINDOWS.md`. Remover as instruções do Studio C99/Raylib, corrigir os comandos de build (ISO via `cdrom_master.py`) e incluir o `verify.py`.
- **Aceite:** todo comando citado nos manuais foi executado uma vez e funciona (lista anexada ao PR/commit).

### T10.4 Arquivar documentos históricos · P
- Mover `TASK_EXECUTION.md`, `CONVERSA_COMPLETA_ENGINE_PS1.md` e `PS1_ENGINE_ANTIGRAVITY_SPEC.md` (spec do Studio C++ arquivado) para `docs/historico/`. Atualizar o `PLANO_DE_IMPLEMENTACAO_ENGINE_PS1_PS2.md` com um aviso no topo: "PS2 fora do escopo; ver o PLANO_DE_CORRECAO.md".
- **Aceite:** a raiz contém só os documentos ativos.

### T10.5 Revisar as regras do `GEMINI.md` · P
- **Sugestão para o usuário decidir:** a regra 5 (delegar tudo às 7 contas Docker) e a regra de "atualização contínua" geraram muita documentação sem verificação. Propor trocar por: "Toda tarefa segue o `PLANO_DE_CORRECAO.md`, a seção 0.3, e é aceita somente via `verify.py`."
- **Aceite:** **aprovação do usuário** antes de editar.

---

## F11 (opcional, depois): Débito estrutural

Fazer **somente** depois da F10, com tudo verde no `verify.py all`.

| Tarefa | Descrição | Tam. |
|---|---|---|
| **T11.1** | Unificar os headers e fontes do PS1, hoje triplicados (`include/`, `runtime/include/`, `projects/MeuJogoPS1/include/`; `src/*.c` soltos na raiz de `src/`; `src/sdk` × `runtime/src/sdk` × `projects/.../src/sdk`). Uma única biblioteca `runtime/` (T5.5-B), e o projeto de jogo só referencia. | G |
| **T11.2** | Dividir o `MainWindow.axaml.cs` (12.466 linhas) em *views* e *view models* por aba (MVVM com `CommunityToolkit.Mvvm`), uma aba por tarefa. | G (várias) |
| **T11.3** | Testes de valores de referência para a matemática Q12/Q16.16 (seno/cosseno LUT, RTPS, NCLIP e AVSZ contra valores calculados à mão). | M |
| **T11.4** | Limitar o tamanho das funções C (40 funções com mais de 80 linhas; maior: `ComputeAutoIndent` com 442 linhas, que já está arquivada). Prioridade só para o código ativo. | M |

---

## F12 (futura): CLI para criar jogos com IA

**Pedido do usuário (2026-10-09):** usar IA para criar jogos de PS1 pela CLI. A base já existe e funciona (`ps1cli toolchain | convert | assets | build`, todos com `--json` e erros estruturados do GCC; gate do emulador com marcadores TTY). Próximos passos:

| Tarefa | Descrição | Tam. |
|---|---|---|
| **T12.1** | `ps1cli new <nome> [--template cubo\|menu]`: cria um projeto mínimo **que compila e dá boot** (copiado de um template testado pelo `verify.py`), sem sobrescrever projetos existentes | M |
| **T12.2** | `ps1cli run <projeto> [--seconds N] --json`: compila, masteriza, roda no DuckStation e devolve os marcadores TTY e a sonda de framebuffer como JSON (reaproveita `tools/verify/emulator.py`) | M |
| **T12.3** | Biblioteca de "receitas" C documentada para a IA (desenhar malha TMD, ler controle, tocar VAG, trocar de sala), cada uma com um teste no emulador | G |
| **T12.4** | `ps1cli describe --json`: lista APIs do runtime, formatos aceitos, limites de hardware e convenções do projeto (para dar contexto a um agente) | P |
| **T12.5** | Guia `docs/IA_CRIANDO_JOGOS.md` com o ciclo editar → build → run → ler erros, usando apenas comandos verificados | P |

## Apêndice A: Mapa bug → tarefa

| Bug (PROGRESS) | Descrição curta | Tarefa(s) |
|---|---|---|
| R-01 | Studio C99 sem Raylib | T2.2 |
| R-02 | Modern Studio com ImGui falso, sem SDL2 | T2.3 |
| R-03 | `BuildProject` fabrica EXE, mapa e CD | T7.3 |
| R-04 | Fallback falso em `ConvertElfToExe` | T7.3 |
| R-05 | Conflito de `SVECTOR` | T3.1 |
| R-06 | Makefile sem `-MMD` | T3.2 |
| R-07 | `\|\| cp` no Makefile | T3.3 |
| R-08 | Backend do runtime não desenha | T5.5 |
| R-09 | `CdRead` sem comandos ao controlador | T9.1 a T9.3 |
| R-10 | Cabeçalho VAG little-endian | T6.1, T6.2 |
| R-11 | Shift ADPCM invertido | T6.1, T6.3 |
| R-12 | TMD inválidos | T6.4, T6.5 |
| R-13 | Imagens de CD falsas | T2.4, T4.1 |
| R-14 | Telemetria senoidal | T8.4 |
| R-15 | Botão "Auditoria" fixo | T8.5 |
| R-16 | "Salvar Como" falso | T8.6 |
| R-17 | "Baixar dependências" falso | T8.7 |
| R-18 | Reverb e árvore só no log | T8.8 |
| R-19 | CLI `convert` falso | T7.5 |
| R-20 | Validador de emulação aprova sem rodar | T1.7, T5.3 |
| R-21 | Gates só checam existência | T1.1 a T1.7 |
| R-22 | `audit_all.py` depende de binários antigos | T1.7 |
| R-23 | Studio usa a cópia do projeto em `tools/bin/studio` | T2.6, T8.1 |
| R-24 | `world_rooms.h` diverge do template | T3.4 |
| R-25 | `MainWindow.axaml.cs` com 12 mil linhas | T11.2 |
| R-26 | Fontes e headers triplicados | T11.1 |
| R-27 | PS2 inexistente | fora do escopo |
| R-28 | Quantização TIM 4 bpp ruim | T6.6 |
| R-29 | Sem controle de versão | T0.1 |
| R-31 | Testes rasos | T6.1, T6.4, T7.1, T11.3 |
| R-32 | `RebuildProjectAssets` sobrescreve `assets.c` | T7.6 |

## Apêndice B: Script de classificação de handlers (para a T8.8)

```python
# Lista handlers *Click do MainWindow.axaml.cs cujo corpo só chama log/status.
import re, sys
s = open('src/Ps1Engine.Studio/MainWindow.axaml.cs', encoding='utf-8').read()
hs = list(re.finditer(r'(?:private|public) (?:async )?(?:void|Task) (\w+Click)\([^)]*\)\s*\{', s))
LOG = {'UpdateStatus','AppendLog','ToString','Format','Add'}
for k, m in enumerate(hs):
    end = hs[k+1].start() if k+1 < len(hs) else len(s)
    i = m.end(); d = 1; j = i
    while d and j < end:
        d += {'{':1,'}':-1}.get(s[j], 0); j += 1
    calls = set(re.findall(r'\b([A-Z]\w*)\s*\(', s[i:j-1]))
    line = s.count('\n', 0, m.start()) + 1
    print(f"{line}\t{m.group(1)}\t{'SO_LOG' if not calls - LOG else 'CHAMA:' + ','.join(sorted(calls - LOG))[:80]}")
```

## Apêndice C: Modelo de relatório de tarefa (para a IA executora)

```markdown
## Tarefa T<id>: <título>
**Status:** CONCLUÍDA | BLOQUEADA (motivo) | PARCIAL (o que falta)

### Comando de aceite executado
<comando exato>

### Saída real
<colar a saída, sem editar>

### Commit
<hash> T<id>: <resumo>

### 📋 Relatório de Alterações
* **Arquivos Modificados:** ...
* **Trechos Alterados:** ...
* **Arquivos Preservados:** ...
```
