using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Common;

/// <summary>
/// Registro central e seguro de diagnósticos e crashes da Engine/Studio.
/// Grava sempre em %LOCALAPPDATA%\VektorEngineLite\logs\engine_diagnostico.log (rotação acima de 5 MB)
/// e gera crash_YYYYMMDD_HHmmss.txt para eventos críticos.
/// </summary>
public static class DiagnosticoEngine
{
    public const long LimiteLogBytes = 5 * 1024 * 1024;
    private const int MaxEventosMemoria = 100;

    private static readonly object s_lock = new();
    private static readonly List<EventoDiagnosticoEngine> s_eventos = [];
    private static string? s_pastaLogsOverride;

    public static event Action<EventoDiagnosticoEngine>? OnEventoEmitido;

    public static string PastaLogs()
    {
        if (!string.IsNullOrWhiteSpace(s_pastaLogsOverride))
            return s_pastaLogsOverride;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            local = AppContext.BaseDirectory;
        return Path.Combine(local, "VektorEngineLite", "logs");
    }

    /// <summary>Redireciona a pasta de logs (usado em testes automatizados).</summary>
    public static void DefinirPastaLogsParaTeste(string? pasta)
    {
        lock (s_lock)
        {
            s_pastaLogsOverride = pasta;
            if (pasta != null) s_eventos.Clear();
        }
    }

    public static string CaminhoLogPrincipal() => Path.Combine(PastaLogs(), "engine_diagnostico.log");

    public static IReadOnlyList<EventoDiagnosticoEngine> UltimosEventos()
    {
        lock (s_lock) return [.. s_eventos];
    }

    public static void LimparMemoriaParaTeste()
    {
        lock (s_lock) s_eventos.Clear();
    }

    /// <summary>Emite um evento, grava no log principal e, se Crítico, gera um arquivo crash_*.txt.</summary>
    public static string? Emitir(EventoDiagnosticoEngine evento, string modoExecucao = "Studio")
    {
        string? crashPath = null;
        lock (s_lock)
        {
            s_eventos.Add(evento);
            if (s_eventos.Count > MaxEventosMemoria)
                s_eventos.RemoveAt(0);

            try
            {
                string pasta = PastaLogs();
                Directory.CreateDirectory(pasta);
                string logFile = Path.Combine(pasta, "engine_diagnostico.log");
                RotacionarSeNecessario(logFile);
                File.AppendAllText(logFile, FormatarEntrada(evento) + Environment.NewLine, Encoding.UTF8);

                if (evento.Severidade == SeveridadeDiagnostico.Critico)
                {
                    crashPath = Path.Combine(pasta, $"crash_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.txt");
                    File.WriteAllText(crashPath, GerarDumpCrash(evento, modoExecucao), Encoding.UTF8);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Sem permissão ou disco cheio: não derruba o processo durante o registro.
                System.Diagnostics.Trace.TraceWarning($"[DiagnosticoEngine] Falha ao gravar log em disco: {ex.Message}");
                Console.Error.WriteLine($"[VEKTOR-DIAG] {ex.Message}");
            }
        }
        try
        {
            OnEventoEmitido?.Invoke(evento);
        }
        catch (Exception ex)
        {
            // Um assinante de UI falho não pode quebrar a emissão do diagnóstico.
            System.Diagnostics.Trace.TraceWarning($"[DiagnosticoEngine] Assinante de diagnóstico falhou: {ex.Message}");
        }
        return crashPath;
    }

    public static string FormatarEntrada(EventoDiagnosticoEngine ev)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine(ci, $"[{ev.TimestampUtc:yyyy-MM-dd HH:mm:ss 'UTC'}] [{ev.Codigo}] [{ev.Setor}] [{ev.Severidade}] {ev.Titulo}");
        sb.AppendLine(ci, $"  O que falhou: {ev.OQueFalhou}");
        if (!string.IsNullOrWhiteSpace(ev.CaminhoOuAlvo))
            sb.AppendLine(ci, $"  Alvo: {ev.CaminhoOuAlvo}");
        sb.AppendLine(ci, $"  Causa provável: {ev.CausaProvavel}");
        sb.AppendLine(ci, $"  Como resolver: {ev.ComoResolver}");
        if (!string.IsNullOrWhiteSpace(ev.DetalheTecnico))
            sb.AppendLine(ci, $"  Detalhe: {ev.DetalheTecnico}");
        return sb.ToString();
    }

