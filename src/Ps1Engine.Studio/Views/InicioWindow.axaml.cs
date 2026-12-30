using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A tela inicial (ver <see cref="InicioViewModel"/>): só o diálogo de pasta.</summary>
public partial class InicioWindow : Window
{
    public InicioWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (Vm != null) AppCelularView.Iniciar(Vm.Raiz);
        };
    }

    public InicioViewModel? Vm => DataContext as InicioViewModel;

    private void OnAparenciaClick(object? sender, RoutedEventArgs e) => JanelaViva.AbrirAparencia(this);

    private void OnDependenciasClick(object? sender, RoutedEventArgs e)
    {
        bool ehPs2 = Program.Somente == Ps1Engine.Core.Common.Plataforma.PS2;
        new LiteDiagnosticoWindow(ehPs2: ehPs2, raiz: Vm?.Raiz).Show(this);
    }

    private async void OnAbrirClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var pastas = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Abrir um projeto (PS1 ou PS2)" });
        if (pastas.Count > 0 && pastas[0].TryGetLocalPath() is { } p) Vm.AbrirPasta(p);
    }
}
