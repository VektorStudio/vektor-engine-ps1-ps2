using Avalonia.Controls;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// A telemetria ao vivo (22/10): com o jogo aberto (aba ▶ Jogar ou o botão do emulador), os painéis CPU, GPU, RAM e FPS de
/// baixo mostram os números que o jogo manda pelo TTY (<see cref="TelemetriaAoVivo"/>, lidos do log do DuckStation por um
/// <see cref="EmulatorLog"/> só desta tela). O que o jogo não manda (SPU, VRAM) fica escrito, sem número inventado.
/// </summary>
public partial class MainWindow
{
    private EmulatorLog? _telemetriaLog;
    private TelemetriaAoVivo? _telemetria;
    private DispatcherTimer? _telemetriaTimer;
    private readonly System.Diagnostics.Stopwatch _telemetriaRelogio = new();

    /// <summary>A telemetria do jogo aberto agora (os testes olham); null com o jogo fechado.</summary>
    internal TelemetriaAoVivo? Telemetria => _telemetria;

    /// <summary>Começa a ler o TTY do jogo do fim do log de agora (chamar logo antes de abrir o emulador).</summary>
    internal void StartLiveTelemetry(string? logPath = null)
    {
        _telemetriaLog = new EmulatorLog(logPath);
        _telemetriaLog.SkipToEnd();
        _telemetria = new TelemetriaAoVivo();
        _telemetriaRelogio.Restart();
        if (_telemetriaTimer == null)
        {
            _telemetriaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _telemetriaTimer.Tick += (_, _) => PollLiveTelemetry();
        }
        _telemetriaTimer.Start();
        ShowLiveTelemetry();
    }

    internal void StopLiveTelemetry()
    {
        _telemetriaTimer?.Stop();
        _telemetriaLog = null;
        _telemetria = null;
        ShowTelemetryFromBuild();
    }

    /// <summary>Lê as linhas novas do log e atualiza os painéis.</summary>
    internal void PollLiveTelemetry()
    {
        if (_telemetriaLog == null || _telemetria == null) return;
        bool mudou = false;
        TimeSpan agora = _telemetriaRelogio.Elapsed;
        foreach (string l in _telemetriaLog.ReadNew()) mudou |= _telemetria.Ler(l, agora);
        if (mudou) ShowLiveTelemetry();
    }

    private void ShowLiveTelemetry()
    {
        if (_telemetria is not { } t) return;
        if (TelemetryCpuText != null) TelemetryCpuText.Text = t.TextoCpu();
        if (TelemetryGpuText != null) TelemetryGpuText.Text = t.TextoGpu();
        if (TelemetryFpsText != null) TelemetryFpsText.Text = t.TextoFps();
        if (TelemetrySpuText != null) TelemetrySpuText.Text = "— o jogo não manda";
        if (TelemetryVramText != null) TelemetryVramText.Text = "— o jogo não manda";
        if (TelemetryRamText != null)
        {
            string build = _lastBuildResult is { } r ? $"{r.TotalRamUsedBytes / 1024U} KB (build)" : "";
            TelemetryRamText.Text = t.TextoPilha() is { } p ? (build.Length > 0 ? build + " · " + p : p) : (build.Length > 0 ? build : "— esperando o jogo");
        }
        if (TelemetryCpuText != null) ToolTip.SetTip(TelemetryCpuText, t.TextoPartes() is { Length: > 0 } partes ? "Linhas por parte: " + partes : null);
        AtualizarGraficosOrcamento();
    }

