using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A limpeza da malha bruta (o F19 da fila do megaprompt): a solda de 0,5 mm, os triângulos sem área, a volta dos
/// vizinhos e a peça fechada do avesso. O cubo pronto do Studio (faces para fora) não muda.
/// </summary>
public sealed class MalhaLimpaTests
{
    [Fact]
    public void TheReadyCubeDoesNotChange()
    {
        SceneMesh cubo = Primitives.Cube(2f);
        (SceneMesh r, LimpezaMalha rel) = MalhaLimpa.Limpar(cubo);
        Assert.False(rel.Mudou, rel.ToString());
        Assert.Equal(cubo.Triangles, r.Triangles);
        Assert.True(MalhaLimpa.Volume(r, Enumerable.Range(0, r.Triangles.Count)) > 7.9); // 2 x 2 x 2, para fora
    }

    [Fact]
    public void WeldsTheSplitVerticesAndDropsTheFlatTriangles()
    {
        // o cubo como a IA entrega: cada triângulo com os seus 3 vértices (36 vértices soltos), mais um triângulo de área
        // zero (os três numa linha) e um com dois cantos iguais
        SceneMesh cubo = Primitives.Cube(2f), solto = new() { Name = "ia" };
        foreach (MeshTriangle t in cubo.Triangles)
        {
            int b = solto.Positions.Count;
            // 0,2 mm de ruído: dentro da tolerância de 0,5 mm
            solto.Positions.Add(cubo.Positions[t.I0] + new Vector3(0.0002f, 0, 0));
            solto.Positions.Add(cubo.Positions[t.I1]);
            solto.Positions.Add(cubo.Positions[t.I2] - new Vector3(0, 0.0002f, 0));
            solto.Triangles.Add(t with { I0 = b, I1 = b + 1, I2 = b + 2 });
        }
        int l = solto.Positions.Count;
        solto.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(2, 0, 0)]);
        solto.Triangles.Add(new MeshTriangle(l, l + 1, l + 2, 1, 2, 3));
        solto.Triangles.Add(new MeshTriangle(l, l, l + 1, 1, 2, 3));
        (SceneMesh r, LimpezaMalha rel) = MalhaLimpa.Limpar(solto);
        Assert.Equal(12, r.Triangles.Count);
        Assert.Equal(2, rel.Degeneradas);
        Assert.Equal(8 + 3, r.Positions.Count); // os 8 cantos e os 3 da linha (soldados entre si não: 1 m de distância)
        Assert.Equal(0, rel.Viradas);
        Assert.Equal(0, rel.PecasFechadasViradas);
    }

    [Fact]
    public void FixesTheWindingOfFlippedNeighboursAndTheInsideOutPiece()
    {
        // 3 triângulos do cubo virados: os vizinhos mandam e eles voltam
        SceneMesh m = Primitives.Cube(2f);
        foreach (int t in new[] { 1, 5, 9 }) m.Triangles[t] = m.Triangles[t] with { I1 = m.Triangles[t].I2, I2 = m.Triangles[t].I1 };
        (SceneMesh r, LimpezaMalha rel) = MalhaLimpa.Limpar(m);
        Assert.True(MalhaLimpa.Volume(r, Enumerable.Range(0, 12)) > 7.9, rel.ToString());
        Assert.Equal(Primitives.Cube(2f).Triangles.Select(Norm), r.Triangles.Select(Norm));
        // o cubo inteiro do avesso: a peça fechada vira para fora
        SceneMesh avesso = Primitives.Cube(2f);
        for (int t = 0; t < avesso.Triangles.Count; t++) avesso.Triangles[t] = avesso.Triangles[t] with { I1 = avesso.Triangles[t].I2, I2 = avesso.Triangles[t].I1 };
        (SceneMesh r2, LimpezaMalha rel2) = MalhaLimpa.Limpar(avesso);
        Assert.Equal(1, rel2.PecasFechadasViradas);
        Assert.True(MalhaLimpa.Volume(r2, Enumerable.Range(0, 12)) > 7.9);
    }

    [Fact]
    public void KeepsTheUvTheColorAndTheBandsWithTheirTriangles()
    {
        var m = new SceneMesh { Name = "plano", Faixas = [] };
        m.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1), new(0.5f, 0, 0.5f), new(0.5f, 0, 0.5f)]);
        var uv = new TriangleUv(new(0, 0), new(1, 0), new(1, 1));
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 10, 20, 30) { Uv = uv });
        m.Faixas.Add(3);
        m.Triangles.Add(new MeshTriangle(4, 5, 0, 1, 1, 1)); // sem área (4 e 5 soldam)
        m.Faixas.Add(9);
        m.Triangles.Add(new MeshTriangle(1, 2, 3, 40, 50, 60)); // a mesma volta do 1º na aresta 1-2: é virado
        m.Faixas.Add(4);
        (SceneMesh r, LimpezaMalha rel) = MalhaLimpa.Limpar(m);
        Assert.Equal(2, r.Triangles.Count);
        Assert.Equal(new byte[] { 3, 4 }, r.Faixas);
        Assert.Equal(uv, r.Triangles[0].Uv);
        Assert.Equal((byte)40, r.Triangles[1].R);
        Assert.Equal(1, rel.Viradas);
        Assert.Equal(1, rel.Degeneradas);
    }

    private static (int, int, int) Norm(MeshTriangle t)
    {
        // a mesma volta, começando no menor índice
        int[] v = [t.I0, t.I1, t.I2];
        int k = Array.IndexOf(v, v.Min());
        return (v[k], v[(k + 1) % 3], v[(k + 2) % 3]);
    }
}
