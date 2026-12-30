using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Rasterizador do Viewport 3D: z-buffer (o mais perto vence, em qualquer ordem), modo pintor da Prévia PS1 (a ordem
/// vence, como a Ordering Table), cobertura exata dos pixels (sem buraco nem sobra entre triângulos vizinhos), arame
/// escondido atrás de faces e a cor de 15 bits.
/// </summary>
public class SoftRasterTests
{
    private const int Red = unchecked((int)0xFFFF0000), Blue = unchecked((int)0xFF0000FF), White = unchecked((int)0xFFFFFFFF);

    private static RasterTri Quad(float x0, float y0, float x1, float y1, float key, int color, bool second) => second
        ? new RasterTri { X0 = x1, Y0 = y0, Z0 = key, X1 = x1, Y1 = y1, Z1 = key, X2 = x0, Y2 = y1, Z2 = key, Color = color }
        : new RasterTri { X0 = x0, Y0 = y0, Z0 = key, X1 = x1, Y1 = y0, Z1 = key, X2 = x0, Y2 = y1, Z2 = key, Color = color };

    private static SoftRaster New(int w = 64, int h = 64)
    {
        var r = new SoftRaster();
        r.Resize(w, h);
        r.Clear();
        return r;
    }

    [Fact]
    public void DepthBufferKeepsTheNearestInAnyOrderAndPainterKeepsTheLast()
    {
        // chave de profundidade: maior = mais perto (1/z). Vermelho perto (0,5), azul longe (0,1), azul desenhado depois.
        RasterTri[] tris =
        [
            Quad(0, 0, 40, 40, 0.5f, Red, false), Quad(0, 0, 40, 40, 0.5f, Red, true),
            Quad(10, 10, 50, 50, 0.1f, Blue, false), Quad(10, 10, 50, 50, 0.1f, Blue, true),
        ];
        SoftRaster z = New();
        z.Fill(tris, depthTest: true);
        Assert.Equal(Red, z.Pixels[20 * 64 + 20]);   // sobreposição: o mais perto
        Assert.Equal(Blue, z.Pixels[45 * 64 + 45]);  // só o azul
        Assert.Equal(0, z.Pixels[60 * 64 + 60]);     // nada: transparente

        SoftRaster painter = New();
        painter.Fill(tris, depthTest: false);
        Assert.Equal(Blue, painter.Pixels[20 * 64 + 20]); // sem z-buffer, o último desenhado fica por cima (como no PS1)
    }

    [Fact]
    public void NeighbourTrianglesCoverExactlyTheirPixels()
    {
        SoftRaster r = New();
        r.Fill([Quad(4, 6, 14, 16, 1, White, false), Quad(4, 6, 14, 16, 1, White, true)], depthTest: true);
        int covered = r.Pixels.Count(p => p == White);
        Assert.Equal(100, covered); // 10 x 10: a diagonal compartilhada não deixa fresta
        Assert.Equal(White, r.Pixels[6 * 64 + 4]);
        Assert.Equal(0, r.Pixels[16 * 64 + 14]);
        // inclinado: a área preenchida bate com a área do triângulo (±perímetro)
        SoftRaster t = New();
        t.Fill([new RasterTri { X0 = 3, Y0 = 2, Z0 = 1, X1 = 60, Y1 = 9, Z1 = 1, X2 = 20, Y2 = 55, Z2 = 1, Color = White }], depthTest: true);
        double area = Math.Abs((60 - 3) * (55 - 2) - (9 - 2) * (20 - 3)) / 2.0;
        Assert.InRange(t.Pixels.Count(p => p == White), area - 80, area + 80);
    }

    [Fact]
    public void WireBehindAFaceIsHiddenAndInFrontIsShown()
    {
        SoftRaster r = New();
        r.Fill([Quad(0, 0, 64, 64, 0.5f, Red, false), Quad(0, 0, 64, 64, 0.5f, Red, true)], depthTest: true);
        r.Lines([new RasterLine { X0 = 2, Y0 = 10, Z0 = 0.1f, X1 = 60, Y1 = 10, Z1 = 0.1f, Color = White }], depthTest: true);
        Assert.Equal(Red, r.Pixels[10 * 64 + 30]); // atrás: escondida
        r.Lines([new RasterLine { X0 = 2, Y0 = 20, Z0 = 0.5f, X1 = 60, Y1 = 20, Z1 = 0.5f, Color = White }], depthTest: true);
        Assert.Equal(White, r.Pixels[20 * 64 + 30]); // na própria face: aparece (arame do objeto)
        // arame semitransparente mistura com a face
        r.Lines([new RasterLine { X0 = 2, Y0 = 30, Z0 = 0.5f, X1 = 60, Y1 = 30, Z1 = 0.5f, Color = unchecked((int)0x80000000) }], depthTest: true);
        int mixed = r.Pixels[30 * 64 + 30];
        Assert.InRange((mixed >> 16) & 255, 120, 135);
    }

    [Fact]
    public void Ps1ColorIs15Bit()
    {
        SoftRaster r = New(4, 4);
        r.Fill([Quad(0, 0, 4, 4, 1, unchecked((int)0xFF123456), false), Quad(0, 0, 4, 4, 1, unchecked((int)0xFF123456), true)], depthTest: false);
        r.QuantizeTo15Bit();
        Assert.Equal(unchecked((int)0xFF103050), r.Pixels[5]);
    }

    [Fact]
    public void OverdrawContaAsCamadasDeCadaPixel()
    {
        // 30/10: três quadrados, um sobre o outro em parte: o canto de cima tem 1 camada, o meio 3; o vazio, 0
        RasterTri[] tris =
        [
            Quad(0, 0, 40, 40, 0.5f, Red, false), Quad(0, 0, 40, 40, 0.5f, Red, true),
            Quad(10, 10, 50, 50, 0.1f, Blue, false), Quad(10, 10, 50, 50, 0.1f, Blue, true),
            Quad(20, 20, 30, 30, 0.9f, White, false), Quad(20, 20, 30, 30, 0.9f, White, true),
        ];
        SoftRaster r = New();
        OverdrawStats o = r.Overdraw(tris);
        Assert.Equal(SoftRaster.HeatColor(1), r.Pixels[5 * 64 + 5]);
        Assert.Equal(SoftRaster.HeatColor(2), r.Pixels[15 * 64 + 15]);
        Assert.Equal(SoftRaster.HeatColor(3), r.Pixels[25 * 64 + 25]);
        Assert.Equal(SoftRaster.HeatColor(0), r.Pixels[60 * 64 + 60]);
        Assert.Equal(3, o.Pior);
        // cobertos: 40x40 + 40x40 - 30x30 (a sobra do 2º) = 2300 pixels; camadas: 1600 + 1600 + 100 = 3300
        Assert.Equal(3300f / 2300f, o.Media, 3);
        Assert.Equal(100f * 2300 / (64 * 64), o.PctCoberto, 3);
        Assert.Equal(0f, o.Pct4Mais);
        Assert.NotEqual(SoftRaster.HeatColor(4), SoftRaster.HeatColor(5));
        Assert.Equal(SoftRaster.HeatColor(5), SoftRaster.HeatColor(7));
    }
}