    public static string FormatarRelatorioCompleto(string? modoExecucao = null)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("=== Relatório de Diagnóstico — Vektor Engine ===");
        sb.AppendLine(ci, $"Data UTC: {DateTimeOffset.UtcNow:O}");
        sb.AppendLine(ci, $"Modo: {modoExecucao ?? DetectarModo()}");
        sb.AppendLine(ci, $"BaseDirectory: {AppContext.BaseDirectory}");
        sb.AppendLine(ci, $"SO: {Environment.OSVersion} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})");
        sb.AppendLine(ci, $"PS1ENGINE_LITE_HOME: {Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME") ?? "(vazio)"}");
        sb.AppendLine(ci, $"PS2ENGINE_LITE_HOME: {Environment.GetEnvironmentVariable("PS2ENGINE_LITE_HOME") ?? "(vazio)"}");
        sb.AppendLine(ci, $"PS2DEV: {Environment.GetEnvironmentVariable("PS2DEV") ?? "(vazio)"}");
        sb.AppendLine(ci, $"Pasta de logs: {PastaLogs()}");
        sb.AppendLine();
        foreach (EventoDiagnosticoEngine ev in UltimosEventos().Reverse())
            sb.AppendLine(FormatarEntrada(ev));
        return sb.ToString();
    }

    public static string DetectarModo()
    {
        if (Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1" && Environment.GetEnvironmentVariable("PS2ENGINE_LITE") != "1")
            return "PS1 Lite";
        if (Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1" && Environment.GetEnvironmentVariable("PS1ENGINE_LITE") != "1")
            return "PS2 Lite";
        return "Alpha / Workspace";
    }

    private static string GerarDumpCrash(EventoDiagnosticoEngine ev, string modo)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("=== VEKTOR ENGINE CRASH REPORT ===");
        sb.AppendLine(ci, $"Data UTC: {ev.TimestampUtc:O}");
        sb.AppendLine(ci, $"Modo: {modo}");
        sb.AppendLine(ci, $"BaseDirectory: {AppContext.BaseDirectory}");
        sb.AppendLine(ci, $"SO: {Environment.OSVersion} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})");
        sb.AppendLine(ci, $".NET: {Environment.Version}");
        sb.AppendLine(ci, $"PS1ENGINE_LITE_HOME: {Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME") ?? "(vazio)"}");
        sb.AppendLine(ci, $"PS2ENGINE_LITE_HOME: {Environment.GetEnvironmentVariable("PS2ENGINE_LITE_HOME") ?? "(vazio)"}");
        sb.AppendLine(ci, $"PS2DEV: {Environment.GetEnvironmentVariable("PS2DEV") ?? "(vazio)"}");
        sb.AppendLine();
        sb.AppendLine(FormatarEntrada(ev));
        sb.AppendLine("--- Últimos 20 eventos ---");
        foreach (EventoDiagnosticoEngine ant in s_eventos.TakeLast(20))
            sb.AppendLine(ci, $"[{ant.TimestampUtc:HH:mm:ss}] [{ant.Codigo}] [{ant.Severidade}] {ant.Titulo} — {ant.OQueFalhou}");
        return sb.ToString();
    }

    private static void RotacionarSeNecessario(string logFile)
    {
        if (!File.Exists(logFile)) return;
        if (new FileInfo(logFile).Length < LimiteLogBytes) return;
        string bak = logFile + ".old";
        File.Move(logFile, bak, overwrite: true);
    }
}
