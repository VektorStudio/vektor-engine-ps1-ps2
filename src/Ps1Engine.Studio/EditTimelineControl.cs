using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Studio;

/// <summary>
/// A linha do tempo do editor de vídeo: régua, agulha e as faixas da edição (vídeo, imagem/GIF, som, legenda, título),
/// uma por linha, de cima para baixo na ordem da lista (a de cima da lista fica atrás na imagem). Clicar na régua move a
/// agulha; clicar num pedaço seleciona; arrastar move (com ímã, e para outra faixa do mesmo tipo); arrastar a ponta
/// apara (a da esquerda corta a origem junto); duplo clique no vazio de uma faixa de texto acrescenta um texto ali.
/// Rodinha: rolar; Ctrl+rodinha: zoom. O trabalho fica no <see cref="VideoEditEditor"/>.
/// </summary>
public sealed class EditTimelineControl : Control
{
    public const double HeaderWidth = 110, RulerHeight = 22, TrackHeight = 34, EdgeGrab = 5;

    private static readonly Color[] KindColors =
    [
        Color.Parse("#89B4FA"), Color.Parse("#94E2D5"), Color.Parse("#CBA6F7"), Color.Parse("#F9E2AF"), Color.Parse("#FAB387"),
    ];

    private static readonly string[] KindIcons = ["🎬", "🖼", "🔊", "💬", "🔤"];

