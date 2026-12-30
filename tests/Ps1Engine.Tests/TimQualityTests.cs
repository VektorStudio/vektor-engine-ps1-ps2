using System.Buffers.Binary;
using Ps1Engine.Core.Assets.Textures;
using Xunit;

namespace Ps1Engine.Tests;

public class TimQualityTests
{
    private static (int r, int g, int b)[] DecodeTim4(byte[] tim, int width, int height)
    {
        int clutLen = BinaryPrimitives.ReadInt32LittleEndian(tim.AsSpan(8));
        var clut = new ushort[16];
        for (int i = 0; i < 16; i++) clut[i] = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(8 + 12 + i * 2));
        int pixOff = 8 + clutLen + 12;
        int rowBytes = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(8 + clutLen + 8)) * 2;
        var px = new (int, int, int)[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte b = tim[pixOff + y * rowBytes + x / 2];
                ushort c = clut[(x & 1) == 0 ? b & 0x0F : b >> 4];
                px[y * width + x] = ((c & 31) << 3, ((c >> 5) & 31) << 3, ((c >> 10) & 31) << 3);
            }
        }
        return px;
    }

    [Fact]
    public void Gradient4BppKeepsAllChannels()
    {
        const int w = 16, h = 16;
        var src = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                src[y * w + x] = new RgbaColor((byte)(x * 16), (byte)(y * 16), (byte)((x ^ y) * 16));

        var dec = DecodeTim4(TimTextureCompiler.Compile(w, h, src, TimBppMode.Bpp4), w, h);

        double[] err = new double[3], meanSrc = new double[3], meanDec = new double[3];
        for (int i = 0; i < src.Length; i++)
        {
            int[] s = [src[i].R, src[i].G, src[i].B];
            int[] d = [dec[i].r, dec[i].g, dec[i].b];
            for (int c = 0; c < 3; c++) { err[c] += Math.Abs(s[c] - d[c]); meanSrc[c] += s[c]; meanDec[c] += d[c]; }
        }
        for (int c = 0; c < 3; c++)
        {
            Assert.True(err[c] / src.Length < 24, $"canal {c}: erro médio {err[c] / src.Length:F1} (máx 24)");
            Assert.True(Math.Abs(meanSrc[c] - meanDec[c]) / src.Length < 20, $"canal {c}: média deslocada {(meanSrc[c] - meanDec[c]) / src.Length:F1}");
        }
    }

    [Fact]
    public void OpaqueBlackNeverBecomesTransparent()
    {
        var src = new RgbaColor[4 * 4];
        for (int i = 0; i < src.Length; i++) src[i] = i % 2 == 0 ? new RgbaColor(0, 0, 0, 255) : new RgbaColor(255, 0, 0, 255);
        byte[] tim = TimTextureCompiler.Compile(4, 4, src, TimBppMode.Bpp4);
        int clutLen = BinaryPrimitives.ReadInt32LittleEndian(tim.AsSpan(8));
        int pixOff = 8 + clutLen + 12;
        int idx = tim[pixOff] & 0x0F; // pixel (0,0) é preto opaco
        ushort color = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(8 + 12 + idx * 2));
        Assert.NotEqual((ushort)0x0000, color);
        Assert.Equal(0x8000, color & 0x8000);
    }

    // B2 (26/10): o degradê suave em 16 cores. Olhando "de longe" (a média de cada bloco de 4x4, como o olho junta os
    // pixels na tela pequena), o dithering fica mais perto do original do que a cor mais próxima, que vira degraus.
    [Theory]
    [InlineData(TimDither.FloydSteinberg)]
    [InlineData(TimDither.Ordenado)]
    public void DitheringAproximaODegradeDeLonge(TimDither dither)
    {
        const int w = 64, h = 16;
        var src = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // um degradê marrom (a parede) com 70 tons e 2 cores de destaque: em 16 cores não cabe
                byte v = (byte)(40 + x * 2);
                src[y * w + x] = x < 2 ? new RgbaColor(200, 30, 30) : new RgbaColor(v, (byte)(v * 3 / 4), (byte)(v / 2));
            }
        double ErroDeLonge(TimDither d)
        {
            var dec = DecodeTim4(TimTextureCompiler.Compile(w, h, src, TimBppMode.Bpp4, d), w, h);
            double e = 0;
            for (int by = 0; by < h; by += 4)
                for (int bx = 0; bx < w; bx += 4)
                {
                    double s = 0, q = 0;
                    for (int y = by; y < by + 4; y++)
                        for (int x = bx; x < bx + 4; x++)
                        {
                            s += src[y * w + x].R;
                            q += dec[y * w + x].r;
                        }
                    e += Math.Abs(s - q) / 16;
                }
            return e / (w * h / 16);
        }
        double sem = ErroDeLonge(TimDither.Nenhum), com = ErroDeLonge(dither);
        Assert.True(com < sem, $"{dither}: erro de longe {com:F2} (sem dithering {sem:F2})");
    }

    [Fact]
    public void DitheringNaoMexeNaImagemQueCabeNaPaletaNemNoTransparente()
    {
        var src = new RgbaColor[8 * 8];
        for (int i = 0; i < src.Length; i++)
            src[i] = i % 3 == 0 ? new RgbaColor(0, 0, 0, 0) : i % 3 == 1 ? new RgbaColor(248, 0, 0) : new RgbaColor(0, 0, 248);
        Assert.Equal(TimTextureCompiler.Compile(8, 8, src, TimBppMode.Bpp4),
                     TimTextureCompiler.Compile(8, 8, src, TimBppMode.Bpp4, TimDither.FloydSteinberg));
    }
}
