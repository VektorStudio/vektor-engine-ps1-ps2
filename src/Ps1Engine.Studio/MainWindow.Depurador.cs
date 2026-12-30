using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 🐞 Depurador (item 8, 23/10): pausar o jogo, registradores, memória e pontos de parada pelo servidor GDB do
/// DuckStation. A tela é Views/DepuradorPanel.axaml e a regra é o DepuradorViewModel; aqui só a ligação com a janela.
/// </summary>
public partial class MainWindow
{
    internal DepuradorViewModel? DepuradorVm { get; private set; }

    private void InitDepuradorTab()
    {
        if (DepuradorHost == null || DepuradorVm != null) return;
        DepuradorVm = new DepuradorViewModel(() => ProjectContext.ProjectDir);
        DepuradorHost.Child = new DepuradorPanel { DataContext = DepuradorVm };
        Closed += (_, _) => DepuradorVm?.Dispose();
    }
}
