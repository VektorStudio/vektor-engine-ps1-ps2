using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O atlas dos sprites 2D (item 45a, o mesmo para o PS1 e o PS2).</summary>
public class SpriteAtlasTests
{
    private static (int, int, RgbaColor[]) Quadro(int w, int h, byte r, byte g, byte b, byte a = 255) =>
        (w, h, [.. Enumerable.Range(0, w * h).Select(_ => new RgbaColor(r, g, b, a))]);

    [Fact]
    public void FramesArePackedOnShelvesWithAGapInTheSmallestSquare()
    {
        var atlas = SpriteAtlas.Montar([Quadro(10, 20, 200, 0, 0), Quadro(10, 20, 0, 200, 0), Quadro(30, 5, 0, 0, 200)]);
        Assert.Equal(32, atlas.Lado);
        Assert.Equal(new SpriteQuadro(0, 0, 10, 20), atlas.Quadros[0]);
        Assert.Equal(new SpriteQuadro(11, 0, 10, 20), atlas.Quadros[1]);
        Assert.Equal(new SpriteQuadro(0, 21, 30, 5), atlas.Quadros[2]);
        Assert.Equal((200, 0, 0, 255), Px(atlas, 9, 19));
        Assert.Equal(0, atlas.Pixels[10].A); // a coluna entre os dois quadros fica transparente
        Assert.Equal((0, 200, 0, 255), Px(atlas, 11, 0));
        Assert.Equal((0, 0, 200, 255), Px(atlas, 29, 25));
        Assert.Equal(0, atlas.Pixels[31 * 32 + 31].A);
    }

    private static (int, int, int, int) Px(SpriteAtlas a, int x, int y)
    {
        RgbaColor c = a.Pixels[y * a.Lado + x];
        return (c.R, c.G, c.B, c.A);
    }

    [Fact]
    public void LowAlphaBecomesTransparentAndBigFramesAreRefused()
    {
        var atlas = SpriteAtlas.Montar([Quadro(4, 4, 10, 20, 30, 100), Quadro(4, 4, 10, 20, 30, 200)]);
        Assert.Equal(16, atlas.Lado);
        Assert.Equal(0, atlas.Pixels[0].A);
        Assert.Equal((10, 20, 30, 255), Px(atlas, 5, 0));
        Assert.Throws<InvalidDataException>(() => SpriteAtlas.Montar([Quadro(300, 10, 1, 1, 1)]));
        Assert.Throws<InvalidDataException>(() => SpriteAtlas.Montar([.. Enumerable.Range(0, 5).Select(_ => Quadro(200, 200, 1, 1, 1))]));
        Assert.Throws<InvalidDataException>(() => SpriteAtlas.Montar([]));
    }

    [Fact]
    public void IndexZeroIsTransparentAndColorsAreExactWhenTheyFit()
    {
        var atlas = SpriteAtlas.Montar([Quadro(3, 3, 255, 0, 0), Quadro(3, 3, 0, 0, 0)]);
        var (idx, pal) = atlas.Indexar(256);
        Assert.Equal(0, pal[0].A);
        Assert.Equal(3, pal.Length); // o transparente, o vermelho e o preto
        Assert.Equal(0, idx[3]); // o texel entre os quadros
        RgbaColor vermelho = pal[idx[0]], preto = pal[idx[4]];
        Assert.Equal((255, 0, 0), (vermelho.R, vermelho.G, vermelho.B));
        Assert.Equal((0, 0, 0), (preto.R, preto.G, preto.B));
        Assert.NotEqual(0, idx[4]); // o preto opaco não vira o transparente
    }

    [Fact]
    public void ManyColorsAreReducedAndOpaqueTexelsNeverUseIndexZero()
    {
        // 400 cores diferentes num quadro de 20x20
        var px = Enumerable.Range(0, 400).Select(i => new RgbaColor((byte)(i % 20 * 12), (byte)(i / 20 * 12), (byte)(i % 7 * 30), 255)).ToArray();
        var atlas = SpriteAtlas.Montar([(20, 20, px)]);
        var (idx, pal) = atlas.Indexar(256);
        Assert.InRange(pal.Length, 2, 256);
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 20; x++) Assert.NotEqual(0, idx[y * atlas.Lado + x]);
        Assert.Equal(0, idx[20]); // fora do quadro
    }
}
