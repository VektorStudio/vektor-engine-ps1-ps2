using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// A área do editor de UV (item 3 das ferramentas estilo Blender, 04/11/2026; a conta em <see cref="UvEditing"/>): a
/// textura do objeto, as arestas da UV (cinza), as costuras (vermelho) e os pontos (amarelo = escolhidos). Clique escolhe
/// um ponto (Shift soma ou tira), arrastar no vazio escolhe pela caixa, duplo clique ou L com o mouse em cima escolhe a
/// ilha, A escolhe tudo e Alt+A nada. Arrastar um ponto escolhido move todos os escolhidos (com o encaixe ligado, de
/// texel em texel); a roda aproxima no mouse, o botão do meio arrasta a vista, Home volta ao quadro inteiro.
/// Quem muda a malha é a janela (pelo <see cref="MoveRequested"/>), com desfazer.
/// </summary>
public sealed class UvEditorControl : Control
{
    private const double RaioPonto = 7;
    private SceneMesh? _mesh;
    private TextureEntry? _tex;
    private WriteableBitmap? _bmp;
    private List<int> _faces = [];
    private List<UvSeam> _seams = [];
    private double _zoom = 1;
    private Vector2 _pan; // o canto 0,0 da textura em pixels do controle, além do encaixe central
    private Point _ultimo;
    private Point? _caixaDe;
    private Point _caixaAte;
    private Point? _arrasteDe;
    private Vector2 _arraste;
    private Point? _panDe;

