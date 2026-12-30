using System.Buffers.Binary;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-30: em vez de só conferir o "magic", decodifica a TIM inteira (cabeçalho, CLUT e índices dos pixels)
/// como a GPU faria e compara com a imagem de origem.
/// </summary>
public class AssetPipelineTests
{
    [Fact]
    public void Tim4BppDecodesBackToTheSourceColors()
    {
        const int w = 16, h = 8;
        var colors = new[] { new RgbaColor(255, 0, 0, 255), new RgbaColor(0, 255, 0, 255), new RgbaColor(0, 0, 255, 255) };
        var px = new RgbaColor[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = colors[(i / 3) % 3];
        }
        byte[] tim = TimTextureCompiler.Compile(w, h, px, TimBppMode.Bpp4);
        Assert.Empty(AssetValidator.Tim(tim));

        Assert.Equal(0x10u, BinaryPrimitives.ReadUInt32LittleEndian(tim));
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(4));
        Assert.Equal(0u, flags & 7);       // 4 bpp
        Assert.NotEqual(0u, flags & 8);    // com CLUT

        int clutLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(8));
        int clutW = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(16));
        Assert.Equal(16, clutW);
        var clut = new ushort[16];
        for (int i = 0; i < 16; i++)
        {
            clut[i] = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(20 + i * 2));
        }

        int img = 8 + clutLen;
        int wUnits = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(img + 8));
        int hPx = BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(img + 10));
        Assert.Equal(w / 4, wUnits); // 4 pixels de 4 bits por unidade de 16 bits
        Assert.Equal(h, hPx);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                byte b = tim[img + 12 + y * (w / 2) + x / 2];
                int index = (x & 1) == 0 ? b & 0xF : b >> 4; // nibble baixo = pixel da esquerda
                ushort c = clut[index];
                // BGR555 -> RGB 8 bits
                int r = (c & 31) << 3, g = ((c >> 5) & 31) << 3, bl = ((c >> 10) & 31) << 3;
                RgbaColor src = px[y * w + x];
                Assert.InRange(r, src.R - 8, src.R + 8);
                Assert.InRange(g, src.G - 8, src.G + 8);
                Assert.InRange(bl, src.B - 8, src.B + 8);
            }
        }
    }
}
