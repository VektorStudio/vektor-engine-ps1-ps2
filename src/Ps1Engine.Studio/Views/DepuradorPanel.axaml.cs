using Avalonia.Controls;
using Avalonia.Threading;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Tela da aba 🐞 Depurador; o DataContext é um <see cref="DepuradorViewModel"/>. Aqui só o relógio que, com o jogo
/// rodando, olha se ele parou num ponto de parada.
/// </summary>
public partial class DepuradorPanel : UserControl
{
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(150) };

    public DepuradorPanel()
    {
        InitializeComponent();
        _relogio.Tick += (_, _) => (DataContext as DepuradorViewModel)?.VerParada();
        AttachedToVisualTree += (_, _) => _relogio.Start();
        DetachedFromVisualTree += (_, _) => _relogio.Stop();
    }
}
