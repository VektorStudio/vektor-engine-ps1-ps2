using System.Numerics;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O esqueleto que o Studio manda para o IK dos pés e o "olhar para" do jogo de PS2 (item 14 da fila do documento mestre):
/// as 2 pernas achadas pela forma (a canela filha da coxa) e a cabeça, com as juntas no lugar certo no espaço do jogo.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2IkTests
{
    [Fact]
    public void ReadyCharacterHasTwoLegsAndAHeadWithJointsInPlace()
    {
        var problemas = new List<string>();
        Ps2PersonagemDados? d = Ps2Personagem.Ler("preset:Soldado", problemas);
        Assert.NotNull(d);
        Assert.Empty(problemas);
        Ps2PersEsqueleto? e = d!.Esqueleto;
        Assert.NotNull(e);
        Assert.Equal(2, e!.Pernas.Count);
        Assert.True(e.Cabeca >= 0);
        // na pose do 1º quadro do 1º clipe: o quadril acima do joelho, o joelho acima do tornozelo, o tornozelo perto do chão
        Matrix4x4[] q = d.Clipes[0].Quadros[0];
        foreach (var (coxa, canela, ossoPe, pe) in e.Pernas)
        {
            Assert.Equal(coxa, e.Pais[canela]);
            Vector3 h = Vector3.Transform(e.Juntas[coxa], q[coxa]), k = Vector3.Transform(e.Juntas[canela], q[canela]), a = Vector3.Transform(pe, q[ossoPe]);
            Assert.True(h.Y > k.Y && k.Y > a.Y, $"quadril {h.Y}, joelho {k.Y}, tornozelo {a.Y}");
            Assert.InRange(a.Y, -0.05f, 0.25f);
        }
        // as 2 pernas, uma de cada lado
        float x0 = Vector3.Transform(e.Juntas[e.Pernas[0].Coxa], q[e.Pernas[0].Coxa]).X, x1 = Vector3.Transform(e.Juntas[e.Pernas[1].Coxa], q[e.Pernas[1].Coxa]).X;
        Assert.True(x0 * x1 < 0);
        // a cabeça no alto
        Assert.True(Vector3.Transform(e.Juntas[e.Cabeca], q[e.Cabeca]).Y > 1.2f);
        // o C gerado leva os arrays
        string c = Ps2Personagem.Codigo(d);
        Assert.Contains("const int g_PersIaPernas[6] = {", c, StringComparison.Ordinal);
        Assert.DoesNotContain("g_PersIaPernas[6] = {-1", c, StringComparison.Ordinal);
        Assert.Contains("const int g_PersIaCabeca = " + e.Cabeca + ";", c, StringComparison.Ordinal);
    }

    [Fact]
    public void FourLeggedOrNoCharacterGetsNoLegIk()
    {
        // sem personagem: os arrays vazios (o jogo fica sem IK)
        string vazio = Ps2Personagem.Codigo(null);
        Assert.Contains("const int g_PersIaPernas[6] = {-1, -1, -1, -1, -1, -1};", vazio, StringComparison.Ordinal);
        Assert.Contains("const int g_PersIaCabeca = -1;", vazio, StringComparison.Ordinal);
    }
}
