using System;
using Avalonia;
using Ps1Engine.Core.Common;
using Ps1Engine.Studio.Infra;

namespace Ps1Engine.Studio;

public static class Program
{
    /// <summary>
    /// O console dos executáveis de entrada (21/10): o PS1EngineStudio e o PS2EngineStudio põem aqui o deles antes do Main, e a
    /// tela inicial mostra só ele; null = o Ps1Engine.Studio com os dois.
    /// </summary>
    public static Plataforma? Somente { get; set; }

    /// <summary>Identifica as entradas Lite, que desativam apenas recursos que exigem IAs locais ausentes.</summary>
    public static bool ModoLite { get; set; }

    [STAThread]
    public static void Main(string[] args)
    {
        ProjectContext.Initialize(args);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ev = CatalogoErrosEngine.Crash(
                CatalogoErrosEngine.CrashUnhandled,
                "Erro fatal inesperado",
                "Erro fatal inesperado na engine.",
                e.ExceptionObject);
            string? crash = DiagnosticoEngine.Emitir(ev, ModoAtual());
            if (e.IsTerminating)
            {
                AlertaNativoWindows.ExibirErro(
                    $"[{ev.Codigo}] Vektor Engine",
                    $"{ev.OQueFalhou}\n\nRelatório salvo em:\n{crash ?? DiagnosticoEngine.CaminhoLogPrincipal()}\n\n{ev.CausaProvavel}");
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            var ev = CatalogoErrosEngine.Crash(
                CatalogoErrosEngine.CrashTaskNaoObservada,
                "Falha em segundo plano",
                "Uma operação em segundo plano falhou com erro não tratado.",
                e.Exception);
            DiagnosticoEngine.Emitir(ev, ModoAtual());
            e.SetObserved();
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            EventoDiagnosticoEngine ev = CatalogoErrosEngine.BootFatal(ex);
            string? crash = DiagnosticoEngine.Emitir(ev, ModoAtual());
            AlertaNativoWindows.ExibirErro(
                $"[{ev.Codigo}] Vektor Engine",
                $"{ev.OQueFalhou}\n\nRelatório salvo em:\n{crash ?? DiagnosticoEngine.CaminhoLogPrincipal()}\n\nComo corrigir: {ev.ComoResolver}");
            Environment.ExitCode = 1;
        }
    }

    internal static string ModoAtual() =>
        ModoLite ? (Somente == Plataforma.PS2 ? "PS2 Lite" : "PS1 Lite") : "Alpha / Workspace";

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
