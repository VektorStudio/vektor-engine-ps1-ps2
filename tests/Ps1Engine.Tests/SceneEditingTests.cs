using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Edição de objetos do viewport (capítulo 2): cena, transformações G/R/S, histórico, escolha e arquivo de cena.</summary>
public class SceneEditingTests
{
    private const float W = 800, H = 600;

    private static (SceneDocument Doc, OrbitCamera Cam, SceneObject Cube) NewScene()
    {
        var doc = new SceneDocument();
        SceneObject cube = doc.Add(Primitives.Create("Cubo"));
        var cam = new OrbitCamera { Distance = 10 };
        cam.SetView(ViewPreset.Front);
        return (doc, cam, cube);
    }

    private static void AssertVec(Vector3 expected, Vector3 actual, float tol = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < tol, $"esperado {expected}, veio {actual}");

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(30, 0, 0)]
    [InlineData(10, 20, 30)]
    [InlineData(-45, 60, 170)]
    [InlineData(90, 0, 45)]
    public void EulerRoundTrip(float x, float y, float z)
    {
        var o = new SceneObject { RotationDegrees = new Vector3(x, y, z) };
        var back = new SceneObject();
        SceneDocument.SetLocalFromMatrix(back, o.LocalMatrix);
        // compara pelas matrizes (ângulos diferentes podem dar a mesma rotação)
        Matrix4x4 a = o.LocalMatrix, b = back.LocalMatrix;
        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 4; j++) Assert.Equal(a[i, j], b[i, j], 3);
        }
    }

    [Fact]
    public void GrabWithAxisLockAndTypedValueMovesExactly()
    {
        var (doc, cam, cube) = NewScene();
        var g = new TransformSession(doc, cam, W, H, TransformMode.Move, 400, 300);
        g.SetLock(AxisLock.X);
        foreach (char c in "2.5") g.Type(c);
        g.Confirm();
        AssertVec(new Vector3(2.5f, 0, 0), cube.Position);
    }

    [Fact]
    public void GrabFollowsTheMouseOnScreen()
    {
        var (doc, cam, cube) = NewScene();
        var g = new TransformSession(doc, cam, W, H, TransformMode.Move, 400, 300);
        g.MouseMove(500, 300);
        // o centro do objeto foi para onde o mouse está
        Assert.Equal(500, cam.Project(cube.Position, W, H).X, 1);
        g.SetLock(AxisLock.Y); // travado em Y: o arrasto horizontal não move nada
        AssertVec(Vector3.Zero, cube.Position);
        g.Confirm();
    }

    [Fact]
    public void PlaneLockKeepsTheExcludedAxis()
    {
        var (doc, cam, cube) = NewScene();
        cam.Yaw = 30;
        cam.Pitch = 40;
        var g = new TransformSession(doc, cam, W, H, TransformMode.Move, 400, 300);
        g.SetLock(AxisLock.PlaneY); // Shift+Y: move no chão (X e Z)
        g.MouseMove(470, 340);
        Assert.Equal(0f, cube.Position.Y, 4);
        Assert.NotEqual(0f, cube.Position.X);
        g.Confirm();
    }

    [Fact]
    public void SnapUsesBlenderStepsAndCancelRestores()
    {
        var (doc, cam, cube) = NewScene();
        var g = new TransformSession(doc, cam, W, H, TransformMode.Move, 400, 300) { Snap = true };
        g.MouseMove(437, 300);
        Assert.Equal(0f, MathF.Abs(cube.Position.X * 10 - MathF.Round(cube.Position.X * 10)), 3); // múltiplo de 0,1 m
        g.Cancel();
        AssertVec(Vector3.Zero, cube.Position);
        Assert.False(doc.Objects.Count == 0);

        var r = new TransformSession(doc, cam, W, H, TransformMode.Rotate, 500, 300) { Snap = true };
        r.MouseMove(470, 230);
        float z = cube.RotationDegrees.Z;
        Assert.Equal(0f, MathF.Abs(z / 5 - MathF.Round(z / 5)), 2); // múltiplo de 5°
        r.Cancel();
    }

    [Fact]
    public void RotateTypedAroundAxisUsesTheRightHandRule()
    {
        var (doc, cam, cube) = NewScene();
        var r = new TransformSession(doc, cam, W, H, TransformMode.Rotate, 400, 300);
        r.SetLock(AxisLock.Y);
        foreach (char c in "90") r.Type(c);
        r.Confirm();
        // +90° em Y: o ponto (1,0,0) vai para (0,0,-1)
        AssertVec(new Vector3(0, 0, -1), Vector3.Transform(Vector3.UnitX, cube.LocalMatrix));
    }

    [Fact]
    public void RotateWithTheMouseFollowsIt()
    {
        var (doc, cam, cube) = NewScene();
        cube.Position = new Vector3(0, 0, 0);
        // marca no canto +X do cubo; girar o mouse 90° no sentido anti-horário na tela gira o canto junto
        var r = new TransformSession(doc, cam, W, H, TransformMode.Rotate, 500, 300);
        r.MouseMove(400, 200); // de "direita" para "cima" (anti-horário)
        r.Confirm();
        Vector3 tip = Vector3.Transform(new Vector3(1, 0, 0), cube.LocalMatrix);
        ScreenPoint p = cam.Project(tip, W, H);
        Assert.InRange(p.X, 395, 405);
        Assert.True(p.Y < 300, "o canto tinha que subir na tela");
    }

    [Fact]
    public void ScaleTypedAndAxisLocked()
    {
        var (doc, cam, cube) = NewScene();
        var s = new TransformSession(doc, cam, W, H, TransformMode.Scale, 500, 300);
        s.SetLock(AxisLock.Z);
        foreach (char c in "3") s.Type(c);
        s.Confirm();
        AssertVec(new Vector3(1, 1, 3), cube.Scale);
        var s2 = new TransformSession(doc, cam, W, H, TransformMode.Scale, 500, 300);
        s2.MouseMove(600, 300); // o dobro da distância ao pivô
        s2.Confirm();
        AssertVec(new Vector3(2, 2, 6), cube.Scale, 0.02f);
    }

    [Fact]
    public void UndoRedoWalkTheHistory()
    {
        var (doc, cam, cube) = NewScene();
        var g = new TransformSession(doc, cam, W, H, TransformMode.Move, 400, 300);
        g.SetLock(AxisLock.X);
        g.Type('4');
        g.Confirm();
        Assert.Equal("Mover", doc.Undo());
        AssertVec(Vector3.Zero, doc.Find(cube.Id)!.Position);
        Assert.Equal("Mover", doc.Redo());
        AssertVec(new Vector3(4, 0, 0), doc.Find(cube.Id)!.Position);
        Assert.Equal("Mover", doc.Undo());
        Assert.Equal("Adicionar", doc.Undo());
        Assert.Empty(doc.Objects);
    }

    [Fact]
    public void DuplicateDeleteHideAndSelect()
    {
        var (doc, _, cube) = NewScene();
        List<SceneObject> copies = doc.DuplicateSelected();
        Assert.Equal("Cubo.001", copies.Single().Name);
        Assert.Same(cube.Mesh, copies[0].Mesh); // malha compartilhada (só os dados do objeto são copiados)
        Assert.True(doc.IsSelected(copies[0].Id));
        Assert.False(doc.IsSelected(cube.Id));
        doc.SelectAll();
        Assert.Equal(2, doc.Selected.Count);
        doc.InvertSelection();
        Assert.Empty(doc.Selected);
        doc.SelectOnly(cube.Id);
        doc.HideSelected();
        Assert.True(cube.Hidden);
        doc.RevealAll();
        Assert.False(cube.Hidden);
        doc.SelectOnly(cube.Id);
        Assert.Equal(1, doc.DeleteSelected());
        Assert.Single(doc.Objects);
    }

    [Fact]
    public void ParentingKeepsWorldPositions()
    {
        var doc = new SceneDocument();
        SceneObject parent = doc.Add(Primitives.Create("Cubo"), "Pai", new Vector3(5, 0, 0));
        parent.RotationDegrees = new Vector3(0, 90, 0);
        SceneObject child = doc.Add(Primitives.Create("Esfera"), "Filho", new Vector3(5, -2, 3));
        doc.SelectOnly(child.Id);
        doc.ToggleSelect(parent.Id); // pai por último = ativo
        Assert.True(doc.ParentSelectedToActive());
        Assert.Equal(parent.Id, child.ParentId);
        AssertVec(new Vector3(5, -2, 3), doc.WorldPosition(child));
        // mover o pai leva o filho junto
        parent.Position += new Vector3(1, 0, 0);
        AssertVec(new Vector3(6, -2, 3), doc.WorldPosition(child));
        doc.SelectOnly(child.Id);
        doc.ClearParentOfSelected();
        Assert.Null(child.ParentId);
        AssertVec(new Vector3(6, -2, 3), doc.WorldPosition(child));
    }

    [Fact]
    public void ClickPicksTheNearestObject()
    {
        var doc = new SceneDocument();
        SceneObject far = doc.Add(Primitives.Create("Cubo"), "Longe", new Vector3(0, 0, 5));
        SceneObject near = doc.Add(Primitives.Create("Cubo"), "Perto", new Vector3(0, 0, -2));
        var cam = new OrbitCamera { Distance = 10 };
        cam.SetView(ViewPreset.Front);
        var (o, d) = cam.Ray(400, 300, W, H);
        Assert.Same(near, doc.Pick(o, d, out _));
        var (o2, d2) = cam.Ray(5, 5, W, H);
        Assert.Null(doc.Pick(o2, d2, out _));
        doc.SelectOnly(near.Id);
        doc.HideSelected();
        Assert.Same(far, doc.Pick(o, d, out _)); // oculto não é escolhido
    }

    [Theory]
    [InlineData("Cubo")]
    [InlineData("Cilindro")]
    [InlineData("Esfera")]
    [InlineData("Cone")]
    public void PrimitivesAreClosedAndFaceOutwards(string name)
    {
        SceneMesh m = Primitives.Create(name);
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            Assert.True(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3) > 0, $"{name}: face para dentro");
        }
        // fechada: cada aresta aparece exatamente duas vezes, em sentidos opostos
        var edges = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) }) edges[e] = edges.GetValueOrDefault(e) + 1;
        }
        Assert.All(edges, kv => Assert.True(edges.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"{name}: aresta aberta"));
        Assert.True(ModelReport.Analyze([m]).FitsInt16);
    }

    [Fact]
    public void PlaneFacesUpInPs1Axes()
    {
        SceneMesh p = Primitives.Create("Plano");
        MeshTriangle t = p.Triangles[0];
        Vector3 n = Vector3.Cross(p.Positions[t.I1] - p.Positions[t.I0], p.Positions[t.I2] - p.Positions[t.I0]);
        Assert.True(n.Y < 0, "a face de cima do plano aponta para -Y (cima no PS1)");
    }

    [Fact]
    public void SceneFileRoundTripsObjectsHierarchyAndSharedMeshes()
    {
        var doc = new SceneDocument();
        SceneObject a = doc.Add(Primitives.Create("Cubo"), "Caixa", new Vector3(1, -2, 3));
        a.RotationDegrees = new Vector3(10, 20, 30);
        a.Scale = new Vector3(1, 2, 3);
        SceneObject b = doc.DuplicateSelected().Single();
        doc.SelectOnly(b.Id);
        doc.ToggleSelect(a.Id);
        doc.ParentSelectedToActive();
        b.Hidden = true;
        string dir = Directory.CreateTempSubdirectory("cena_").FullName;
        try
        {
            string path = Path.Combine(dir, "teste" + SceneFile.Extension);
            SceneFile.Save(doc, path);
            List<SceneObject> back = SceneFile.Load(path);
            Assert.Equal(2, back.Count);
            SceneObject a2 = back.Single(o => o.Name == "Caixa"), b2 = back.Single(o => o.Name == "Caixa.001");
            AssertVec(a.Position, a2.Position);
            AssertVec(a.RotationDegrees, a2.RotationDegrees);
            AssertVec(a.Scale, a2.Scale);
            Assert.Equal(a2.Id, b2.ParentId);
            Assert.True(b2.Hidden);
            Assert.Same(a2.Mesh, b2.Mesh); // malha compartilhada gravada uma vez
            Assert.Equal(12, a2.Mesh.Triangles.Count);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void BakedMeshesApplyTheTransforms()
    {
        var (doc, _, cube) = NewScene();
        cube.Position = new Vector3(10, 0, 0);
        SceneMesh baked = doc.BakedMeshes().Single();
        Assert.Equal(9f, baked.Bounds().Min.X, 3);
        Assert.Equal(11f, baked.Bounds().Max.X, 3);
    }
}
