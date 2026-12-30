using Avalonia.Controls;
using Avalonia.Interactivity;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A aba 🎬 Diretor do PS2: os créditos, o trecho Lua que os chama e o menu antes do jogo.</summary>
public partial class Ps2DiretorPanel : UserControl
{
    public Ps2DiretorPanel() => InitializeComponent();

    private async void OnCopiarClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not Ps2DiretorViewModel vm) return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } cb)
        {
            vm.Status = "✖ A área de transferência não está disponível.";
            return;
        }
        await cb.SetTextAsync(vm.ExemploLua);
        vm.Status = "📋 Trecho copiado: cole no scripts/jogo.lua (vale no próximo Compilar).";
    }
}