    private static readonly IBrush Back = new ImmutableSolidColorBrush(Color.Parse("#181825"));
    private static readonly IBrush HeaderBack = new ImmutableSolidColorBrush(Color.Parse("#11111B"));
    private static readonly IBrush SelHeaderBack = new ImmutableSolidColorBrush(Color.Parse("#313244"));
    private static readonly IBrush RulerBack = new ImmutableSolidColorBrush(Color.Parse("#1E1E2E"));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.Parse("#CDD6F4"));
    private static readonly IBrush DarkText = new ImmutableSolidColorBrush(Color.Parse("#11111B"));
    private static readonly IBrush DimBrush = new ImmutableSolidColorBrush(Color.Parse("#6C7086"));
    private static readonly IBrush MutedBrush = new ImmutableSolidColorBrush(Color.FromArgb(140, 17, 17, 27));
    private static readonly IPen LinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#313244")), 1);
    private static readonly IPen TickPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#585B70")), 1);
    private static readonly ImmutablePen PlayPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#F38BA8")), 2);
    private static readonly IPen SelPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White), 2);
    private static readonly IPen FadePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(200, 17, 17, 27)), 1.5);

    private VideoEditEditor? _editor;
    private DragKind _drag;
    private Point _press;
    private double _pressStart;
    private bool _trimLeft, _moved;

    private enum DragKind
    {
        None,
        Scrub,
        Move,
        Trim,
    }

    public EditTimelineControl()
    {
        Focusable = true;
        ClipToBounds = true;
        MinHeight = RulerHeight + TrackHeight * 4 + 8;
    }

    public double PixelsPerSecond { get; private set; } = 60;

    public double ScrollSeconds { get; private set; }

    public VideoEditEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor != null) _editor.Changed -= OnChanged;
            _editor = value;
            if (_editor != null) _editor.Changed += OnChanged;
            OnChanged();
        }
    }

    /// <summary>Duplo clique no vazio de uma faixa (faixa, tempo): a janela acrescenta algo ali.</summary>
    public event Action<int, double>? AddRequested;

    /// <summary>A agulha mudou pelo mouse.</summary>
    public event Action? PlayheadMoved;

    public Func<Key, KeyModifiers, bool>? KeyHandler { get; set; }

    private void OnChanged()
    {
        int n = _editor?.Edit.Tracks.Count ?? 4;
        MinHeight = RulerHeight + TrackHeight * Math.Max(4, n) + 8;
        Height = MinHeight;
        InvalidateVisual();
    }

    private double Duration => Math.Max(5, (_editor?.Edit.Duration ?? 0) + 2);

    public void SetZoom(double pps)
    {
        PixelsPerSecond = Math.Clamp(pps, 4, 1500);
        UpdateSnap();
        ScrollTo(ScrollSeconds);
    }

    public void ZoomBy(double factor) => SetZoom(PixelsPerSecond * factor);

    public void ZoomToFit()
    {
        double w = Math.Max(100, Bounds.Width - HeaderWidth - 16);
        PixelsPerSecond = Math.Clamp(w / Math.Max(1, (_editor?.Edit.Duration ?? 5) + 0.5), 4, 1500);
        UpdateSnap();
        ScrollTo(0);
    }

    public void ScrollTo(double seconds)
    {
        double visible = Math.Max(0.1, (Bounds.Width - HeaderWidth) / PixelsPerSecond);
        ScrollSeconds = Math.Clamp(seconds, 0, Math.Max(0, Duration - visible * 0.5));
        InvalidateVisual();
    }

    public void FollowPlayhead()
    {
        if (_editor == null) return;
        double x = XOf(_editor.Playhead);
        if (x > Bounds.Width - 20 || x < HeaderWidth) ScrollTo(_editor.Playhead - 0.2);
    }

    private void UpdateSnap()
    {
        if (_editor != null) _editor.SnapDistance = 6 / PixelsPerSecond;
    }

    public double XOf(double t) => HeaderWidth + (t - ScrollSeconds) * PixelsPerSecond;

    public double TimeAt(double x) => ScrollSeconds + (x - HeaderWidth) / PixelsPerSecond;

    public static double TrackY(int i) => RulerHeight + i * TrackHeight;

    public int TrackAt(double y)
    {
        int i = (int)Math.Floor((y - RulerHeight) / TrackHeight);
        return _editor != null && y >= RulerHeight && i < _editor.Edit.Tracks.Count ? i : -1;
    }

    /// <summary>(faixa, pedaço, borda: -1 começo, +1 fim, 0 meio) sob o ponto.</summary>
    public (int Track, int Clip, int Edge)? HitTest(Point p)
    {
        if (_editor == null || p.X < HeaderWidth) return null;
        int tr = TrackAt(p.Y);
        if (tr < 0) return null;
        var clips = _editor.Edit.Tracks[tr].Clips;
        for (int i = clips.Count - 1; i >= 0; i--)
        {
            double x0 = XOf(clips[i].Start), x1 = XOf(clips[i].End);
            if (p.X < x0 - EdgeGrab || p.X > x1 + EdgeGrab) continue;
            int edge = Math.Abs(p.X - x0) <= EdgeGrab ? -1 : Math.Abs(p.X - x1) <= EdgeGrab ? 1 : 0;
            return (tr, i, edge);
        }
        return null;
    }

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        double w = Bounds.Width, h = Bounds.Height;
        ctx.FillRectangle(Back, new Rect(0, 0, w, h));
        ctx.FillRectangle(RulerBack, new Rect(0, 0, w, RulerHeight));
        if (_editor == null) return;
        VideoEdit e = _editor.Edit;
        for (int i = 0; i < e.Tracks.Count; i++)
        {
            EditTrack t = e.Tracks[i];
            double y = TrackY(i);
            ctx.FillRectangle(i == _editor.Track ? SelHeaderBack : HeaderBack, new Rect(0, y, HeaderWidth, TrackHeight));
            ctx.DrawLine(LinePen, new Point(0, y + TrackHeight), new Point(w, y + TrackHeight));
            Text(ctx, $"{KindIcons[(int)t.Kind]} {t.Name}{(t.Muted ? " (desligada)" : string.Empty)}", new Point(5, y + 10), 11,
                new ImmutableSolidColorBrush(KindColors[(int)t.Kind]));
        }
        using (ctx.PushClip(new Rect(HeaderWidth, 0, Math.Max(0, w - HeaderWidth), h)))
        {
            DrawRuler(ctx, w);
            for (int i = 0; i < e.Tracks.Count; i++) DrawTrack(ctx, i);
            double xp = XOf(_editor.Playhead);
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
        if (e.Tracks.Count == 0) Text(ctx, "Nenhuma faixa: use os botões de acrescentar", new Point(HeaderWidth + 10, RulerHeight + 10), 12, DimBrush);
    }

    private void DrawRuler(DrawingContext ctx, double w)
    {
        double[] steps = [0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60, 120];
        double step = steps.FirstOrDefault(s => s * PixelsPerSecond >= 70, 120);
        double t0 = Math.Floor(ScrollSeconds / step) * step;
        for (double t = t0; XOf(t) < w; t += step)
        {
            double x = XOf(t);
            ctx.DrawLine(TickPen, new Point(x, 12), new Point(x, RulerHeight));
            ctx.DrawLine(LinePen, new Point(x, RulerHeight), new Point(x, Bounds.Height));
            Text(ctx, CutsceneTimelineControl.Timecode(t, step < 1), new Point(x + 3, 2), 10, DimBrush);
        }
    }

    private void DrawTrack(DrawingContext ctx, int ti)
    {
        EditTrack t = _editor!.Edit.Tracks[ti];
        Color col = KindColors[(int)t.Kind];
        double y = TrackY(ti);
        for (int i = 0; i < t.Clips.Count; i++)
        {
            EditClip c = t.Clips[i];
            double x0 = XOf(c.Start), x1 = XOf(c.End);
            if (x1 < HeaderWidth || x0 > Bounds.Width) continue;
            bool sel = ti == _editor.Track && i == _editor.Clip;
            var r = new Rect(x0, y + 3, Math.Max(2, x1 - x0), TrackHeight - 6);
            ctx.DrawRectangle(new ImmutableSolidColorBrush(Color.FromArgb(210, col.R, col.G, col.B)), sel ? SelPen : new Pen(new ImmutableSolidColorBrush(col), 1), r, 3, 3);
            // entrada e saída suaves: rampas
            if (c.FadeIn > 0) ctx.DrawLine(FadePen, new Point(x0, r.Bottom), new Point(XOf(c.Start + c.FadeIn), r.Top));
            if (c.FadeOut > 0) ctx.DrawLine(FadePen, new Point(XOf(c.End - c.FadeOut), r.Top), new Point(x1, r.Bottom));
            string label = t.Kind is EditTrackKind.Legenda or EditTrackKind.Titulo ? c.Text.Replace('\n', ' ') : Path.GetFileName(c.Source);
            if (t.Kind is EditTrackKind.Video or EditTrackKind.Audio && c.Volume != 100) label += $"  🔊{c.Volume}%";
            using (ctx.PushClip(r))
            {
                Text(ctx, label, new Point(x0 + 5, y + 10), 10, DarkText);
            }
            if (sel)
            {
                ctx.FillRectangle(Brushes.White, new Rect(x0, y + 3, 3, TrackHeight - 6));
                ctx.FillRectangle(Brushes.White, new Rect(x1 - 3, y + 3, 3, TrackHeight - 6));
            }
        }
        if (t.Muted) ctx.FillRectangle(MutedBrush, new Rect(HeaderWidth, y, Bounds.Width, TrackHeight));
    }

    private static void Text(DrawingContext ctx, string s, Point at, double size, IBrush brush) =>
        ctx.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush), at);

    // ------------------------------------------------------------------ mouse e teclado

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_editor == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Point p = e.GetPosition(this);
        _press = p;
        _moved = false;
        if (p.Y < RulerHeight && p.X >= HeaderWidth)
        {
            _drag = DragKind.Scrub;
            _editor.Playhead = Math.Max(0, TimeAt(p.X));
            PlayheadMoved?.Invoke();
            InvalidateVisual();
        }
        else if (p.X < HeaderWidth)
        {
            int tr = TrackAt(p.Y);
            if (tr >= 0) _editor.Select(tr, -1);
        }
        else if (HitTest(p) is { } hit)
        {
            _editor.Select(hit.Track, hit.Clip);
            if (e.ClickCount == 2)
            {
                _editor.Playhead = _editor.Selected!.Start;
                PlayheadMoved?.Invoke();
                e.Handled = true;
                return;
            }
            _editor.BeginDrag();
            _drag = hit.Edge != 0 ? DragKind.Trim : DragKind.Move;
            _trimLeft = hit.Edge < 0;
            _pressStart = _editor.Selected!.Start;
        }
        else if (TrackAt(p.Y) is int tr2 and >= 0)
        {
            if (e.ClickCount == 2)
            {
                AddRequested?.Invoke(tr2, Math.Max(0, _editor.Snap(TimeAt(p.X))));
                e.Handled = true;
                return;
            }
            _editor.Select(tr2, -1);
            _editor.Playhead = Math.Max(0, _editor.Snap(TimeAt(p.X)));
            PlayheadMoved?.Invoke();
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
                _editor.Playhead = Math.Max(0, TimeAt(p.X));
                PlayheadMoved?.Invoke();
                InvalidateVisual();
                break;
            case DragKind.Move:
                if (_moved) _editor.DragMove(_pressStart + (p.X - _press.X) / PixelsPerSecond, TrackAt(p.Y));
                break;
            case DragKind.Trim:
                if (_moved) _editor.DragTrim(_trimLeft, TimeAt(p.X));
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_editor != null && _drag is DragKind.Move or DragKind.Trim) _editor.EndDrag();
        _drag = DragKind.None;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) ZoomBy(e.Delta.Y > 0 ? 1.25 : 0.8);
        else ScrollTo(ScrollSeconds - (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * 60 / PixelsPerSecond);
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
        UpdateSnap();
    }
}
