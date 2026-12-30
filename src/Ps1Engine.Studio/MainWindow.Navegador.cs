using Avalonia.Interactivity;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

public partial class MainWindow
{
    /// <summary>Ferramentas → Janela web (17/11/2026): uma página dentro do Studio, sem navegador de fora.</summary>
    private void OnOpenNavegadorClick(object? sender, RoutedEventArgs e)
    {
        new NavegadorWindow("https://threejs.org/examples/").Show(this);
        UpdateStatus("🌐 Janela web aberta (ferramenta do PC, não é a prévia do console).", "#89DCEB");
    }

    /// <summary>Editar → Parâmetros (CP2, 28/11/2026): a aba do jogo e a da sala, no parametros.json.</summary>
    private void OnParametrosClick(object? sender, RoutedEventArgs e) => new ParametrosWindow(ProjectContext.ProjectDir).Show(this);

    /// <summary>Editar → A linguagem do código do jogo (CP6, 28/11/2026): as opções reais do PS1, o C++ só com a prova do g++.</summary>
    private void OnLinguagensClick(object? sender, RoutedEventArgs e) =>
        new LinguagensWindow(RepoRoot() ?? Directory.GetCurrentDirectory(), ProjectContext.ProjectDir, ps2: false, modoLite: Program.ModoLite).Show(this);

    /// <summary>Editar → O traçado da pista (KC2, 28/11/2026): a curva, a prévia e a malha do kit de corrida.</summary>
    private void OnPistaClick(object? sender, RoutedEventArgs e) => new PistaWindow(ProjectContext.ProjectDir).Show(this);

    /// <summary>Ferramentas → Criação autônoma (AG4, 28/11/2026): o Claude Code sem janela, no projeto aberto.</summary>
    private void OnOpenCriacaoAutonomaClick(object? sender, RoutedEventArgs e)
    {
        if (Program.ModoLite)
        {
            UpdateStatus("Criação autônoma por IA está disponível somente na edição Alpha.", "#F9E2AF");
            return;
        }
        new CriacaoAutonomaWindow(RepoRoot() ?? Directory.GetCurrentDirectory(), ProjectContext.ProjectDir).Show(this);
    }
}
