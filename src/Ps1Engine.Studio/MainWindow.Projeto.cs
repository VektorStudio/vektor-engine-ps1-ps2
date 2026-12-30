using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Projetos: criar, abrir, restaurar e fechar (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Gerador de Projetos e BIOS Sony (Capítulo 2 & 3)

    private void OnNewProjectClick(object? sender, RoutedEventArgs e)
    {
        if (NewProjectModalOverlay != null)
        {
            NewProjectModalOverlay.IsVisible = true;
            AppendLog("✨ Janela de criação de novo projeto aberta.");
        }
        else
        {
            ScaffoldProjectStructure("MeuJogoPS1");
        }
    }

    /// <summary>O destino do Novo projeto acompanha o nome (DSU1): é sempre projects/&lt;nome&gt;.</summary>
    private void OnNewProjectNameChanged(object? sender, TextChangedEventArgs e)
    {
        if (ModalNewProjectDestText == null) return;
        string name = string.IsNullOrWhiteSpace(ModalNewProjectNameBox?.Text) ? "MeuJogoPS1" : ModalNewProjectNameBox.Text.Trim();
        ModalNewProjectDestText.Text = "projects/" + name;
    }

    private void OnCancelNewProjectClick(object? sender, RoutedEventArgs e)
    {
        if (NewProjectModalOverlay != null)
        {
            NewProjectModalOverlay.IsVisible = false;
        }
    }

    private void OnConfirmNewProjectClick(object? sender, RoutedEventArgs e)
    {
        string name = string.IsNullOrWhiteSpace(ModalNewProjectNameBox?.Text) ? "MeuJogoPS1" : ModalNewProjectNameBox.Text.Trim();
        var starter = ModalNewProjectStarterCombo?.SelectedIndex == 1 ? Ps1Engine.Core.Build.ProjectStarter.CasaFechada : Ps1Engine.Core.Build.ProjectStarter.Referencia;
        ScaffoldProjectStructure(name, starter);
        if (NewProjectModalOverlay != null)
        {
            NewProjectModalOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// Cria projects/&lt;nome&gt; copiando o jogo de referência, que compila e roda no emulador em toda verificação
    /// (DT-39). Antes o projeto era montado com os textos dos editores, que nunca foram compilados.
    /// </summary>
    private void ScaffoldProjectStructure(string projectName) => ScaffoldProjectStructure(projectName, Ps1Engine.Core.Build.ProjectStarter.Referencia);

    internal void ScaffoldProjectStructure(string projectName, Ps1Engine.Core.Build.ProjectStarter starter)
    {
        string root = ProjectContext.WorkspaceRoot ?? (Program.ModoLite ? ProjectContext.LiteProjectsRoot() : Directory.GetCurrentDirectory());
        try
        {
            Directory.CreateDirectory(root);
            string projectDir = Ps1Engine.Core.Build.ProjectTemplate.Create(root, projectName, starter);
            if (ActiveProjectNameText != null) ActiveProjectNameText.Text = $"📁 {projectName} (criado agora)";
            AppendLog($"✔ Projeto '{projectName}' criado a partir do jogo de referência ({Ps1Engine.Core.Build.ProjectTemplate.ReferenceProjectName}) em {projectDir}.");
            OpenProjectFromDirectory(projectDir, isAutoRestore: false);
            UpdateStatus($"● Projeto '{projectName}' criado (cópia do jogo de referência)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppendLog($"✖ Projeto não criado: {ex.Message}");
            UpdateStatus("✖ Projeto não criado");
        }
    }

    #region Restauração Automática do Último Projeto Aberto (Capítulo 5)

    private string _currentProjectPath = "projects/MeuJogoPS1";

    /// <summary>
    /// O projeto com que o construtor carregou as abas (o ProjectContext daquela hora). A restauração automática do mesmo
    /// projeto logo depois não recarrega as abas de novo (era o dobro do trabalho na abertura, 22/10).
    /// </summary>
    private string? _projetoDasAbas;
    private string _currentProjectName = "MeuJogoPS1";

    public string CurrentProjectPath => _currentProjectPath;
    public string CurrentProjectName => _currentProjectName;

    public void RestoreLastActiveProject()
    {
        try
        {
            // com --project, o projeto pedido (antes abria o último projeto por cima do pedido)
            string targetPath = ProjectContext.ProjetoExplicito ? ProjectContext.ProjectDir : _engineConfig.LastProjectPath;
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                targetPath = _engineConfig.DefaultProjectPath;
            }

            string fullPath = Path.IsPathRooted(targetPath)
                ? targetPath
                : Path.Combine(Directory.GetCurrentDirectory(), targetPath);

            if (!Directory.Exists(fullPath))
            {
                string defaultPath = ProjectContext.ProjectDir;
                if (Directory.Exists(defaultPath))
                {
                    fullPath = defaultPath;
                }
                else if (Program.ModoLite && ProjectContext.WorkspaceRoot == null && !ProjectContext.ProjetoExplicito)
                {
                    InitProjectTree();
                    return;
                }
                else
                {
                    ScaffoldProjectStructure("MeuJogoPS1");
                    fullPath = defaultPath;
                }
            }

            OpenProjectFromDirectory(fullPath, isAutoRestore: true);
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ Falha na restauração do último projeto: {ex.Message}. Carregando árvore padrão.");
            InitProjectTree();
        }
    }

    public void OpenProjectFromDirectory(string dirPath, bool isAutoRestore = false)
    {
        try
        {
            if (!Directory.Exists(dirPath))
            {
                AppendLog($"✖ Diretório de projeto não encontrado: '{dirPath}'");
                return;
            }
            if (Ps1Engine.Core.Common.StudioInicio.PlataformaDe(dirPath) is Ps1Engine.Core.Common.Plataforma p && p != Ps1Engine.Core.Common.Plataforma.PS1)
            {
                // PS1 e PS2 nunca se misturam: esta janela é só do PS1; o projeto de outra plataforma abre pela tela inicial
                AppendLog($"✖ '{dirPath}' não é um projeto de PS1 ({p}): abra pela tela inicial do Studio.");
                return;
            }

            AutoSaveRoomScene(); // a cena da sala aberta pertence ao projeto anterior
            _viewportRoomId = null;
            _currentProjectPath = dirPath;
            _projetoDestaJanela = Path.GetFullPath(dirPath);
            ProjectContext.SetProject(dirPath);
            _currentProjectName = Path.GetFileName(dirPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(_currentProjectName)) _currentProjectName = "MeuJogoPS1";

            // 1. Atualiza e persiste cache global
            _engineConfig.LastProjectPath = dirPath;
            _engineConfig.LastPlatform = "PS1";
            SaveEngineConfig();

            // 2. Carrega árvore de arquivos
            LoadProjectTreeFromPath(dirPath);

            // 3. Carrega códigos-fonte nos editores
            LoadProjectSourceFiles(dirPath);

            // 4. Carrega estados de cena e telas (a abertura automática do projeto que o construtor acabou de carregar
            // nas abas não carrega de novo)
            bool abasProntas = isAutoRestore && _projetoDasAbas != null && MesmaPasta(_projetoDasAbas, dirPath);
            _projetoDasAbas = null;
            if (!abasProntas)
            {
                InitRoomGraph(); // grafo e mundo (rooms.json) do projeto novo
                InitSoundsTab(); // escolhas de som (sounds.json) do projeto novo
                InitControlsTab(); // mapa de botões (controls.json) do projeto novo
                InitTextureLibrary(); // texturas (assets/textures/tex_*.tim) do projeto novo
                RefreshVideosTab(); // vídeos (videos.json) do projeto novo
                RefreshFontsTab(); // fontes e estilos (fonts.json) do projeto novo
                RefreshEditorTab(); // edições de vídeo (edits/) do projeto novo
                RefreshMusicTab(); // músicas, salas e sustos (music.json) do projeto novo
            }
            _hasUnsavedChanges = false;
            _cenaMudou = false; // a montagem da cena na abertura não é mudança do usuário (DSU2)
            UpdateStateUi();
            UpdateEditorUndoRedoUi();

            // 5. Atualiza indicadores visuais da janela
            if (ActiveProjectNameText != null)
            {
                ActiveProjectNameText.Text = $"📁 {_currentProjectName}";
            }

            string tag = isAutoRestore ? "🔄 [AUTO-RESTORE]" : "📁 [PROJETO]";
            AppendLog($"{tag}: Último projeto ativo '{_currentProjectName}' restaurado com sucesso de '{dirPath}'.");
            UpdateStatus($"● Projeto ativo: {_currentProjectName} ({dirPath})");
        }
        catch (Exception ex)
        {
            AppendLog($"❌ Erro ao abrir projeto '{dirPath}': {ex.Message}");
        }
    }

    private static bool MesmaPasta(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    private void LoadProjectTreeFromPath(string dirPath)
    {
        try
        {
            ProjectTreeItems.Clear();
            var treeErrors = new List<string>();
            var rootItem = BuildTreeItemFromDirectory(dirPath, treeErrors);
            foreach (string err in treeErrors)
            {
                AppendLog($"⚠ [ÁRVORE]: pasta não listada: {err}");
            }
            ProjectTreeItems.Add(rootItem);
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Erro ao construir árvore do projeto: {ex.Message}");
        }
    }

    /// <summary>Os arquivos do projeto que o editor de código abre (o seletor EditorFileSelector, sem o SYSTEM.CNF, que é gerado).</summary>
    internal static readonly string[] EditorFiles = ["src/main.c", "include/assets.h", "src/assets.c", "Makefile"];

    private void LoadProjectSourceFiles(string dirPath)
    {
        try
        {
            // só os arquivos que o seletor do editor mostra (22/10: antes lia os ~110 .c e .h do projeto na abertura,
            // ~300 ms, para nada: os outros não abrem no editor nem são gravados por ele)
            foreach (string relKey in EditorFiles)
            {
                // P07: o main.c, o assets.c e os headers da engine vêm de engines/ps1 no projeto da engine única
                string file = Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(dirPath, relKey);
                if (!File.Exists(file)) continue;
                _editorFileBuffers[relKey] = File.ReadAllText(file);
                _editorDiskContent[relKey] = _editorFileBuffers[relKey];
            }

            if (_editorFileBuffers.TryGetValue("src/main.c", out var mainCode))
            {
                if (CodeEditor != null)
                {
                    CodeEditor.Text = mainCode;
                    RequestEditorCheck();
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ Erro ao recarregar códigos-fonte do projeto: {ex.Message}");
        }
    }

    #endregion

    private async void OnOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel != null)
            {
                var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "Abrir Pasta de Projeto PS1"
                });

                if (folders.Count > 0)
                {
                    string path = folders[0].Path.LocalPath;
                    OpenProjectFromDirectory(path, isAutoRestore: false);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"⚠️ Erro ao selecionar pasta do projeto: {ex.Message}");
        }

        string defaultPath = ProjectContext.ProjectDir;
        OpenProjectFromDirectory(defaultPath, isAutoRestore: false);
    }

    private async void OnSaveAsClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Salvar cópia do projeto em...",
            AllowMultiple = false
        });
        string? target = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        if (string.IsNullOrEmpty(target))
        {
            AppendLog("Salvar Como cancelado.");
            return;
        }
        string source = ProjectContext.ProjectDir;
        string dest = Path.Combine(target, Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar)));
        if (Path.GetFullPath(dest).StartsWith(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
        {
            AppendLog("✖ O destino não pode ficar dentro do próprio projeto.");
            return;
        }
        if (Directory.Exists(dest) && Directory.EnumerateFileSystemEntries(dest).Any())
        {
            AppendLog($"✖ '{dest}' já existe e não está vazio; escolha outra pasta.");
            return;
        }
        SaveEditorBuffersToProject(out List<string> saveErrors);
        if (saveErrors.Count > 0)
        {
            AppendLog("✖ Falha ao salvar antes de copiar: " + string.Join("; ", saveErrors));
            return;
        }
        try
        {
            int copied = 0;
            string[] skip = ["build", "output", ".tmp"];
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(source, file);
                string first = rel.Split(Path.DirectorySeparatorChar)[0];
                if (skip.Contains(first, StringComparer.OrdinalIgnoreCase)) continue;
                string to = Path.Combine(dest, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
                copied++;
            }
            AppendLog($"💾 Salvar Como: {copied} arquivo(s) copiados para '{dest}' (sem build/, output/ e .tmp/).");
            UpdateStatus($"✔ Cópia salva em {dest}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Salvar Como falhou: {ex.Message}");
        }
    }

    #region Interceptação de Fechamento da Aplicação e Diálogo de Confirmação (Capítulo 4)

    private bool _forceClose;

    /// <summary>A cena do Viewport mudou desde a última vez que foi gravada ou aberta (DSU2).</summary>
    private bool _cenaMudou;

    /// <summary>
    /// O projeto que esta janela abriu, com o caminho inteiro (DSU2, 16/11/2026). A limpeza ao fechar mexe só nele: antes
    /// usava o projeto ativo do processo (ProjectContext), que podia ser o de outra janela, e com o fechar de verdade os
    /// testes em paralelo viam a pasta .tmp de um apagada pela janela de outro.
    /// </summary>
    private string? _projetoDestaJanela;

    // DSU2 (16/11/2026): antes o fechar perguntava sempre ("Alterações não salvas"), mesmo sem mudança nenhuma, e o aviso
    // perdia o sentido. Agora pergunta só quando há o que gravar, como a janela do PS2.
    private void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_forceClose || !HasPendingModifications())
        {
            return;
        }

        e.Cancel = true;
        ShowCloseConfirmDialog();
    }

    /// <summary>O que ainda não foi gravado: o código do editor, a cena do Viewport, as cenas animadas e as edições de vídeo.</summary>
    internal bool HasPendingModifications() => Pendencias().Count > 0;

    /// <summary>O que falta gravar, em palavras (o aviso de fechar mostra a lista).</summary>
    internal List<string> Pendencias()
    {
        var p = new List<string>();
        if (_hasUnsavedChanges || IsAnyEditorBufferDirty()) p.Add("o código no Editor C/C++");
        if (_cenaMudou) p.Add("a cena do Viewport 3D");
        if (_cut is { Dirty: true }) p.Add("as cenas animadas");
        if (_ed.Dirty) p.Add("a edição de vídeo");
        return p;
    }

    private bool IsAnyEditorBufferDirty()
    {
        if (CodeEditor != null && _editorCommittedText.TryGetValue(_activeEditorKey, out var committed))
        {
            if (CodeEditor.Text != committed) return true;
        }
        // os outros arquivos abertos no editor (antes só o da aba ativa contava)
        foreach (var kv in _editorFileBuffers)
        {
            if (kv.Key == _activeEditorKey) continue;
            if (_editorDiskContent.TryGetValue(kv.Key, out string? disco) && disco != kv.Value) return true;
        }
        return false;
    }

    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    public void ShowCloseConfirmDialog()
    {
        if (CloseConfirmModalOverlay != null)
        {
            List<string> falta = Pendencias();
            if (CloseConfirmListaText != null && falta.Count > 0)
            {
                CloseConfirmListaText.Text = "Ainda não foi gravado: " + string.Join(", ", falta) + ".";
            }
            CloseConfirmModalOverlay.IsVisible = true;
            AppendLog("⚠️ [Encerramento]: Confirmação de fechamento exibida (Alterações pendentes detectadas).");
        }
        else
        {
            var choice = CloseConfirmationManager.ShowNativeMessageBox(_currentProjectName);
            if (choice == CloseChoice.Save)
            {
                OnCloseConfirmSaveClick(null, new RoutedEventArgs());
            }
            else if (choice == CloseChoice.Discard)
            {
                OnCloseConfirmDiscardClick(null, new RoutedEventArgs());
            }
        }
    }

    private void OnCloseConfirmSaveClick(object? sender, RoutedEventArgs e)
    {
        AppendLog("[CONFIRMAÇÃO]: Opção 'Salvar' selecionada. Consolidando código C, tabelas de assets e snapshots...");
        SaveAllProjectChanges();
        SaveRoomGraphsCache();
        _forceClose = true;
        if (CloseConfirmModalOverlay != null) CloseConfirmModalOverlay.IsVisible = false;
        Close();
    }

    private void OnCloseConfirmDiscardClick(object? sender, RoutedEventArgs e)
    {
        AppendLog("[CONFIRMAÇÃO]: Opção 'Não Salvar' selecionada. Descartando alterações recentes e fechando.");
        _forceClose = true;
        if (CloseConfirmModalOverlay != null) CloseConfirmModalOverlay.IsVisible = false;
        Close();
    }

    private void OnCloseConfirmCancelClick(object? sender, RoutedEventArgs e)
    {
        AppendLog("[CONFIRMAÇÃO]: Opção 'Cancelar' selecionada. Fechamento abortado. Retornando ao editor.");
        if (CloseConfirmModalOverlay != null) CloseConfirmModalOverlay.IsVisible = false;
        UpdateStatus("● Ação de fechar abortada. Continuando sessão de desenvolvimento.");
    }

    public void SaveAllProjectChanges()
    {
        try
        {
            // 1. Consolida buffer do editor ativo
            CommitEditorSnapshot();

            // 2. Grava no projeto ativo só os arquivos do editor que mudaram (22/10: antes gravava todos os buffers,
            // até os modelos que não são do projeto, na pasta atual do Studio, que pode ser a raiz do repositório)
            SaveEditorBuffersToProject(out List<string> saveErrors);
            foreach (string err in saveErrors) AppendLog("✖ " + err);

            // 3. DSU2 (16/11/2026): a cena do Viewport, as cenas animadas e as edições de vídeo (antes o "Salvar" do aviso
            // de fechar não gravava nenhuma delas)
            if (_cenaMudou)
            {
                if (_viewportRoomId != null && _scenePath != null) AutoSaveRoomScene();
                else if (Scene.Objects.Count > 0) SaveViewportScene();
                else _cenaMudou = false; // a cena avulsa vazia não tem o que gravar
            }
            SaveCutscenesIfDirty();
            SaveCurrentEdit();
            OnSaveStateClick(null, new RoutedEventArgs());
            _hasUnsavedChanges = false;

            // 4. Salva configurações e preferências
            SaveEngineConfig();

            AppendLog("💾 [PROJETO]: Todas as edições de código C, cenas e tabelas de assets foram consolidadas com sucesso.");
            UpdateStatus("✔ Projeto salvo e consolidado com sucesso.");
        }
        catch (Exception ex)
        {
            AppendLog($"❌ Erro ao consolidar arquivos do projeto: {ex.Message}");
        }
    }

    #endregion

    private void OnPreferencesClick(object? sender, RoutedEventArgs e)
    {
        if (SettingsModalOverlay != null)
        {
            if (ModalEmulatorPathBox != null && EmulatorPathTextBox != null)
            {
                ModalEmulatorPathBox.Text = EmulatorPathTextBox.Text;
            }
            if (ModalBiosPathBox != null) ModalBiosPathBox.Text = _engineConfig.BiosPath;
            if (ModalToolchainPathBox != null) ModalToolchainPathBox.Text = _engineConfig.ToolchainPath;
            if (ModalFastBootCheckBox != null) ModalFastBootCheckBox.IsChecked = _engineConfig.FastBoot;
            if (RadioLangEn != null) RadioLangEn.IsChecked = _engineConfig.Idioma == "en-US";
            if (RadioLangEs != null) RadioLangEs.IsChecked = _engineConfig.Idioma == "es-ES";
            if (RadioLangPt != null) RadioLangPt.IsChecked = _engineConfig.Idioma is not ("en-US" or "es-ES");
            CarregarIaNasConfiguracoes();
            SettingsModalOverlay.IsVisible = true;
            AppendLog("⚙ Janela de Configurações do Sistema aberta.");
        }
    }

    private void OnCloseSettingsModalClick(object? sender, RoutedEventArgs e)
    {
        if (SettingsModalOverlay != null)
        {
            SettingsModalOverlay.IsVisible = false;
        }
    }

    private void OnSaveSettingsModalClick(object? sender, RoutedEventArgs e)
    {
        if (ModalEmulatorPathBox != null && EmulatorPathTextBox != null)
        {
            EmulatorPathTextBox.Text = ModalEmulatorPathBox.Text;
        }

        try
        {
            string emu = ModalEmulatorPathBox?.Text?.Trim() ?? DefaultDuckStationPath;
            string bios = ModalBiosPathBox?.Text?.Trim() ?? "bios/SCPH1001.BIN";
            string toolchain = ModalToolchainPathBox?.Text?.Trim() ?? "tools/toolchain";
            bool fastBoot = ModalFastBootCheckBox?.IsChecked ?? true;

            _engineConfig.DuckStationPath = emu;
            _engineConfig.BiosPath = bios;
            _engineConfig.ToolchainPath = toolchain;
            _engineConfig.FastBoot = fastBoot;
            string lang = "pt-BR";
            if (RadioLangEn?.IsChecked == true) lang = "en-US";
            else if (RadioLangEs?.IsChecked == true) lang = "es-ES";
            bool trocouIdioma = lang != _engineConfig.Idioma;
            _engineConfig.Idioma = lang;
            AplicarIaDasConfiguracoes();
            SaveEngineConfig();

            string cfgDir = Path.Combine(Directory.GetCurrentDirectory(), "config");
            if (!Directory.Exists(cfgDir)) Directory.CreateDirectory(cfgDir);
            string iniPath = Path.Combine(cfgDir, "engine_settings.ini");

            File.WriteAllText(iniPath,
                "[EngineSettings]\n" +
                $"Language={lang}\n" +
                $"EmulatorPath={emu}\n" +
                $"BiosPath={bios}\n" +
                $"ToolchainPath={toolchain}\n" +
                $"FastBoot={fastBoot}\n" +
                "EmulatorArgs=-batch \"%s\"\n" +
                $"EngineVersion={Ps1Engine.Core.World.GameFlowCodegen.EngineVersao}\n" /* ENG1: a mesma do versao.h */
            );

            if (SettingsSaveNotice != null)
            {
                SettingsSaveNotice.Text = Idiomas.Traducao.T("✔ Salvo em config.ini, config.json e config/engine_settings.ini") +
                    (trocouIdioma ? " — " + Idiomas.Traducao.T("o idioma novo vale ao abrir o Studio de novo") : "");
            }
            AppendLog($"⚙ Configurações salvas: Idioma={lang}, Emulador={emu}, BIOS={bios}, Toolchain={toolchain}, FastBoot={fastBoot}");
            UpdateStatus("● Configurações salvas com sucesso em config.ini e config.json");
        }
        catch (Exception ex)
        {
            AppendLog($"❌ Erro ao salvar engine_settings.ini: {ex.Message}");
        }

        if (SettingsModalOverlay != null)
        {
            SettingsModalOverlay.IsVisible = false;
        }
    }

    private void CarregarIaNasConfiguracoes()
    {
        if (ModalIaHardwareResumo != null)
            ModalIaHardwareResumo.Text = Core.Producao.IaHardwareDetector.Detectar().Resumo;

        if (ModalIaPerfilCombo != null)
        {
            int idx = Core.Producao.IaHardwareDetector.Perfis.ToList().IndexOf(_engineConfig.IaPerfilHardware);
            ModalIaPerfilCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }

        var usr = new Core.Producao.IaModelosUsuario(IaTools().Root);
        PreencherComboModelo(ModalIaModeloTextoCombo, usr.ListarModelosDisponiveisPorFinalidade(Core.Producao.IaModelosUsuario.FinalidadeTexto), _engineConfig.IaModeloTexto);
        PreencherComboModelo(ModalIaModeloCodigoCombo, usr.ListarModelosDisponiveisPorFinalidade(Core.Producao.IaModelosUsuario.FinalidadeCodigo), _engineConfig.IaModeloCodigo);
        PreencherComboModelo(ModalIaModeloImagemCombo, usr.ListarModelosDisponiveisPorFinalidade(Core.Producao.IaModelosUsuario.FinalidadeImagem), _engineConfig.IaModeloImagem);
    }

    private static void PreencherComboModelo(ComboBox? combo, IReadOnlyList<string> disponiveis, string atual)
    {
        if (combo == null) return;
        var itens = new List<string> { "(Padrão automático)" };
        foreach (string rel in disponiveis) itens.Add(rel);
        if (!string.IsNullOrWhiteSpace(atual) && !itens.Contains(atual, StringComparer.OrdinalIgnoreCase))
            itens.Add(atual);
        combo.ItemsSource = itens;
        int sel = string.IsNullOrWhiteSpace(atual) ? 0 : itens.FindIndex(x => string.Equals(x, atual, StringComparison.OrdinalIgnoreCase));
        combo.SelectedIndex = sel >= 0 ? sel : 0;
    }

    private void AplicarIaDasConfiguracoes()
    {
        if (ModalIaPerfilCombo != null && ModalIaPerfilCombo.SelectedIndex >= 0 && ModalIaPerfilCombo.SelectedIndex < Core.Producao.IaHardwareDetector.Perfis.Count)
            _engineConfig.IaPerfilHardware = Core.Producao.IaHardwareDetector.Perfis[ModalIaPerfilCombo.SelectedIndex];

        static string LerCombo(ComboBox? combo) =>
            combo?.SelectedIndex > 0 && combo.SelectedItem is string s ? s : "";

        _engineConfig.IaModeloTexto = LerCombo(ModalIaModeloTextoCombo);
        _engineConfig.IaModeloCodigo = LerCombo(ModalIaModeloCodigoCombo);
        _engineConfig.IaModeloImagem = LerCombo(ModalIaModeloImagemCombo);
    }

    private void OnOpenIaModulesFromSettingsClick(object? sender, RoutedEventArgs e)
    {
        AplicarIaDasConfiguracoes();
        SaveEngineConfig();
        OnOpenIaModulesClick(sender, e);
    }

    private async void OnBrowseEmulatorPathClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel != null)
            {
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Selecionar Executável do Emulador de PS1",
                    AllowMultiple = false,
                    FileTypeFilter = new List<FilePickerFileType>
                    {
                        new FilePickerFileType("Executáveis (*.exe)") { Patterns = ExePatterns },
                        new FilePickerFileType("Todos os arquivos (*.*)") { Patterns = AllFilesPatterns }
                    }
                });

                if (files.Count > 0)
                {
                    string path = files[0].Path.LocalPath;
                    if (ModalEmulatorPathBox != null) ModalEmulatorPathBox.Text = path;
                    AppendLog($"Emulador selecionado: {path}");
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Procurar Emulador: a janela de seleção falhou ({ex.Message}); use as predefinições ou digite o caminho.");
        }
    }

    private async void OnBrowseBiosPathClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel != null)
            {
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Selecionar Imagem de BIOS do PlayStation 1 (SCPH1001.BIN)",
                    AllowMultiple = false,
                    FileTypeFilter = new List<FilePickerFileType>
                    {
                        new FilePickerFileType("Imagens de BIOS (*.bin;*.rom)") { Patterns = BiosPatterns },
                        new FilePickerFileType("Todos os arquivos (*.*)") { Patterns = AllFilesPatterns }
                    }
                });

                if (files.Count > 0)
                {
                    string path = files[0].Path.LocalPath;
                    if (ModalBiosPathBox != null) ModalBiosPathBox.Text = path;
                    AppendLog($"BIOS selecionada: {path}");
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Procurar BIOS: a janela de seleção falhou ({ex.Message}); digite o caminho no campo de texto.");
        }
    }

    private async void OnBrowseToolchainPathClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel != null)
            {
                var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "Selecionar Diretório da Toolchain PSn00bSDK / mkpsxiso",
                    AllowMultiple = false
                });

                if (folders.Count > 0)
                {
                    string path = folders[0].Path.LocalPath;
                    if (ModalToolchainPathBox != null) ModalToolchainPathBox.Text = path;
                    AppendLog($"Toolchain selecionada: {path}");
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Procurar Toolchain: a janela de seleção falhou ({ex.Message}); digite o caminho da pasta.");
        }
    }

    private void OnPresetDuckstationClick(object? sender, RoutedEventArgs e)
    {
        if (ModalEmulatorPathBox != null) ModalEmulatorPathBox.Text = "duckstation-qt-x64-ReleaseLTCG.exe";
    }

    private void OnPresetMednafenClick(object? sender, RoutedEventArgs e)
    {
        if (ModalEmulatorPathBox != null) ModalEmulatorPathBox.Text = "mednafen.exe";
    }

    private void OnPresetPcsxClick(object? sender, RoutedEventArgs e)
    {
        if (ModalEmulatorPathBox != null) ModalEmulatorPathBox.Text = "pcsx-redux.exe";
    }

    private void OnPresetBizhawkClick(object? sender, RoutedEventArgs e)
    {
        if (ModalEmulatorPathBox != null) ModalEmulatorPathBox.Text = "EmuHawk.exe";
    }

    private void OnAboutClick(object? sender, RoutedEventArgs e)
    {
        if (AboutEngineModalOverlay != null)
        {
            AboutEngineModalOverlay.IsVisible = true;
            AppendLog("ℹ Janela 'Sobre a Engine' aberta (Capacidades e Limites de Silício).");
        }
    }

    private void OnCloseAboutModalClick(object? sender, RoutedEventArgs e)
    {
        if (AboutEngineModalOverlay != null)
        {
            AboutEngineModalOverlay.IsVisible = false;
        }
    }

    private void OnOpenManualClick(object? sender, RoutedEventArgs e)
    {
        new Views.Ps1ManuaisWindow().Show(this);
        AppendLog("📖 Central de Manuais PDF (PS1) aberta.");
    }

    private void OnOpenLiteDiagnosticoClick(object? sender, RoutedEventArgs e)
    {
        new Views.LiteDiagnosticoWindow(ehPs2: false).Show(this);
        AppendLog("🛡 Janela de Diagnóstico & Integridade Lite aberta.");
    }

    #endregion
}
