using System.Diagnostics;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Play;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba ▶ Jogar: o jogo dentro do Studio (DuckStation encaixado no Windows, Play/EmulatorHost), a atualização ao vivo
/// (F6), gravar e repetir a partida e os autotestes ao vivo. No padrão MVVM: a tela é Views/PlayPanel.axaml e a regra é
/// o PlayViewModel; aqui só fica a ligação com a janela. Usa a mesma sessão do "🔴 Ao vivo" (MainWindow.AoVivo.cs):
/// o emulador é o _liveEmu, e o F6 é o LiveUpdateAsync. Ver docs/JOGAR_NO_STUDIO.md.
/// </summary>
public partial class MainWindow
{
    private readonly EmulatorLog _playLog = new();
    private DispatcherTimer? _playTimer;

    internal PlayViewModel? PlayVm { get; private set; }

    private void InitPlayTab()
    {
        if (PlayPanelView == null || PlayVm != null) return;
        PlayVm = new PlayViewModel(new PlayActions
        {
            Start = StartPlayAsync,
            Stop = StopLive,
            Update = async () =>
            {
                LiveUpdateResult? u = await LiveUpdateAsync();
                return u == null ? "✖ O jogo não está aberto."
                    : u.Ok ? $"↻ Versão {u.Version}: {u.Changed.Count} arquivo(s); o jogo recarrega a sala em ~0,5 s."
                    : "✖ " + string.Join("; ", u.Problems.Take(3));
            },
            StopRecording = async () =>
            {
                var problems = new List<string>();
                string? t = await Task.Run(() => TapeSession.StopRecording(ProjectContext.ProjectDir, TimeSpan.FromSeconds(20), problems));
                return t ?? "✖ " + string.Join("; ", problems);
            },
            Replay = async () =>
            {
                string dir = ProjectContext.ProjectDir;
                string? tape = TapeSession.Latest(dir), root = RepoRootForTools();
                if (tape == null || root == null) return null;
                return await Task.Run(() => TapeSession.Replay(dir, tape, root, 180, line => Dispatcher.UIThread.Post(() => AppendLog(line))));
            },
            UseAsDemo = () =>
            {
                string dir = ProjectContext.ProjectDir;
                string? tape = TapeSession.Latest(dir);
                if (tape == null) return "✖ Nenhuma fita no projeto: grave uma com ⏺ Gravar partida (a partir da tela de início).";
                var problems = new List<string>();
                string? d = TapeSession.UseAsDemo(dir, tape, problems);
                return d == null ? "✖ " + string.Join("; ", problems)
                    : $"✔ A demonstração é a fita {Path.GetFileName(tape)} (cd/{TapeSession.DemoFile}): o próximo build a leva; o jogo a toca com a tela de início parada.";
            },
            ReadLog = () => _playLog.ReadNew(),
            OpenFile = path =>
            {
                try
                {
                    Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(path);
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    AppendLog("✖ Não deu para abrir " + path + ": " + ex.Message);
                }
            },
        });
        PlayPanelView.DataContext = PlayVm;
        _playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _playTimer.Tick += (_, _) => PlayVm?.Poll();
        _playTimer.Start();
    }

    /// <summary>A pasta do repositório (com tools/verify), subindo da pasta atual e do executável.</summary>
    private static string? RepoRootForTools()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? d = new(start); d != null; d = d.Parent)
            {
                if (File.Exists(Path.Combine(d.FullName, "tools", "verify", "run_game.py"))) return d.FullName;
            }
        }
        return null;
    }

    /// <summary>Compila no modo ao vivo (ou de gravação), abre o DuckStation só com a tela do jogo e a encaixa na aba.</summary>
    private async Task<string?> StartPlayAsync(bool record)
    {
        if (LiveRunning) return "o jogo já está aberto (⏹ Parar primeiro)";
        string dir = ProjectContext.ProjectDir;
        SaveEditorBuffersToProject(out List<string> saveErrors);
        if (saveErrors.Count > 0) return string.Join("; ", saveErrors);
        BuildWorldFromEditors(dir);
        _playLog.SkipToEnd();
        StartLiveTelemetry();
        var problems = new List<string>();
        string emu = SanitizeEmulatorPath(EmulatorPathTextBox?.Text?.Trim() ?? DefaultDuckStationPath);
        string[] extra = NativeWindows.Supported ? ["-nogui"] : [];
        void Log(string line) => Dispatcher.UIThread.Post(() => AppendLog(line));
        Process? p = await Task.Run(() => record
            ? TapeSession.StartRecording(dir, emu, problems, Log, extra)
            : LiveSession.Start(dir, emu, problems, Log, extra));
        if (p == null) return string.Join("; ", problems.Take(3));
        _liveEmu = p;
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            PlayPanelView?.Host.Detach();
            if (_liveEmu == p) StopLive();
            PlayVm?.EmulatorExited();
        });
        RefreshLiveButtons();
        if (NativeWindows.Supported && PlayPanelView != null)
        {
            nint w = await Task.Run(() => NativeWindows.FindMainWindow(p, TimeSpan.FromSeconds(30)));
            if (w == 0 || !PlayPanelView.Host.Attach(w)) AppendLog("⚠ [JOGAR] não deu para encaixar a tela do jogo: ela ficou numa janela própria.");
            else AppendLog("✔ [JOGAR] jogo encaixado na aba ▶ Jogar.");
        }
        return null;
    }
}
