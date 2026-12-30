using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DSU8 parte d (16/11/2026): o estado de cada gráfico do orçamento contra o limite. Perto é a 85% do limite; no FPS, onde
/// mais é melhor, passou é abaixo do mínimo e perto é até 10% acima dele.
/// </summary>
public sealed class GraficoOrcamentoTests
{
    [Theory]
    [InlineData(200, 526, false, EstadoOrcamento.Dentro)]
    [InlineData(447, 526, false, EstadoOrcamento.Dentro)] // 85% de 526 = 447,1: logo abaixo ainda é dentro
    [InlineData(448, 526, false, EstadoOrcamento.Perto)]
    [InlineData(526, 526, false, EstadoOrcamento.Perto)]  // no limite ainda cabe
    [InlineData(527, 526, false, EstadoOrcamento.Passou)]
    [InlineData(30, 26, true, EstadoOrcamento.Dentro)]
    [InlineData(28, 26, true, EstadoOrcamento.Perto)]
    [InlineData(26, 26, true, EstadoOrcamento.Perto)]
    [InlineData(25, 26, true, EstadoOrcamento.Passou)]
    public void OEstadoSaiDoLimite(double valor, double limite, bool maiorMelhor, EstadoOrcamento esperado)
    {
        Assert.Equal(esperado, GraficoOrcamento.Avaliar(valor, limite, maiorMelhor));
    }

    [Fact]
    public void SemLimiteEstaDentro()
    {
        Assert.Equal(EstadoOrcamento.Dentro, GraficoOrcamento.Avaliar(1e6, null, false));
    }
}
