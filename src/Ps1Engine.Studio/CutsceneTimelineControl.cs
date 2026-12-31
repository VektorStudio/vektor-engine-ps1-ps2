using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Ps1Engine.Core.Cutscenes;

namespace Ps1Engine.Studio;

/// <summary>
/// A linha do tempo das cenas (o "editor de vídeo"): régua com o tempo, a agulha vermelha e seis trilhas (Câmera,
/// Jogador, Legendas, Sons, Fades, Tremor). Clicar na régua (ou arrastar) move a agulha; clicar num item seleciona (Ctrl/Shift
/// acrescenta); arrastar move a seleção; arrastar a ponta de uma legenda/fade apara; arrastar no vazio seleciona por
/// caixa; duplo clique no vazio acrescenta um item na trilha. Rodinha: rolar; Ctrl+rodinha: zoom.
/// O trabalho (mover, encaixar, desfazer) é do <see cref="CutsceneEditor"/>.
/// </summary>
public sealed class CutsceneTimelineControl : Control
{
    public const double HeaderWidth = 92, RulerHeight = 22, TrackHeight = 30, EdgeGrab = 5;

    /// <summary>Quantas trilhas a linha do tempo mostra (uma por valor de <see cref="CutTrack"/>).</summary>
    public const int TrackCount = 7;

    private static readonly string[] TrackNames = ["🎥 Câmera", "🚶 Jogador", "💬 Legendas", "🔊 Sons", "🌓 Fades", "📳 Tremor", "🔉 Música"];
    private static readonly Color[] TrackColors =
    [
        Color.Parse("#89B4FA"), Color.Parse("#A6E3A1"), Color.Parse("#F9E2AF"), Color.Parse("#CBA6F7"), Color.Parse("#9399B2"), Color.Parse("#FAB387"), Color.Parse("#94E2D5"),
    ];

