using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O editor de UV (item 3 das ferramentas estilo Blender): os pontos (o mesmo vértice no mesmo lugar da UV), as ilhas, as
/// costuras, mover, girar 90° sem resto, escalar, espelhar, encaixar no meio do texel (o byte do PS1 exato) e costurar.
/// </summary>
public sealed class UvEditingTests
{
    /// <summary>Um quadrado de 2 triângulos (0-1-2 e 0-2-3), com a UV do quadrado inteiro de 0,25 a 0,75.</summary>
    private static SceneMesh Quadrado(bool separado = false)
    {
        var m = new SceneMesh();
        m.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)]);
        Vector2 a = new(0.25f, 0.25f), b = new(0.75f, 0.25f), c = new(0.75f, 0.75f), d = new(0.25f, 0.75f);
        Vector2 off = separado ? new Vector2(0, 0.1f) : Vector2.Zero; // o 2º triângulo mais para baixo: costura na diagonal
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 255, 255, 255) { Uv = new TriangleUv(a, b, c) });
        m.Triangles.Add(new MeshTriangle(0, 2, 3, 255, 255, 255) { Uv = new TriangleUv(a + off, c + off, d + off) });
        return m;
    }

    private static void Perto(Vector2 esperado, Vector2 real) => Assert.True(Vector2.Distance(esperado, real) < 1e-5f, $"{esperado} != {real}");

    [Fact]
    public void PontosIlhasECosturas()
    {
        SceneMesh m = Quadrado();
        // o canto A da face 0 é o mesmo ponto que o canto A da face 1 (vértice 0, mesma UV)
        Assert.Equal([new UvCorner(0, 0), new UvCorner(1, 0)], UvEditing.Coincident(m, new UvCorner(0, 0), [0, 1]));
        Assert.Single(UvEditing.Islands(m));
        // as costuras do quadrado inteiro são só a borda: 4 arestas
        Assert.Equal(4, UvEditing.Seams(m).Count);

        SceneMesh s = Quadrado(separado: true);
        Assert.Equal([new UvCorner(0, 0)], UvEditing.Coincident(s, new UvCorner(0, 0), [0, 1]));
        Assert.Equal([[0], [1]], UvEditing.Islands(s));
        Assert.Equal([1], UvEditing.IslandOf(s, 1));
        // separados, a diagonal vira costura dos dois lados: 4 da borda + 2
        Assert.Equal(6, UvEditing.Seams(s).Count);
    }

    [Fact]
    public void MoverGirarEscalarEspelhar()
    {
        SceneMesh m = Quadrado();
        List<UvCorner> todos = UvEditing.Corners(m, [0, 1]);
        Vector2 centro = UvEditing.Center(m, todos);
        Assert.Equal(new Vector2(0.5f), centro);

        SceneMesh mov = UvEditing.Move(m, todos, new Vector2(0.1f, 0));
        Perto(new Vector2(0.35f, 0.25f), UvEditing.Get(mov, new UvCorner(0, 0)));
        Assert.Equal(new Vector2(0.25f, 0.25f), UvEditing.Get(m, new UvCorner(0, 0))); // a original não muda

        // 90° em volta do centro: (0,25; 0,25) vai para (0,75; 0,25) exato, sem o resto do seno
        SceneMesh gir = UvEditing.Rotate(m, todos, 90, centro);
        Assert.Equal(new Vector2(0.75f, 0.25f), UvEditing.Get(gir, new UvCorner(0, 0)));
        SceneMesh volta = UvEditing.Rotate(gir, todos, -90, centro);
        Assert.Equal(UvEditing.Get(m, new UvCorner(1, 2)), UvEditing.Get(volta, new UvCorner(1, 2)));
        // 45° não é múltiplo de 90: conta normal
        SceneMesh g45 = UvEditing.Rotate(m, [new UvCorner(0, 1)], 45, centro);
        Vector2 p45 = UvEditing.Get(g45, new UvCorner(0, 1));
        Assert.Equal(0.5f + 0.25f * MathF.Sqrt(2), p45.X, 4); // (0,75; 0,25) gira para a direita, na altura do centro
        Assert.Equal(0.5f, p45.Y, 4);

        SceneMesh esc = UvEditing.Scale(m, todos, new Vector2(2), centro);
        Assert.Equal(new Vector2(0, 0), UvEditing.Get(esc, new UvCorner(0, 0)));
        Assert.Equal(new Vector2(1, 1), UvEditing.Get(esc, new UvCorner(0, 2)));

        SceneMesh esp = UvEditing.Flip(m, todos, horizontal: true, centro);
        Assert.Equal(new Vector2(0.75f, 0.25f), UvEditing.Get(esp, new UvCorner(0, 0)));
        Assert.Equal(new Vector2(0.25f, 0.75f), UvEditing.Get(esp, new UvCorner(0, 2)));
    }

    [Fact]
    public void EncaixarNoTexelDaOByteExatoDoPs1()
    {
        SceneMesh m = Quadrado();
        List<UvCorner> todos = UvEditing.Corners(m, [0, 1]);
        // numa textura 64×64, 0,25 cai na borda do texel 16: vai para o meio dele (16,5/64)
        Assert.Equal(6, UvEditing.ForaDoTexel(m, todos, 64, 64));
        SceneMesh e = UvEditing.SnapToTexels(m, todos, 64, 64);
        Assert.Equal(0, UvEditing.ForaDoTexel(e, todos, 64, 64));
        Vector2 a = UvEditing.Get(e, new UvCorner(0, 0));
        Assert.Equal(16.5f / 64, a.X);
        Assert.Equal((byte)16, TriangleUv.ToByte(a.X, 64));
        // a borda de cima e a de baixo ficam dentro da textura
        Assert.Equal(63.5f / 64, UvEditing.SnapTexel(1f, 64));
        Assert.Equal(0.5f / 64, UvEditing.SnapTexel(-0.2f, 64));
    }

    [Fact]
    public void CosturarJuntaNaMedia()
    {
        SceneMesh s = Quadrado(separado: true);
        var (c, n) = UvEditing.Stitch(s, [0, 1]);
        Assert.Equal(2, n); // os vértices 0 e 2 (a diagonal) estavam separados
        Assert.Single(UvEditing.Islands(c));
        Perto(new Vector2(0.25f, 0.30f), UvEditing.Get(c, new UvCorner(0, 0)));
        Assert.Equal(UvEditing.Get(c, new UvCorner(0, 0)), UvEditing.Get(c, new UvCorner(1, 0)));
        // o vértice 3 só está numa face: fica onde estava
        Perto(new Vector2(0.25f, 0.85f), UvEditing.Get(c, new UvCorner(1, 2)));
        // já costurado: nada a fazer, a mesma malha volta
        var (c2, n2) = UvEditing.Stitch(c, [0, 1]);
        Assert.Equal(0, n2);
        Assert.Same(c, c2);
    }
}
