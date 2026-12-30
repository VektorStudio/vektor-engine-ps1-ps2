using Avalonia.Controls;
using Avalonia.Input;

namespace Ps1Engine.Studio.Views;

/// <summary>Tela da aba 🎞 Animação do PS2 (PA2); o DataContext é um <see cref="ViewModels.Ps2AnimacaoViewModel"/>.</summary>
public partial class Ps2AnimacaoPanel : UserControl
{
    private ViewModels.Ps2AnimacaoViewModel? _vm;
    private bool _enquadrar = true;

    public Ps2AnimacaoPanel()
    {
        InitializeComponent();
        AnimVista.Ps1Preview = false;
        AnimVista.Dithering = false;
        AnimVista.EixosPs2 = true;
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.PropertyChanged -= OnVm;
            _vm = DataContext as ViewModels.Ps2AnimacaoViewModel;
            if (_vm != null) _vm.PropertyChanged += OnVm;
            Mostrar();
        };
        // os atalhos do Blender, como no PS1 (fora das caixas de texto e de número)
        AddHandler(KeyDownEvent, OnTecla, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>O Viewport da prévia (os testes conferem o que ele mostra).</summary>
    public Viewport3DControl Vista => AnimVista;

    private void OnVm(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModels.Ps2AnimacaoViewModel.PreviaCena)) Mostrar();
        else if (e.PropertyName == nameof(ViewModels.Ps2AnimacaoViewModel.ClipeIndex)) _enquadrar = true;
    }

    private void Mostrar()
    {
        if (_vm == null) return;
        AnimVista.Scene = _vm.PreviaCena;
        if (_enquadrar && _vm.PreviaCena.Objects.Count > 0)
        {
            AnimVista.FrameAll();
            _enquadrar = false;
        }
        AnimVista.InvalidateVisual();
    }

    /// <summary>I, Alt+I, Espaço, ←/→ e Shift+←/→ (devolve se a tecla foi usada; os testes chamam direto).</summary>
    public bool Tecla(Key k, KeyModifiers m)
    {
        if (_vm == null) return false;
        bool shift = m.HasFlag(KeyModifiers.Shift), alt = m.HasFlag(KeyModifiers.Alt);
        switch (k)
        {
            case Key.I when alt: _vm.TirarChave(); return true;
            case Key.I: _vm.InserirChave(); return true;
            case Key.Space: _vm.Tocar(); return true;
            case Key.Left: if (shift) _vm.Inicio(); else _vm.QuadroAnterior(); return true;
            case Key.Right: if (shift) _vm.Fim(); else _vm.QuadroSeguinte(); return true;
            default: return false;
        }
    }

    private void OnTecla(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox or NumericUpDown) return; // o NumericUpDown digita pela TextBox de dentro
        if (Tecla(e.Key, e.KeyModifiers)) e.Handled = true;
    }
}
