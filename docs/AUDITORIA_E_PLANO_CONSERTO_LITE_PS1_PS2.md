# Auditoria Completa e Plano de Conserto — Vektor Engine Lite (PS1 e PS2) & Runtime PS2

> **Objetivo deste documento:** registrar **cada bug real, valor errado no código, trava artificial de UI, falta física de arquivos/toolchains e pendência no runtime C/C#** encontrados ao comparar os pacotes **PS1 Lite** e **PS2 Lite** com o repositório raiz (`Alpha`). Tudo aqui foi verificado diretamente no código-fonte e no sistema de arquivos do projeto.

---

## 1. Resumo Executivo (Por que o `auditar_lite.py` aprovava pacotes com faltas)

O script `tools/lite/auditar_lite.py` valida hoje apenas:
1. Se não há código `.c`/`.s`/`.vsm` da engine vazando fora de `templates/starter`;
2. Se os hashes SHA-256 listados em `lite-manifesto.json` e `lib/variantes.json` batem;
3. Se alguns arquivos mínimos fixos existem.

Ele **não valida**:
- Se todos os modos de build da UI (`DIARIO=1`, `HotReload`, `Record`, `Replay`, `Menu + 16 bits`, `Rede + Dev`, `Multitap`, `2D`) realmente possuem `.a` compilada ou flags no `Makefile`;
- Se o `templates/Makefile` do Lite acompanha o `Makefile` canônico da raiz (`*_data.c`, variáveis de build, `LITE_HOME`);
- Se as ferramentas e assets pesados já existentes em `tools/` (`toolchains`, `ps2dev`, `play`, `ffmpeg`, `soundfonts`, `ps2link`, `psxavenc`, `openbios`, `texture_packs`, `ps1cli`, `ps2servidor`, `make.exe`) foram copiados para o pacote ou possuem instalador/extrator executável.

---

## 2. PS1 Lite — Bugs no Código, Valores Errados e Faltas Reais

### 2.1. Bugs de Código e Templates Desatualizados
- [x] **[BUG CRÍTICO] `VektorEngineLite/PS1/templates/Makefile` está desatualizado em relação a `projects/MeuJogoPS1/Makefile`:**
  - Corrigido no modo binário Lite: `GAME_SRCS` agora inclui os dados opcionais de Arsenal, Física e Motor 2D quando esses arquivos existem, e `LITE_GAME_OBJS` os encaminha ao link.
  - `ENGINE_C` e `OBJ_ORDEM` também foram sincronizados com a lista canônica de módulos e dados opcionais.
- [x] **[BUG CRÍTICO] Criar projeto 2D (`ProjectStarter.Jogo2d`) quebra no PS1 Lite (`src/Ps1Engine.Core/Build/ProjectTemplate.cs`):**
  - `bool usarLite = liteHome != null && starter != ProjectStarter.Jogo2d && ...`
  - Resolvido: a seleção Lite usa `templates/starter_2d` para `Jogo2d` e `templates/starter` nos demais starters.
- [x] **[BUG] 4 modos de compilação do `Ps1ProjectBuilder.cs` (linhas 428–444) não funcionam de verdade no PS1 Lite:**
  - Resolvido e provado em build isolado usando apenas `VektorEngineLite\Distribuicao\PS1`: todas as 11 bibliotecas (`libvektor_ps1.a`, `_final`, `_diario`, `_vivo`, `_gravar`, `_repetir`, `_dev_demo`, `_final_demo`, `_diario_demo`, `_vivo_demo`, `_2d`) estão compiladas e atualizadas; `VektorEngineLite/PS1/templates/Makefile` também seleciona a variante correta no `make` avulso.
  - Provados ponta a ponta (EXIT=0): `2D`, `dev`, `final`, `diario`, `vivo`, `gravar` e `repetir`.
- [x] **[BUG DE CAMINHO] `ToolchainManager.cs` não procurava ferramentas dentro do PS1 Lite:** agora busca GCC, make, Python portável, `elf2exe`, `cdrom_master.py` e DuckStation portátil no Lite, ao lado do executável e em `%LOCALAPPDATA%\VektorEngineLite\tools\`.
- [x] **[VALOR ERRADO] `LITE_HOME` padrão inválido nos Makefiles dos templates PS1:**
  - Resolvido nos templates PS1 3D e 2D: o padrão consulta `PS1ENGINE_LITE_HOME` e emite erro de configuração explícito se estiver vazio. O Studio também passa `LITE_HOME` na chamada de compilação.
- [x] **[DRIFT] Headers do starter PS1 divergentes de `projects/MeuJogoPS1/include`:**
  - `VektorEngineLite/PS1/templates/starter/include/versao.h` sincronizado com `projects/MeuJogoPS1/include/versao.h` (`2026-12-13 126dac6`).
  - `assets_cd_paths.h` é regenerado limpo no build/stager (não entra no starter).
- [x] **[QUEBRADO NO LITE] Painel de ferramentas CLI (`src/Ps1Engine.Core/Build/Ps1FerramentasCli.cs`):**
  - Corrigido o resolvedor: prioriza `bin/ps1cli.exe` (self-contained single-file) no Lite/AppContext e mantém fallback para `tools/bin/`.
  - `VektorEngineLite\PS1\bin\ps1cli.exe` e `Distribuicao\PS1\bin\ps1cli.exe` publicados e testados.
- [x] **[BUG NO BOOT/DIAGNÓSTICO] Preflight e crash reporter falham em silêncio ou no diretório errado:**
  - Implementados `CatalogoErrosEngine.cs`, `DiagnosticoEngine.cs`, `AlertaNativoWindows.cs` (`MessageBoxW`), `AlertaDiagnosticoWindow.cs` e hooks em `Program.cs`/`App.axaml.cs` (nota: Avalonia 11.0.x não possui `Dispatcher.UIThread.UnhandledException`; exceções fatais de UI são capturadas em `Program.Main` e `AppDomain.CurrentDomain.UnhandledException`).
  - `ConferenciaFerramentas.cs` agora separa `ConferirPs1`/`ConferirPs2` e `ConferirEventosPs1`/`ConferirEventosPs2` e usa `LiteHome ?? AppContext.BaseDirectory`.
  - `LiteDiagnosticoWindow.cs` exibe `Últimos Erros & Avisos da Engine`, botões `Abrir Pasta de Logs` e `Copiar Relatório`, e o status real de `ps1cli`, `DuckStation`, `OpenBIOS`, `FluidR3_GM.sf2` e das 11 `.a`.

### 2.2. Funcionalidades Removidas / Escondidas na UI do PS1 Lite
- [x] `src/Ps1Engine.Studio/MainWindow.axaml.cs`: `EditorPersonagemTab` (C# puro, sem IA) desbloqueada e inicializada no PS1 Lite. `CriacaoAutonomaMenuItem` (Claude Code sem janela, exclusivo do workspace Alpha) permanece oculto na Lite.
- [x] `src/Ps1Engine.Studio/MainWindow.Captura.cs`: menu e `GravarWebcam()` desbloqueados — agora verificam se `tools/captura_webcam` existe de verdade e emitem `VEKTOR-CAP-001` caso ausente.

### 2.3. Faltas Físicas dentro de `VektorEngineLite\PS1` e `Distribuicao\PS1`
- [x] Todas as dependências físicas da árvore canônica 6.2 foram empacotadas e verificadas por `auditar_lite.py --plataforma ps1` (**0 violações**; `PS1`: 1.527 arquivos / 782,06 MiB · `Distribuicao\PS1`: 1.487 arquivos / 855,39 MiB):
  - `tools/toolchains/ps1/`, `tools/make/` (`make.exe`, `busybox.exe` e shims), `tools/python/` (Python 3.12.9 embeddable, 21,39 MB), `bin/ps1cli.exe` (single-file), `bin/elf2exe.exe`, `bin/cdrom_master.py`, `bin/bin_para_vcd.py`, `tools/psxavenc/bin/psxavenc.exe`, `tools/ffmpeg/bin/ffmpeg.exe` (Win64 apenas), `tools/openbios/openbios.bin`, `tools/soundfonts/FluidR3_GM.sf2`, `tools/texture_packs/`, `tools/modelos_padrao/`, `tools/biblioteca/`, `tools/sprites/`, `tools/captura_pc/`, `tools/captura_webcam/` (só `.py`), `tools/emuladores/duckstation/` (limpo, **0 BIOS Sony**), `docs/manuais/`.
  - Resíduo `Ps1Engine.Studio.runtimeconfig.json` removido da raiz de `Distribuicao/PS1`.

---

## 3. PS2 Lite — Bugs no Código, Valores Errados, Trava de Variantes e Faltas Reais

### 3.1. Bugs Críticos de Build e Seleção de Variantes
- [x] **[BUG CRÍTICO] Criar projeto 2D (`modelo2d`) quebra no PS2 Lite (`src/Ps1Engine.Core/Ps2/Ps2Projeto.cs`):**
  - Redirecionamento para o starter Lite verifica apenas `modelo == "modelo3d"` (`PastaModeloLite` → `templates/starter`).
  - Resolvido: a criação seleciona `templates/starter_2d` para `modelo2d` e `templates/starter` para o modelo 3D.
- [x] **[BUG CRÍTICO] Matriz incompleta de variantes (`tools/lite/ps2/Makefile` + `Ps2LiteVariantes.cs`):** incluídas e compiladas as variantes `vu1_t16_menu_dev`, `vu1_t16_menu_disco` e `vu1_t32_rede_dev`; `variantes.json` agora contém 12 bibliotecas com hashes recalculados. Continuam sem suporte as combinações não geradas, como rede + 16 bits/menu.
- [x] **[BUG / CÓDIGO MORTO] `libvektor_ps2_iop_mtap.a` (53 KB) está no pacote Lite mas nunca é usada:**
  - `VektorEngineLite/PS2/templates/starter/Makefile` agora aceita `MULTITAP=sim` e linka `libvektor_ps2_iop_mtap.a`, `-lpadx` e `-lmtap`.
  - `Ps2LiteVariantes.cs` agora explica claramente o motivo real da recusa: `PS2_MULTITAP` ainda é um `#ifdef` no runtime EE (`cartao.c`, `lutador.c`, `main.c`), então exige variante EE compilada com `-DPS2_MULTITAP` (ou virar flag de runtime).
- [ ] **[BUG ESTRUTURAL] 14 opções visíveis no Studio PS2 quebram o build no Lite (`Ps2LiteVariantes.cs:75-106`):**
  - Recusados em tempo de seleção porque estão presos como `#ifdef` de compilação nas `.a`:
    - `recorte: "vu1"`, `skinNaBorda: "vu1"`, `pacoteKb > 0`, `pacoteVu1Kb > 0`, `pacoteSalaKb > 0` / `vramSalaKb > 0`, `modelosMax > 64`, `personagensNaTela > 0`, `multitap: true`, `queda30: true`, `sobrepor: true`, `ucab: true`, `luz: "hl"`, `https: true`, `desenho: "ps2gl"`, `depurar: true`.
  - **Solução definitiva:** mover configurações que não alteram `.a`/ABI para struct em runtime gerada em `param_ia.c`, acabando com o travamento no Lite.
