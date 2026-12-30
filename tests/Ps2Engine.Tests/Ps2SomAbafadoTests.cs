using Xunit;
using Ps1Engine.Core.Ps2;

namespace Ps2Engine.Tests;

/// <summary>
/// O som 3D abafado atrás da parede no PS2 (DT-181): o SPU2 não filtra por voz, então o build leva também a cópia do som
/// com o passa-baixa ("sons/&lt;nome&gt;~") para os sons do "sonsAbafados" do ps2projeto.json. O teste no console é o
/// ABAFADOSOM do gate ps2.
/// </summary>
public sealed class Ps2SomAbafadoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2abafado_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void OSomMarcadoGanhaACopiaAbafadaLogoDepoisDele()
    {
        Directory.CreateDirectory(_dir);
        Ps2Projeto.AdicionarSomSintetizado(_dir, "pulo");
        Ps2Projeto.AdicionarSomSintetizado(_dir, "moeda");
        Ps2Projeto.Salvar(_dir, new Ps2ProjetoInfo { Nome = "Teste", SonsAbafados = ["pulo", "nao_existe"] });
        Assert.Contains("\"sonsAbafados\"", File.ReadAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName)), StringComparison.Ordinal);
        var problemas = new List<string>();
        var sons = Ps2Projeto.ColetarSons(_dir, problemas);
        Assert.Equal(["sons/moeda", "sons/pulo", "sons/pulo" + Ps2Projeto.SomAbafadoSufixo], sons.Select(s => s.Nome));
        Assert.Single(problemas);
        Assert.Contains("nao_existe", problemas[0], StringComparison.Ordinal);
        Ps2Projeto.Ps2SomColetado pulo = sons[1], abafado = sons[2];
        Assert.Equal(pulo.Taxa, abafado.Taxa);
        Assert.Equal(pulo.Amostras, abafado.Amostras);
        Assert.Equal("APCM"u8.ToArray(), abafado.Apcm.AsSpan(0, 4).ToArray());
        Assert.False(pulo.Apcm.AsSpan().SequenceEqual(abafado.Apcm), "a cópia é outro som (sem os agudos)");
        // o C gerado leva o nome com o sufixo que o som.c procura
        Assert.Equal(3, Ps2Projeto.GerarSons(_dir, []));
        Assert.Contains("\"sons/pulo~\"", File.ReadAllText(Path.Combine(_dir, "src", "sons_ia.c")), StringComparison.Ordinal);
        string somc = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "som.c"));
        Assert.Contains("b[la] == '" + Ps2Projeto.SomAbafadoSufixo + "'", somc, StringComparison.Ordinal);
    }

    [Fact]
    public void SemOCampoNadaMuda()
    {
        Directory.CreateDirectory(_dir);
        Ps2Projeto.AdicionarSomSintetizado(_dir, "pulo");
        Ps2Projeto.Salvar(_dir, new Ps2ProjetoInfo { Nome = "Teste" });
        Assert.DoesNotContain("sonsAbafados", File.ReadAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName)), StringComparison.Ordinal);
        var problemas = new List<string>();
        Assert.Equal(["sons/pulo"], Ps2Projeto.ColetarSons(_dir, problemas).Select(s => s.Nome));
        Assert.Empty(problemas);
    }
}
