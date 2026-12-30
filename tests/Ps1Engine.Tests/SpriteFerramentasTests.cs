using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>As ferramentas de sprite do item 56b (ps1cli sprite): a arte vira os quadros de assets/sprites/&lt;nome&gt;/.</summary>
public class SpriteFerramentasTests
{
    private static RgbaColor Branco => new(255, 255, 255, 255);
    private static RgbaColor Vermelho => new(200, 30, 30, 255);
    private static (byte, byte, byte, byte) V(RgbaColor c) => (c.R, c.G, c.B, c.A);

    /// <summary>Fundo branco w × h com um quadrado vermelho de lado q em (x, y) e, dentro dele, um ponto branco no centro.</summary>
    private static ImagemRgba Desenho(int w, int h, int x, int y, int q)
    {
        var im = ImagemRgba.Vazia(w, h);
        for (int i = 0; i < im.Px.Length; i++) im.Px[i] = Branco;
        for (int yy = y; yy < y + q; yy++)
            for (int xx = x; xx < x + q; xx++) im.Px[yy * w + xx] = Vermelho;
        im.Px[(y + q / 2) * w + x + q / 2] = Branco;
        return im;
    }

    [Fact]
    public void CutoutRemovesTheBorderBackgroundKeepsInnerWhiteAndTrims()
    {
        ImagemRgba r = SpriteFerramentas.Recortar(Desenho(40, 30, 10, 8, 12));
        Assert.Equal((12, 12), (r.Largura, r.Altura));
        Assert.All(r.Px.Where((_, i) => i != 6 * 12 + 6), p => Assert.Equal(V(Vermelho), V(p)));
        Assert.Equal(V(Branco), V(r[6, 6])); // o branco de dentro não encosta na borda: fica
        ImagemRgba b = SpriteFerramentas.Recortar(Desenho(40, 30, 10, 8, 12), buracos: true);
        Assert.Equal(0, b[6, 6].A);
    }

    [Fact]
    public void FitScalesOnceWithNearestNeighbourAndAnchors()
    {
        ImagemRgba r = SpriteFerramentas.Recortar(Desenho(40, 30, 10, 8, 12));
        ImagemRgba e = SpriteFerramentas.Encaixar(r, 32, 48, "baixo");
        Assert.Equal((32, 48), (e.Largura, e.Altura));
        Assert.Equal((0, 16, 32, 32), SpriteFerramentas.Caixa(e));
        Assert.Equal(2, e.Px.Where(p => p.A != 0).Select(p => (p.R, p.G, p.B)).Distinct().Count()); // sem cor misturada
        Assert.Equal((0, 0, 32, 32), SpriteFerramentas.Caixa(SpriteFerramentas.Encaixar(r, 32, 48, "cima")));
        Assert.Throws<ArgumentException>(() => SpriteFerramentas.Encaixar(r, 8, 8, "lado"));
    }

    [Fact]
    public void PixelateLimitsColoursForA4BitClutAndOutlines()
    {
        var degrade = ImagemRgba.Vazia(64, 64);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                degrade.Px[y * 64 + x] = x is < 8 or >= 56 ? new RgbaColor(0, 0, 0, 0) : new RgbaColor((byte)(x * 4), (byte)(y * 4), 128, 255);
        ImagemRgba p = SpriteFerramentas.Pixelar(degrade, 16, 16, cores: 15);
        Assert.Equal((16, 16), (p.Largura, p.Altura));
        Assert.All(p.Px, c => Assert.True(c.A is 0 or 255));
        Assert.InRange(SpriteFerramentas.PaletaDe(p).Length, 2, 15);
        ImagemRgba c = SpriteFerramentas.Pixelar(degrade, 20, 16, cores: 15, contorno: true);
        Assert.InRange(SpriteFerramentas.PaletaDe(c).Length, 2, 15); // 14 do desenho + a do contorno
        Assert.Contains(c.Px, p => V(p) == (20, 16, 24, 255));
        // o contorno fica em volta: o pixel ao lado do desenho, na mesma linha
        var caixa = SpriteFerramentas.Caixa(p)!.Value;
        Assert.Equal(((byte)20, (byte)16, (byte)24, (byte)255), V(c[(20 - caixa.W) / 2 - 1, 8]));
        Assert.Throws<ArgumentException>(() => SpriteFerramentas.Pixelar(degrade, 8, 8, cores: 300));
    }

