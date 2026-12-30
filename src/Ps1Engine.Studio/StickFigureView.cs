using System;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// Vista do boneco palito (aba Controles): ossos, juntas e cabeça, em 3D com a câmera girando em volta (arrastar).
/// Eixos do PS1: Y para baixo, o personagem olha para +Z (de frente para a câmera no ângulo inicial).
/// </summary>
public sealed class StickFigureView : Control
{
    private StickPose? _pose;
    private double _yaw = 35, _pitch = 12;
    private Point? _drag;

    public StickPose? Pose
    {
        get => _pose;
        set
        {
            _pose = value;
            InvalidateVisual();
        }
    }

    /// <summary>Texto no canto (ação e animação).</summary>
    public string Caption { get; set; } = string.Empty;

    public StickFigureView()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag is not { } d) return;
        Point p = e.GetPosition(this);
        _yaw += (p.X - d.X) * 0.6;
        _pitch = Math.Clamp(_pitch + (p.Y - d.Y) * 0.3, -10, 60);
        _drag = p;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = null;
        e.Pointer.Capture(null);
    }

    private Point Project(Vector3 v)
    {
        double yaw = _yaw * Math.PI / 180, pitch = _pitch * Math.PI / 180;
        double x = v.X * Math.Cos(yaw) + v.Z * Math.Sin(yaw);
        double z = -v.X * Math.Sin(yaw) + v.Z * Math.Cos(yaw);
        double y = v.Y * Math.Cos(pitch) + z * Math.Sin(pitch);
        double s = Bounds.Height / 2.6;
        // câmera na frente (+Z) olhando para o personagem: a direita dele (+X) fica à esquerda da tela
        return new Point(Bounds.Width / 2 - x * s, Bounds.Height * 0.86 + y * s);
    }

    private static readonly IPen Grid = new Pen(new SolidColorBrush(Color.FromRgb(0x31, 0x32, 0x44)), 1);
    private static readonly IPen BonePen = new Pen(new SolidColorBrush(Color.FromRgb(0x89, 0xB4, 0xFA)), 4, lineCap: PenLineCap.Round);
    private static readonly IPen PropPen = new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9C, 0xA8)), 5, lineCap: PenLineCap.Round);
    private static readonly IBrush JointBrush = new SolidColorBrush(Color.FromRgb(0xF9, 0xE2, 0xAF));
    private static readonly IPen HeadPen = new Pen(new SolidColorBrush(Color.FromRgb(0x89, 0xB4, 0xFA)), 3);

    public override void Render(DrawingContext context)
    {
        DrawingContext ctx = context;
        ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x25)), null, new Rect(Bounds.Size));
        for (int i = -4; i <= 4; i++)
        {
            float t = i * 0.25f;
            ctx.DrawLine(Grid, Project(new Vector3(t, 0, -1)), Project(new Vector3(t, 0, 1)));
            ctx.DrawLine(Grid, Project(new Vector3(-1, 0, t)), Project(new Vector3(1, 0, t)));
        }
        // seta da frente do personagem (+Z)
        ctx.DrawLine(new Pen(Brushes.SeaGreen, 2), Project(new Vector3(0, 0, 0.3f)), Project(new Vector3(0, 0, 0.8f)));
        if (_pose is { } pose)
        {
            foreach (StickBone b in pose.Bones) ctx.DrawLine(b.Prop ? PropPen : BonePen, Project(b.A), Project(b.B));
            foreach (Vector3 j in pose.Joints) ctx.DrawEllipse(JointBrush, null, Project(j), 3.5, 3.5);
            if (pose.HeadCenter is { } h)
            {
                double r = pose.HeadRadius * Bounds.Height / 2.6;
                ctx.DrawEllipse(null, HeadPen, Project(h), r, r);
            }
        }
        if (Caption.Length > 0)
        {
            var ft = new FormattedText(Caption, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, Brushes.White);
            ctx.DrawText(ft, new Point(8, 6));
        }
    }
}
