using Xunit;
using Ps1Engine.Core.Ps2;

namespace Ps2Engine.Tests;

/// <summary>Os efeitos do sintetizador do Studio no jogo de PS2 (item 42b): assets/sons, depois das falas da IA.</summary>
public sealed class Ps2EfeitosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2efeitos_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void SynthesizedEffectGoesToTheGameAsApcm()
    {
        Directory.CreateDirectory(_dir);
        string arq = Ps2Projeto.AdicionarSomSintetizado(_dir, "pulo");
        Ps2Projeto.AdicionarSomSintetizado(_dir, "moeda");
        Assert.Equal(Path.Combine(_dir, "assets", "sons", "pulo.vag"), arq);
        Assert.Equal(["moeda", "pulo"], Ps2Projeto.ListarSons(_dir));
        var problemas = new List<string>();
        var sons = Ps2Projeto.ColetarSons(_dir, problemas);
        Assert.Empty(problemas);
        Assert.Equal(["sons/moeda", "sons/pulo"], sons.Select(s => s.Nome));
        Ps2Projeto.Ps2SomColetado pulo = sons[1];
        Assert.Equal(Ps2Projeto.TaxaEfeitos, pulo.Taxa);
        // 0,28 s a 22050 Hz, em blocos de 28 amostras
        Assert.InRange(pulo.Amostras, (int)(0.28 * 22050), (int)(0.28 * 22050) + 28 * 2);
        Assert.Equal("APCM"u8.ToArray(), pulo.Apcm.AsSpan(0, 4).ToArray());
    }

    [Fact]
    public void BrokenVagIsLeftOutWithAReason()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "assets", "sons"));
        File.WriteAllBytes(Path.Combine(_dir, "assets", "sons", "ruim.vag"), [1, 2, 3]);
        var problemas = new List<string>();
        Assert.Empty(Ps2Projeto.ColetarSons(_dir, problemas));
        Assert.Contains(problemas, p => p.Contains("sons/ruim", StringComparison.Ordinal) && p.Contains("não é um VAG válido", StringComparison.Ordinal));
    }
}
