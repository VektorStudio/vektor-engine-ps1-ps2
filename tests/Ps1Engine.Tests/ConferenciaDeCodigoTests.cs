using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// CP7: a conferência do código do jogo, com um código certo e um errado em cada linguagem (o C pelos compiladores de
/// verdade dos dois consoles quando estão na máquina, o roteiro e a IA pelos do Studio) e o código de fora sem origem.
/// </summary>
public sealed class ConferenciaDeCodigoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "conf_" + Guid.NewGuid().ToString("N")[..8]);
    private static readonly string Repo = WorldRoomsCodegenTests.RepoRoot();

    public ConferenciaDeCodigoTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private string Codigo(string nome) => Path.Combine(_dir, GanchosDoJogo.Pasta, nome);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RightCCompilesWithItsSizeAndWrongCShowsTheLine(bool ps2)
    {
        string? gcc = ps2 ? new Ps2Ferramentas(Repo).GccEe : new ToolchainManager(Repo).CheckPs1().Gcc.Path;
        GanchosDoJogo.Preparar(_dir);
        File.WriteAllText(Codigo(ConferenciaDeCodigo.ArquivoOrigem), "{\"jogo.c\": {\"origem\": \"proprio\"}}");
        RelatorioDeCodigo certo = ConferenciaDeCodigo.Conferir(Repo, _dir, ps2);
        if (gcc == null || !File.Exists(gcc))
        {
            // sem o compilador nesta máquina a conferência diz o porquê (e não aprova)
            Assert.Contains(certo.Erros, e => e.Mensagem.Contains("não foi achado", StringComparison.Ordinal));
            return;
        }
        Assert.True(certo.Ok, string.Join("\n", certo.Erros));
        Assert.Equal(GanchosDoJogo.Api.Count, certo.GanchosUsados.Count); // o jogo.c de partida define todos
        Assert.True(certo.Texto > 0);
        Assert.Empty(certo.Avisos);
        File.WriteAllText(Codigo("jogo.c"), "#include \"ganchos.h\"\n\nvoid jogo_iniciar(void)\n{\n    int x = y + 1;\n}\n");
        RelatorioDeCodigo errado = ConferenciaDeCodigo.Conferir(Repo, _dir, ps2);
        Assert.Contains(errado.Erros, e => e.Arquivo == "codigo/jogo.c" && e.Linha == 5 && e.Mensagem.Contains("'y'", StringComparison.Ordinal));
    }

    [Fact]
    public void ScriptAndAiAreCheckedAndOutsideCodeNeedsItsOrigin()
    {
        Directory.CreateDirectory(Path.Combine(_dir, GanchosDoJogo.Pasta));
        File.WriteAllText(Codigo("certo.ps1ia"), "personagem \"A\"\nestado parado\n  parar\n");
        File.WriteAllText(Codigo("errado.ps1ia"), "personagem \"B\"\nestado parado\n  voar\n");
        File.WriteAllText(Codigo("de_fora.c"), "int x;\n");
        File.WriteAllText(Codigo(ConferenciaDeCodigo.ArquivoOrigem), "{\"certo.ps1ia\": {\"origem\": \"ia\", \"licenca\": \"do jogo\"}, \"errado.ps1ia\": {\"origem\": \"proprio\"}}");
        RelatorioDeCodigo r = ConferenciaDeCodigo.Conferir(Repo, _dir, ps2: false, (_, a) => { File.WriteAllBytes(a[^1], [0]); return (0, ""); });
        Assert.DoesNotContain(r.Erros, e => e.Arquivo.EndsWith("certo.ps1ia", StringComparison.Ordinal));
        Assert.Contains(r.Erros, e => e.Arquivo == "codigo/errado.ps1ia" && e.Linha == 3);
        Assert.Contains(r.Avisos, a => a.StartsWith("codigo/de_fora.c: diga a origem", StringComparison.Ordinal));
    }
}
