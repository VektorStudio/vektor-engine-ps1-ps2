using System.Buffers.Binary;
using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class FundoPreRenderizadoECameraFixaTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public FundoPreRenderizadoECameraFixaTests()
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
    public void CameraFixaOpsMathERoundtripDeCena()
    {
        Vector3 pos = new(3f, -2.5f, -5f);
        Vector3 target = new(-1.5f, -0.5f, 2f);
        Vector3 rot = CameraFixaOps.RotacaoParaOlhar(pos, target);

        var cam = new SceneObject
        {
            Name = "CamPatio",
            Kind = ObjectKind.Camera,
            Mesh = Primitives.Create("Câmera"),
            Position = pos,
            RotationDegrees = rot,
            CameraFov = 42.5f,
            FundoImagem = "assets/fundos/patio.png",
            FundoBpp = 1,
            Gatilho = [-4f, -4f, 4f, 4f],
            FundoMascaras = [new FundoMascaraDef(40, 30, 64, 120, 3.8f, "Arvore")],
        };

        Vector3 fwd = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, cam.LocalMatrix));
        Vector3 expectedDir = Vector3.Normalize(target - pos);
        Assert.True(Vector3.Distance(fwd, expectedDir) < 0.002f);

        Vector3 computedTarget = CameraFixaOps.AlvoDaCamera(cam, Vector3.Distance(pos, target));
        Assert.True(Vector3.Distance(computedTarget, target) < 0.01f);

        Vector3[] corners = CameraFixaOps.CantosFrustum(pos, fwd, -Vector3.UnitY, cam.CameraFov!.Value, 4f / 3f, 2.2f);
        Assert.Equal(4, corners.Length);
        Assert.All(corners, c => Assert.True(float.IsFinite(c.X) && float.IsFinite(c.Y) && float.IsFinite(c.Z)));

        string scenePath = Path.Combine(_project, "scenes", "_cam_prerender.ps1scene.json");
        SceneFile.SaveObjects([cam], scenePath);
        List<SceneObject> loaded = SceneFile.Load(scenePath);
        Assert.Single(loaded);
        Assert.Equal(42.5f, loaded[0].CameraFov);
        Assert.Equal("assets/fundos/patio.png", loaded[0].FundoImagem);
        Assert.Equal((byte)1, loaded[0].FundoBpp);
        Assert.NotNull(loaded[0].FundoMascaras);
        Assert.Single(loaded[0].FundoMascaras!);
        Assert.Equal(3.8f, loaded[0].FundoMascaras![0].ProfundidadeMetros);
    }

    [Fact]
    public void Ps1FundoPreBuilderCompila8BitE15BitComMascarasEStager()
    {
        var rgba = new byte[320 * 240 * 4];
        for (int y = 0; y < 240; y++)
        {
            for (int x = 0; x < 320; x++)
            {
                int o = (y * 320 + x) * 4;
                rgba[o] = (byte)(x * 255 / 320);
                rgba[o + 1] = (byte)(y * 255 / 240);
                rgba[o + 2] = 140;
                rgba[o + 3] = 255;
            }
        }
        string pngRel = "assets/fundos/templo_01.png";
        string pngFull = Path.Combine(_project, pngRel.Replace('/', Path.DirectorySeparatorChar));
        Ps1FundoPreBuilder.SalvarPng320x240(rgba, 320, 240, pngFull);
        Assert.True(File.Exists(pngFull));
        var decoded = Ps1FundoPreBuilder.LerImagemArgb(pngFull);
        Assert.NotNull(decoded);
        Assert.Equal(320 * 240, decoded!.Value.Pixels.Length);

        var masks = new List<FundoMascaraDef>
        {
            new(20, 30, 50, 90, 3.0f),
            new(240, 40, 36, 80, 5.5f), // atravessa a borda x=256 (gera recorte na tira esquerda + tira direita)
        };
        RoomPreBgExport? exp8 = Ps1FundoPreBuilder.CompilarFundo(_project, 1, 0, pngRel, bpp: 0, masks);
        Assert.NotNull(exp8);
        Assert.Equal((byte)0, exp8!.Is15Bit);
        Assert.Equal(3, exp8.Masks.Count);
        Assert.Equal(Ps1FundoPreBuilder.OtSlotDeMetros(3.0f), exp8.Masks[0].Otz);
        Assert.Equal(Ps1FundoPreBuilder.GetTPage(1, 0, Ps1FundoPreBuilder.VramLeftX8, Ps1FundoPreBuilder.VramBgY), exp8.TpageLeft);
        Assert.Equal(Ps1FundoPreBuilder.GetTPage(1, 0, Ps1FundoPreBuilder.VramRightX8, Ps1FundoPreBuilder.VramBgY), exp8.TpageRight);
        Assert.True(exp8.Clut != 0);

        byte[] leftTim = File.ReadAllBytes(Path.Combine(_project, "assets", "fundos_tim", "B1C0L.tim"));
        Assert.Equal(0x10u, BinaryPrimitives.ReadUInt32LittleEndian(leftTim.AsSpan(0, 4)));
        Assert.Equal(0x09u, BinaryPrimitives.ReadUInt32LittleEndian(leftTim.AsSpan(4, 4)));

        RoomPreBgExport? exp15 = Ps1FundoPreBuilder.CompilarFundo(_project, 1, 1, pngRel, bpp: 1, masks);
        Assert.NotNull(exp15);
        Assert.Equal((byte)1, exp15!.Is15Bit);
        Assert.Equal((ushort)0, exp15.Clut);
        byte[] left15 = File.ReadAllBytes(Path.Combine(_project, "assets", "fundos_tim", "B1C1L.tim"));
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(left15.AsSpan(4, 4)));

        AssetStageResult staged = AssetCdStager.Stage(_project);
        Assert.True(staged.Success, string.Join("; ", staged.Errors));
        Assert.Contains(staged.Staged, s => s.CdPath.Contains("FUNDOS", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ModosDeColisaoInvisiveisEEscadasQuedasNaoEntramNoTmd()
    {
        var doc = new SceneDocument();
        SceneObject vis = doc.Add(Primitives.Cube(1f), "EstatuaVisivel", new Vector3(0, 0, 0), ObjectKind.Scenery);
        vis.Collision = CollisionMode.Solido;

        SceneObject chao = doc.Add(Primitives.Plane(4f), "PisoInv", Vector3.Zero, ObjectKind.Scenery);
        chao.Collision = CollisionMode.SoChao;

        SceneObject rampa = doc.Add(Props.Create("Rampa"), "EscadaInv", new Vector3(3, 0, 0), ObjectKind.Scenery);
        rampa.Collision = CollisionMode.EscadaRampaInvisivel;

        SceneObject muro = doc.Add(Primitives.Cube(1f), "MuroInv", new Vector3(-3, 0, 0), ObjectKind.Scenery);
        muro.Scale = new Vector3(0.4f, 2f, 3f);
        muro.Collision = CollisionMode.ImpedimentoInvisivel;

        SceneObject queda = doc.Add(Primitives.Cube(1f), "AbismoInv", new Vector3(0, 0, 4), ObjectKind.Scenery);
        queda.Scale = new Vector3(2f, 0.2f, 2f);
        queda.Collision = CollisionMode.ZonaQueda;

        List<SceneMesh> baked = [.. doc.BakedMeshes(kind: ObjectKind.Scenery)];
        Assert.Single(baked);
        Assert.Equal("EstatuaVisivel", baked[0].Name);

        List<ColliderBox> all = RoomCollision.AllColliders(doc.Objects, doc.WorldMatrix, [], _ => 0);
        Assert.Contains(all, b => b.Name == "PisoInv" && b.Walk);
        Assert.Contains(all, b => b.Name == "EscadaInv" && b.Walk && b.Rampa != 0);
        Assert.Contains(all, b => b.Name == "MuroInv" && !b.Walk);
        Assert.Contains(all, b => b.Name == "AbismoInv" && b.Walk && b.ItemId == RoomCollision.ColliderQueda);
    }

    [Fact]
    public void FisicaPorSalaParametrosEspacoECodegenPreRender()
    {
        var wf = new WorldFile
        {
            Title = "TestePreRender",
            Rooms =
            [
                new WorldRoomDef
                {
                    Id = 1,
                    Name = "PatioExterno",
                    Espaco = TipoEspacoSala.Aberto,
                    PermitirPulo = false,
                    ImpedirQuedaBorda = true,
                    AlturaDanoQueda = 2.5f,
                },
            ],
        };
        wf.Save(WorldFile.PathIn(_project));
        WorldFile reloaded = WorldFile.Load(WorldFile.PathIn(_project));
        Assert.Equal(TipoEspacoSala.Aberto, reloaded.Rooms[0].Espaco);
        Assert.False(reloaded.Rooms[0].PermitirPulo);
        Assert.True(reloaded.Rooms[0].ImpedirQuedaBorda);
        Assert.Equal(2.5f, reloaded.Rooms[0].AlturaDanoQueda);

        var par = new ParametrosDoJogo(ps2: false);
        par.AplicarRegrasDeSalas(reloaded);
        byte[] bin = par.Compilar(["1"]);
        var (ps2, _, salas) = ParametrosDoJogo.Ler(bin);
        Assert.False(ps2);
        Assert.Single(salas);
        Assert.Equal(0, salas[0].Valores[7]);
        Assert.Equal(1, salas[0].Valores[8]);
        Assert.Equal(2560, salas[0].Valores[9]);

        var preBg = new RoomPreBgExport(@"\ASSETS\FUNDOS\B1C0L.TIM;1", @"\ASSETS\FUNDOS\B1C0R.TIM;1", 0x008D, 0x008F, 0x7C00, 0,
            [new RoomBgMaskExport(10, 20, 40, 80, 768, 10, 20, 0x008D, 0x7C00)]);
        var roomWithBg = new RoomGraphRoom(
            1, "Patio", "", "",
            -2048, -1024, -2048,
            2048, 1024, 2048,
            0, 0, 0, 0)
        {
            TmdCdPath = null,
            DefaultPreBg = preBg,
            CameraZones =
            [
                new RoomCameraZoneExport(-1024, -1024, 1024, 1024,
                    new GteMatrix([4096, 0, 0, 0, 4096, 0, 0, 0, 4096], [0, 0, 0]))
                { PreBg = preBg },
            ],
        };
        string header = WorldRoomsCodegen.CanonicalHeader;
        Assert.Contains("typedef struct RoomPreBg", header);
        Assert.Contains("typedef struct RoomBgMask", header);
        string src = WorldRoomsCodegen.GenerateDataSource("JogoTeste", [roomWithBg], []);
        Assert.Contains("static const RoomPreBg s_Room0_PreBg", src);
        Assert.Contains("static const RoomBgMask s_Room0_PreBg_Masks[1]", src);
        Assert.Contains("&s_Room0_PreBg", src);
        Assert.Contains("&s_Room0_CamZone0_PreBg", src);
    }

    [AvaloniaFact]
    public void StudioCameraFixaRaioXWalkmeshEFisicaPorSala()
    {
        var w = new MainWindow();
        w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(w.BtnVpRaioXPreRender);
        Assert.NotNull(w.VpSecaoCameraFixa);
        Assert.NotNull(w.VpRoomSpaceType);
        Assert.NotNull(w.VpRoomAllowJump);
        Assert.NotNull(w.VpRoomLedgeGuard);
        Assert.NotNull(w.VpRoomFallDamageM);
        Assert.NotNull(w.BtnDrawerPreRender);

        SceneObject cam = w.AddGameCameraFromView();
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.VpSecaoCameraFixa!.IsVisible);

        Assert.True(w.MoveFixedCameraToCurrentView());
        Assert.True(w.AimFixedCameraAt(new Vector3(2f, -0.5f, 3f)));
        Assert.NotNull(w.BakeFixedCameraBackdrop());
        Assert.True(w.AddFixedCameraMask(50, 40, 60, 100, 3.5f));

        w.Viewport3D.ModoRaioXPreRender = true;
        w.VpAssetDrawer!.IsVisible = true;
        w.RefreshAssetDrawer();

        w.AddWalkmeshBlock("Chao", CollisionMode.SoChao);
        w.AddWalkmeshBlock("Escada", CollisionMode.EscadaRampaInvisivel);
        w.AddWalkmeshBlock("Muro", CollisionMode.ImpedimentoInvisivel);
        w.AddWalkmeshBlock("Queda", CollisionMode.ZonaQueda);
        w.AddWalkmeshBlock("Est3D", CollisionMode.Solido, ObjectKind.Entity);

        w.SetRoomSpaceType(TipoEspacoSala.Aberto);
        w.SetRoomJumpAllowed(false);
        w.SetRoomLedgeGuard(true);
        w.SetRoomSpaceType(TipoEspacoSala.Fechado);
        Dispatcher.UIThread.RunJobs();

        w.Close();
    }
}
