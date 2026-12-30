using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>A ferramenta do editor de pixel art.</summary>
public enum PixelTool
{
    Lapis,
    Borracha,
    Balde,
    ContaGotas,
    Linha,
    Retangulo,
    RetanguloCheio,
}

/// <summary>Uma cor da paleta na tela (o índice, a cor e quantos pixels a usam).</summary>
public sealed record PaletteSlot(int Index, Avalonia.Media.IBrush Brush, bool Transparent, string Tip);

/// <summary>
/// O editor de pixel art das texturas do PS1 (22/10, o 1º item de "tudo dentro da engine"): desenhar uma textura nova
/// ou mexer numa da biblioteca (<c>assets/textures/tex_*.tim</c>) com a paleta do PS1 (16 ou 256 cores BGR555, a cor 0
/// transparente), lápis, borracha, balde, conta-gotas, linha e retângulo, desfazer, espelhar e a volta (a emenda da
/// textura que repete). A regra fica no <see cref="PixelArt"/> (Core); a janela é Views/PixelArtWindow.axaml.
/// </summary>
public sealed partial class PixelArtViewModel : ObservableObject
{
    private readonly string _projectDir;
    private readonly Action<string>? _salvo;
    private string? _png;           // modo quadro de sprite: o PNG que se edita (null = textura da biblioteca)
    private int _ax, _ay;           // onde o traço começou (linha e retângulo)
    private bool _tracando;

    public PixelArt Arte { get; private set; }

    public ObservableCollection<PaletteSlot> Paleta { get; } = [];

    public PixelTool[] Ferramentas { get; } = Enum.GetValues<PixelTool>();

    [ObservableProperty] private PixelTool _ferramenta = PixelTool.Lapis;
    [ObservableProperty] private int _cor = 15;
    [ObservableProperty] private double _vermelho;
    [ObservableProperty] private double _verde;
    [ObservableProperty] private double _azul;
    [ObservableProperty] private bool _corTransparente;
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private double _largura = 64;
    [ObservableProperty] private double _altura = 64;
    [ObservableProperty] private bool _oitoBits;
    [ObservableProperty] private bool _repetir = true;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _info = "";

    /// <summary>A imagem mudou (redesenhar a tela).</summary>
    public event Action? Mudou;

    private bool _lendoCor;

    public PixelArtViewModel(string projectDir, string? textura = null, Action<string>? salvo = null)
    {
        _projectDir = projectDir;
        _salvo = salvo;
        Arte = PixelArt.New(64, 64, false);
        if (textura != null && File.Exists(TextureLibrary.PathFor(projectDir, textura)))
        {
            Abrir(textura);
        }
        else
        {
            Nome = NomeLivre("pix");
            Status = "Textura nova de 64×64 com 16 cores. Desenhe e salve com um nome de até 4 letras.";
            Recarregar();
        }
    }

    /// <summary>
    /// Um quadro de sprite (o PNG de <c>assets/sprites/&lt;nome&gt;/</c>) para desenhar; sem o arquivo, um quadro vazio do
    /// tamanho dado. Salvar grava o PNG (o build do PS1 e do PS2 monta o atlas dele).
    /// </summary>
    public static PixelArtViewModel DoQuadro(string projectDir, string png, int largura, int altura, Action<string>? salvo = null)
    {
        var vm = new PixelArtViewModel(projectDir, null, salvo) { _png = png };
        if (File.Exists(png))
        {
            Ps1Engine.Core.Sprites.ImagemRgba im = Ps1Engine.Core.Sprites.ImagemRgba.Abrir(png);
            vm.Arte = PixelArt.FromSpriteImage(im.Largura, im.Altura, im.Px);
            vm.Status = $"✔ Quadro {Path.GetFileName(png)} ({im.Largura}×{im.Altura}). Salvar grava o PNG de volta.";
        }
        else
        {
            vm.Arte = PixelArt.NewSprite(largura, altura);
            vm.Status = $"Quadro vazio de {largura}×{altura}. Salvar grava {Path.GetFileName(png)}.";
        }
        vm.Nome = Path.GetFileNameWithoutExtension(png);
        vm.Cor = 1;
        vm.Recarregar();
        return vm;
    }

    /// <summary>O PNG do quadro de sprite que está aberto (null quando é uma textura).</summary>
    public string? Quadro => _png;

    /// <summary>Abre uma textura da biblioteca do projeto.</summary>
    public void Abrir(string nome)
    {
        try
        {
            Arte = PixelArt.FromTim(File.ReadAllBytes(TextureLibrary.PathFor(_projectDir, nome)));
            Nome = nome;
            Status = $"✔ Aberta a textura '{nome}' ({Arte.Width}×{Arte.Height}, {Arte.ColorCount} cores).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            Status = $"✖ A textura '{nome}' não abre: {e.Message}";
        }
        Recarregar();
    }

