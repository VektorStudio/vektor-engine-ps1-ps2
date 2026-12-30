using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class MorphaOclusorEPoeiraTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public MorphaOclusorEPoeiraTests()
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
    public void TentaculoProceduralCadeiaAzuleAmarelaEMalhaRoundtrip()
    {
        TentaculoConfig cfg = TentaculoConfig.PresetAguaMorpha();
        TentaculoCadeia chain = TentaculoProcedural.AvaliarCadeia(cfg, 1.2f);
        Assert.Equal(cfg.Segmentos + 1, chain.Pontos.Length);
        Assert.False(chain.EhPosePreset[0]); // base movida proceduralmente (azul)
        Assert.True(chain.EhPosePreset[^1]); // ponta em pose/curl (amarela)

        foreach (TentaculoModo modo in Enum.GetValues<TentaculoModo>())
        {
            cfg.Modo = modo;
            SceneMesh mesh = TentaculoProcedural.ConstruirMalha(cfg, 0.7f, $"Tent_{modo}");
            Assert.True(mesh.Triangles.Count > 20);
            Assert.All(mesh.Positions, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)));
        }

        var obj = new SceneObject
        {
            Name = "TentMorpha",
            Kind = ObjectKind.Entity,
            Mesh = TentaculoProcedural.ConstruirMalha(cfg, 0.7f),
            Tentaculo = cfg,
        };
        string scenePath = Path.Combine(_project, "scenes", "_tent_test.ps1scene.json");
        SceneFile.SaveObjects([obj], scenePath);
        List<SceneObject> loaded = SceneFile.Load(scenePath);
        Assert.Single(loaded);
        Assert.NotNull(loaded[0].Tentaculo);
        Assert.Equal(cfg.PresetNome, loaded[0].Tentaculo!.PresetNome);
        Assert.Equal(cfg.Segmentos, loaded[0].Tentaculo!.Segmentos);
    }

    [Fact]
    public void OclusorPreRenderProjetaMascarasSemBloquearFisicaNemIrAoTmd()
    {
        var doc = new SceneDocument();
        SceneObject chao = doc.Add(Primitives.Plane(10f), "ChaoMercado", Vector3.Zero, ObjectKind.Scenery);
        chao.Collision = CollisionMode.SoChao;

        SceneObject oclusor = doc.Add(Primitives.Cube(1.4f), "PilarMercadoOclusor", new Vector3(0.4f, -1.0f, 0.5f), ObjectKind.Scenery);
        oclusor.Scale = new Vector3(1.1f, 2.0f, 1.0f);
        oclusor.Collision = CollisionMode.OclusorPreRender;

        SceneObject cam = doc.Add(Primitives.Create("Câmera"), "CamMercado", new Vector3(0f, -2.1f, -5.5f), ObjectKind.Camera);
        cam.RotationDegrees = CameraFixaOps.RotacaoParaOlhar(cam.Position, new Vector3(0f, -0.8f, 0.5f));
        cam.CameraFov = 50f;

        byte[] bg = new byte[320 * 240 * 4];
        Ps1FundoPreBuilder.SalvarPng320x240(bg, 320, 240, Path.Combine(_project, "assets", "fundos", "mercado.png"));
        cam.FundoImagem = "assets/fundos/mercado.png";

        // 1) Não vai para o TMD nem cria parede física de bloqueio
        Assert.Empty(doc.BakedMeshes(kind: ObjectKind.Scenery));
        List<ColliderBox> colliders = RoomCollision.AllColliders(doc.Objects, doc.WorldMatrix, [], _ => 0);
        Assert.DoesNotContain(colliders, c => c.Name == "PilarMercadoOclusor");

        // 2) Projeta exatamente na tela 320x240 como máscara de profundidade
        List<FundoMascaraDef> mascaras = Ps1FundoPreBuilder.ProjetarOclusores3DEmMascaras(doc, cam);
        Assert.NotEmpty(mascaras);
        Assert.All(mascaras, m =>
        {
            Assert.InRange(m.X, 0, 319);
            Assert.InRange(m.Y, 0, 239);
            Assert.True(m.W >= 2 && m.H >= 2);
            Assert.True(m.ProfundidadeMetros > 1f);
        });

        // 3) WorldBuilder mescla automaticamente os oclusores ao compilar o fundo pré-renderizado da sala
        SceneFile.Save(doc, Path.Combine(_project, "scenes", "sala_01.ps1scene.json"));
        WorldFile wf = new() { Title = "MercadoTeste", Rooms = [new WorldRoomDef { Id = 1, Name = "Mercado", Scene = "scenes/sala_01.ps1scene.json" }] };
        WorldBuildResult build = WorldBuilder.Build(_project, wf);
        Assert.DoesNotContain(build.Problems, p => p.Contains("PilarMercadoOclusor", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(_project, "assets", "fundos_tim", "B1C0L.tim")));
    }

    [Fact]
    public void Ps1PoeiraFlipbook8x32GeraQuadrosETiraPreview()
    {
        int[][] frames = Ps1PoeiraFlipbook.GerarQuadros32x32();
        Assert.Equal(8, frames.Length);
        Assert.All(frames, f => Assert.Equal(32 * 32, f.Length));

        // Quadro 0 é o mais denso; quadro 7 é o mais rarefeito
        long sum0 = Ps1PoeiraFlipbook.SomaOpacidadeQuadro(0);
        long sum1 = Ps1PoeiraFlipbook.SomaOpacidadeQuadro(1);
        long sum7 = Ps1PoeiraFlipbook.SomaOpacidadeQuadro(7);
        Assert.True(sum0 > sum1 && sum1 > sum7 && sum7 > 0);

        PoeiraFxConfig epona = PoeiraFxConfig.PresetEponaPoeira();
        Assert.Equal(1, epona.QuadroInicial); // pula quadro 0 denso
        Assert.Equal(7, epona.QuadroFinal);

        byte[] strip = Ps1PoeiraFlipbook.GerarTiraPreviewBgra(3, epona.QuadroInicial, 255, 42, 236, out int w, out int h);
        Assert.Equal(8 * 64, w);
        Assert.Equal(64 + 10, h);
        Assert.Equal(w * h * 4, strip.Length);

        string png = Path.Combine(_project, "assets", "textures", "poeira_test.png");
        Ps1PoeiraFlipbook.SalvarAtlasPng(png);
        Assert.True(File.Exists(png));
    }

    [AvaloniaFact]
    public void StudioMorphaOclusorPoeiraECapturasHd()
    {
        var w = new MainWindow { Width = 1480, Height = 860 };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(w.VpSecaoTentaculo);
        Assert.NotNull(w.VpTentPreset);
        Assert.NotNull(w.VpTentModo);
        Assert.NotNull(w.VpCamBgOpacity);
        Assert.NotNull(w.BtnCamProjectOccluders);
        Assert.NotNull(w.VpSecaoPoeiraFx);
        Assert.NotNull(w.VpPoeiraPreset);
        Assert.NotNull(w.VpPoeiraStripImage);
        Assert.NotNull(w.BtnVpPoeiraEmitir);

        static void PaintMesh(SceneMesh m, byte r, byte g, byte b)
        {
            for (int i = 0; i < m.Triangles.Count; i++)
                m.Triangles[i] = m.Triangles[i] with { R = r, G = g, B = b };
        }

        string? shotDir = Environment.GetEnvironmentVariable("PS1_CAPTURE_HD_DIR");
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

        if (w.VpSecaoCenaAbre != null) w.VpSecaoCenaAbre.IsChecked = false;
        if (w.VpSecaoObjetoAbre != null) w.VpSecaoObjetoAbre.IsChecked = false;

        // ---- CAPTURA 1: Morpha (Tentáculo Procedural Azul/Amarelo + Corpo + Painel editável)
        w.SwitchViewportRoom(w.WorldRooms[0].Id);
        w.Scene.ReplaceAll([]);
        SceneObject agua = w.Scene.Add(Primitives.Plane(10f), "AguaSalao", new Vector3(0f, 0f, 0f), ObjectKind.Scenery);
        agua.Collision = CollisionMode.SoChao;
        PaintMesh(agua.Mesh, 32, 108, 178);
        SceneObject blocoAlvo = w.Scene.Add(Primitives.Cube(1.3f), "PlataformaAlvo", new Vector3(2.1f, -0.35f, 0.4f), ObjectKind.Scenery);
        blocoAlvo.Collision = CollisionMode.Piso;
        PaintMesh(blocoAlvo.Mesh, 145, 155, 175);
        SceneObject nucleo = w.Scene.Add(BlocosOrganicos.Criar("Torso orgânico"), "NucleoMorpha", new Vector3(-0.15f, -0.45f, 0f), ObjectKind.Entity);
        nucleo.Scale = new Vector3(0.85f, 0.75f, 0.85f);
        PaintMesh(nucleo.Mesh, 58, 210, 250);
        SceneObject tent1 = w.AddTentaculo(TentaculoConfig.PresetAguaMorpha(), "TentaculoMorpha");
        tent1.Position = new Vector3(-0.05f, -0.35f, 0.0f);
        PaintMesh(tent1.Mesh, 68, 218, 255);
        w.Scene.SelectOnly(tent1.Id);
        w.Viewport3D.Camera.Target = new Vector3(0.95f, -0.95f, 0.1f);
        w.Viewport3D.Camera.Distance = 4.6f;
        w.Viewport3D.Camera.Yaw = 28f;
        w.Viewport3D.Camera.Pitch = -22f;
        w.Viewport3D.Ps1Preview = true;
        Assert.True(w.VpSecaoTentaculo!.IsVisible);
        w.VpRightPanel?.ScrollToHome();
        SaveHd(w, shotDir, "01_morpha_tentaculos_hd.png");

        // ---- CAPTURA 2: Mercado Pré-Renderizado com Fade de Painéis & Oclusores 3D Verdes
        w.Scene.ReplaceAll([]);
        SceneObject chao = w.Scene.Add(Primitives.Plane(12f), "ChaoMercado", Vector3.Zero, ObjectKind.Scenery);
        chao.Collision = CollisionMode.SoChao;
        PaintMesh(chao.Mesh, 118, 112, 102);
        SceneObject casaEsq = w.Scene.Add(Primitives.Cube(2.4f), "CasaMercadoEsq", new Vector3(-2.5f, -1.2f, 1.4f), ObjectKind.Scenery);
        casaEsq.Scale = new Vector3(1.0f, 1.0f, 1.6f);
        PaintMesh(casaEsq.Mesh, 195, 165, 130);
        SceneObject barracaDir = w.Scene.Add(Primitives.Cube(1.8f), "BarracaMercado", new Vector3(2.1f, -0.9f, 0.6f), ObjectKind.Scenery);
        barracaDir.Scale = new Vector3(1.1f, 1.0f, 1.0f);
        PaintMesh(barracaDir.Mesh, 205, 112, 74);
        SceneObject heroi = w.Scene.Add(BlocosOrganicos.Criar("Cápsula"), "PersonagemHeroi", new Vector3(0.25f, -0.8f, 1.45f), ObjectKind.Entity);
        heroi.Scale = new Vector3(0.65f, 0.9f, 0.65f);
        PaintMesh(heroi.Mesh, 72, 224, 96);

        // Adiciona câmera fixa, assa o fundo 320x240 do Mercado e cria os Oclusores 3D verdes na frente da foto
        w.Viewport3D.Camera.Target = new Vector3(0f, -0.95f, 0.8f);
        w.Viewport3D.Camera.Distance = 5.4f;
        w.Viewport3D.Camera.Yaw = 12f;
        w.Viewport3D.Camera.Pitch = -15f;
        SceneObject camMercado = w.AddGameCameraFromView();
        w.Scene.SelectOnly(camMercado.Id);
        Assert.NotNull(w.BakeFixedCameraBackdrop());

        SceneObject oclEsq = w.AddWalkmeshBlock("OclusorParedeEsq", CollisionMode.OclusorPreRender);
        oclEsq.Position = new Vector3(-2.1f, -1.0f, 0.45f);
        oclEsq.Scale = new Vector3(1.3f, 2.0f, 1.4f);
        SceneObject oclArcoCentro = w.AddWalkmeshBlock("OclusorArcoFrente", CollisionMode.OclusorPreRender);
        oclArcoCentro.Position = new Vector3(0.65f, -0.85f, -0.35f);
        oclArcoCentro.Scale = new Vector3(1.2f, 1.7f, 0.85f);

        w.Scene.SelectOnly(camMercado.Id);
        int projCount = w.ProjectOccludersToFixedCamera();
        Assert.True(projCount >= 2);
        w.ViewThroughGameCamera();
        w.SetFixedCameraBackdropOpacity(0.45f); // Faz fade dos painéis revelando os oclusores verdes (vídeo 2!)
        if (w.VpRightPanel != null) w.VpRightPanel.Offset = new Avalonia.Vector(0, 72);
        SaveHd(w, shotDir, "02_mercado_oclusor_prerender_hd.png");

        // ---- CAPTURA 3: Poeira 8x(32x32) Epona / Ocarina of Time + Tira dos 8 Quadros & Céu OoT
        w.Scene.ReplaceAll([]);
        w.Viewport3D.FundoCameraPixels = null;
        w.Viewport3D.FundoCameraOpacidade = 1f;
        w.Viewport3D.MascarasCameraAtiva = null;
        w.Viewport3D.TentaculoGuiaAtivo = null;
        w.ApplySkyPreset(1); // Campo Aberto OoT
        w.SetSkyPreviewHour(11.0f); // Céu azul OoT diurno nítido para contrastar com a poeira
        SceneObject campo = w.Scene.Add(Primitives.Plane(18f), "GramadoCampo", Vector3.Zero, ObjectKind.Scenery);
        PaintMesh(campo.Mesh, 62, 138, 56);
        SceneObject montaria = w.Scene.Add(BlocosOrganicos.Criar("Torso orgânico"), "Montaria", new Vector3(2.4f, -0.72f, -2.2f), ObjectKind.Entity);
        montaria.Scale = new Vector3(0.75f, 0.72f, 1.55f);
        PaintMesh(montaria.Mesh, 140, 76, 40);
        w.Scene.SelectOnly(campo.Id);
        w.Viewport3D.Camera.Target = new Vector3(2.1f, -0.75f, -2.1f);
        w.Viewport3D.Camera.Distance = 3.2f;
        w.Viewport3D.Camera.Yaw = 48f;
        w.Viewport3D.Camera.Pitch = -9f;
        w.ApplyPoeiraPreset(3); // Modo Debug Magenta igual ao vídeo 3 (quadros 1..7, pula quadro 0!)
        Assert.True(w.EmitPoeiraPreview(new Vector3(1.85f, -0.15f, -2.0f)) >= 5);
        Assert.True(w.EmitPoeiraPreview(new Vector3(1.65f, -0.12f, -2.3f)) >= 10);
        Dispatcher.UIThread.RunJobs();
        w.VpSecaoPoeiraFx!.BringIntoView();
        SaveHd(w, shotDir, "03_poeira_epona_8x32_hd.png");

        Assert.NotNull(w.Viewport3D.PoeiraParticulas);
    }

    [Fact]
    public void CodegenTentaculosVivosEOrdemRapidaDiscoFuncionam()
    {
        var tent = new RoomTentacleExport(
            0, -400, 0, 1800, -900, 500, 4200, 520, 260, 64, 440, 3400,
            16, 2, 1, 24, 70, 155, 255, 190, 235, 255);
        var preBg = new RoomPreBgExport("\\ASSETS\\FUNDOS\\BG1L.TIM;1", "\\ASSETS\\FUNDOS\\BG1R.TIM;1", 32, 36, 4096, 0, []);
        var camPre = new RoomPreBgExport("\\ASSETS\\FUNDOS\\BG2L.TIM;1", "\\ASSETS\\FUNDOS\\BG2R.TIM;1", 32, 36, 4096, 0, []);
        var camZone = new RoomCameraZoneExport(-1024, -1024, 1024, 1024, new GteMatrix([4096, 0, 0, 0, 4096, 0, 0, 0, 4096], [0, 0, 0]))
        {
            PreBg = camPre,
        };
        var room = new RoomGraphRoom(1, "SalaMorpha", "SALA001.TMD", "TEX.TIM", -4096, -2048, -4096, 4096, 0, 4096, 65536, 0, 2, 0)
        {
            TmdCdPath = "\\ASSETS\\MODELS\\SALA001.TMD;1",
            DefaultPreBg = preBg,
            CameraZones = [camZone],
            Textures = ["\\ASSETS\\TEXTURES\\TEX_AGUA.TIM;1"],
            Tentacles = [tent],
        };

        string code = WorldRoomsCodegen.GenerateDataSource("MorphaTest", [room], []);
        Assert.Contains("s_Room0_Tentacles", code);
        Assert.Contains("4200, 520, 260, 64, 440", code);
        Assert.Contains("1, 0, s_Room0_Tentacles", code);

        List<string> ordem = WorldRoomsCodegen.DiscOrder([room], [], 1);
        Assert.Equal("SYSTEM.CNF", ordem[0]);
        Assert.Equal("MAIN.EXE", ordem[1]);
        Assert.Equal("CDINDEX.BIN", ordem[2]);
        Assert.Equal("PARAM.BIN", ordem[3]);
        int iTmd = ordem.IndexOf("ASSETS/MODELS/SALA001.TMD");
        int iBgL = ordem.IndexOf("ASSETS/FUNDOS/BG1L.TIM");
        int iBgZ = ordem.IndexOf("ASSETS/FUNDOS/BG2L.TIM");
        int iTex = ordem.IndexOf("ASSETS/TEXTURES/TEX_AGUA.TIM");
        Assert.True(iTmd >= 4 && iBgL > iTmd && iBgZ > iBgL && iTex > iBgZ);
    }

    [AvaloniaFact]
    public void StudioBiosCardMostraTelaVektor32ParaOpenBios()
    {
        var w = new MainWindow { Width = 1200, Height = 720 };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        string? repo = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(repo) && !File.Exists(Path.Combine(repo, "tools", "openbios", "openbios.bin")))
            repo = Path.GetDirectoryName(repo);
        string openBiosPath = Path.Combine(repo ?? _root, "tools", "openbios", "openbios.bin");
        Assert.True(File.Exists(openBiosPath));
        BiosInfo info = BiosInfo.Identify(openBiosPath);
        Assert.Equal(BiosKind.OpenBios, info.Kind);

        w.UseBios(info);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Vektor 32", w.BiosTitleText);
        Assert.DoesNotContain("sem a tela da Sony", w.BiosTitleText);
    }
}
