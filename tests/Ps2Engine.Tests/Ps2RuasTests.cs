using System.Numerics;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MV3: a malha de ruas (as faixas nas mãos, as ligações no cruzamento, os semáforos e o arquivo de ida e volta).</summary>
public sealed class Ps2RuasTests
{
    /* uma avenida de mão dupla (2 + 2 faixas) de sul a norte e uma rua de mão única (1 faixa) de oeste a leste, com o
       semáforo no cruzamento */
    private static Ps2Malha Cruz() => Ps2Malha.Montar(
        [
            new Ps2Rua("Avenida", [new(0, -50), new(0, 0), new(0, 50)], 2, 2, 3.5f, 13.9f),
            new Ps2Rua("Rua", [new(-50, 0), new(0, 0), new(50, 0)], 1, 0, 3f, 8.3f),
        ],
        [new Ps2Semaforo(new(0.2f, -0.1f), 20f, 3f)]);

    [Fact]
    public void MontarPoeAsFaixasNaMaoDaDireitaELigaOCruzamento()
    {
        var m = Cruz();
        Assert.Empty(m.Problemas);
        Assert.Equal(5, m.Nos.Count);
        Assert.Equal(10, m.Faixas.Count);
        int centro = m.Nos.FindIndex(n => n.Pos == Vector2.Zero);
        Assert.Equal([centro], Enumerable.Range(0, m.Nos.Count).Where(i => m.Nos[i].Cruzamento));
        /* a ida para o norte anda à direita do meio (x > 0): 1,75 e 5,25 m; a volta à esquerda */
        var ida = m.Faixas.Where(f => f.Rua == 0 && f.Fim.Y > f.Inicio.Y).Select(f => f.Inicio.X).Distinct().OrderBy(x => x).ToArray();
        Assert.Equal(2, ida.Length);
        Assert.Equal(1.75f, ida[0]);
        Assert.Equal(5.25f, ida[1]);
        Assert.All(m.Faixas.Where(f => f.Rua == 0 && f.Fim.Y < f.Inicio.Y), f => Assert.True(f.Inicio.X < 0));
        /* a mão única fica no meio da rua */
        Assert.All(m.Faixas.Where(f => f.Rua == 1), f => Assert.Equal(0f, f.Inicio.Y));
        /* a ida que chega ao cruzamento segue reto (2 faixas) ou vira para a mão única (1), sem retorno */
        var chega = m.Faixas.First(f => f.Rua == 0 && f.Para == centro && f.Fim.Y > f.Inicio.Y);
        var segue = m.Ligacoes.GetRange(chega.Primeira, chega.Quantas).Select(i => m.Faixas[i]).ToList();
        Assert.Equal(3, segue.Count);
        Assert.All(segue, f => { Assert.Equal(centro, f.De); Assert.NotEqual(chega.Trecho, f.Trecho); });
        /* na ponta norte, sem saída, faz o retorno para as 2 faixas da volta */
        var ponta = m.Faixas.First(f => f.Rua == 0 && f.Fim.Y > 40f && f.Fim.Y > f.Inicio.Y);
        Assert.Equal(2, ponta.Quantas);
        /* o semáforo achou o cruzamento: a avenida numa fase, a rua na outra */
        Assert.Single(m.Sinais);
        Assert.Equal(0, m.Nos[centro].Semaforo);
        var fases = m.Faixas.Where(f => f.Para == centro).GroupBy(f => f.Rua).ToDictionary(g => g.Key, g => g.Select(f => f.Fase).Distinct().Single());
        Assert.NotEqual(fases[0], fases[1]);
    }

    [Fact]
    public void ArquivoVaiEVoltaIgual()
    {
        var m = Cruz();
        var b = m.Gravar();
        Assert.Equal(0, b.Length % 4);
        var l = Ps2Malha.Ler(b);
        Assert.Equal(m.Nos, l.Nos);
        Assert.Equal(m.Faixas, l.Faixas);
        Assert.Equal(m.Ligacoes, l.Ligacoes);
        Assert.Equal(m.Sinais, l.Sinais);
        Assert.Equal(b, l.Gravar());
        Assert.Throws<InvalidDataException>(() => Ps2Malha.Ler(new byte[16]));
    }

    /// <summary>MV8: o simulador no PC (tests/host_c/sim_transito.c) lê a cidade de teste deste arquivo; ele tem de ser o
    /// que o Core grava hoje. PS2_RUAS_GRAVAR=1 grava de novo.</summary>
    [Fact]
    public void CidadeDeTesteIgualAoArquivoDoSimulador()
    {
        var m = Ps2Malha.CidadeDeTeste();
        Assert.Empty(m.Problemas);
        Assert.Equal(16, m.Nos.Count);
        Assert.Equal(4, m.Sinais.Count);
        Assert.Equal(48, m.Faixas.Count);
        var arquivo = Path.Combine(Raiz.Repo(), "tests", "host_c", "cidade_teste.rua");
        var b = m.Gravar();
        if (Environment.GetEnvironmentVariable("PS2_RUAS_GRAVAR") == "1") File.WriteAllBytes(arquivo, b);
        Assert.True(File.Exists(arquivo), "falta o tests/host_c/cidade_teste.rua: rode com PS2_RUAS_GRAVAR=1");
        Assert.Equal(b, File.ReadAllBytes(arquivo));
    }

    [Fact]
    public void MontarAcusaODesenhoErrado()
    {
        var m = Ps2Malha.Montar(
            [
                new Ps2Rua("A", [new(0, -10), new(0, 10)], 1, 1, 3f, 10f),
                new Ps2Rua("B", [new(-10, 0), new(10, 0)], 1, 1, 3f, 10f),
                new Ps2Rua("C", [new(20, 0)], 1, 1, 3f, 10f),
            ],
            [new Ps2Semaforo(new(0, 10), 20f, 3f)]);
        Assert.Contains(m.Problemas, p => p.Contains("\"A\" e \"B\" se cruzam"));
        Assert.Contains(m.Problemas, p => p.Contains("\"C\" precisa"));
        Assert.Contains(m.Problemas, p => p.StartsWith("o semáforo", StringComparison.Ordinal));
    }
}
