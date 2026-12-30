using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class PortaisPreRenderECeuOotTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public PortaisPreRenderECeuOotTests()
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
    public void PortaisPreRenderECeuOotRoundtripECodegen()
    {
        var sky = WorldSkyDef.PresetCampoAbertoOot();
        sky.HoraInicial = 17.5f;
        sky.DuracaoDiaSegundos = 314f;
        sky.VelocidadeNuvens = 1.5f;

        var wf = new WorldFile
        {
            Title = "TemploECampo",
            Rooms =
            [
                new WorldRoomDef
                {
                    Id = 1,
                    Name = "TemploInterior",
                    Espaco = TipoEspacoSala.Fechado,
                    Ceu = sky,
                },
                new WorldRoomDef
                {
                    Id = 2,
                    Name = "EstradaCampo",
                    Espaco = TipoEspacoSala.Aberto,
                    Ceu = WorldSkyDef.PresetNoiteComLua(),
                },
            ],
            Portals =
            [
                new WorldPortalDef
                {
                    From = 1,
                    To = 2,
                    Transition = WorldPortalDef.TransitionPassagem,
                    TriggerMin = [-1f, -2f, 3f],
                    TriggerMax = [1f, 0f, 5f],
                    Spawn = [0f, 0f, 2f],
                    SpawnYaw = 90,
                    TargetCameraZone = 0,
                    Rotulo = "Estrada para o Campo",
                },
                new WorldPortalDef
                {
                    From = 2,
                    To = 1,
                    Transition = WorldPortalDef.TransitionCortePreRender,
                    TriggerMin = [-1f, -2f, -2f],
                    TriggerMax = [1f, 0f, 0f],
                    Spawn = [0f, 0f, 1.5f],
                    SpawnYaw = 180,
                    TargetCameraZone = -1,
                },
            ],
        };

        wf.Save(WorldFile.PathIn(_project));
        WorldFile loaded = WorldFile.Load(WorldFile.PathIn(_project));
        Assert.Equal(2, loaded.Portals.Count);
        Assert.Equal(WorldPortalDef.TransitionPassagem, loaded.Portals[0].Transition);
        Assert.True(loaded.Portals[0].EhAutomatico);
        Assert.Equal(90, loaded.Portals[0].SpawnYaw);
        Assert.Equal(0, loaded.Portals[0].TargetCameraZone);
        Assert.Equal("Estrada para o Campo", loaded.Portals[0].Rotulo);
        Assert.Equal(WorldPortalDef.TransitionCortePreRender, loaded.Portals[1].Transition);

        Assert.NotNull(loaded.Rooms[0].Ceu);
        Assert.True(loaded.Rooms[0].Ceu!.CicloDiaNoite);
        Assert.True(loaded.Rooms[0].Ceu!.SkyboxNuvens);
        Assert.True(loaded.Rooms[0].Ceu!.MostrarSolELua);
        Assert.True(loaded.Rooms[0].Ceu!.SincronizarLuzENeblina);
        Assert.Equal(314f, loaded.Rooms[0].Ceu!.DuracaoDiaSegundos);
        Assert.Equal(1.5f, loaded.Rooms[0].Ceu!.VelocidadeNuvens);

        string header = WorldRoomsCodegen.CanonicalHeader;
        Assert.Contains("#define ROOM_TRANSITION_PASSAGEM", header);
        Assert.Contains("#define ROOM_TRANSITION_CORTE_PRERENDER", header);
        Assert.Contains("spawn_yaw", header);
        Assert.Contains("target_cam_zone", header);
        Assert.Contains("sky_oot_flags", header);

        var r1 = new RoomGraphRoom(1, "Templo", "", "", -4096, -2048, -4096, 4096, 2048, 4096, 0, 0, 0, 0)
        {
            SkyOotFlags = sky.FlagsByte(),
            SkyOotCloudSpeed = WorldSkyDef.VelocidadeNuvensQ4(sky.VelocidadeNuvens),
            SkyOotStartTime = WorldSkyDef.HoraParaU16(sky.HoraInicial),
            SkyOotDaySecs = sky.DuracaoDiaU16(),
        };
        var l1 = new RoomGraphLink(1, 2, WorldPortalDef.TransitionPassagem)
        {
            SpawnYaw = WorldPortalDef.YawParaPs1(90),
            TargetCameraZone = 0,
        };
        string src = WorldRoomsCodegen.GenerateDataSource("Teste", [r1], [l1]);
        Assert.Contains(", 1024, 0 }", src); // 90 deg == 1024 PS1 units, target_cam_zone == 0
        Assert.Contains($", {sky.FlagsByte()}, {WorldSkyDef.VelocidadeNuvensQ4(sky.VelocidadeNuvens)}, {WorldSkyDef.HoraParaU16(sky.HoraInicial)}, {sky.DuracaoDiaU16()}, 0, 0, 0, NULL }}", src);
    }

    [Fact]
    public void WorldBuilderDetectaLoopEmPassagemAutomaticaEAceitaSalaPreRenderSemTmd()
    {
        // Prepara uma cena 100% pré-renderizada sem TMD (apenas walkmesh + câmera com imagem)
        var s1 = new SceneDocument();
        SceneObject piso1 = s1.Add(Primitives.Plane(8f), "PisoInv", Vector3.Zero, ObjectKind.Scenery);
        piso1.Collision = CollisionMode.SoChao;
        SceneObject cam1 = s1.Add(Primitives.Create("Câmera"), "Cam1", new Vector3(0, -2, -4), ObjectKind.Camera);
        byte[] dummyRgba = new byte[320 * 240 * 4];
        Ps1FundoPreBuilder.SalvarPng320x240(dummyRgba, 320, 240, Path.Combine(_project, "assets", "fundos", "sala1.png"));
        cam1.FundoImagem = "assets/fundos/sala1.png";
        SceneFile.Save(s1, Path.Combine(_project, "scenes", "sala_01.ps1scene.json"));

        var s2 = new SceneDocument();
        SceneObject piso2 = s2.Add(Primitives.Plane(8f), "PisoInv2", Vector3.Zero, ObjectKind.Scenery);
        piso2.Collision = CollisionMode.SoChao;
        SceneFile.Save(s2, Path.Combine(_project, "scenes", "sala_02.ps1scene.json"));

        var wf = new WorldFile
        {
            Title = "TesteAntiLoop",
            Rooms =
            [
                new WorldRoomDef { Id = 1, Name = "Sala1", Scene = "scenes/sala_01.ps1scene.json", Ceu = WorldSkyDef.PresetCampoAbertoOot() },
                new WorldRoomDef { Id = 2, Name = "Sala2", Scene = "scenes/sala_02.ps1scene.json" },
            ],
            Portals =
            [
                new WorldPortalDef
                {
                    From = 1,
                    To = 2,
                    Transition = WorldPortalDef.TransitionPassagem,
                    TriggerMin = [-1f, -2f, 2f],
                    TriggerMax = [1f, 0f, 4f],
                    Spawn = [0f, 0f, 0f], // CUIDADO: cai dentro do gatilho automático de volta da Sala 2!
                },
                new WorldPortalDef
                {
                    From = 2,
                    To = 1,
                    Transition = WorldPortalDef.TransitionCortePreRender,
                    TriggerMin = [-1f, -2f, -1f],
                    TriggerMax = [1f, 0f, 1f],
                    Spawn = [0f, 0f, -2f],
                },
            ],
        };
        WorldBuildResult resLoop = WorldBuilder.Build(_project, wf);
        Assert.Contains(resLoop.Problems, p => p.Contains("loop", StringComparison.OrdinalIgnoreCase));

        // Corrige o spawn para fora do gatilho da sala 2 -> não acusa mais erro de loop e gera o fundo da sala 1 mesmo sem TMD
        wf.Portals[0].Spawn = [0f, 0f, 2.5f];
        WorldBuildResult resOk = WorldBuilder.Build(_project, wf);
        Assert.DoesNotContain(resOk.Problems, p => p.Contains("loop", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(_project, "assets", "fundos_tim", "B1C0L.tim")));
    }

    [Fact]
    public void SkyCycleMathProduzQuatroPeriodosSolELuaOpostos()
    {
        SkySample dia = SkyCycleMath.Sample(12f);
        SkySample tarde = SkyCycleMath.Sample(16.5f);
        SkySample por = SkyCycleMath.Sample(17.8f);
        SkySample noite = SkyCycleMath.Sample(23f);
        SkySample amanhecer = SkyCycleMath.Sample(5.9f);

        Assert.Equal("Dia", dia.PeriodoNome);
        Assert.Equal(0f, dia.StarAlpha);
        Assert.True(dia.SunAlpha > 0.9f);
        Assert.True(dia.SunDirection.Y < -0.5f); // Sol alto no céu (PS1 -Y)
        Assert.True(dia.MoonDirection.Y > 0.5f); // Lua abaixo do horizonte

        Assert.Equal("Entardecer", tarde.PeriodoNome);
        Assert.InRange(tarde.EveningBlend, 0.2f, 0.8f);

        Assert.Equal("Pôr do sol", por.PeriodoNome);
        Assert.True(por.EveningBlend > 0.7f);
        Assert.True(por.Horizon.R > por.Horizon.B);

        Assert.Equal("Noite", noite.PeriodoNome);
        Assert.Equal(1f, noite.StarAlpha);
        Assert.True(noite.MoonAlpha > 0.8f);
        Assert.Equal(0f, noite.SunAlpha);

        Assert.Equal("Amanhecer", amanhecer.PeriodoNome);
    }

    [AvaloniaFact]
    public void StudioConectaSalasPreRenderESimulaCeuOotAoVivo()
    {
        var w = new MainWindow();
        w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(w.VpSkyPreset);
        Assert.NotNull(w.VpSkyCycleOn);
        Assert.NotNull(w.VpSkyCloudsOn);
        Assert.NotNull(w.VpSkySunMoonOn);
        Assert.NotNull(w.VpSkySyncLightOn);
        Assert.NotNull(w.VpSkyHourSlider);
        Assert.NotNull(w.VpSkyDaySeconds);
        Assert.NotNull(w.VpConnectTargetRoom);
        Assert.NotNull(w.VpConnectKind);
        Assert.NotNull(w.VpConnectBidirectional);
        Assert.NotNull(w.BtnVpConnectRoom);
        Assert.NotNull(w.VpPortalTipo);
        Assert.NotNull(w.VpPortalSpawnYaw);
        Assert.NotNull(w.VpPortalTargetCam);
        Assert.NotNull(w.BtnVpTestPortal);

        Assert.NotEmpty(w.WorldRooms);
        w.SwitchViewportRoom(w.WorldRooms[0].Id);
        Dispatcher.UIThread.RunJobs();

        int roomsBefore = w.WorldRooms.Count;
        var created = w.ConnectRoomFromViewport(null, WorldPortalDef.TransitionPassagem, bidirectional: true);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(created);
        Assert.Equal(roomsBefore + 1, w.WorldRooms.Count);
        Assert.NotNull(created!.Value.Reverse);
        Assert.Equal(WorldPortalDef.TransitionPassagem, created.Value.Forward.TransitionType);

        // Testa salto para a sala recém-criada pela câmera de chegada
        Assert.True(w.TestSelectedPortalArrival());
        Assert.Equal(created.Value.Forward.ToRoomId, w.ViewportRoomId);

        // Aplica céu OoT completo na nova sala e varia a hora para confirmar variação visual na prévia
        w.ApplySkyPreset(1);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(w.Viewport3D.SkyConfig);
        Assert.True(w.Viewport3D.SkyConfig!.CicloDiaNoite);

        w.SetSkyPreviewHour(10f);
        byte[] dayFrame = w.Viewport3D.CapturarPreviaRgba(80, 60);
        w.SetSkyPreviewHour(23f);
        byte[] nightFrame = w.Viewport3D.CapturarPreviaRgba(80, 60);

        Assert.Equal(80 * 60 * 4, dayFrame.Length);
        Assert.NotEqual(dayFrame[0..12], nightFrame[0..12]);

        WorldFile onDisk = WorldFile.Load(WorldFile.PathIn(_project));
        WorldRoomDef? savedDest = onDisk.Rooms.FirstOrDefault(r => r.Id == created.Value.Forward.ToRoomId);
        Assert.NotNull(savedDest?.Ceu);
        Assert.True(savedDest!.Ceu!.CicloDiaNoite);
        Assert.Contains(onDisk.Portals, p => p.From == created.Value.Forward.FromRoomId && p.To == created.Value.Forward.ToRoomId && p.Transition == WorldPortalDef.TransitionPassagem);
    }
}
