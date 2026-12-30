using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 60a: o redutor QEM (recolher arestas pelo menor erro de forma). Comparado com o agrupamento na grade, com o
/// mesmo alvo de triângulos: a esfera fica mais redonda, a placa não encolhe, nada vira do avesso, a cor e a faixa de
/// cada triângulo continuam as do original.
/// </summary>
public class MeshQemTests
{
    /// <summary>Uma esfera de raio 1 fechada (um vértice em cada polo), as normais para fora; faixa 1 em cima, 2 embaixo.</summary>
    private static SceneMesh Esfera(int an, int bn)
    {
        var m = new SceneMesh { Name = "esfera", Faixas = [] };
        m.Positions.Add(new Vector3(0, 1, 0));
        for (int i = 1; i < an; i++)
        {
            double t = Math.PI * i / an;
            for (int j = 0; j < bn; j++)
            {
                double p = 2 * Math.PI * j / bn;
                m.Positions.Add(new Vector3((float)(Math.Sin(t) * Math.Cos(p)), (float)Math.Cos(t), (float)(Math.Sin(t) * Math.Sin(p))));
            }
        }
        int sul = m.Positions.Count;
        m.Positions.Add(new Vector3(0, -1, 0));
        int V(int i, int j) => 1 + (i - 1) * bn + (j % bn);
        void T(int a, int b, int c, bool cima)
        {
            // para fora: a normal no mesmo sentido que o centro do triângulo
            Vector3 pa = m.Positions[a], pb = m.Positions[b], pc = m.Positions[c];
            if (Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), pa + pb + pc) < 0) (b, c) = (c, b);
            m.Triangles.Add(new MeshTriangle(a, b, c, cima ? (byte)200 : (byte)10, cima ? (byte)10 : (byte)200, 10));
            m.Faixas!.Add(cima ? (byte)1 : (byte)2);
        }
        for (int j = 0; j < bn; j++) T(0, V(1, j), V(1, j + 1), true);
        for (int i = 1; i < an - 1; i++)
            for (int j = 0; j < bn; j++)
            {
                bool cima = i < an / 2;
                T(V(i, j), V(i + 1, j), V(i, j + 1), cima);
                T(V(i, j + 1), V(i + 1, j), V(i + 1, j + 1), cima);
            }
        for (int j = 0; j < bn; j++) T(sul, V(an - 1, j + 1), V(an - 1, j), false);
        return m;
    }

    private static SceneMesh Placa(int n)
    {
        var m = new SceneMesh { Name = "placa" };
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++) m.Positions.Add(new Vector3(x, 0, z));
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int a = z * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
                m.Triangles.Add(new MeshTriangle(a, c, b, 100, 100, 100));
                m.Triangles.Add(new MeshTriangle(b, c, d, 100, 100, 100));
            }
        return m;
    }

    /// <summary>A maior distância, em vários pontos dos triângulos, à esfera de raio 1.</summary>
    private static double ErroEsfera(SceneMesh m)
    {
        double worst = 0;
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            foreach (Vector3 p in new[] { a, b, c, (a + b + c) / 3, (a + b) / 2, (b + c) / 2, (a + c) / 2 })
                worst = Math.Max(worst, Math.Abs(p.Length() - 1));
        }
        return worst;
    }

    private static bool NadaDoAvesso(SceneMesh original, SceneMesh m)
    {
        // numa esfera fechada, toda normal aponta para o mesmo lado em relação ao centro que as do original
        static int Lado(SceneMesh x, MeshTriangle t)
        {
            Vector3 a = x.Positions[t.I0], b = x.Positions[t.I1], c = x.Positions[t.I2];
            return Math.Sign(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3));
        }
        int lado = Lado(original, original.Triangles[0]);
        if (lado == 0 || original.Triangles.Any(t => Lado(original, t) != lado)) return false;
        if (m.Triangles.Any(t => Lado(m, t) != lado)) return false;
        return original.Triangles.Count > m.Triangles.Count;
    }

    [Fact]
    public void TheSphereStaysRounderThanWithTheGrid()
    {
        SceneMesh s = Esfera(16, 24);
        foreach (int alvo in new[] { 200, 80 })
        {
            SceneMesh qem = MeshQem.Simplify(s, alvo), grade = MeshLod.SimplifyGrid(s, alvo);
            Assert.InRange(qem.Triangles.Count, 1, alvo);
            Assert.True(NadaDoAvesso(s, qem));
            double eq = ErroEsfera(qem), eg = ErroEsfera(grade);
            Assert.True(eq < eg, $"alvo {alvo}: QEM {eq:0.000} ({qem.Triangles.Count} tri) x grade {eg:0.000} ({grade.Triangles.Count} tri)");
        }
    }

    [Fact]
    public void TheFlatPlateKeepsItsOutlineAndColors()
    {
        SceneMesh p = Placa(10);
        SceneMesh r = MeshQem.Simplify(p, 8);
        Assert.InRange(r.Triangles.Count, 2, 8);
        var (min, max) = r.Bounds();
        Assert.Equal(new Vector3(0, 0, 0), min);
        Assert.Equal(new Vector3(10, 0, 10), max);
        Assert.All(r.Triangles, t => Assert.Equal((100, 100, 100), (t.R, t.G, t.B)));
        // a área continua a da placa (100): nada encolheu nem se dobrou
        double area = r.Triangles.Sum(t => Vector3.Cross(r.Positions[t.I1] - r.Positions[t.I0], r.Positions[t.I2] - r.Positions[t.I0]).Length() / 2);
        Assert.InRange(area, 99.9, 100.1);
    }

    [Fact]
    public void TheBandsAndColorsFollowTheirTriangles()
    {
        SceneMesh s = Esfera(12, 16);
        SceneMesh r = MeshQem.Simplify(s, 60);
        Assert.NotNull(r.Faixas);
        Assert.Equal(r.Triangles.Count, r.Faixas!.Count);
        for (int i = 0; i < r.Triangles.Count; i++)
            Assert.Equal(r.Triangles[i].R == 200 ? 1 : 2, r.Faixas[i]);
        // o LOD usa o QEM
        Assert.Equal(MeshQem.Simplify(s, 60).Triangles.Count, MeshLod.Simplify(s, 60).Triangles.Count);
    }
}
