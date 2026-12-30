using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Input;

namespace Ps1Engine.Studio;

/// <summary>
/// Controle do PS1 (DualShock) desenhado e clicável, para simular o jogo na aba Controles: clicar num botão aperta e
/// solta (dá para segurar vários, como R2 + ✕); arrastar um analógico inclina (volta ao centro ao soltar); o botão
/// ANALOG liga o modo analógico (luz vermelha), como no console. Os botões da ação escolhida ficam destacados.
/// </summary>
public sealed class PadView : Control
{
    private const double W = 440, H = 250;
    private const double StickRange = 16; // deslocamento máximo do analógico no desenho

    private sealed record Hit(PadButton Button, Rect Box, bool Round, string Text);

    private static readonly Hit[] Hits =
    [
        new(PadButton.L2, new Rect(70, 4, 72, 16), false, "L2"),
        new(PadButton.L1, new Rect(70, 22, 72, 16), false, "L1"),
        new(PadButton.R2, new Rect(298, 4, 72, 16), false, "R2"),
        new(PadButton.R1, new Rect(298, 22, 72, 16), false, "R1"),
        new(PadButton.Up, new Rect(103, 60, 24, 26), false, "▲"),
        new(PadButton.Down, new Rect(103, 104, 24, 26), false, "▼"),
        new(PadButton.Left, new Rect(78, 83, 26, 24), false, "◀"),
        new(PadButton.Right, new Rect(126, 83, 26, 24), false, "▶"),
        new(PadButton.Triangle, new Rect(312, 55, 26, 26), true, "△"),
        new(PadButton.Circle, new Rect(339, 82, 26, 26), true, "○"),
        new(PadButton.Cross, new Rect(312, 109, 26, 26), true, "✕"),
        new(PadButton.Square, new Rect(285, 82, 26, 26), true, "□"),
        new(PadButton.Select, new Rect(180, 88, 32, 12), false, "SELECT"),
        new(PadButton.Start, new Rect(228, 88, 32, 12), false, "START"),
        new(PadButton.L3, new Rect(150, 214, 40, 14), false, "L3"),
        new(PadButton.R3, new Rect(250, 214, 40, 14), false, "R3"),
    ];

    private static readonly Point LeftStick = new(170, 168), RightStick = new(270, 168);
    private static readonly Rect AnalogBox = new(210, 112, 20, 20);

    private PadButton _pressed;
    private PadButton _highlight;
    private bool _analogMode;
    private byte _lx = 128, _ly = 128, _rx = 128, _ry = 128;
    private int _dragStick = -1; // 0 esquerdo, 1 direito

    /// <summary>Algo mudou (botão, analógico, modo).</summary>
    public event EventHandler? Changed;

    /// <summary>Um botão foi clicado (para mostrar o que ele faz).</summary>
    public event EventHandler<PadButton>? ButtonClicked;

