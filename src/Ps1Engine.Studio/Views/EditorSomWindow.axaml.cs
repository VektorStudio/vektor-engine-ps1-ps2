using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A janela do editor de som (ver <see cref="EditorSomViewModel"/>): a onda, o diálogo do WAV, o tempo da gravação e o
/// tocador do Windows (o mesmo das vozes). O resto é do ViewModel.
/// </summary>
public partial class EditorSomWindow : Window
{
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public EditorSomWindow() : this(new EditorSomViewModel(Path.GetTempPath()))
    {
    }

    public EditorSomWindow(EditorSomViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Onda.Vm = vm;
        vm.Tocar += wav =>
        {
            if (wav != null) MainWindow.TocarWav(wav);
            else MainWindow.PararSom();
        };
        _relogio.Tick += (_, _) =>
        {
            if (vm.Gravando) GravandoText.Text = $"🔴 {vm.SegundosGravando:0.0} s";
        };
        _relogio.Start();
        Closed += (_, _) =>
        {
            _relogio.Stop();
            vm.Dispose();
        };
    }

    private async void OnAbrirClick(object? sender, RoutedEventArgs e)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Um som (WAV de 16 bits)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("WAV") { Patterns = ["*.wav"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p && DataContext is EditorSomViewModel vm) vm.Abrir(p);
    }

    /// <summary>VZ3: a cadeia de agora em todos os WAV de uma pasta (gravados em com_cadeia/ dentro dela).</summary>
    private async void OnLoteClick(object? sender, RoutedEventArgs e)
    {
        var pastas = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "A pasta dos WAV para a cadeia", AllowMultiple = false });
        if (pastas.Count > 0 && pastas[0].TryGetLocalPath() is { } p && DataContext is EditorSomViewModel vm) vm.AplicarEmLote(p);
    }
}