- [x] **[BUG] `VektorEngineLite/PS2/templates/starter/Makefile` ignora 15 flags enviadas por `Ps2Projeto.Compilar`:**
  - Resolvido: agora aceita e encaminha `MENU`, `MULTITAP`, `QUEDA30`, `RELATORIO`, `VIDEO`, `LARGA`, `FPS`, `DEMO_SEGUNDOS`, `FITA`, `RECORTE`, `SKINBORDA`, `PACOTE_KB`, `VU1KB`, `MODELOS` e `PACOTE_SALA_KB`, além de `PS2ENGINE_LITE_HOME`. *(Flags que dependem de `#ifdef` dentro da `.a` seguem listadas no item estrutural acima.)*
- [x] **[BUG] Localização do `PS2LINK.ELF` no PS2 Lite:** resolvido no C# e empacotado em `tools/ps2/ps2link/PS2LINK.ELF`.
- [x] **[BUG DE CAMINHO] `Ps2Ferramentas.cs`, `Ps2Oclusao.cs` e `ConferenciaFerramentas.cs`:**
  - Adicionados `FindLuaPc`, `FindValidadorLua` e `FindPs2Servidor` (priorizando `AppContext.BaseDirectory`, `LiteHome`, `%LOCALAPPDATA%\VektorEngineLite` e `RepoRoot`); `Ps2Oclusao.LuaPc` atualizado.
  - Mensagens de `Ps2Ferramentas.Status()` agora orientam para `tools\ps2\...` no modo Lite.
  - `ConferirPs2` e `ConferirEventosPs2` agora conferem `ps2dev`, DLLs MinGW 32b, `make`, `Play!`, `lua.exe` + `validar.lua`, `ps2servidor.exe`, `ffmpeg`, `FluidR3_GM.sf2`, `PS2LINK.ELF` e caminhos 8.3.
- [x] **[TEMPLATE INCOMPLETO] `VektorEngineLite/PS2/templates/starter/`:**
  - Pastas de assets criadas no `Ps2Projeto.Criar`.
  - Removidos os órfãos `VektorEngineLite/PS2/templates/Makefile` e `linkfile`, e removido `Ps1Engine.Studio.runtimeconfig.json` da raiz de `Distribuicao/PS2`.

