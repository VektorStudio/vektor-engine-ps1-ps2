using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Textures;
using Xunit;

namespace Ps1Engine.Tests;

public class VramAllocatorTests
{
    private static byte[] Tim(int w, int h, TimBppMode mode, int seed)
    {
        var px = new RgbaColor[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = new RgbaColor((byte)(i * 7 + seed), (byte)(i * 13 + seed * 3), (byte)(i * 29), 255);
        }
        return TimTextureCompiler.Compile(w, h, px, mode);
    }

    [Fact]
    public void TexturesGetDistinctNonOverlappingPlaces()
    {
        // o compilador sempre grava (320,0) / CLUT (0,480): sem o alocador, as três se sobrescreveriam (DT-12)
        var input = new[]
        {
            ("A.TIM", Tim(64, 64, TimBppMode.Bpp4, 1)),
            ("B.TIM", Tim(32, 32, TimBppMode.Bpp8, 2)),
            ("C.TIM", Tim(128, 64, TimBppMode.Bpp4, 3)),
        };
        VramLayout layout = VramAllocator.Allocate(input);

        Assert.True(layout.Success, string.Join("; ", layout.Errors));
        Assert.Equal(3, layout.Placements.Count);
        Assert.Empty(VramAllocator.FindOverlaps(layout));
        foreach (VramPlacement p in layout.Placements)
        {
            Assert.True(p.Image.X >= 320, $"{p.Name} invade a área dos framebuffers");
            Assert.Equal(p.Image.X / 64, (p.Image.X + p.Image.W - 1) / 64); // não cruza página
            Assert.NotNull(p.Clut);
            Assert.Equal(0, p.Clut!.Value.X % 16);
            Assert.True(p.Clut.Value.Y >= 480);
        }
        Assert.Equal(256, layout.Placements.Single(p => p.Name == "B.TIM").Clut!.Value.W);
    }

    [Fact]
    public void RelocatedTimStaysValidAndCarriesNewPositions()
    {
        byte[] tim = Tim(16, 16, TimBppMode.Bpp4, 9);
        var place = new VramPlacement("X.TIM", 4, new VramRect(448, 256, 4, 16), new VramRect(32, 481, 16, 1));
        byte[] moved = VramAllocator.Relocate(tim, place);
        Assert.Empty(AssetValidator.Tim(moved));
        Assert.Equal(32, BitConverter.ToUInt16(moved, 8 + 4));
        Assert.Equal(481, BitConverter.ToUInt16(moved, 8 + 6));
        int imgOff = 8 + BitConverter.ToInt32(moved, 8);
        Assert.Equal(448, BitConverter.ToUInt16(moved, imgOff + 4));
        Assert.Equal(256, BitConverter.ToUInt16(moved, imgOff + 6));
    }

    [Fact]
    public void TextureWiderThanAPageIsAnError()
    {
        VramLayout layout = VramAllocator.Allocate([("BIG.TIM", Tim(512, 8, TimBppMode.Bpp8, 1))]);
        Assert.False(layout.Success);
        Assert.Contains(layout.Errors, e => e.Contains("página", StringComparison.Ordinal));
    }

    // B1 (26/10): as texturas com a mesma paleta (a paleta da sala) apontam para uma CLUT só
    [Fact]
    public void PaletaIgualECarregadaUmaVez()
    {
        var imgs = new[] { Pixels(32, 32, 1), Pixels(32, 32, 2), Pixels(32, 32, 3) };
        List<ushort> pal = TimTextureCompiler.BuildSharedPalette(imgs, 256);
        var input = imgs.Select((px, i) => ($"T{i}.TIM", TimTextureCompiler.CompileWithPalette(32, 32, px, pal, TimBppMode.Bpp8, TimDither.FloydSteinberg)))
            .Append(("X.TIM", Tim(32, 32, TimBppMode.Bpp8, 9))).ToArray();
        VramLayout layout = VramAllocator.Allocate(input);
        Assert.True(layout.Success, string.Join("; ", layout.Errors));
        Assert.Empty(VramAllocator.FindOverlaps(layout));
        var cluts = layout.Placements.Select(p => p.Clut!.Value).ToList();
        Assert.Equal(cluts[0], cluts[1]);
        Assert.Equal(cluts[0], cluts[2]);
        Assert.NotEqual(cluts[0], cluts[3]); // a outra paleta tem o seu lugar
    }

    // B1: 40 texturas de 8 bits com paletas diferentes: antes passava de 32 e dava "área de paletas cheia"; agora as que
    // não cabem na faixa abaixo da tela vão para o fundo das páginas de textura, sem encostar em nada
    [Fact]
    public void MaisDe32PaletasDe8BitsVaoParaOFundoDasPaginas()
    {
        var input = Enumerable.Range(0, 40).Select(i => ($"T{i:00}.TIM", Tim(16, 16, TimBppMode.Bpp8, i))).ToArray();
        VramLayout layout = VramAllocator.Allocate(input, [("FONTE.TIM", Tim(64, 64, TimBppMode.Bpp4, 99))]);
        Assert.True(layout.Success, string.Join("; ", layout.Errors));
        Assert.Empty(VramAllocator.FindOverlaps(layout));
        var cluts = layout.Placements.Where(p => p.Name != "FONTE.TIM").Select(p => p.Clut!.Value).ToList();
        Assert.Equal(40, cluts.Distinct().Count());
        Assert.Equal(32, cluts.Count(c => c.X < 320 && c.Y >= 480)); // a faixa abaixo da tela
        Assert.All(cluts.Where(c => c.X >= 320), c => Assert.True(c.X % 16 == 0 && c.Y >= 256, $"paleta em {c}"));
    }

    // B3: a paleta de várias linhas (as variantes) fica em linhas seguidas, na mesma coluna
    [Fact]
    public void PaletaDeVariasLinhasFicaInteira()
    {
        byte[] tim = Tim(16, 16, TimBppMode.Bpp4, 5);
        byte[] tres = ComLinhasDePaleta(tim, 3);
        VramLayout layout = VramAllocator.Allocate([("A.TIM", Tim(16, 16, TimBppMode.Bpp4, 1)), ("B.TIM", tres)]);
        Assert.True(layout.Success, string.Join("; ", layout.Errors));
        Assert.Empty(VramAllocator.FindOverlaps(layout));
        VramRect c = layout.Placements.Single(p => p.Name == "B.TIM").Clut!.Value;
        Assert.Equal(3, c.H);
        Assert.True(c.Y + c.H <= 512);
    }

    private static RgbaColor[] Pixels(int w, int h, int seed)
    {
        var px = new RgbaColor[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor((byte)(i * 3 + seed * 40), (byte)(i * 5 + seed), (byte)(i * 11), 255);
        return px;
    }

    /// <summary>A mesma TIM com a paleta repetida em n linhas (o bloco CLUT com h = n).</summary>
    private static byte[] ComLinhasDePaleta(byte[] tim, int n)
    {
        int len = BitConverter.ToInt32(tim, 8), cw = BitConverter.ToUInt16(tim, 16);
        byte[] cores = tim.AsSpan(20, cw * 2).ToArray();
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(tim, 0, 8);
        w.Write(12 + cw * 2 * n);
        w.Write(BitConverter.ToUInt16(tim, 12));
        w.Write(BitConverter.ToUInt16(tim, 14));
        w.Write((ushort)cw);
        w.Write((ushort)n);
        for (int i = 0; i < n; i++) w.Write(cores);
        w.Write(tim, 8 + len, tim.Length - 8 - len);
        return ms.ToArray();
    }
}
