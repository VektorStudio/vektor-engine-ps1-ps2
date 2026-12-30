using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O IK dos pés do PS1 (DT-190), do lado do Studio: as pernas achadas pela forma do esqueleto (a coxa e a canela que
/// chegam ao chão; os braços e a arma não) e a tabela g_CharLegs no characters_data.c. A conta das 2 juntas é provada
/// no console pelo IKPESTEST.
/// </summary>
public class IkPesTests
{
    private static BakedCharacter Bake(string arquivo)
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        var (root, objs) = CharacterBuilder.Load(Path.Combine(proj, "characters", arquivo));
        var problems = new List<string>();
        BakedCharacter ch = CharacterBuilder.Bake(objs, root, problems);
        Assert.Empty(problems);
        return ch;
    }

    [Fact]
    public void OJogadorTemAsDuasPernasEOsBracosFicamDeFora()
    {
        BakedCharacter ch = Bake("jogador.ps1char.json");
        Assert.Equal(2, ch.Legs.Count);
        Assert.Equal(["CoxaE", "CoxaD"], ch.Legs.Select(l => ch.Parts[l.Thigh].Name));
        Assert.Equal(["CanelaE", "CanelaD"], ch.Legs.Select(l => ch.Parts[l.Shin].Name));
        foreach (BakedLeg l in ch.Legs)
        {
            Assert.InRange(l.SoleY, 300, 700); // a sola fica 30 a 70 cm abaixo do joelho (Y para baixo)
            Assert.InRange(Math.Abs((int)l.SoleX), 0, 100);
        }
    }

    [Fact]
    public void ATabelaVaiParaOCharactersDataComQuatroVagas()
    {
        BakedCharacter ch = Bake("jogador.ps1char.json");
        string c = CharacterBuilder.Generate([ch]);
        Assert.Contains("const CharLegSet g_CharLegs[1] = {", c, StringComparison.Ordinal);
        BakedLeg e = ch.Legs[0], d = ch.Legs[1];
        Assert.Contains($"{{ 0, 2, {{ {{ {e.Thigh}, {e.Shin}, {{ {e.SoleX}, {e.SoleY}, {e.SoleZ} }} }}, {{ {d.Thigh}, {d.Shin}, {{ {d.SoleX}, {d.SoleY}, {d.SoleZ} }} }}, {{ 0, 0, {{ 0, 0, 0 }} }}, {{ 0, 0, {{ 0, 0, 0 }} }} }} }},", c, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_CharLegSetCount = 1;", c, StringComparison.Ordinal);
        // sem pernas: nada da tabela (os símbolos do C são fracos)
        string vazio = CharacterBuilder.Generate([ch with { Legs = [] }]);
        Assert.DoesNotContain("g_CharLegs", vazio, StringComparison.Ordinal);
        // o tipo no C bate com o que o gerador escreve
        string h = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "include", "characters.h"));
        Assert.Contains("CharLeg legs[CHAR_LEGS_MAX];", h, StringComparison.Ordinal);
        Assert.Contains("#define CHAR_LEGS_MAX  4", h, StringComparison.Ordinal);
    }

    [Fact]
    public void OJogoDeExemploJaTemAsPernasGeradas()
    {
        string c = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "src", "characters_data.c"));
        Assert.Contains("const CharLegSet g_CharLegs[", c, StringComparison.Ordinal);
    }
}
