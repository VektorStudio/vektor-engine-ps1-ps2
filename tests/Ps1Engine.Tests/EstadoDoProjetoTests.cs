using Ps1Engine.Core.Producao;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>AG2: o PROJECT_STATE.json, o DEVELOPMENT_LOG.md e o ASSET_MANIFEST.json do modo autônomo.</summary>
public sealed class EstadoDoProjetoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "estado_" + Guid.NewGuid().ToString("N"));

    public EstadoDoProjetoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        // os objetos do .git são só de leitura no Windows
        foreach (string f in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_dir, true);
    }

    private static EstadoDoProjeto Tres() => new()
    {
        Tarefas =
        [
            new() { Id = "sala", Titulo = "a sala" },
            new() { Id = "mecanica", Titulo = "a mecânica", Depende = ["sala"] },
            new() { Id = "iso", Titulo = "a ISO", Depende = ["sala", "mecanica"] },
        ],
    };

    [Fact]
    public void ProgressComesOnlyFromTasksAndDependenciesOrderThem()
    {
        EstadoDoProjeto e = Tres();
        Assert.Equal("sala", e.Proxima()!.Id);
        e.Marcar(_dir, "sala", TarefaDoProjeto.Feita, "o gate sala passou");
        Assert.Equal("mecanica", e.Proxima()!.Id);
        Assert.Equal(1 / 3.0, e.Progresso, 6);
        Assert.Contains("sala (a sala): feita — o gate sala passou", File.ReadAllText(Path.Combine(_dir, EstadoDoProjeto.Log)), StringComparison.Ordinal);
    }

    [Fact]
    public void ResumesFromTheLastValidStateWhenTheFileIsCut()
    {
        EstadoDoProjeto e = Tres();
        e.Gravar(_dir);
        e.Tarefas[0].Estado = TarefaDoProjeto.Feita;
        e.Etapa = "producao";
        e.Gravar(_dir);
        // a gravação cortada no meio: o principal estragado, o .bak tem o anterior
        File.WriteAllText(Path.Combine(_dir, EstadoDoProjeto.Arquivo), "{\"versao\":1,\"etapa\":\"pro");
        EstadoDoProjeto r = EstadoDoProjeto.Carregar(_dir, out string deOnde);
        Assert.Equal(EstadoDoProjeto.Arquivo + ".bak", deOnde);
        Assert.Equal("planejamento", r.Etapa);
        Assert.Equal(3, r.Tarefas.Count);
    }

    [Fact]
    public void RefusesCyclesAndUnknownDependencies()
    {
        var e = new EstadoDoProjeto
        {
            Tarefas = [new() { Id = "a", Depende = ["b"] }, new() { Id = "b", Depende = ["a"] }, new() { Id = "c", Depende = ["z"] }],
        };
        var erros = e.Validar();
        Assert.Contains(erros, x => x.Contains("ciclo", StringComparison.Ordinal));
        Assert.Contains(erros, x => x.Contains("'z'", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => e.Gravar(_dir));
    }

    [Fact]
    public void ManifestKeepsTheHashAndFindsChangedFiles()
    {
        string png = Path.Combine(_dir, "assets", "a.png");
        Directory.CreateDirectory(Path.GetDirectoryName(png)!);
        File.WriteAllText(png, "um");
        var m = new ManifestoDeAssets();
        m.Registrar(_dir, png, new AssetDoManifesto { Modelo = "Qwen Image 2.1", Semente = 7, Prompt = "lamp" });
        m.Gravar(_dir);
        ManifestoDeAssets lido = ManifestoDeAssets.Carregar(_dir);
        Assert.Equal("assets/a.png", lido.Assets.Single().Arquivo);
        Assert.Empty(lido.Desencontrados(_dir));
        File.WriteAllText(png, "dois");
        Assert.Equal(["assets/a.png"], lido.Desencontrados(_dir));
    }

    private static string Git(string pasta, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {p.StandardError.ReadToEnd()}");
        return o;
    }

    [Fact]
    public void RollbackPointTagsTheCommitAndNotesTheLastApprovedState()
    {
        string jogo = Path.Combine(_dir, "MeuJogo");
        Directory.CreateDirectory(jogo);
        File.WriteAllText(Path.Combine(jogo, "jogo.lua"), "-- sala\n");
        Git(_dir, "init", "-q");
        Git(_dir, "config", "user.name", "teste");
        Git(_dir, "config", "user.email", "teste@exemplo.invalid");
        Git(_dir, "add", ".");
        Git(_dir, "commit", "-q", "-m", "base");
        EstadoDoProjeto e = Tres();
        e.Gravar(jogo); // o estado do próprio modo autônomo não suja o projeto
        PontoDeVolta v = e.GravarPontoDeVolta(_dir, jogo, "antes de trocar a sala", new DateTime(2026, 11, 28, 9, 30, 0));
        Assert.Equal("volta/MeuJogo/20261128-093000", v.Tag);
        Assert.Equal(Git(_dir, "rev-parse", "HEAD").Trim(), v.Commit);
        Assert.Contains("ponto de volta: antes de trocar a sala", Git(_dir, "tag", "-n1", v.Tag), StringComparison.Ordinal);
        Assert.Equal(v.Tag, EstadoDoProjeto.Carregar(jogo, out _).UltimoAprovado!.Tag);
        // uma mudança no jogo fora do git: recusa
        File.WriteAllText(Path.Combine(jogo, "jogo.lua"), "-- outra\n");
        Assert.Throws<InvalidOperationException>(() => e.GravarPontoDeVolta(_dir, jogo, "de novo"));
    }

    [Fact]
    public void ResearchOnlyOrUncheckedLicenseCannotBeDistributed()
    {
        var m = new ManifestoDeAssets
        {
            Assets =
            [
                new() { Arquivo = "a.png", Licenca = "Qwen Research (só pesquisa e avaliação)" },
                new() { Arquivo = "b.glb", Licenca = "" },
                new() { Arquivo = "c.glb", Licenca = "MIT" },
            ],
        };
        var p = m.ProblemasParaDistribuir();
        Assert.Equal(2, p.Count);
        Assert.Contains(p, x => x.StartsWith("a.png", StringComparison.Ordinal));
        Assert.Contains(p, x => x.StartsWith("b.glb", StringComparison.Ordinal));
    }
}