### 3.2. Funcionalidades Removidas / Escondidas na UI do PS2 Lite
- [x] `src/Ps1Engine.Studio/Views/Ps2Window.axaml.cs`: `AbaEditorPersonagem` (100% C#) e `AbaCaptura` (importação `.psmov3d`/`.zip`) desbloqueadas no PS2 Lite (`GerarPersonagemCapturaBotao` permanece oculto por depender de IA local).
- [x] `src/Ps1Engine.Studio/Views/Ps2ModelagemPanel.axaml.cs`: botão de webcam não é mais ocultado à força na inicialização.
- `src/Ps1Engine.Studio/ViewModels/Ps2ProjetoViewModel.cs:1786,1807`: `GerarPersonagemCaptura` e `GerarPedidosVoz` seguem bloqueados por dependerem de módulos locais de IA.

### 3.3. Faltas Físicas dentro de `VektorEngineLite\PS2` e `Distribuicao\PS2`
- [x] Todas as dependências físicas da árvore canônica 6.3 foram empacotadas e verificadas por `auditar_lite.py --plataforma todas` (**0 violações**; `PS2`: 5.412 arquivos / 1.638,65 MiB · `Distribuicao\PS2`: 5.373 arquivos / 1.711,99 MiB):
  - `tools/ps2/ps2dev/` (toolchain EE/IOP/DVP + PS2SDK + `ps2client.exe` + DLLs MinGW 32b), `tools/ps2/play/` (`Play.exe`), `tools/ps2/ps2link/` (`PS2LINK.ELF`), `tools/ps2/ulaunchelf/`, `tools/ps2/lua_pc/lua.exe`, `tools/ps2_lua/validar.lua`, `tools/make/`, `bin/ps1cli.exe` (single-file), `bin/ps2servidor.exe` (single-file), `tools/ffmpeg/bin/` (`ffmpeg.exe` + `ffprobe.exe` Win64), `tools/soundfonts/FluidR3_GM.sf2`, `tools/texture_packs/`, `tools/modelos_padrao/`, `tools/sprites/`, `tools/ps2_opl_arte/`, `tools/ps2_musica/`, `tools/ps2_personagem/`, `tools/blender/` (só `.py`), `tools/captura_pc/`, `tools/captura_webcam/` (só `.py`), `tools/ps2_captura_android/apk/app-release.apk` (sem `.gradle`), `docs/manuais/`.
  - `tools/ps2/fontes/` (códigos-fonte brutos de terceiros) excluído do pacote e proibido no `auditar_lite.py`.
  - Validado em `Ps2LiteBuildTests` (**3/3 aprovados**: 12 variantes + boot real no `Play.exe` + disco/ISO + `starter_2d`).

---

## 4. Pendências Finais no Runtime C do PS2 (`engines/ps2/modelo3d/src/`)

Todos os ganchos visuais/loop da Seção 4 foram ligados, as 12 variantes do SDK PS2 Lite foram recompiladas com `-Wall -Wextra -Werror` e os **8 autotestes passaram no `Play.exe`**:
- [x] **Tentáculos Morpha 3D (`tentaculo_ps2.c` → `mundo.c`):** `EmitirSistemas3d` desenha os segmentos 3D no passe EE (funciona em VU1 e EE). Prova: `PS2ENGINE:TENTACULOTEST OK nos=13 mov=1 x=-0.08->2.72`.
- [x] **Física Interativa acoplada ao jogador (`fisica_mundo_ps2.c` → `main.c` + `mundo.c`):** `Fis2_Passo` conectado em `main.c` (acoplado a `&mundo.jog`) e caixas/plataformas desenhadas por `EmitirSistemas3d` usando `Fis2_CaixaInfo`/`Fis2_PlatInfo`. Corrigido bug em `Fis2_Teste` (altura do jogador ao testar plataforma após o 1º passo). Prova: `PS2ENGINE:FISICAMUNDO2TEST OK placa=1 plat_y=2.00 esc_y=1.30 o2=92.0`.
- [x] **Luz 3D automática do Ciclo Dia/Noite 24h (`ceu.c` → `main.c`):** `CeuVivo_CicloAtivo()` conectado em `main.c:4709` e recompilado nas 12 variantes. Prova: `PS2ENGINE:CEUCICLOTEST OK dia=1.00 noite=0.25 hora_pos=10.00`.
- [x] **Recorte UV real por célula no Flipbook de Partículas (`particulas.c`):** `Particulas_Projetar` agora calcula `(u0,v0)-(u1,v1)` reais por célula via `Particulas_QuadroAtual` quando `s_flip.ativo == 1`. Prova: `PS2ENGINE:PARTFLIPTEST OK cols=8 q=(1,4,7)`.
- [x] **Renderização na tela do Boot Estilizado (`abertura.c` → `main.c`):** `Abertura_BootEstilizado` conectado sob `#ifdef PS2_ENTREGA` em `TocarAbertura` quando `g_AberturaCount <= 0`. Corrigido bug em `Abertura_TesteBoot` (sobrescrita de `s1` na chamada `fr=160`). Prova: `PS2ENGINE:BOOTPS2TEST OK boot='VEKTOR ENGINE PS2' ativo=(1,1) fim=0 b=1.00 s=1.00`.
- [x] **Relógio 24h e Barra de O2 no HUD (`hudvida.c`):** `HudPs2_DesenharMinimapa` renderiza o relógio `HH:MM` (`CeuVivo_Hora`) e a barra de O2 (`Fis2_Oxigenio` / `Fis2_NaAgua`) conforme `HudPs2Layout`. Prova: `PS2ENGINE:MINIMAP2TEST OK mm=(510,22,96) estilo=3`.
- [x] **Validação dos 8 autotestes no `Play.exe`:** `PARTFLIPTEST`, `MINIMAP2TEST`, `ARSENALRPGTEST`, `FISICAMUNDO2TEST`, `TENTACULOTEST`, `BOOTPS2TEST`, `ENIGMA7TEST` e `CEUCICLOTEST` — **8/8 OK**.

---

## 5. Instalador / Extrator Executável (`.exe`) e Empacotamento Final

- [x] `tools/lite/empacotar_lite.ps1` atualizado para montar as árvores canônicas **6.2 (PS1)** e **6.3 (PS2)** completas com `-Plataforma Todas|PS1|PS2` e `-GerarZips`.
- [x] Gerados os pacotes finais em `VektorEngineLite/Distribuicao/releases/` com `SHA256SUMS.txt` e `lite-versao.json`:
  - `VektorEngineLite-PS1-v1.0.0-win-x64.zip` (**430,93 MiB**, `sha256=4cb917d80c75f5a8...`)
  - `VektorEngineLite-PS2-v1.0.0-win-x64.zip` (**823,40 MiB**, `sha256=d95df122d33042c9...`)
- [x] `tools/lite/auditar_lite.py --plataforma todas` atualizado para validar as duas árvores completas, barrar resíduos (`templates/Makefile`, `templates/linkfile`, `tools/ps2/fontes`, `Ps1Engine.Studio.runtimeconfig.json`, BIOS Sony) e aprovar amostras upstream dentro de `tools/ps2/ps2dev/`.
- [ ] **Opcional futuro:** empacotar um extrator/instalador `.exe` (Inno Setup / 7-Zip SFX não instalados nesta máquina).

---

## 6. Inventário Exaustivo de Dependências (Sem Exceção) e Árvore Canônica na Raiz (PS1 e PS2 Lite)

### 6.1. Princípio de Arquitetura Autocontida (Zero Erro de Caminho ao Extrair)

Ao extrair o pacote (ZIP ou `.exe` auto-extraível) de **PS1 Lite** ou **PS2 Lite** em qualquer diretório Windows x64 (recomendado caminho sem espaços, ex.: `C:\VektorEngineLite\PS1\` e `C:\VektorEngineLite\PS2\`), **todas as dependências obrigatórias e recomendadas** devem estar dentro da própria raiz onde reside o executável (`<LiteRoot>`).

Ambos os executáveis (`PS1VektorStudioLite.exe` e `PS2VektorStudioLite.exe`) já expõem `AppContext.BaseDirectory` e as variáveis de ambiente `PS1ENGINE_LITE_HOME` / `PS2ENGINE_LITE_HOME`. Para acabar com erros de `"ferramenta não encontrada"` fora do repositório Alpha, **todo resolvedor de caminho em C# e nos Makefiles** deve seguir estritamente esta ordem de prioridade:

1. **Override explícito de ambiente** (ex.: `PS1_GCC_BIN`, `PS2DEV`, `VEKTOR_PS2_PLAY`, `PS1ENGINE_PCSX2`);
2. **`<AppContext.BaseDirectory>\...`** (a própria raiz onde o usuário extraiu o Lite);
3. **`<LiteHome>\...`** (`PS1ENGINE_LITE_HOME` ou `PS2ENGINE_LITE_HOME`);
4. **`%LOCALAPPDATA%\VektorEngineLite\...`** (módulos opcionais de IA baixados posteriormente + pasta gravável de logs);
5. **`<RepoRoot>\...`** (quando rodando em modo desenvolvedor dentro do repositório Alpha);
6. **`PATH` e pastas padrão do Windows** (ex.: `C:\w64devkit\bin`, `C:\Program Files\PCSX2\`, `C:\Program Files\Blender Foundation\`).

---

### 6.2. Árvore Canônica Completa na Raiz — PS1 Lite (`<LiteRoot_PS1>\`)

```text
VektorEngineLite\PS1\
├── PS1VektorStudioLite.exe              # Studio single-file self-contained (.NET 8 win-x64, sem .runtimeconfig.json solto)
├── lite-manifesto.json                  # Inventário + hashes SHA-256 de integridade do pacote Lite
├── Assets\                              # Ícones (app.ico), temas e recursos visuais da UI
├── bin\
│   ├── elf2exe.exe                      # Conversor MAIN.ELF -> MAIN.EXE (PS-X EXE)
│   ├── cdrom_master.py                  # Masterizador ISO/CUE Mode 2 Form 1/2
│   ├── bin_para_vcd.py                  # Utilitário CLI de conversão .BIN/.CUE -> POPStarter .VCD
│   └── ps1cli.exe                       # CLI self-contained (12 ferramentas do Studio + gerador de manuais)
├── include\
│   ├── engine\                          # Headers públicos da engine 3D (sistema, render, audio, enigma, etc.)
│   ├── engine_2d\                       # Headers públicos do motor 2D PS1
│   └── sdk\                             # Headers SDK/libc mínima PS1
├── lib\
│   ├── libvektor_ps1.a                  # Build dev padrão
│   ├── libvektor_ps1_final.a            # Build FINAL=1
│   ├── libvektor_ps1_2d.a               # Motor 2D
│   ├── libvektor_ps1_diario.a           # Build DIARIO=1 (gravação no Memory Card)
│   ├── libvektor_ps1_vivo.a             # Build hot-reload (-DPS1_HOTRELOAD)
│   ├── libvektor_ps1_gravar.a           # Build gravação de fita (-DPS1_RECORD)
│   └── libvektor_ps1_repetir.a          # Build replay de fita (-DPS1_REPLAY)
├── templates\
│   ├── Makefile                         # Sincronizado com projects/MeuJogoPS1/Makefile (com *_data.c e LITE_HOME dinâmico)
│   ├── ps1_custom.ld                    # Linker script MIPS R3000A (limite 2 MB RAM)
│   ├── starter\                         # Projeto 3D completo (include/versao.h atualizado + src/ + assets/)
│   └── starter_2d\                      # Projeto 2D completo (Makefile corrigido + src/ + assets/)
├── docs\
│   └── manuais\
│       ├── Manual_Hardware_PS1.pdf
│       └── Manual_Uso_Engine_PS1.pdf
├── tools\
│   ├── toolchains\ps1\                  # Toolchain GCC MIPS R3000A completo (mipsel-none-elf-gcc + binutils)
│   ├── make\                            # make.exe + busybox.exe + sh/cp/rm/mkdir/printf/cat/sed/tr/test.exe
│   ├── python\                          # Python 3.x Windows Embeddable x64 (para cdrom_master.py e scripts)
│   ├── psxavenc\bin\psxavenc.exe        # Codificador XA/STR de áudio e FMV PS1
│   ├── ffmpeg\bin\ffmpeg.exe            # FFmpeg Win64 LGPL (apenas Win64; excluir linux64/ e ffplay.exe)
│   ├── openbios\openbios.bin            # BIOS limpa open-source PS1
│   ├── emuladores\duckstation\          # Emulador DuckStation portátil Win64 (configurado com openbios.bin padrão)
│   ├── soundfonts\FluidR3_GM.sf2        # SoundFont padrão para prévia e conversão MIDI
│   ├── fonts\                           # 12 famílias de fontes bitmap/TTF do Studio
│   ├── texture_packs\                   # 498 texturas padrão
│   ├── modelos_padrao\                  # Modelos 3D base do Studio
│   ├── biblioteca\                      # Catálogo de samplers (3 arquivos)
│   ├── sprites\                         # Sprites base
│   ├── captura_pc\                      # Scripts de captura PC (62 arquivos)
│   ├── captura_webcam\                  # Apenas scripts .py (SEM a .venv de 348 MB)
│   └── ia_workers\                      # Scripts Python dos workers opcionais + amd\ + workers-manifesto.json (sem pesos GB)
└── logs\                                # Criada se gravável; fallback automático em %LOCALAPPDATA%\VektorEngineLite\logs\
```

#### Tabela Exaustiva de Dependências — PS1 Lite

| Item / Pasta no PS1 Lite | Origem no Repo / Host | Obrigatório? | Tam. Aprox. | Para que serve e nota de empacotamento |
| :--- | :--- | :---: | :---: | :--- |
| `PS1VektorStudioLite.exe` + `Assets\` | `dotnet publish Ps1VektorStudioLite.csproj -r win-x64 --self-contained` | **Sim** | ~95 MB | Executável principal do Studio PS1 (remover `.runtimeconfig.json` solto na raiz) |
| `lite-manifesto.json` | Gerado por `empacotar_lite.ps1` | **Sim** | < 1 MB | Hashes SHA-256 de verificação de integridade |
| `bin\elf2exe.exe` | `tools/elf2exe.exe` | **Sim** | < 1 MB | Converte `MAIN.ELF` em `MAIN.EXE` bootável |
| `bin\cdrom_master.py` | `tools/cdrom_master.py` | **Sim** | < 1 MB | Gera imagem `.bin`/`.cue` CD-ROM do PS1 |
| `bin\bin_para_vcd.py` | `tools/bin_para_vcd.py` | Rec. | < 1 MB | Conversão CLI para `.VCD` POPStarter (complementa `PopstarterVcd.cs`) |
| `bin\ps1cli.exe` | Publish self-contained de `src/Ps1Engine.Cli` | **Sim** | ~30 MB | Alimenta os 12 botões de `Ps1FerramentasCli` + manuais |
| `include\` + `lib\*.a` + `templates\` | Compilação via `tools/lite/ps1/Makefile` + `engines/ps1` | **Sim** | ~5 MB | SDK compilado para todas as variantes (dev, final, 2D, diário, vivo, gravar, repetir) |
| `tools\toolchains\ps1\` | `tools/toolchains/ps1/` (`228` arquivos) | **Sim** | 170,45 MB | GCC `mipsel-none-elf-gcc`, assembler, linker, `objcopy`, `ar` |
| `tools\make\` | `C:\w64devkit\bin\` (`make.exe`, `busybox.exe`, `sh/cp/rm/mkdir/printf/cat/sed/tr/test.exe`) | **Sim** | ~1,1 MB | Execução de Makefiles sem exigir MSYS2/WSL instalado |
| `tools\python\` | Python 3.x Windows Embeddable x64 | **Sim** | ~15 MB | Roda `cdrom_master.py` offline (**NÃO** copiar `C:\Python314` de 1.054 MB) |
| `tools\psxavenc\bin\psxavenc.exe` | `tools/psxavenc/` (`1` arquivo) | **Sim** | 8,90 MB | Codificação de áudio `.xa` e vídeo FMV `.str` |
| `tools\ffmpeg\bin\ffmpeg.exe` | `tools/ffmpeg/ffmpeg-n8.1-latest-win64-lgpl-8.1/bin/` | **Sim** | 125,77 MB | Conversão de áudio/vídeo/Vitrine (**excluir** `linux64/` de 337 MB e `ffplay.exe`) |
| `tools\openbios\openbios.bin` | `tools/openbios/` (`3` arquivos) | **Sim** | 0,50 MB | BIOS livre para emulação limpa sem ROM Sony |
| `tools\emuladores\duckstation\` | Release portátil Win64 do DuckStation (**ausente hoje no repo**) | **Sim** | ~35 MB | Emulador PS1 para botão ▶ Jogar (baixar/incluir no pacote ou emitir `VEKTOR-EMU-002`) |
| `tools\soundfonts\FluidR3_GM.sf2` | `tools/soundfonts/` (`3` arquivos) | **Sim** | 141,53 MB | Prévia e renderização MIDI |
| `tools\fonts\` + `texture_packs\` + `modelos_padrao\` + `biblioteca\` + `sprites\` | Pastas equivalentes em `tools/` | **Sim** | ~2,1 MB | Recursos visuais e modelos padrão do editor 3D/2D |
| `tools\captura_pc\` + `tools\captura_webcam\` | `tools/captura_pc/` + apenas `.py` de `tools/captura_webcam/` | Opc. | ~1,1 MB | Captura de movimento (**excluir** `.venv/` de 348 MB; baixar sob demanda se ativado) |
| `tools\ia_workers\` | `tools/ia_workers/` (scripts `.py` + `amd\` + manifesto) | Opc. | < 1 MB | Base leve para o Gerenciador de IAs baixar pesos só quando o usuário quiser |
| `docs\manuais\` | `Manual_Hardware_PS1.pdf` + `Manual_Uso_Engine_PS1.pdf` | Rec. | ~10 MB | Manuais HD acessíveis offline pelo menu Ajuda |

---

### 6.3. Árvore Canônica Completa na Raiz — PS2 Lite (`<LiteRoot_PS2>\`)

```text
VektorEngineLite\PS2\
├── PS2VektorStudioLite.exe              # Studio single-file self-contained (.NET 8 win-x64, sem .runtimeconfig.json solto)
├── lite-manifesto.json                  # Inventário + hashes SHA-256 do pacote PS2 Lite
├── Assets\                              # Ícones e recursos visuais da UI
├── bin\
│   ├── ps1cli.exe                       # CLI self-contained (comandos PS2 + manuais)
│   └── ps2servidor.exe                  # Servidor UDP autoritativo self-contained (src/Ps2Servidor)
├── include\
│   ├── *.h                              # Headers públicos do runtime 3D, RenderWare e Sistemas Universais PS2
│   └── engine_2d\*.h                    # Headers públicos do motor 2D PS2
├── lib\
│   ├── variantes.json                   # Tabela + hashes de todas as variantes EE/IOP/VU1/2D
│   ├── ee\
│   │   ├── libvektor_ps2_*.a            # Variantes EE (32/16 bits, menu/direto, rede/offline, dev/disco — matriz completa!)
│   │   └── libvektor_ps2_2d.a           # Runtime 2D PS2
│   ├── iop\
│   │   ├── libvektor_ps2_iop.a          # Drivers IOP padrão
│   │   └── libvektor_ps2_iop_mtap.a     # Drivers IOP com Multitap (4 jogadores)
│   └── vu1\
│       └── vu1_mc.o                     # Microprograma VU1 pré-montado
├── templates\
│   ├── starter\                         # Projeto 3D PS2 (Makefile corrigido, linkfile, param_ia.c, scripts/jogo.lua, assets/*/)
│   └── starter_2d\                      # Projeto 2D PS2 (Makefile corrigido + src/ + assets/)
├── docs\
│   └── manuais\
│       ├── Manual_Hardware_PS2.pdf
│       └── Manual_Uso_Engine_PS2.pdf
├── tools\
│   ├── ps2\
│   │   ├── ps2dev\ps2dev\               # Toolchain completa: ee\bin\, iop\bin\, dvp\bin\, ps2sdk\, gsKit\, bin\ps2client.exe + DLLs MinGW 32b
│   │   ├── play\                        # Play.exe + DLLs Qt/SDL/OpenAL (BIOS aberta embutida)
│   │   ├── lua_pc\                      # lua.exe (404 KB) + lua64.exe (405 KB) para validar scripts Lua no PC
│   │   ├── ps2link\                     # PS2LINK.ELF + IPCONFIG.DAT (rodar direto no console real via rede)
│   │   ├── ulaunchelf\                  # BOOT.ELF / wLaunchELF para pendrive/console real
│   │   ├── fontes\                      # Fontes PS2 pré-empacotadas
│   │   └── pcsx2\                       # Opcional/vazio (NUNCA incluir BIOS Sony; detecta também C:\Program Files\PCSX2\)
│   ├── ps2_lua\                         # validar.lua + salas.lua (validador estático antes do build)
│   ├── make\                            # make.exe + busybox.exe + sh/cp/rm/mkdir/printf/cat/sed/tr/test.exe
│   ├── ffmpeg\bin\                      # ffmpeg.exe + ffprobe.exe Win64 LGPL (sem linux64/ e sem ffplay.exe)
│   ├── soundfonts\FluidR3_GM.sf2        # SoundFont padrão
│   ├── fonts\                           # 12 famílias de fontes
│   ├── texture_packs\                   # 498 texturas padrão
│   ├── modelos_padrao\                  # Modelos 3D base
│   ├── sprites\                         # Sprites base
│   ├── ps2_opl_arte\                    # Arte padrão para OPL
│   ├── ps2_musica\                      # Música base do template PS2
│   ├── ps2_personagem\                  # Presets de personagem PS2
│   ├── captura_pc\                      # Scripts de captura PC
│   ├── captura_webcam\                  # Scripts .py (SEM .venv de 348 MB)
│   ├── blender\                         # corpo_base.py, humano_continuo.py, humano_mpfb.py (Blender exe é opcional no sistema)
│   ├── ps2_captura_android\apk\         # app-release.apk (PS2Scan3D pronto; EXCLUIR .gradle de 949 MB e tools/android/gradle-8.10.2)
│   └── ia_workers\                      # Scripts Python dos workers opcionais + amd\ + workers-manifesto.json (sem pesos GB)
└── logs\                                # Criada se gravável; fallback automático em %LOCALAPPDATA%\VektorEngineLite\logs\
```

#### Tabela Exaustiva de Dependências — PS2 Lite

| Item / Pasta no PS2 Lite | Origem no Repo / Host | Obrigatório? | Tam. Aprox. | Para que serve e nota de empacotamento |
| :--- | :--- | :---: | :---: | :--- |
| `PS2VektorStudioLite.exe` + `Assets\` | `dotnet publish Ps2VektorStudioLite.csproj -r win-x64 --self-contained` | **Sim** | ~95 MB | Executável principal do Studio PS2 (remover `.runtimeconfig.json` solto na raiz) |
| `lite-manifesto.json` | Gerado por `empacotar_lite.ps1` | **Sim** | < 1 MB | Hashes SHA-256 de integridade |
| `bin\ps1cli.exe` | Publish self-contained de `src/Ps1Engine.Cli` | **Sim** | ~30 MB | Ferramentas CLI e manuais |
| `bin\ps2servidor.exe` | Publish self-contained de `src/Ps2Servidor` | **Sim** | ~18 MB | Servidor UDP para testes online/rede do PS2 |
| `include\` + `lib\` + `templates\` | Compilação via `tools/lite/ps2/Makefile` + `engines/ps2` | **Sim** | ~12 MB | SDK EE/IOP/VU1/2D + `variantes.json` completo (incluindo 16b+menu, rede+dev, mtap) |
| `tools\ps2\ps2dev\ps2dev\` | `tools/ps2/ps2dev/ps2dev/` (`4.411` arquivos) | **Sim** | 835,03 MB | Compiladores EE (`mips64r5900el`), IOP (`mipsel`), DVP (`dvp-as`), `ps2sdk`, `gsKit`, `ps2client.exe` e DLLs MinGW 32 bits (`libgcc_s_dw2-1.dll` etc.) |
| `tools\make\` | `C:\w64devkit\bin\` (`make.exe`, `busybox.exe`, shims) | **Sim** | ~1,1 MB | Compilação sem depender de MSYS2/WSL no PC do usuário |
| `tools\ps2\play\` | `tools/ps2/play/` (`75` arquivos) | **Sim** | 24,76 MB | Emulador `Play.exe` portátil com BIOS aberta embutida |
| `tools\ps2\lua_pc\` + `tools\ps2_lua\` | `tools/ps2/lua_pc/` (`lua.exe`, `lua64.exe`) + `tools/ps2_lua/` | **Sim** | 0,84 MB | Validação sintática/semântica de `scripts/*.lua` antes de compilar |
| `tools\ps2\ps2link\` | `tools/ps2/ps2link/` (`4` arquivos) | **Sim** | 0,13 MB | `PS2LINK.ELF` para enviar e depurar ELF em PS2 real |
| `tools\ps2\ulaunchelf\` | `tools/ps2/ulaunchelf/` (`5` arquivos) | Rec. | 0,65 MB | `BOOT.ELF` / utilitário de boot para pendrive no PS2 real |
| `tools\ffmpeg\bin\` | `ffmpeg.exe` (125,77 MB) + `ffprobe.exe` (125,58 MB) Win64 | **Sim** | 251,35 MB | Vídeos `.m2v`/`.ogv`, áudio, Vitrine (**excluir** `linux64/` de 337 MB e `ffplay.exe`) |
| `tools\soundfonts\FluidR3_GM.sf2` | `tools/soundfonts/` (`3` arquivos) | **Sim** | 141,53 MB | Prévia e conversão MIDI/áudio |
| `tools\fonts\` + `ps2\fontes\` + `texture_packs\` + `modelos_padrao\` + `sprites\` + `ps2_opl_arte\` + `ps2_musica\` + `ps2_personagem\` | Pastas equivalentes em `tools/` | **Sim** | ~2,5 MB | Texturas, fontes, arte OPL, músicas e modelos base PS2 |
| `tools\captura_pc\` + `tools\captura_webcam\` + `tools\blender\` + `tools\ps2_captura_android\apk\` | Scripts `.py` + `app-release.apk` pré-compilado | Opc. | ~15 MB | Captura de animação/Android (**excluir** `.gradle` 949 MB, `gradle-8.10.2` e `.venv` 348 MB) |
| `tools\ia_workers\` | `tools/ia_workers/` + `amd\` + `workers-manifesto.json` | Opc. | < 1 MB | Base para download sob demanda de IAs pelo Gerenciador |
| `tools\ps2\pcsx2\` (ou externo) | Não empacotar ROMs/BIOS | Opc. | 0 MB | Segundo emulador opcional; se usado, usuário fornece própria BIOS de 4 MB |
| `docs\manuais\` | `Manual_Hardware_PS2.pdf` + `Manual_Uso_Engine_PS2.pdf` | Rec. | ~12 MB | Manuais HD offline |

> **Observação de Otimização (Opcional para Tamanho do Instalador):** se `ps2servidor.exe`, `ps1cli.exe` e o Studio forem publicados como binários **framework-dependent compartilhando o mesmo runtime .NET 8 em subpasta**, ou mantidos **self-contained**, **garantir** que o `.exe` escolhido rode em Windows 10/11 limpo **sem exigir instalação prévia de .NET SDK/Runtime**.

---

### 6.4. Dependências de Sistema Operacional (Windows 10/11 x64 — Checadas no Preflight)

1. **Visual C++ Redistributable 2015–2022 x64** (`vcruntime140.dll`, `vcruntime140_1.dll`, `msvcp140.dll`) — necessário para `Play.exe`, `DuckStation` e componentes nativos do Skia/Avalonia. O instalador/extrator `.exe` deve verificar e incluir opção silenciosa de instalação ou emitir `VEKTOR-BOOT-003`.
2. **Driver Gráfico com OpenGL 3.3+ / Vulkan / Direct3D 11** — necessário para Avalonia/Skia e emuladores; em falha de GPU no Avalonia, cair para software rendering e emitir `VEKTOR-BOOT-002`.
3. **Microsoft Edge WebView2 Runtime** — necessário apenas para `NavegadorWindow` / prévia HTML integrada; se ausente no Windows 10, emitir `VEKTOR-UI-002` sem derrubar o Studio.
4. **Caminho sem espaços ou suporte NTFS a nomes curtos 8.3** — exigido pelo `GNU make` no Windows (`Ps2Ferramentas.SemEspacos`). O extrator deve sugerir `C:\VektorEngineLite\PS1` / `C:\VektorEngineLite\PS2` e o boot deve emitir `VEKTOR-BOOT-004` se detectar espaço sem 8.3.
5. **Permissão de escrita separada da pasta do executável** — nunca exigir escrita na pasta de instalação (para suportar `Program Files`); gravar logs em `%LOCALAPPDATA%\VektorEngineLite\logs\` e novos projetos em `%USERPROFILE%\Documents\VektorEngineLite\`.

---

### 6.5. Mapeamento Exato Código C# → Diretório Raiz no Lite (Resolvers a Atualizar)

| Arquivo / Classe C# | O que resolve | Ordem de busca obrigatória no Lite |
| :--- | :--- | :--- |
| `src/Ps1Engine.Core/Build/ToolchainManager.cs` | `mipsel-none-elf-gcc`, `make.exe`, `python.exe`, `elf2exe.exe`, `cdrom_master.py` | `Env` → `<BaseDir>\tools\...` / `<BaseDir>\bin\...` → `LiteHomePs1` → `RepoRoot` → `PATH` / `C:\w64devkit\bin` |
| `src/Ps1Engine.Core/Ps2/Ps2Ferramentas.cs` | `Ps2Dev`, `Play`, `Make()`, `LiteHome`, `PastaModeloLite`, `PastaModelo2dLite`, `LuaPc`, `Ps2Lua` | `Env` → `<BaseDir>\tools\...` → `LiteHome` → `%LOCALAPPDATA%\VektorEngineLite\tools\...` → `RepoRoot` → `PATH` |
| `src/Ps1Engine.Core/Build/Ps1FerramentasCli.cs` | `ps1cli.exe` | `<BaseDir>\bin\ps1cli.exe` → `LiteHome` → `RepoRoot\tools\bin\ps1cli.exe` |
| `src/Ps1Engine.Core/Ps2/Ps2Console.cs` | `PS2LINK.ELF`, `ps2client.exe`, `ulaunchelf` | `<BaseDir>\tools\ps2\...` → `LiteHome` → `%LOCALAPPDATA%` → `RepoRoot` |
| `src/Ps1Engine.Core/Video/Ffmpeg.cs` | `ffmpeg.exe`, `ffprobe.exe` | `<BaseDir>\tools\ffmpeg\bin\` → `LiteHome` → `RepoRoot\tools\ffmpeg\...` → `PATH` |
| `src/Ps1Engine.Core/Video/Editing/VideoEncoder.cs` | `psxavenc.exe` | `<BaseDir>\tools\psxavenc\bin\` → `<BaseDir>\tools\psxavenc\` → `LiteHome` → `RepoRoot` |
| `Ps2RedeServidor.cs` / `Ps2RedeViewModel.cs` | `ps2servidor.exe` | `<BaseDir>\bin\ps2servidor.exe` → `LiteHome` → `src\Ps2Servidor\bin\...` |
| `SoundFont` / `Compositor` / `OpenBios` / `DuckStation` | `FluidR3_GM.sf2`, `openbios.bin`, DuckStation | `<BaseDir>\tools\...` → `LiteHome` → `RepoRoot\tools\...` → pastas padrão SO |
| `TexturePacks` / `ModelosPadrao` / `Fontes` / `Sprites` / `Captura` | Assets base + scripts `captura_*` + `app-release.apk` + `blender` | `<BaseDir>\tools\...` → `LiteHome` → `RepoRoot\tools\...` |
| `src/Ps1Engine.Core/Producao/IaFerramentas.cs` | `tools\ia_workers\` + modelos baixados | `<BaseDir>\tools\ia_workers` (workers) + `%LOCALAPPDATA%\VektorEngineLite\ia` (pesos) |
| `src/Ps1Engine.Core/Build/ConferenciaFerramentas.cs` | Preflight ao abrir o Studio | **Separar** `ConferirPs1(raiz)` e `ConferirPs2(raiz)`: nunca cobrar ferramenta de PS2 dentro do PS1 Lite nem de PS1 dentro do PS2 Lite |
| `ProjectTemplate.cs` e `Ps2Projeto.cs` | `templates\starter` e `templates\starter_2d` | Usar `LiteHome` para **3D e 2D** sem excluir `Jogo2d`/`modelo2d` |

---

## 7. Sistema de Diagnóstico, Crash Reporter e Catálogo Completo de Mensagens de Erro por Setor da Engine

> **Escopo:** Este sistema **não** trata de erros de lógica/gameplay do jogo produzido — ele existe exclusivamente para monitorar a **saúde operacional da própria Engine/Studio** (falha ao abrir, crash inesperado, dependência ausente, caminho inválido, erro de compilação/link, emulador, áudio, vídeo, IA, captura, rede, console e UI), emitindo mensagens claras com código técnico e caminho exato para diagnóstico rápido.

### 7.1. Arquitetura Obrigatória de Captura, Log Persistente e Alerta Visual (Zero Falhas Silenciosas)

1. **Núcleo Central (`src/Ps1Engine.Core/Common/DiagnosticoEngine.cs` + `CatalogoErrosEngine.cs`):**
   - `enum SeveridadeDiagnostico { Aviso, Erro, Critico }`
   - `sealed record EventoDiagnosticoEngine(string Codigo, string Setor, SeveridadeDiagnostico Severidade, string Titulo, string OQueFalhou, string? CaminhoOuAlvo, string CausaProvavel, string ComoResolver, string? DetalheTecnico, DateTimeOffset TimestampUtc)`
   - **Gravação automática e segura:** todo evento é gravado em `%LOCALAPPDATA%\VektorEngineLite\logs\engine_diagnostico.log` (com rotação automática acima de 5 MB) — **nunca** apenas em `Directory.GetCurrentDirectory()`, para não falhar em pastas protegidas.
   - **Dump de Crash dedicado:** qualquer erro `Critico` ou exceção não tratada gera também `%LOCALAPPDATA%\VektorEngineLite\logs\crash_YYYYMMDD_HHmmss.txt` com: versão da engine, modo (`PS1 Lite`, `PS2 Lite`, `Alpha`), `AppContext.BaseDirectory`, SO/arquitetura, variáveis `PS1ENGINE_LITE_HOME` / `PS2ENGINE_LITE_HOME` / `PS2DEV`, stack trace completo (`Exception` + `InnerException`) e últimos 20 eventos registrados.
2. **Duas Camadas de Alerta Visual (Garante Aviso Mesmo se a Janela Não Abrir):**
   - **Camada 1 — Fallback Nativo Win32 (`src/Ps1Engine.Studio/Infra/AlertaNativoWindows.cs` via `P/Invoke user32.dll!MessageBoxW`):** acionado se o Studio falhar em `Program.Main` antes do Avalonia iniciar, se a GPU/Skia recusar abrir a janela principal, ou em `AppDomain.CurrentDomain.UnhandledException` fatal. Garante que o executável **nunca** feche mudo sem explicar o porquê nem mostrar onde está o `crash_*.txt`.
   - **Camada 2 — Janela Técnica do Studio (`src/Ps1Engine.Studio/Views/AlertaDiagnosticoWindow.cs`):** modal/alerta padronizado com barra de cor por severidade (`CRÍTICO` vermelho, `ERRO` laranja, `AVISO` amarelo), contendo:
     - **`[CÓDIGO] Setor · Severidade`**
     - **O que falhou** (mensagem humana clara)
     - **Arquivo / Pasta verificado** (caminho real tentado)
     - **Causa provável** e **Como corrigir**
     - Expander recolhível **Detalhes Técnicos / Stack Trace**
     - Botões: **`📋 Copiar Relatório Completo`**, **`📂 Abrir Pasta de Logs`**, **`🛡 Abrir Diagnóstico Lite`** e **`Fechar`**.
3. **Ganchos Obrigatórios em `Program.cs` e `App.axaml.cs`:**
   - `AppDomain.CurrentDomain.UnhandledException` → emite `VEKTOR-CRASH-001` (`crash_*.txt` + `MessageBoxW`).
   - `TaskScheduler.UnobservedTaskException` → emite `VEKTOR-CRASH-002` (grava log + notifica UI + `e.SetObserved()`).
   - `Dispatcher.UIThread.UnhandledException` → emite `VEKTOR-CRASH-003` (`crash_*.txt` + abre `AlertaDiagnosticoWindow` ou `MessageBoxW` sem deixar fechar mudo).
   - `try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); } catch (Exception ex)` → emite `VEKTOR-BOOT-001` / `VEKTOR-BOOT-002` + `MessageBoxW`.
   - **Preflight de Boot (`App.axaml.cs`):** usa `LiteHome ?? AppContext.BaseDirectory ?? WorkspaceRoot`, chama `ConferirPs1` (PS1 Lite) ou `ConferirPs2` (PS2 Lite), valida `lite-manifesto.json`, testa caminho 8.3 e gravação de logs. Se houver erros `Critico`/`Erro`, exibe painel resumido ou barra fixa clicável persistente (nunca só um toast temporário nem `catch` silencioso engolindo `IOException`).
   - **Proibição de `catch { }` mudo** nos fluxos críticos: toda exceção capturada nos setores abaixo deve chamar `DiagnosticoEngine.Emitir(...)`.

---

### 7.2. Catálogo Completo de Mensagens de Erro e Aviso por Setor (14 Setores)

#### Setor 01 — Inicialização & Boot (`VEKTOR-BOOT-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-BOOT-001` | CRÍTICO | Exceção fatal antes ou durante `StartWithClassicDesktopLifetime` (`Program.cs`) | `"O Studio falhou ao iniciar antes de abrir a janela principal. Relatório salvo em <caminho_crash>."` | Exibir via `MessageBoxW` e orientar envio/leitura do `crash_*.txt` |
| `VEKTOR-BOOT-002` | CRÍTICO | Falha no backend gráfico Avalonia/Skia/OpenGL/DirectX ao criar janela | `"Falha ao inicializar aceleração gráfica da interface (GPU/Driver). Tentando modo software ou encerrando."` | Tentar fallback software ou orientar atualização de driver GPU |
| `VEKTOR-BOOT-003` | CRÍTICO | `DllNotFoundException` / `BadImageFormatException` nativa Windows (`vcruntime140.dll`, Skia) | `"Falta uma biblioteca nativa do sistema (Visual C++ Redistributable x64 ou DLL da interface)."` | Instalar VC++ Redistributable 2015–2022 x64 / reextrair pacote |
| `VEKTOR-BOOT-004` | ERRO | Pasta de instalação ou projeto tem espaços e o volume NTFS não possui nomes curtos 8.3 | `"O caminho '<pasta>' contém espaços e o Windows não retornou nome curto 8.3; o GNU make não compilará jogos aqui."` | Mover extração/projeto para caminho sem espaços (ex.: `C:\VektorEngineLite\`) |
| `VEKTOR-BOOT-005` | ERRO | `lite-manifesto.json` ausente, JSON inválido ou arquivos com hash SHA-256 divergente | `"A verificação de integridade do pacote Lite falhou: X arquivo(s) ausente(s) e Y corrompido(s)."` | Abrir `LiteDiagnosticoWindow` listando os arquivos afetados (checar antivírus/extração) |
| `VEKTOR-BOOT-006` | AVISO | Pasta do `.exe` sem permissão de escrita (`Program Files`) | `"A pasta do aplicativo é somente leitura. Logs e configurações serão salvos em %LOCALAPPDATA%\\VektorEngineLite."` | Redirecionamento automático sem impedir o uso |
| `VEKTOR-BOOT-007` | AVISO | Versão de `include/`/`lib/` diverge da versão do executável Studio | `"Os binários/headers do SDK estão em versão diferente do Studio. Recomenda-se atualizar/reextrair o pacote completo."` | Abrir detalhe com versões esperadas vs. encontradas |

#### Setor 02 — Crashes, Exceções Não Tratadas & Persistência (`VEKTOR-CRASH-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-CRASH-001` | CRÍTICO | `AppDomain.CurrentDomain.UnhandledException` | `"Erro fatal inesperado na engine. Um relatório técnico foi salvo em <crash_arquivo>."` | Gravar `crash_*.txt` completo e exibir `MessageBoxW` |
| `VEKTOR-CRASH-002` | ERRO | `TaskScheduler.UnobservedTaskException` | `"Uma operação em segundo plano falhou com erro não tratado [<Setor/Método>]."` | Registrar stack trace no log e exibir `AlertaDiagnosticoWindow` |
| `VEKTOR-CRASH-003` | CRÍTICO | `Dispatcher.UIThread.UnhandledException` | `"Erro crítico na interface do Studio. Você pode copiar o relatório técnico antes de reiniciar."` | Gravar `crash_*.txt` e tentar abrir `AlertaDiagnosticoWindow` (fallback `MessageBoxW`) |
| `VEKTOR-CRASH-004` | ERRO | `JsonException` ao carregar/salvar projeto, cena ou configuração | `"Arquivo de configuração/projeto corrompido ou truncado: <caminho_arquivo> (linha X)."` | Preservar arquivo `.bak` e informar exatamente qual JSON quebrou |
| `VEKTOR-CRASH-005` | ERRO | `IOException` / `UnauthorizedAccessException` em leitura ou escrita de arquivos | `"Sem permissão de acesso, disco cheio ou arquivo bloqueado por outro programa: <caminho>."` | Informar caminho e processo provável (emulador/antivírus) |

#### Setor 03 — Dependências & Integridade da Raiz (`VEKTOR-DEP-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-DEP-001` | CRÍTICO | `mipsel-none-elf-gcc.exe` não encontrado (`PS1`) | `"Compilador C do PS1 (mipsel-none-elf-gcc) não encontrado em <caminho_esperado>."` | Reextrair `tools\toolchains\ps1\` ou configurar `PS1_GCC_BIN` |
| `VEKTOR-DEP-002` | CRÍTICO | `mips64r5900el-ps2-elf-gcc.exe` ou `ps2sdk` não encontrado (`PS2`) | `"Toolchain PS2DEV/PS2SDK não encontrada ou incompleta em <caminho_esperado>."` | Verificar `tools\ps2\ps2dev\ps2dev\` na raiz do PS2 Lite |
| `VEKTOR-DEP-003` | CRÍTICO | DLLs MinGW 32 bits (`libgcc_s_dw2-1.dll`, `libwinpthread-1.dll`) ausentes (`PS2` Windows) | `"DLLs de execução 32 bits do compilador EE estão ausentes em <ee\\bin>."` | Garantir cópia completa de `ee\bin\` e `iop\bin\` |
| `VEKTOR-DEP-004` | CRÍTICO | `make.exe` ou `busybox.exe`/`sh.exe` ausente em `tools\make\` | `"Utilitário GNU make / shell POSIX ausente em <caminho_esperado>."` | Reextrair `tools\make\` completo |
| `VEKTOR-DEP-005` | CRÍTICO | Python embarcado (`tools\python\python.exe`) ausente (`PS1`) | `"Python portável não encontrado em <tools\\python\\python.exe>; geração de CD-ROM (.bin/.cue) bloqueada."` | Incluir Python 3 Windows Embeddable na raiz ou apontar no `PATH` |
| `VEKTOR-DEP-006` | CRÍTICO | `bin\elf2exe.exe` ou `bin\cdrom_master.py` ausente (`PS1`) | `"Ferramenta de empacotamento PS1 ausente: <elf2exe.exe / cdrom_master.py>."` | Verificar pasta `bin\` na raiz do PS1 Lite |
| `VEKTOR-DEP-007` | ERRO | `bin\ps1cli.exe` ausente | `"Ferramenta auxiliar CLI (ps1cli.exe) não encontrada em <bin\\ps1cli.exe>; comandos de ferramentas e manuais falharão."` | Copiar `ps1cli.exe` para `bin\` |
| `VEKTOR-DEP-008` | ERRO | `tools\ffmpeg\bin\ffmpeg.exe` ausente | `"FFmpeg não encontrado em <caminho>; editor de vídeo, FMV e Vitrine ficarão indisponíveis."` | Copiar `ffmpeg.exe` Win64 para `tools\ffmpeg\bin\` |
| `VEKTOR-DEP-009` | ERRO | `tools\psxavenc\bin\psxavenc.exe` ausente (`PS1`) | `"Codificador psxavenc não encontrado em <caminho>; músicas XA e vídeos STR não podem ser gerados."` | Copiar `psxavenc.exe` para `tools\psxavenc\bin\` |
| `VEKTOR-DEP-010` | ERRO | `tools\soundfonts\FluidR3_GM.sf2` ausente | `"SoundFont FluidR3_GM.sf2 não encontrado em <caminho>; prévia/conversão MIDI indisponível."` | Copiar `tools\soundfonts\FluidR3_GM.sf2` |
| `VEKTOR-DEP-011` | ERRO | `tools\ps2\lua_pc\lua.exe` ou `tools\ps2_lua\validar.lua` ausente (`PS2`) | `"Validador Lua offline ausente em <caminho>; scripts Lua não poderão ser validados antes do build."` | Copiar `lua_pc\` e `ps2_lua\` para `tools\` |
| `VEKTOR-DEP-012` | AVISO | `tools\openbios\openbios.bin` ausente (`PS1`) | `"BIOS aberta (openbios.bin) não encontrada em <tools\\openbios\\>."` | Copiar `openbios.bin` ou apontar BIOS própria no emulador |
| `VEKTOR-DEP-013` | AVISO | Pacotes de assets padrão ausentes (`texture_packs`, `modelos_padrao`, `fonts`, `sprites`, `ps2_opl_arte`) | `"Pacote de recursos padrão ausente em <pasta>; galerias iniciais aparecerão vazias."` | Reextrair subpasta ausente em `tools\` |
| `VEKTOR-DEP-014` | CRÍTICO | `Win32Exception` 5 / 225 / 1260 ao executar binário de `tools\` ou `bin\` | `"O Windows ou o Antivírus bloqueou/removeu o executável '<arquivo>' (código Win32 X)."` | Adicionar exceção na pasta da Engine no Windows Defender / restaurar da quarentena |

#### Setor 04 — Templates & Criação de Projeto (`VEKTOR-TPL-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-TPL-001` | CRÍTICO | Pasta `templates\starter\` (3D) ausente no PS1 ou PS2 Lite | `"Template inicial 3D não encontrado em <LiteRoot\\templates\\starter>."` | Restaurar pasta `templates\starter\` do pacote Lite |
| `VEKTOR-TPL-002` | CRÍTICO | Pasta `templates\starter_2d\` (2D) ausente no PS1 ou PS2 Lite | `"Template inicial 2D não encontrado em <LiteRoot\\templates\\starter_2d>."` | Restaurar pasta `templates\starter_2d\` e corrigir fallback Lite em `ProjectTemplate.cs`/`Ps2Projeto.cs` |
| `VEKTOR-TPL-003` | ERRO | `templates\Makefile` ou `linkfile` / `ps1_custom.ld` ausente ou sem `LITE_ENGINE=1` | `"Arquivo de build do template ausente ou mal configurado: <caminho>."` | Verificar `templates\` e sincronizar com o template canônico |
| `VEKTOR-TPL-004` | AVISO | `Makefile` do projeto existente desatualizado (sem `*_data.c` ou com `LITE_HOME` quebrado) | `"O Makefile deste projeto está desatualizado e pode ignorar sistemas gerados (Arsenal, Física, 2D)."` | Oferecer botão **"Atualizar Makefile do Projeto"** |
| `VEKTOR-TPL-005` | ERRO | Falha ao criar pasta do projeto (já existe, caracteres inválidos ou caminho muito longo > 240 chars) | `"Não foi possível criar o projeto em '<destino>': <motivo>."` | Escolher nome/pasta mais curta e sem caracteres especiais |

#### Setor 05 — Compilação & Empacotamento PS1 (`VEKTOR-PS1-BUILD-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-PS1-BUILD-001` | CRÍTICO | Biblioteca `.a` correspondente ao modo escolhido ausente (`libvektor_ps1*.a`) | `"Biblioteca pré-compilada ausente para o modo '<modo>' em <lib\\libvektor_ps1_*.a>."` | Verificar `lib\` ou usar modo disponível até recompilar o SDK Lite |
| `VEKTOR-PS1-BUILD-002` | ERRO | GCC PS1 retornou erro de compilação C (`exit != 0`) | `"Erro de compilação C no arquivo '<arquivo:linha>': <primeiras linhas do stderr>."` | Exibir log completo com botão copiar para depurar código/geração |
| `VEKTOR-PS1-BUILD-003` | ERRO | Erro de linkagem MIPS (`undefined reference` / símbolo duplicado) | `"Falha na linkagem de MAIN.ELF: símbolo '<simbolo>' não resolvido (verifique Makefile / *_data.c)."` | Checar se todos os `*_data.c` e `.a` correspondentes estão no link |
| `VEKTOR-PS1-BUILD-004` | CRÍTICO | Seções excedem os 2 MB de RAM principal do PS1 no linker (`region 'ram' overflowed`) | `"O jogo ultrapassou os 2 MB de RAM do PS1 em <X KB>. Reduza assets em RAM ou mova para o CD."` | Exibir relatório de tamanho por seção/arquivo |
| `VEKTOR-PS1-BUILD-005` | ERRO | `elf2exe.exe` falhou ao gerar `MAIN.EXE` | `"Falha ao converter MAIN.ELF para MAIN.EXE (código <exitCode>): <stderr>."` | Verificar se `MAIN.ELF` válido foi gerado |
| `VEKTOR-PS1-BUILD-006` | ERRO | `cdrom_master.py` falhou ao montar `.bin`/`.cue` | `"Falha ao masterizar disco PS1 (.bin/.cue): <stderr do Python/script>."` | Checar Python em `tools\python\` e arquivos listados no CD |
| `VEKTOR-PS1-BUILD-007` | ERRO | Erro ao converter `.bin`/`.cue` para POPStarter `.VCD` | `"Falha ao gerar imagem POPStarter (.VCD) para PS2: <detalhe>."` | Verificar se o `.bin`/`.cue` foi gerado corretamente antes |

#### Setor 06 — Compilação & Empacotamento PS2 (`VEKTOR-PS2-BUILD-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-PS2-BUILD-001` | CRÍTICO | `lib\variantes.json` ausente ou com hash SHA-256 inválido | `"Catálogo lib\\variantes.json ausente ou corrompido; não é possível selecionar bibliotecas pré-compiladas do PS2."` | Validar integridade do PS2 Lite |
| `VEKTOR-PS2-BUILD-002` | ERRO | Combinação de flags solicitada não existe em `variantes.json` (ex.: `16 bits + menu`, `rede + dev`, `multitap`) | `"A combinação '<flags>' não tem biblioteca .a disponível ou incompatível neste pacote Lite."` | Mostrar exatamente qual flag travou e opções compatíveis |
| `VEKTOR-PS2-BUILD-003` | ERRO | Biblioteca IOP (`libvektor_ps2_iop*.a`), `vu1_mc.o` ou `libvektor_ps2_2d.a` ausente | `"Componente binário PS2 ausente em <lib\\...>: <arquivo>."` | Restaurar pasta `lib\` do PS2 Lite |
| `VEKTOR-PS2-BUILD-004` | ERRO | GCC EE (`mips64r5900el-ps2-elf-gcc`) retornou erro ou `-Werror` | `"Erro de compilação EE em '<arquivo:linha>': <stderr>."` | Exibir saída do compilador + variáveis `PS2DEV`/`PS2SDK` aplicadas |
| `VEKTOR-PS2-BUILD-005` | ERRO | Linker EE/IOP/gsKit falhou (`undefined reference` / lib faltando) | `"Falha ao linkar build/jogo.elf: <símbolo/lib faltando>."` | Checar ordem de `-l` no `Makefile` e variante selecionada |
| `VEKTOR-PS2-BUILD-006` | CRÍTICO | Estouro dos 32 MB de RAM EE, 4 MB de VRAM GS ou pacote VU1/DMA | `"Estouro de orçamento de hardware PS2 (<RAM 32 MB / VRAM 4 MB / VU1>): excedido em <X>."` | Reduzir resoluções de textura/modelos ou ajustar pacote |
| `VEKTOR-PS2-BUILD-007` | ERRO | `validar.lua` reprovou script antes da compilação | `"Erro de sintaxe ou API inválida no script Lua '<arquivo:linha>': <mensagem Lua>."` | Abrir linha exata no editor de script |
| `VEKTOR-PS2-BUILD-008` | ERRO | Falha ao gerar ISO PS2 / `SYSTEM.CNF` / pasta OPL USB-SMB | `"Falha ao empacotar disco ISO/OPL PS2: <detalhe>."` | Verificar `build/jogo.elf`, assets e espaço livre em disco |

#### Setor 07 — Emuladores & Execução de Teste (`VEKTOR-EMU-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-EMU-001` | ERRO | `Play.exe` ausente em `tools\ps2\play\` ou falhou ao iniciar processo | `"Emulador Play! não encontrado ou falhou ao abrir em <caminho_Play.exe>."` | Checar `tools\ps2\play\` e VC++ Redistributable x64 |
| `VEKTOR-EMU-002` | ERRO | `DuckStation` não encontrado em `tools\emuladores\duckstation\` nem instalado no PC | `"Emulador DuckStation (PS1) não localizado. Instale ou extraia em <tools\\emuladores\\duckstation\\>."` | Oferecer botão para localizar `.exe` existente ou baixar DuckStation |
| `VEKTOR-EMU-003` | AVISO | `PCSX2` instalado sem BIOS (>= 4 MB) em `Documentos\PCSX2\bios\` | `"PCSX2 localizado, mas sem BIOS de PS2 de 4 MB em <pasta_bios>. Use o Play! (BIOS própria) ou copie sua BIOS."` | Nunca baixar BIOS; orientar uso do Play! já incluso |
| `VEKTOR-EMU-004` | ERRO | Emulador fechou imediatamente com erro após carregar o jogo (`exitCode != 0`) | `"O emulador encerrou inesperadamente (código <exitCode>) ao executar <ELF/EXE>."` | Abrir log do emulador + último log do build |
| `VEKTOR-EMU-005` | AVISO | Falha ao embutir janela do emulador no painel (`Jogar aqui dentro` / `SetParent` Win32) | `"Não foi possível embutir a janela do emulador no Studio; executando em janela separada."` | Fallback automático sem interromper o teste |
| `VEKTOR-EMU-006` | ERRO | Timeout ao aguardar `ps2engine.log` (autotestes) ou falha de leitura em `vfs\host\` | `"O jogo não gravou o relatório de teste em <Play Data Files\\vfs\\host\\ps2engine.log> dentro de X s."` | Indicar se o emulador travou no boot ou não montou `host:` |

#### Setor 08 — Áudio, Dublagem & Síntese (`VEKTOR-AUDIO-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-AUDIO-001` | ERRO | `FluidR3_GM.sf2` ausente ao tocar/exportar MIDI | `"SoundFont FluidR3_GM.sf2 não encontrado em <caminho>; síntese MIDI abortada."` | Copiar para `tools\soundfonts\` |
| `VEKTOR-AUDIO-002` | ERRO | Conversão WAV/MP3/OGG → VAG/ADPCM falhou (arquivo inválido ou FFmpeg falhou) | `"Falha ao converter o áudio '<arquivo>' para o formato do console: <motivo>."` | Mostrar formato suportado e erro do FFmpeg/conversor |
| `VEKTOR-AUDIO-003` | ERRO | Falha ao iniciar gravação de microfone em `EfeitosVoz` | `"Nenhum microfone disponível ou acesso negado pelo Windows ao módulo de gravação de voz."` | Orientar permissões de Microfone do Windows / escolha de dispositivo |
| `VEKTOR-AUDIO-004` | ERRO | Dispositivo de saída de áudio do Windows indisponível no preview | `"Erro no dispositivo de saída de áudio ao reproduzir '<arquivo>'."` | Verificar placa de som/driver padrão do Windows |
| `VEKTOR-AUDIO-005` | AVISO | Soma dos efeitos sonoros ultrapassa SPU RAM (`512 KB` PS1 / `2 MB` PS2) | `"Orçamento de memória SPU excedido (<usado> / <limite>): reduza taxa de amostragem ou corte silêncios."` | Listar os maiores arquivos de áudio do projeto |

#### Setor 09 — Vídeo, FMV & Vitrine (`VEKTOR-VIDEO-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-VIDEO-001` | ERRO | `ffmpeg.exe` ausente ou retornou erro na transcodificação/corte | `"Falha no FFmpeg ao processar vídeo '<arquivo>': <stderr>."` | Verificar `tools\ffmpeg\bin\ffmpeg.exe` e formato de entrada |
| `VEKTOR-VIDEO-002` | ERRO | `psxavenc.exe` ausente ou falhou ao codificar `.str`/`.xa` PS1 | `"Falha ao gerar vídeo STR / áudio XA do PS1 com psxavenc: <stderr>."` | Checar `tools\psxavenc\` e resolução/FPS múltiplos esperados |
| `VEKTOR-VIDEO-003` | ERRO | Falha ao codificar vídeo PS2 (`.m2v` / `.ogv` + áudio) | `"Falha ao converter abertura/cutscene para o PS2: <detalhe>."` | Checar FFmpeg e resolução suportada (640x448 / 512x448) |
| `VEKTOR-VIDEO-004` | ERRO | Falha ao renderizar ou gravar vídeo/gif na aba **Vitrine** | `"Erro ao exportar mídia na Vitrine: <detalhe>."` | Checar FFmpeg e espaço em disco no destino |

#### Setor 10 — Módulos de IA Opcionais & Hardware (`VEKTOR-IA-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-IA-001` | AVISO | Worker Python ausente ou hash divergente em `tools\ia_workers\` (`workers-manifesto.json`) | `"Script worker de IA '<nome>' ausente ou alterado em <tools\\ia_workers\\>."` | Reinstalar scripts leves ou reextrair pasta |
| `VEKTOR-IA-002` | AVISO | Usuário aciona geração por IA sem ter baixado o modelo/checkpoint correspondente | `"O módulo de IA '<nome>' ainda não foi baixado neste computador. Abra o Gerenciador de IAs para instalar (~X GB)."` | Botão direto para `IaModulosWindow` (nunca travar o resto do Studio) |
| `VEKTOR-IA-003` | AVISO | GPU NVIDIA/AMD/Vulkan não detectada ou VRAM abaixo do mínimo do módulo | `"GPU compatível indisponível ou VRAM insuficiente (<detectado>). Usando perfil CPU ou módulo mais leve."` | Indicar perfil ativo detectado (`IaHardwareDetector`) |
| `VEKTOR-IA-004` | ERRO | Espaço em disco insuficiente ao baixar/extrair pacote de IA | `"Espaço em disco insuficiente em <drive>: necessários <X GB>, disponíveis <Y GB>."` | Sugerir outro disco ou limpar cache |
| `VEKTOR-IA-005` | ERRO | Falha de rede, timeout ou hash inválido ao baixar de repositório/pendrive offline | `"Falha no download/importação do módulo de IA '<nome>' (HTTP/SHA-256): <motivo>."` | Limpar arquivo parcial `.tmp` e permitir retomar |

#### Setor 11 — Captura 3D, Webcam, Android & Blender (`VEKTOR-CAP-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-CAP-001` | ERRO | Scripts `tools\captura_pc\` ou `tools\captura_webcam\` ausentes na raiz | `"Scripts de captura de movimento ausentes em <tools\\captura_*>."` | Restaurar pasta de scripts no Lite |
| `VEKTOR-CAP-002` | ERRO | Nenhuma webcam detectada ou câmera travada por outro processo | `"Não foi possível abrir a webcam: verifique se está conectada, permitida no Windows e livre de outros apps."` | Listar dispositivos encontrados ou erro do OpenCV/MediaPipe |
| `VEKTOR-CAP-003` | AVISO | APK `PS2Scan3D` (`tools\ps2_captura_android\apk\app-release.apk`) ausente | `"APK PS2Scan3D não encontrado em <caminho>; exportação direta para celular indisponível."` | Copiar APK pré-compilado para o pacote |
| `VEKTOR-CAP-004` | ERRO | Erro de conexão Wi-Fi, PIN, porta bloqueada ou SHA-256 na transferência do celular | `"Falha ao receber captura do celular (<IP:porta>): <motivo>."` | Checar mesma rede Wi-Fi, Firewall do Windows e PIN |
| `VEKTOR-CAP-005` | AVISO | Executável do Blender não encontrado para geração procedural/render externo | `"Blender não encontrado no sistema (recurso opcional para modelagem/render avançado)."` | Mostrar caminho onde apontar `blender.exe` |

#### Setor 12 — Rede / Multiplayer Online PS2 (`VEKTOR-REDE-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-REDE-001` | ERRO | `bin\ps2servidor.exe` ausente na raiz do PS2 Lite | `"Servidor de rede ps2servidor.exe não encontrado em <bin\\ps2servidor.exe>."` | Copiar `ps2servidor.exe` para `bin\` no PS2 Lite |
| `VEKTOR-REDE-002` | ERRO | Porta UDP configurada já em uso ou bloqueada pelo Firewall do Windows | `"Não foi possível abrir a porta UDP <porta>: já está em uso ou bloqueada pelo Firewall."` | Sugerir porta alternativa e regra de Firewall |
| `VEKTOR-REDE-003` | AVISO | Roteador recusou mapeamento automático UPnP | `"UPnP recusado pelo roteador; para jogar pela internet, encaminhe manualmente a porta UDP <porta>."` | Modo LAN continua funcionando normalmente |
| `VEKTOR-REDE-004` | ERRO | Projeto configurado com `rede: true`, mas variante EE de rede não disponível | `"Modo online ativado no projeto, porém a variante 'rede' do PS2 não está presente em lib\\variantes.json."` | Corrigido ao incluir variantes `rede+dev` e `rede+disco` no Lite |

#### Setor 13 — Console Real, PS2Link & Memory Card (`VEKTOR-CON-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-CON-001` | ERRO | `PS2LINK.ELF` ausente em `tools\ps2\ps2link\` | `"PS2LINK.ELF não encontrado em <caminho>; boot em console real pela rede indisponível."` | Copiar `tools\ps2\ps2link\` para a raiz do PS2 Lite |
| `VEKTOR-CON-002` | ERRO | `ps2client.exe` ausente em `tools\ps2\ps2dev\ps2dev\bin\` | `"Cliente de rede ps2client.exe ausente em <caminho>."` | Copiar `ps2dev\bin\ps2client.exe` + DLLs |
| `VEKTOR-CON-003` | ERRO | Console PS2 não respondeu no IP informado dentro do timeout | `"Sem resposta do PS2 no IP <ip>: confirme cabo Ethernet, PS2LINK.ELF aberto e mesmo segmento de rede."` | Testar ping e IP configurado em `IPCONFIG.DAT` |
| `VEKTOR-CON-004` | ERRO | Falha ao ler, montar ou gravar Memory Card (`.mcr` PS1 / `.ps2` PS2) | `"Erro ao manipular imagem de Memory Card '<arquivo>': formato inválido ou sem blocos livres."` | Informar tamanho esperado (`128 KB` PS1 / `8 MB` PS2) |

#### Setor 14 — Interface, Viewport 3D, RenderWare & WebView (`VEKTOR-UI-*`)
| Código | Sev. | Gatilho / Onde ocorre | Mensagem Clara Exibida | Ação de Correção |
| :--- | :---: | :--- | :--- | :--- |
| `VEKTOR-UI-001` | ERRO | Erro ao carregar malha/textura no Viewport 3D (`.obj`, `.glb`, `.dff`, `.txd`, `.bmp`, `.png`) | `"Não foi possível carregar o recurso '<arquivo>' no Viewport 3D: <motivo>."` | Manter viewport funcional sem derrubar a aba |
| `VEKTOR-UI-002` | AVISO | WebView2 Runtime ausente no Windows ao abrir visualização HTML | `"WebView2 Runtime não está instalado no Windows; abrindo documento no navegador padrão."` | Fallback automático para navegador do sistema |
| `VEKTOR-UI-003` | ERRO | Arquivo de manual ausente em `docs\manuais\` ou sem leitor PDF associado | `"Manual não encontrado em <docs\\manuais\\...> ou sistema sem aplicativo padrão para PDF."` | Abrir pasta dos manuais ou fallback HTML |
| `VEKTOR-UI-004` | ERRO | Erro de parser/exportador RenderWare (`.dff`/`.txd` corrompido ou versão não suportada) | `"Arquivo RenderWare inválido em '<arquivo>' (chunk 0x<id>, offset <pos>): <motivo>."` | Indicar chunk exato (Clump/Geometry/Material/TextureNative) |

---

### 7.3. Checklist de Implementação do Sistema de Diagnóstico e Testes Exigidos

- [x] Criar `src/Ps1Engine.Core/Common/DiagnosticoEngine.cs` (emissão thread-safe, log em `%LOCALAPPDATA%\VektorEngineLite\logs\engine_diagnostico.log` com rotação 5 MB, geração de `crash_YYYYMMDD_HHmmss.txt`, buffer dos últimos 100 eventos em memória e `OnEventoEmitido`).
- [x] Criar `src/Ps1Engine.Core/Common/CatalogoErrosEngine.cs` (constantes + fábricas tipadas para todos os códigos `VEKTOR-*` dos 14 setores).
- [x] Criar `src/Ps1Engine.Studio/Infra/AlertaNativoWindows.cs` (P/Invoke `user32.dll!MessageBoxW` seguro quando a UI Avalonia ainda não subiu ou colapsou).
- [x] Criar `src/Ps1Engine.Studio/Views/AlertaDiagnosticoWindow.cs` (exibe código, setor, o que falhou, caminho verificado, causa, ação, stack trace recolhível, botões **Copiar Relatório**, **Abrir Pasta de Logs** e **Abrir Diagnóstico Lite**).
- [x] Atualizar `src/Ps1Engine.Studio/Program.cs`: `try/catch` em `Main`, hooks `UnhandledException` e `UnobservedTaskException` emitindo `VEKTOR-CRASH-001`/`002` + `VEKTOR-BOOT-001`/`002`/`003` + `MessageBoxW`, eliminando gravação em `Directory.GetCurrentDirectory()/logs`.
- [x] Atualizar `src/Ps1Engine.Studio/App.axaml.cs`: preflight separado PS1 vs PS2 usando `LiteHome ?? AppContext.BaseDirectory`, exibição persistente dos erros detectados (sem `catch` silencioso). *(Obs.: `Dispatcher.UIThread.UnhandledException` não existe no Avalonia 11.0.x; exceções de UI são capturadas em `Program.Main` e `AppDomain.CurrentDomain.UnhandledException`.)*
- [x] Atualizar `src/Ps1Engine.Core/Build/ConferenciaFerramentas.cs`: métodos distintos `ConferirPs1(raiz)` e `ConferirPs2(raiz)` + `ConferirEventosPs1`/`ConferirEventosPs2` retornando eventos do `CatalogoErrosEngine`.
- [x] Atualizar `src/Ps1Engine.Studio/Views/LiteDiagnosticoWindow.cs`: adicionada seção **"4. Últimos Erros & Avisos da Engine"** e botões **"📂 Abrir Pasta de Logs"** e **"📋 Copiar Relatório"**.
- [x] Criar testes xUnit em `tests/Ps1Engine.Tests/DiagnosticoEngineTests.cs` (**4/4 aprovados**).

---

## 8. Ordem de Execução Recomendada (Fila Unificada para Execução por IA)

1. **Fase 1 (Runtime C PS2 + Play!):** conectar Tentáculos 3D (`tentaculo_ps2.c` → `mundo.c`), Física Interativa acoplada ao jogador + desenho (`fisica_mundo_ps2.c`), Luz 3D automática do Ciclo Dia/Noite 24h (`ceu.c`), recorte UV real por célula no Flipbook (`particulas.c`), Boot Estilizado (`abertura.c`), Relógio 24h e Barra O2 no HUD (`hudvida.c`), auto-inicialização de `sistemas_ps2_gerado.lua` e validação dos 8 autotestes no `Play.exe`.
2. **Fase 2 (Sistema de Diagnóstico, Crash Reporter & Resolvers na Raiz):** implementar `DiagnosticoEngine`, `CatalogoErrosEngine`, `AlertaNativoWindows`, `AlertaDiagnosticoWindow`, hooks em `Program.cs`/`App.axaml.cs`, `ConferirPs1`/`ConferirPs2` separados e atualizar **todos** os resolvers da tabela 6.5 (`ToolchainManager`, `Ps2Ferramentas`, `Ps1FerramentasCli`, `Ps2Console`, `Ffmpeg`, `VideoEncoder`, `Ps2RedeServidor`, `SoundFont`, `OpenBios`, `IaFerramentas`, etc.) para resolver `<AppContext.BaseDirectory>` em 1º lugar.
3. **Fase 3 (Desbloqueios de UI & Bugs de Código PS1/PS2 Lite):** corrigir criação de projetos 2D (`ProjectTemplate.cs` + `Ps2Projeto.cs`), desbloquear Editor de Personagem/Captura/Webcam com detecção real das ferramentas na raiz em vez de `if (ModoLite) return;`.
4. **Fase 4 (Makefiles, Variantes Completas e Flags em Runtime PS1/PS2 Lite):** atualizar `VektorEngineLite/PS1/templates/Makefile` (incluindo `arsenal_data.c`, `fisica_mundo_data.c`, `motor2d_data.c`) + variantes `diario`/`vivo`/`gravar`/`repetir`; completar variantes PS2 (`16 bits + menu`, `rede + dev`, `multitap` funcional com `libvektor_ps2_iop_mtap.a`) e mover flags `#ifdef` para struct de runtime em `param_ia.c`; corrigir `LITE_HOME` e limpar arquivos órfãos em `templates/`.
5. **Fase 5 (Cópia Exaustiva de TODAS as Dependências na Raiz do Pacote Lite):** atualizar `tools/lite/empacotar_lite.ps1` para montar exatamente as árvores 6.2 (PS1) e 6.3 (PS2) na raiz — `toolchains/ps1`, `ps2dev`, `Play.exe`, `DuckStation` portátil, `make.exe` + `busybox.exe` + shims, Python 3 Embeddable (~15 MB), `ps1cli.exe`, `ps2servidor.exe`, `ps2link`, `ulaunchelf`, `lua_pc`, `ps2_lua`, `psxavenc`, `openbios`, `ffmpeg.exe` (só Win64), `FluidR3_GM.sf2`, `texture_packs`, `modelos_padrao`, `fonts`, `sprites`, `captura_pc`, scripts `captura_webcam`, `app-release.apk` (sem `.gradle`), `ia_workers` (sem pesos GB) e `docs/manuais/` — e atualizar `tools/lite/auditar_lite.py` para validar cada árvore e todos os modos.
6. **Fase 6 (Instalador/Extrator `.exe` + Testes Ponta a Ponta Fora do Repositório):** gerar os instaladores/extratores `.exe` + ZIPs finais em `VektorEngineLite/Distribuicao/releases/`, executar `dotnet test`, `auditar_lite.py`, e testar manualmente em **pasta limpa fora do repositório** (simulando PC do usuário final) a abertura do `PS1VektorStudioLite.exe` e `PS2VektorStudioLite.exe`, criação de **projetos 2D e 3D novos do zero**, compilação, execução nos emuladores (`DuckStation` e `Play.exe`) e disparo proposital de falhas para confirmar que os códigos `VEKTOR-*` exibem alertas claros.
