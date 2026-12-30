using Ps1Engine.Core.Build;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CP8: o código gerado pela IA local sempre passa pela conferência do CP7; o erro volta para o modelo corrigir.</summary>
public sealed class CodigoIaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "codia_" + Guid.NewGuid().ToString("N")[..8]);
    private static readonly string Repo = WorldRoomsCodegenTests.RepoRoot();

    public CodigoIaTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>O modelo de mentira: responde em sequência e guarda os prompts.</summary>
    private sealed class Modelo(params string[] respostas) : IIaExecutor
    {
        private int _i;
        public List<string> Prompts { get; } = [];

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite, CancellationToken cancelar, Action<string>? linha = null)
        {
            Prompts.Add(argumentos[argumentos.ToList().IndexOf("-p") + 1]);
            return Task.FromResult(new IaExecucao(0, respostas[Math.Min(_i++, respostas.Length - 1)], "", false));
        }
    }

    [Fact]
    public async Task TheAiErrorGoesBackAndOnlyTheApprovedCodeIsSaved()
    {
        var m = new Modelo("```\npersonagem \"Lobo\"\nestado caçar\n  voar\n```", "```\npersonagem \"Lobo\"\nestado cacar\n  andar_para_jogador correndo\n```");
        var ia = new CodigoIa(Repo, new Ps2ScriptIa(Repo, m));
        CodigoGerado g = await ia.Gerar(_dir, "ia", false, "lobo", "um lobo que corre atrás do jogador");
        Assert.True(g.Ok, string.Join("\n", g.Log));
        Assert.Equal(2, g.Tentativas);
        Assert.Contains("um lobo que corre", m.Prompts[0], StringComparison.Ordinal);
        Assert.Contains("andar_para_jogador", m.Prompts[0], StringComparison.Ordinal); // a API vai no pedido
        Assert.Contains("não passou na conferência", m.Prompts[1], StringComparison.Ordinal); // o erro voltou
        Assert.False(Directory.Exists(Path.Combine(_dir, "codigo"))); // nada entrou antes do gravar
        CodigoIa.Gravar(_dir, g, "Qwen2.5-Coder-14B");
        Assert.Empty(ConferenciaDeCodigo.SemOrigem(_dir));
        Assert.Contains("andar_para_jogador correndo", File.ReadAllText(Path.Combine(_dir, "codigo", "lobo.ps1ia")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCPromptCarriesTheHooksAndAFailedResultIsNeverSaved()
    {
        var m = new Modelo("```c\nvoid jogo_iniciar(void) { int x; }\n```");
        // o compilador falso reprova tudo (a conferência é a mesma do CP7)
        var ia = new CodigoIa(Repo, new Ps2ScriptIa(Repo, m), (_, _) => (1, "codigo/x.c:1:30: error: unused variable 'x'"));
        CodigoGerado g = await ia.Gerar(_dir, "c", false, "x", "nada");
        Assert.False(g.Ok);
        Assert.Equal(Ps2ScriptIa.Tentativas, g.Tentativas);
        Assert.Contains("jogo_levar_golpe", m.Prompts[0], StringComparison.Ordinal);
        Assert.Contains("nada de float", m.Prompts[0], StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => CodigoIa.Gravar(_dir, g, "x"));
    }
}
