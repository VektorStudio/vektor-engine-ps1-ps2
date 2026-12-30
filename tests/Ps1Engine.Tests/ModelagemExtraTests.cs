using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A modelagem extra do Modo Edição (item 2 das ferramentas estilo Blender): separar, inset, chanfro e corte em laço
/// sobre o cubo e o plano prontos. A prova de que a malha continua boa para o PS1: fechada (cada aresta com a sua volta
/// contrária uma vez só, como o NCLIP precisa), sem triângulo degenerado e com as normais para fora.
/// </summary>
public sealed class ModelagemExtraTests
{
    private static MeshEditState Estado(MeshSelectMode modo, SceneMesh m)
    {
        var s = new MeshEditState();
        s.SetMode(modo, m);
        return s;
    }

    /// <summary>Cada aresta dirigida aparece uma vez e a contrária também: a malha é fechada e com a volta coerente.</summary>
    private static void Fechada(SceneMesh m)
    {
        var dirigidas = new HashSet<(int, int)>();
        foreach (MeshTriangle t in m.Triangles)
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
                Assert.True(dirigidas.Add(e), $"aresta {e} repetida na mesma volta");
        foreach (var (a, b) in dirigidas) Assert.Contains((b, a), dirigidas);
        Assert.Equal((0, 0), MeshOps.Check(m));
    }

