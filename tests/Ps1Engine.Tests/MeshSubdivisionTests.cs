using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Subdivisão para o limite da GPU do PS1 (vértices a no máximo 1023 x 511 pixels de distância).</summary>
public class MeshSubdivisionTests
{
    private static float Area(SceneMesh m) => m.Triangles.Sum(t =>
        Vector3.Cross(m.Positions[t.I1] - m.Positions[t.I0], m.Positions[t.I2] - m.Positions[t.I0]).Length() / 2);

    private static SceneMesh Floor()
    {
        SceneMesh p = Primitives.Create("Plano");
        for (int i = 0; i < p.Positions.Count; i++) p.Positions[i] *= new Vector3(4, 1, 7); // 8 x 14 m
        for (int i = 0; i < p.Triangles.Count; i++) p.Triangles[i] = p.Triangles[i] with { R = 120, G = 90, B = 60 };
        return p;
    }

    [Fact]
    public void AllEdgesEndUpShortAndAreaIsKept()
    {
        SceneMesh floor = Floor();
        SceneMesh s = MeshSubdivision.Subdivide(floor, 1f);
        Assert.Equal(Area(floor), Area(s), 2);
        foreach (MeshTriangle t in s.Triangles)
        {
            Assert.True(Vector3.Distance(s.Positions[t.I0], s.Positions[t.I1]) <= 1.0001f);
            Assert.True(Vector3.Distance(s.Positions[t.I1], s.Positions[t.I2]) <= 1.0001f);
            Assert.True(Vector3.Distance(s.Positions[t.I2], s.Positions[t.I0]) <= 1.0001f);
            Assert.Equal((120, 90, 60), (t.R, t.G, t.B));
        }
        Assert.True(s.Triangles.Count > 100);
    }

    [Fact]
    public void OrientationIsKept()
    {
        SceneMesh s = MeshSubdivision.Subdivide(Floor(), 1f);
        foreach (MeshTriangle t in s.Triangles)
        {
            Vector3 n = Vector3.Cross(s.Positions[t.I1] - s.Positions[t.I0], s.Positions[t.I2] - s.Positions[t.I0]);
            Assert.True(n.Y < 0, "o piso continua virado para cima (-Y)");
        }
    }

    [Theory]
    [InlineData("Cubo")]
    [InlineData("Cilindro")]
    public void ClosedMeshStaysClosedWithoutTJunctions(string prim)
    {
        SceneMesh m = Primitives.Create(prim);
        for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] *= new Vector3(4, 1.5f, 0.1f); // parede
        SceneMesh s = MeshSubdivision.Subdivide(m, 0.5f);
        // conforme e fechada: toda aresta aparece exatamente uma vez em cada sentido
        var edges = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in s.Triangles)
        {
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) }) edges[e] = edges.GetValueOrDefault(e) + 1;
        }
        Assert.All(edges, kv =>
        {
            Assert.Equal(1, kv.Value);
            Assert.True(edges.ContainsKey((kv.Key.Item2, kv.Key.Item1)), "aresta sem par: fresta em T");
        });
    }

    [Fact]
    public void SmallMeshIsUnchanged()
    {
        SceneMesh m = Primitives.Create("Cubo");
        for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] *= 0.2f;
        Assert.Equal(m.Triangles.Count, MeshSubdivision.Subdivide(m, 1f).Triangles.Count);
    }
}
