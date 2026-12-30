using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O linter de silício do F5 (bloco 4 das ferramentas, 23/10): o ponto flutuante com a linha e a coluna (sem contar
/// comentários e textos, menos o %f de um printf) e o buffer de bytes entregue ao DMA sem o alinhamento de 4 bytes.
/// </summary>
public class SilicioLinterTests
{
    [Fact]
    public void FloatsAreFoundWithLineAndColumn()
    {
        const string c = "int a;\n/* float no comentário */\nstatic float g;\n  double d = atof(\"1\"); // float aqui não\nprintf(\"%d %5.2f\n\", 1, x);\n#pragma GCC -msoft-float\nchar *s = \"float\";\n";
        List<LintAchado> r = SilicioLinter.Flutuantes(c);
        Assert.Equal([(3, 8, "float"), (4, 3, "double"), (4, 14, "atof"), (5, 12, "%5.2f")], r.Select(a => (a.Linha, a.Coluna, a.Achado)));
        Assert.Empty(SilicioLinter.Flutuantes("int x = 1; /* double */ // float\n"));
        // o "%%" é o sinal de porcentagem escrito: "30%% em" não é um "% e" (achado no DUCKTEST em 23/10)
        Assert.Empty(SilicioLinter.Flutuantes("printf(\"foi a 30%% em %u quadros\\n\", q);\n"));
        Assert.Single(SilicioLinter.Flutuantes("printf(\"30%% e %f\\n\", q);\n"));
    }

    [Fact]
    public void ByteBuffersGivenToDmaMustBeAligned()
    {
        const string c = """
            static uint16_t row[200];
            static uint16_t ok[200] PS1_ALIGNED4;
            static uint8_t naoDma[64];
            void f(void) {
                StoreImage(&r, (uint32_t *)row);
                LoadImage(&r, (uint32_t *)ok);
            }
            void g(void) {
                static uint16_t row[16];
                StoreImage(&r, (uint32_t *)row);
                volatile uint8_t buf[8192];
                Assets_ReadCdFile("\A.TIM;1", (uint8_t *)buf, sizeof(buf));
            }
            """;
        List<LintAchado> r = SilicioLinter.Alinhamentos(c);
        // os dois "row" (a chamada usa a declaração mais perto antes dela) e o buf do CD; o ok está alinhado e o naoDma não vai ao DMA
        Assert.Equal([(1, 17, "row"), (9, 21, "row"), (11, 22, "buf")], r.Select(a => (a.Linha, a.Coluna, a.Achado)));
        Assert.All(r, a => Assert.Contains("PS1_ALIGNED4", a.Mensagem, StringComparison.Ordinal));
    }

    [Fact]
    public void TheEngineCodeIsClean()
    {
        // o C da engine (o jogo de referência) passa no linter: é o que o F5 exige de todo projeto
        string root = WorldRoomsCodegenTests.RepoRoot();
        var achados = new List<string>();
        // P07: a engine única (engines/ps1) e os dados do jogo de referência
        foreach (string d in new[] { Path.Combine("engines", "ps1", "src"), Path.Combine("engines", "ps1", "include"), Path.Combine("projects", "MeuJogoPS1", "src"),
                                     Path.Combine("projects", "MeuJogoPS1", "include") })
        {
            foreach (string f in Directory.EnumerateFiles(Path.Combine(root, d)).Where(f => f.EndsWith(".c", StringComparison.Ordinal) || f.EndsWith(".h", StringComparison.Ordinal)))
            {
                string code = File.ReadAllText(f);
                achados.AddRange(SilicioLinter.Flutuantes(code).Concat(SilicioLinter.Alinhamentos(code)).Select(a => $"{Path.GetFileName(f)}:{a.Linha}:{a.Coluna} {a.Mensagem}"));
            }
        }
        Assert.True(achados.Count == 0, string.Join("\n", achados));
    }
}
