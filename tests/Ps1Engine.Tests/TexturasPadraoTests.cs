using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// As texturas padrão do Studio (item 9 do pedido 2): cada uma emenda nas bordas (a costura da repetição não é maior que a
/// diferença entre pixels vizinhos de dentro), o pacote no repositório é o que o gerador faz hoje (TIM igual byte a byte)
/// e aparece na lista de pacotes do 📦 do Studio.
/// </summary>
public sealed class TexturasPadraoTests
{
    private static string Repo()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(TexturePacks.Root(d.FullName))) return d.FullName;
        throw new DirectoryNotFoundException("tools/texture_packs");
    }

    [Fact]
    public void TodasEmendamNasBordas()
    {
        foreach (TexturaPadraoDef d in TexturasPadrao.Todas)
        {
            RgbaColor[] px = TexturasPadrao.Gerar(d);
            Assert.Equal(d.Lado * d.Lado, px.Length);
            // a costura de uma textura que não emenda passa bem de 2 (o tijolo com a junta na borda dava 14,8)
            Assert.True(TexturasPadrao.Emenda(px, d.Lado) < 1.6f, $"{d.Nome} {d.Rotulo}: emenda {TexturasPadrao.Emenda(px, d.Lado)}");
            Assert.True(d.Lado is 64 or 128 && d.Bits is 4 or 8);
        }
        // um ruído qualquer, sem repetição, não passa na conferência
        var rnd = new Random(1);
        var solto = new RgbaColor[64 * 64];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++) solto[y * 64 + x] = new RgbaColor((byte)(x * 4), (byte)(y * 4), (byte)rnd.Next(4), 255);
        Assert.True(TexturasPadrao.Emenda(solto, 64) > 2f);
    }

    [Fact]
    public void OPacoteDoRepositorioEOQueOGeradorFaz()
    {
        string repo = Repo();
        TexturePack p = TexturePacks.List(repo).Single(x => x.Id == TexturasPadrao.Id);
        Assert.Equal(TexturasPadrao.Todas.Select(t => t.Nome), p.Textures.Select(t => t.Name));
        foreach (TexturaPadraoDef d in TexturasPadrao.Todas)
        {
            byte[] tim = TimTextureCompiler.Compile(d.Lado, d.Lado, TexturasPadrao.Gerar(d), d.Bits == 8 ? TimBppMode.Bpp8 : TimBppMode.Bpp4);
            Assert.Equal(tim, File.ReadAllBytes(TexturePacks.TimPath(repo, p, p.Textures.Single(t => t.Name == d.Nome))));
            Assert.NotNull(TexturasPadrao.Png(repo, d.Nome));
        }
        Assert.True(File.Exists(Path.Combine(TexturePacks.Root(repo), TexturasPadrao.Id, "LICENCA.txt")));
    }
}
