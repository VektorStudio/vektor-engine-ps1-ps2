using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A prévia como o PS2 mostra (item 49d): a textura do GS volta às cores da imagem (4 bits em ordem, 8 bits pela ordem
/// CSM1 da paleta), a prévia de um objeto completo e o tirar do jogo e trazer de volta.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PreviaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2previa_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2PreviaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static SKColor Cor(int x, int y, int cores) { int k = (x / 2 + y / 2 * 16) % cores; return new SKColor((byte)(k * 5), (byte)(255 - k * 3), (byte)(k * 7 % 256)); }

    /// <summary>Um objeto com a textura de <paramref name="cores"/> cores e um cubo em OBJ.</summary>
    private static string Objeto(string ia, string nome, int cores)
    {
        string d = Path.Combine(ia, nome);
        Directory.CreateDirectory(d);
        using (var bmp = new SKBitmap(32, 32))
        {
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++) bmp.SetPixel(x, y, Cor(x, y, cores));
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(d, "textura.png"), png.ToArray());
        }
        File.WriteAllText(Path.Combine(d, "malha.obj"), "v -0.5 0 -0.5\nv 0.5 0 -0.5\nv 0.5 0 0.5\nv -0.5 0 0.5\nv -0.5 -1 -0.5\nv 0.5 -1 -0.5\nv 0.5 -1 0.5\nv -0.5 -1 0.5\n" +
            "f 1 2 3\nf 1 3 4\nf 5 7 6\nf 5 8 7\nf 1 5 6\nf 1 6 2\nf 2 6 7\nf 2 7 3\nf 3 7 8\nf 3 8 4\nf 4 8 5\nf 4 5 1\n");
        new IaObjeto { Pasta = nome, Nome = nome, Malha = "malha.obj", Textura = "textura.png", Faces = 12 }.Save(d);
        return d;
    }

    [Fact]
    public void GsTextureGoesBackToTheImageColorsInBothFormats()
    {
        foreach (int cores in new[] { 12, 200 }) // 12 cores = 4 bits sem perda; 200 = 8 bits sem perda
        {
            string d = Objeto(Path.Combine(_dir, "ia" + cores), "obj", cores);
            var problemas = new List<string>();
            Ps2Projeto.Ps2Textura t = Ps2Projeto.TexturaDoObjeto(d, IaObjeto.Load(d), problemas)!;
            Assert.Equal(cores <= 16 ? 4 : 8, t.Bits);
            int[] argb = t.Argb();
            for (int y = 0; y < t.Lado; y++)
                for (int x = 0; x < t.Lado; x++)
                {
                    SKColor c = Cor(x, y, cores);
                    Assert.Equal(unchecked((int)(0xFF000000u | ((uint)c.Red << 16) | ((uint)c.Green << 8) | c.Blue)), argb[y * t.Lado + x]);
                }
        }
    }

    [AvaloniaFact]
    public void PreviewShowsTheObjectAndMovesItOutOfTheGameAndBack()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPrevia");
        Objeto(IaOrquestrador.PastaIa(p), "caixa", 200);
        PreviaPs2 v = Ps2Previa.De(p, "caixa");
        Assert.False(v.ForaDoJogo);
        Assert.NotNull(v.Malha);
        Assert.Equal(12, v.Triangulos);
        Assert.Equal((8, 32), (v.Textura!.Bits, v.Textura.Lado));
        Assert.Equal(v.Textura.BytesVram, v.BytesVram);
        Assert.Contains("12 triângulos", v.Resumo(), StringComparison.Ordinal);
        // a janela abre com o objeto e a textura; tirar do jogo leva para assets/ia_fora e o build não lê mais
        var w = new Ps2PreviaWindow(p, "caixa");
        w.Show();
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_previa.png"));
        Assert.Equal("caixa", w.Previa!.Pasta);
        Ps2Previa.Descartar(p, "caixa", descartar: true);
        Assert.Empty(Ps2Projeto.NomesModelos(p));
        Assert.Equal(["caixa"], Ps2Previa.ObjetosFora(p));
        Assert.True(Ps2Previa.De(p, "caixa").ForaDoJogo);
        Ps2Previa.Descartar(p, "caixa", descartar: false);
        Assert.Equal(["caixa"], Ps2Projeto.NomesModelos(p));
        Assert.Empty(Ps2Previa.ObjetosFora(p));
        w.Close();
    }
}
