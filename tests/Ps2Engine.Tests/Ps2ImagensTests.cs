using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As imagens pelo IPU (Ps2Imagens): cada imagem de assets/telas vira um quadro MPEG-2 (o cabeçalho de sequência
/// 00 00 01 B3 com o tamanho certo), uma potência de 2 fica com o mesmo tamanho (textura), o resto cabe em 640x448 em
/// múltiplos de 16, e o C lista cada uma pelo nome.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ImagensTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2img_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2ImagensTests() => Directory.CreateDirectory(Path.Combine(_dir, "src"));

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

    private void Imagem(string nome, int l, int a)
    {
        using var bmp = new SKBitmap(l, a);
        bmp.Erase(new SKColor(200, 40, 40));
        Directory.CreateDirectory(Path.Combine(_dir, Ps2Imagens.Pasta));
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(_dir, Ps2Imagens.Pasta, nome), png.ToArray());
    }

    [Fact]
    public void ImagesBecomeMpeg2FramesListedByName()
    {
        if (Ps1Engine.Core.Video.Editing.Ffmpeg.Find(Raiz.Repo()) == null) return; // sem o FFmpeg do projeto
        Imagem("Carregando.png", 1280, 720);
        Imagem("chao.png", 128, 64);
        var problemas = new List<string>();
        var a = Ps2Imagens.Converter(_dir, Path.Combine(_dir, Ps2Imagens.Pasta, "Carregando.png"), problemas)!;
        Assert.Empty(problemas);
        // 1280x720 cabe em 640x448: 640 x 360 -> 352 (múltiplo de 16)
        Assert.Equal(("carregando", 640, 352), (a.Nome, a.Largura, a.Altura));
        Assert.Equal(new byte[] { 0, 0, 1, 0xB3 }, a.M2v[..4]);
        int l = (a.M2v[4] << 4) | (a.M2v[5] >> 4), h = ((a.M2v[5] & 0xF) << 8) | a.M2v[6];
        Assert.Equal((640, 352), (l, h));
        var b = Ps2Imagens.Converter(_dir, Path.Combine(_dir, Ps2Imagens.Pasta, "chao.png"), problemas)!;
        Assert.Equal((128, 64), (b.Largura, b.Altura));
        Assert.True(a.M2v.Length < 640 * 352 * 4 / 50, $"{a.M2v.Length} bytes"); // bem menor que a imagem crua
        Assert.Equal(2, Ps2Imagens.Gerar(_dir, problemas));
        string c = File.ReadAllText(Path.Combine(_dir, "src", "imagens_ia.c"));
        Assert.Contains("{ \"carregando\", s_img0,", c, StringComparison.Ordinal);
        Assert.Contains("{ \"chao\", s_img1,", c, StringComparison.Ordinal);
        Assert.Contains("const int g_ImagensIaCount = 2;", c, StringComparison.Ordinal);
    }
}
