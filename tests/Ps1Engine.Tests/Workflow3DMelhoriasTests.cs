using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class Workflow3DMelhoriasTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public Workflow3DMelhoriasTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        _root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // o log do Studio pode ainda estar aberto por um instante; a pasta é temporária
        }
    }

    [Fact]
    public void MultiTexturaPorFaceRoundTripECompilacao()
    {
        var entries = TextureLibrary.Scan(_project);
        Assert.True(entries.Count >= 2);
        string t0 = entries[0].Name, t1 = entries[1].Name;

        SceneMesh cube = Primitives.Create("Cubo");
        for (int i = 0; i < 4; i++) cube.Triangles[i] = cube.Triangles[i] with { TextureName = t1 };
        var doc = new SceneDocument();
        SceneObject o = doc.Add(cube, "PosteMultiTex");
        o.Texture = new ObjectTexture(t0, 1f);

        string scenePath = Path.Combine(_project, "scenes", "_test_multitex.ps1scene.json");
        SceneFile.Save(doc, scenePath);
        List<SceneObject> loaded = SceneFile.Load(scenePath);
        Assert.Single(loaded);
        Assert.Equal(t1, loaded[0].Mesh.Triangles[0].TextureName);
        Assert.Null(loaded[0].Mesh.Triangles[^1].TextureName);

        var problems = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        TexturePlan plan = TexturePlan.Build(_project);
        var loadedDoc = new SceneDocument();
        loadedDoc.ReplaceAll(loaded);
        var md = plan.ToMeshData(loadedDoc.BakedMeshes(), null, problems, used);
        Assert.Empty(problems);
        Assert.Contains(t0, used);
        Assert.Contains(t1, used);
        Assert.Contains(md.FaceTextures, ft => ft != null);
    }

    [Fact]
    public void JoinSelectedPreservaTexturasFilhosEDesfazer()
    {
        var doc = new SceneDocument();
        SceneObject a = doc.Add(Primitives.Create("Cubo"), "Base");
        a.Position = new Vector3(1, 0, 0);
        a.Texture = new ObjectTexture("ab01", 2f);

        SceneObject b = doc.Add(Primitives.Create("Cubo"), "Cabeca");
        b.Position = new Vector3(3, -2, 0);
        b.Texture = new ObjectTexture("conc", 2f);

        SceneObject filho = doc.Add(Primitives.Create("Cubo"), "Detalhe");
        filho.Position = new Vector3(3.5f, -2.5f, 0);
        Vector3 filhoWorldAntes = doc.WorldPosition(filho);
        doc.SelectOnly(filho.Id);
        doc.ToggleSelect(b.Id);
        Assert.True(doc.ParentSelectedToActive());

        doc.SelectOnly(b.Id);
        doc.ToggleSelect(a.Id); // a é o ativo
        SceneObject? unido = doc.JoinSelected();
        Assert.NotNull(unido);
        Assert.Equal(a.Id, unido!.Id);
        Assert.Equal(24, unido.Mesh.Triangles.Count);
        Assert.Equal(12, unido.Mesh.Triangles.Count(t => t.TextureName == "conc"));
        Assert.Equal(a.Id, doc.Find(filho.Id)!.ParentId);
        Assert.True(Vector3.Distance(filhoWorldAntes, doc.WorldPosition(doc.Find(filho.Id)!)) < 1e-4f);

        Assert.NotNull(doc.Undo());
        Assert.Equal(3, doc.Objects.Count);
    }

    [Fact]
    public void SetOriginSelectedMantemVerticesEFilhosNoMundo()
    {
        var doc = new SceneDocument();
        SceneMesh m = Primitives.Create("Cubo");
        for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] += new Vector3(0, -0.5f, 0);
        SceneObject parent = doc.Add(m, "Poste");
        parent.Position = new Vector3(2, 0, 1);

        SceneObject child = doc.Add(Primitives.Create("Cubo"), "Lampada");
        child.Position = new Vector3(2, -1.5f, 1);
        doc.SelectOnly(child.Id);
        doc.ToggleSelect(parent.Id);
        doc.ParentSelectedToActive();

        Vector3 v0World = Vector3.Transform(parent.Mesh.Positions[0], doc.WorldMatrix(parent));
        Vector3 childWorld = doc.WorldPosition(child);

        doc.SelectOnly(parent.Id);
        Assert.Equal(1, doc.SetOriginSelected(SceneDocument.OriginMode.Bottom));
        Assert.True(MathF.Abs(parent.Mesh.Bounds().Max.Y) < 1e-5f);
        Assert.True(Vector3.Distance(v0World, Vector3.Transform(parent.Mesh.Positions[0], doc.WorldMatrix(parent))) < 1e-4f);
        Assert.True(Vector3.Distance(childWorld, doc.WorldPosition(child)) < 1e-4f);

        Assert.Equal(1, doc.SetOriginSelected(SceneDocument.OriginMode.Center));
        var (cMin, cMax) = parent.Mesh.Bounds();
        Assert.True(((cMin + cMax) * 0.5f).Length() < 1e-4f);
        Assert.True(Vector3.Distance(childWorld, doc.WorldPosition(child)) < 1e-4f);
    }

    [Fact]
    public void ExtrudeEdgeVertexCortarArestaEPonte()
    {
        SceneMesh plano = Primitives.Create("Plano");
        plano.Triangles[0] = plano.Triangles[0] with { TextureName = "ab01", Uv = new TriangleUv(new(0, 0), new(1, 0), new(1, 1)) };
        var s = new MeshEditState();
        s.SetMode(MeshSelectMode.Edge, plano);
        s.Vertices.UnionWith([0, 1]);
        SceneMesh? extEdge = MeshOps.Extrude(plano.Clone(), s.Clone(), out Vector3 nEdge);
        Assert.NotNull(extEdge);
        Assert.Equal(plano.Triangles.Count + 2, extEdge!.Triangles.Count);
        Assert.True(nEdge.LengthSquared() > 0.5f);

        s.SetMode(MeshSelectMode.Vertex, plano);
        s.Clear();
        s.Vertices.Add(0);
        SceneMesh? extVert = MeshOps.Extrude(plano.Clone(), s.Clone(), out _);
        Assert.NotNull(extVert);
        Assert.Equal(plano.Positions.Count + 1, extVert!.Positions.Count);

        var sc = new MeshEditState();
        sc.SetMode(MeshSelectMode.Edge, plano);
        sc.Vertices.UnionWith([0, 1]);
        SceneMesh? cut = ModelagemExtra.CortarAresta(plano.Clone(), sc);
        Assert.NotNull(cut);
        Assert.Equal(plano.Triangles.Count + 1, cut!.Triangles.Count);
        Assert.Equal("ab01", cut.Triangles[0].TextureName);
        Assert.NotNull(cut.Triangles[0].Uv);

        // Ponte entre 2 arestas separadas
        SceneMesh two = Primitives.Create("Plano");
        var p2 = Primitives.Create("Plano");
        for (int i = 0; i < p2.Positions.Count; i++) two.Positions.Add(p2.Positions[i] + new Vector3(0, -1, 0));
        foreach (MeshTriangle t in p2.Triangles) two.Triangles.Add(t with { I0 = t.I0 + 4, I1 = t.I1 + 4, I2 = t.I2 + 4 });
        var sb = new MeshEditState();
        sb.SetMode(MeshSelectMode.Edge, two);
        sb.Vertices.UnionWith([0, 1, 4, 5]);
        SceneMesh? bridged = ModelagemExtra.Ponte(two, sb);
        Assert.NotNull(bridged);
        Assert.Equal(6, bridged!.Triangles.Count);
    }

    [Fact]
    public void UvFitToRectEVertexSnap()
    {
        SceneMesh m = MeshOps.AutoUv(Primitives.Create("Cubo"), new MeshEditState())!;
        SceneMesh fitted = UvEditing.FitToRect(m, [0, 1], new Vector2(0.5f, 0f), new Vector2(1f, 0.5f), 64, 64);
        foreach (int f in new[] { 0, 1 })
        {
            TriangleUv uv = fitted.Triangles[f].Uv!.Value;
            foreach (Vector2 p in new[] { uv.A, uv.B, uv.C })
            {
                Assert.InRange(p.X, 0.5f, 1f);
                Assert.InRange(p.Y, 0f, 0.5f);
            }
        }

        var doc = new SceneDocument();
        SceneObject obj = doc.Add(Primitives.Create("Cubo"), "A");
        obj.Position = Vector3.Zero;
        var cam = new OrbitCamera();
        var sess = new TransformSession(doc, cam, 800, 600, TransformMode.Move, 400, 300)
        {
            VertexSnap = true,
            VertexSnapLookup = (_, _) => new Vector3(3.5f, 0f, -2.25f),
        };
        sess.MouseMove(420, 310);
        sess.Confirm();
        Assert.True(Vector3.Distance(obj.Position, new Vector3(3.5f, 0f, -2.25f)) < 1e-4f);
        Assert.Contains("[Snap Vértice]", sess.Description);
    }

    [AvaloniaFact]
    public void StudioFluxosCompletosPersonagemPinturaEErgonomia()
    {
        var w = new MainWindow { Width = 1280, Height = 760 };
        w.Show();
        for (int i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        w.SelectMainTab("Cena");
        w.SwitchViewportRoom(null);
        w.Scene.ReplaceAll([]);

        // 1. Criar personagem do zero + CorpoTextura + UV + Pintura 2D
        SceneObject body = w.AddPrimitive("Cubo");
        body.Name = "MeuHeroi";
        SceneObject head = w.AddPrimitive("Cubo");
        head.Name = "CabecaCustom";
        head.Position = new Vector3(0, -1f, 0);
        w.Scene.SelectOnly(head.Id);
        w.Scene.ToggleSelect(body.Id);
        Assert.True(w.Scene.ParentSelectedToActive());

        w.Scene.SelectOnly(body.Id);
        Assert.True(w.ConvertActiveToCharacter());
        Assert.NotNull(w.ActiveCharacter);
        Assert.True(w.VpTimeline!.IsVisible);

        string texName = w.TextureLibraryItems[0].Name;
        Assert.Equal(1, w.ApplyTexture(texName));
        Assert.Equal(texName, body.Profile?.CorpoTextura);

        w.Viewport3D!.ToggleEditMode();
        Assert.True(w.VpEditToolbar!.IsVisible);
        w.Viewport3D.MeshCommand("AutoUV herói", (m, s) => MeshOps.AutoUv(m, s), "");
        w.Viewport3D.ToggleEditMode();
        Assert.False(w.VpEditToolbar.IsVisible);

        Assert.Equal(texName, w.Viewport3D.Items.First(i => i.Id == body.Id).Texture?.Name);

        UvEditorWindow? uvWin = w.AbrirEditorUv();
        Assert.NotNull(uvWin);
        Assert.True(uvWin!.AjustarCelula(2, 1, 0));
        uvWin.Close();

        PinturaMalhaWindow? paintWin = w.AbrirPintura();
        Assert.NotNull(paintWin);
        paintWin!.Escolher(PinturaMalhaWindow.Ferramenta.Linha);
        Assert.True(paintWin.PintarTexel(1, 1, 0));
        Assert.True(paintWin.PintarTexel(6, 1, 2));
        paintWin.Escolher(PinturaMalhaWindow.Ferramenta.Borracha);
        Assert.True(paintWin.PintarTexel(3, 1, 0));
        Assert.Equal(0, paintWin.Arte.Get(3, 1));
        paintWin.Close();

        // 2. Humano + MãoD + PolegarD + IK levando a mão/dedo ao alvo
        w.Scene.ReplaceAll([]);
        SceneObject hum = w.AddCharacter("Humano");
        List<SceneObject> parts = CharacterRig.Parts(w.Scene.Objects, hum);
        SceneObject anteD = parts.First(p => p.Name == "AntebraçoD");
        SceneObject maoD = w.Scene.Add(Primitives.Cube(0.08f), "MãoD");
        maoD.Kind = ObjectKind.Entity;
        maoD.Position = new Vector3(0, 0.28f, 0);
        w.Scene.SelectOnly(maoD.Id);
        w.Scene.ToggleSelect(anteD.Id);
        Assert.True(w.Scene.ParentSelectedToActive());

        SceneObject dedoD = w.Scene.Add(Primitives.Cube(0.03f), "PolegarD");
        dedoD.Kind = ObjectKind.Entity;
        dedoD.Position = new Vector3(0, 0.04f, 0.04f);
        w.Scene.SelectOnly(dedoD.Id);
        w.Scene.ToggleSelect(maoD.Id);
        Assert.True(w.Scene.ParentSelectedToActive());

        IkChain? ch = CharacterPose.ChainFor(w.Scene, dedoD);
        Assert.NotNull(ch);
        Assert.Equal("AntebraçoD", ch!.Lower.Name);
        Vector3 effBefore = CharacterPose.TipWorld(w.Scene, dedoD) ?? w.Scene.WorldPosition(dedoD);
        Vector3 target = effBefore + new Vector3(-0.08f, -0.05f, 0.12f);
        float err = CharacterPose.SolveTwoBone(w.Scene, ch, target, dedoD);
        Assert.True(err < 0.05f);

        // 3. Ergonomia: Modo Foco & Overlay Labels
        Assert.True(w.ToggleViewportFocus());
        Assert.False(w.VpInspector!.IsVisible);
        Assert.False(w.VpRightPanel!.IsVisible);
        Assert.False(w.ToggleViewportFocus());
        Assert.True(w.VpInspector.IsVisible);
        Assert.True(w.VpRightPanel.IsVisible);

        w.Viewport3D.ShowOverlayLabels = false;
        Assert.False(w.Viewport3D.ShowOverlayLabels);
        w.Close();
    }
}
