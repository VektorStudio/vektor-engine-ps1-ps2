using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

// B1 (26/10): a paleta da sala
public class PaletaDaSalaTests
{
    private static readonly string[] Nomes = ["t0", "t1", "t2"];

    private static string Projeto()
    {
        string dir = Path.Combine(Path.GetTempPath(), "paleta_sala_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static RgbaColor[] Img(int seed)
    {
        var px = new RgbaColor[32 * 32];
        for (int i = 0; i < px.Length; i++)
            px[i] = new RgbaColor((byte)(i % 32 * 6 + seed * 20), (byte)(i / 32 * 5 + seed * 10), (byte)(seed * 60), 255);
        return px;
    }

    [Fact]
    public void OGrupoSaiComAMesmaPaletaEGuardaOsOriginais()
    {
        string proj = Projeto();
        try
        {
            for (int i = 0; i < 3; i++) TextureLibrary.Save(proj, $"t{i}", 32, 32, Img(i), eightBit: true);
            byte[] antes = File.ReadAllBytes(TextureLibrary.PathFor(proj, "t0"));
            var g = new PaletaGrupo { Nome = "casa", Texturas = ["t0", "t1", "t2"], Cores = 256 };
            PaletaDaSala.Gravar(proj, [g]);
            PaletaDaSala.Aplicar(proj, PaletaDaSala.Ler(proj).Single());

            var cluts = Nomes.Select(n => TextureLibrary.DecodeIndexed(File.ReadAllBytes(TextureLibrary.PathFor(proj, n))).Clut).ToList();
            Assert.Equal(cluts[0], cluts[1]);
            Assert.Equal(cluts[0], cluts[2]);
            Assert.Equal(antes, File.ReadAllBytes(Path.Combine(PaletaDaSala.PastaOriginais(proj), "tex_t0.tim")));

            // aplicar de novo parte do original: o resultado não muda (não perde cor a cada vez)
            byte[] uma = File.ReadAllBytes(TextureLibrary.PathFor(proj, "t1"));
            PaletaDaSala.Aplicar(proj, g);
            Assert.Equal(uma, File.ReadAllBytes(TextureLibrary.PathFor(proj, "t1")));

            Assert.True(PaletaDaSala.Restaurar(proj, "t0"));
            Assert.Equal(antes, File.ReadAllBytes(TextureLibrary.PathFor(proj, "t0")));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void TexturaQueNaoExisteEErro()
    {
        string proj = Projeto();
        try
        {
            Assert.Throws<ArgumentException>(() => PaletaDaSala.Aplicar(proj, new PaletaGrupo { Nome = "x", Texturas = ["nada"] }));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }
}
