using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// A folha de chaves (o Dope Sheet do Blender; item 6 das ferramentas estilo Blender, 04/11/2026): uma linha por peça e
/// a linha "Resumo" no alto, uma coluna por quadro, um losango por chave (a cor diz a suavização). Clique escolhe a
/// chave (Shift soma; no Resumo, todas as do quadro), arrastar move as escolhidas de quadro em quadro, clique no vazio
/// leva a linha do tempo ao quadro. Teclas (com o foco nela): A todas, Alt+A nenhuma, X ou Delete apaga, Ctrl+C copia,
/// Ctrl+V cola no quadro atual. Quem muda o clipe é a janela (pelos eventos), com desfazer.
/// </summary>
public sealed class DopeSheetControl : Control
{
    public const double LabelWidth = 118;
    public const double RowHeight = 16;

    private static readonly Typeface Fonte = new("Segoe UI");
    private int? _dragFrom;
    private double _dragX0;
    private int _dragDelta;
    private bool _scrub;

    public DopeSheetControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>O clipe mostrado (null = vazio).</summary>
    public AnimationClip? Clipe { get; private set; }

    /// <summary>As peças, na ordem das linhas.</summary>
    public IReadOnlyList<string> Rows { get; private set; } = [];

    public int CurrentFrame { get; private set; }

    /// <summary>As chaves escolhidas.</summary>
    public HashSet<KeyRef> Selected { get; } = [];

    /// <summary>Pedidos para a janela: ir ao quadro, mover as escolhidas, apagar, copiar, colar.</summary>
    public event Action<int>? FrameRequested;

    public event Action<int>? MoveRequested;

    public event Action? DeleteRequested;

    public event Action? CopyRequested;

    public event Action? PasteRequested;

    public event Action? SelectionChanged;

    /// <summary>Mostra o clipe (as escolhidas que não existem mais saem).</summary>
    public void Show(AnimationClip? clip, IReadOnlyList<string> rows, int frame)
    {
        Clipe = clip;
        Rows = rows;
        CurrentFrame = frame;
        if (clip == null) Selected.Clear();
        else Selected.IntersectWith(ClipEditing.All(clip));
        Height = RowHeight * (rows.Count + 1) + 2;
        InvalidateVisual();
    }

