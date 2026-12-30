using Ps1Engine.Core.Common;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CP1: os parâmetros do jogo (o global e a sala), a faixa e o bloco do disco (ida e volta).</summary>
public sealed class ParametrosDoJogoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "param_" + Guid.NewGuid().ToString("N")[..8]);

    public ParametrosDoJogoTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void RoomOverridesGlobalAndTheBlockRoundTrips()
    {
        var p = new ParametrosDoJogo(ps2: false);
        p.Global["fisica.gravidade"] = 4;
        p.Salas["2"] = new() { ["fisica.gravidade"] = 2, ["jogador.pulo"] = 70 };
        p.Gravar(_dir);
        ParametrosDoJogo lido = ParametrosDoJogo.Carregar(_dir, ps2: false);
        Assert.Equal(4, lido.Valor("fisica.gravidade"));
        Assert.Equal(2, lido.Valor("fisica.gravidade", "2"));
        Assert.Equal(358, lido.Valor("fisica.degrau", "2")); // o padrão é a constante STEP_UP do collision.h
        var (ps2, g, salas) = ParametrosDoJogo.Ler(lido.Compilar(["1", "2"]));
        Assert.False(ps2);
        Assert.Equal(4, g[1]);
        Assert.Equal(["1", "2"], salas.Select(s => s.Sala));
        Assert.Equal(4, salas[0].Valores[1]); // a sala 1 herda o global
        Assert.Equal(2, salas[1].Valores[1]);
        Assert.Equal(70, salas[1].Valores[5]);
    }

    [Fact]
    public void OutOfRangeFractionAndGlobalOnlyInARoomAreRefused()
    {
        var p = new ParametrosDoJogo(ps2: false);
        p.Global["fisica.gravidade"] = 99;
        p.Global["fisica.degrau"] = 300.5;
        p.Salas["1"] = new() { ["jogador.raio"] = 300, ["nao.existe"] = 1 };
        var e = p.Validar();
        Assert.Contains(e, x => x.Contains("fora da faixa", StringComparison.Ordinal));
        Assert.Contains(e, x => x.Contains("é inteiro", StringComparison.Ordinal));
        Assert.Contains(e, x => x.Contains("só para o jogo inteiro", StringComparison.Ordinal));
        Assert.Contains(e, x => x.Contains("'nao.existe'", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => p.Compilar([]));
        Assert.Throws<InvalidDataException>(() => p.Gravar(_dir));
    }

    [Fact]
    public void Ps2BlockIsFloat()
    {
        var p = new ParametrosDoJogo(ps2: true);
        p.Salas["porao"] = new() { ["jogador.velocidade"] = 1.5 };
        var (ps2, g, salas) = ParametrosDoJogo.Ler(p.Compilar(["porao"]));
        Assert.True(ps2);
        Assert.Equal(9.8, g[1], 4);
        Assert.Equal(1.5, salas.Single(s => s.Sala == "porao").Valores[7], 4);
    }
}
