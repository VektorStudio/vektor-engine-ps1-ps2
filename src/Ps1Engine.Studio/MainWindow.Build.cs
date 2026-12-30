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

/// <summary>MainWindow — Build real, pipeline F5, toolchain e ISO (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Build real, salvamento real e telemetria honesta (PLANO_DE_CORRECAO F7/F8)

    /// <summary>Conteúdo de cada arquivo do editor como foi lido do disco (para salvar só o que mudou).</summary>
    private readonly Dictionary<string, string> _editorDiskContent = new(StringComparer.Ordinal);
    private bool _buildRunning;
    private Ps1BuildResult? _lastBuildResult;

    /// <summary>Grava no projeto ativo os arquivos do editor que foram modificados. Retorna quantos foram gravados.</summary>
    private int SaveEditorBuffersToProject(out List<string> errors)
    {
        errors = [];
        if (CodeEditor != null && !string.IsNullOrEmpty(_activeEditorKey))
        {
            _editorFileBuffers[_activeEditorKey] = CodeEditor.Text ?? string.Empty;
        }
        int saved = 0;
        foreach (var kv in _editorFileBuffers.ToList())
        {
            if (!_editorDiskContent.TryGetValue(kv.Key, out string? disk) || disk == kv.Value)
            {
                continue;
            }
            // P07: o arquivo da engine única (o main.c, o assets.c) é gravado em engines/ps1 (vale para todos os jogos)
            string path = Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(ProjectContext.ProjectDir, kv.Key);
            try
            {
                File.WriteAllText(path, kv.Value);
                _editorDiskContent[kv.Key] = kv.Value;
                saved++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{kv.Key}: {ex.Message}");
            }
        }
        return saved;
    }

    private bool _syncingProfile;

    /// <summary>Mostra o perfil do build do projeto (certificacao.json) no seletor ao lado do Compilar.</summary>
    internal void RefreshBuildProfile()
    {
        if (BuildProfileCombo == null) return;
        _syncingProfile = true;
        try
        {
            BuildProfileCombo.ItemsSource = new[] { "Perfil: Desenvolvimento", "Perfil: Certificação", "Perfil: Distribuição" };
            BuildProfileCombo.SelectedIndex = (int)Ps1Certification.ProfileFor(ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            AppendLog("✖ certificacao.json inválido: " + ex.Message);
        }
        finally
        {
            _syncingProfile = false;
        }
    }

    private static readonly (int W, int H)[] ScreenModes = [(256, 240), (320, 240), (368, 240), (512, 240), (640, 240), (512, 480), (640, 480)];

    /// <summary>Mostra a resolução do roteiro no seletor ao lado do perfil.</summary>
    internal void RefreshScreenMode()
    {
        if (ScreenModeCombo == null) return;
        _syncingProfile = true;
        try
        {
            ScreenModeCombo.ItemsSource = ScreenModes.Select(m => $"Tela {m.W}x{m.H}{(m.H == 480 ? " (entrelaçada)" : "")}").ToList();
            ScreenModeCombo.SelectedIndex = Array.IndexOf(ScreenModes, (GameFlow.ScreenWidth, GameFlow.ScreenHeight));
        }
        finally
        {
            _syncingProfile = false;
        }
    }

    private void OnScreenModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingProfile || ScreenModeCombo is not { SelectedIndex: >= 0 } c) return;
        SetScreenMode(ScreenModes[c.SelectedIndex].W, ScreenModes[c.SelectedIndex].H);
    }

    /// <summary>Grava a resolução no roteiro (com a validação dele). O próximo build gera o screen_config.h e refaz a VRAM.</summary>
    internal bool SetScreenMode(int width, int height)
    {
        if (GameFlow.ScreenWidth == width && GameFlow.ScreenHeight == height) return true;
        Ps1Engine.Core.World.GameFlowDef next = GameFlow.Clone();
        next.ScreenWidth = width;
        next.ScreenHeight = height;
        bool ok = SaveGameFlow(next, $"tela {width}x{height}");
        if (ok) AppendLog($"Resolução da tela: {width}x{height}{(height == 480 ? " entrelaçada" : "")} (o F5 aplica; texturas começam em x = {Ps1Engine.Core.World.ScreenMode.TextureAreaX(width)} na VRAM).");
        RefreshScreenMode();
        return ok;
    }

    private void OnBuildProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingProfile || BuildProfileCombo is not { SelectedIndex: >= 0 } c) return;
        SetBuildProfile((BuildProfile)c.SelectedIndex);
    }

    /// <summary>Grava o perfil no certificacao.json do projeto (os orçamentos declarados ficam).</summary>
    internal void SetBuildProfile(BuildProfile profile)
    {
        try
        {
            CertificationFile f = CertificationFile.LoadOrDefault(ProjectContext.ProjectDir);
            if (f.Profile == profile) return;
            f.Profile = profile;
            f.Save(ProjectContext.ProjectDir);
            AppendLog($"Perfil do build: {profile} (certificacao.json).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            AppendLog("✖ Não deu para gravar o perfil: " + ex.Message);
        }
    }

    /// <summary>Compila o projeto ativo de verdade (make all iso) em segundo plano, com a saída do GCC no log.</summary>
    private async System.Threading.Tasks.Task<Ps1BuildResult?> RunRealBuildAsync()
    {
        if (_buildRunning)
        {
            AppendLog("Um build já está em andamento.");
            return null;
        }
        _buildRunning = true;
        try
        {
            string dir = ProjectContext.ProjectDir;
            AppendLog($"⚙ Compilando '{dir}' (make all iso com mipsel-none-elf-gcc)...");
            Ps1BuildResult result = await System.Threading.Tasks.Task.Run(() =>
                Ps1ProjectBuilder.BuildProject(dir, line => Dispatcher.UIThread.Post(() => AppendLog(line))));
            ApplyBuildResultToUi(result);
            return result;
        }
        finally
        {
            _buildRunning = false;
        }
    }

    private void ApplyBuildResultToUi(Ps1BuildResult r)
    {
        int warnings = r.Diagnostics.Count(d => d.Severity == "warning");
        int errors = r.Diagnostics.Count(d => d.Severity == "error");
        if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = !r.Success;
        if (EditorStatusBadge != null)
        {
            EditorStatusBadge.Text = r.Success ? $"✔ Compilado ({warnings} avisos)" : "✖ Falha de Compilação";
            EditorStatusBadge.Foreground = Tema.Pincel(r.Success ? "#A6E3A1" : "#F38BA8");
        }
        if (EditorDiagnosticText != null)
        {
            string cert = r.Certification is { } c
                ? $" Certificação ({c.Profile}): {c.Entries.Count} auditorias, {c.Exceeded} acima do limite (build/certificacao.txt)."
                : string.Empty;
            EditorDiagnosticText.Text = r.Success
                ? $"Compilação OK em {r.DurationMs} ms: MAIN.EXE {r.ExeSizeBytes} B, game.bin {r.BinSizeBytes} B, {warnings} avisos.{cert}"
                : string.Join(Environment.NewLine, r.Errors.Take(8)) + cert;
            EditorDiagnosticText.Foreground = Tema.Pincel(r.Success ? "#A6E3A1" : "#F38BA8");
        }
        if (r.Success)
        {
            _lastBuildResult = r;
            AppendLog($"✔ Build OK em {r.DurationMs} ms: {r.ExePath} ({r.ExeSizeBytes} B), {r.BinPath} ({r.BinSizeBytes} B), {warnings} avisos.");
            AppendLog($"📊 Memória (do output.map real): .text={r.TextBytes} B .rodata={r.RodataBytes} B .data={r.DataBytes} B .bss={r.BssBytes} B, total {r.TotalRamUsedBytes / 1024U} KB de {Ps1ProjectBuilder.Ps1UsableRamBytes / 1024U} KB.");
            ShowTelemetryFromBuild();
            InitProjectTree();
        }
        else
        {
            AppendLog($"✖ Build falhou ({errors} erros de compilação):");
            foreach (string e in r.Errors.Take(20)) AppendLog($"   {e}");
        }
    }

    /// <summary>Telemetria: só mostra dados reais (os do último build). Não há conexão de telemetria com o emulador.</summary>
    private void ShowTelemetryFromBuild()
    {
        const string offline = "— sem conexão com o emulador";
        if (TelemetryCpuText != null) TelemetryCpuText.Text = offline;
        if (TelemetryGpuText != null) TelemetryGpuText.Text = offline;
        if (TelemetrySpuText != null) TelemetrySpuText.Text = offline;
        if (TelemetryVramText != null) TelemetryVramText.Text = offline;
        if (TelemetryFpsText != null) TelemetryFpsText.Text = offline;
        Ps1BuildResult? r = _lastBuildResult;
        if (StatusBarRamText != null)
        {
            StatusBarRamText.Text = r == null ? "RAM: — (compile o projeto)" : $"RAM: {r.TotalRamUsedBytes / 1024U} KB / {Ps1ProjectBuilder.Ps1UsableRamBytes / 1024U} KB (build)";
        }
        if (TelemetryRamText != null)
        {
            TelemetryRamText.Text = r == null ? "— compile o projeto" : $"{r.TotalRamUsedBytes / 1024U} KB / {Ps1ProjectBuilder.Ps1UsableRamBytes / 1024U} KB (último build)";
        }
        if (TelemetryDramText != null)
        {
            TelemetryDramText.Text = r == null ? "— compile o projeto" : $"{r.ScratchpadBytes} B / 1024 B scratchpad (último build)";
        }
        AtualizarGraficosOrcamento(); // DSU8 parte d: o último build e a sala aberta nos gráficos
    }

    private void SetPipelineStatus(int step, int total, string text)
    {
        long ms = _buildPipelineStopwatch.ElapsedMilliseconds;
        if (BuildPipelineProgressBar != null)
        {
            BuildPipelineProgressBar.Foreground = Tema.Pincel("#F9E2AF");
            BuildPipelineProgressBar.Value = (step - 1) * 100.0 / total;
        }
        if (BuildPipelineTimerText != null) BuildPipelineTimerText.Text = $"{ms} ms";
        if (BuildPipelineStatusText != null)
        {
            BuildPipelineStatusText.Text = $"Passo {step}/{total}: {text}";
            BuildPipelineStatusText.Foreground = Tema.Pincel("#BAC2DE");
        }
        // DSU3 (17/11): o progresso também no rodapé, de qualquer etapa (sem balão a cada passo)
        if (GlobalStatusText != null)
        {
            GlobalStatusText.Text = $"⏳ ▶ Jogar: passo {step} de {total}: {text}";
            GlobalStatusText.Foreground = Tema.Pincel(Tema.Amarelo);
        }
        AppendLog($"[{step}/{total}] {text}");
    }

    #endregion

    #region Pipeline Integrado de Build em 1-Clique (Capítulo 3 - SDD)

    private readonly Stopwatch _buildPipelineStopwatch = new();

    private void OnMainWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            e.Handled = true;
            OnBuildAndRunClick(null, null);
        }
        else if (e.Key == Key.F6)
        {
            e.Handled = true;
            OnLiveUpdateClick(null, null);
        }
        else if (e.Key == Key.F7)
        {
            e.Handled = true;
            OnOpenPhysicsManifoldsClick(null, null);
        }
        else if (e.Key == Key.F8)
        {
            e.Handled = true;
            OnOpenBlock2SiliconClick(null, null);
        }
        else if (e.Key == Key.F9)
        {
            e.Handled = true;
            OnOpenBlock3SiliconClick(null, null);
        }
        else if (e.Key == Key.F10)
        {
            e.Handled = true;
            OnOpenBlock4SiliconClick(null, null);
        }
    }

    /// <summary>
    /// Build &amp; Run (F5): salva, gera grafo de salas, prepara assets do CD, compila de verdade e abre no emulador.
    /// Para no primeiro erro. A mensagem de sucesso só aparece se todos os passos funcionarem.
    /// </summary>
    private async void OnBuildAndRunClick(object? sender, RoutedEventArgs? e) => await RunBuildAndRunAsync();

    internal async System.Threading.Tasks.Task RunBuildAndRunAsync((uint RoomId, float[] Pos)? spawnOverride = null)
    {
        if (_buildRunning)
        {
            AppendLog("Um build já está em andamento.");
            return;
        }
        const int total = 5;
        string dir = ProjectContext.ProjectDir;
        _buildPipelineStopwatch.Restart();
        AppendLog($"🚀 [BUILD & RUN] Projeto: {dir}");

        SetPipelineStatus(1, total, "Salvando arquivos modificados do editor...");
        int saved = SaveEditorBuffersToProject(out List<string> saveErrors);
        if (saveErrors.Count > 0)
        {
            AbortBuildPipeline(1, "falha ao salvar: " + string.Join("; ", saveErrors));
            return;
        }
        AppendLog($"   {saved} arquivo(s) gravado(s).");

        SetPipelineStatus(2, total, "Gerando o mundo (salas do Viewport, portais, câmeras)...");
        string flowPath = Ps1Engine.Core.World.GameFlowDef.PathIn(dir);
        bool hadFlow = spawnOverride != null && File.Exists(flowPath);
        string? origFlowJson = hadFlow ? File.ReadAllText(flowPath) : null;
        try
        {
            if (spawnOverride is { } ov)
            {
                Ps1Engine.Core.World.GameFlowDef temp = GameFlow.Clone();
                temp.StartRoom = ov.RoomId;
                temp.StartPosition = [Math.Clamp(ov.Pos[0], -30f, 30f), Math.Clamp(ov.Pos[1], -30f, 30f), Math.Clamp(ov.Pos[2], -30f, 30f)];
                temp.Save(dir);
                AppendLog($"   📍 Testar daqui: sala {temp.StartRoom}, ponto ({temp.StartPosition[0]:0.##}; {temp.StartPosition[1]:0.##}; {temp.StartPosition[2]:0.##}) m.");
            }
            var world = BuildWorldFromEditors(dir);
            if (world is { Ok: false })
            {
                AbortBuildPipeline(2, string.Join("; ", world.Problems));
                return;
            }
            AppendLog("   " + (world?.Code.Message ?? "Projeto sem rooms.json: mundo não gerado."));
            if (!BuildCharacters())
            {
                AbortBuildPipeline(2, "personagens com problema (ver log)");
                return;
            }
            if (!BuildGameHud())
            {
                AbortBuildPipeline(2, "barra de vida com problema (ver log)");
                return;
            }
            if (!BuildGameControls())
            {
                AbortBuildPipeline(2, "controles com problema (ver log)");
                return;
            }
            if (!BuildGameSounds())
            {
                AbortBuildPipeline(2, "sons com problema (ver log)");
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            AbortBuildPipeline(2, ex.Message);
            return;
        }
        finally
        {
            if (spawnOverride != null)
            {
                if (hadFlow && origFlowJson != null) File.WriteAllText(flowPath, origFlowJson);
                else if (!hadFlow && File.Exists(flowPath)) File.Delete(flowPath);
                _flowProject = null;
            }
        }

        SetPipelineStatus(3, total, "Validando assets e copiando para cd/ASSETS...");
        // os sprites 2D (assets/sprites) -> assets/textures/spr_NN.tim e src/sprites_data.c (antes da cópia para o CD)
        if (Ps1Engine.Core.Build.AtualizarEngine.TemModuloPs1(dir, "sprite3d.c")) // P07: no projeto ou na engine única
        {
            var avisos = new List<string>();
            int sprites = Ps1Engine.Core.Sprites.Ps1Sprites.Gerar(dir, avisos);
            foreach (string a in avisos) AppendLog("Sprites: " + a);
            AppendLog($"Sprites 2D: {sprites} atlas.");
        }
        var staged = Ps1Engine.Core.Assets.AssetCdStager.Stage(dir);
        if (!staged.Success)
        {
            AbortBuildPipeline(3, string.Join("; ", staged.Errors));
            return;
        }
        AppendLog($"   {staged.Staged.Count} asset(s) no CD; caminhos em include/assets_cd_paths.h.");

        SetPipelineStatus(4, total, "Compilando (make all iso)...");
        Ps1BuildResult? build = await RunRealBuildAsync();
        if (build == null || !build.Success)
        {
            AbortBuildPipeline(4, build == null ? "build já em andamento" : string.Join("; ", build.Errors.Take(3)));
            return;
        }

        SetPipelineStatus(5, total, "Abrindo a imagem compilada no emulador...");
        OnLaunchEmulatorClick(null, new RoutedEventArgs());
        _buildPipelineStopwatch.Stop();
        long totalMs = _buildPipelineStopwatch.ElapsedMilliseconds;
        if (BuildPipelineProgressBar != null)
        {
            BuildPipelineProgressBar.Value = 100;
            BuildPipelineProgressBar.Foreground = Tema.Pincel("#A6E3A1");
        }
        if (BuildPipelineTimerText != null) BuildPipelineTimerText.Text = $"{totalMs} ms";
        if (BuildPipelineStatusText != null)
        {
            BuildPipelineStatusText.Text = $"✔ Jogar (F5) concluído em {totalMs} ms.";
            BuildPipelineStatusText.Foreground = Tema.Pincel("#A6E3A1");
        }
        AppendLog($"🎉 [BUILD & RUN] Concluído em {totalMs} ms.");
        UpdateStatus($"✔ Jogar (F5) concluído em {totalMs} ms");
    }

    private void AbortBuildPipeline(int step, string errorMessage)
    {
        _buildPipelineStopwatch.Stop();
        long totalMs = _buildPipelineStopwatch.ElapsedMilliseconds;
        if (BuildPipelineProgressBar != null) BuildPipelineProgressBar.Foreground = Tema.Pincel("#F38BA8");
        if (BuildPipelineStatusText != null)
        {
            BuildPipelineStatusText.Text = $"✖ Pipeline abortado no passo {step}: {errorMessage}";
            BuildPipelineStatusText.Foreground = Tema.Pincel("#F38BA8");
        }
        if (BuildPipelineTimerText != null) BuildPipelineTimerText.Text = $"{totalMs} ms";
        AppendLog($"✖ [JOGAR F5] Abortado no passo {step} após {totalMs} ms: {errorMessage}");
        // DSU3 (17/11): o aviso diz o que deu errado (a 1ª linha do erro) e o que fazer, em vez de só "falhou no passo 4"
        UpdateStatus(TextoDaFalha(step, errorMessage));
    }

    /// <summary>O aviso da falha do ▶ Jogar: o passo em palavras, a primeira linha do erro e o que fazer.</summary>
    internal static string TextoDaFalha(int passo, string erro)
    {
        string nome = passo switch
        {
            1 => "ao salvar os arquivos",
            2 => "ao montar o mundo (salas, portais, personagens, sons)",
            3 => "ao preparar os assets do CD",
            4 => "ao compilar o jogo",
            5 => "ao abrir o emulador",
            _ => $"no passo {passo}",
        };
        string primeira = (erro ?? "").Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        if (primeira.Length > 120) primeira = primeira[..120] + "…";
        string dica = passo switch
        {
            4 => "Abra o registro, corrija a linha indicada no Editor C/C++ e aperte F5 de novo.",
            2 => "Abra o registro: ele diz qual sala, personagem ou som está com problema.",
            5 => "Confira o emulador e a BIOS em Projeto › Configurações.",
            _ => "Abra o registro para ver o erro inteiro.",
        };
        return $"✖ O ▶ Jogar parou {nome}: {primeira}. {dica}";
    }

    #endregion

    #region Gerenciador de Dependências e Toolchain (Capítulo 2)

    private async void OnDownloadDependenciesClick(object? sender, RoutedEventArgs e)
    {
        // Não baixa nada (antes era uma animação que dizia "100% integrados"). Verifica o que existe de verdade.
        AppendLog("🔎 Verificando a toolchain do PS1 (executando cada ferramenta)...");
        Ps1ToolchainReport r = await System.Threading.Tasks.Task.Run(() => new ToolchainManager(ProjectContext.WorkspaceRoot).CheckPs1());
        int ok = r.All.Count(t => t.Ok);
        foreach (ToolInfo t in r.All)
        {
            AppendLog(t.Ok ? $"   ✔ {t.Name} {t.Version}: {t.Path}" : $"   ✖ {t.Name}: {t.Problem}");
        }
        if (DepProgressBar != null) DepProgressBar.Value = ok * 100.0 / 4;
        if (DepProgressPct != null) DepProgressPct.Text = $"{ok}/4";
        if (DepStatusText != null)
        {
            DepStatusText.Text = r.Ready ? "✔ Toolchain do PS1 completa."
                : "Faltando: " + string.Join(", ", r.All.Where(t => !t.Ok).Select(t => t.Name)) + " (ver docs/MANUAL_DE_USO.md, seção 1)";
        }
    }

    #endregion

    #region Masterizador ISO (2352 Bytes/Setor Mode 2 Form 1 - Capítulo 4)

    private async void OnBuildIso2352Click(object? sender, RoutedEventArgs e)
    {
        AppendLog("💿 Gerando a imagem de CD: compila o projeto e masteriza a pasta cd/ (tools/cdrom_master.py)...");
        Ps1BuildResult? r = await RunRealBuildAsync();
        if (r != null && r.Success)
        {
            AppendLog($"✔ Imagem ISO9660 gerada: {r.BinPath} ({r.BinSizeBytes} B) + {r.CuePath}");
        }
    }

    #endregion
}
