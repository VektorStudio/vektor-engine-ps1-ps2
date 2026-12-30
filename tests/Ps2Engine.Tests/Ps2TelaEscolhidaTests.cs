using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ2: o build liga a tela de 16 bits sozinho quando as texturas não cabem na VRAM que sobra na de 32.</summary>
public sealed class Ps2TelaEscolhidaTests
{
    [Fact]
    public void TelaDe32PassaPara16SoQuandoAsTexturasNaoCabem()
    {
        int livre32 = Ps2Orcamento.VramLivre("32"), livre16 = Ps2Orcamento.VramLivre("16");

        Assert.Equal("32", Ps2Projeto.TelaEscolhida("32", "vu1", livre32, out string? m1));
        Assert.Null(m1);

        Assert.Equal("16", Ps2Projeto.TelaEscolhida("32", "vu1", livre32 + 1, out string? m2));
        Assert.Contains("tela de 16 bits", m2);
        Assert.DoesNotContain("anel", m2);

        Assert.Equal("16", Ps2Projeto.TelaEscolhida("32", "ee", livre16 + 1, out string? m3));
        Assert.Contains("anel", m3);
    }

    [Fact]
    public void Ps2glEOProjetoDe16FicamComoEstao()
    {
        Assert.Equal("32", Ps2Projeto.TelaEscolhida("32", "ps2gl", 4 * 1024 * 1024, out string? m1));
        Assert.Null(m1);
        Assert.Equal("16", Ps2Projeto.TelaEscolhida("16", "vu1", 0, out string? m2));
        Assert.Null(m2);
    }
}