    public PadButton Pressed
    {
        get => _pressed;
        set
        {
            _pressed = value;
            InvalidateVisual();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public PadButton Highlight
    {
        get => _highlight;
        set
        {
            _highlight = value;
            InvalidateVisual();
        }
    }

    public bool AnalogMode
    {
        get => _analogMode;
        set
        {
            _analogMode = value;
            InvalidateVisual();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public PadSnapshot Snapshot => new(_pressed, _analogMode, _lx, _ly, _rx, _ry);

    /// <summary>Inclina um analógico (0..255, centro 128).</summary>
    public void SetStick(int stick, byte x, byte y)
    {
        if (stick == 0) (_lx, _ly) = (x, y);
        else (_rx, _ry) = (x, y);
        InvalidateVisual();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Solta tudo e centraliza os analógicos.</summary>
    public void ReleaseAll()
    {
        _pressed = PadButton.None;
        _lx = _ly = _rx = _ry = 128;
        InvalidateVisual();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public PadView()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override Size MeasureOverride(Size availableSize) => new(W, H);

    private double Scale => Math.Min(Bounds.Width / W, Bounds.Height / H);

    private Point ToPad(Point p)
    {
        double s = Scale;
        double ox = (Bounds.Width - W * s) / 2, oy = (Bounds.Height - H * s) / 2;
        return new Point((p.X - ox) / s, (p.Y - oy) / s);
    }

    private static bool Inside(Hit h, Point p)
    {
        if (!h.Round) return h.Box.Contains(p);
        Point c = h.Box.Center;
        double r = h.Box.Width / 2;
        return (p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y) <= r * r;
    }

    private (byte X, byte Y) StickValue(int stick) => stick == 0 ? (_lx, _ly) : (_rx, _ry);

    private Point KnobCenter(int stick)
    {
        (byte x, byte y) = StickValue(stick);
        Point c = stick == 0 ? LeftStick : RightStick;
        return new Point(c.X + (x - 128) / 128.0 * StickRange, c.Y + (y - 128) / 128.0 * StickRange);
    }

    /// <summary>Clique no ponto do desenho (coordenadas do controle 440×250). Usado também pelos testes.</summary>
    public void ClickAt(Point padPoint)
    {
        foreach (Hit h in Hits)
        {
            if (!Inside(h, padPoint)) continue;
            _pressed ^= h.Button;
            InvalidateVisual();
            ButtonClicked?.Invoke(this, h.Button);
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (AnalogBox.Contains(padPoint)) AnalogMode = !AnalogMode;
    }

    /// <summary>Centro do botão no desenho (para os testes clicarem).</summary>
    public static Point CenterOf(PadButton b)
    {
        foreach (Hit h in Hits) if (h.Button == b) return h.Box.Center;
        throw new ArgumentException("botão sem desenho", nameof(b));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point p = ToPad(e.GetPosition(this));
        for (int s = 0; s < 2; s++)
        {
            Point k = KnobCenter(s);
            if ((p.X - k.X) * (p.X - k.X) + (p.Y - k.Y) * (p.Y - k.Y) <= 20 * 20)
            {
                _dragStick = s;
                e.Pointer.Capture(this);
                MoveStick(p);
                return;
            }
        }
        ClickAt(p);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragStick >= 0) MoveStick(ToPad(e.GetPosition(this)));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragStick < 0) return;
        SetStick(_dragStick, 128, 128); // mola: volta ao centro
        _dragStick = -1;
        e.Pointer.Capture(null);
    }

    private void MoveStick(Point p)
    {
        Point c = _dragStick == 0 ? LeftStick : RightStick;
        double dx = (p.X - c.X) / StickRange, dy = (p.Y - c.Y) / StickRange;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len > 1)
        {
            dx /= len;
            dy /= len;
        }
        static byte B(double v) => (byte)Math.Clamp((int)Math.Round(128 + v * 128), 0, 255);
        SetStick(_dragStick, B(dx), B(dy));
    }

    private static readonly IBrush Body = new SolidColorBrush(Color.FromRgb(0xB8, 0xBC, 0xC4));
    private static readonly IBrush BodyDark = new SolidColorBrush(Color.FromRgb(0x8E, 0x93, 0x9C));
    private static readonly IBrush Key = new SolidColorBrush(Color.FromRgb(0x3A, 0x3D, 0x45));
    private static readonly IBrush KeyPressed = new SolidColorBrush(Color.FromRgb(0x89, 0xB4, 0xFA));
    private static readonly IPen HighlightPen = new Pen(new SolidColorBrush(Color.FromRgb(0xF9, 0xE2, 0xAF)), 2.5);
    private static readonly IPen Outline = new Pen(new SolidColorBrush(Color.FromRgb(0x50, 0x54, 0x5C)), 1);
    private static readonly Dictionary<PadButton, IBrush> SymbolColor = new()
    {
        [PadButton.Triangle] = new SolidColorBrush(Color.FromRgb(0x4F, 0xD1, 0xA5)),
        [PadButton.Circle] = new SolidColorBrush(Color.FromRgb(0xF3, 0x6B, 0x7F)),
        [PadButton.Cross] = new SolidColorBrush(Color.FromRgb(0x7E, 0xA8, 0xF8)),
        [PadButton.Square] = new SolidColorBrush(Color.FromRgb(0xE8, 0x8F, 0xD8)),
    };

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        double s = Scale;
        double ox = (Bounds.Width - W * s) / 2, oy = (Bounds.Height - H * s) / 2;
        using var _ = ctx.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy));

        // corpo e pegadores
        ctx.DrawRectangle(BodyDark, null, new Rect(64, 30, 312, 20), 8, 8);
        ctx.DrawRectangle(Body, Outline, new Rect(52, 40, 336, 110), 40, 40);
        ctx.DrawEllipse(Body, Outline, new Point(105, 160), 52, 72);
        ctx.DrawEllipse(Body, Outline, new Point(335, 160), 52, 72);
        ctx.DrawRectangle(Body, null, new Rect(80, 60, 280, 88), 30, 30);
        ctx.DrawEllipse(BodyDark, null, new Point(115, 95), 44, 44);
        ctx.DrawEllipse(BodyDark, null, new Point(325, 95), 44, 44);

        // analógicos
        for (int st = 0; st < 2; st++)
        {
            Point c = st == 0 ? LeftStick : RightStick;
            ctx.DrawEllipse(BodyDark, Outline, c, 30, 30);
            ctx.DrawEllipse(Key, Outline, KnobCenter(st), 18, 18);
            ctx.DrawEllipse(null, new Pen(Brushes.Gray, 1), KnobCenter(st), 11, 11);
        }

        // ANALOG e a luz
        bool on = _analogMode;
        ctx.DrawEllipse(on ? Brushes.Red : new SolidColorBrush(Color.FromRgb(0x55, 0x22, 0x22)), Outline, new Point(220, 106), 4, 4);
        ctx.DrawEllipse(Key, Outline, AnalogBox.Center, 8, 8);
        DrawText(ctx, "ANALOG", new Point(220, 134), 7, Brushes.Black);

        foreach (Hit h in Hits)
        {
            bool down = (_pressed & h.Button) != 0;
            IBrush fill = down ? KeyPressed : Key;
            IPen? pen = (_highlight & h.Button) != 0 ? HighlightPen : Outline;
            if (h.Round) ctx.DrawEllipse(fill, pen, h.Box.Center, h.Box.Width / 2, h.Box.Height / 2);
            else ctx.DrawRectangle(fill, pen, h.Box, 4, 4);
            IBrush textBrush = down ? Brushes.Black : SymbolColor.GetValueOrDefault(h.Button, Brushes.White);
            DrawText(ctx, h.Text, h.Box.Center, h.Text.Length > 2 ? 7 : 13, textBrush);
        }
    }

    private static void DrawText(DrawingContext ctx, string text, Point center, double size, IBrush brush)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
        ctx.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }
}
