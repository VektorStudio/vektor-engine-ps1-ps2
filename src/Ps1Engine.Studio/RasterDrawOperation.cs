using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Ps1Engine.Studio;

/// <summary>
/// Entrega um quadro do rasterizador ao compositor do Avalonia. O compositor desenha numa linha própria, depois de o
/// viewport já ter começado o quadro seguinte: por isso cada quadro leva a <b>sua própria cópia</b> dos pixels
/// (alugada de um pool), devolvida só quando o compositor termina com ela (Dispose). Escrever sempre na mesma imagem
/// misturava pedaços de quadros diferentes na tela (manchas que mudavam de lugar ao girar a câmera).
/// </summary>
internal sealed class RasterDrawOperation : ICustomDrawOperation
{
    private int[]? _pixels;
    private readonly int _width, _height;
    private readonly bool _nearest;

    public RasterDrawOperation(Rect bounds, int[] source, int width, int height, bool nearest)
    {
        Bounds = bounds;
        _width = width;
        _height = height;
        _nearest = nearest;
        _pixels = ArrayPool<int>.Shared.Rent(width * height);
        Array.Copy(source, _pixels, width * height);
    }

    public Rect Bounds { get; }

    public bool HitTest(Point p) => false;

    public bool Equals(ICustomDrawOperation? other) => false; // todo quadro é novo

    public void Render(ImmediateDrawingContext context)
    {
        int[]? px = _pixels;
        if (px == null) return;
        var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
        if (lease == null) return;
        using ISkiaSharpApiLease l = lease.Lease();
        GCHandle pin = GCHandle.Alloc(px, GCHandleType.Pinned);
        try
        {
            var info = new SKImageInfo(_width, _height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var image = SKImage.FromPixels(info, pin.AddrOfPinnedObject(), _width * 4);
            using var paint = new SKPaint { FilterQuality = _nearest ? SKFilterQuality.None : SKFilterQuality.Low };
            l.SkCanvas.DrawImage(image, SKRect.Create(0, 0, _width, _height),
                SKRect.Create((float)Bounds.X, (float)Bounds.Y, (float)Bounds.Width, (float)Bounds.Height), paint);
        }
        finally
        {
            pin.Free();
        }
    }

    public void Dispose()
    {
        int[]? px = _pixels;
        _pixels = null;
        if (px != null) ArrayPool<int>.Shared.Return(px);
    }
}
