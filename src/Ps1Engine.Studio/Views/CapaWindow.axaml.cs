using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Producao;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A janela do editor de capa e de manual (ver <see cref="CapaViewModel"/>): só os diálogos de arquivo.</summary>
public partial class CapaWindow : Window
{
    public CapaWindow()
    {
        InitializeComponent();
    }

    public CapaWindow(string pasta, Func<IaOrquestrador?>? ia) : this()
    {
        DataContext = new CapaViewModel(pasta, ia, a => Dispatcher.UIThread.Post(a));
    }

    private CapaViewModel? Vm => DataContext as CapaViewModel;

    private async void OnImagemClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagem para a capa",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm.AdicionarImagem(p);
    }

    private async void OnReservadaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "O seu arquivo para a área reservada (a tarja do console ou o selo)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm.PreencherReservada(p);
    }

    private void OnAbrirNomeClick(object? sender, RoutedEventArgs e) => Vm?.Abrir(Vm.Nome);

    private void OnDocumentoEscolhido(object? sender, SelectionChangedEventArgs e)
    {
        if (Vm != null && sender is ComboBox { SelectedItem: string nome }) Vm.Abrir(nome);
    }
}