    /// <summary>As normais apontam para fora do centro (o cubo é convexo).</summary>
    private static void ParaFora(SceneMesh m)
    {
        Vector3 c = m.Positions.Aggregate(Vector3.Zero, (a, p) => a + p) / m.Positions.Count;
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 meio = (m.Positions[t.I0] + m.Positions[t.I1] + m.Positions[t.I2]) / 3;
            Assert.True(Vector3.Dot(MeshOps.FaceNormal(m, t), meio - c) > 0, $"triângulo {t} virado para dentro");
        }
    }

    [Fact]
    public void SepararTiraAsFacesEscolhidas()
    {
        SceneMesh m = Primitives.Create("Cubo");
        MeshEditState s = Estado(MeshSelectMode.Face, m);
        s.Faces.UnionWith([0, 1]);
        SceneMesh resto = ModelagemExtra.Separar(m.Clone(), s, out SceneMesh parte)!;
        Assert.Equal(10, resto.Triangles.Count);
        Assert.Equal(2, parte.Triangles.Count);
        Assert.Equal(4, parte.Positions.Count);
        Assert.Equal(8, resto.Positions.Count); // os 8 cantos continuam usados pelas outras faces
        Assert.Equal(0, s.Count);
        // a parte separada fica no mesmo lugar
        Assert.All(parte.Positions, p => Assert.Contains(p, m.Positions));
        // a malha inteira ou nada escolhido: não separa
        MeshEditState tudo = Estado(MeshSelectMode.Face, m);
        tudo.SelectAll(m);
        Assert.Null(ModelagemExtra.Separar(m.Clone(), tudo, out _));
        Assert.Null(ModelagemExtra.Separar(m.Clone(), Estado(MeshSelectMode.Face, m), out _));
    }

    [Fact]
    public void InsetEncolheERodeiaComUmaMoldura()
    {
        SceneMesh m = Primitives.Create("Plano");
        MeshEditState s = Estado(MeshSelectMode.Face, m);
        s.SelectAll(m);
        Vector3 n = MeshOps.FaceNormal(m, m.Triangles[0]);
        SceneMesh r = ModelagemExtra.Inset(m.Clone(), s, 0.25f)!;
        Assert.Equal(2 + 4 * 2, r.Triangles.Count); // as 2 de dentro e a moldura de 4 lados
        Assert.Equal(8, r.Positions.Count);
        // os cantos de dentro a 25% do caminho até o centro: o quadrado de 2 m vira 1,5 m
        Assert.Contains(new Vector3(-0.75f, 0, -0.75f), r.Positions);
        Assert.All(r.Triangles, t => Assert.True(Vector3.Dot(MeshOps.FaceNormal(r, t), n) > 0, "a moldura virou para o outro lado"));
        Assert.Equal(new HashSet<int> { 0, 1 }, s.Faces);
        Assert.Equal((0, 0), MeshOps.Check(r));
        // o cubo inteiro é fechado: não tem borda para o inset
        SceneMesh cubo = Primitives.Create("Cubo");
        MeshEditState todos = Estado(MeshSelectMode.Face, cubo);
        todos.SelectAll(cubo);
        Assert.Null(ModelagemExtra.Inset(cubo.Clone(), todos));
        // uma face do cubo: a malha continua fechada
        MeshEditState uma = Estado(MeshSelectMode.Face, cubo);
        uma.Faces.UnionWith([0, 1]);
        SceneMesh rc = ModelagemExtra.Inset(cubo.Clone(), uma, 0.3f)!;
        Fechada(rc);
        Assert.Equal(12 + 8, rc.Triangles.Count);
    }

    /// <summary>Uma aresta do cubo (não diagonal) e os 2 vértices dela.</summary>
    private static (int A, int B) ArestaDeQuina(SceneMesh m)
    {
        foreach (MeshTriangle t in m.Triangles)
            foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
                if (MathF.Abs(Vector3.Distance(m.Positions[a], m.Positions[b]) - 2f) < 1e-4f) return (a, b);
        throw new InvalidOperationException();
    }

    [Fact]
    public void ChanfroFazAFaceEstreitaEMantemAMalhaFechada()
    {
        SceneMesh m = Primitives.Create("Cubo");
        var (a, b) = ArestaDeQuina(m);
        MeshEditState s = Estado(MeshSelectMode.Vertex, m);
        s.Vertices.UnionWith([a, b]);
        SceneMesh r = ModelagemExtra.Chanfrar(m.Clone(), s, 0.2f, out string? motivo)!;
        Assert.Null(motivo);
        Fechada(r);
        ParaFora(r);
        // os 2 cantos viram 4: 8 - 2 + 4 vértices
        Assert.Equal(10, r.Positions.Count);
        Assert.DoesNotContain(m.Positions[a], r.Positions);
        Assert.DoesNotContain(m.Positions[b], r.Positions);
        // a face nova do chanfro: a 45° entre as duas
        // a face nova do chanfro fica a 45° entre as duas: a normal é a direção do canto sem o eixo da aresta
        Vector3 pa = m.Positions[a], pb = m.Positions[b];
        Vector3 esperada = Vector3.Normalize(new Vector3(pa.X == pb.X ? pa.X : 0, pa.Y == pb.Y ? pa.Y : 0, pa.Z == pb.Z ? pa.Z : 0));
        Assert.Equal(2, r.Triangles.Count(t => Vector3.Dot(Vector3.Normalize(MeshOps.FaceNormal(r, t)), esperada) > 0.999f));

        // sem aresta, com duas arestas no mesmo canto, ou numa aresta plana: diz o motivo
        Assert.Null(ModelagemExtra.Chanfrar(m.Clone(), Estado(MeshSelectMode.Vertex, m), 0.2f, out motivo));
        Assert.Contains("escolha arestas", motivo);
        MeshEditState canto = Estado(MeshSelectMode.Face, m);
        canto.Faces.UnionWith([0, 1]);
        Assert.Null(ModelagemExtra.Chanfrar(m.Clone(), canto, 0.2f, out motivo));
        Assert.Contains("dividem um canto", motivo);
        SceneMesh plano = Primitives.Create("Plano");
        MeshEditState diag = Estado(MeshSelectMode.Vertex, plano);
        diag.Vertices.UnionWith([0, 2]);
        Assert.Null(ModelagemExtra.Chanfrar(plano.Clone(), diag, 0.2f, out motivo));
        Assert.Contains("quina", motivo);
    }

    [Fact]
    public void CorteEmLacoDaAVoltaNoCubo()
    {
        SceneMesh m = Primitives.Create("Cubo");
        var (a, b) = ArestaDeQuina(m);
        MeshEditState s = Estado(MeshSelectMode.Vertex, m);
        s.Vertices.UnionWith([a, b]);
        SceneMesh r = ModelagemExtra.CorteEmLaco(m.Clone(), s)!;
        Fechada(r);
        ParaFora(r);
        // o anel passa pelas 4 faces em volta: 8 triângulos viram 16; 4 vértices novos, no meio das arestas
        Assert.Equal(12 - 8 + 16, r.Triangles.Count);
        Assert.Equal(12, r.Positions.Count);
        Assert.Equal(4, s.Vertices.Count);
        Vector3 meio = (m.Positions[a] + m.Positions[b]) / 2;
        Assert.Contains(meio, r.Positions);
        // os 4 novos num plano só, que corta a aresta escolhida ao meio
        Vector3 e = Vector3.Normalize(m.Positions[b] - m.Positions[a]);
        Assert.All(s.Vertices, v => Assert.Equal(Vector3.Dot(meio, e), Vector3.Dot(r.Positions[v], e), 4));
        // precisa de uma aresta só
        Assert.Null(ModelagemExtra.CorteEmLaco(m.Clone(), Estado(MeshSelectMode.Vertex, m)));
    }

    [Fact]
    public void AArestaEscolhidaPeloClique()
    {
        SceneMesh m = Primitives.Create("Plano");
        var cam = new OrbitCamera();
        cam.Frame(new Vector3(-1, 0, -1), new Vector3(1, 0, 1));
        // o ponto da tela no meio da aresta 0-1 escolhe essa aresta
        ScreenPoint p0 = cam.Project(m.Positions[0], 800, 600), p1 = cam.Project(m.Positions[1], 800, 600);
        (int A, int B)? e = ModelagemExtra.Aresta(m, Matrix4x4.Identity, cam, 800, 600, (p0.X + p1.X) / 2, (p0.Y + p1.Y) / 2);
        Assert.Equal((0, 1), e);
        Assert.Null(ModelagemExtra.Aresta(m, Matrix4x4.Identity, cam, 800, 600, -500, -500));
    }
}
