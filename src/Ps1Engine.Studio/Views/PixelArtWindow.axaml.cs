using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A janela do editor de pixel art (ver <see cref="PixelArtViewModel"/>): desenha a textura ampliada e a prévia
/// repetida, e leva o mouse da tela para os pixels da textura. O resto é do ViewModel.
/// </summary>
public partial class PixelArtWindow : Window
{
    private int _zoom = 8;
    private int _ultimaPega = -1;  // a cor do último conta-gotas (para "trocar a cor")

    public PixelArtWindow() : this(new PixelArtViewModel(Path.GetTempPath()))
    {
    }

    public PixelArtWindow(PixelArtViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.Mudou += Desenhar;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PixelArtViewModel.Cor) or nameof(PixelArtViewModel.Vermelho) or nameof(PixelArtViewModel.Verde)
                or nameof(PixelArtViewModel.Azul) or nameof(PixelArtViewModel.CorTransparente)) MostrarCor();
        };
        Desenhar();
        MostrarCor();
    }

    public PixelArtViewModel Vm => (PixelArtViewModel)DataContext!;

    /// <summary>O zoom da tela (pixels da tela por pixel da textura): cabe em ~560 pontos.</summary>
    public int Zoom => _zoom;

    private void Desenhar()
    {
        var arte = Vm.Arte;
        _zoom = Math.Max(1, 560 / Math.Max(arte.Width, arte.Height));
        Tela.Width = arte.Width * _zoom;
        Tela.Height = arte.Height * _zoom;
        int[] argb = arte.ToArgb();
        Tela.Source = Bitmap(arte.Width, arte.Height, 1, 1, argb, quadriculado: true);
        int rep = Vm.Repetir ? 3 : 1;
        Previa.Source = Bitmap(arte.Width, arte.Height, rep, rep, argb, quadriculado: true);
    }

    /// <summary>A textura (repetida rx × ry) num bitmap; o transparente vira um quadriculado cinza.</summary>
    private static WriteableBitmap Bitmap(int w, int h, int rx, int ry, int[] argb, bool quadriculado)
    {
        var bmp = new WriteableBitmap(new PixelSize(w * rx, h * ry), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer fb = bmp.Lock();
        var linha = new int[w * rx];
        for (int y = 0; y < h * ry; y++)
        {
            for (int x = 0; x < w * rx; x++)
            {
                int c = argb[y % h * w + x % w];
                if (c == 0 && quadriculado) c = ((x / 4 + y / 4) & 1) == 0 ? unchecked((int)0xFF45475A) : unchecked((int)0xFF313244);
                linha[x] = c;
            }
            System.Runtime.InteropServices.Marshal.Copy(linha, 0, fb.Address + y * fb.RowBytes, linha.Length);
        }
        return bmp;
    }

    private void MostrarCor()
    {
        var vm = Vm;
        CorAtual.Background = vm.CorTransparente ? Brushes.Transparent
            : new SolidColorBrush(Color.FromRgb((byte)((int)vm.Vermelho * 255 / 31), (byte)((int)vm.Verde * 255 / 31), (byte)((int)vm.Azul * 255 / 31)));
        CorTexto.Text = vm.CorTransparente ? $"cor {vm.Cor}: transparente" : $"cor {vm.Cor}";
    }

    private (int X, int Y) Pixel(PointerEventArgs e)
    {
        Point p = e.GetPosition(Tela);
        return ((int)Math.Floor(p.X / _zoom), (int)Math.Floor(p.Y / _zoom));
    }

    private void OnTelaApertou(object? sender, PointerPressedEventArgs e)
    {
        var (x, y) = Pixel(e);
        bool direito = e.GetCurrentPoint(Tela).Properties.IsRightButtonPressed;
        Vm.Apertar(x, y, direito);
        if (direito || Vm.Ferramenta == PixelTool.ContaGotas) _ultimaPega = Vm.Cor;
        e.Pointer.Capture(Tela);
    }

    private void OnTelaMoveu(object? sender, PointerEventArgs e)
    {
        if (!e.GetCurrentPoint(Tela).Properties.IsLeftButtonPressed) return;
        var (x, y) = Pixel(e);
        Vm.Arrastar(x, y);
    }

    private void OnTelaSoltou(object? sender, PointerReleasedEventArgs e)
    {
        var (x, y) = Pixel(e);
        Vm.Soltar(x, y);
        e.Pointer.Capture(null);
    }

    private void OnFerramenta(object? sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { IsChecked: true, Tag: string t } && Enum.TryParse(t, out PixelTool f)) Vm.Ferramenta = f;
    }

    private void OnPaletaClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PaletteSlot s }) Vm.Cor = s.Index;
    }

    private void OnRepetirClick(object? sender, RoutedEventArgs e) => Desenhar();

    private void OnTrocarCorClick(object? sender, RoutedEventArgs e)
    {
        if (_ultimaPega < 0)
        {
            Vm.Status = "Pegue antes, com o botão direito (ou o conta-gotas), a cor que vai ser trocada.";
            return;
        }
        Vm.TrocarCor(_ultimaPega);
    }

    private async void OnImportarClick(object? sender, RoutedEventArgs e)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagem para virar textura do PS1",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.bmp", "*.jpg", "*.jpeg"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm.ImportarImagem(p);
    }
}
