using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>Os atores (item 49f): o atores.json vira as tabelas de cada inimigo com o nome trocado e a tabela g_AtoresIa.</summary>
[Collection("Ps2")]
public sealed class Ps2AtoresTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2atores_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2AtoresTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void ActorsBecomeRenamedTablesWithTheEnemyClips()
    {
        var problemas = new List<string>();
        string c = Ps2Atores.Codigo([new AtorDef { Nome = "cao", Fonte = "preset:Cão monstro" }, new AtorDef { Nome = "aranha", Fonte = "preset:Aranha gigante" },
                                     new AtorDef { Nome = "cao", Fonte = "preset:Corvo" }, new AtorDef { Nome = "nada", Fonte = "preset:Nao existe" }], problemas);
        // para compilar com a engine fora do teste (VP_ATORES = a pasta)
        if (Environment.GetEnvironmentVariable("VP_ATORES") is { Length: > 0 } saida) File.WriteAllText(Path.Combine(saida, "atores_ia.c"), c);
        Assert.Contains("const PersIa g_Ator0Elf", c, StringComparison.Ordinal);
        Assert.Contains("const PersIa g_Ator1Elf", c, StringComparison.Ordinal);
        Assert.DoesNotContain("g_PersIa", c, StringComparison.Ordinal); // nenhum nome do jogador ficou (não colide no link)
        Assert.Contains("const int g_AtoresIaCount = 2;", c, StringComparison.Ordinal);
        // os clipes do inimigo pronto: atacar (3), ser atingido (4), morrer (5), correr (2)
        Assert.Contains("{ \"cao\", &g_Ator0Elf, 3, 4, 5, 2, g_Ator0_OssosNomes },", c, StringComparison.Ordinal);
        Assert.Contains("g_Ator0_OssosNomes[", c, StringComparison.Ordinal); // os nomes dos ossos (o ps2.hitbox_osso)
        Assert.Contains(problemas, p => p.Contains("repetido", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("nada", StringComparison.Ordinal));
        // o modelo vazio da engine e o limite iguais aos do ator.h
        string h = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "ator.h"));
        Assert.Contains($"#define ATORES_MAX {Ps2Atores.Max}", h, StringComparison.Ordinal);
    }

    [Fact]
    public void GenerateWritesTheFileAndAnEmptyTableWithoutActors()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        var problemas = new List<string>();
        Assert.Equal(0, Ps2Atores.Gerar(_dir, problemas));
        Assert.Contains("const int g_AtoresIaCount = 0;", File.ReadAllText(Path.Combine(_dir, "src", "atores_ia.c")), StringComparison.Ordinal);
        Ps2Atores.Salvar(_dir, [new AtorDef { Nome = "corvo", Fonte = "preset:Corvo" }]);
        Assert.Equal(1, Ps2Atores.Gerar(_dir, problemas));
        Assert.Contains("{ \"corvo\", &g_Ator0Elf,", File.ReadAllText(Path.Combine(_dir, "src", "atores_ia.c")), StringComparison.Ordinal);
    }
}
