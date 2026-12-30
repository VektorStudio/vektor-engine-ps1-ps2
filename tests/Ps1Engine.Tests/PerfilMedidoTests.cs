using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>E2: o perfil do PS1 medido (o EXE, a VRAM e a Sound RAM do projeto) troca o "não medido" do mapa.</summary>
public sealed class PerfilMedidoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "perfil_" + Guid.NewGuid().ToString("N")[..8]);

    public PerfilMedidoTests() => Directory.CreateDirectory(Path.Combine(_dir, "build"));

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void FillsWhatWasMeasuredAndKeepsTheRest()
    {
        File.WriteAllBytes(Path.Combine(_dir, "build", "MAIN.EXE"), new byte[4096]);
        int n = PerfilMedido.Preencher(_dir, ps2: false);
        string mapa = File.ReadAllText(Path.Combine(_dir, GddInicial.Mapa));
        Assert.Contains("| Tamanho do EXE | 4.0 KB | build/MAIN.EXE |", mapa, StringComparison.Ordinal);
        Assert.Contains("| SPU usada | 0.0 KB |", mapa, StringComparison.Ordinal);
        Assert.Contains("| RAM usada | não medido | — |", mapa, StringComparison.Ordinal); // sem o output.map
        Assert.Equal(3, n);
    }
}
