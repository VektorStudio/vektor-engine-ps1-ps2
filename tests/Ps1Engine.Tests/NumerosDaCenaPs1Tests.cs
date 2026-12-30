using Ps1Engine.Core.Producao;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>AS2 (16/11/2026): os números da cena do viewport contra os limites do PS1 (o <see cref="Ps1Budget"/>).</summary>
public sealed class NumerosDaCenaPs1Tests
{
    [Fact]
    public void BytesDaTexturaNoPs1ContaOsPixelsEAPaleta()
    {
        Assert.Equal(64 * 64 / 2 + 16 * 2, NumerosDaCena.BytesDaTextura(64, 64, 4, false));
        Assert.Equal(128 * 128 + 256 * 2, NumerosDaCena.BytesDaTextura(128, 128, 8, false));
        Assert.Equal(64 * 64 * 2, NumerosDaCena.BytesDaTextura(64, 64, 16, false));
        Assert.Equal(0, NumerosDaCena.BytesDaTextura(0, 64, 4, false));
    }

    [Fact]
    public void SomaOsObjetosEAsTexturas()
    {
        var n = NumerosDaCena.Somar([(30, 10, true), (12, 4, false)], [(64, 64, 4)], false);
        Assert.Equal(2, n.Objetos);
        Assert.Equal(42, n.Vertices);
        Assert.Equal(14, n.Triangulos);
        Assert.Equal(10, n.TriangulosComTextura);
        Assert.Equal(1, n.Texturas);
        Assert.Equal(NumerosDaCena.BytesDaTextura(64, 64, 4, false), n.TexturaBytes);
    }

    [Fact]
    public void ComparaComAsLinhasDoQuadroEAVram()
    {
        var pouco = NumerosDaCena.Somar([(30, 10, false)], [], false);
        var r = NumerosDaCena.CompararPs1(pouco, 30);
        Assert.Equal(2, r.Count);
        Assert.Equal(Ps1Budget.FrameLines(30), r[0].Limite);
        Assert.Equal(Ps1Budget.EstimateLines(10, 0, 0), r[0].Medido);
        Assert.True(r[0].Ok);
        Assert.True(r[1].Ok);
        // muitos triângulos com textura passam do quadro de 30 fps (526 linhas)
        var muito = NumerosDaCena.Somar([(60000, 20000, true)], [], false);
        Assert.False(NumerosDaCena.CompararPs1(muito, 30)[0].Ok);
        Assert.Equal(Ps1Budget.FrameLines(60), NumerosDaCena.CompararPs1(pouco, 60)[0].Limite);
    }
}
