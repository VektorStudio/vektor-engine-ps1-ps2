using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>E1: o projeto novo de PS2 já nasce com a filosofia, o mapa (o perfil do console) e o PERCURSO de um ponto.</summary>
[Collection("Ps2")]
public sealed class Ps2GddInicialTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2gdd_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2GddInicialTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void NewPs2ProjectHasTheGddAndAPercursoTheGateReads()
    {
        string p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoGdd");
        Assert.Contains("## A lore", File.ReadAllText(Path.Combine(p, GddInicial.Filosofia)), StringComparison.Ordinal);
        string mapa = File.ReadAllText(Path.Combine(p, GddInicial.Mapa));
        Assert.Contains("| RAM principal (EE) | 32 MB | não medido |", mapa, StringComparison.Ordinal);
        Assert.Contains("| Tamanho do ELF | não medido | — |", mapa, StringComparison.Ordinal);
        // o gate (a prontidão do Studio e o teste/percurso.lua) acha a tabela PERCURSO no scripts/jogo.lua
        Ps2EstadoProjeto e = Ps2Prontidao.Calcular(p);
        Assert.DoesNotContain(e.Pendencias, x => x.Aba == "AbaLogica");
        Assert.Contains("PERCURSO = {", File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua")), StringComparison.Ordinal);
    }
}
