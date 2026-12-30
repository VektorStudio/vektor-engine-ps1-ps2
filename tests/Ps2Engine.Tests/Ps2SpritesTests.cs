using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>Os atlas dos sprites 2D no jogo de PS2 (itens 45a e 45d): assets/sprites → src/sprites_ia.c.</summary>
public sealed class Ps2SpritesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2sprites_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private void Png(string atlas, string nome, int w, int h, SKColor cor)
    {
        string d = Path.Combine(_dir, "assets", "sprites", atlas);
        Directory.CreateDirectory(d);
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) bmp.SetPixel(x, y, x == 0 ? SKColors.Transparent : cor);
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(d, nome), png.ToArray());
    }

    [Fact]
    public void AtlasGoesToTheGameWithTransparentColorZeroAndTheFrameTable()
    {
        Png("zumbi", "q0.png", 8, 16, new SKColor(200, 40, 40));
        Png("zumbi", "q1.png", 8, 16, new SKColor(40, 200, 40));
        File.WriteAllText(Path.Combine(_dir, "assets", "sprites", "zumbi", "sprite.json"), "{ \"altura\": 1.8, \"fps\": 6, \"modo\": \"esferico\" }");
        var problemas = new List<string>();
        Assert.Equal(1, Ps2Sprites.Gerar(_dir, problemas));
        Assert.Empty(problemas);
        string c = File.ReadAllText(Path.Combine(_dir, "src", "sprites_ia.c"));
        Assert.Contains("{ \"zumbi\", 32, s_spr0_tex, s_spr0_clut, 2, s_spr0_ret, 1.8f, 6, SPR_ESFERICO, 1 },", c, StringComparison.Ordinal);
        Assert.Contains("s_spr0_ret[8] = {0,0,8,16,9,0,8,16};", c, StringComparison.Ordinal);
        Assert.Contains("const int g_SpritesIaCount = 1;", c, StringComparison.Ordinal);
        // a paleta: a cor 0 transparente (0) e as duas cores opacas com o alfa 0x80 (o 1,0 do GS)
        Assert.Contains("s_spr0_clut[256] __attribute__((aligned(16))) = {0x00000000,0x802828C8,0x8028C828,", c, StringComparison.Ordinal);
    }

    [Fact]
    public void ClutUsesTheCsm1OrderAndKeepsColorZeroTransparent()
    {
        var pal = Enumerable.Range(0, 256).Select(i => new Ps1Engine.Core.Assets.Textures.RgbaColor((byte)i, 0, 0, 255)).ToArray();
        uint[] clut = Ps2Sprites.Clut(pal);
        Assert.Equal(0u, clut[0]);
        Assert.Equal(0x80000008u, clut[16]); // a cor 8 vai para a posição 16 (CSM1: os bits 3 e 4 trocados)
        Assert.Equal(0x80000010u, clut[8]);
    }

    [Fact]
    public void BrokenFolderIsLeftOutWithAReasonAndMoreThanEightAtlasAreRefused()
    {
        for (int i = 0; i < 9; i++) Png($"a{i}", "q.png", 4, 4, SKColors.White);
        Directory.CreateDirectory(Path.Combine(_dir, "assets", "sprites", "0ruim"));
        File.WriteAllBytes(Path.Combine(_dir, "assets", "sprites", "0ruim", "q.png"), [1, 2, 3]);
        var problemas = new List<string>();
        Assert.Equal(8, Ps2Sprites.Gerar(_dir, problemas));
        Assert.Contains(problemas, p => p.Contains("'a8'", StringComparison.Ordinal) && p.Contains("até 8 atlas", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("'0ruim'", StringComparison.Ordinal) && p.Contains("não abre", StringComparison.Ordinal));
    }
}
