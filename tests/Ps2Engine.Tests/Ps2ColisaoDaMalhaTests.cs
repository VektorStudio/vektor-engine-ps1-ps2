using System.Numerics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ5 (27/11/2026): as caixas de colisão tiradas da malha do cenário (a casa oca não vira um bloco maciço).</summary>
public sealed class Ps2ColisaoDaMalhaTests
{
    /// <summary>Um retângulo em dois triângulos (os cantos em ordem).</summary>
    private static void Quad(List<Vector3> m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) => m.AddRange([a, b, c, a, c, d]);

    /// <summary>Uma casa de 6 x 3 x 4 m: as 4 paredes, o piso e o telhado.</summary>
    private static List<Vector3> Casa()
    {
        var m = new List<Vector3>();
        float w = 6, h = 3, p = 4;
        Quad(m, new(0, 0, 0), new(w, 0, 0), new(w, h, 0), new(0, h, 0));
        Quad(m, new(0, 0, p), new(w, 0, p), new(w, h, p), new(0, h, p));
        Quad(m, new(0, 0, 0), new(0, 0, p), new(0, h, p), new(0, h, 0));
        Quad(m, new(w, 0, 0), new(w, 0, p), new(w, h, p), new(w, h, 0));
        Quad(m, new(0, 0, 0), new(w, 0, 0), new(w, 0, p), new(0, 0, p));
        Quad(m, new(0, h, 0), new(w, h, 0), new(w, h, p), new(0, h, p));
        return m;
    }

