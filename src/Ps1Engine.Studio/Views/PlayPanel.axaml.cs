using Avalonia.Controls;

namespace Ps1Engine.Studio.Views;

/// <summary>Tela da aba ▶ Jogar; o DataContext é um <see cref="ViewModels.PlayViewModel"/>.</summary>
public partial class PlayPanel : UserControl
{
    public PlayPanel()
    {
        InitializeComponent();
    }

    /// <summary>Onde a janela do jogo é encaixada.</summary>
    public Play.EmulatorHost Host => this.FindControl<Play.EmulatorHost>("EmulatorHostView")!;
}
