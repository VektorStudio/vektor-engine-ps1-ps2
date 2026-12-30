using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SkiaSharp;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O print do mapa (item 38h): a tela inteira capturada pelo GDI do Windows aparece numa janela de tela cheia com o
/// retângulo do recorte: arrastar fora dele desenha um novo, arrastar dentro move, arrastar uma ponta muda o tamanho;
/// Enter (ou o botão) guarda, Esc cancela. Devolve o PNG do recorte (ou null).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "A janela do Avalonia não é descartada pelo IDisposable: o recorte e a imagem são liberados no OnClosed.")]
internal sealed partial class CapturaMapaWindow : Window
{
    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint hwnd, nint dc);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int indice);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int w, int h);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BitBlt(nint destino, int x, int y, int w, int h, nint origem, int ox, int oy, uint rop);

    [LibraryImport("gdi32.dll")]
    private static partial int GetDIBits(nint dc, nint bmp, uint inicio, uint linhas, byte[] bits, byte[] info, uint uso);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);

    /// <summary>
    /// No Linux (Debian, Ubuntu, Mint...): a tela por um programa de captura instalado, na ordem gnome-screenshot, grim
    /// (Wayland), scrot (X11) e import (ImageMagick), lida do PNG temporário. null se nenhum existe ou a captura falhou.
    /// </summary>
    private static SKBitmap? CapturarTelaLinux()
    {
        string pasta = Path.Combine(Path.GetTempPath(), "vektor_audio");
        string png = Path.Combine(pasta, $"tela_{Guid.NewGuid():N}.png");
        try
        {
            Directory.CreateDirectory(pasta);
            (string Programa, string[] Argumentos)[] opcoes =
            [
                ("gnome-screenshot", ["-f", png]),
                ("grim", [png]),
                ("scrot", ["-o", png]),
                ("import", ["-window", "root", png]),
            ];
            foreach ((string programa, string[] argumentos) in opcoes)
            {
                string? exe = Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath(programa);
                if (exe == null) continue;
                var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
                foreach (string a in argumentos) psi.ArgumentList.Add(a);
                using System.Diagnostics.Process? p = System.Diagnostics.Process.Start(psi);
                if (p == null || !p.WaitForExit(15000) || p.ExitCode != 0 || !File.Exists(png)) continue;
                SKBitmap? bmp = SKBitmap.Decode(png);
                if (bmp != null) return bmp;
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            System.Diagnostics.Trace.TraceWarning($"[CapturaMapa] Captura de tela no Linux falhou: {ex.Message}");
            return null;
        }
        finally
        {
            try
            {
                File.Delete(png);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning($"[CapturaMapa] Não apagou {png}: {ex.Message}");
            }
        }
    }

    /// <summary>A tela inteira (todos os monitores) em BGRA, ou null onde não há como capturar.</summary>
    public static SKBitmap? CapturarTela()
    {
        if (OperatingSystem.IsLinux()) return CapturarTelaLinux();
        if (!OperatingSystem.IsWindows()) return null;
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79); // a tela virtual
        if (w <= 0 || h <= 0) return null;
        nint tela = GetDC(0), mem = CreateCompatibleDC(tela), bmp = CreateCompatibleBitmap(tela, w, h);
        try
        {
            nint antigo = SelectObject(mem, bmp);
            BitBlt(mem, 0, 0, w, h, tela, x, y, 0x00CC0020); // SRCCOPY
            SelectObject(mem, antigo);
            var info = new byte[44];
            BitConverter.GetBytes(40).CopyTo(info, 0);   // o tamanho do BITMAPINFOHEADER
            BitConverter.GetBytes(w).CopyTo(info, 4);
            BitConverter.GetBytes(-h).CopyTo(info, 8);   // negativo: de cima para baixo
            BitConverter.GetBytes((short)1).CopyTo(info, 12);
            BitConverter.GetBytes((short)32).CopyTo(info, 14);
            var px = new byte[w * h * 4];
            if (GetDIBits(mem, bmp, 0, (uint)h, px, info, 0) == 0) return null;
            for (int i = 3; i < px.Length; i += 4) px[i] = 255; // o GDI deixa o alfa em 0
            var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
            Marshal.Copy(px, 0, b.GetPixels(), px.Length);
            return b;
        }
        finally
        {
            DeleteObject(bmp);
            DeleteDC(mem);
            _ = ReleaseDC(0, tela);
        }
    }

    private readonly SKBitmap _tela;
    private readonly Recorte _recorte;

    public CapturaMapaWindow(SKBitmap tela)
    {
        _tela = tela;
        Title = "Print do mapa: ajuste o recorte";
        WindowState = WindowState.FullScreen;
        Background = Brushes.Black;
        _recorte = new Recorte(tela);
        var guardar = new Button { Content = "✔ Guardar o recorte (Enter)", Margin = new Thickness(4) };
        var cancelar = new Button { Content = "✖ Cancelar (Esc)", Margin = new Thickness(4) };
        guardar.Click += (_, _) => Guardar();
        cancelar.Click += (_, _) => Close(null);
        var barra = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x11, 0x11, 0x1B)) };
        barra.Children.Add(new TextBlock { Text = "Arraste para marcar o recorte; dentro dele, para mover; nas pontas, para mudar o tamanho. O \"© OpenStreetMap contributors\" vai para os créditos.", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) });
        barra.Children.Add(guardar);
        barra.Children.Add(cancelar);
        var raiz = new DockPanel();
        DockPanel.SetDock(barra, Dock.Top);
        raiz.Children.Add(barra);
        raiz.Children.Add(_recorte);
        Content = raiz;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Guardar();
            else if (e.Key == Key.Escape) Close(null);
        };
    }

    private void Guardar()
    {
        SKRectI r = _recorte.Selecao;
        if (r.Width < 8 || r.Height < 8)
        {
            Title = "Marque um recorte maior antes de guardar";
            return;
        }
        using var parte = new SKBitmap(r.Width, r.Height);
        _tela.ExtractSubset(parte, r);
        using SKData png = parte.Encode(SKEncodedImageFormat.Png, 100);
        Close(png.ToArray());
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _recorte.Dispose();
        _tela.Dispose();
    }

    /// <summary>A imagem da tela com o retângulo do recorte (em pixels da imagem).</summary>
    private sealed class Recorte : Control, IDisposable
    {
        private readonly SKBitmap _img;
        private readonly Avalonia.Media.Imaging.Bitmap _bmp;
        public SKRectI Selecao { get; private set; }
        private enum Modo { Nada, Novo, Mover, Ponta }
        private Modo _modo;
        private SKPointI _inicio;
        private SKRectI _antes;
        private int _ponta;

        public Recorte(SKBitmap img)
        {
            _img = img;
            using SKData png = img.Encode(SKEncodedImageFormat.Png, 90);
            using var ms = new MemoryStream(png.ToArray());
            _bmp = new Avalonia.Media.Imaging.Bitmap(ms);
            Selecao = new SKRectI(img.Width / 4, img.Height / 4, img.Width * 3 / 4, img.Height * 3 / 4);
            Focusable = true;
        }

        public void Dispose() => _bmp.Dispose();

        private (double Escala, double X, double Y) Ajuste()
        {
            double s = Math.Min(Bounds.Width / _img.Width, Bounds.Height / _img.Height);
            return (s, (Bounds.Width - _img.Width * s) / 2, (Bounds.Height - _img.Height * s) / 2);
        }

        private SKPointI NaImagem(Point p)
        {
            var (s, ox, oy) = Ajuste();
            return new SKPointI((int)Math.Clamp((p.X - ox) / s, 0, _img.Width), (int)Math.Clamp((p.Y - oy) / s, 0, _img.Height));
        }

        private Rect NaTela(SKRectI r)
        {
            var (s, ox, oy) = Ajuste();
            return new Rect(ox + r.Left * s, oy + r.Top * s, r.Width * s, r.Height * s);
        }

        private Point[] Pontas(SKRectI r)
        {
            Rect t = NaTela(r);
            return [t.TopLeft, t.TopRight, t.BottomRight, t.BottomLeft];
        }

        public override void Render(DrawingContext ctx)
        {
            var (s, ox, oy) = Ajuste();
            ctx.DrawImage(_bmp, new Rect(0, 0, _img.Width, _img.Height), new Rect(ox, oy, _img.Width * s, _img.Height * s));
            Rect sel = NaTela(Selecao);
            var escuro = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0));
            ctx.FillRectangle(escuro, new Rect(0, 0, Bounds.Width, sel.Top));
            ctx.FillRectangle(escuro, new Rect(0, sel.Bottom, Bounds.Width, Math.Max(0, Bounds.Height - sel.Bottom)));
            ctx.FillRectangle(escuro, new Rect(0, sel.Top, sel.Left, sel.Height));
            ctx.FillRectangle(escuro, new Rect(sel.Right, sel.Top, Math.Max(0, Bounds.Width - sel.Right), sel.Height));
            ctx.DrawRectangle(new Pen(new SolidColorBrush(Color.FromRgb(0xF9, 0xE2, 0xAF)), 2, DashStyle.Dash), sel);
            foreach (Point p in Pontas(Selecao)) ctx.FillRectangle(Brushes.White, new Rect(p.X - 5, p.Y - 5, 10, 10));
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Point p = e.GetPosition(this);
            _inicio = NaImagem(p);
            _antes = Selecao;
            Point[] pts = Pontas(Selecao);
            _ponta = Array.FindIndex(pts, q => Math.Abs(q.X - p.X) < 10 && Math.Abs(q.Y - p.Y) < 10);
            _modo = _ponta >= 0 ? Modo.Ponta : NaTela(Selecao).Contains(p) ? Modo.Mover : Modo.Novo;
            e.Pointer.Capture(this);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_modo == Modo.Nada) return;
            SKPointI q = NaImagem(e.GetPosition(this));
            int dx = q.X - _inicio.X, dy = q.Y - _inicio.Y;
            SKRectI r = _antes;
            switch (_modo)
            {
                case Modo.Novo:
                    r = new SKRectI(Math.Min(_inicio.X, q.X), Math.Min(_inicio.Y, q.Y), Math.Max(_inicio.X, q.X), Math.Max(_inicio.Y, q.Y));
                    break;
                case Modo.Mover:
                    dx = Math.Clamp(dx, -r.Left, _img.Width - r.Right);
                    dy = Math.Clamp(dy, -r.Top, _img.Height - r.Bottom);
                    r = new SKRectI(r.Left + dx, r.Top + dy, r.Right + dx, r.Bottom + dy);
                    break;
                case Modo.Ponta:
                    int l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
                    if (_ponta is 0 or 3) l = q.X; else rr = q.X;
                    if (_ponta is 0 or 1) t = q.Y; else b = q.Y;
                    r = new SKRectI(Math.Min(l, rr), Math.Min(t, b), Math.Max(l, rr), Math.Max(t, b));
                    break;
            }
            Selecao = r;
            InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _modo = Modo.Nada;
            e.Pointer.Capture(null);
        }
    }
}
