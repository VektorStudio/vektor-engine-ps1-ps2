using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A onda do editor de som: o mínimo e o máximo de cada coluna, a linha do meio, as marcas de segundo e o trecho escolhido
/// (arrastar escolhe; um clique sem arrastar desfaz o trecho). O trecho vai para o <see cref="EditorSomViewModel"/>.
/// </summary>
public sealed class OndaSom : Control
{
    private EditorSomViewModel? _vm;
    private bool _arrastando;
    private int _ancora;

    private static readonly IBrush Fundo = Tema.Pincel("#11111B");
    private static readonly IBrush Trecho = Tema.Pincel("#3389B4FA");
    private static readonly IPen PenOnda = new Pen(Tema.Pincel("#A6E3A1"), 1);
    private static readonly IPen PenMeio = new Pen(Tema.Pincel("#45475A"), 1);
    private static readonly IPen PenSegundo = new Pen(Tema.Pincel("#313244"), 1);
    private static readonly IPen PenLaco = new Pen(Tema.Pincel("#F38BA8"), 2);

    public EditorSomViewModel? Vm
    {
        get => _vm;
        set
        {
            if (_vm != null) _vm.Mudou -= InvalidateVisual;
            _vm = value;
            if (_vm != null) _vm.Mudou += InvalidateVisual;
            InvalidateVisual();
        }
    }

    public OndaSom()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
    }

    private int Amostra(double x)
    {
        if (_vm == null || Bounds.Width <= 0) return 0;
        return (int)Math.Clamp(x / Bounds.Width * _vm.Som.Pcm.Length, 0, _vm.Som.Pcm.Length);
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height, meio = h / 2;
        context.FillRectangle(Fundo, new Rect(0, 0, w, h));
        if (_vm == null) return;
        int n = _vm.Som.Pcm.Length;
        if (n > 0)
        {
            for (int s = 1; s < _vm.Som.Segundos; s++)
            {
                double x = s * (double)_vm.Som.Taxa / n * w;
                context.DrawLine(PenSegundo, new Point(x, 0), new Point(x, h));
            }
            if (_vm.SelIni != _vm.SelFim)
            {
                double a = Math.Min(_vm.SelIni, _vm.SelFim) / (double)n * w, b = Math.Max(_vm.SelIni, _vm.SelFim) / (double)n * w;
                context.FillRectangle(Trecho, new Rect(a, 0, Math.Max(1, b - a), h));
            }
        }
        if (n > 0 && _vm.LoopFim > _vm.LoopIni)
        {
            // VZ3: o laço do ADPCM (as duas marcas)
            context.DrawLine(PenLaco, new Point(_vm.LoopIni / (double)n * w, 0), new Point(_vm.LoopIni / (double)n * w, h));
            context.DrawLine(PenLaco, new Point(_vm.LoopFim / (double)n * w, 0), new Point(_vm.LoopFim / (double)n * w, h));
        }
        if (_vm.Espectrograma && n > 0)
        {
            // VZ3: o espectrograma (o grave embaixo), uma coluna a cada 2 pixels e 64 faixas
            int cols = Math.Max(1, (int)(w / 2)), faixas = 64;
            byte[] e = _vm.Som.Espectrograma(cols, faixas);
            double cw = w / cols, fh = h / faixas;
            for (int c = 0; c < cols; c++)
                for (int f = 0; f < faixas; f++)
                {
                    byte v = e[c * faixas + f];
                    if (v < 16) continue;
                    context.FillRectangle(new SolidColorBrush(Color.FromArgb(v, 0xF9, 0xE2, 0xAF)), new Rect(c * cw, h - (f + 1) * fh, cw + 0.5, fh + 0.5));
                }
            return;
        }
        context.DrawLine(PenMeio, new Point(0, meio), new Point(w, meio));
        var picos = _vm.Som.Picos(Math.Max(1, (int)w));
        for (int c = 0; c < picos.Length && n > 0; c++)
        {
            var (mn, mx) = picos[c];
            context.DrawLine(PenOnda, new Point(c + 0.5, meio - mx / 32768.0 * meio), new Point(c + 0.5, meio - mn / 32768.0 * meio + 1));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm == null) return;
        _arrastando = true;
        _ancora = Amostra(e.GetPosition(this).X);
        _vm.SelIni = _vm.SelFim = _ancora;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_arrastando || _vm == null) return;
        int a = Amostra(e.GetPosition(this).X);
        (_vm.SelIni, _vm.SelFim) = (Math.Min(_ancora, a), Math.Max(_ancora, a));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _arrastando = false;
        e.Pointer.Capture(null);
    }
}
