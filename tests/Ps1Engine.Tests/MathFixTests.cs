using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.MathFix;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P04: a matemática fixa do math_fix.h do PS1 pela cópia do Studio (Ps1MathFix): a tabela do chute do InvSqrt igual à
/// do header e à fórmula, as tabelas do autoteste MATHFIX do console (main.c) iguais às contas do Studio, e os limites
/// de erro que o autoteste mede no console (InvSqrt, distância, Dot e Cross, a divisão pelos dois caminhos).
/// </summary>
public partial class MathFixTests
{
    private static string Arquivo(params string[] partes) =>
        File.ReadAllText(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", "..", .. partes]));

    [GeneratedRegex(@"g_Fix12InvSqrtChute\[32\] = \{([^}]*)\}")]
    private static partial Regex TabelaChute();

    [GeneratedRegex(@"\{ (\d+)u, (\d+) \}")]
    private static partial Regex ParInvSqrt();

    [GeneratedRegex(@"\{ (-?\d+), (-?\d+), (-?\d+), (-?\d+) \}")]
    private static partial Regex LinhaDist();

    [Fact]
    public void ATabelaDoChuteEAMesmaNosDoisHeadersENaFormula()
    {
        foreach (string h in new[] { Path.Combine("runtime", "include", "math_fix.h"), Path.Combine("engines", "ps1", "include", "math_fix.h") })
        {
            Match m = TabelaChute().Match(Arquivo(h));
            Assert.True(m.Success, h);
            int[] valores = m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(Ps1MathFix.InvSqrtChute.Select(v => (int)v), valores);
        }
        for (int i = 0; i < 32; i++)
        {
            int e = i < 16 ? 14 : 15, k = i & 15;
            double m = (1 << e) * (1 + ((k + 0.5) / 16));
            Assert.Equal((int)Math.Round((1 << 22) / Math.Sqrt(m)), Ps1MathFix.InvSqrtChute[i]);
        }
    }

    [Fact]
    public void AsTabelasDoAutotesteMathfixBatemComAsContasDoStudio()
    {
        string c = Arquivo("engines", "ps1", "src", "main_autotestes.c"); // P08: os autotestes saíram do main.c
        int ini = c.IndexOf("s_mf_invsqrt[13][2]", StringComparison.Ordinal), fim = c.IndexOf("s_mf_dist[7][4]", StringComparison.Ordinal);
        Assert.True(ini > 0 && fim > ini);
        var pares = ParInvSqrt().Matches(c[ini..fim]);
        Assert.Equal(13, pares.Count);
        foreach (Match p in pares)
            Assert.Equal(int.Parse(p.Groups[2].Value, CultureInfo.InvariantCulture), Ps1MathFix.InvSqrtQ12(uint.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture)));
        var dist = LinhaDist().Matches(c[fim..(fim + 400)]);
        Assert.Equal(7, dist.Count);
        foreach (Match d in dist)
        {
            int[] v = Enumerable.Range(1, 4).Select(g => int.Parse(d.Groups[g].Value, CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(v[3], Ps1MathFix.Dist3Octagonal(v[0], v[1], v[2]));
        }
    }

    [Fact]
    public void OInvSqrtFicaDentroDoErroDocumentado()
    {
        double piorRel = 0, piorAbs = 0;
        for (uint x = 65; x <= 1u << 24; x = x < 70000 ? x + 1 : x + (x >> 9))
        {
            double ref_ = 4096 / Math.Sqrt(x / 4096.0), err = Math.Abs(Ps1MathFix.InvSqrtQ12(x) - ref_);
            piorAbs = Math.Max(piorAbs, err);
            if (x <= 1u << 22) piorRel = Math.Max(piorRel, err / ref_);
        }
        Assert.True(piorRel < 0.005, $"relativo {piorRel}");
        Assert.True(piorAbs < 1.05, $"absoluto {piorAbs}");
        Assert.Equal(4096, Ps1MathFix.InvSqrtQ12(4096));
        Assert.Equal(32767, Ps1MathFix.InvSqrtQ12(0));
        Assert.Equal(4, Ps1MathFix.InvSqrtQ12(uint.MaxValue));
    }

    [Fact]
    public void ADistanciaSemRaizErraMenosDe9PorCentoEmQualquerDirecao()
    {
        var rnd = new Random(4);
        double pior = 0;
        for (int i = 0; i < 20000; i++)
        {
            int dx = rnd.Next(-30000, 30001), dy = rnd.Next(-30000, 30001) >> (i & 3), dz = rnd.Next(-30000, 30001) >> ((i >> 2) & 3);
            double r = Math.Sqrt(((double)dx * dx) + ((double)dy * dy) + ((double)dz * dz));
            if (r < 64) continue;
            pior = Math.Max(pior, Math.Abs(Ps1MathFix.Dist3Octagonal(dx, dy, dz) - r) / r);
        }
        Assert.True(pior < 0.09, $"pior {pior}");
        Assert.Equal(1000, Ps1MathFix.Dist3Octagonal(0, 1000, 0)); // a fórmula do pedido dava 500 com o y dominante
    }

    [Fact]
    public void ODotEOCrossFicamA3UnidadesDaSomaDe64BitsEADivisaoBateComA64()
    {
        var rnd = new Random(7);
        for (int i = 0; i < 20000; i++)
        {
            short[] v = Enumerable.Range(0, 6).Select(_ => (short)rnd.Next(short.MinValue, short.MaxValue + 1)).ToArray();
            long[] want =
            [
                ((long)v[0] * v[3] + (long)v[1] * v[4] + (long)v[2] * v[5]) >> 12,
                ((long)v[1] * v[5] - (long)v[2] * v[4]) >> 12,
                ((long)v[2] * v[3] - (long)v[0] * v[5]) >> 12,
                ((long)v[0] * v[4] - (long)v[1] * v[3]) >> 12,
            ];
            var c = Ps1MathFix.CrossQ12(v[0], v[1], v[2], v[3], v[4], v[5]);
            short[] got = [Ps1MathFix.DotQ12(v[0], v[1], v[2], v[3], v[4], v[5]), c.X, c.Y, c.Z];
            for (int k = 0; k < 4; k++)
                Assert.InRange(got[k] - Math.Clamp(want[k], short.MinValue, short.MaxValue), -3, 3);
            int a = rnd.Next(int.MinValue, int.MaxValue) >> (i % 20), b = rnd.Next(-70000, 70001);
            Assert.Equal(b == 0 ? 0 : unchecked((int)(((long)a << 16) / b)), Ps1MathFix.Fix16Div(a, b));
            Assert.Equal(unchecked((int)(((long)a * b) >> 16)), Ps1MathFix.Fix16Mul(a, b));
        }
    }
}
