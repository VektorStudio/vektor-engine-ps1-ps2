using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A IA dos inimigos no Studio do PS2 (07/11, a parte da IA do porte do PS1): os campos do spawn viram o Lua do
/// ps2.spawn, o validador recusa o que a engine não aceita, e o simulador dá a mesma conta do entidade.c (refeita à mão).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2IaSpawnTests
{
    [Fact]
    public void SpawnCarriesTheAiToTheGeneratedLua()
    {
        var p = new PontoSpawn { Nome = "c", Sala = "porao", Tipo = "mob", X = 1, Z = 2, Visao = 12, Alcance = 2, Velocidade = 0.08f, Hp = 90, Ataque = 45, Patrulha = [0, 0, 4, 0] };
        string lua = Ps2Spawns.Lua([p], []);
        Assert.Contains("visao = 12, alcance = 2, velocidade = 0.08, hp = 90, ataque = 45, patrulha = { 0, 0, 4, 0 }", lua, StringComparison.Ordinal);
        // sem os campos: nada no Lua (a de fábrica)
        string padrao = Ps2Spawns.Lua([new PontoSpawn { Sala = "porao" }], []);
        Assert.DoesNotContain("visao", padrao, StringComparison.Ordinal);
        // o validador
        p.Patrulha = [1, 2, 3];
        p.Velocidade = 2;
        List<string> erros = Ps2Spawns.Validar([p]).Erros;
        Assert.Contains(erros, e => e.Contains("patrulha", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("velocidade", StringComparison.Ordinal));
    }

    [Fact]
    public void SimulatorMatchesTheEngineMath()
    {
        // o mob de fábrica (visão 8, alcance 1,5, 0,05 m/quadro, ataque a cada 60) com o jogador a 4 m em +x
        var sim = new Ps2IaSimulador(new PontoSpawn { Tipo = "mob" });
        int primeiroAtaque = -1;
        for (int q = 0; q < 200; q++)
        {
            sim.Passo(4, 0);
            if (primeiroAtaque < 0 && sim.Eventos.Count > 0) primeiroAtaque = sim.Eventos[0].Quadro;
        }
        // persegue de 4 m até ficar abaixo de 1,5 m: 51 passos de 0,05 m (4 - 51 * 0,05 = 1,45); no 52º, ataca
        Assert.Equal(52, primeiroAtaque);
        // e de novo a cada 61 quadros (60 de espera + o do ataque)
        Assert.Equal(52 + 61, sim.Eventos[1].Quadro);
        Assert.Equal(Ps2IaSimulador.EstadoIa.Atacar, sim.Estado);
        // longe da visão: patrulha entre os pontos
        var pat = new Ps2IaSimulador(new PontoSpawn { Tipo = "mob", Patrulha = [2, 0, -2, 0] });
        for (int q = 0; q < 300; q++) pat.Passo(50, 50);
        Assert.Equal(Ps2IaSimulador.EstadoIa.Patrulha, pat.Estado);
        Assert.InRange(pat.X, -2.1f, 2.1f);
        // o dano: 15 quadros e volta a perseguir; a vida zerada, morto
        var d = new Ps2IaSimulador(new PontoSpawn { Tipo = "mob", Hp = 10 });
        d.Passo(3, 0);
        d.Dano(4);
        for (int q = 0; q < 16; q++) d.Passo(3, 0);
        Assert.Equal(Ps2IaSimulador.EstadoIa.Perseguir, d.Estado);
        d.Dano(20);
        Assert.Equal(Ps2IaSimulador.EstadoIa.Morto, d.Estado);
    }

    [Fact]
    public void SpawnLineRoundTripsTheAi()
    {
        var l = SpawnLinha.De(new PontoSpawn { Sala = "s", Velocidade = 0.1f, Patrulha = [1.5f, -2, 3, 4] });
        Assert.Equal(6, l.VelocidadeMs, 3); // 0,1 m por quadro = 6 m/s
        Assert.Equal("1.5, -2; 3, 4", l.Patrulha);
        PontoSpawn p = l.Ponto();
        Assert.Equal(0.1f, p.Velocidade, 4);
        Assert.Equal(new List<float> { 1.5f, -2, 3, 4 }, p.Patrulha);
    }
}