    /// <summary>Escolhe estas chaves (só as que existem).</summary>
    public void Select(IEnumerable<KeyRef> keys)
    {
        Selected.Clear();
        if (Clipe != null) Selected.UnionWith(ClipEditing.Existing(Clipe, keys));
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private double ColumnWidth => Clipe == null ? 1 : Math.Max(1, (Bounds.Width - LabelWidth) / Clipe.FrameCount);

    /// <summary>O x do meio da coluna do quadro.</summary>
    public double XOf(int frame) => LabelWidth + (frame + 0.5) * ColumnWidth;

    /// <summary>O y do meio da linha (0 = Resumo, 1.. = as peças).</summary>
    public static double YOf(int row) => (row + 0.5) * RowHeight;

    private int FrameAt(double x) => Clipe == null ? 0 : Math.Clamp((int)Math.Floor((x - LabelWidth) / ColumnWidth), 0, Clipe.FrameCount - 1);

    private static int RowAt(double y) => (int)Math.Floor(y / RowHeight);

    /// <summary>As chaves no ponto (no Resumo, todas as do quadro), ou vazio.</summary>
    public List<KeyRef> KeysAt(Point p)
    {
        if (Clipe == null || p.X < LabelWidth) return [];
        int f = FrameAt(p.X), row = RowAt(p.Y);
        if (Math.Abs(p.X - XOf(f)) > Math.Max(5, ColumnWidth / 2)) return [];
        if (row == 0) return [.. ClipEditing.All(Clipe).Where(k => k.Frame == f)];
        if (row < 1 || row > Rows.Count) return [];
        string part = Rows[row - 1];
        return Clipe.Tracks.TryGetValue(part, out var keys) && keys.Any(k => k.Frame == f) ? [new KeyRef(part, f)] : [];
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (Clipe == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Point p = e.GetPosition(this);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        List<KeyRef> hit = KeysAt(p);
        if (hit.Count == 0)
        {
            if (!shift && Selected.Count > 0)
            {
                Selected.Clear();
                SelectionChanged?.Invoke();
            }
            _scrub = p.X >= LabelWidth;
            if (_scrub) FrameRequested?.Invoke(FrameAt(p.X));
            InvalidateVisual();
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (shift)
        {
            if (hit.All(Selected.Contains)) Selected.ExceptWith(hit);
            else Selected.UnionWith(hit);
        }
        else if (!hit.All(Selected.Contains))
        {
            Selected.Clear();
            Selected.UnionWith(hit);
        }
        SelectionChanged?.Invoke();
        if (Selected.Count > 0 && hit.Any(Selected.Contains))
        {
            _dragFrom = FrameAt(p.X);
            _dragX0 = p.X;
            _dragDelta = 0;
        }
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Clipe == null) return;
        Point p = e.GetPosition(this);
        if (_scrub)
        {
            FrameRequested?.Invoke(FrameAt(p.X));
            return;
        }
        if (_dragFrom == null) return;
        int d = (int)Math.Round((p.X - _dragX0) / ColumnWidth);
        int min = Selected.Min(k => k.Frame), max = Selected.Max(k => k.Frame);
        d = Math.Clamp(d, -min, Clipe.FrameCount - 1 - max);
        if (d == _dragDelta) return;
        _dragDelta = d;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        int d = _dragDelta;
        bool arrastou = _dragFrom != null;
        _dragFrom = null;
        _dragDelta = 0;
        _scrub = false;
        e.Pointer.Capture(null);
        if (arrastou && d != 0) MoveRequested?.Invoke(d);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Clipe == null) return;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control), alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        switch (e.Key)
        {
            case Key.A when alt: Select([]); break;
            case Key.A when !ctrl: Select(ClipEditing.All(Clipe)); break;
            case Key.X or Key.Delete when !ctrl: DeleteRequested?.Invoke(); break;
            case Key.C when ctrl: CopyRequested?.Invoke(); break;
            case Key.V when ctrl: PasteRequested?.Invoke(); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>A cor do losango pela suavização (escolhido: amarelo, como no Blender).</summary>
    public static Color EaseColor(KeyEase ease) => ease switch
    {
        KeyEase.Suave => Color.Parse("#A6E3A1"),
        KeyEase.Entrada => Color.Parse("#89B4FA"),
        KeyEase.Saida => Color.Parse("#F5C2E7"),
        KeyEase.Constante => Color.Parse("#F38BA8"),
        _ => Color.Parse("#CDD6F4"),
    };

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        var fundo = Tema.Pincel("#181825");
        ctx.FillRectangle(fundo, new Rect(Bounds.Size));
        if (Clipe == null) return;
        double w = ColumnWidth;
        var faixa = Tema.Pincel("#1E1E2E");
        var texto = Tema.Pincel("#A6ADC8");
        var grade = new Pen(Tema.Pincel("#313244"), 1);
        for (int r = 0; r <= Rows.Count; r++)
        {
            if (r % 2 == 1) ctx.FillRectangle(faixa, new Rect(0, r * RowHeight, Bounds.Width, RowHeight));
            string nome = r == 0 ? "Resumo" : Rows[r - 1];
            var ft = new FormattedText(nome, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Fonte, 10.5, texto);
            ctx.DrawText(ft, new Point(6, r * RowHeight + 1));
        }
        // a grade a cada 5 quadros e a linha do quadro atual
        for (int f = 0; f < Clipe.FrameCount; f += 5)
        {
            double x = LabelWidth + f * w;
            ctx.DrawLine(grade, new Point(x, 0), new Point(x, Bounds.Height));
        }
        double xc = XOf(CurrentFrame);
        ctx.DrawLine(new Pen(Tema.Pincel("#89B4FA"), 2), new Point(xc, 0), new Point(xc, Bounds.Height));

        var resumo = new Dictionary<int, bool>();
        for (int r = 0; r < Rows.Count; r++)
        {
            if (!Clipe.Tracks.TryGetValue(Rows[r], out var keys)) continue;
            foreach (Keyframe k in keys)
            {
                var kr = new KeyRef(Rows[r], k.Frame);
                bool sel = Selected.Contains(kr);
                int f = sel && _dragFrom != null ? k.Frame + _dragDelta : k.Frame;
                Diamond(ctx, XOf(f), YOf(r + 1), sel, EaseColor(k.Ease));
                resumo[f] = resumo.GetValueOrDefault(f) || sel;
            }
        }
        foreach (var (f, sel) in resumo) Diamond(ctx, XOf(f), YOf(0), sel, Color.Parse("#BAC2DE"));
    }

    private static void Diamond(DrawingContext ctx, double x, double y, bool selected, Color cor)
    {
        const double r = 5;
        var g = new StreamGeometry();
        using (StreamGeometryContext c = g.Open())
        {
            c.BeginFigure(new Point(x, y - r), true);
            c.LineTo(new Point(x + r, y));
            c.LineTo(new Point(x, y + r));
            c.LineTo(new Point(x - r, y));
            c.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(selected ? Color.Parse("#F9E2AF") : cor), new Pen(Brushes.Black, 1), g);
    }
}
