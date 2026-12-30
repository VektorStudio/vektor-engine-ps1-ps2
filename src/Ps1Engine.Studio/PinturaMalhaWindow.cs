using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// A pintura de textura na malha (item 4 das ferramentas estilo Blender, 04/11/2026; a conta em
/// <see cref="PinturaNaMalha"/>), a mesma no PS1 (a TIM da biblioteca do objeto) e no PS2 (a textura do objeto): o modelo
/// em 3D com o pincel (o botão esquerdo pinta, o do meio gira a vista, a roda aproxima), a textura em 2D ao lado, a
/// paleta (16 ou 256 cores, como a textura é) e as ferramentas: <b>pincel</b> (disco de N texels), <b>conta-gotas</b>
/// (pega a cor do ponto) e <b>balde</b> (enche a área da mesma cor na textura). Ctrl+Z e Ctrl+Y desfazem e refazem cada
/// traço; <b>Gravar</b> manda a textura para quem abriu.
/// </summary>
public sealed class PinturaMalhaWindow : Window
{
    /// <summary>As ferramentas.</summary>
    public enum Ferramenta
    {
        Pincel,
        Borracha,
        Linha,
        ContaGotas,
        Balde,
    }

    private const string NomeTextura = "pintura";
    private readonly SceneDocument _doc = new();
    private readonly SceneObject _obj;
    private readonly Func<PixelArt, string?> _gravar;
    private readonly Image _imagem = new() { Stretch = Stretch.Uniform, Width = 256, Height = 256 };
    private readonly WrapPanel _paleta = new() { Orientation = Orientation.Horizontal, Width = 336 };
    private readonly TextBlock _info = new() { FontSize = 11, Foreground = Tema.Pincel("#CDD6F4"), TextWrapping = TextWrapping.Wrap, Height = 64 };
    private readonly NumericUpDown _raio = new() { Minimum = 0, Maximum = 16, Increment = 1, Value = 1, FormatString = "0", Width = 130, FontSize = 11 };
    private readonly CheckBox _uvNa2d = new() { Content = "UV na 2D", IsChecked = true, FontSize = 11, Foreground = Tema.Pincel("#CDD6F4") };
    private readonly Dictionary<Ferramenta, Button> _botoes = [];
    private TextureEntry _tex;
    private (int X, int Y)? _ultimo;
    private (int X, int Y)? _linhaInicio;
    private bool _pintando2d;
    private int _cor = 1;

