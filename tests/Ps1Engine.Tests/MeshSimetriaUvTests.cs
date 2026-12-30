using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Modelagem dentro da engine (22/10): Simetrizar (meia peça espelhada, sem fresta no meio, a frente para fora) e a UV
/// automática (cada lado da peça vira uma ilha, todas dentro da textura, sem sobrepor e na mesma escala).
/// </summary>
public class MeshSimetriaUvTests
{
    private static SceneMesh CuboDeslocado()
    {
        // o cubo de 2 m (de −1 a 1) levado para X de 0 a 2: a face −X fica toda no plano
        SceneMesh m = Primitives.Cube(2);
        for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] += Vector3.UnitX;
        return m;
    }

    private static float Volume(SceneMesh m) => m.Triangles.Sum(t =>
        Vector3.Dot(m.Positions[t.I0], Vector3.Cross(m.Positions[t.I1], m.Positions[t.I2]))) / 6f;

    [Fact]
    public void SymmetrizeMirrorsTheHalfIntoAClosedPiece()
    {
        SceneMesh m = CuboDeslocado();
        Assert.NotNull(MeshOps.Symmetrize(m, 0));
        // a caixa de X −2 a 2: 4 x 2 x 2 = 16 m³, sem a parede do meio e com tudo fechado
        Assert.Equal(16f, Volume(m), 3);
        Assert.Equal(-2f, m.Positions.Min(p => p.X), 4);
        Assert.Equal(2f, m.Positions.Max(p => p.X), 4);
        var arestas = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) }) arestas[e] = arestas.GetValueOrDefault(e) + 1;
        }
        Assert.All(arestas, kv =>
        {
            Assert.Equal(1, kv.Value);
            Assert.True(arestas.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"aresta {kv.Key} sem par (fresta no meio)");
        });
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 c = (m.Positions[t.I0] + m.Positions[t.I1] + m.Positions[t.I2]) / 3;
            Assert.True(Vector3.Dot(MeshOps.FaceNormal(m, t), c) > 0, "face virada para dentro");
        }
        Assert.Equal((0, 0), MeshOps.Check(m));
        Assert.Null(MeshOps.Symmetrize(new SceneMesh(), 0));
        Assert.Null(MeshOps.Symmetrize(m, 3));
    }

    [Fact]
    public void SymmetrizeWeldsTheVerticesNearTheMiddle()
    {
        // a meia peça com os vértices do meio a 1 mm do plano (fora do lugar, como sai na mão): ficam no plano e soldados
        SceneMesh m = Primitives.Cube(2);
        for (int i = 0; i < m.Positions.Count; i++)
        {
            if (m.Positions[i].X < 0) m.Positions[i] = m.Positions[i] with { X = 0.001f };
        }
        Assert.NotNull(MeshOps.Symmetrize(m, 0));
        Assert.Equal(8f, Volume(m), 3);
        Assert.Equal(12, m.Positions.Count);                               // 4 no meio (os mesmos nas 2 metades) + 4 + 4
        Assert.Equal(20, m.Triangles.Count);                               // os 10 da metade (sem os 2 do meio) e os 10 do espelho
    }

    [Fact]
    public void AutoUvPutsEachSideInItsOwnIslandInsideTheTexture()
    {
        SceneMesh m = Primitives.Cube(2);
        var s = new MeshEditState();
        Assert.NotNull(MeshOps.AutoUv(m, s));
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        // dentro de 0..1
        var uvs = m.Triangles.SelectMany(t => new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }).ToList();
        Assert.All(uvs, u => Assert.True(u.X >= 0 && u.X <= 1 && u.Y >= 0 && u.Y <= 1, $"{u}"));
        // as 6 ilhas (uma por lado) sem sobrepor
        var porLado = m.Triangles.GroupBy(t => Vector3.Normalize(MeshOps.FaceNormal(m, t)) is var n ? (MathF.Round(n.X), MathF.Round(n.Y), MathF.Round(n.Z)) : default).ToList();
        Assert.Equal(6, porLado.Count);
        var caixas = porLado.Select(g =>
        {
            var p = g.SelectMany(t => new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }).ToList();
            return (Lo: p.Aggregate(Vector2.Min), Hi: p.Aggregate(Vector2.Max));
        }).ToList();
        for (int i = 0; i < caixas.Count; i++)
        {
            for (int j = i + 1; j < caixas.Count; j++)
            {
                bool sobrepoe = caixas[i].Lo.X < caixas[j].Hi.X - 1e-5f && caixas[j].Lo.X < caixas[i].Hi.X - 1e-5f &&
                    caixas[i].Lo.Y < caixas[j].Hi.Y - 1e-5f && caixas[j].Lo.Y < caixas[i].Hi.Y - 1e-5f;
                Assert.False(sobrepoe, $"ilhas {i} e {j} sobrepostas");
            }
        }
        // a mesma escala: os 6 lados (iguais no cubo) ficam do mesmo tamanho, e quadrados
        var tam = caixas.Select(c => c.Hi - c.Lo).ToList();
        Assert.All(tam, t => Assert.Equal(tam[0].X, t.X, 4));
        Assert.All(tam, t => Assert.Equal(t.X, t.Y, 4));
        Assert.True(tam[0].X > 0.2f, $"as ilhas usam a textura ({tam[0].X})");
    }

    [Fact]
    public void AutoUvOnlyTouchesTheChosenFaces()
    {
        SceneMesh m = Primitives.Cube(2);
        var s = new MeshEditState();
        s.SetMode(MeshSelectMode.Face, m);
        s.Faces.Add(0);
        s.Faces.Add(1);
        var antes = m.Triangles.Skip(2).Select(t => t.Uv).ToList();
        Assert.NotNull(MeshOps.AutoUv(m, s));
        Assert.NotNull(m.Triangles[0].Uv);
        Assert.Equal(antes, m.Triangles.Skip(2).Select(t => t.Uv).ToList());
    }

    [Fact]
    public void SymmetrizeCutsTheFacesThatCrossTheMiddle()
    {
        // DT-411: o cubo de −1 a 1 com o lado −X amassado em −0,3: as faces de cima, de baixo, da frente e de trás
        // atravessam o meio; cortadas no plano, o lado +X espelhado dá o cubo inteiro de novo, fechado, sem fresta
        SceneMesh m = Primitives.Cube(2);
        for (int i = 0; i < m.Positions.Count; i++)
        {
            if (m.Positions[i].X < 0) m.Positions[i] = m.Positions[i] with { X = -0.3f };
        }
        Assert.NotNull(MeshOps.Symmetrize(m, 0));
        Assert.DoesNotContain(m.Positions, p => MathF.Abs(p.X + 0.3f) < 1e-4f);
        Assert.Equal(8f, Volume(m), 3);
        var arestas = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) }) arestas[e] = arestas.GetValueOrDefault(e) + 1;
        }
        Assert.All(arestas, kv => Assert.True(arestas.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"aresta {kv.Key} sem par (fresta)"));
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 c = (m.Positions[t.I0] + m.Positions[t.I1] + m.Positions[t.I2]) / 3;
            Assert.True(Vector3.Dot(MeshOps.FaceNormal(m, t), c) > 0, "face virada para dentro");
        }
        Assert.Equal((0, 0), MeshOps.Check(m));
    }

    [Fact]
    public void TheCutKeepsTheUvInTheSameProportion()
    {
        // um triângulo de x = −1 a 3: o corte em x = 0 fica a 1/4 da aresta, e a UV também
        var m = new SceneMesh();
        m.Positions.AddRange([new Vector3(-1, 0, 0), new Vector3(3, 0, 0), new Vector3(3, -1, 0)]);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 200, 100, 50) { Uv = new TriangleUv(new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1)) });
        Assert.NotNull(MeshOps.Symmetrize(m, 0));
        Assert.All(m.Positions, p => Assert.True(p.X >= -3.0001f && p.X <= 3.0001f));
        Assert.All(m.Triangles, t => Assert.Equal((200, 100, 50), (t.R, t.G, t.B)));
        // o lado +X (antes do espelho) começa no corte: o canto em x = 0, y = 0 tem a UV (0,25; 0)
        bool achou = false;
        foreach (MeshTriangle t in m.Triangles)
        {
            int[] ii = [t.I0, t.I1, t.I2];
            Vector2[] uv = [t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C];
            for (int k = 0; k < 3; k++)
            {
                if (Vector3.Distance(m.Positions[ii[k]], new Vector3(0, 0, 0)) < 1e-4f && MathF.Abs(uv[k].X - 0.25f) < 1e-4f) achou = true;
            }
        }
        Assert.True(achou, "o ponto do corte com a UV na proporção da aresta");
    }
}
