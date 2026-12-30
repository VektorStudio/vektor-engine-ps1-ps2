using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>HE4: a transparência do objeto leva o alfa da imagem para a paleta (o recorte em 0 ou cheio; a mistura na escala do GS).</summary>
[Collection("Ps2")]
public sealed class Ps2TransparenciaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2transp_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2TransparenciaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>16x16: a metade de cima cheia (alfa 255), a de baixo com alfa 64 (o vidro).</summary>
    private IaObjeto Objeto(string transparencia, int lado = 16)
    {
        using var bmp = new SKBitmap(new SKImageInfo(lado, lado, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++) bmp.SetPixel(x, y, new SKColor(40, 120, 200, (byte)(y < lado / 2 ? 255 : 64)));
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(_dir, "textura.png"), png.ToArray());
        return new IaObjeto { Nome = "vidro", Malha = "malha.obj", Textura = "textura.png", Transparencia = transparencia };
    }

    private static uint AlfaEm(Ps2Projeto.Ps2Textura t, int x, int y) => t.Clut[t.Indice(x, y)] >> 24;

    [Theory]
    [InlineData("", 0x80u, 0x80u)]           // opaca: o alfa da imagem é ignorado (como antes)
    [InlineData("recorte", 0x80u, 0x00u)]    // o alfa 64 (abaixo da metade) vira buraco
    [InlineData("mistura", 0x80u, 0x20u)]    // 64 de 255 na escala do GS (0 a 0x80): 32
    public void OAlfaDaImagemVaiParaAPaleta(string transparencia, uint cima, uint baixo)
    {
        var problemas = new List<string>();
        Ps2Projeto.Ps2Textura t = Ps2Projeto.TexturaDoObjeto(_dir, Objeto(transparencia), problemas)!;
        Assert.Empty(problemas);
        Assert.Equal(cima, AlfaEm(t, 3, 2));
        Assert.Equal(baixo, AlfaEm(t, 3, 12));
    }

    [Fact]
    public void ATexturaQueNaoServeAvisaEFicaOpaca()
    {
        // 20x20 não é potência de 2: vai pela pixelização, que não leva o alfa
        IaObjeto o = Objeto("mistura", 20);
        var problemas = new List<string>();
        Ps2Projeto.Ps2Textura t = Ps2Projeto.TexturaDoObjeto(_dir, o, problemas)!;
        Assert.Contains(problemas, p => p.Contains("transparência", StringComparison.Ordinal));
        Assert.All(t.Clut.Where(c => c != 0), c => Assert.Equal(0x80u, c >> 24));
    }
}