    [Fact]
    public void SheetAndSliceAreInverse()
    {
        var quadros = Enumerable.Range(0, 5).Select(i =>
        {
            var q = ImagemRgba.Vazia(8, 6);
            q.Px[i] = new RgbaColor((byte)(40 * i + 10), 0, 0, 255);
            return q;
        }).ToList();
        ImagemRgba f = SpriteFerramentas.Folha(quadros, colunas: 3, espaco: 1);
        Assert.Equal((3 * 9 - 1, 2 * 7 - 1), (f.Largura, f.Altura));
        List<ImagemRgba> volta = SpriteFerramentas.Fatiar(f, 8, 6, espaco: 1);
        Assert.Equal(5, volta.Count);
        for (int i = 0; i < 5; i++) Assert.Equal(quadros[i].Valores(), volta[i].Valores());
    }

    [Fact]
    public void SimpleFramesSeamlessAndPreview()
    {
        ImagemRgba r = SpriteFerramentas.Encaixar(SpriteFerramentas.Recortar(Desenho(40, 30, 10, 8, 12)), 16, 20);
        List<ImagemRgba> sobe = SpriteFerramentas.QuadrosSimples(r, 4, "sobe");
        Assert.Equal(SpriteFerramentas.Caixa(r)!.Value.Y - 1, SpriteFerramentas.Caixa(sobe[1])!.Value.Y);
        Assert.Equal(SpriteFerramentas.Caixa(r)!.Value.Y + 1, SpriteFerramentas.Caixa(sobe[3])!.Value.Y);
        Assert.Throws<ArgumentException>(() => SpriteFerramentas.QuadrosSimples(r, 2, "gira"));

        var t = ImagemRgba.Vazia(16, 16);
        for (int i = 0; i < t.Px.Length; i++) t.Px[i] = new RgbaColor((byte)(i * 7 % 256), (byte)(i * 13 % 256), 90, 255);
        ImagemRgba e = SpriteFerramentas.Emendar(t);
        // na borda vale a cópia deslocada de meia imagem: a coluna 0 e a 15 vêm das colunas 8 e 7 vizinhas na original
        for (int y = 0; y < 16; y++)
        {
            Assert.Equal(V(t[8, (y + 8) % 16]), V(e[0, y]));
            Assert.Equal(V(t[7, (y + 8) % 16]), V(e[15, y]));
        }
        Assert.Equal((48, 48), (SpriteFerramentas.Repetir(t).Largura, SpriteFerramentas.Repetir(t).Altura));

        ImagemRgba pv = SpriteFerramentas.Previa(r, 4);
        Assert.Equal((64, 80), (pv.Largura, pv.Altura));
        Assert.All(pv.Px, c => Assert.Equal(255, c.A));
    }

    [Fact]
    public void FramesSavedInTheProjectAreReadBackByTheAtlasOfBothConsoles()
    {
        string proj = Path.Combine(Path.GetTempPath(), "sprite56_" + Guid.NewGuid().ToString("N"));
        try
        {
            ImagemRgba r = SpriteFerramentas.Pixelar(SpriteFerramentas.Recortar(Desenho(40, 30, 10, 8, 12)), 24, 24, cores: 15);
            List<ImagemRgba> quadros = SpriteFerramentas.QuadrosSimples(r, 4, "sobe");
            Directory.CreateDirectory(Path.Combine(proj, "assets", "sprites", "gato"));
            File.WriteAllText(Path.Combine(proj, "assets", "sprites", "gato", "velho.png"), "x");
            string pasta = SpriteFerramentas.GravarNoProjeto(proj, "gato", quadros, new SpriteInfo { Fps = 6, Altura = 0.5f });
            Assert.False(File.Exists(Path.Combine(pasta, "velho.png")));
            Assert.Equal(4, Directory.GetFiles(pasta, "*.png").Length);
            // a ida e volta: o PNG gravado e lido de novo tem os mesmos pixels
            for (int i = 0; i < 4; i++) Assert.Equal(quadros[i].Valores(), ImagemRgba.Abrir(Path.Combine(pasta, $"quadro_{i:00}.png")).Valores());
            SpriteAtlas atlas = SpriteAtlas.DaPasta(pasta);
            Assert.Equal(4, atlas.Quadros.Count);
            Assert.All(atlas.Quadros, q => Assert.Equal((24, 24), (q.Largura, q.Altura)));
            var problemas = new List<string>();
            Assert.Equal(6, SpriteInfo.Ler(pasta, problemas).Fps);
            Assert.Empty(problemas);
            Assert.True(atlas.Indexar(16).Paleta.Length <= 16); // cabe na CLUT de 4 bits do PS1
            // um quadro grande demais é recusado antes de gravar
            Assert.Throws<InvalidDataException>(() => SpriteFerramentas.GravarNoProjeto(proj, "grande", [ImagemRgba.Vazia(300, 10)]));
            Assert.False(Directory.Exists(Path.Combine(proj, "assets", "sprites", "grande")));
            Assert.Throws<ArgumentException>(() => SpriteFerramentas.GravarNoProjeto(proj, "../fora", quadros));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }
}
