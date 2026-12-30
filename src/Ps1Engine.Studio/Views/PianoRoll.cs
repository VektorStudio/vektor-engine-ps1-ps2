using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Core.Audio;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O piano-roll do 🎼 Compositor: uma linha por nota (do dó 1 ao dó 8, as teclas pretas mais escuras e o nome dos dós no
/// teclado da esquerda) e uma coluna por passo (semicolcheia), com a batida e o compasso marcados. As notas da faixa
/// escolhida aparecem cheias; as das outras faixas, apagadas, por baixo. O clique vai para o
/// <see cref="CompositorViewModel.Clicar"/>.
/// </summary>
public sealed class PianoRoll : Control
{
    public const int NotaBaixa = 24, NotaAlta = 108, Teclado = 44;
    public const double LarguraPasso = 14, AlturaLinha = 11;

    private CompositorViewModel? _vm;

    private static readonly IBrush Fundo = Tema.Pincel("#181825");
    private static readonly IBrush LinhaPreta = Tema.Pincel("#11111B");
    private static readonly IBrush TeclaBranca = Tema.Pincel("#CDD6F4");
    private static readonly IBrush TeclaPreta = Tema.Pincel("#313244");
    private static readonly IBrush NotaCheia = Tema.Pincel("#F5C2E7");
    private static readonly IBrush NotaOutra = Tema.Pincel("#585B70");
    private static readonly IPen PenPasso = new Pen(Tema.Pincel("#26263A"), 1);
    private static readonly IPen PenBatida = new Pen(Tema.Pincel("#45475A"), 1);
    private static readonly IPen PenCompasso = new Pen(Tema.Pincel("#89B4FA"), 1.5);
    private static readonly IPen PenNota = new Pen(Tema.Pincel("#11111B"), 1);

    public CompositorViewModel? Vm
    {
        get => _vm;
        set
        {
            if (_vm != null) _vm.Mudou -= Redesenhar;
            _vm = value;
            if (_vm != null) _vm.Mudou += Redesenhar;
            Redesenhar();
        }
    }

    public PianoRoll()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    private void Redesenhar()
    {
        int passos = _vm?.Musica.Passos ?? 128;
        Width = Teclado + passos * LarguraPasso;
        Height = (NotaAlta - NotaBaixa + 1) * AlturaLinha;
        InvalidateVisual();
    }

    private static bool Preta(int nota) => (nota % 12) is 1 or 3 or 6 or 8 or 10;

    private static double Y(int nota) => (NotaAlta - nota) * AlturaLinha;

    /// <summary>O passo e a nota de um ponto da tela (-1 fora da grade).</summary>
    public static (int Passo, int Nota) Celula(Point p) =>
        p.X < Teclado ? (-1, -1) : ((int)((p.X - Teclado) / LarguraPasso), NotaAlta - (int)(p.Y / AlturaLinha));

    public override void Render(DrawingContext context)
    {
        if (_vm == null) return;
        Partitura m = _vm.Musica;
        double w = Teclado + m.Passos * LarguraPasso, h = Bounds.Height;
        context.FillRectangle(Fundo, new Rect(0, 0, w, h));
        for (int n = NotaBaixa; n <= NotaAlta; n++)
        {
            double y = Y(n);
            if (Preta(n)) context.FillRectangle(LinhaPreta, new Rect(Teclado, y, w - Teclado, AlturaLinha));
            context.FillRectangle(Preta(n) ? TeclaPreta : TeclaBranca, new Rect(0, y, Teclado - 2, AlturaLinha - 1));
            if (n % 12 == 0)
            {
                var t = new FormattedText($"Dó{n / 12 - 1}", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 9, Brushes.Black);
                context.DrawText(t, new Point(3, y));
            }
        }
        for (int s = 0; s <= m.Passos; s++)
        {
            double x = Teclado + s * LarguraPasso;
            context.DrawLine(s % Partitura.PassosPorCompasso == 0 ? PenCompasso : s % 4 == 0 ? PenBatida : PenPasso, new Point(x, 0), new Point(x, h));
        }
        PartituraFaixa? atual = _vm.Faixa;
        foreach (PartituraFaixa f in m.Faixas.Where(f => f != atual)) Desenhar(context, f, NotaOutra);
        if (atual != null) Desenhar(context, atual, NotaCheia);
    }

    private static void Desenhar(DrawingContext ctx, PartituraFaixa f, IBrush cor)
    {
        foreach (PartituraNota n in f.Notas)
        {
            if (n.Nota is < NotaBaixa or > NotaAlta) continue;
            var r = new Rect(Teclado + n.Inicio * LarguraPasso + 1, Y(n.Nota) + 1, n.Duracao * LarguraPasso - 2, AlturaLinha - 2);
            ctx.DrawRectangle(cor, PenNota, r, 2, 2);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm == null) return;
        var (passo, nota) = Celula(e.GetPosition(this));
        if (passo < 0) return;
        _vm.Clicar(passo, nota, e.GetCurrentPoint(this).Properties.IsRightButtonPressed);
        e.Handled = true;
    }
}
