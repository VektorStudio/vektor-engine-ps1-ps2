using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os corpos base dos modelos padrão no PS2 (item 10 do pedido 2): cada .glb de tools/modelos_padrao abre como o
/// personagem do PS2 (o esqueleto dentro dos ossos e dos 2 pesos da engine), com os triângulos crescendo de nível a nível
/// e abaixo do alvo de cada um.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ModelosPadraoTests
{
    private static string Pasta()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "tools", "modelos_padrao");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("tools/modelos_padrao");
    }

    [Theory]
    [InlineData("corpo_m")]
    [InlineData("corpo_f")]
    public void OCorpoBaseAbreComoPersonagemDoPs2(string corpo)
    {
        int antes = 0;
        foreach (int nivel in new[] { 300, 600, 1200 })
        {
            var problemas = new List<string>();
            Ps2PersonagemDados d = Ps2Personagem.Ler(Path.Combine(Pasta(), $"{corpo}_{nivel}.glb"), problemas)!;
            Assert.NotNull(d);
            Assert.True(d.NOssos is > 11 and <= Ps2Personagem.MaxOssos, $"{d.NOssos} ossos");
            int tri = d.Pos.Count / 3;
            Assert.InRange(tri, antes + 1, nivel);
            Assert.All(d.Pesos, p => Assert.True(p.Count(x => x > 0) <= Ps2Personagem.MaxPesos));
            antes = tri;
        }
    }
}