    /// <summary>Uma textura nova do tamanho e das cores escolhidos.</summary>
    [RelayCommand]
    public void Nova()
    {
        if (_png != null)
        {
            Arte = PixelArt.NewSprite(Math.Clamp((int)Largura, 1, TextureLibrary.MaxSize), Math.Clamp((int)Altura, 1, TextureLibrary.MaxSize));
            Status = $"Quadro vazio de {Arte.Width}×{Arte.Height} (ainda não salvo).";
            Recarregar();
            return;
        }
        int w = (int)Largura, h = (int)Altura;
        if (TextureLibrary.CheckSize(w, h) is { } p)
        {
            Status = "✖ " + p;
            return;
        }
        Arte = PixelArt.New(w, h, OitoBits);
        Nome = NomeLivre("pix");
        Status = $"Textura nova de {w}×{h} com {Arte.ColorCount} cores.";
        Recarregar();
    }

    /// <summary>Uma imagem do PC (PNG, BMP, JPG) reduzida às cores do PS1, para retocar.</summary>
    public void ImportarImagem(string caminho)
    {
        using var bmp = SkiaSharp.SKBitmap.Decode(caminho);
        if (bmp == null)
        {
            Status = $"✖ '{Path.GetFileName(caminho)}' não é uma imagem que dá para ler.";
            return;
        }
        int w = Math.Clamp(bmp.Width / 4 * 4, 8, TextureLibrary.MaxSize), h = Math.Clamp(bmp.Height, 8, TextureLibrary.MaxSize);
        using SkiaSharp.SKBitmap img = w != bmp.Width || h != bmp.Height ? bmp.Resize(new SkiaSharp.SKImageInfo(w, h), SkiaSharp.SKFilterQuality.None) : bmp.Copy();
        var px = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                SkiaSharp.SKColor c = img.GetPixel(x, y);
                px[y * w + x] = new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha);
            }
        }
        Arte = PixelArt.FromImage(w, h, px, OitoBits);
        Status = $"✔ {Path.GetFileName(caminho)} ({bmp.Width}×{bmp.Height}) virou {w}×{h} com {Arte.ColorCount} cores do PS1.";
        Recarregar();
    }

    /// <summary>Grava a TIM na biblioteca (a paleta como está) e avisa a janela principal.</summary>
    [RelayCommand]
    private void SalvarTextura() => Salvar();

    public bool Salvar()
    {
        if (_png != null)
        {
            new Ps1Engine.Core.Sprites.ImagemRgba(Arte.Width, Arte.Height, Arte.ToRgba()).GravarPng(_png);
            Status = $"✔ Quadro salvo em {Path.GetFileName(Path.GetDirectoryName(_png))}/{Path.GetFileName(_png)} ({Arte.Width}×{Arte.Height}).";
            _salvo?.Invoke(_png);
            return true;
        }
        string nome = Nome.Trim().ToLowerInvariant();
        if (!TextureLibrary.ValidName(nome))
        {
            Status = "✖ Nome da textura: até 4 letras minúsculas, números ou _ (vira o nome do arquivo no CD).";
            return false;
        }
        Directory.CreateDirectory(TextureLibrary.Folder(_projectDir));
        File.WriteAllBytes(TextureLibrary.PathFor(_projectDir, nome), Arte.ToTim());
        Nome = nome;
        Status = $"✔ Salva em assets/textures/{TextureLibrary.Prefix}{nome}.tim ({Arte.Width}×{Arte.Height}, {Arte.ColorCount} cores).";
        _salvo?.Invoke(nome);
        return true;
    }

    [RelayCommand]
    public void Desfazer()
    {
        if (Arte.Undo()) Recarregar();
    }

    [RelayCommand]
    public void Refazer()
    {
        if (Arte.Redo()) Recarregar();
    }

    [RelayCommand]
    public void EspelharHorizontal() => Editar(() => Arte.Mirror(true));

    [RelayCommand]
    public void EspelharVertical() => Editar(() => Arte.Mirror(false));

    /// <summary>Anda meia textura dando a volta: a emenda da repetição fica no meio, para retocar.</summary>
    [RelayCommand]
    public void MostrarEmenda() => Editar(() => Arte.Wrap(Arte.Width / 2, Arte.Height / 2));

    /// <summary>Troca, na imagem inteira, a cor sob o conta-gotas anterior pela cor escolhida.</summary>
    public void TrocarCor(int de) => Editar(() => Arte.Replace(de, Cor));

    private void Editar(Action a)
    {
        Arte.BeginEdit();
        a();
        Recarregar();
    }

    // ---------------------------------------------------------------- o mouse na tela (coordenadas em pixels da textura)

    /// <summary>Apertou o botão: o direito pega a cor (conta-gotas rápido); o esquerdo usa a ferramenta.</summary>
    public void Apertar(int x, int y, bool direito)
    {
        if (!Arte.Inside(x, y)) return;
        if (direito || Ferramenta == PixelTool.ContaGotas)
        {
            Cor = Arte.Get(x, y);
            return;
        }
        Arte.BeginEdit();
        _tracando = true;
        (_ax, _ay) = (x, y);
        switch (Ferramenta)
        {
            case PixelTool.Lapis: Arte.Set(x, y, Cor); break;
            case PixelTool.Borracha: Arte.Set(x, y, 0); break;
            case PixelTool.Balde: Arte.Fill(x, y, Cor); _tracando = false; break;
            default: Arte.Set(x, y, Cor); break; // linha e retângulo: o 1º ponto aparece já
        }
        Recarregar(paleta: false);
    }

    /// <summary>Arrastou: o lápis e a borracha emendam com linha (sem buracos no traço rápido).</summary>
    public void Arrastar(int x, int y)
    {
        if (!_tracando) return;
        switch (Ferramenta)
        {
            case PixelTool.Lapis: Arte.Line(_ax, _ay, x, y, Cor); (_ax, _ay) = (x, y); break;
            case PixelTool.Borracha: Arte.Line(_ax, _ay, x, y, 0); (_ax, _ay) = (x, y); break;
            default: return; // linha e retângulo só no soltar
        }
        Recarregar(paleta: false);
    }

    public void Soltar(int x, int y)
    {
        if (!_tracando) return;
        _tracando = false;
        switch (Ferramenta)
        {
            case PixelTool.Linha: Arte.Line(_ax, _ay, x, y, Cor); break;
            case PixelTool.Retangulo: Arte.Rect(_ax, _ay, x, y, Cor, false); break;
            case PixelTool.RetanguloCheio: Arte.Rect(_ax, _ay, x, y, Cor, true); break;
        }
        Recarregar();
    }

    // ---------------------------------------------------------------- a cor escolhida

    partial void OnCorChanged(int value)
    {
        if (value < 0 || value >= Arte.ColorCount) return;
        _lendoCor = true;
        ushort c = Arte.Palette[value];
        var (r, g, b) = PixelArt.Channels(c);
        Vermelho = r;
        Verde = g;
        Azul = b;
        CorTransparente = c == 0;
        _lendoCor = false;
    }

    partial void OnVermelhoChanged(double value) => MudarCor();
    partial void OnVerdeChanged(double value) => MudarCor();
    partial void OnAzulChanged(double value) => MudarCor();
    partial void OnCorTransparenteChanged(bool value) => MudarCor();

    private void MudarCor()
    {
        if (_lendoCor || Cor < 0 || Cor >= Arte.ColorCount) return;
        ushort c = CorTransparente ? (ushort)0 : PixelArt.Bgr555((int)Vermelho, (int)Verde, (int)Azul);
        if (Arte.Palette[Cor] == c) return;
        Arte.SetPaletteColor(Cor, c);
        Recarregar();
    }

    // ----------------------------------------------------------------

    private string NomeLivre(string baseName)
    {
        for (int i = 1; i < 1000; i++)
        {
            string n = baseName[..Math.Min(baseName.Length, 4 - i.ToString(CultureInfo.InvariantCulture).Length)] + i.ToString(CultureInfo.InvariantCulture);
            if (!File.Exists(TextureLibrary.PathFor(_projectDir, n))) return n;
        }
        return baseName;
    }

    private void Recarregar(bool paleta = true)
    {
        if (paleta)
        {
            int[] uso = Arte.Usage();
            Paleta.Clear();
            for (int i = 0; i < Arte.ColorCount; i++)
            {
                ushort c = Arte.Palette[i];
                var (r, g, b) = PixelArt.Channels(c);
                Paleta.Add(new PaletteSlot(i, new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb((byte)(r * 255 / 31), (byte)(g * 255 / 31), (byte)(b * 255 / 31))), c == 0,
                    c == 0 ? $"cor {i}: transparente ({uso[i]} pixels)" : $"cor {i}: R{r} G{g} B{b} de 31 ({uso[i]} pixels)"));
            }
            if (Cor >= Arte.ColorCount) Cor = Arte.ColorCount - 1;
            OnCorChanged(Cor);
        }
        int usadas = Arte.Usage().Count(n => n > 0);
        long vram = (long)Arte.Width * Arte.Height * (Arte.EightBit ? 2 : 1) / 2 + Arte.ColorCount * 2;
        Info = $"{Arte.Width}×{Arte.Height} · {Arte.ColorCount} cores ({usadas} usadas) · ~{vram / 1024.0:0.#} KB de VRAM";
        Mudou?.Invoke();
    }
}
