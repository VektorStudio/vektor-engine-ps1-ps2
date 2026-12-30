using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Capítulo 4 do viewport: Modo Edição (Tab) sem interface — seleção de vértices/faces, G/R/S nos vértices,
/// extrudar, preencher, mesclar, duplicar, subdividir, virar, pintar, apagar, escolher com o mouse e desfazer.
/// "Fechada" = toda aresta aparece uma vez em cada sentido (sem buraco, sem fresta, orientação coerente), que é o
/// que o NCLIP do PS1 precisa para desenhar só a frente.
/// </summary>
public class MeshEditingTests
{
    private const float W = 800, H = 600;

    private static void AssertClosed(SceneMesh m)
    {
        var edges = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) }) edges[e] = edges.GetValueOrDefault(e) + 1;
        }
        Assert.All(edges, kv =>
        {
            Assert.Equal(1, kv.Value);
            Assert.True(edges.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"aresta {kv.Key} sem par");
        });
    }

    /// <summary>Todas as faces apontam para fora do centro (malha convexa em volta de <paramref name="c"/>).</summary>
    private static void AssertOutward(SceneMesh m, Vector3 c)
    {
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 center = (m.Positions[t.I0] + m.Positions[t.I1] + m.Positions[t.I2]) / 3;
            Assert.True(Vector3.Dot(MeshOps.FaceNormal(m, t), center - c) > 0, "face virada para dentro");
        }
    }

    private static float Volume(SceneMesh m) => m.Triangles.Sum(t =>
        Vector3.Dot(m.Positions[t.I0], Vector3.Cross(m.Positions[t.I1], m.Positions[t.I2]))) / 6f;

    private static (SceneDocument Doc, SceneObject Obj) CubeInEdit()
    {
        var doc = new SceneDocument();
        SceneObject o = doc.Add(Primitives.Create("Cubo"), "Cubo");
        doc.SelectOnly(o.Id);
        Assert.True(doc.EnterEditMode());
        return (doc, o);
    }

    /// <summary>Faces do cubo cujos 3 vértices têm a coordenada dada (ex.: topo = Y −1, porque Y cresce para baixo).</summary>
    private static List<int> FacesAt(SceneMesh m, Func<Vector3, float> axis, float value) =>
        [.. Enumerable.Range(0, m.Triangles.Count).Where(f =>
        {
            MeshTriangle t = m.Triangles[f];
            return new[] { t.I0, t.I1, t.I2 }.All(i => MathF.Abs(axis(m.Positions[i]) - value) < 1e-4f);
        })];

    private static void SelectFaces(SceneDocument doc, IEnumerable<int> faces)
    {
        doc.Edit!.SetMode(MeshSelectMode.Face, doc.EditObject!.Mesh);
        doc.Edit.Clear();
        doc.Edit.Faces.UnionWith(faces);
    }

    private static OrbitCamera FrontCamera() => new() { Target = Vector3.Zero, Distance = 8, Yaw = 0, Pitch = 0 };

    [Fact]
    public void TabNeedsAnActiveMeshAndCamerasAreNotEdited()
    {
        var doc = new SceneDocument();
        Assert.False(doc.EnterEditMode());
        SceneObject cam = doc.Add(Primitives.Create("Câmera"), "Câmera", kind: ObjectKind.Camera);
        doc.SelectOnly(cam.Id);
        Assert.False(doc.EnterEditMode());
        var (d2, o) = CubeInEdit();
        Assert.Equal(o.Id, d2.EditObject!.Id);
        d2.ExitEditMode();
        Assert.Null(d2.Edit);
    }

    [Fact]
    public void ModeSwitchConvertsTheSelectionLikeBlender()
    {
        var (doc, o) = CubeInEdit();
        List<int> top = FacesAt(o.Mesh, p => p.Y, -1);
        SelectFaces(doc, top);
        doc.Edit!.SetMode(MeshSelectMode.Vertex, o.Mesh);
        Assert.Equal(4, doc.Edit.Vertices.Count);
        Assert.All(doc.Edit.Vertices, v => Assert.Equal(-1f, o.Mesh.Positions[v].Y));
        doc.Edit.SetMode(MeshSelectMode.Face, o.Mesh);
        Assert.Equal(top.ToHashSet(), doc.Edit.Faces);
    }

    [Fact]
    public void GrabVerticesWithTypedValueAndUndoIsExactAndCopiesKeepTheirMesh()
    {
        var doc = new SceneDocument();
        SceneObject a = doc.Add(Primitives.Create("Cubo"), "A");
        doc.SelectOnly(a.Id);
        SceneObject copy = doc.DuplicateSelected()[0]; // compartilha a malha
        Assert.Same(a.Mesh, copy.Mesh);
        doc.SelectOnly(a.Id);
        doc.EnterEditMode();
        SceneMesh before = a.Mesh;
        SelectFaces(doc, FacesAt(a.Mesh, p => p.Y, -1));
        var g = new MeshTransformSession(doc, FrontCamera(), W, H, TransformMode.Move, 400, 300);
        g.SetLock(AxisLock.Y);
        g.Type('-');
        g.Type('2');
        g.Confirm();
        SceneObject edited = doc.EditObject!;
        Assert.Equal(4, edited.Mesh.Positions.Count(p => MathF.Abs(p.Y + 3) < 1e-4f)); // topo subiu 2 m
        Assert.Same(before, doc.Find(copy.Id)!.Mesh); // a cópia não mudou
        Assert.Equal("Mover (vértices)", doc.Undo());
        Assert.Equal(0, doc.EditObject!.Mesh.Positions.Count(p => p.Y < -1.5f));
        Assert.NotNull(doc.Edit); // continua no Modo Edição
    }

    [Fact]
    public void CancelLeavesTheMeshUntouched()
    {
        var (doc, o) = CubeInEdit();
        SceneMesh before = o.Mesh;
        int undo = doc.UndoCount;
        doc.Edit!.SelectAll(o.Mesh);
        var s = new MeshTransformSession(doc, FrontCamera(), W, H, TransformMode.Scale, 500, 300);
        s.MouseMove(700, 300);
        Assert.NotSame(before, o.Mesh);
        s.Cancel();
        Assert.Same(before, o.Mesh);
        Assert.Equal(undo, doc.UndoCount);
    }

    [Fact]
    public void RotateAndScaleAroundTheCenterOfTheSelection()
    {
        var (doc, o) = CubeInEdit();
        doc.Edit!.SelectAll(o.Mesh);
        var r = new MeshTransformSession(doc, FrontCamera(), W, H, TransformMode.Rotate, 500, 300);
        r.SetLock(AxisLock.Y);
        r.Type('9');
        r.Type('0');
        r.Confirm();
        AssertClosed(doc.EditObject!.Mesh);
        Assert.All(doc.EditObject!.Mesh.Positions, p => Assert.Equal(1f, MathF.Abs(p.X), 3));
        var s = new MeshTransformSession(doc, FrontCamera(), W, H, TransformMode.Scale, 500, 300);
        s.Type('2');
        s.Confirm();
        Assert.All(doc.EditObject!.Mesh.Positions, p => Assert.Equal(2f, MathF.Abs(p.Y), 3));
    }

    [Fact]
    public void ExtrudeTopFaceAndMoveAlongTheNormal()
    {
        var (doc, o) = CubeInEdit();
        SelectFaces(doc, FacesAt(o.Mesh, p => p.Y, -1));
        Vector3 normal = default;
        Assert.True(doc.ApplyMeshEdit("Extrudar", (m, s) => MeshOps.Extrude(m, s, out normal)));
        Assert.Equal(new Vector3(0, -1, 0), normal); // para cima é −Y
        SceneMesh m1 = doc.EditObject!.Mesh;
        Assert.Equal(12, m1.Positions.Count);
        Assert.Equal(12 + 8, m1.Triangles.Count); // 4 lados × 2 triângulos
        AssertClosed(m1);
        var g = new MeshTransformSession(doc, FrontCamera(), W, H, TransformMode.Move, 400, 300) { ConstraintAxis = normal };
        g.Type('1');
        g.Confirm();
        SceneMesh m2 = doc.EditObject!.Mesh;
        AssertClosed(m2);
        Assert.Equal(4, m2.Positions.Count(p => MathF.Abs(p.Y + 2) < 1e-4f));
        Assert.Equal(8 + 4, Volume(m2), 3); // cubo 2×2×2 + 2×2×1
        AssertOutward(m2, new Vector3(0, -0.5f, 0));
    }

    [Fact]
    public void DeleteFaceThenFillMakesItWholeFacingTheViewer()
    {
        var (doc, o) = CubeInEdit();
        List<int> front = FacesAt(o.Mesh, p => p.Z, -1); // frente: Z −1, a câmera olha para +Z
        SelectFaces(doc, front);
        Assert.True(doc.ApplyMeshEdit("Apagar", MeshOps.Delete));
        Assert.Equal(10, doc.EditObject!.Mesh.Triangles.Count);
        Assert.Equal(8, doc.EditObject!.Mesh.Positions.Count); // os vértices ainda são usados pelos lados
        SceneMesh m = doc.EditObject!.Mesh;
        doc.Edit!.SetMode(MeshSelectMode.Vertex, m);
        doc.Edit.Clear();
        doc.Edit.Vertices.UnionWith(Enumerable.Range(0, m.Positions.Count).Where(i => MathF.Abs(m.Positions[i].Z + 1) < 1e-4f));
        Assert.True(doc.ApplyMeshEdit("Preencher", (mm, s) => MeshOps.Fill(mm, s, Vector3.UnitZ)));
        AssertClosed(doc.EditObject!.Mesh);
        AssertOutward(doc.EditObject!.Mesh, Vector3.Zero);
        // preencher de novo o que já existe não faz nada (nem entra no histórico)
        int undo = doc.UndoCount;
        Assert.False(doc.ApplyMeshEdit("Preencher", (mm, s) => MeshOps.Fill(mm, s, Vector3.UnitZ)));
        Assert.Equal(undo, doc.UndoCount);
        Assert.Equal(12, doc.EditObject!.Mesh.Triangles.Count);
    }

    [Fact]
    public void DeleteVertexRemovesItsFaces()
    {
        var (doc, o) = CubeInEdit();
        doc.Edit!.Vertices.Add(0);
        Assert.True(doc.ApplyMeshEdit("Apagar", MeshOps.Delete));
        SceneMesh m = doc.EditObject!.Mesh;
        Assert.Equal(7, m.Positions.Count);
        Assert.DoesNotContain(m.Positions, p => p == new Vector3(-1, -1, -1));
        Assert.All(m.Triangles, t => Assert.True(t.I0 < 7 && t.I1 < 7 && t.I2 < 7));
        Assert.Equal((0, 0), MeshOps.Check(m));
    }

    [Fact]
    public void MergeAtCenterJoinsVerticesAndDropsCollapsedFaces()
    {
        var doc = new SceneDocument();
        SceneObject p = doc.Add(Primitives.Create("Plano"), "Plano");
        doc.SelectOnly(p.Id);
        doc.EnterEditMode();
        SceneMesh m0 = p.Mesh;
        int a = 0, b = 1;
        doc.Edit!.Vertices.UnionWith([a, b]);
        Vector3 c = (m0.Positions[a] + m0.Positions[b]) / 2;
        Assert.True(doc.ApplyMeshEdit("Mesclar", MeshOps.MergeAtCenter));
        SceneMesh m = doc.EditObject!.Mesh;
        Assert.Equal(3, m.Positions.Count);
        Assert.Single(m.Triangles);
        Assert.Contains(c, m.Positions);
        Assert.Single(doc.Edit.Vertices);
        Assert.Equal(c, m.Positions[doc.Edit.Vertices.First()]);
    }

    [Fact]
    public void SubdivideKeepsTheMeshClosedAndTheShape()
    {
        var (doc, o) = CubeInEdit();
        SelectFaces(doc, FacesAt(o.Mesh, p => p.Y, -1).Take(1));
        Assert.True(doc.ApplyMeshEdit("Subdividir", MeshOps.Subdivide));
        SceneMesh m = doc.EditObject!.Mesh;
        AssertClosed(m);
        AssertOutward(m, Vector3.Zero);
        Assert.Equal(8, Volume(m), 3);
        Assert.Equal(4, doc.Edit!.Faces.Count);
        Assert.Equal(12 - 1 + 4 + 3, m.Triangles.Count); // 1 → 4 e as 3 vizinhas em 2 cada
    }

    [Fact]
    public void DuplicateAndSelectLinked()
    {
        var (doc, o) = CubeInEdit();
        doc.Edit!.SelectAll(o.Mesh);
        doc.Edit.SetMode(MeshSelectMode.Face, o.Mesh);
        Assert.True(doc.ApplyMeshEdit("Duplicar", MeshOps.Duplicate));
        SceneMesh m = doc.EditObject!.Mesh;
        Assert.Equal(16, m.Positions.Count);
        Assert.Equal(24, m.Triangles.Count);
        Assert.All(doc.Edit.Faces, f => Assert.True(f >= 12)); // a cópia é a escolhida
        // ligados a partir de um vértice do original: só as 8 do original
        var s = new MeshEditState { ObjectId = o.Id };
        MeshOps.SelectLinked(m, s, seedVertex: 0);
        Assert.Equal(Enumerable.Range(0, 8).ToHashSet(), s.Vertices);
    }

    [Fact]
    public void FlipAndPaint()
    {
        var (doc, o) = CubeInEdit();
        List<int> top = FacesAt(o.Mesh, p => p.Y, -1);
        SelectFaces(doc, top);
        Assert.True(doc.ApplyMeshEdit("Virar", MeshOps.Flip));
        SceneMesh m = doc.EditObject!.Mesh;
        Assert.All(top, f => Assert.True(MeshOps.FaceNormal(m, m.Triangles[f]).Y > 0)); // agora para baixo (para dentro)
        Assert.True(doc.ApplyMeshEdit("Pintar", (mm, s) => MeshOps.Paint(mm, s, 30, 200, 40)));
        m = doc.EditObject!.Mesh;
        Assert.All(top, f => Assert.Equal((30, 200, 40), (m.Triangles[f].R, m.Triangles[f].G, m.Triangles[f].B)));
        Assert.Equal(10, m.Triangles.Count(t => t.R != 30)); // as outras 10 continuam cinza
        Assert.Equal("Pintar", doc.Undo());
        Assert.DoesNotContain(doc.EditObject!.Mesh.Triangles, t => t.R == 30);
    }

    [Fact]
    public void NothingSelectedDoesNothingAndAddsNoUndo()
    {
        var (doc, _) = CubeInEdit();
        int undo = doc.UndoCount;
        foreach (Func<SceneMesh, MeshEditState, SceneMesh?> op in new Func<SceneMesh, MeshEditState, SceneMesh?>[]
                 { MeshOps.Delete, MeshOps.Duplicate, MeshOps.Flip, MeshOps.Subdivide, MeshOps.MergeAtCenter, (m, s) => MeshOps.Extrude(m, s, out _) })
        {
            Assert.False(doc.ApplyMeshEdit("x", op));
        }
        Assert.Equal(undo, doc.UndoCount);
    }

    [Fact]
    public void ClickPicksTheVisibleVertexAndFaceAndBoxSelectsOnlyVisible()
    {
        var (doc, o) = CubeInEdit();
        OrbitCamera cam = FrontCamera();
        Matrix4x4 world = doc.WorldMatrix(o);
        // a câmera olha para +Z de Z = −8: o vértice (1,−1,−1) está na face da frente, (1,−1,1) fica atrás dela
        int front = o.Mesh.Positions.FindIndex(p => p == new Vector3(1, -1, -1));
        ScreenPoint sp = cam.Project(Vector3.Transform(o.Mesh.Positions[front], world), W, H);
        Assert.Equal(front, MeshPick.Vertex(o.Mesh, world, cam, W, H, sp.X + 3, sp.Y - 2));
        int back = o.Mesh.Positions.FindIndex(p => p == new Vector3(1, -1, 1));
        ScreenPoint bp = cam.Project(Vector3.Transform(o.Mesh.Positions[back], world), W, H);
        Assert.Null(MeshPick.Vertex(o.Mesh, world, cam, W, H, bp.X, bp.Y)); // escondido atrás da face da frente
        var (ro, rd) = cam.Ray(W / 2, H / 2, W, H);
        int? f = MeshPick.Face(o.Mesh, world, ro, rd);
        Assert.NotNull(f);
        Assert.Contains(f!.Value, FacesAt(o.Mesh, p => p.Z, -1));
        List<int> boxV = MeshPick.InRect(o.Mesh, world, cam, W, H, MeshSelectMode.Vertex, 0, 0, W, H);
        Assert.Equal(4, boxV.Count);
        Assert.All(boxV, v => Assert.Equal(-1f, o.Mesh.Positions[v].Z));
        List<int> boxF = MeshPick.InRect(o.Mesh, world, cam, W, H, MeshSelectMode.Face, 0, 0, W, H);
        Assert.Equal(FacesAt(o.Mesh, p => p.Z, -1).ToHashSet(), boxF.ToHashSet());
    }

    [Fact]
    public void CheckFindsDegenerateTrianglesAndLooseVertices()
    {
        var m = new SceneMesh();
        m.Positions.AddRange([Vector3.Zero, Vector3.UnitX, Vector3.UnitX * 2, Vector3.UnitY]);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 1, 1, 1)); // em linha
        Assert.Equal((1, 1), MeshOps.Check(m));
    }
}
