using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class ModelagemOrganicaEAuditoriaTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public ModelagemOrganicaEAuditoriaTests()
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
        }
    }

    [Fact]
    public void TodosBlocosEBasesOrganicasGeramMalhasValidasDentroDoLimitePs1()
    {
        Assert.Equal(8, BlocosOrganicos.Nomes.Length);
        foreach (string nome in BlocosOrganicos.Nomes)
        {
            SceneMesh m = BlocosOrganicos.Criar(nome);
            Assert.NotEmpty(m.Positions);
            Assert.NotEmpty(m.Triangles);
            Assert.All(m.Positions, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)));
            Assert.Equal(0, MeshOps.Check(m).Degenerate);
        }

        foreach (bool criatura in new[] { false, true })
        {
            List<SceneObject> objs = criatura
                ? BlocosOrganicos.BaseCriaturaOrganica(Vector3.Zero)
                : BlocosOrganicos.BaseHumanaOrganica(Vector3.Zero);
            int totalTris = objs.Sum(o => o.Mesh.Triangles.Count);
            Assert.True(totalTris is > 100 and <= CharacterBuilder.MaxTriangles, $"Esperado <= {CharacterBuilder.MaxTriangles}, obteve {totalTris}");

            var problems = new List<string>();
            BakedCharacter baked = CharacterBuilder.Bake(objs, objs[0], problems);
            Assert.Empty(problems);
            Assert.NotNull(baked);
        }
    }

    [Fact]
    public void OperacoesDeEsculturaEEditarProporcionalFuncionamERegridemAoCancelar()
    {
        SceneMesh cubo = Primitives.Cube(1f);
        int trisAntes = cubo.Triangles.Count;
        var ed = new MeshEditState { ObjectId = Guid.NewGuid() };
        ed.SetMode(MeshSelectMode.Face, cubo);

        SceneMesh sub = ModelagemOrganica.SubdividirSuave(cubo, ed)!;
        Assert.NotNull(sub);
        Assert.True(sub.Triangles.Count > trisAntes);

        SceneMesh? suav = ModelagemOrganica.Suavizar(sub, ed, passos: 2);
        Assert.NotNull(suav);

        (Vector3 minAntes, Vector3 maxAntes) = suav!.Bounds();
        SceneMesh? inflado = ModelagemOrganica.Inflar(suav, ed, 0.08f);
        Assert.NotNull(inflado);
        (Vector3 minDepois, Vector3 maxDepois) = inflado!.Bounds();
        Assert.True((maxDepois - minDepois).Length() > (maxAntes - minAntes).Length());

        SceneMesh? abaulado = ModelagemOrganica.Abaular(inflado, ed, 0.25f);
        Assert.NotNull(abaulado);
        Assert.Equal(0, MeshOps.Check(abaulado!).Degenerate);

        // Pintura por vértice AO e cor
        Vector3 hit = abaulado.Positions[0];
        Assert.True(ModelagemOrganica.PintarVertices(abaulado, Matrix4x4.Identity, hit, 0.6f, new CorCanto(200, 120, 60), 0.8f, escurecerAo: true));
        Assert.Contains(abaulado.Triangles, t => t.Cores != null);

        // Edição proporcional + cancelamento
        var doc = new SceneDocument();
        SceneObject obj = doc.Add(sub, "Escultura");
        doc.SelectOnly(obj.Id);
        doc.EnterEditMode();
        doc.Edit!.SetMode(MeshSelectMode.Vertex, obj.Mesh);
        int vTop = Enumerable.Range(0, sub.Positions.Count).OrderBy(i => sub.Positions[i].Y).First();
        doc.Edit.Vertices.Add(vTop);
        Vector3[] origPos = [.. obj.Mesh.Positions];

        var cam = new OrbitCamera();
        var sess = new MeshTransformSession(doc, cam, 800, 600, TransformMode.Move, 400, 300) { ProportionalRadius = 2.0f };
        Assert.True(sess.HasTargets);
        sess.MouseMove(480, 260);
        Assert.Contains(Enumerable.Range(0, obj.Mesh.Positions.Count).Where(i => i != vTop),
            i => Vector3.DistanceSquared(obj.Mesh.Positions[i], origPos[i]) > 1e-6f);
        sess.Cancel();
        for (int i = 0; i < origPos.Length; i++)
            Assert.Equal(origPos[i], obj.Mesh.Positions[i]);
    }

    [Fact]
    public void SceneFilePreservaVertexColorsEPrefabPropagadoAtualizaCenas()
    {
        SceneMesh m = BlocosOrganicos.Criar("Cápsula");
        ModelagemOrganica.PintarVertices(m, Matrix4x4.Identity, m.Positions[0], 0.8f, new CorCanto(110, 210, 90), 0.7f, escurecerAo: false);
        var o = new SceneObject { Name = "Estatua", Mesh = m, PrefabSource = "Estatua" };
        string tempScene = Path.Combine(_project, "scenes", "_roundtrip_vcol.ps1scene.json");
        SceneFile.SaveObjects([o], tempScene);

        List<SceneObject> carregado = SceneFile.Load(tempScene);
        Assert.Single(carregado);
        Assert.Equal("Estatua", carregado[0].PrefabSource);
        int comCorOriginal = m.Triangles.Count(t => t.Cores != null);
        Assert.True(comCorOriginal > 0);
        Assert.Equal(m.Triangles.Count, carregado[0].Mesh.Triangles.Count(t => t.Cores != null));

        // Linked prefabs: duas cenas diferentes
        Assert.Null(Prefabs.Save(_project, "Estatua", [o]));
        List<SceneObject> inst1 = Prefabs.Instantiate(_project, "Estatua", new Vector3(1, 0, 2));
        List<SceneObject> inst2 = Prefabs.Instantiate(_project, "Estatua", new Vector3(-4, 0, 5));
        inst2[0].RotationDegrees = new Vector3(0, 90, 0);
        string cena1 = Path.Combine(_project, "scenes", "_prefab_a.ps1scene.json");
        string cena2 = Path.Combine(_project, "scenes", "_prefab_b.ps1scene.json");
        SceneFile.SaveObjects(inst1, cena1);
        SceneFile.SaveObjects(inst2, cena2);

        o.Mesh = Primitives.Cylinder(0.4f, 1.5f, 12);
        Assert.Null(Prefabs.Save(_project, "Estatua", [o]));
        var (cenasUp, objsUp) = Prefabs.PropagarParaProjeto(_project, "Estatua");
        Assert.True(cenasUp >= 2);
        Assert.True(objsUp >= 2);

        List<SceneObject> l1 = SceneFile.Load(cena1);
        List<SceneObject> l2 = SceneFile.Load(cena2);
        Assert.Equal(o.Mesh.Triangles.Count, l1[0].Mesh.Triangles.Count);
        Assert.Equal(new Vector3(1, 0, 2), l1[0].Position);
        Assert.Equal(new Vector3(-4, 0, 5), l2[0].Position);
        Assert.Equal(new Vector3(0, 90, 0), l2[0].RotationDegrees);
    }

    [Fact]
    public void CrtDiagnosticoUnificadoEFaltaIaFuncionam()
    {
        var r = new SoftRaster();
        r.Resize(32, 24);
        Array.Fill(r.Pixels, unchecked((int)0xFF80A0C0));
        r.ApplyCrtFilter();
        int evenPx = r.Pixels[2 * 32 + 10];
        int oddPx = r.Pixels[3 * 32 + 10];
        Assert.True(((oddPx >> 16) & 255) < ((evenPx >> 16) & 255));

        var sf = SoundsFile.LoadOrDefaults(_project);
        sf.Slots[GameSounds.Slots[0].Id].Sample = "ia:som_que_nao_existe.wav";
        sf.Save(_project);
        List<ItemDiagnosticoPs1> diag = Ps1DiagnosticoUnificado.Analisar(_project);
        Assert.Contains(diag, d => d.Categoria == "Sons" && d.Gravidade == GravidadeDiagnostico.Erro);

        var ef = new IaEfeitos(new IaFerramentas(Path.Combine(_root, "ia_vazio"), Path.Combine(_root, "workers_vazio")), new IaExecutorProcesso());
        List<string> falta = ef.Falta();
        Assert.NotEmpty(falta);
        Assert.DoesNotContain(falta, s => s.Contains("instalar_amd.sh", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void AuditoriaCompletaDeAbasEControlesDaEnginePs1()
    {
        var w = new MainWindow();
        w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(w.SndIaSemente);
        Assert.NotNull(w.SndIaPassos);
        Assert.NotNull(w.BtnVpCrt);
        Assert.NotNull(w.BtnVpAtivos);
        Assert.NotNull(w.BtnVpPlayFromHere);
        Assert.NotNull(w.VpAssetDrawer);
        Assert.NotNull(w.PreflightPanel);
        Assert.NotNull(w.PreflightList);

        w.AddOrganicBlock(BlocosOrganicos.Nomes[0]);
        w.AddOrganicBase(criatura: false);
        w.Viewport3D.FiltroCrt = true;
        w.Viewport3D.PinturaVerticeAtiva = true;
        w.VpAssetDrawer!.IsVisible = true;
        w.RefreshAssetDrawer();
        Assert.True(w.VpAssetDrawerItems!.Children.Count >= BlocosOrganicos.Nomes.Length + 2);

        List<ItemDiagnosticoPs1> diag = w.RunUnifiedPreflight();
        Assert.NotEmpty(diag);

        List<TabItem> abas = [.. w.TodasAsAbas()];
        Assert.True(abas.Count >= 18, $"Esperado >= 18 abas no Studio, encontrou {abas.Count}.");
        foreach (TabItem aba in abas)
        {
            MainWindow.AbrirAba(aba);
            Dispatcher.UIThread.RunJobs();
            Assert.True(ReferenceEquals(aba, w.AbaAtual), $"Esperado '{aba.Header}', mas AbaAtual='{w.AbaAtual?.Header}'");
        }

        w.Close();
    }

    [AvaloniaFact]
    public void CapturarEditor3dOrganicoHd()
    {
        var w = new MainWindow { Width = 1480, Height = 860 };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        string? shotDir = Environment.GetEnvironmentVariable("PS1_CAPTURE_3D_EDITOR_DIR");
        static void SaveHd(Window win, string? dir, string fileName)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            Directory.CreateDirectory(dir);
            for (int i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            const double scale = 1.3; // 1480x860 * 1.3 = 1924x1118 Full HD
            double bw = win.Bounds.Width > 0 ? win.Bounds.Width : win.Width;
            double bh = win.Bounds.Height > 0 ? win.Bounds.Height : win.Height;
            using var rtb = new RenderTargetBitmap(
                new PixelSize((int)Math.Round(bw * scale), (int)Math.Round(bh * scale)),
                new Avalonia.Vector(96.0 * scale, 96.0 * scale));
            rtb.Render(win);
            rtb.Save(Path.Combine(dir, fileName));
        }

        // Usa cena avulsa limpa (sem marcadores de sala) para destacar o Editor de Modelos 3D
        w.SwitchViewportRoom(null);
        w.Scene.ReplaceAll([]);

        // Adiciona Base Humana Orgânica (16 peças) e Base Criatura Quadrúpede Orgânica lado a lado
        w.Viewport3D.Camera.Target = new Vector3(-0.70f, 0f, 0f);
        SceneObject humano = w.AddOrganicBase(criatura: false);
        w.Viewport3D.Camera.Target = new Vector3(0.85f, 0f, 0f);
        SceneObject criatura = w.AddOrganicBase(criatura: true);
        Assert.NotNull(criatura);

        // Colapsa seções genéricas para deixar a seção "Editar malha" + paleta + deformação orgânica no topo
        if (w.VpSecaoCenaAbre != null) w.VpSecaoCenaAbre.IsChecked = false;
        if (w.VpSecaoObjetoAbre != null) w.VpSecaoObjetoAbre.IsChecked = false;

        // Captura 1: Modo Edição orgânica (humano + criatura, barra de modelagem orgânica e painel Editar malha)
        SceneObject? tronco = w.Scene.Objects.FirstOrDefault(o => o.Name == "Tronco" && o.ParentId == humano.Id);
        Assert.NotNull(tronco);
        w.Scene.SelectOnly(tronco!.Id);
        w.Viewport3D.Ps1Preview = false;
        w.Viewport3D.ToggleEditMode();
        w.Viewport3D.Camera.Target = new Vector3(0.08f, -0.78f, 0f);
        w.Viewport3D.Camera.Distance = 2.85f;
        w.Viewport3D.Camera.Yaw = 28f;
        w.Viewport3D.Camera.Pitch = -15f;
        w.VpMeshPanel?.BringIntoView();
        SaveHd(w, shotDir, "04_editor_3d_organico_hd.png");

        // Captura 2: 4 Vistas ortográficas/perspectiva + Linha do tempo / Pose / IK no personagem humano
        w.Viewport3D.ToggleEditMode();
        w.Scene.SelectOnly(humano.Id);
        w.AlternarQuatroVistas();
        w.Viewport3D.Camera.Target = new Vector3(-0.70f, -0.82f, 0f);
        w.Viewport3D.Camera.Distance = 2.35f;
        w.Viewport3D.Camera.Yaw = 32f;
        w.Viewport3D.Camera.Pitch = -16f;
        Assert.True(w.QuatroVistasLigada);
        SaveHd(w, shotDir, "05_editor_3d_4vistas_pose_hd.png");

        w.Close();
    }
}
