using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// HE17: a tela do fundo pré-renderizado. Mostra a prévia de 640 × 448 no formato da TV (4:3 ou 16:9: os pixels da engine
/// não são quadrados) e devolve o mouse em pixels da tela da engine (o mesmo (px, py) da conta do <see cref="Ps2FundoCamera"/>).
/// </summary>
public sealed class Ps2FundoTela : Control, IDisposable
{
    /// <summary>Solta o bitmap (o Mostrar faz outro quando precisar).</summary>
    public void Dispose()
    {
        _bmp?.Dispose();
        _bmp = null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Dispose();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Religar?.Invoke();
    }

    /// <summary>A tela voltou a aparecer (a sub-aba escolhida de novo): o painel manda a prévia de novo.</summary>
    public event Action? Religar;

    private WriteableBitmap? _bmp;

    /// <summary>A tela 16:9 (senão 4:3).</summary>
    public bool TelaLarga { get; set; }

    /// <summary>O botão apertado: (px, py, direito, shift).</summary>
    public event Action<double, double, bool, bool>? Apertou;

    /// <summary>O mouse andou: (px, py, shift).</summary>
    public event Action<double, double, bool>? Moveu;

    public event Action<double, double>? Soltou;

    /// <summary>A roda: os dentes (para cima = positivo).</summary>
    public event Action<double>? Rodou;

    /// <summary>O clique duplo (conclui a faixa ou a máscara).</summary>
    public event Action? DuploClique;

    public Ps2FundoTela()
    {
        Focusable = true;
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
    }

    /// <summary>Troca a imagem (copia os pixels para o bitmap da tela).</summary>
    public void Mostrar(ImagemRgba? im)
    {
        if (im == null)
        {
            Dispose();
            InvalidateVisual();
            return;
        }
        if (_bmp == null || _bmp.PixelSize.Width != im.Largura || _bmp.PixelSize.Height != im.Altura)
        {
            _bmp?.Dispose();
            _bmp = new WriteableBitmap(new PixelSize(im.Largura, im.Altura), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }
        using (ILockedFramebuffer fb = _bmp.Lock())
        {
            var linha = new byte[im.Largura * 4];
            for (int y = 0; y < im.Altura; y++)
            {
                for (int x = 0; x < im.Largura; x++)
                {
                    var c = im.Px[y * im.Largura + x];
                    linha[4 * x] = c.B;
                    linha[4 * x + 1] = c.G;
                    linha[4 * x + 2] = c.R;
                    linha[4 * x + 3] = 255;
                }
                System.Runtime.InteropServices.Marshal.Copy(linha, 0, fb.Address + y * fb.RowBytes, linha.Length);
            }
        }
        InvalidateVisual();
    }

    /// <summary>O retângulo da imagem no controle (o maior no formato da TV, no meio).</summary>
    public Rect Area()
    {
        double asp = TelaLarga ? 16.0 / 9.0 : 4.0 / 3.0;
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return default;
        double iw = w, ih = w / asp;
        if (ih > h)
        {
            ih = h;
            iw = h * asp;
        }
        return new Rect((w - iw) / 2, (h - ih) / 2, iw, ih);
    }

    private (double Px, double Py) Pixel(Point p)
    {
        Rect a = Area();
        if (a.Width <= 0) return (0, 0);
        return ((p.X - a.X) / a.Width * Ps2Fundo.Largura, (p.Y - a.Y) / a.Height * Ps2Fundo.Altura);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(new SolidColorBrush(Color.FromRgb(0x11, 0x11, 0x1B)), new Rect(Bounds.Size));
        if (_bmp == null) return;
        Rect a = Area();
        context.DrawImage(_bmp, new Rect(0, 0, _bmp.PixelSize.Width, _bmp.PixelSize.Height), a);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var pt = e.GetCurrentPoint(this);
        (double px, double py) = Pixel(pt.Position);
        if (e.ClickCount == 2 && pt.Properties.IsLeftButtonPressed)
        {
            DuploClique?.Invoke();
            e.Handled = true;
            return;
        }
        e.Pointer.Capture(this);
        Apertou?.Invoke(px, py, pt.Properties.IsRightButtonPressed, (e.KeyModifiers & KeyModifiers.Shift) != 0);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        (double px, double py) = Pixel(e.GetPosition(this));
        Moveu?.Invoke(px, py, (e.KeyModifiers & KeyModifiers.Shift) != 0);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        (double px, double py) = Pixel(e.GetPosition(this));
        Soltou?.Invoke(px, py);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Rodou?.Invoke(e.Delta.Y);
        e.Handled = true;
    }
}
