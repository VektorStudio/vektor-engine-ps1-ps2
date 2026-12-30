using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O item 56c (ps1cli sprite render3d): um .glb vira sprites em 8 direções (ou 2, de lado) com as animações dele, pelo
/// Blender do PC. A montagem dos quadros é conferida com PNG feitos aqui; o caminho inteiro, com o Blender de verdade e o
/// personagem de teste da engine (sem o Blender, a parte do Blender não prova nada e diz isso).
/// </summary>
public class SpriteRender3dTests
{
    private static string Temp()
    {
        string d = Path.Combine(Path.GetTempPath(), "render3d_teste_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>Um quadro do "Blender" de 128 x 192: transparente com um retângulo de cor (lado l, o pé em baixo, no centro).</summary>
    private static ImagemRgba Quadro(int l, RgbaColor cor)
    {
        var im = ImagemRgba.Vazia(128, 192);
        for (int y = 192 - 2 * l; y < 192; y++)
            for (int x = 64 - l / 2; x < 64 + l / 2; x++) im.Px[y * 128 + x] = cor;
        return im;
    }

    [Fact]
    public void TheDirectionsAreEightEvery45DegreesOrTwoSideViews()
    {
        var oito = SpriteRender3d.Direcoes(8);
        Assert.Equal(["d0", "d1", "d2", "d3", "d4", "d5", "d6", "d7"], oito.Select(d => d.Nome));
        Assert.Equal([0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f], oito.Select(d => d.Angulo));
        // de lado: virado para a direita da tela = a câmera do lado direito dele (270)
        Assert.Equal([("direita", 270f), ("esquerda", 90f)], SpriteRender3d.Direcoes(2));
        Assert.Throws<ArgumentException>(() => SpriteRender3d.Direcoes(4));
    }

    [Fact]
    public void FramesAreReducedWithOneScaleOnePaletteAndOneFolderPerAnimationAndDirection()
    {
        string png = Temp(), proj = Temp();
        try
        {
            // 2 animações x 2 direções x 3 quadros; o quadro 1 do "andar" é menor (a escala tem de ficar: sem aparar)
            RgbaColor[] cores = [new(200, 40, 40, 255), new(40, 200, 40, 255), new(40, 40, 200, 255), new(220, 200, 40, 255)];
            foreach (var (anim, a) in new[] { ("andar", 0), ("parado", 2) })
                for (int k = 0; k < 2; k++)
                    for (int q = 0; q < 3; q++)
                        Quadro(anim == "andar" && q == 1 ? 32 : 64, cores[a + k]).GravarPng(Path.Combine(png, $"{anim}__{k}__{q:000}.png"));
            File.WriteAllText(Path.Combine(png, "lixo.png.txt"), "");
            var o = new Render3dOpcoes(Direcoes: 2, Quadros: 3, Largura: 32, Altura: 48, Cores: 3, Separar: true);
            List<Render3dSprite> r = SpriteRender3d.Montar(png, proj, "guarda", o, escala: 3.0);
            Assert.Equal(["guarda_andar_direita", "guarda_andar_esquerda", "guarda_parado_direita", "guarda_parado_esquerda"],
                r.Select(x => Path.GetFileName(x.Pasta)).Order());
            var todas = new HashSet<(byte, byte, byte)>();
            foreach (Render3dSprite s in r)
            {
                Assert.Equal(3, s.Quadros);
                string[] q = [.. Directory.GetFiles(s.Pasta, "quadro_*.png").Order()];
                Assert.Equal(3, q.Length);
                foreach (string f in q)
                {
                    ImagemRgba im = ImagemRgba.Abrir(f);
                    Assert.Equal((32, 48), (im.Largura, im.Altura));
                    Assert.All(im.Px, p => Assert.True(p.A is 0 or 255)); // o alfa duro
                    foreach (RgbaColor p in im.Px.Where(p => p.A != 0)) todas.Add((p.R, p.G, p.B));
                }
                // a altura no jogo: o quadro mostra 3 m no lado maior (o de 48)
                Assert.Equal(3.0f, SpriteInfo.Ler(s.Pasta, []).Altura, 3);
            }
            Assert.True(todas.Count <= 3, $"{todas.Count} cores: a paleta tem de ser uma só para todos os quadros");
            // a mesma escala: o retângulo de 64 x 128 (de 128 x 192) vira 16 x 32; o de 32 x 64, 8 x 16 (não foi esticado)
            static (int W, int H) Visivel(string f) => SpriteFerramentas.Caixa(ImagemRgba.Abrir(f)) is { } c ? (c.W, c.H) : (0, 0);
            string andar = r.First(x => x.Anim == "andar").Pasta;
            Assert.Equal((16, 32), Visivel(Path.Combine(andar, "quadro_00.png")));
            Assert.Equal((8, 16), Visivel(Path.Combine(andar, "quadro_01.png")));
            // o resumo
            using JsonDocument j = JsonDocument.Parse(File.ReadAllText(Path.Combine(proj, "assets", "sprites", "guarda_render3d.json")));
            Assert.Equal(4, j.RootElement.GetProperty("sprites").GetArrayLength());
            Assert.Equal(270f, j.RootElement.GetProperty("direcoes")[0].GetProperty("angulo").GetSingle());
        }
        finally
        {
            Directory.Delete(png, true);
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public void TheEngineTestCharacterIsRenderedByBlenderWithItsAnimations()
    {
        if (SpriteRender3d.AcharBlender() == null)
        {
            Assert.Null(SpriteRender3d.AcharBlender()); // sem o Blender no PC: não há o que provar aqui
            return;
        }
        string raiz = WorldRoomsCodegenTests.RepoRoot();
        string glb = Path.Combine(raiz, "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");
        string proj = Temp();
        try
        {
            var log = new List<string>();
            List<Render3dSprite> r = SpriteRender3d.Gerar(glb, proj, "teste", new Render3dOpcoes(Direcoes: 2, Quadros: 2, Largura: 16, Altura: 32, Separar: true), raiz, log.Add);
            Assert.Contains(log, l => l.StartsWith("RENDER3D OK", StringComparison.Ordinal));
            // o personagem de teste tem os 3 clipes do jogo: cada um em 2 direções
            Assert.Equal(["andar", "parado", "pular"], r.Select(x => x.Anim).Distinct().Order());
            Assert.Equal(6, r.Count);
            foreach (Render3dSprite s in r)
            {
                ImagemRgba q0 = ImagemRgba.Abrir(Path.Combine(s.Pasta, "quadro_00.png"));
                Assert.NotNull(SpriteFerramentas.Caixa(q0)); // o modelo apareceu no quadro
            }
            // o pulo mexe: os 2 quadros do "pular" são diferentes
            string pular = r.First(x => x.Anim == "pular").Pasta;
            Assert.NotEqual(ImagemRgba.Abrir(Path.Combine(pular, "quadro_00.png")).Valores(), ImagemRgba.Abrir(Path.Combine(pular, "quadro_01.png")).Valores());
            // e o build monta o atlas de cada um (o mesmo do PS1 e do PS2)
            foreach (Render3dSprite s in r)
                SpriteAtlas.Montar([.. Directory.GetFiles(s.Pasta, "*.png").Order().Select(ImagemRgba.Abrir).Select(q => (q.Largura, q.Altura, q.Px))]);
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }
}
