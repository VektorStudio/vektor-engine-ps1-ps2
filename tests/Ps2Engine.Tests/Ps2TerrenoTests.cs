using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O terreno do PS2 (Ps2Terreno): o mapa de altura de assets/terreno vira a grade do terreno_ia.c, com a altura de cada
/// vértice pela imagem (claro = alto), a luz nas cores e a mesma conta de altura do chão do jogo (Terreno_Altura).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2TerrenoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2terr_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2TerrenoTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>Um morro redondo: branco no meio, preto nas bordas.</summary>
    private static void Morro(string arq, int lado = 64)
    {
        using var bmp = new SKBitmap(lado, lado);
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++)
            {
                float dx = (x - (lado - 1) / 2f) / (lado / 2f), dy = (y - (lado - 1) / 2f) / (lado / 2f);
                byte v = (byte)Math.Clamp(255 * (1 - Math.Sqrt(dx * dx + dy * dy)), 0, 255);
                bmp.SetPixel(x, y, new SKColor(v, v, v));
            }
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arq, png.ToArray());
    }

    [Fact]
    public void HeightmapBecomesTheGridWithLightAndTheSameGroundHeightAsTheGame()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoTerreno");
        Assert.True(File.Exists(Path.Combine(p, "src", "terreno_ia.h")), "o modelo tem o terreno");
        var problemas = new List<string>();
        // sem o mapa: o terreno_ia.c vazio (o chão de xadrez)
        Assert.Equal(0, Ps2Terreno.Gerar(p, problemas));
        Assert.Contains("const int g_TerrLado = 0;", File.ReadAllText(Path.Combine(p, "src", "terreno_ia.c")), StringComparison.Ordinal);

        Morro(Path.Combine(p, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoAltura));
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        info.TerrenoTamanho = 32f;
        info.TerrenoAltura = 5f;
        info.TerrenoLado = 33;
        Ps2Projeto.Salvar(p, info);
        Assert.Equal(32 * 32 * 2, Ps2Terreno.Gerar(p, problemas));
        Assert.Empty(problemas);
        Ps2TerrenoDados d = Ps2Terreno.Ler(p, problemas)!;
        Assert.Equal((33, 32f), (d.Lado, d.Tamanho));
        // o meio é o alto (perto de 5 m), as bordas ficam em 0
        Assert.InRange(d.Altura[16 * 33 + 16], 4.6f, 5.0f);
        Assert.Equal(0f, d.Altura[0]);
        Assert.All(d.Cor, c => Assert.True(c.X is >= 0 and <= 1 && c.Y is >= 0 and <= 1 && c.Z is >= 0 and <= 1));
        // a luz: a encosta virada para a luz (+X, +Z) fica mais clara que a do outro lado
        Assert.True(d.Cor[16 * 33 + 24].Length() > d.Cor[16 * 33 + 8].Length());
        // a altura do chão: nos vértices, a da tabela; no meio da célula (na diagonal), a média dos 2 cantos
        float c = d.Tamanho / (d.Lado - 1);
        Assert.Equal(d.Altura[16 * 33 + 16], Ps2Terreno.Altura(d, 0, 0), 4);
        float meio = 0.5f * (d.Altura[10 * 33 + 20] + d.Altura[11 * 33 + 21]);
        Assert.Equal(meio, Ps2Terreno.Altura(d, -16 + 20.5f * c, -16 + 10.5f * c), 4);
        // o C: o lado, o tamanho e os números C válidos
        string codigo = File.ReadAllText(Path.Combine(p, "src", "terreno_ia.c"));
        Assert.Contains("const int g_TerrLado = 33;", codigo, StringComparison.Ordinal);
        Assert.Contains("const float g_TerrTamanho = 32.0f;", codigo, StringComparison.Ordinal);
        Assert.Contains($"g_TerrAltura[{33 * 33}]", codigo, StringComparison.Ordinal);
        Assert.Contains($"g_TerrCor[{33 * 33 * 3}]", codigo, StringComparison.Ordinal);
    }

    [Fact]
    public void ColorImageGivesTheColorAndBadSizesAreClamped()
    {
        string p = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(Path.Combine(p, "src"));
        Ps2Projeto.Salvar(p, new Ps2ProjetoInfo { TerrenoLado = 200 });
        Morro(Path.Combine(p, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoAltura), 16);
        using (var bmp = new SKBitmap(8, 8))
        {
            bmp.Erase(new SKColor(200, 20, 20));
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(p, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoCor), png.ToArray());
        }
        var problemas = new List<string>();
        Ps2TerrenoDados d = Ps2Terreno.Ler(p, problemas)!;
        Assert.Equal(Ps2Terreno.LadoMax, d.Lado);
        Assert.Contains(problemas, s => s.Contains("terrenoLado", StringComparison.Ordinal));
        // a cor da imagem, só com a luz por cima: o vermelho domina
        Assert.All(d.Cor, k => Assert.True(k.X > 4 * k.Y && k.X > 4 * k.Z));
    }
}
