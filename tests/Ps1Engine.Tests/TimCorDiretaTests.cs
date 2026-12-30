using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>TIM de cor direta (16 e 24 bits): grava, passa no validador e volta igual pelo Decode.</summary>
public class TimCorDiretaTests
{
    static RgbaColor[] Imagem(int w, int h)
    {
        var px = new RgbaColor[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor((byte)(i * 8), (byte)(255 - i * 8), (byte)(i * 16 % 256));
        return px;
    }

    [Fact]
    public void Tim16IdaEVolta()
    {
        var px = Imagem(8, 4);
        byte[] tim = TimTextureCompiler.CompileDirect(8, 4, px, bits24: false);
        Assert.Empty(AssetValidator.Tim(tim));
        var (w, h, bpp, argb) = TextureLibrary.Decode(tim);
        Assert.Equal((8, 4, 16), (w, h, bpp));
        for (int i = 0; i < px.Length; i++)
            Assert.Equal(TextureLibrary.Argb(TimTextureCompiler.ConvertToBgr555(px[i])), argb[i]);
    }

    [Fact]
    public void Tim24IdaEVoltaExata()
    {
        var px = Imagem(6, 3);
        byte[] tim = TimTextureCompiler.CompileDirect(6, 3, px, bits24: true);
        Assert.Empty(AssetValidator.Tim(tim));
        var (w, h, bpp, argb) = TextureLibrary.Decode(tim);
        Assert.Equal((6, 3, 24), (w, h, bpp));
        for (int i = 0; i < px.Length; i++)
            Assert.Equal(unchecked((int)0xFF000000) | px[i].R << 16 | px[i].G << 8 | px[i].B, argb[i]);
    }

    [Fact]
    public void Tim24LarguraImparRecusada() =>
        Assert.Throws<ArgumentException>(() => TimTextureCompiler.CompileDirect(5, 2, Imagem(5, 2), bits24: true));
}
