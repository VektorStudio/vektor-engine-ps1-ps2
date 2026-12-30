using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>E1: a filosofia e o mapa do jogo de PS1 (com o perfil do console), sem sobrescrever o que existe.</summary>
public sealed class GddInicialTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gdd_" + Guid.NewGuid().ToString("N")[..8]);

    public GddInicialTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void WritesTheEmptySectionsAndTheHardwareProfileOnce()
    {
        File.WriteAllText(Path.Combine(_dir, GddInicial.Filosofia), "a minha filosofia");
        Assert.Equal([GddInicial.Mapa], GddInicial.Escrever(_dir, "Jogo", ps2: false));
        Assert.Equal("a minha filosofia", File.ReadAllText(Path.Combine(_dir, GddInicial.Filosofia)));
        string mapa = File.ReadAllText(Path.Combine(_dir, GddInicial.Mapa));
        foreach (string s in new[] { "## Os atos", "## As salas", "| Memória de vídeo (VRAM) | 1 MB | não medido |", "| Vozes de som (SPU) | 24 | não medido |", "| Tamanho do EXE | não medido |" })
            Assert.Contains(s, mapa, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_dir, "scripts", "jogo.lua")));
        Assert.Empty(GddInicial.Escrever(_dir, "Jogo", ps2: false));
        Assert.Contains("## Os controles", GddInicial.TextoFilosofia("Jogo", false), StringComparison.Ordinal);
    }
}
