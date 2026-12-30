using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Regra de peso do PS1 conferida contra o jogo de verdade: a sala 1 do projeto, no emulador (PERF/PERFPARTS do
/// quadro 240), carrega 474 triângulos, desenha 167 pela câmera do jogo e gasta 272 das 263 linhas do quadro com o
/// jogador, o cão e o corvo. A regra tem de chegar perto disso só olhando a cena.
/// </summary>
public class Ps1BudgetTests
{
    private static string Project => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "projects", "MeuJogoPS1"));

    private static (SceneDocument Doc, int H) Room1()
    {
        WorldFile world = WorldFile.Load(WorldFile.PathIn(Project));
        WorldRoomDef r = world.Rooms.Single(x => x.Id == 1);
        var doc = new SceneDocument();
        doc.ReplaceAll(SceneFile.Load(Path.Combine(Project, r.Scene.Replace('/', Path.DirectorySeparatorChar))));
        Ps1AtmospherePresets.Preset? atmo = Ps1AtmospherePresets.All.FirstOrDefault(p => p.Id == r.Atmosphere);
        return (doc, atmo != null ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH);
    }

    [Fact]
    public void Room1MatchesWhatTheGameMeasured()
    {
        var (doc, h) = Room1();
        BudgetInput input = Ps1Budget.FromScene(doc, h, playerTriangles: 204, Ps1Engine.Core.Textures.TexturePlan.Build(Project));
        Assert.Equal(656, input.RoomTriangles.Count);              // RoomRender_LoadedTriangles no emulador (ROOMDRAW "de 656": sala com texturas + a mesa)
        Assert.Equal(2, input.Enemies);                              // cão e corvo
        Assert.Equal(204 + 252 + 132, input.Characters.Sum(c => c.Triangles));
        var (flat, tex) = Ps1Budget.VisibleSplit(input.RoomTriangles, input.RoomTextured, input.GameCamera, h);
        Assert.InRange(flat + tex, 189 * 85 / 100, 189 * 115 / 100); // o jogo desenhou 189 com a mesa (PERF, quadro 180)
        Assert.InRange(tex, 177 * 85 / 100, 177 * 115 / 100);
        int lines = Ps1Budget.EstimateLines(flat, input.Characters.Sum(c => c.Triangles), tex);
        Assert.InRange(lines, 248 - 25, 248 + 25);                  // o jogo gastou 248 linhas com a mesa (PERF do quadro 240)
        List<BudgetRule> rules = Ps1Budget.Evaluate(input);
        BudgetRule cpu = rules.Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal));
        Assert.Equal(BudgetLevel.Aviso, cpu.Level); // o jogo mediu 248 de 263: passa da folga (236), ainda cabe num quadro
        Assert.Contains($"~{lines} linhas: {flat + tex} tri da sala na tela ({tex} com textura)", cpu.Value, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "regra_ps1_sala1.txt"), $"visiveis={flat + tex} textura={tex} linhas={lines}");
    }

    /// <summary>
    /// GPU (DT-80): a conta do Studio (pixels cobertos pela sala 1 da CasaFechada, pela câmera dela) contra o GPUTEST
    /// do DuckStation em cada resolução (linhas do DrawOTag ao fim do DrawSync, só o cenário).
    /// </summary>
    [Theory]
    [InlineData(256, 240, 56)]
    [InlineData(320, 240, 63)]
    [InlineData(368, 240, 68)]
    [InlineData(512, 240, 84)]
    [InlineData(640, 240, 99)]
    [InlineData(512, 480, 141)]
    [InlineData(640, 480, 170)]
    public void GpuMatchesWhatTheEmulatorMeasured(int w, int hh, int measured)
    {
        string casa = Path.GetFullPath(Path.Combine(Project, "..", "CasaFechada"));
        WorldFile world = WorldFile.Load(WorldFile.PathIn(casa));
        WorldRoomDef r = world.Rooms.Single(x => x.Id == 1);
        var doc = new SceneDocument();
        doc.ReplaceAll(SceneFile.Load(Path.Combine(casa, r.Scene.Replace('/', Path.DirectorySeparatorChar))));
        Ps1AtmospherePresets.Preset? atmo = Ps1AtmospherePresets.ForRoom(r.Atmosphere, r.FogNear, r.FogFar);
        int h = atmo != null ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH;
        BudgetInput input = Ps1Budget.FromScene(doc, h, 0, Ps1Engine.Core.Textures.TexturePlan.Build(casa));
        float fog = atmo is { HasFog: true } ? atmo.FarZ / (float)Ps1AtmospherePresets.UnitsPerMeter : 0;
        var (flat, tex, n) = Ps1Budget.CoveredPixels(input.RoomTriangles, input.RoomTextured, input.GameCamera, h, fog);
        int est = Ps1Budget.EstimateGpuLines(flat, tex, n, w, hh);
        File.AppendAllText(Path.Combine(Path.GetTempPath(), "regra_gpu.txt"), $"{w}x{hh} medido={measured} conta={est} tri={n} liso={flat:0} textura={tex:0}" + Environment.NewLine);
        Assert.InRange(est, measured * 85 / 100, measured * 115 / 100);
    }

    /// <summary>A conta calibrada na CasaFechada numa sala que não entrou na calibração: a sala 1 do MeuJogoPS1 (GPUTEST: 53 linhas, 189 tri).</summary>
    [Fact]
    public void GpuEstimateHoldsInAnotherRoom()
    {
        var (doc, h) = Room1();
        BudgetInput input = Ps1Budget.FromScene(doc, h, playerTriangles: 204, Ps1Engine.Core.Textures.TexturePlan.Build(Project));
        var (flat, tex, n) = Ps1Budget.CoveredPixels(input.RoomTriangles, input.RoomTextured, input.GameCamera, h);
        int est = Ps1Budget.EstimateGpuLines(flat, tex, n);
        File.AppendAllText(Path.Combine(Path.GetTempPath(), "regra_gpu.txt"), $"MeuJogoPS1 sala 1 medido=53 conta={est} tri={n}" + Environment.NewLine);
        // aqui a conta erra para cima (~19%: o Studio vê 213 tri e o jogo desenhou 189); o que a regra não pode é dizer
        // menos do que o jogo gasta
        Assert.InRange(est, 53, 53 * 125 / 100);
    }

    [Fact]
    public void LevelsFollowTheLimits()
    {
        var input = new BudgetInput { ProjectionH = 256 };
        Assert.All(Ps1Budget.Evaluate(input), r => Assert.Equal(BudgetLevel.Ok, r.Level));
        // 9 personagens grandes: excesso de inimigos e de triângulos por personagem
        for (int i = 0; i < 9; i++) input.Characters.Add(($"Monstro {i}", 1600));
        input.Enemies = 9;
        input.VramTextureBytes = Ps1Budget.VramTextureAreaBytes + 1;
        input.SoundBytes = Ps1Budget.SoundAreaBytes + 1;
        input.RamBytes = Ps1Budget.RamBytesTotal;
        List<BudgetRule> rules = Ps1Budget.Evaluate(input);
        Assert.Equal(BudgetLevel.Excesso, rules.Single(r => r.Name == "Personagens").Level);
        Assert.Equal(BudgetLevel.Excesso, rules.Single(r => r.Name.StartsWith("Texturas", StringComparison.Ordinal)).Level);
        Assert.Equal(BudgetLevel.Excesso, rules.Single(r => r.Name.StartsWith("Sons", StringComparison.Ordinal)).Level);
        Assert.Equal(BudgetLevel.Aviso, rules.Single(r => r.Name.StartsWith("Memória", StringComparison.Ordinal)).Level);
        Assert.Equal(BudgetLevel.Excesso, rules.Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal)).Level); // 9 × 1600 tri
        Assert.Equal(BudgetLevel.Excesso, Ps1Budget.Worst(rules));
        Assert.Equal(Ps1Budget.BaseLines + Ps1Budget.HudLines, Ps1Budget.EstimateLines(0, 0));
    }

    /// <summary>QH5 (12/11/2026): o processador no FPS do jogo. A 30 o quadro tem 526 linhas (a regra 16) e o aviso vai até a
    /// queda permitida de 26 por segundo (606); a 60, como antes (263, aviso até cair para 30).</summary>
    [Theory]
    [InlineData(1943, 60, BudgetLevel.Aviso)]   // ~400 linhas
    [InlineData(1943, 30, BudgetLevel.Ok)]
    [InlineData(2740, 60, BudgetLevel.Excesso)] // ~560 linhas
    [InlineData(2740, 30, BudgetLevel.Aviso)]
    [InlineData(3438, 30, BudgetLevel.Excesso)] // ~700 linhas
    public void OProcessadorSegueOFpsDoJogo(int trisPersonagem, int fps, BudgetLevel esperado)
    {
        var input = new BudgetInput { ProjectionH = 256, FramesPerSecond = fps };
        input.Characters.Add(("Teste", trisPersonagem));
        BudgetRule cpu = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal));
        Assert.Equal(esperado, cpu.Level);
        Assert.Contains(fps == 30 ? "526 linhas = 30 quadros/s" : "263 linhas = 60 quadros/s", cpu.Limit, StringComparison.Ordinal);
        Assert.Equal(526, Ps1Budget.FrameLines(30));
        Assert.Equal(606, Ps1Budget.WarnLines(30)); // 526 × 30 / 26 = 606,9
    }

    [Fact]
    public void RamComesFromTheLinkerMap()
    {
        string dir = Path.Combine(Path.GetTempPath(), "proj_ram_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "build"));
        try
        {
            Assert.Null(Ps1Budget.RamFromMap(dir));
            File.WriteAllText(Path.Combine(dir, "build", "output.map"), "                0x8017cbc0                        _bss_end = .\n");
            Assert.Equal(0x17cbc0, Ps1Budget.RamFromMap(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>
    /// DT-406: a sala com a câmera que segue. A vista do jogo é a pior de vários lugares do jogador (o olho atrás e
    /// acima, olhando a cabeça adiante); a câmera fixa da cena não conta mais nessa sala.
    /// </summary>
    [Fact]
    public void FollowCameraUsesTheWorstPlayerSpot()
    {
        List<System.Numerics.Matrix4x4> views = Ps1Budget.FollowViews(3, 2, new(-4, -2, -10), new(4, 0, 10));
        Assert.Equal(6 * 7 * 4, views.Count); // 7 m de largura útil: 6 pontos; 19 m: 7 (o máximo); 4 lados
        // o primeiro: o jogador em (-3.5, 0, -9.5) olhando +X; o olho 3 m atrás e 2 m acima (Y para baixo)
        System.Numerics.Matrix4x4 v0 = views[0];
        Assert.Equal(new System.Numerics.Vector3(-6.5f, -2, -9.5f), v0.Translation);
        System.Numerics.Matrix4x4 view = WorldBuilder.ViewFromCamera(v0);
        System.Numerics.Vector3 head = System.Numerics.Vector3.Transform(new(-3.5f + 0.6f, -1.3f, -9.5f), view);
        Assert.True(MathF.Abs(head.X) < 1e-3f && MathF.Abs(head.Y) < 1e-3f && head.Z > 3, $"a cabeça no meio da tela: {head}");

        var (doc, h) = Room1();
        BudgetInput fixa = Ps1Budget.FromScene(doc, h, playerTriangles: 204);
        BudgetInput segue = Ps1Budget.FromScene(doc, h, playerTriangles: 204);
        WorldRoomDef r = WorldFile.Load(WorldFile.PathIn(Project)).Rooms.Single(x => x.Id == 1);
        segue.FollowCamera = [3, 2];
        segue.WalkBounds = (new(r.BoundsMin[0], r.BoundsMin[1], r.BoundsMin[2]), new(r.BoundsMax[0], r.BoundsMax[1], r.BoundsMax[2]));
        BudgetRule cpuFixa = Ps1Budget.Evaluate(fixa).Single(x => x.Name.StartsWith("Processador", StringComparison.Ordinal));
        BudgetRule cpuSegue = Ps1Budget.Evaluate(segue).Single(x => x.Name.StartsWith("Processador", StringComparison.Ordinal));
        Assert.DoesNotContain("câmera que segue", cpuFixa.Value, StringComparison.Ordinal);
        Assert.Contains("câmera que segue: o pior de", cpuSegue.Value, StringComparison.Ordinal);
        // o pior lugar vê pelo menos tanto quanto qualquer um dos lugares
        int pior = Ps1Budget.FollowViews(3, 2, segue.WalkBounds.Value.Min, segue.WalkBounds.Value.Max)
            .Max(v => Ps1Budget.VisibleFromCamera(segue.RoomTriangles, v, h));
        Assert.True(pior > 0);
        Assert.Contains("linhas: ", cpuSegue.Value, StringComparison.Ordinal);
        // distância fora do permitido (1 a 12 m): volta à câmera fixa
        segue.FollowCamera = [20, 2];
        Assert.Equal(cpuFixa.Value, Ps1Budget.Evaluate(segue).Single(x => x.Name.StartsWith("Processador", StringComparison.Ordinal)).Value);
    }
}