    private static readonly IBrush Back = new ImmutableSolidColorBrush(Color.Parse("#181825"));
    private static readonly IBrush HeaderBack = new ImmutableSolidColorBrush(Color.Parse("#11111B"));
    private static readonly IBrush RulerBack = new ImmutableSolidColorBrush(Color.Parse("#1E1E2E"));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.Parse("#CDD6F4"));
    private static readonly IBrush DimBrush = new ImmutableSolidColorBrush(Color.Parse("#6C7086"));
    private static readonly IBrush OutBrush = new ImmutableSolidColorBrush(Color.FromArgb(150, 0, 0, 0));
    private static readonly IPen LinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#313244")), 1);
    private static readonly IPen TickPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#585B70")), 1);
    private static readonly ImmutablePen PlayPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#F38BA8")), 2);
    private static readonly IPen SelPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White), 2);
    private static readonly IPen BoxPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#F9E2AF")), 1, new ImmutableDashStyle([3, 3], 0));

    private CutsceneEditor? _editor;
    private DragKind _drag;
    private Point _press;
    private object? _trimItem;
    private bool _trimStart;
    private bool _moved;

    private enum DragKind
    {
        None,
        Scrub,
        Move,
        Trim,
        Box,
    }

    public CutsceneTimelineControl()
    {
        Focusable = true;
        ClipToBounds = true;
        MinHeight = RulerHeight + TrackHeight * TrackCount + 8;
    }

    /// <summary>Pixels por segundo (zoom).</summary>
    public double PixelsPerSecond { get; private set; } = 120;

    /// <summary>O tempo no lado esquerdo da área das trilhas (rolagem).</summary>
    public double ScrollSeconds { get; private set; }

    public CutsceneEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor != null) _editor.Changed -= InvalidateVisual;
            _editor = value;
            if (_editor != null) _editor.Changed += InvalidateVisual;
            InvalidateVisual();
        }
    }

    /// <summary>Duplo clique numa trilha vazia: a janela acrescenta um item ali (trilha, tempo).</summary>
    public event Action<CutTrack, float>? AddRequested;

    /// <summary>Teclas que a janela trata (play, copiar...). Devolve true se tratou.</summary>
    public Func<Key, KeyModifiers, bool>? KeyHandler { get; set; }

    public void SetZoom(double pixelsPerSecond)
    {
        double center = TimeAt(HeaderWidth + (Bounds.Width - HeaderWidth) / 2);
        PixelsPerSecond = Math.Clamp(pixelsPerSecond, 10, 2000);
        ScrollTo(center - (Bounds.Width - HeaderWidth) / 2 / PixelsPerSecond);
    }

    public void ZoomBy(double factor) => SetZoom(PixelsPerSecond * factor);

    /// <summary>Enquadra a cena inteira na largura.</summary>
    public void ZoomToFit()
    {
        float d = _editor?.Current?.Duration ?? 5;
        double w = Math.Max(100, Bounds.Width - HeaderWidth - 16);
        PixelsPerSecond = Math.Clamp(w / Math.Max(0.5, d), 10, 2000);
        ScrollTo(0);
    }

    public void ScrollTo(double seconds)
    {
        float d = _editor?.Current?.Duration ?? 0;
        double visible = Math.Max(0.1, (Bounds.Width - HeaderWidth) / PixelsPerSecond);
        ScrollSeconds = Math.Clamp(seconds, 0, Math.Max(0, d - visible * 0.5));
        UpdateSnapDistance();
        InvalidateVisual();
    }

    /// <summary>Mantém a agulha à vista ao tocar.</summary>
    public void FollowPlayhead()
    {
        if (_editor == null) return;
        double x = XOf(_editor.Playhead);
        if (x > Bounds.Width - 20 || x < HeaderWidth) ScrollTo(_editor.Playhead - 0.1);
    }

    private void UpdateSnapDistance()
    {
        if (_editor != null) _editor.SnapDistance = (float)(6 / PixelsPerSecond);
    }

    public double XOf(double t) => HeaderWidth + (t - ScrollSeconds) * PixelsPerSecond;

    public double TimeAt(double x) => ScrollSeconds + (x - HeaderWidth) / PixelsPerSecond;

    public static double TrackY(CutTrack t) => RulerHeight + (int)t * TrackHeight;

    public static CutTrack? TrackAt(double y)
    {
        int i = (int)Math.Floor((y - RulerHeight) / TrackHeight);
        return y >= RulerHeight && i >= 0 && i < TrackCount ? (CutTrack)i : null;
    }

    /// <summary>O item sob o ponto (e se é a ponta de começo/fim de um clipe), ou null.</summary>
    public (object Item, int Edge)? HitTest(Point p)
    {
        if (_editor?.Current is not { } c || p.X < HeaderWidth || TrackAt(p.Y) is not { } tr) return null;
        (object Item, int Edge)? best = null;
        double bestD = double.MaxValue;
        foreach (var (track, it) in CutsceneEditor.AllItems(c))
        {
            if (track != tr) continue;
            double x0 = XOf(CutsceneEditor.Start(it)), x1 = XOf(CutsceneEditor.End(it));
            if (CutsceneEditor.IsClip(it))
            {
                if (Math.Abs(p.X - x0) <= EdgeGrab && x1 - x0 > EdgeGrab * 3) return (it, -1);
                if (Math.Abs(p.X - x1) <= EdgeGrab && x1 - x0 > EdgeGrab * 3) return (it, 1);
                if (p.X >= x0 && p.X <= x1) best ??= (it, 0);
            }
            else
            {
                double d = Math.Abs(p.X - x0);
                if (d <= 7 && d < bestD)
                {
                    bestD = d;
                    best = (it, 0);
                }
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ desenho

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        double w = Bounds.Width, h = Bounds.Height;
        ctx.FillRectangle(Back, new Rect(0, 0, w, h));
        CutsceneDef? c = _editor?.Current;
        // trilhas: fundo e nome
        for (int i = 0; i < TrackCount; i++)
        {
            double y = TrackY((CutTrack)i);
            ctx.FillRectangle(HeaderBack, new Rect(0, y, HeaderWidth, TrackHeight));
            ctx.DrawLine(LinePen, new Point(0, y + TrackHeight), new Point(w, y + TrackHeight));
            Text(ctx, TrackNames[i], new Point(6, y + 8), 11, new ImmutableSolidColorBrush(TrackColors[i]));
        }
        ctx.FillRectangle(RulerBack, new Rect(0, 0, w, RulerHeight));
        if (c == null)
        {
            Text(ctx, "Nenhuma cena: clique em \"➕ Nova cena\"", new Point(HeaderWidth + 10, RulerHeight + 8), 12, DimBrush);
            return;
        }
        using (ctx.PushClip(new Rect(HeaderWidth, 0, Math.Max(0, w - HeaderWidth), h)))
        {
            DrawRuler(ctx, c, w);
            // depois do fim da cena: escurecido
            double xe = XOf(c.Duration);
            if (xe < w) ctx.FillRectangle(OutBrush, new Rect(xe, RulerHeight, w - xe, h - RulerHeight));
            DrawItems(ctx, c);
            if (c.IsVideo)
            {
                Text(ctx, $"🎬 Esta cena toca o vídeo {c.Video} (as trilhas não são usadas; troque no inspetor)", new Point(HeaderWidth + 10, TrackY(CutTrack.Text) + 8), 12,
                    new ImmutableSolidColorBrush(Color.Parse("#F9E2AF")));
            }
            if (_drag == DragKind.Box)
            {
                ctx.DrawRectangle(null, BoxPen, new Rect(_press, _boxEnd).Normalize());
            }
            double xp = XOf(_editor!.Playhead);
            ctx.DrawLine(PlayPen, new Point(xp, 0), new Point(xp, h));
            var head = new StreamGeometry();
            using (StreamGeometryContext g = head.Open())
            {
                g.BeginFigure(new Point(xp - 6, 0), true);
                g.LineTo(new Point(xp + 6, 0));
                g.LineTo(new Point(xp, 9));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(PlayPen.Brush, null, head);
        }
    }

    private Point _boxEnd;

    private void DrawRuler(DrawingContext ctx, CutsceneDef c, double w)
    {
        // passo das marcas: o menor que deixa ~70 px entre os números
        double[] steps = [1.0 / 60, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30];
        double step = steps.FirstOrDefault(s => s * PixelsPerSecond >= 70, 30);
        double t0 = Math.Floor(ScrollSeconds / step) * step;
        for (double t = t0; XOf(t) < w && t <= c.Duration + 1e-6; t += step)
        {
            double x = XOf(t);
            ctx.DrawLine(TickPen, new Point(x, 12), new Point(x, RulerHeight));
            ctx.DrawLine(LinePen, new Point(x, RulerHeight), new Point(x, Bounds.Height));
            Text(ctx, Timecode(t, step < 0.1), new Point(x + 3, 2), 10, DimBrush);
            for (int k = 1; k < 4; k++)
            {
                double xs = XOf(t + step * k / 4);
                if (t + step * k / 4 <= c.Duration) ctx.DrawLine(TickPen, new Point(xs, 17), new Point(xs, RulerHeight));
            }
        }
    }

    private void DrawItems(DrawingContext ctx, CutsceneDef c)
    {
        var sel = _editor!.Selection;
        // ligação entre os pontos-chave (a câmera/jogador anda entre eles)
        foreach (CutTrack tr in new[] { CutTrack.Camera, CutTrack.Actor })
        {
            var keys = CutsceneEditor.AllItems(c).Where(x => x.Track == tr).Select(x => CutsceneEditor.Start(x.Item)).ToList();
            double ym = TrackY(tr) + TrackHeight / 2;
            var pen = new Pen(new ImmutableSolidColorBrush(Color.FromArgb(110, TrackColors[(int)tr].R, TrackColors[(int)tr].G, TrackColors[(int)tr].B)), 2);
            for (int i = 0; i + 1 < keys.Count; i++) ctx.DrawLine(pen, new Point(XOf(keys[i]), ym), new Point(XOf(keys[i + 1]), ym));
        }
        foreach (var (tr, it) in CutsceneEditor.AllItems(c))
        {
            Color col = TrackColors[(int)tr];
            bool selected = sel.Contains(it);
            double y = TrackY(tr);
            if (CutsceneEditor.IsClip(it))
            {
                double x0 = XOf(CutsceneEditor.Start(it)), x1 = XOf(CutsceneEditor.End(it));
                var r = new Rect(x0, y + 4, Math.Max(2, x1 - x0), TrackHeight - 8);
                IBrush fill;
                if (it is FadeClip f)
                {
                    // o fade desenhado como rampa: claro = tela à mostra, escuro = coberta
                    bool from = f.Kind is FadeKind.DoPreto or FadeKind.DoBranco;
                    bool white = f.Kind is FadeKind.DoBranco or FadeKind.ParaBranco;
                    Color cover = white ? Colors.White : Colors.Black, clear = Color.Parse("#585B70");
                    fill = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                        GradientStops = { new GradientStop(from ? cover : clear, 0), new GradientStop(from ? clear : cover, 1) },
                    };
                }
                else
                {
                    fill = new ImmutableSolidColorBrush(Color.FromArgb(200, col.R, col.G, col.B));
                }
                ctx.DrawRectangle(fill, selected ? SelPen : new Pen(new ImmutableSolidColorBrush(col), 1), r, 3, 3);
                string label = it switch
                {
                    TextClip t => (string.IsNullOrEmpty(t.Speaker) ? string.Empty : t.Speaker + ": ") + string.Join(" / ", t.Lines),
                    FadeClip f2 => f2.Kind switch
                    {
                        FadeKind.DoPreto => "do preto",
                        FadeKind.ParaPreto => "para o preto",
                        FadeKind.DoBranco => "do branco",
                        _ => "para o branco",
                    },
                    _ => string.Empty,
                };
                using (ctx.PushClip(r))
                {
                    Text(ctx, label, new Point(x0 + 5, y + 8), 10, it is FadeClip ? TextBrush : new ImmutableSolidColorBrush(Color.Parse("#11111B")));
                }
                if (selected)
                {
                    ctx.FillRectangle(Brushes.White, new Rect(x0, y + 4, 3, TrackHeight - 8));
                    ctx.FillRectangle(Brushes.White, new Rect(x1 - 3, y + 4, 3, TrackHeight - 8));
                }
            }
            else
            {
                double x = XOf(CutsceneEditor.Start(it)), ym = y + TrackHeight / 2;
                var g = new StreamGeometry();
                using (StreamGeometryContext s = g.Open())
                {
                    double r = selected ? 7 : 6;
                    s.BeginFigure(new Point(x, ym - r), true);
                    s.LineTo(new Point(x + r, ym));
                    s.LineTo(new Point(x, ym + r));
                    s.LineTo(new Point(x - r, ym));
                    s.EndFigure(true);
                }
                bool ease = it is CameraKey ck ? ck.Ease == CutsceneEase.Suave : it is ActorKey ak && ak.Ease == CutsceneEase.Suave;
                ctx.DrawGeometry(new ImmutableSolidColorBrush(col), selected ? SelPen : (ease ? null : new Pen(Brushes.Black, 1)), g);
                string label = it switch
                {
                    SoundCue sc => sc.Sound,
                    ShakeCue sk => string.Create(CultureInfo.InvariantCulture, $"{sk.Amount * 100:0}%"),
                    MusicCue mc => string.Create(CultureInfo.InvariantCulture, $"♪{mc.Volume}%"),
                    ActorKey a => a.Clip,
                    _ => string.Empty,
                };
                if (label.Length > 0) Text(ctx, label, new Point(x + 9, y + 9), 10, TextBrush);
            }
        }
    }

    private static void Text(DrawingContext ctx, string s, Point at, double size, IBrush brush) =>
        ctx.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush), at);

    /// <summary>"m:ss.mmm" (ou "m:ss.d" com passo grande).</summary>
    public static string Timecode(double t, bool ms = true)
    {
        int m = (int)(t / 60);
        double s = t - m * 60;
        return ms ? string.Create(CultureInfo.InvariantCulture, $"{m}:{s:00.000}") : string.Create(CultureInfo.InvariantCulture, $"{m}:{s:00.0}");
    }

    // ------------------------------------------------------------------ mouse e teclado

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_editor?.Current is not { } c) return;
        Point p = e.GetPosition(this);
        PointerPointProperties props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed) return;
        bool add = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _press = p;
        _moved = false;
        if (p.Y < RulerHeight && p.X >= HeaderWidth)
        {
            _drag = DragKind.Scrub;
            _editor.SetPlayhead((float)TimeAt(p.X));
        }
        else if (HitTest(p) is { } hit)
        {
            if (e.ClickCount == 2)
            {
                // duplo clique num ponto-chave: a agulha vai até ele
                _editor.Select(hit.Item);
                _editor.SetPlayhead(CutsceneEditor.Start(hit.Item));
                e.Handled = true;
                return;
            }
            if (!_editor.Selection.Contains(hit.Item) || add) _editor.Select(hit.Item, add);
            if (_editor.Selection.Contains(hit.Item) && _editor.BeginDrag())
            {
                _drag = hit.Edge != 0 ? DragKind.Trim : DragKind.Move;
                _trimItem = hit.Item;
                _trimStart = hit.Edge < 0;
            }
        }
        else if (p.X >= HeaderWidth && TrackAt(p.Y) is { } tr)
        {
            if (e.ClickCount == 2)
            {
                AddRequested?.Invoke(tr, _editor.Snap((float)TimeAt(p.X)));
                e.Handled = true;
                return;
            }
            if (!add) _editor.Select(null);
            _drag = DragKind.Box;
            _boxEnd = p;
        }
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point p = e.GetPosition(this);
        Cursor = HitTest(p) is { Edge: not 0 } ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
        if (_editor == null || _drag == DragKind.None) return;
        if (Math.Abs(p.X - _press.X) + Math.Abs(p.Y - _press.Y) > 2) _moved = true;
        switch (_drag)
        {
            case DragKind.Scrub:
                _editor.SetPlayhead((float)TimeAt(p.X));
                break;
            case DragKind.Move:
                if (_moved) _editor.DragMove((float)((p.X - _press.X) / PixelsPerSecond));
                break;
            case DragKind.Trim:
                if (_moved && _trimItem != null) _editor.DragTrim(_trimItem, _trimStart, (float)TimeAt(p.X));
                break;
            case DragKind.Box:
                _boxEnd = p;
                InvalidateVisual();
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_editor == null) return;
        Point p = e.GetPosition(this);
        if (_drag is DragKind.Move or DragKind.Trim) _editor.EndDrag();
        if (_drag == DragKind.Box)
        {
            if (_moved)
            {
                var tracks = new List<CutTrack>();
                double y0 = Math.Min(_press.Y, p.Y), y1 = Math.Max(_press.Y, p.Y);
                for (int i = 0; i < TrackCount; i++)
                {
                    double ty = TrackY((CutTrack)i);
                    if (ty + TrackHeight >= y0 && ty <= y1) tracks.Add((CutTrack)i);
                }
                _editor.SelectRange((float)TimeAt(_press.X), (float)TimeAt(p.X), tracks, e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            }
            else
            {
                _editor.SetPlayhead(_editor.Snap((float)TimeAt(p.X))); // clique no vazio: a agulha vai até lá
            }
        }
        _drag = DragKind.None;
        _trimItem = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            ZoomBy(e.Delta.Y > 0 ? 1.25 : 0.8);
        }
        else
        {
            double d = e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
            ScrollTo(ScrollSeconds - d * 60 / PixelsPerSecond);
        }
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_drag != DragKind.None && e.Key == Key.Escape)
        {
            _editor?.EndDrag(cancel: true);
            _drag = DragKind.None;
            e.Handled = true;
            return;
        }
        if (KeyHandler?.Invoke(e.Key, e.KeyModifiers) == true) e.Handled = true;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateSnapDistance();
    }
}
