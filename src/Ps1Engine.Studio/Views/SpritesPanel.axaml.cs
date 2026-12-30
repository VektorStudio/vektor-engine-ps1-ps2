using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Tela da aba 🎭 Sprites; o DataContext é um <see cref="SpritesViewModel"/>. Aqui só ficam os diálogos de arquivo, o
/// temporizador da animação e a janela do editor de pixel art.
/// </summary>
public partial class SpritesPanel : UserControl
{
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(125) };

    public SpritesPanel()
    {
        InitializeComponent();
        _relogio.Tick += (_, _) =>
        {
            if (DataContext is not SpritesViewModel vm) return;
            _relogio.Interval = TimeSpan.FromMilliseconds(vm.Fps > 0 ? 1000.0 / vm.Fps : 500);
            if (vm.Fps > 0) vm.PassoPrevia();
        };
        AttachedToVisualTree += (_, _) => _relogio.Start();
        DetachedFromVisualTree += (_, _) => _relogio.Stop();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SpritesViewModel vm) vm.PedirPixelArt += AbrirPixelArt;
        };
    }

    private SpritesViewModel? Vm => DataContext as SpritesViewModel;

    /// <summary>A última janela do editor aberta por esta aba (os testes olham).</summary>
    public PixelArtWindow? UltimoEditor { get; private set; }

    private void AbrirPixelArt(PixelArtViewModel vm)
    {
        UltimoEditor = new PixelArtWindow(vm);
        if (TopLevel.GetTopLevel(this) is Window dono) UltimoEditor.Show(dono);
        else UltimoEditor.Show();
    }

    private void OnQuadroDuploClique(object? sender, TappedEventArgs e) => Vm?.Desenhar();

    private async void OnImagensClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagens para os quadros do sprite",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.bmp", "*.jpg", "*.jpeg"] }],
        });
        var caminhos = arquivos.Select(a => a.TryGetLocalPath()).OfType<string>().ToList();
        if (caminhos.Count > 0) Vm?.AdicionarImagens(caminhos);
    }

    private async void OnModeloClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Um modelo 3D com esqueleto e animações (.glb)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("glTF binário") { Patterns = ["*.glb"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm?.GerarDeModelo(p);
    }

    private async void OnFolhaClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Folha de sprites (vários quadros numa imagem)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.bmp", "*.jpg", "*.jpeg"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm?.FatiarFolha(p);
    }
}