    public UvEditorControl()
    {
        Focusable = true;
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>Os cantos escolhidos.</summary>
    public HashSet<UvCorner> Selected { get; } = [];

    /// <summary>Com o encaixe ligado, o arraste anda de texel em texel.</summary>
    public bool SnapTexel { get; set; } = true;

    public SceneMesh? Mesh => _mesh;

    /// <summary>As faces mostradas (com UV).</summary>
    public IReadOnlyList<int> Faces => _faces;

    public int TexWidth => _tex is { Width: > 0 } t ? t.Width : UvChecker.Size;

    public int TexHeight => _tex is { Height: > 0 } t ? t.Height : UvChecker.Size;

    /// <summary>Pedido de mover os escolhidos (fração da textura).</summary>
    public event Action<Vector2>? MoveRequested;

    public event Action? SelectionChanged;

    /// <summary>Mostra a malha e a textura (as escolhidas que não existem mais saem).</summary>
    public void Show(SceneMesh? mesh, IEnumerable<int>? faces, TextureEntry? tex)
    {
        _mesh = mesh;
        _faces = mesh == null ? [] : UvEditing.FacesComUv(mesh, faces);
        _seams = mesh == null ? [] : UvEditing.Seams(mesh, _faces);
        if (!ReferenceEquals(tex, _tex))
        {
            _tex = tex;
            _bmp = tex is { Width: > 0, Height: > 0 } ? Bitmap(tex) : null;
        }
        var validos = new HashSet<int>(_faces);
        Selected.RemoveWhere(c => !validos.Contains(c.Face));
        InvalidateVisual();
    }

    /// <summary>As costuras mostradas (vermelho).</summary>
    public int SeamCount => _seams.Count;

    private static WriteableBitmap Bitmap(TextureEntry t)
    {
        var bmp = new WriteableBitmap(new PixelSize(t.Width, t.Height), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer fb = bmp.Lock();
        var linha = new int[t.Width];
        for (int y = 0; y < t.Height; y++)
        {
            for (int x = 0; x < t.Width; x++)
            {
                int c = t.Argb[y * t.Width + x];
                // a cor transparente do PS1 aparece como o xadrez escuro
                linha[x] = c == 0 ? (((x / 4 + y / 4) & 1) == 0 ? unchecked((int)0xFF2A2A3A) : unchecked((int)0xFF1E1E2E)) : c;
            }
            Marshal.Copy(linha, 0, fb.Address + y * fb.RowBytes, t.Width);
        }
        return bmp;
    }

    /// <summary>Escolhe estes cantos (só os das faces mostradas).</summary>
    public void Select(IEnumerable<UvCorner> corners)
    {
        Selected.Clear();
        var validos = new HashSet<int>(_faces);
        Selected.UnionWith(corners.Where(c => validos.Contains(c.Face)));
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void SelectAll()
    {
        if (_mesh != null) Select(UvEditing.Corners(_mesh, _faces));
    }

    /// <summary>Escolhe a ilha da face (com Shift, soma).</summary>
    public void SelectIsland(int face, bool add = false)
    {
        if (_mesh == null) return;
        List<UvCorner> ilha = UvEditing.Corners(_mesh, UvEditing.IslandOf(_mesh, face, _faces));
        Select(add ? Selected.Concat(ilha) : ilha);
    }

    /// <summary>Volta ao quadro inteiro (a textura toda no controle).</summary>
    public void ResetView()
    {
        _zoom = 1;
        _pan = Vector2.Zero;
        InvalidateVisual();
    }

    private double Lado => Math.Max(16, Math.Min(Bounds.Width, Bounds.Height) - 16) * _zoom;

    private Vector2 Origem => new Vector2((float)((Bounds.Width - Math.Max(16, Math.Min(Bounds.Width, Bounds.Height) - 16)) / 2), 8) + _pan;

    /// <summary>A UV (0..1) para o ponto do controle.</summary>
    public Point ToScreen(Vector2 uv)
    {
        Vector2 o = Origem;
        return new Point(o.X + uv.X * Lado, o.Y + uv.Y * Lado);
    }

    public Vector2 ToUv(Point p)
    {
        Vector2 o = Origem;
        return new Vector2((float)((p.X - o.X) / Lado), (float)((p.Y - o.Y) / Lado));
    }

    /// <summary>O canto mais perto do ponto (até o raio), ou null.</summary>
    public UvCorner? CornerAt(Point p)
    {
        if (_mesh == null) return null;
        UvCorner? melhor = null;
        double d0 = RaioPonto;
        foreach (UvCorner c in UvEditing.Corners(_mesh, _faces))
        {
            Point s = ToScreen(UvEditing.Get(_mesh, c));
            double d = Math.Sqrt((s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y));
            if (d < d0 || (d <= d0 && melhor != null && Selected.Contains(c) && !Selected.Contains(melhor.Value)))
            {
                d0 = d;
                melhor = c;
            }
        }
        return melhor;
    }

    /// <summary>A face com UV debaixo do ponto (a de cima na lista), ou -1.</summary>
    public int FaceAt(Point p)
    {
        if (_mesh == null) return -1;
        Vector2 q = ToUv(p);
        for (int i = _faces.Count - 1; i >= 0; i--)
        {
            TriangleUv uv = _mesh.Triangles[_faces[i]].Uv!.Value;
            if (Dentro(q, uv.A, uv.B, uv.C)) return _faces[i];
        }
        return -1;
    }

    private static bool Dentro(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        static float S(Vector2 p1, Vector2 p2, Vector2 p3) => (p1.X - p3.X) * (p2.Y - p3.Y) - (p2.X - p3.X) * (p1.Y - p3.Y);
        float d1 = S(p, a, b), d2 = S(p, b, c), d3 = S(p, c, a);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    /// <summary>O deslocamento do arraste, com o encaixe de texel em texel quando ligado.</summary>
    private Vector2 Delta(Point de, Point ate)
    {
        var d = new Vector2((float)((ate.X - de.X) / Lado), (float)((ate.Y - de.Y) / Lado));
        if (SnapTexel) d = new Vector2(MathF.Round(d.X * TexWidth) / TexWidth, MathF.Round(d.Y * TexHeight) / TexHeight);
        return d;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        PointerPointProperties pp = e.GetCurrentPoint(this).Properties;
        Point p = e.GetPosition(this);
        _ultimo = p;
        if (pp.IsMiddleButtonPressed)
        {
            _panDe = p;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (!pp.IsLeftButtonPressed || _mesh == null) return;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.ClickCount == 2)
        {
            int f = FaceAt(p);
            if (f >= 0) SelectIsland(f, shift);
            e.Handled = true;
            return;
        }
        if (CornerAt(p) is { } c)
        {
            List<UvCorner> ponto = UvEditing.Coincident(_mesh, c, _faces);
            if (shift)
            {
                if (ponto.All(Selected.Contains)) Selected.ExceptWith(ponto);
                else Selected.UnionWith(ponto);
            }
            else if (!Selected.Contains(c))
            {
                Selected.Clear();
                Selected.UnionWith(ponto);
            }
            SelectionChanged?.Invoke();
            if (Selected.Contains(c))
            {
                _arrasteDe = p;
                _arraste = Vector2.Zero;
            }
        }
        else
        {
            _caixaDe = p;
            _caixaAte = p;
        }
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point p = e.GetPosition(this);
        if (_panDe is { } de)
        {
            _pan += new Vector2((float)(p.X - de.X), (float)(p.Y - de.Y));
            _panDe = p;
            InvalidateVisual();
        }
        else if (_arrasteDe is { } a)
        {
            _arraste = Delta(a, p);
            InvalidateVisual();
        }
        else if (_caixaDe != null)
        {
            _caixaAte = p;
            InvalidateVisual();
        }
        _ultimo = p;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Point p = e.GetPosition(this);
        e.Pointer.Capture(null);
        if (_arrasteDe is { } a)
        {
            Vector2 d = Delta(a, p);
            _arrasteDe = null;
            _arraste = Vector2.Zero;
            if (d != Vector2.Zero) MoveRequested?.Invoke(d);
        }
        else if (_caixaDe is { } c0 && _mesh != null)
        {
            var r = new Rect(c0, p).Normalize();
            List<UvCorner> dentro = [.. UvEditing.Corners(_mesh, _faces).Where(c => r.Contains(ToScreen(UvEditing.Get(_mesh, c))))];
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (!shift) Selected.Clear();
            Selected.UnionWith(dentro);
            SelectionChanged?.Invoke();
        }
        _caixaDe = null;
        _panDe = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Point p = e.GetPosition(this);
        Vector2 antes = ToUv(p);
        _zoom = Math.Clamp(_zoom * (e.Delta.Y > 0 ? 1.25 : 0.8), 0.25, 32);
        // o ponto da textura debaixo do mouse fica no lugar
        Point depois = ToScreen(antes);
        _pan += new Vector2((float)(p.X - depois.X), (float)(p.Y - depois.Y));
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt), ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.A when alt: Select([]); break;
            case Key.A when !ctrl: SelectAll(); break;
            case Key.L when !ctrl && !alt:
                int f = FaceAt(_ultimo);
                if (f < 0) return;
                SelectIsland(f, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;
            case Key.Home: ResetView(); break;
            default: return;
        }
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        ctx.FillRectangle(Tema.Pincel("#11111B"), new Rect(Bounds.Size));
        Point o = ToScreen(Vector2.Zero), um = ToScreen(Vector2.One);
        var quadro = new Rect(o, um);
        if (_bmp != null) ctx.DrawImage(_bmp, new Rect(0, 0, _bmp.PixelSize.Width, _bmp.PixelSize.Height), quadro);
        else ctx.FillRectangle(Tema.Pincel("#1E1E2E"), quadro);
        // a grade dos texels quando aproximado (cada texel com 8 px ou mais)
        if (Lado / TexWidth >= 8)
        {
            var gp = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
            for (int x = 0; x <= TexWidth; x++) ctx.DrawLine(gp, ToScreen(new Vector2(x / (float)TexWidth, 0)), ToScreen(new Vector2(x / (float)TexWidth, 1)));
            for (int y = 0; y <= TexHeight; y++) ctx.DrawLine(gp, ToScreen(new Vector2(0, y / (float)TexHeight)), ToScreen(new Vector2(1, y / (float)TexHeight)));
        }
        ctx.DrawRectangle(new Pen(Tema.Pincel("#585B70"), 1), quadro);
        if (_mesh == null) return;
        Vector2 P(UvCorner c) => UvEditing.Get(_mesh, c) + (_arrasteDe != null && Selected.Contains(c) ? _arraste : Vector2.Zero);
        var cinza = new Pen(Tema.Pincel("#9399B2"), 1);
        var amarelo = new Pen(Tema.Pincel("#F9E2AF"), 1.5);
        foreach (int f in _faces)
        {
            UvCorner a = new(f, 0), b = new(f, 1), c = new(f, 2);
            bool sel = Selected.Contains(a) && Selected.Contains(b) && Selected.Contains(c);
            if (sel)
            {
                var g = new StreamGeometry();
                using (StreamGeometryContext gc = g.Open())
                {
                    gc.BeginFigure(ToScreen(P(a)), true);
                    gc.LineTo(ToScreen(P(b)));
                    gc.LineTo(ToScreen(P(c)));
                    gc.EndFigure(true);
                }
                ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(50, 249, 226, 175)), null, g);
            }
            Pen pen = sel ? amarelo : cinza;
            ctx.DrawLine(pen, ToScreen(P(a)), ToScreen(P(b)));
            ctx.DrawLine(pen, ToScreen(P(b)), ToScreen(P(c)));
            ctx.DrawLine(pen, ToScreen(P(c)), ToScreen(P(a)));
        }
        if (_arrasteDe == null)
        {
            var vermelho = new Pen(Tema.Pincel("#F38BA8"), 2);
            foreach (UvSeam s in _seams) ctx.DrawLine(vermelho, ToScreen(s.A), ToScreen(s.B));
        }
        var ponto = Tema.Pincel("#CDD6F4");
        var pontoSel = Tema.Pincel("#F9E2AF");
        foreach (UvCorner c in UvEditing.Corners(_mesh, _faces))
        {
            Point s = ToScreen(P(c));
            bool sel = Selected.Contains(c);
            double r = sel ? 3 : 2;
            ctx.FillRectangle(sel ? pontoSel : ponto, new Rect(s.X - r, s.Y - r, 2 * r, 2 * r));
        }
        if (_caixaDe is { } c0)
        {
            var r = new Rect(c0, _caixaAte).Normalize();
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 137, 180, 250)), new Pen(Tema.Pincel("#89B4FA"), 1), r);
        }
    }
}
