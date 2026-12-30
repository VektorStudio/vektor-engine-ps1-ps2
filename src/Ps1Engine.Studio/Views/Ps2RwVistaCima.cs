using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// HE16 (22/11/2026): a vista de cima da 🧱 Sala RenderWare: o plano x/z com a grade de 1 m, cada cópia (ou o modelo sem
/// cópias) como um ponto com a caixa do modelo girada e a seta da frente (+z vai para (sen, cos), como no rw.h). O clique
/// avisa o ponto do chão (<see cref="Clicou"/>); a roda aproxima.
/// </summary>
public sealed class Ps2RwVistaCima : Control
{
    private static readonly IBrush Fundo = Tema.Pincel("#11111B");
    private static readonly IPen PenGrade = new Pen(Tema.Pincel("#313244"), 1);
    private static readonly IPen PenEixoX = new Pen(Tema.Pincel("#F38BA8"), 1.5);
    private static readonly IPen PenEixoZ = new Pen(Tema.Pincel("#89B4FA"), 1.5);
    private static readonly IPen PenCaixa = new Pen(Tema.Pincel("#6C7086"), 1);
    private static readonly IPen PenCaixaSel = new Pen(Tema.Pincel("#F9E2AF"), 1.5);
    private static readonly IBrush Ponto = Tema.Pincel("#A6E3A1");
    private static readonly IBrush PontoSel = Tema.Pincel("#F9E2AF");
    private static readonly IBrush Texto = Tema.Pincel("#A6ADC8");

    private IReadOnlyList<Ps2RwPontoVista> _pontos = [];

    /// <summary>Os pixels por metro (a roda muda).</summary>
    public double Escala { get; set; } = 24;

    /// <summary>O ponto do chão no meio da vista.</summary>
    public double CentroX { get; set; }
    public double CentroZ { get; set; }

    /// <summary>O clique: x e z no chão, e se o Shift estava apertado.</summary>
    public event Action<double, double, bool>? Clicou;

    public Ps2RwVistaCima()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public void Mostrar(IReadOnlyList<Ps2RwPontoVista> pontos)
    {
        _pontos = pontos;
        InvalidateVisual();
    }

    /// <summary>O pixel de um ponto do chão: x para a direita, z para cima (o +z, a frente, sobe na tela).</summary>
    public Point Tela(double x, double z) => new(Bounds.Width / 2 + (x - CentroX) * Escala, Bounds.Height / 2 - (z - CentroZ) * Escala);

    /// <summary>O ponto do chão de um pixel (o contrário do <see cref="Tela"/>).</summary>
    public (double X, double Z) Chao(Point p) => (CentroX + (p.X - Bounds.Width / 2) / Escala, CentroZ - (p.Y - Bounds.Height / 2) / Escala);

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.FillRectangle(Fundo, new Rect(0, 0, w, h));
        var (x0, z1) = Chao(new Point(0, 0));
        var (x1, z0) = Chao(new Point(w, h));
        int passo = Escala < 6 ? 10 : Escala < 14 ? 5 : 1;
        for (double x = Math.Floor(x0 / passo) * passo; x <= x1; x += passo)
            context.DrawLine(Math.Abs(x) < 1e-9 ? PenEixoZ : PenGrade, Tela(x, z0), Tela(x, z1));
        for (double z = Math.Floor(z0 / passo) * passo; z <= z1; z += passo)
            context.DrawLine(Math.Abs(z) < 1e-9 ? PenEixoX : PenGrade, Tela(x0, z), Tela(x1, z));
        foreach (Ps2RwPontoVista p in _pontos)
        {
            double a = p.Giro * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
            // do espaço do modelo para o chão: a frente +z vai para (sen, cos)
            Point M(double lx, double lz) => Tela(p.X + lx * c + lz * s, p.Z - lx * s + lz * c);
            if (p.Caixa is { } cx)
            {
                Point[] q = [M(cx.X0, cx.Z0), M(cx.X1, cx.Z0), M(cx.X1, cx.Z1), M(cx.X0, cx.Z1)];
                IPen pen = p.Escolhido ? PenCaixaSel : PenCaixa;
                for (int i = 0; i < 4; i++) context.DrawLine(pen, q[i], q[(i + 1) % 4]);
            }
            Point centro = Tela(p.X, p.Z);
            context.DrawLine(p.Escolhido ? PenCaixaSel : PenCaixa, centro, M(0, 0.8));
            context.DrawEllipse(p.Escolhido ? PontoSel : Ponto, null, centro, 4, 4);
            var rot = new FormattedText(p.Copia >= 0 ? $"{p.Modelo + 1}.{p.Copia + 1}" : $"{p.Modelo + 1}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 10, Texto);
            context.DrawText(rot, new Point(centro.X + 6, centro.Y - 14));
        }
        var leg = new FormattedText($"vista de cima (x →, z ↑) · grade de {passo} m · clique: cópia do modelo escolhido · Shift + clique: a posição dele · roda: zoom",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Texto);
        context.DrawText(leg, new Point(8, h - 18));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var (x, z) = Chao(e.GetPosition(this));
        Clicou?.Invoke(x, z, (e.KeyModifiers & KeyModifiers.Shift) != 0);
        e.Handled = true;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Escala = Math.Clamp(Escala * (e.Delta.Y > 0 ? 1.2 : 1 / 1.2), 2, 200);
        InvalidateVisual();
        e.Handled = true;
    }
}
