using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O modo demonstração do PS2 (M12 do porte do PS1): o "demonstracao" do ps2projeto.json (o padrão de 20 s, o 0 que
/// desliga), o DEMO_SEGUNDOS que o Makefile passa ao C, e a fita da demonstração no formato do fita.c (a mesma do Ps2Fita).
/// </summary>
public sealed class Ps2DemonstracaoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2demo_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void ReadsTheSecondsWithTheDefault()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName), """{ "nome": "X", "menu": true }""");
        Assert.Equal(20, Ps2Projeto.Info(_dir)!.Demonstracao);
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName), """{ "nome": "X", "menu": true, "demonstracao": 0 }""");
        Assert.Equal(0, Ps2Projeto.Info(_dir)!.Demonstracao);
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName), """{ "nome": "X", "menu": true, "demonstracao": 45 }""");
        Assert.Equal(45, Ps2Projeto.Info(_dir)!.Demonstracao);
    }

    [Fact]
    public void TheEngineHasTheDemoSwitchAndTheSameFilesInTheExamples()
    {
        string eng = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d");
        string mk = File.ReadAllText(Path.Combine(eng, "Makefile"));
        Assert.Contains("DEMO_SEGUNDOS ?= 0", mk, StringComparison.Ordinal);
        Assert.Contains("-DPS2_DEMO_SEGUNDOS=$(DEMO_SEGUNDOS)", mk, StringComparison.Ordinal);
        Assert.Contains("build/demo.o", mk, StringComparison.Ordinal);
        // o main.c volta ao título pelo reinício com o argumento que pula a abertura e a intro
        string main = File.ReadAllText(Path.Combine(eng, "src", "main.c"));
        Assert.Contains("LoadExecPS2(origem, 1, args);", main, StringComparison.Ordinal);
        Assert.Contains("strcmp(argv[1], \"titulo\") == 0", main, StringComparison.Ordinal);
        foreach (string p in new[] { "MeuJogoPS2" }) // (o Farol fora dos testes, 27/11)
            foreach (string f in new[] { "demo.c", "demo.h" })
                Assert.Equal(File.ReadAllText(Path.Combine(eng, "src", f)), File.ReadAllText(Path.Combine(Raiz.Repo(), "projects_ps2", p, "src", f)));
    }
}
