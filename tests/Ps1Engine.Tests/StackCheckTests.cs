using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Checagem de pilha (StackCheck): o pior caminho pelo grafo de chamadas do GCC (-fcallgraph-info=su), static com o
/// mesmo nome em dois arquivos, recursão declarada ("pilha: F repete no máximo N vezes") e sem declarar, chamadas por
/// ponteiro, o projeto de verdade e a regra de peso. A medição no jogo é o STACKTEST (gate emulator).
/// </summary>
public sealed class StackCheckTests
{
    private static string Ci(string unit, params string[] lines) => $"graph: {{ title: \"{unit}\"\n" + string.Join("\n", lines) + "\n}\n";

    private static string Fn(string name, int bytes) => $"node: {{ title: \"{name}\" label: \"{name}\\nsrc/x.c:1:1\\n{bytes} bytes (static)\" }}";

    private static string Call(string from, string to) => $"edge: {{ sourcename: \"{from}\" targetname: \"{to}\" label: \"src/x.c:2:2\" }}";

    [Fact]
    public void WorstPathPicksTheDeepestChain()
    {
        var units = new[]
        {
            ("a", Ci("a", Fn("main", 100), Fn("leve", 10), Fn("pesada", 400), Call("main", "leve"), Call("main", "pesada"), Call("pesada", "folha"),
                Call("main", "__indirect_call"))),
            ("b", Ci("b", Fn("folha", 50), Fn("src/b.c:privada", 9000))), // static de outro arquivo: não é chamada
        };
        StackReport r = StackCheck.AnalyzeText(units, 600 * 1024);
        Assert.Equal(550, r.WorstBytes);
        Assert.Equal(["main", "pesada", "folha"], r.Path.Select(p => p.Function));
        Assert.Equal(1, r.IndirectCalls);
        Assert.True(r.Ok);
        Assert.False((r with { FreeBytes = 550 + StackReport.Margin - 1 }).Ok); // sem a folga de 16 KB: reprova
    }

    [Fact]
    public void RecursionMustBeDeclaredAndThenCountsNTimes()
    {
        var units = new[]
        {
            ("r", Ci("r", Fn("main", 100), Fn("src/r.c:desenha", 112), Fn("src/r.c:divide", 184),
                Call("main", "src/r.c:desenha"), Call("src/r.c:desenha", "src/r.c:divide"), Call("src/r.c:divide", "src/r.c:desenha"))),
        };
        StackReport sem = StackCheck.AnalyzeText(units, 600 * 1024);
        Assert.Contains("src/r.c:desenha", sem.Recursion);
        Assert.False(sem.Ok);
        StackReport com = StackCheck.AnalyzeText(units, 600 * 1024, "main", new Dictionary<string, int> { ["desenha"] = 3 });
        Assert.Empty(com.Recursion);
        Assert.Equal(100 + 112 + 184 + 3 * (112 + 184), com.WorstBytes);
        Assert.True(com.Ok);
        Assert.Single(com.BoundedRecursion);
    }

    [Fact]
    public void BoundsAreReadFromTheCodeWithADefine()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pilha_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.c"), "#define NIVEIS 4\n/* pilha: desenha repete no máximo NIVEIS vezes */\n/* pilha: outra repete no maximo 2 vezes */\n");
            Dictionary<string, int> b = StackCheck.RecursionBounds(dir);
            Assert.Equal(4, b["desenha"]);
            Assert.Equal(2, b["outra"]);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void RealProjectFitsAndTheBudgetShowsIt()
    {
        string dir = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            bool ready = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot()).CheckPs1().Ready;
            Ps1BuildResult b = Ps1ProjectBuilder.BuildProject(dir, null, new ToolchainManager(WorldRoomsCodegenTests.RepoRoot()));
            if (!ready)
            {
                Assert.False(b.Success); // sem toolchain o build falha, nunca finge
                return;
            }
            Assert.True(b.Success, string.Join("\n", b.Errors));
            StackReport r = StackCheck.Analyze(dir)!;
            Assert.True(r.Functions > 300, $"{r.Functions} funções");
            Assert.Equal("main", r.Path[0].Function);
            Assert.Empty(r.Recursion);
            // P01 (14/11/2026): a divisão de triângulos do room_render não é mais recursiva (pilha de trabalho no scratchpad);
            // a recursão declarada que sobra é a do af_tri (a lanterna)
            Assert.DoesNotContain(r.BoundedRecursion, x => x.StartsWith("draw_tri", StringComparison.Ordinal));
            Assert.Contains(r.BoundedRecursion, x => x.StartsWith("af_tri", StringComparison.Ordinal));
            Assert.True(r.Ok, StackCheck.Describe(r));
            Assert.InRange(r.FreeBytes, 64 * 1024, 2 * 1024 * 1024);
            var input = new BudgetInput { ProjectionH = 256, Stack = r };
            BudgetRule rule = Ps1Budget.Evaluate(input).Single(x => x.Name.StartsWith("Pilha", StringComparison.Ordinal));
            Assert.Equal(BudgetLevel.Ok, rule.Level);
            Assert.Contains("pior caminho", rule.Value, StringComparison.Ordinal);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(dir);
        }
    }
}
