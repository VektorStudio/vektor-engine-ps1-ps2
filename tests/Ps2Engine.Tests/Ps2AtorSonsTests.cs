using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// F7 (29/11/2026): os sons nos quadros dos clipes do ator ("sons" no atores.json) viram a tabela g_AtoresSons (o tipo,
/// o clipe pelo nome, o quadro, o som e o tom); o que não confere fica de fora com o motivo; sem sons, nada (a tabela fraca
/// da engine).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AtorSonsTests
{
    [Fact]
    public void TheClipSoundsBecomeTheTableAndTheWrongOnesStayOut()
    {
        var problemas = new List<string>();
        var cao = new AtorDef
        {
            Nome = "cao", Fonte = "preset:Cão monstro",
            Sons = [new AtorSomDef("atacar", 9, "sons/golpe", -100), new AtorSomDef("voar", 2, "sons/asa"), new AtorSomDef("andar", 3, "sons/passo", 300)],
        };
        string c = Ps2Atores.Codigo([new AtorDef { Nome = "aranha", Fonte = "preset:Aranha gigante" }, cao], problemas);
        Assert.Contains("const AtorSom g_AtoresSons[1] = {\n    { 1, 3, 9.0f, \"sons/golpe\", -100 },\n};", c, StringComparison.Ordinal);
        Assert.Contains("const int g_AtoresSonsCount = 1;", c, StringComparison.Ordinal);
        Assert.Contains(problemas, p => p.Contains("\"voar\" não existe", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("o tom vai de -200 a 200", StringComparison.Ordinal));
        Assert.DoesNotContain("g_AtoresSons", Ps2Atores.Codigo([new AtorDef { Nome = "aranha", Fonte = "preset:Aranha gigante" }], []), StringComparison.Ordinal);
        string h = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "ator.h"));
        Assert.Contains($"#define ATOR_SONS_MAX {Ps2Atores.MaxSons}", h, StringComparison.Ordinal);
    }
}
