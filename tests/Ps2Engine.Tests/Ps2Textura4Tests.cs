using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As texturas de 4 bits (PSMT4) dos objetos: no "auto", só quando a imagem já tem até 16 cores (nada muda); no "4bits",
/// todas em 16 cores com o pontilhado ordenado; no "8bits", todas em 256. O empacotamento é o que o GS lê (2 pixels por
/// byte, o da esquerda nos 4 bits de baixo; 16 cores em ordem, alfa 0x80) e vai igual para o C e para o pacote do disco.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2Textura4Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2tex4_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2Textura4Tests() => Directory.CreateDirectory(_dir);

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

    private IaObjeto Objeto(Func<int, int, SKColor> cor, int lado = 32)
    {
        using var bmp = new SKBitmap(lado, lado);
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++) bmp.SetPixel(x, y, cor(x, y));
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(_dir, "textura.png"), png.ToArray());
        return new IaObjeto { Nome = "teste", Malha = "malha.obj", Textura = "textura.png" };
    }

    private static readonly SKColor[] Quatro = [new(255, 0, 255), new(0, 255, 255), new(20, 30, 40), new(250, 240, 10)];

    [Fact]
    public void AutoUsesFourBitsOnlyWhenTheImageHasUpTo16Colors()
    {
        IaObjeto o = Objeto((x, y) => Quatro[(x / 4 + y / 4) & 3]);
        var problemas = new List<string>();
        Ps2Projeto.Ps2Textura t = Ps2Projeto.TexturaDoObjeto(_dir, o, problemas)!;
        Assert.Empty(problemas);
        Assert.Equal((4, 32, 32 * 32 / 2, 16), (t.Bits, t.Lado, t.Indices.Length, t.Clut.Length));
        // cada pixel volta com a cor exata da imagem (sem perda), pelo índice de 4 bits
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                SKColor c = Quatro[(x / 4 + y / 4) & 3];
                uint k = t.Clut[t.Indice(x, y)];
                Assert.Equal(c.Red | ((uint)c.Green << 8) | ((uint)c.Blue << 16) | (0x80u << 24), k);
            }
        // o pixel da esquerda fica nos 4 bits de baixo do byte (como o GS lê o PSMT4)
        Assert.Equal(t.Indice(0, 0), t.Indices[0] & 15);
        Assert.Equal(t.Indice(1, 0), t.Indices[0] >> 4);
        Assert.Equal(128 * 32 / 2 + 256, t.BytesVram); // o buffer do PSMT4 tem 128 de largura e a paleta, um bloco

        // com mais de 16 cores, o auto fica em 8 bits; o "8bits" força 8 mesmo com 4 cores
        IaObjeto muitas = Objeto((x, y) => new SKColor((byte)(x * 8), (byte)(y * 8), 128));
        Assert.Equal(8, Ps2Projeto.TexturaDoObjeto(_dir, muitas, problemas)!.Bits);
        IaObjeto poucas = Objeto((x, y) => Quatro[(x + y) & 3]);
        Ps2Projeto.Ps2Textura t8 = Ps2Projeto.TexturaDoObjeto(_dir, poucas, problemas, "8bits")!;
        Assert.Equal((8, 32 * 32, 256), (t8.Bits, t8.Indices.Length, t8.Clut.Length));
    }

    [Fact]
    public void LabPaletteTakesItsOwnPathInBothDepths()
    {
        // um degradê de 48x48 (não é potência de 2 e tem mais de 256 cores: vai pela pixelização)
        IaObjeto o = Objeto((x, y) => new SKColor((byte)(x * 5), (byte)(y * 5), (byte)(255 - x * 3)), 48);
        var problemas = new List<string>();
        Ps2Projeto.Ps2Textura rgb4 = Ps2Projeto.TexturaDoObjeto(_dir, o, problemas, "4bits")!;
        Ps2Projeto.Ps2Textura lab4 = Ps2Projeto.TexturaDoObjeto(_dir, o, problemas, "4bits", "lab")!;
        Ps2Projeto.Ps2Textura lab8 = Ps2Projeto.TexturaDoObjeto(_dir, o, problemas, "8bits", "lab")!;
        Assert.Empty(problemas);
        Assert.Equal((4, 32), (lab4.Bits, lab4.Lado));
        Assert.Equal(8, lab8.Bits);
        // as cores do CIELAB não são as do caminho RGB (o caminho novo foi usado), e cabem nas 16
        var corLab = Enumerable.Range(0, 32 * 32).Select(i => lab4.Clut[lab4.Indice(i % 32, i / 32)]).Distinct().ToList();
        var corRgb = Enumerable.Range(0, 32 * 32).Select(i => rgb4.Clut[rgb4.Indice(i % 32, i / 32)]).Distinct().ToList();
        Assert.InRange(corLab.Count, 2, 16);
        Assert.NotEqual(corRgb.OrderBy(c => c), corLab.OrderBy(c => c));
    }

    [Fact]
    public void FourBitsModeReducesToSixteenColorsWithOrderedDithering()
    {
        // um degradê de 32 tons: em 16 cores com o Bayer 4x4, os pixels vizinhos de uma faixa se alternam
        IaObjeto o = Objeto((x, y) => new SKColor((byte)(x * 8), (byte)(x * 8), (byte)(x * 8)));
        var problemas = new List<string>();
        Ps2Projeto.Ps2Textura t = Ps2Projeto.TexturaDoObjeto(_dir, o, problemas, "4bits")!;
        Assert.Empty(problemas);
        Assert.Equal((4, 16), (t.Bits, t.Clut.Length));
        Assert.All(t.Clut, k => Assert.True(k == 0 || (k >> 24) == 0x80));
        // o pontilhado: numa mesma coluna, as linhas não são todas iguais (sem ele, cada coluna teria uma cor só)
        int colunasMistas = 0;
        for (int x = 0; x < 32; x++)
        {
            var naColuna = new HashSet<int>();
            for (int y = 0; y < 32; y++) naColuna.Add(t.Indice(x, y));
            if (naColuna.Count > 1) colunasMistas++;
        }
        Assert.True(colunasMistas >= 8, $"só {colunasMistas} colunas com o pontilhado");
    }
}
