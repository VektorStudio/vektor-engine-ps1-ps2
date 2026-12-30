using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

// B3 (26/10): as variantes de paleta
public class VariantesDePaletaTests
{
    private static string Projeto()
    {
        string dir = Path.Combine(Path.GetTempPath(), "variantes_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static RgbaColor[] Img()
    {
        var px = new RgbaColor[32 * 32];
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor((byte)(120 + i % 32 * 3), (byte)(110 + i / 32 * 2), 90, 255);
        return px;
    }

    [Fact]
    public void ATexturaGanhaUmaLinhaDePaletaPorVarianteEAImagemFicaIgual()
    {
        string proj = Projeto();
        try
        {
            TextureLibrary.Save(proj, "pare", 32, 32, Img(), eightBit: false);
            string path = TextureLibrary.PathFor(proj, "pare");
            var antes = TextureLibrary.DecodeIndexed(File.ReadAllBytes(path));
            VariantesDePaleta.AplicarNaTextura(proj, "pare", ["sujo", "sangue"]);
            byte[] tim = File.ReadAllBytes(path);
            var depois = TextureLibrary.DecodeIndexed(tim);
            Assert.Equal(3, VariantesDePaleta.Linhas(tim));
            Assert.Equal(antes.Indices, depois.Indices);                // a imagem não muda
            Assert.Equal(antes.Clut, depois.Clut.Take(16).ToArray());    // a linha 0 é a original
            Assert.Equal(48, depois.Clut.Length);

            // aplicar de novo parte da linha 0: o mesmo resultado (depois da paleta da sala, por exemplo)
            VariantesDePaleta.AplicarNaTextura(proj, "pare", ["sujo", "sangue"]);
            Assert.Equal(tim, File.ReadAllBytes(path));

            // a variante "sangue": a cor média puxa para o vermelho
            var media0 = TexturePlan.MeanColor(TexturePlan.ArgbDaLinha(path, 0))!.Value;
            var media2 = TexturePlan.MeanColor(TexturePlan.ArgbDaLinha(path, 2))!.Value;
            Assert.True(media2.X - media2.Y > media0.X - media0.Y + 0.1f, $"sangue {media2}, original {media0}");

            // o alocador põe as 3 linhas juntas, e o plano grava a paleta da linha escolhida
            TexturePlan plan = TexturePlan.Build(proj);
            PlannedTexture pt = plan.Find("pare")!;
            Assert.Equal(3, pt.Linhas);
            Assert.Equal(pt.Cba + 128, pt.CbaDa(2));
            Assert.Equal(pt.Cba + 128, pt.CbaDa(9)); // fora: a última
            var ft = new FaceTexture(0, 0, 1, 0, 0, 1, pt.CbaDa(2), pt.Tsb);
            Assert.Equal(media2, plan.MeanColor(ft)!.Value);
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void ATransparenteFicaEOPretoNaoSome()
    {
        Assert.Equal(0, VariantesDePaleta.Aplicar(0, "queimado"));
        ushort escuro = VariantesDePaleta.Aplicar(0x0421, "queimado"); // um cinza bem escuro vira preto: com o bit STP
        Assert.NotEqual(0, escuro);
        Assert.Throws<ArgumentException>(() => VariantesDePaleta.Aplicar(0x1234, "nada"));
    }
}