    /// <summary>
    /// DSU8 parte d: os 7 gráficos de orçamento (Testar e lançar › Jogar) e a linha da barra de status. Com o jogo aberto, as
    /// últimas medidas que ele manda pelo TTY; com ele fechado, o que existe de verdade: o último build (RAM, scratchpad) e
    /// a sala aberta no Viewport (polígonos). O resto diz que não tem medida e por quê, sem número de enfeite.
    /// </summary>
    internal void AtualizarGraficosOrcamento()
    {
        int fps = GameFlow.FramesPerSecond;
        int linhas = GameFlowDef.LinesBudget(fps);
        // regra 16: 30 fixos, até 26 nas quedas; a 60, o próprio alvo
        double fpsMinimo = fps == 30 ? 26 : fps;
        string rotuloFps = fps == 30 ? "mínimo 26" : $"alvo {fps}";
        TelemetriaAoVivo? t = _telemetria is { TemDados: true } vivo ? vivo : null;
        Ps1BuildResult? r = _lastBuildResult;

        if (t != null)
        {
            GraficoCpu?.Mostrar([.. t.HistoricoCpu.Select(v => (double)v)], linhas, $"{linhas} linhas ({fps} fps)", "jogo aberto");
            GraficoGpu?.Mostrar([.. t.HistoricoTri.Select(v => (double)v)], Ps1Budget.PoligonosLimite, $"{Ps1Budget.PoligonosLimite} tri", "jogo aberto");
            GraficoFps?.Mostrar([.. t.HistoricoFps], fpsMinimo, rotuloFps, "jogo aberto", maiorMelhor: true);
        }
        else
        {
            string motivo = _telemetria != null ? "esperando o jogo" : "abra o jogo";
            GraficoCpu?.SemMedida(motivo, linhas, $"{linhas} linhas ({fps} fps)");
            int poligonos = VpMedidorPoligonos?.Poligonos ?? -1;
            if (poligonos >= 0) GraficoGpu?.Mostrar([poligonos], Ps1Budget.PoligonosLimite, $"{Ps1Budget.PoligonosLimite} tri", "sala aberta");
            else GraficoGpu?.SemMedida(motivo, Ps1Budget.PoligonosLimite, $"{Ps1Budget.PoligonosLimite} tri");
            GraficoFps?.SemMedida(motivo, fpsMinimo, rotuloFps);
        }
        GraficoSpu?.SemMedida("o jogo não manda");
        GraficoVram?.SemMedida("o jogo não manda");
        double ramKb = Ps1ProjectBuilder.Ps1UsableRamBytes / 1024.0;
        if (r != null)
        {
            GraficoRam?.Mostrar([r.TotalRamUsedBytes / 1024.0], ramKb, $"{ramKb:0} KB", "último build");
            GraficoDram?.Mostrar([r.ScratchpadBytes], 1024, "1024 B", "último build");
        }
        else
        {
            GraficoRam?.SemMedida("compile o projeto", ramKb, $"{ramKb:0} KB");
            GraficoDram?.SemMedida("compile o projeto", 1024, "1024 B");
        }

        // a barra de status: o pior estado entre CPU, GPU e FPS, em palavras
        if (StatusBarOrcamento != null)
        {
            if (t == null) StatusBarOrcamento.Content = "📊 orçamento: " + (_telemetria != null ? "esperando o jogo" : "abra o jogo");
            else
            {
                Views.GraficoOrcamento?[] g = [GraficoCpu, GraficoGpu, GraficoFps];
                Views.EstadoOrcamento pior = g.Where(x => x != null).Select(x => x!.Estado).DefaultIfEmpty(Views.EstadoOrcamento.SemDados).Max();
                string estado = pior switch
                {
                    Views.EstadoOrcamento.Passou => "✖ passou",
                    Views.EstadoOrcamento.Perto => "⚠ perto",
                    Views.EstadoOrcamento.Dentro => "✔ dentro",
                    _ => "—",
                };
                string fpsTxt = t.FpsMedido is { } f ? $" · {f:0} fps" : "";
                StatusBarOrcamento.Content = $"📊 {estado} · CPU {t.CpuLinhas}/{linhas} linhas{fpsTxt}";
            }
        }
    }

    private void OnStatusBarOrcamentoClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => AbrirAba(PlayTab);
}
