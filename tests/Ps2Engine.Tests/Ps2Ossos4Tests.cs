using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>I2: o ator com "ossos4" guarda até 4 pesos por vértice (somando 255); sem, os 2 maiores.</summary>
public sealed class Ps2Ossos4Tests
{
    [Fact]
    public void Ossos4GuardaAteQuatroPesos()
    {
        string glb = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");
        var problemas = new List<string>();
        Ps2PersonagemDados? dois = Ps2Personagem.LerAtor(glb, problemas);
        Ps2PersonagemDados? quatro = Ps2Personagem.LerAtor(glb, problemas, null, true);
        Assert.NotNull(dois);
        Assert.NotNull(quatro);
        Assert.All(dois!.Pesos, w => Assert.True(w[2] == 0 && w[3] == 0));
        Assert.All(quatro!.Pesos, w => Assert.Equal(255, w[0] + w[1] + w[2] + w[3]));
        Assert.Equal(dois.Pos.Count, quatro.Pos.Count);
    }
}
