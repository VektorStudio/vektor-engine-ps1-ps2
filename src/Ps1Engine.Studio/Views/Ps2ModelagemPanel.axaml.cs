using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A aba 🧱 Modelagem 3D (ver <see cref="Ps2ModelagemViewModel"/>): os diálogos de arquivo e o print do mapa.</summary>
public partial class Ps2ModelagemPanel : UserControl
{
    public Ps2ModelagemPanel()
    {
        InitializeComponent();
    }

    private Ps2ModelagemViewModel? Vm => DataContext as Ps2ModelagemViewModel;

    private async Task<string?> Escolher(string titulo, string tipo, params string[] padroes)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var r = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = titulo,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(tipo) { Patterns = padroes }],
        });
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    private async void OnOsmClick(object? sender, RoutedEventArgs e)
    {
        if (await Escolher("O recorte do OpenStreetMap", "OpenStreetMap (.osm)", "*.osm", "*.xml") is { } p) Vm?.ImportarOsm(p);
    }

    private async void OnRelevoClick(object? sender, RoutedEventArgs e)
    {
        if (await Escolher("O relevo (GeoTIFF)", "GeoTIFF", "*.tif", "*.tiff") is { } p) Vm?.ImportarRelevo(p);
    }

    private async void OnPlantaClick(object? sender, RoutedEventArgs e)
    {
        if (await Escolher("A imagem da planta baixa", "Imagens", "*.png", "*.jpg", "*.jpeg", "*.bmp") is { } p) Vm?.ImportarPlanta(p);
    }

    private async void OnNuvemClick(object? sender, RoutedEventArgs e)
    {
        if (await Escolher("A nuvem de pontos", "Nuvem de pontos", "*.ply", "*.xyz", "*.txt") is { } p) Vm?.ImportarNuvem(p);
    }

    private async void OnRetargetClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        if (Vm.Personagens.Count == 0) Vm.AtualizarPersonagens();
        if (await Escolher("A animação de outro esqueleto", "Animação (.bvh, .glb, .gltf, .fbx)", "*.bvh", "*.glb", "*.gltf", "*.fbx") is { } p) Vm.PassarAnimacao(p);
    }

    private async void OnConverterLowPolyClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        if (await Escolher("Converter modelo 3D para Low-Poly PS2", "Modelos 3D", "*.obj", "*.fbx", "*.glb", "*.gltf", "*.ply", "*.dae") is { } p)
            Vm.ConverterEImportarLowPoly(p);
    }

    private void OnBlenderClick(object? sender, RoutedEventArgs e) => Vm?.EditarFora("blender");

    private void OnMeshLabClick(object? sender, RoutedEventArgs e) => Vm?.EditarFora("meshlab");

    /// <summary>
    /// O print do mapa (38h): a janela do Studio sai da frente, a tela inteira é capturada e aparece numa janela de tela
    /// cheia com o retângulo do recorte (arrastar para mover, as pontas para mudar o tamanho); o recorte vai para o projeto.
    /// </summary>
    private async void OnCapturarClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || TopLevel.GetTopLevel(this) is not Window janela) return;
        if (!OperatingSystem.IsWindows())
        {
            Vm.Status = "✖ O print da tela só funciona no Windows.";
            return;
        }
        var estado = janela.WindowState;
        janela.WindowState = WindowState.Minimized;
        await Task.Delay(600); // a janela sai da frente antes do print
        SkiaSharp.SKBitmap? tela = CapturaMapaWindow.CapturarTela();
        janela.WindowState = estado;
        if (tela == null)
        {
            Vm.Status = "✖ O print da tela não saiu.";
            return;
        }
        var c = new CapturaMapaWindow(tela);
        byte[]? recorte = await c.ShowDialog<byte[]?>(janela);
        if (recorte != null) Vm.SalvarPrintMapa(recorte);
    }
}
