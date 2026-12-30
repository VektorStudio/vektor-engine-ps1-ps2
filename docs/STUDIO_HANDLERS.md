# Revisão dos handlers de botão do Studio Avalonia (tarefas T8.8 e T8.9)

**Data:** 2026-10-09 · **Arquivo:** `src/Ps1Engine.Studio/MainWindow.axaml.cs`

## Método

1. **Classificação automática** de todos os métodos `*Click` (script do apêndice B do plano):
   - `CHAMA`: o corpo chama outros métodos/APIs;
   - `UI`: só altera estado ou controles da interface (abrir/fechar modal, trocar aba, preset de texto);
   - `SO_LOG`: só escreve no log/status (fachada).
2. **Varredura de alegações (T8.9):** para cada handler cujo log diz "salvo / gravado / exportado / gerado / compilado / masterizado / sincronizado / baixado / instalado / criado", foi verificado, seguindo até 2 níveis de chamadas, se existe alguma operação real de arquivo, processo ou do Core (`File.`, `Directory.`, `ProcessRunner`, `Ps1ProjectBuilder`, `AssetCdStager`, codegen, `StorageProvider`, compiladores do Core).

**Limite honesto:** os 299 handlers `CHAMA` não foram revisados um a um. A varredura do passo 2 é heurística: ela pega alegações de persistência sem E/S, mas não prova que cada cálculo exibido (por exemplo, nos inspetores educativos de silício) esteja correto.

## Resultado

| Classe | Quantidade | Situação |
|---|---|---|
| `CHAMA` | 299 | Sem alegação de persistência sem E/S, depois das correções abaixo |
| `UI` | 25 | Legítimos (lista abaixo) |
| `SO_LOG` (fachada) | **0** | Os 26 da auditoria foram corrigidos ou reclassificados |

### Fachadas corrigidas nesta fase

| Handler / função | Antes | Agora |
|---|---|---|
| `OnSaveStateClick` (Salvar, Ctrl+S) | "Snapshot salvo com sucesso" sem gravar nada (R-44) | Grava no projeto ativo os arquivos do editor que mudaram; informa quantos ou o erro |
| `OnSaveAsClick` | "Snapshot salvo" sem fazer nada (R-16) | Escolhe uma pasta e copia o projeto (sem `build/`, `output/` e `.tmp/`); recusa destino não vazio |
| `OnBuildAndRunClick` (F5) | Timer de 8 passos com sucesso fixo; EXE de zeros e CD vazio (R-03) | 5 passos reais e assíncronos: salvar → grafo de salas → assets no CD → `make all iso` → emulador. Para no primeiro erro |
| `OnCompileMipsClick` | Builder falso | Lints do editor + build real assíncrono com a saída do GCC no log |
| `OnBuildIso2352Click` | Gravava a imagem de 16 setores vazios no projeto, na raiz e na publicação | Build real (que masteriza com `tools/cdrom_master.py`) |
| `OnLaunchEmulatorClick` | Gerava uma imagem vazia se não houvesse uma | Usa a imagem compilada; sem ela, erro "compile primeiro" |
| `OnAuditClick` | Três `[PASSED]` fixos (R-15) | Executa `tools/verify/verify.py antifake assets` e mostra a saída real |
| `OnDownloadDependenciesClick` | Animação "100% integrados" sem baixar nada (R-17) | Executa cada ferramenta (`--version`) e lista o que existe e o que falta |
| Telemetria (`OnTelemetryTick`) | Senoides apresentadas como hardware (R-14) | Só dados reais do último build (RAM e scratchpad do `output.map`); CPU/GPU/SPU/FPS: "— sem conexão com o emulador" |
| `OnReverb*Click` (6) | Só log (R-18) | Gravam o modo de reverb na sala selecionada do grafo (vai para `world_rooms_data.c`) |
| `OnExpandAllTreeClick` / `OnCollapseAllTreeClick` | Só log (R-18) | Expandem/recolhem de fato o `TreeView` |
| `OnConfigureMultiDiscClick` | Gravava `cd/SYSTEM.CNF` com `BOOT = SLES_123.45`, um EXE inexistente, o que impedia o boot | 2026-10-17 (DT-119): mostra as salas de cada disco e os discos que o build gravou (`docs/MULTI_CD.md`) |
| `ScaffoldProjectStructure` | Sobrescrevia `main.c`, `assets.c` e `Makefile` de projeto existente; criava BIOS de 512 KB zerados e a "validava" (R-43) | Recusa projeto existente; nunca cria BIOS; só informa presença e tamanho |
| `RebuildProjectAssets` | Sobrescrevia o `src/assets.c` do jogo; `extern` sem definição (R-32) | `AssetCdStager`: valida e copia assets para `cd/ASSETS`, gera `include/assets_cd_paths.h`, não toca em `src/` |
| `OnCheckUpdatesClick` | "100% atualizada" sem consultar nada (R-45) | Saiu em 2026-10-17 com o botão (DT-119): não existe servidor de atualizações |
| `OnTimelineSaveClipClick` | "Clipe salvo com sucesso" (só altera a memória) | "Clipe atualizado na linha do tempo (em memória)" |
| Mensagens de inicialização | Anunciavam "7 gráficos dinâmicos ativos", "downloader e compilador integrados" | Mostram o projeto ativo e o que não está implementado |

### Handlers `UI` (legítimos)

`OnOpenEditorTabClick`, `OnCancelNewProjectClick`, `OnCloseConfirmCancelClick`, `OnPreferencesClick`, `OnCloseSettingsModalClick`, `OnPresetDuckstationClick`, `OnPresetMednafenClick`, `OnPresetPcsxClick`, `OnPresetBizhawkClick`, `OnAboutClick`, `OnCloseAboutModalClick`, `OnMiniMonitorToggleModeClick`, `OnPlayTodClick` (controla a animação do visualizador), `OnTryCdHeadMoveClick` (inspetor educativo), `OnOpenGameDirectorClick`, `OnDirectorSelectSubIntroClick`, `OnIntroPlayClick`, `OnIntroPauseClick`, `OnIntroResetClick`, `OnMenuAbr50Click`, `OnMenuAbr100AddClick`, `OnMenuAbrSubClick`, `OnMenuAbr25AddClick`, `OnMenuSimulateSelectClick`.
