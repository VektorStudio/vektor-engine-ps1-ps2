using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Luzes pontuais (postes): a conta inteira (a mesma do room_render.c) contra a fórmula em números reais, os limites
/// (até 4 por sala, alcance de 0,5 a 16 m), a rua de exemplo (10 m, postes de 2 m) e o painel do Studio.
/// </summary>
public class PointLightTests
{
    private static readonly PointLightExport Lamp = PointLightExport.From(new PointLightDef { Position = [0, -2, 0], Radius = 4, Color = [100, 100, 100] });
    private static readonly short[] Up = [0, -4096, 0];
    private static readonly int[] CentroidMax = [32766, 32766, -32768];

    [Fact]
    public void AttenuationFollowsTheSmoothFalloffWithoutSqrt()
    {
        // embaixo do poste (2 m), a 1, 2, 3 m de lado: (1 - d²/r²)², d² = 4 + x²
        foreach (float x in new[] { 0f, 1f, 2f, 3f })
        {
            int a = PointLightMath.Attenuation(Lamp, [(int)(x * 1024), 0, 0], Up);
            float d2 = 4 + x * x, want = MathF.Pow(1 - d2 / 16f, 2) * 4096;
            Assert.InRange(a, want - 40, want + 40); // erro < 1%
        }
        Assert.Equal(4096, PointLightMath.Attenuation(Lamp, [0, -2048, 0], null));          // em cima da luz
        Assert.Equal(0, PointLightMath.Attenuation(Lamp, [4 * 1024, 0, 0], Up));            // fora do alcance
        Assert.Equal(0, PointLightMath.Attenuation(Lamp, [0, 0, 0], [0, 4096, 0]));          // face de costas (para baixo)
        Assert.Equal(0, PointLightMath.Attenuation(Lamp, [30000, 0, -30000], Up));           // longe: corta antes de elevar ao quadrado
    }

    [Fact]
    public void NoOverflowAtTheLimits()
    {
        // alcance máximo (16 m), posição no limite (31 m): d² e o 1/r² cabem em 32 bits
        var big = PointLightExport.From(new PointLightDef { Position = [31, -16, 31], Radius = 16, Color = [200, 200, 200] });
        Assert.Equal(268435456u / (16384u * 16384u >> 10), PointLightMath.InvR2(16384));
        int a = PointLightMath.Attenuation(big, [31 * 1024 - 16000, -16 * 1024, 31 * 1024], null);
        Assert.InRange(a, 0, 4096);
        int[] c = PointLightMath.Centroid([32767, 32767, -32768], [32767, 32767, -32768], [32767, 32767, -32768]);
        Assert.Equal(CentroidMax, c); // soma × 21845 >> 16 sem estourar (≈ /3)
    }

    [Fact]
    public void ShadeMatchesTheGameFormulaAndAddsToTheRoomLight()
    {
        var light = new WorldLightDef { Color = [30, 38, 60], Ambient = [18, 20, 32] };
        // chão longe de luz: só a luz da sala
        var far = light.ShadeScenery(200, 200, 200, new(-0.3f, 0, 10), new(0.6f, 0, 10.3f), new(-0.3f, 0, 10.3f));
        light.Points.Add(new PointLightDef { Position = [0, -2, 10], Radius = 4, Color = [90, 75, 40] });
        var lit = light.ShadeScenery(200, 200, 200, new(-0.3f, 0, 10), new(0.6f, 0, 10.3f), new(-0.3f, 0, 10.3f));
        Assert.True(lit.R > far.R + 60 && lit.G > far.G + 40, $"{lit} x {far}");
        // mesma conta, passo a passo, como o verify.py faz
        RoomLightExport L = RoomLightExport.From(light);
        int[] cen = PointLightMath.Centroid([-307, 0, 10240], [614, 0, 10547], [-307, 0, 10547]);
        Assert.Equal(PointLightMath.Shade(L, [200, 200, 200], Up, cen, PointLightMath.AllLights), lit);
    }

    [Fact]
    public void LimitsAreChecked()
    {
        var l = new WorldLightDef();
        for (int i = 0; i < 4; i++) l.Points.Add(new PointLightDef());
        Assert.Empty(l.Validate());
        l.Points.Add(new PointLightDef());
        Assert.Contains(l.Validate(), p => p.Contains("no máximo 4", StringComparison.Ordinal));
        Assert.NotEmpty(new PointLightDef { Radius = 0.2f }.Validate());
        Assert.NotEmpty(new PointLightDef { Radius = 20 }.Validate());
        Assert.NotEmpty(new PointLightDef { Color = [10, 300, 0] }.Validate());
        Assert.NotEmpty(new PointLightDef { Position = [0, 0, 40] }.Validate());
        Assert.Equal(3, l.Clone().Points.Take(3).Count());
        Assert.NotSame(l.Points[0], l.Clone().Points[0]);
    }

