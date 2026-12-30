using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CP5: a pasta codigo/ do jogo, a API numerada dos ganchos e o aviso quando um ponto não casa ou mudou.</summary>
public sealed class GanchosDoJogoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ganchos_" + Guid.NewGuid().ToString("N")[..8]);

    public GanchosDoJogoTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void TheStarterCodeMatchesTheApiAndAnUpdateNeverTouchesTheGameCode()
    {
        Assert.Contains("jogo.c", GanchosDoJogo.Preparar(_dir));
        Assert.Empty(GanchosDoJogo.Conferir(_dir)); // o jogo.c de partida casa com a API, gancho por gancho
        string jogo = Path.Combine(_dir, "codigo", "jogo.c");
        File.WriteAllText(jogo, "#include \"ganchos.h\"\nint g_moedas;\nvoid jogo_pegar_item(int item, int quantidade)\n{\n    g_moedas += quantidade;\n}\n");
        // a atualização da engine refaz o cabeçalho e não mexe no código do jogo
        Assert.Equal(["ganchos.h"], GanchosDoJogo.Preparar(_dir));
        Assert.Contains("g_moedas += quantidade", File.ReadAllText(jogo), StringComparison.Ordinal);
        Assert.Contains("#define JOGO_API_VERSAO 1", File.ReadAllText(Path.Combine(_dir, "codigo", "ganchos.h")), StringComparison.Ordinal);
    }

    [Fact]
    public void AWrongSignatureAndAnOlderApiAreWarnedWithTheLine()
    {
        GanchosDoJogo.Preparar(_dir);
        File.WriteAllText(Path.Combine(_dir, "codigo", "jogo.c"), "#include \"ganchos.h\"\n\nvoid jogo_levar_golpe(int dano)\n{\n}\n");
        File.WriteAllText(Path.Combine(_dir, "codigo", GanchosDoJogo.ArquivoVersao), "0\n");
        var a = GanchosDoJogo.Conferir(_dir);
        Assert.Contains(a, x => x.StartsWith("codigo" + Path.DirectorySeparatorChar + "jogo.c:3: jogo_levar_golpe", StringComparison.Ordinal) && x.Contains("int jogo_levar_golpe(int dano)", StringComparison.Ordinal));
        Assert.Contains(a, x => x.Contains("jogo_levar_golpe mudou na API 1", StringComparison.Ordinal));
    }

    /// <summary>A engine do PS1 declara e chama os mesmos ganchos da API (o fraco de cada um no ganchos_jogo.c), e o
    /// jogo.c de partida não zera o dano (o jogo_levar_golpe vazio devolve o dano).</summary>
    [Fact]
    public void ThePs1EngineDeclaresEveryHookAndTheStarterKeepsTheDamage()
    {
        string src = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "src");
        string h = File.ReadAllText(Path.Combine(src, "ganchos_jogo.h"));
        string c = File.ReadAllText(Path.Combine(src, "ganchos_jogo.c"));
        foreach (GanchoDoJogo g in GanchosDoJogo.Api)
        {
            Assert.Contains($"{g.Retorno} {g.Nome}({g.Parametros});", h, StringComparison.Ordinal);
            Assert.Contains($"FRACO {g.Retorno} {g.Nome}(", c, StringComparison.Ordinal);
        }
        Assert.Contains("int jogo_levar_golpe(int dano)\n{\n    return dano;\n}", GanchosDoJogo.TextoJogoC(), StringComparison.Ordinal);
    }
}