    [Fact]
    public void ARampaDaMalhaVaiParaOColisoesIaComOSentido()
    {
        // MJ5c: o build leva o sentido de cada caixa (0 = comum) quando o modelos_ia.h tem o campo; sem ele, só as caixas
        string dir = Path.Combine(Path.GetTempPath(), "ps2rampa_" + Guid.NewGuid().ToString("N"));
        try
        {
            var malha = new SceneMesh { Name = "rampa" };
            List<Vector3> v = CasaComRampa();
            foreach (Vector3 p in v) malha.Positions.Add(new(p.X, -p.Y, p.Z)); // a cena tem o Y para baixo
            for (int t = 0; t + 2 < v.Count; t += 3) malha.Triangles.Add(new MeshTriangle(t, t + 1, t + 2, 200, 200, 200));
            Ps2Modelagem.CriarAsset(dir, "CasaRampa", malha, new OrigemAsset { Fonte = "teste" });
            var problemas = new List<string>();
            Directory.CreateDirectory(Path.Combine(dir, "src"));
            Ps2Projeto.GerarModelos(dir, problemas);
            string sem = File.ReadAllText(Path.Combine(dir, "src", "colisoes_ia.c"));
            Assert.DoesNotContain("s_rampas", sem, StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(dir, "src", "modelos_ia.h"), "typedef struct { const char *nome; int n; const float *caixas; const unsigned char *rampas; } Ps2ColisaoIa;\n");
            Ps2Projeto.GerarModelos(dir, problemas);
            string com = File.ReadAllText(Path.Combine(dir, "src", "colisoes_ia.c"));
            Assert.Contains(", s_rampas0 },", com, StringComparison.Ordinal);
            string linha = com.Split('\n').Single(l => l.StartsWith("static const unsigned char s_rampas0[]", StringComparison.Ordinal));
            int[] sentidos = [.. linha[(linha.IndexOf('{') + 1)..linha.IndexOf('}')].Split(',').Select(int.Parse)];
            Assert.Equal(1, sentidos.Count(s => s is >= Ps2Colisao.RampaMaisX and <= Ps2Colisao.RampaMenosZ));
            Assert.Equal(sentidos.Length - 1, sentidos.Count(s => s == 0));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    private static bool Dentro(IEnumerable<float[]> caixas, Vector3 q) =>
        caixas.Any(c => q.X >= c[0] && q.X <= c[3] && q.Y >= c[1] && q.Y <= c[4] && q.Z >= c[2] && q.Z <= c[5]);

    [Fact]
    public void ACasaOcaGanhaAsParedesSemOMeioNemOPiso()
    {
        List<float[]>? c = Ps2Colisao.DaMalha(Casa(), out string? motivo);
        Assert.NotNull(c);
        Assert.Null(motivo);
        Assert.InRange(c.Count, 4, Ps2Colisao.MaxCaixasDaMalha);
        Assert.False(Dentro(c, new(3, 1, 2)));    // o meio da casa fica livre
        Assert.False(Dentro(c, new(3, 0.1f, 2))); // o piso não bloqueia o jogador
        Assert.True(Dentro(c, new(3, 1, 0.05f))); // as 4 paredes bloqueiam
        Assert.True(Dentro(c, new(3, 1, 3.95f)));
        Assert.True(Dentro(c, new(0.05f, 1, 2)));
        Assert.True(Dentro(c, new(5.95f, 1, 2)));
        Assert.True(Dentro(c, new(3, 2.95f, 2)));  // e o telhado
    }

    /// <summary>MJ5: a casa com uma rampa (cunha de 4 m que sobe 2 m em +X, de x 1 a 5, z 1 a 2,5: topo, laterais e fundo).</summary>
    private static List<Vector3> CasaComRampa()
    {
        List<Vector3> m = Casa();
        float x0 = 1, x1 = 5, z0 = 1, z1 = 2.5f, h = 2;
        Quad(m, new(x0, 0, z0), new(x1, h, z0), new(x1, h, z1), new(x0, 0, z1));    // o piso inclinado
        Quad(m, new(x1, 0, z0), new(x1, 0, z1), new(x1, h, z1), new(x1, h, z0));    // o fundo
        m.AddRange([new(x0, 0, z0), new(x1, 0, z0), new(x1, h, z0)]);              // as laterais
        m.AddRange([new(x0, 0, z1), new(x1, h, z1), new(x1, 0, z1)]);
        return m;
    }

    private static readonly float[] RampaEsperada = [1f, 0f, 1f, 5f, 2f, 2.5f];

    [Fact]
    public void OPisoInclinadoViraRampaEAParedeContinuaCaixa()
    {
        var rampas = new List<float[]>();
        List<float[]>? c = Ps2Colisao.DaMalha(CasaComRampa(), out string? motivo, rampas);
        Assert.NotNull(c);
        Assert.Null(motivo);
        float[] r = Assert.Single(rampas);
        Assert.Equal(7, r.Length);
        Assert.Equal(Ps2Colisao.RampaMaisX, (int)r[6]);
        Assert.Equal(RampaEsperada, r[..6]);
        Assert.Equal(26.565f, Ps2Colisao.GrausDaRampa(r), 2);
        Assert.InRange(c.Count + rampas.Count, 5, Ps2Colisao.MaxCaixasDaMalha);
        Assert.False(Dentro(c, new(3, 1.2f, 1.75f))); // nenhuma caixa em degraus sobre a rampa
        Assert.False(Dentro(c, new(4.9f, 1.9f, 1.75f)));
        Assert.True(Dentro(c, new(3, 1, 0.05f)));     // as paredes continuam caixas
        Assert.True(Dentro(c, new(5.95f, 1, 2)));
        // sem a lista, a malha sai como antes (o build do PS2 só lê caixas até o MJ5c)
        Assert.True(Dentro(Ps2Colisao.DaMalha(CasaComRampa(), out _)!, new(4.9f, 1.9f, 1.75f)));
    }

    [Fact]
    public void OTelhadoInclinadoNaoViraRampa()
    {
        List<Vector3> m = Casa();
        Quad(m, new(0, 3, 0), new(6, 3, 0), new(6, 4.5f, 2), new(0, 4.5f, 2)); // a água do telhado, a 3 m do chão
        var rampas = new List<float[]>();
        Assert.NotNull(Ps2Colisao.DaMalha(m, out _, rampas));
        Assert.Empty(rampas);
    }

    [Fact]
    public void OObjetoPequenoFicaComACaixaInteira()
    {
        var m = new List<Vector3>();
        Quad(m, new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0));
        Quad(m, new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1));
        Assert.Null(Ps2Colisao.DaMalha(m, out string? motivo));
        Assert.Null(motivo);
    }

    [Fact]
    public void OChaoComRelevoFicaComACaixaInteira()
    {
        var m = new List<Vector3>();
        for (int x = 0; x < 8; x++)
            for (int z = 0; z < 8; z++)
            {
                float h(int a, int b) => ((a + b) % 3) * 0.2f; // ondulado até 40 cm
                Quad(m, new(x, h(x, z), z), new(x + 1, h(x + 1, z), z), new(x + 1, h(x + 1, z + 1), z + 1), new(x, h(x, z + 1), z + 1));
            }
        Assert.Null(Ps2Colisao.DaMalha(m, out string? motivo));
        Assert.Null(motivo);
    }

    [Fact]
    public void OOrcamentoContaAsCaixasDaSala()
    {
        var sala = new SalaCena { Nome = "rua" };
        for (int i = 0; i < 3; i++) sala.Objetos.Add(new ObjetoCena { Modelo = "casa" });
        sala.Objetos.Add(new ObjetoCena { Modelo = "poste", Colide = false });
        List<GastoModelo> modelos = [new("casa", 36, 0, 30), new("poste", 12, 0)];
        LinhaOrcamento l = Ps2Orcamento.Sala(sala, modelos, []).Single(x => x.Item.StartsWith("caixas", StringComparison.Ordinal));
        Assert.Equal(90, l.Usado);
        Assert.True(l.Estourou);
    }
}
