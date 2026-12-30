using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A prévia ao vivo da captura (item 36l): o esqueleto de 32 pontos que o celular manda pela rede, visto de frente (a
/// esquerda da pessoa à direita da tela, como numa câmera), com as cores do overlay do app: o tronco azul, a esquerda
/// vermelha, a direita verde e a cabeça amarela. Os pontos com pouca visibilidade ficam de fora.
/// </summary>
public sealed class PreviaEsqueletoControl : Control
{
    public static readonly StyledProperty<QuadroPrevia?> QuadroProperty = AvaloniaProperty.Register<PreviaEsqueletoControl, QuadroPrevia?>(nameof(Quadro));

    static PreviaEsqueletoControl() => AffectsRender<PreviaEsqueletoControl>(QuadroProperty);

    public QuadroPrevia? Quadro
    {
        get => GetValue(QuadroProperty);
        set => SetValue(QuadroProperty, value);
    }

    private static readonly IBrush Fundo = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x25));
    private static readonly Pen Tronco = new(new SolidColorBrush(Color.FromRgb(40, 110, 230)), 4);
    private static readonly Pen Esquerda = new(new SolidColorBrush(Color.FromRgb(220, 50, 50)), 4);
    private static readonly Pen Direita = new(new SolidColorBrush(Color.FromRgb(40, 190, 70)), 4);
    private static readonly IBrush Cabeca = new SolidColorBrush(Color.FromRgb(250, 210, 40));

    private static Pen Cor(int ponto) => ponto switch
    {
        >= 4 and <= 10 or >= 18 and <= 21 => Esquerda,
        >= 11 and <= 17 or >= 22 and <= 25 => Direita,
        _ => Tronco,
    };

    public override void Render(DrawingContext context)
    {
        Rect r = Bounds;
        context.FillRectangle(Fundo, new Rect(r.Size));
        QuadroPrevia? q = Quadro;
        if (q == null) return;
        double esc = Math.Min(r.Width, r.Height) / 2.3, cx = r.Width / 2, cy = r.Height * 0.55;
        Point P(int i) => new(cx + q.Pontos[i].X * esc, cy - q.Pontos[i].Y * esc);
        for (int i = 1; i < Esqueleto32.Pontos; i++)
        {
            int pai = Esqueleto32.Pai[i];
            if (pai < 0 || i >= 27 || q.Vis[i] < 0.5f || q.Vis[pai] < 0.5f) continue;
            context.DrawLine(Cor(i), P(pai), P(i));
        }
        if (q.Vis[26] >= 0.5f) context.DrawEllipse(Cabeca, null, P(26), esc * 0.09, esc * 0.11);
    }
}
