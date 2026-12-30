using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio;

/// <summary>
/// Atualização ao vivo (barra do build): "🔴 Ao vivo" compila o jogo no modo ao vivo e abre o DuckStation com o PCDrv
/// ligado na pasta do projeto; "↻ Atualizar (F6)" grava o que está nos editores e manda a sala, as texturas e os scripts
/// para o jogo, que recarrega sem reiniciar. Parar (ou fechar o Studio) devolve a configuração do emulador.
/// Ver docs/ATUALIZACAO_AO_VIVO.md e LiveSession.
/// </summary>
public partial class MainWindow
{
    private Process? _liveEmu;
    private bool _liveBusy;

    internal bool LiveRunning => _liveEmu is { HasExited: false };

    private void InitLive()
    {
        Closed += (_, _) =>
        {
            if (_liveEmu != null) LiveSession.DisablePcDrv();
        };
        RefreshLiveButtons();
    }

    private void RefreshLiveButtons()
    {
        if (LiveToggleButton != null) LiveToggleButton.Content = LiveRunning ? "⏹ Parar ao vivo" : "🔴 Ao vivo";
        if (LiveUpdateButton != null) LiveUpdateButton.IsEnabled = LiveRunning && !_liveBusy;
    }

    private async void OnLiveToggleClick(object? sender, RoutedEventArgs e)
    {
        if (_liveBusy) return;
        if (LiveRunning)
        {
            StopLive();
            return;
        }
        _liveBusy = true;
        RefreshLiveButtons();
        string dir = ProjectContext.ProjectDir;
        string emu = SanitizeEmulatorPath(EmulatorPathTextBox?.Text?.Trim() ?? DefaultDuckStationPath);
        AppendLog("🔴 [AO VIVO] salvando e compilando no modo ao vivo (a 1ª vez limpa os objetos)...");
        try
        {
            SaveEditorBuffersToProject(out List<string> saveErrors);
            if (saveErrors.Count > 0)
            {
                AppendLog("✖ [AO VIVO] " + string.Join("; ", saveErrors));
                return;
            }
            BuildWorldFromEditors(dir);
            var problems = new List<string>();
            StartLiveTelemetry();
            Process? p = await Task.Run(() => LiveSession.Start(dir, emu, problems, line => Dispatcher.UIThread.Post(() => AppendLog(line))));
            if (p == null)
            {
                AppendLog("✖ [AO VIVO] " + string.Join("; ", problems.Take(5)));
                return;
            }
            _liveEmu = p;
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => Dispatcher.UIThread.Post(StopLive);
            AppendLog("✔ [AO VIVO] DuckStation aberto. Mexa na sala e aperte F6 (↻ Atualizar): o jogo recarrega sem reiniciar.");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            AppendLog("✖ [AO VIVO] " + ex.Message);
        }
        finally
        {
            _liveBusy = false;
            RefreshLiveButtons();
        }
    }

    private void StopLive()
    {
        PlayPanelView?.Host.Detach();
        LiveSession.DisablePcDrv();
        if (_liveEmu is { HasExited: false } p)
        {
            try
            {
                p.Kill();
            }
            catch (InvalidOperationException)
            {
                // já fechou
            }
        }
        _liveEmu = null;
        StopLiveTelemetry();
        AppendLog("⏹ [AO VIVO] parado: a configuração do DuckStation voltou; o próximo F5 compila no modo normal.");
        RefreshLiveButtons();
    }

    private void OnLiveUpdateClick(object? sender, RoutedEventArgs? e) => _ = LiveUpdateAsync();

    /// <summary>Grava os editores e manda a versão nova para o jogo. Devolve o resultado (null se não está ao vivo).</summary>
    internal async Task<LiveUpdateResult?> LiveUpdateAsync()
    {
        if (!LiveRunning || _liveBusy) return null;
        _liveBusy = true;
        RefreshLiveButtons();
        try
        {
            string dir = ProjectContext.ProjectDir;
            SaveEditorBuffersToProject(out List<string> saveErrors);
            if (saveErrors.Count > 0)
            {
                AppendLog("✖ [AO VIVO] " + string.Join("; ", saveErrors));
                return null;
            }
            BuildWorldFromEditors(dir);
            LiveUpdateResult u = await Task.Run(() => LiveSession.Update(dir));
            AppendLog(u.Ok
                ? $"↻ [AO VIVO] versão {u.Version}: {u.Changed.Count} arquivo(s) ({string.Join(", ", u.Changed.Take(5))}{(u.Changed.Count > 5 ? "..." : "")}). O jogo recarrega a sala em ~0,5 s."
                : "✖ [AO VIVO] " + string.Join("; ", u.Problems.Take(5)));
            return u;
        }
        finally
        {
            _liveBusy = false;
            RefreshLiveButtons();
        }
    }
}
