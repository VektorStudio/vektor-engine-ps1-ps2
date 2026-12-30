using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Producao;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>AG4: a Criação autônoma chama o Claude Code sem janela e grava as tarefas; a tela mostra o progresso.</summary>
[Collection("Studio")]
public sealed class CriacaoAutonomaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "criacao_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    /// <summary>O Claude de mentira: guarda os argumentos e responde em sequência no formato do --output-format json.</summary>
    private sealed class Falso(params string[] respostas) : IExecutorClaude
    {
        private int _i;
        public List<IReadOnlyList<string>> Chamadas { get; } = [];

        public (int Codigo, string Saida) Rodar(string exe, IReadOnlyList<string> args, string pasta, TimeSpan limite)
        {
            Chamadas.Add(args);
            string r = respostas[Math.Min(_i++, respostas.Length - 1)];
            return (0, System.Text.Json.JsonSerializer.Serialize(new { result = r, is_error = false }));
        }
    }

    private const string Plano = """
        Aqui está o plano.
        ```json
        {"etapa": "producao", "tarefas": [{"id": "projeto", "titulo": "criar o projeto", "depende": []},
          {"id": "sala", "titulo": "a sala", "depende": ["projeto"]}, {"id": "iso", "titulo": "a ISO", "depende": ["sala"]}]}
        ```
        """;

    private static PedidoCriacao Pedido(string autonomia) => new("um farol numa ilha: acender a luz", "PS1", PedidoCriacao.Escopos[0], autonomia, 10);

    [Fact]
    public void PlanningRunsInPlanModeAndWritesTheTasks()
    {
        var f = new Falso(Plano);
        var c = new CriacaoAutonoma(_dir, f, "claude.exe");
        EstadoDoProjeto e = c.Planejar(Pedido("planejamento"), _dir);
        Assert.Equal(3, e.Tarefas.Count);
        Assert.Contains("plan", f.Chamadas[0]);
        Assert.Contains("um farol numa ilha", f.Chamadas[0][1], StringComparison.Ordinal);
        Assert.Equal(3, EstadoDoProjeto.Carregar(_dir, out _).Tarefas.Count);
    }

    [Fact]
    public void AssistedDoesOneTaskAndAutonomousStopsAtTheFirstFailure()
    {
        new CriacaoAutonoma(_dir, new Falso(Plano), "claude.exe").Planejar(Pedido("planejamento"), _dir);
        Assert.Equal(1, new CriacaoAutonoma(_dir, new Falso("pronto\nESTADO: feita gate ok"), "claude.exe").Seguir(Pedido("assistido"), _dir));
        var f = new Falso("ESTADO: feita sala ok", "ESTADO: falhou o gate iso reprovou");
        Assert.Equal(1, new CriacaoAutonoma(_dir, f, "claude.exe") { ComPontoDeVolta = false }.Seguir(Pedido("autônomo"), _dir));
        Assert.Contains("acceptEdits", f.Chamadas[0]);
        EstadoDoProjeto e = EstadoDoProjeto.Carregar(_dir, out _);
        Assert.Equal(TarefaDoProjeto.Falhou, e.Tarefas.Single(t => t.Id == "iso").Estado);
        Assert.Contains(e.Problemas, p => p.Contains("iso reprovou", StringComparison.Ordinal));
        Assert.Equal(2 / 3.0, e.Progresso, 6);
    }

    [Fact]
    public void NotLoggedInBecomesAClearError()
    {
        var naoLogado = new SemLogin();
        var x = Assert.Throws<InvalidOperationException>(() => new CriacaoAutonoma(_dir, naoLogado, "claude.exe").Chamar("oi", true));
        Assert.Contains("Not logged in", x.Message, StringComparison.Ordinal);
    }

    private sealed class SemLogin : IExecutorClaude
    {
        public (int Codigo, string Saida) Rodar(string exe, IReadOnlyList<string> args, string pasta, TimeSpan limite) =>
            (1, """{"result":"Not logged in · Please run /login","is_error":true}""");
    }

    [AvaloniaFact]
    public async Task TheWindowPlansAndShowsTheProgress()
    {
        Directory.CreateDirectory(_dir);
        var w = new CriacaoAutonomaWindow(_dir, _dir, new CriacaoAutonoma(_dir, new Falso(Plano), "claude.exe"));
        w.Ideia.Text = "curta";
        await w.RodarAsync();
        Assert.StartsWith("✖", w.Status.Text, StringComparison.Ordinal);
        w.Ideia.Text = "um farol numa ilha: acender a luz";
        await w.RodarAsync();
        w.Atualizar();
        Assert.StartsWith("✔ 3 tarefas", w.Status.Text, StringComparison.Ordinal);
        Assert.Equal(3, w.Tarefas.ItemCount);
        Assert.Equal(0, w.Progresso.Value);
        Assert.Contains("3 tarefas", w.Previa.Text, StringComparison.Ordinal);
    }
}