    /// <param name="titulo">O nome do objeto e da textura (vai no título).</param>
    /// <param name="mesh">A malha com UV.</param>
    /// <param name="arte">A textura em 4 ou 8 bits (a janela pinta nela; o desfazer é o dela).</param>
    /// <param name="gravar">Recebe a textura; devolve null (deu certo) ou a mensagem do erro.</param>
    /// <param name="ps2">A prévia 3D nos eixos do PS2.</param>
    public PinturaMalhaWindow(string titulo, SceneMesh mesh, PixelArt arte, Func<PixelArt, string?> gravar, bool ps2 = false)
    {
        Arte = arte;
        _gravar = gravar;
        _tex = Entrada();
        Title = "Pintar na malha: " + titulo;
        Width = 1250;
        Height = 780;
        Background = Tema.Pincel("#1E1E2E");
        Vista = new Viewport3DControl { Ps1Preview = false, Dithering = false, EixosPs2 = ps2 };
        Vista.TextureLookup = n => n == NomeTextura ? _tex : null;
        _obj = _doc.Add(mesh.Clone(), titulo);
        _obj.Texture = new ObjectTexture(NomeTextura);
        _doc.DeselectAll();
        Vista.Scene = _doc;
        Vista.Pincel = NaTela;
        RenderOptions.SetBitmapInterpolationMode(_imagem, BitmapInterpolationMode.None);

        var lado = new StackPanel { Width = 350, Margin = new Thickness(8) };
        var ferramentas = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (f, texto, dica) in new[]
        {
            (Ferramenta.Pincel, "🖌 Pincel (B)", "Pinta um disco de texels na cor escolhida; arraste para o traço"),
            (Ferramenta.Borracha, "🧹 Borracha (E)", "Apaga para a cor 0 (transparente no PS1)"),
            (Ferramenta.Linha, "📏 Linha (L)", "Arraste do ponto inicial ao final para riscar em linha reta"),
            (Ferramenta.ContaGotas, "💧 Conta-gotas (I)", "Clique no modelo ou na textura 2D para pegar a cor"),
            (Ferramenta.Balde, "🪣 Balde (F)", "Enche a área da mesma cor (na textura) a partir do ponto clicado"),
        })
        {
            var b = new Button { Content = texto, FontSize = 11, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 4, 4), Name = "BtnPintura" + f };
            ToolTip.SetTip(b, dica);
            b.Click += (_, _) => Escolher(f);
            _botoes[f] = b;
            ferramentas.Children.Add(b);
        }
        lado.Children.Add(ferramentas);
        var tam = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4) };
        tam.Children.Add(new TextBlock { Text = "Raio do pincel (texels):", FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        tam.Children.Add(_raio);
        tam.Children.Add(_uvNa2d);
        _uvNa2d.Margin = new Thickness(8, 0, 0, 0);
        _uvNa2d.IsCheckedChanged += (_, _) => Atualizar();
        lado.Children.Add(tam);
        lado.Children.Add(new TextBlock { Text = $"Paleta ({arte.ColorCount} cores; a 0 é a transparente do PS1):", FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), Margin = new Thickness(0, 6, 0, 2) });
        lado.Children.Add(_paleta);
        var canvasBorder = new Border { Background = Brushes.Black, Child = _imagem, Margin = new Thickness(0, 8), HorizontalAlignment = HorizontalAlignment.Left };
        _imagem.Cursor = new Cursor(StandardCursorType.Cross);
        _imagem.PointerPressed += OnImagem2dPressed;
        _imagem.PointerMoved += OnImagem2dMoved;
        _imagem.PointerReleased += OnImagem2dReleased;
        lado.Children.Add(canvasBorder);
        var acoes = new WrapPanel { Orientation = Orientation.Horizontal };
        void Acao(string texto, string dica, Action a, string nome)
        {
            var b = new Button { Content = texto, FontSize = 11, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 4, 4), Name = nome };
            ToolTip.SetTip(b, dica);
            b.Click += (_, _) => a();
            acoes.Children.Add(b);
        }
        Acao("↶ Desfazer", "Ctrl+Z (cada traço é um passo)", () => Desfazer(), "BtnPinturaDesfazer");
        Acao("↷ Refazer", "Ctrl+Y", () => Refazer(), "BtnPinturaRefazer");
        Acao("💾 Gravar", "Grava a textura (no PS1, a TIM da biblioteca; no PS2, a textura do objeto)", () => Gravar(), "BtnPinturaGravar");
        lado.Children.Add(acoes);
        lado.Children.Add(_info);
        lado.Children.Add(new TextBlock
        {
            Text = "Pinte direto no modelo 3D ou na imagem 2D acima (botão esquerdo). Meio gira a vista 3D, roda aproxima. A textura é a mesma em todos os objetos que a usam.",
            FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = TextWrapping.Wrap,
        });
        var raiz = new DockPanel();
        DockPanel.SetDock(lado, Dock.Right);
        raiz.Children.Add(lado);
        raiz.Children.Add(new Border { Background = Tema.Pincel("#11111B"), Child = Vista, Margin = new Thickness(8) });
        Content = raiz;
        AddHandler(KeyDownEvent, Teclas, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        MontarPaleta();
        Escolher(Ferramenta.Pincel);
        Atualizar();
        Vista.FrameAll();
    }

    /// <summary>A textura sendo pintada.</summary>
    public PixelArt Arte { get; }

    /// <summary>A vista 3D (o pincel).</summary>
    public Viewport3DControl Vista { get; }

    public Ferramenta Atual { get; private set; }

    /// <summary>O índice da cor na paleta.</summary>
    public int Cor
    {
        get => _cor;
        set
        {
            _cor = Math.Clamp(value, 0, Arte.ColorCount - 1);
            MontarPaleta();
        }
    }

    public int Raio
    {
        get => (int)(_raio.Value ?? 1);
        set => _raio.Value = Math.Clamp(value, 0, 16);
    }

    /// <summary>Se já gravou alguma vez.</summary>
    public bool Gravado { get; private set; }

    public string InfoText => _info.Text ?? string.Empty;

    private TextureEntry Entrada() => new(NomeTextura, "", Arte.Width, Arte.Height, Arte.EightBit ? 8 : 4, Arte.ToArgb());

    public void Escolher(Ferramenta f)
    {
        Atual = f;
        foreach (var (k, b) in _botoes)
        {
            b.Background = Tema.Pincel(k == f ? "#89B4FA" : "#313244");
            b.Foreground = Tema.Pincel(k == f ? "#11111B" : "#CDD6F4");
        }
    }

    private void MontarPaleta()
    {
        _paleta.Children.Clear();
        int lado = Arte.ColorCount > 16 ? 19 : 40;
        for (int i = 0; i < Arte.ColorCount; i++)
        {
            int c = TextureLibrary.Argb(Arte.Palette[i]);
            var cor = c == 0 ? Color.Parse("#00000000") : Color.FromUInt32(unchecked((uint)c));
            int indice = i;
            var b = new Border
            {
                Width = lado, Height = lado, Margin = new Thickness(1), Background = new SolidColorBrush(cor),
                BorderBrush = Tema.Pincel(i == _cor ? "#F9E2AF" : "#45475A"), BorderThickness = new Thickness(i == _cor ? 3 : 1),
            };
            ToolTip.SetTip(b, i == 0 ? "Cor 0: transparente no PS1" : $"Cor {i}");
            b.PointerPressed += (_, e) =>
            {
                Cor = indice;
                e.Handled = true;
            };
            _paleta.Children.Add(b);
        }
    }

    /// <summary>Mostra ou esconde o contorno da UV sobre a prévia 2D.</summary>
    public bool MostrarUv2D
    {
        get => _uvNa2d.IsChecked == true;
        set => _uvNa2d.IsChecked = value;
    }

    /// <summary>Refaz a textura na vista 3D e na imagem 2D (com contorno opcional de UV na cópia 2D).</summary>
    private void Atualizar()
    {
        _tex = Entrada();
        Vista.InvalidateVisual();
        int[] px = [.. _tex.Argb];
        if (MostrarUv2D)
        {
            void Line2D(Vector2 a, Vector2 b, int col)
            {
                float ax = a.X * Arte.Width, ay = a.Y * Arte.Height, bx = b.X * Arte.Width, by = b.Y * Arte.Height;
                int steps = (int)MathF.Ceiling(MathF.Max(MathF.Abs(bx - ax), MathF.Abs(by - ay))) + 1;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    int x = Math.Clamp((int)(ax + (bx - ax) * t), 0, Arte.Width - 1);
                    int y = Math.Clamp((int)(ay + (by - ay) * t), 0, Arte.Height - 1);
                    px[y * Arte.Width + x] = col;
                }
            }
            const int uvCol = unchecked((int)0xFFF9E2AF);
            foreach (MeshTriangle t in _obj.Mesh.Triangles)
            {
                if (t.Uv is not { } uv) continue;
                Line2D(uv.A, uv.B, uvCol);
                Line2D(uv.B, uv.C, uvCol);
                Line2D(uv.C, uv.A, uvCol);
            }
        }
        var bmp = new WriteableBitmap(new PixelSize(Arte.Width, Arte.Height), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (ILockedFramebuffer fb = bmp.Lock())
        {
            for (int y = 0; y < Arte.Height; y++) Marshal.Copy(px, y * Arte.Width, fb.Address + y * fb.RowBytes, Arte.Width);
        }
        _imagem.Source = bmp;
    }

    private (int X, int Y) Texel2D(Point p)
    {
        double w = Math.Max(1, _imagem.Bounds.Width), h = Math.Max(1, _imagem.Bounds.Height);
        return (Math.Clamp((int)(p.X / w * Arte.Width), 0, Arte.Width - 1), Math.Clamp((int)(p.Y / h * Arte.Height), 0, Arte.Height - 1));
    }

    private void OnImagem2dPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_imagem).Properties.IsLeftButtonPressed) return;
        _pintando2d = true;
        var (tx, ty) = Texel2D(e.GetPosition(_imagem));
        PintarTexel(tx, ty, 0);
        e.Pointer.Capture(_imagem);
        e.Handled = true;
    }

    private void OnImagem2dMoved(object? sender, PointerEventArgs e)
    {
        if (!_pintando2d) return;
        var (tx, ty) = Texel2D(e.GetPosition(_imagem));
        PintarTexel(tx, ty, 1);
        e.Handled = true;
    }

    private void OnImagem2dReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pintando2d) return;
        _pintando2d = false;
        var (tx, ty) = Texel2D(e.GetPosition(_imagem));
        PintarTexel(tx, ty, 2);
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>Executa a ferramenta ativa em um texel (fase 0 apertou, 1 arrastou, 2 soltou). Compartilhado entre 3D e 2D.</summary>
    internal bool PintarTexel(int tx, int ty, int fase)
    {
        if (fase == 2)
        {
            if (Atual == Ferramenta.Linha && _linhaInicio is { } p0)
            {
                Arte.BeginEdit();
                PinturaNaMalha.Traco(Arte, p0.X, p0.Y, tx, ty, Raio, Cor);
                _linhaInicio = null;
                _info.Text = $"📏 Linha ({p0.X},{p0.Y})→({tx},{ty}) na cor {Cor}.";
                Atualizar();
            }
            _ultimo = null;
            return true;
        }
        int corUsada = Atual == Ferramenta.Borracha ? 0 : Cor;
        if (fase == 0)
        {
            switch (Atual)
            {
                case Ferramenta.ContaGotas:
                    Cor = Arte.Get(tx, ty);
                    _info.Text = $"💧 Cor {Cor} pega no texel ({tx},{ty}).";
                    return true;
                case Ferramenta.Balde:
                    Arte.BeginEdit();
                    int n = Arte.Fill(tx, ty, Cor);
                    if (n == 0) Arte.Undo();
                    _info.Text = $"🪣 {n} texel(s) da mesma cor viraram a cor {Cor}.";
                    Atualizar();
                    return true;
                case Ferramenta.Linha:
                    _linhaInicio = (tx, ty);
                    _info.Text = $"📏 Início da linha em ({tx},{ty}): solte no ponto final.";
                    return true;
                default:
                    Arte.BeginEdit();
                    PinturaNaMalha.Pincel(Arte, tx, ty, Raio, corUsada);
                    _ultimo = (tx, ty);
                    _info.Text = Atual == Ferramenta.Borracha ? $"🧹 Apagado texel ({tx},{ty})." : $"🖌 Texel ({tx},{ty}) na cor {Cor}.";
                    Atualizar();
                    return true;
            }
        }
        if (Atual is not (Ferramenta.Pincel or Ferramenta.Borracha)) return true;
        if (_ultimo is { } u && Math.Abs(u.X - tx) <= 8 && Math.Abs(u.Y - ty) <= 8) PinturaNaMalha.Traco(Arte, u.X, u.Y, tx, ty, Raio, corUsada);
        else PinturaNaMalha.Pincel(Arte, tx, ty, Raio, corUsada);
        _ultimo = (tx, ty);
        Atualizar();
        return true;
    }

    /// <summary>O texel debaixo do ponto da vista, ou null (fora do modelo ou numa face sem UV).</summary>
    public (int X, int Y)? TexelNaTela(Point p)
    {
        var (o, d) = Vista.RaioNaTela(p);
        return PinturaNaMalha.Hit(_obj.Mesh, _doc.WorldMatrix(_obj), o, d) is { } h ? PinturaNaMalha.Texel(h.Uv, Arte.Width, Arte.Height) : null;
    }

    /// <summary>O pincel da vista (fase 0 apertou, 1 arrastou, 2 soltou). Devolve se o clique foi do pincel.</summary>
    internal bool NaTela(Point p, int fase)
    {
        (int X, int Y)? t = TexelNaTela(p);
        if (fase == 0 && t == null) return false; // fora do modelo: o clique gira a vista
        var (tx, ty) = t ?? _ultimo ?? (0, 0);
        if (fase == 2 && t == null && _linhaInicio == null) { _ultimo = null; return true; }
        return PintarTexel(tx, ty, fase);
    }

    public bool Desfazer()
    {
        if (!Arte.Undo()) return false;
        MontarPaleta();
        Atualizar();
        return true;
    }

    public bool Refazer()
    {
        if (!Arte.Redo()) return false;
        MontarPaleta();
        Atualizar();
        return true;
    }

    /// <summary>Manda a textura para quem abriu. Devolve se deu certo.</summary>
    public bool Gravar()
    {
        string? erro = _gravar(Arte);
        if (erro != null)
        {
            _info.Text = "✖ " + erro;
            return false;
        }
        Gravado = true;
        _info.Text = "✔ Textura gravada.";
        return true;
    }

    /// <summary>As teclas da janela, pegas na descida (antes da vista 3D, que tem o Ctrl+Z da cena dela).</summary>
    private void Teclas(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && (e.Key == Key.Y || e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
        {
            Refazer();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Z)
        {
            Desfazer();
            e.Handled = true;
        }
        else if (!ctrl && e.Key is Key.B or Key.E or Key.L or Key.I or Key.F)
        {
            Escolher(e.Key switch
            {
                Key.E => Ferramenta.Borracha,
                Key.L => Ferramenta.Linha,
                Key.I => Ferramenta.ContaGotas,
                Key.F => Ferramenta.Balde,
                _ => Ferramenta.Pincel,
            });
            e.Handled = true;
        }
    }
}
