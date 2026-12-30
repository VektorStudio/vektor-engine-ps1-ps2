using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A janela dos saves dos cartões do PC (ver <see cref="SavesViewModel"/>): só os diálogos de arquivo.</summary>
public partial class SavesWindow : Window
{
    public SavesWindow()
    {
        InitializeComponent();
        DataContext = new SavesViewModel();
    }

    private SavesViewModel? Vm => DataContext as SavesViewModel;

    private async void OnAbrirClick(object? sender, RoutedEventArgs e)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "O cartão de memória do emulador",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Cartões de memória") { Patterns = ["*.ps2", "*.mcr", "*.mcd", "*.mc"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm?.Abrir(p);
    }

    private async void OnExportarPsuClick(object? sender, RoutedEventArgs e)
    {
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar o save (.psu)",
            DefaultExtension = "psu",
            FileTypeChoices = [new FilePickerFileType("Save do PS2 (.psu)") { Patterns = ["*.psu"] }],
        });
        if (f?.TryGetLocalPath() is { } p) Vm?.ExportarPsu(p);
    }

    private async void OnImportarPsuClick(object? sender, RoutedEventArgs e)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar um save (.psu)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Save do PS2 (.psu)") { Patterns = ["*.psu"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm?.ImportarPsu(p);
    }
}
