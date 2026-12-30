using Ps1Engine.Core.Common;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O ícone do aplicativo (item 47): o .ico com os 4 tamanhos, cada um um PNG que abre no tamanho certo.</summary>
public sealed class IconeAppTests
{
    [Fact]
    public void IcoHasTheFourSizesAsPngsCenteredOnTransparent()
    {
        // uma imagem larga (200x100) vermelha: no quadrado, faixas transparentes em cima e embaixo
        using var img = new SKBitmap(200, 100);
        img.Erase(SKColors.Red);
        using SKData png = img.Encode(SKEncodedImageFormat.Png, 100);
        byte[] ico = IconeApp.Gerar(png.ToArray());
        Assert.Equal((ushort)0, BitConverter.ToUInt16(ico, 0));
        Assert.Equal((ushort)1, BitConverter.ToUInt16(ico, 2));
        Assert.Equal((ushort)4, BitConverter.ToUInt16(ico, 4));
        for (int i = 0; i < 4; i++)
        {
            int e = 6 + 16 * i, t = IconeApp.Tamanhos[i];
            Assert.Equal(t >= 256 ? 0 : t, ico[e]);
            Assert.Equal(32, BitConverter.ToUInt16(ico, e + 6));
            int tamanho = BitConverter.ToInt32(ico, e + 8), offset = BitConverter.ToInt32(ico, e + 12);
            Assert.True(offset + tamanho <= ico.Length);
            using SKBitmap b = SKBitmap.Decode(ico.AsSpan(offset, tamanho).ToArray());
            Assert.Equal((t, t), (b.Width, b.Height));
            Assert.Equal(0, b.GetPixel(t / 2, 0).Alpha);            // a faixa de cima, transparente
            Assert.Equal(SKColors.Red, b.GetPixel(t / 2, t / 2));   // o meio, a imagem
        }
        Assert.Throws<InvalidDataException>(() => IconeApp.Gerar([1, 2, 3]));

        // sem o fundo: um círculo azul num fundo branco com um ponto branco no meio (ligado ao círculo, não ao fundo)
        using var bola = new SKBitmap(100, 100);
        using (var c = new SKCanvas(bola))
        {
            c.Clear(SKColors.White);
            using var azul = new SKPaint { Color = SKColors.Blue, IsAntialias = false };
            c.DrawCircle(50, 50, 30, azul);
            using var branco = new SKPaint { Color = SKColors.White, IsAntialias = false };
            c.DrawCircle(50, 50, 5, branco);
        }
        using SKBitmap sem = IconeApp.SemFundo(bola, IconeApp.Tolerancia);
        Assert.Equal(0, sem.GetPixel(2, 2).Alpha);               // o fundo de fora, transparente
        Assert.Equal(SKColors.Blue, sem.GetPixel(50, 30));       // o círculo, intacto
        Assert.Equal(SKColors.White, sem.GetPixel(50, 50));      // o branco de dentro, intacto (não toca as pontas)
        using SKData pngBola = bola.Encode(SKEncodedImageFormat.Png, 100);
        byte[] icoSem = IconeApp.Gerar(pngBola.ToArray(), semFundo: true);
        int off256 = BitConverter.ToInt32(icoSem, 6 + 16 * 3 + 12), tam256 = BitConverter.ToInt32(icoSem, 6 + 16 * 3 + 8);
        using SKBitmap grande = SKBitmap.Decode(icoSem.AsSpan(off256, tam256).ToArray());
        Assert.Equal(0, grande.GetPixel(2, 2).Alpha);            // a ponta de fora do círculo, transparente
        Assert.Equal(255, grande.GetPixel(128, 2).Alpha);         // aparado: o círculo encosta na borda de cima
        Assert.EndsWith(Path.Combine("Ps1Engine.Studio", "Assets", "app.ico"), IconeApp.Destino("raiz"), StringComparison.Ordinal);
    }
}
