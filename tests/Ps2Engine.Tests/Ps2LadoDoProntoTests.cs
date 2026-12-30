using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DT-336 (23/10): o personagem pronto do Studio no PS2 sem espelho. No jogo do PS2 o lado esquerdo do personagem fica em
/// +X (como no .glb e na pose ao vivo); o pronto do Studio tem o Y para baixo e a esquerda em −X, e vai pela meia volta em
/// torno do Z. Antes, virar só o Y deixava a esquerda em −X: a arma do Soldado ia para a mão esquerda.
/// </summary>
public class Ps2LadoDoProntoTests
{
    private static int Osso(Ps2PersRepouso r, string nome) => Array.FindIndex(r.Nomes, n => n == nome);

    [Theory]
    [InlineData("Soldado")]
    [InlineData("Humano")]
    public void AEsquerdaDoProntoFicaEmMaisX(string pronto)
    {
        var problemas = new List<string>();
        Ps2PersRepouso r = Ps2Personagem.Repouso("preset:" + pronto, problemas)!;
        Assert.NotNull(r);
        foreach (var (e, d) in new[] { ("BraçoE", "BraçoD"), ("CoxaE", "CoxaD") })
        {
            int ie = Osso(r, e), id = Osso(r, d);
            Assert.True(ie >= 0 && id >= 0, $"{pronto}: sem {e}/{d} ({string.Join(", ", r.Nomes)})");
            Assert.True(r.Juntas[ie].X > r.Juntas[id].X, $"{pronto}: {e} em X {r.Juntas[ie].X:0.000}, {d} em X {r.Juntas[id].X:0.000}");
        }
        // um giro, não um espelho: a matriz de cada osso continua com o determinante positivo
        Assert.All(r.Matrizes, m => Assert.True(m.GetDeterminant() > 0));
    }

    [Fact]
    public void AArmaDoSoldadoFicaNaMaoDireita()
    {
        Ps2PersRepouso r = Ps2Personagem.Repouso("preset:Soldado", [])!;
        int arma = Osso(r, "Arma"), maoD = Osso(r, "AntebraçoD");
        Assert.True(arma >= 0 && maoD >= 0, string.Join(", ", r.Nomes));
        Assert.True(r.Juntas[arma].X < 0, $"a arma em X {r.Juntas[arma].X:0.000} (a direita é −X)");
        Assert.Equal(MathF.Sign(r.Juntas[maoD].X), MathF.Sign(r.Juntas[arma].X));
    }
}