    /// <summary>A rua de exemplo (sala 3): asfalto de 10 m, 3 postes de 2 m de haste, uma luz em cada poste.</summary>
    [Fact]
    public void SampleStreetIsTenMetersWithTwoMeterPostsAndALightOnEach()
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        WorldFile world = WorldFile.Load(Path.Combine(proj, "rooms.json"));
        WorldRoomDef street = world.Rooms.Single(r => r.Id == 3);
        Assert.Equal("Rua", street.Name);
        Assert.Equal(3, street.Light.Points.Count);
        Assert.Empty(street.Light.Validate());
        var doc = new SceneDocument();
        doc.ReplaceAll(SceneFile.Load(Path.Combine(proj, street.Scene)));
        (Vector3 Min, Vector3 Max) Box(SceneObject o)
        {
            var pts = o.Mesh.Positions.Select(p => Vector3.Transform(p, doc.WorldMatrix(o))).ToList();
            return (pts.Aggregate(Vector3.Min), pts.Aggregate(Vector3.Max));
        }
        var road = Box(doc.Objects.Single(o => o.Name == "Asfalto"));
        Assert.Equal(10f, road.Max.Z - road.Min.Z, 3);
        var posts = doc.Objects.Where(o => o.Name.StartsWith("Poste ", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, posts.Count);
        for (int i = 0; i < posts.Count; i++)
        {
            var b = Box(posts[i]);
            Assert.Equal(2f, b.Max.Y - b.Min.Y, 3); // haste de 2 m
            Vector3 head = Box(doc.Objects.Single(o => o.Name == $"Luminaria {i + 1}")).Min;
            PointLightDef p = street.Light.Points[i];
            // a luz fica logo abaixo da luminária, em cima da haste
            Assert.Equal((b.Min.X + b.Max.X) / 2, p.Position[0], 2);
            Assert.Equal((b.Min.Z + b.Max.Z) / 2, p.Position[2], 2);
            Assert.InRange(p.Position[1], head.Y, b.Min.Y + 0.3f);
        }
        // o exportador aceita a sala (rua + postes) e o cenário é leve
        string tmp = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult r = WorldBuilder.BuildIfPresent(tmp)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.True(r.Rooms.Any(room => room.Id == 3 && room.SceneryTriangles is > 0 and < 400), $"rua: {string.Join(", ", r.Rooms.Select(x => $"{x.Id}={x.SceneryTriangles}"))}");
        }
        finally
        {
            CliContractsTests.DeleteTempProject(tmp);
        }
    }
}

/// <summary>Painel das luzes pontuais: lista da rua, adicionar no alvo, limite de 4, campos, remover e a Prévia PS1.</summary>
[Collection("Studio")]
public sealed class PointLightUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public PointLightUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static readonly float[] TorchAt = [1f, -2f, 3f];
    private static readonly float[] MovedTo = [0f, -1.5f, 6f];
    private static readonly int[] Green = [10, 90, 20];

    private static double Brightness(MainWindow w, Viewport3DControl v)
    {
        v.InvalidateVisual();
        w.CaptureRenderedFrame();
        long sum = 0, n = 0;
        foreach (int c in v.RasterPixels)
        {
            if (c == 0) continue;
            sum += ((c >> 16) & 255) + ((c >> 8) & 255) + (c & 255);
            n += 3;
        }
        return n == 0 ? 0 : sum / (double)n;
    }

    [AvaloniaFact]
    public void StreetLightsPanel()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 3: Rua");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var list = w.FindControl<ComboBox>("VpPointList")!;
        Assert.Equal(3, (list.ItemsSource as IEnumerable<string>)!.Count());
        Assert.StartsWith("1: Poste (amarela)", list.SelectedItem as string, StringComparison.Ordinal);
        Assert.Equal("-3.4 -2 1.5", w.FindControl<TextBox>("VpPointPos")!.Text);
        Assert.Equal(3, v.Overlays.Count(o => o.Label.StartsWith("Luz ", StringComparison.Ordinal)));

        // Prévia PS1 pela câmera da rua: com os postes fica mais claro que sem
        Assert.True(w.ViewThroughGameCamera());
        v.Ps1Preview = true;
        double withLights = Brightness(w, v);
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "rua_postes_ps1.png"));
        WorldLightDef keep = v.RoomLight;
        v.RoomLight = new WorldLightDef { Direction = keep.Direction, Color = keep.Color, Ambient = keep.Ambient };
        double without = Brightness(w, v);
        v.RoomLight = keep;
        Assert.True(withLights > without * 1.15, $"com postes {withLights:0.0} x sem {without:0.0}");

        // a predefinição da luz geral não apaga os postes
        var preset = w.FindControl<ComboBox>("VpLightPreset")!;
        preset.SelectedIndex = Array.FindIndex(WorldLightDef.Presets, p => p.Name == "Caverna escura");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).Light.Points.Count);

        // adicionar no alvo da câmera (2 m acima), o 5º é recusado
        v.Camera.Target = new System.Numerics.Vector3(1, 0, 3);
        PointLightDef? torch = w.AddPointLight("Tocha (laranja)");
        Assert.NotNull(torch);
        Assert.Equal(TorchAt, torch!.Position);
        Assert.Equal(3, list.SelectedIndex);
        Assert.Null(w.AddPointLight("Neon (azul)"));
        Assert.Equal(4, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).Light.Points.Count);

        // campos: inválido recusado, válido gravado
        w.FindControl<TextBox>("VpPointRadius")!.Text = "40";
        Assert.False(w.ApplyPointFields());
        w.FindControl<TextBox>("VpPointPos")!.Text = "0 -1,5 6";
        w.FindControl<TextBox>("VpPointRadius")!.Text = "2,5";
        w.FindControl<TextBox>("VpPointColor")!.Text = "10 90 20";
        Assert.True(w.ApplyPointFields());
        PointLightDef saved = w.WorldFromGraph().Rooms.Single(r => r.Id == 3).Light.Points[3];
        Assert.Equal(MovedTo, saved.Position);
        Assert.Equal(2.5f, saved.Radius);
        Assert.Equal(Green, saved.Color);

        // remover
        Assert.True(w.RemovePointLight(3));
        Assert.Equal(3, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).Light.Points.Count);
        w.Close();
    }
}
