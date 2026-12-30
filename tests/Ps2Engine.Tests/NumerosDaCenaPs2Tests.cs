using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>AS2 (16/11/2026): os números da cena do viewport contra os limites do PS2 (o <see cref="Ps2Projeto"/>).</summary>
public sealed class NumerosDaCenaPs2Tests
{
    [Fact]
    public void BytesDaTexturaNoPs2SegueAContaDoBuild()
    {
        // a largura do buffer do GS: no mínimo 128 em 4 bits e 64 em 8, mais a paleta (256 bytes e 1 KB)
        Assert.Equal(128 * 64 / 2 + 256, NumerosDaCena.BytesDaTextura(64, 64, 4, true));
        Assert.Equal(256 * 256 / 2 + 256, NumerosDaCena.BytesDaTextura(256, 256, 4, true));
        Assert.Equal(64 * 32 + 1024, NumerosDaCena.BytesDaTextura(32, 32, 8, true));
        Assert.Equal(256 * 256 + 1024, NumerosDaCena.BytesDaTextura(256, 256, 8, true));
    }

    [Fact]
    public void ComparaComOsLimitesDosModelos()
    {
        var n = NumerosDaCena.Somar([(3494 * 3, 3494, true)], [(256, 256, 8)], true);
        var r = NumerosDaCena.CompararPs2(n);
        Assert.Equal(3, r.Count);
        Assert.Equal(3L * 3494, r[0].Medido);
        Assert.Equal(Ps2Projeto.MaxVertsModelos, r[0].Limite);
        Assert.True(r[0].Ok);
        Assert.Equal(Ps2Projeto.MaxModelos, r[1].Limite);
        Assert.Equal(Ps2Projeto.TexturasBytesMax, r[2].Limite);
        Assert.True(r[2].Ok);
        var demais = NumerosDaCena.Somar([(40000, 12000, false)], [], true);
        Assert.False(NumerosDaCena.CompararPs2(demais)[0].Ok);
    }
}
