using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Neblina da sala em metros: faixa aceita pela GTE, a atmosfera da sala (predefinição + neblina), o C gerado, a regra
/// de peso (o que fica além da neblina não conta) e o campo no painel da sala.
/// </summary>
public class RoomFogTests
{
    private static readonly int[] Laranja = [255, 128, 0];

    [Theory]
    [InlineData(0f, 0f, true)]     // a da atmosfera
    [InlineData(2f, 9f, true)]
    [InlineData(0.1f, 0.2f, true)]
    [InlineData(0f, 9f, false)]    // começa no olho
    [InlineData(5f, 5.05f, false)] // faixa curta demais para o DQA/DQB
    [InlineData(2f, 70f, false)]   // passa do limite de 16 bits da GTE
    [InlineData(9f, 2f, false)]
    public void FogRangeIsWhatTheGteAccepts(float near, float far, bool ok) => Assert.Equal(ok, WorldRoomDef.ValidateFog(near, far).Count == 0);

    [Fact]
    public void RoomAtmosphereKeepsPresetFovAndColor()
    {
        Ps1AtmospherePresets.Preset sh = Ps1AtmospherePresets.All.Single(p => p.Id == 1);
        Ps1AtmospherePresets.Preset room = Ps1AtmospherePresets.ForRoom(1, 2, 9)!;
        Assert.Equal(2048, room.NearZ);
        Assert.Equal(9216, room.FarZ);
        Assert.Equal(sh.FovDegrees, room.FovDegrees);
        Assert.Equal((sh.R, sh.G, sh.B), (room.R, room.G, room.B));
        Assert.Same(sh, Ps1AtmospherePresets.ForRoom(1, 0, 0));        // 0 0: a predefinição como está
        Assert.True(Ps1AtmospherePresets.ForRoom(0, 3, 8)!.HasFog);    // até a "Limpo" ganha neblina
        Assert.Null(Ps1AtmospherePresets.ForRoom(99, 1, 2));
    }

    [Fact]
    public void ExportCarriesTheFogAndRefusesBadRanges()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            w.Rooms.Single(r => r.Id == 3).FogNear = 2;
            w.Rooms.Single(r => r.Id == 3).FogFar = 9;
            w.Save(path);
            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains("s_Room2_Chunks, 2048, 9216, 0, NULL, 0, 0u, 0, NULL, ", c, StringComparison.Ordinal);
            Assert.Contains("int32_t  fog_far;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);

            w.Rooms.Single(r => r.Id == 3).FogFar = 80;
            w.Save(path);
            WorldBuildResult bad = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(bad.Ok);
            Assert.Contains(bad.Problems, p => p.Contains("Sala 3: neblina", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void FreeFogColorReplacesThePresetColorOnly()
    {
        // a cor livre (23/10): troca só a cor; a distância e o campo de visão seguem os da predefinição e da sala
        Ps1AtmospherePresets.Preset sh = Ps1AtmospherePresets.All.Single(p => p.Id == 1);
        Ps1AtmospherePresets.Preset room = Ps1AtmospherePresets.ForRoom(1, 2, 9, [255, 128, 0])!;
        Assert.Equal((255, 128, 0), (room.R, room.G, room.B));
        Assert.Equal((2048, 9216, sh.FovDegrees), (room.NearZ, room.FarZ, room.FovDegrees));
        Assert.Equal((sh.R, sh.G, sh.B), (Ps1AtmospherePresets.ForRoom(1, 0, 0, null)!.R, sh.G, sh.B));
        Assert.Equal(sh.NearZ, Ps1AtmospherePresets.ForRoom(1, 0, 0, [1, 2, 3])!.NearZ);
        // inválida: o jogo e a prévia ficam com a cor da predefinição
        Assert.Equal(sh.R, Ps1AtmospherePresets.ForRoom(1, 0, 0, [300, 0, 0])!.R);
        Assert.Empty(WorldRoomDef.ValidateFogColor(null));
        Assert.Empty(WorldRoomDef.ValidateFogColor([0, 255, 7]));
        Assert.NotEmpty(WorldRoomDef.ValidateFogColor([0, 256, 7]));
        Assert.NotEmpty(WorldRoomDef.ValidateFogColor([1, 2]));
        Assert.Equal(0x01FF8000u, WorldRoomDef.FogColorCode([255, 128, 0]));
        Assert.Equal(0x01000000u, WorldRoomDef.FogColorCode([0, 0, 0]));   // preto também é cor livre
        Assert.Equal(0u, WorldRoomDef.FogColorCode(null));
        Assert.Equal(0u, WorldRoomDef.FogColorCode([-1, 0, 0]));
    }

    [Fact]
    public void ExportCarriesTheFogColorAsNumbers()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            w.Rooms.Single(r => r.Id == 3).FogColor = [255, 128, 0];
            w.Save(path);
            // no rooms.json, 3 números (não o base64 de um byte[]); as salas sem cor não escrevem o campo
            string json = File.ReadAllText(path);
            Assert.Matches(@"""fogColor"":\s*\[\s*255,\s*128,\s*0\s*\]", json);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"fogColor\""));
            Assert.Equal(Laranja, WorldFile.Load(path).Rooms.Single(r => r.Id == 3).FogColor);

            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(c, "0x01FF8000u, 0, 0, NULL, "));
            Assert.Contains("0x00000000u, 0, 0, NULL, ", c, StringComparison.Ordinal);
            Assert.Contains("uint32_t fog_color;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);

            w.Rooms.Single(r => r.Id == 3).FogColor = [255, 999, 0];
            w.Save(path);
            WorldBuildResult bad = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(bad.Ok);
            Assert.Contains(bad.Problems, p => p.Contains("Sala 3: cor da neblina", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void BudgetDoesNotCountWhatTheFogHides()
    {
        // 3 triângulos de frente para a câmera padrão (olhando +Z, Y para baixo): a 3 m, 8 m e 20 m
        var input = new BudgetInput { ProjectionH = 256 };
        foreach (float z in new[] { 3f, 8f, 20f })
        {
            input.RoomTriangles.Add((new(-1, 1, z), new(1, 1, z), new(0, -1, z)));
            input.RoomTextured.Add(false);
        }
        Assert.Equal(3, Ps1Budget.VisibleSplit(input.RoomTriangles, input.RoomTextured, null, 256).Flat);
        Assert.Equal(2, Ps1Budget.VisibleSplit(input.RoomTriangles, input.RoomTextured, null, 256, fogFar: 10).Flat);
        input.FogFarMeters = 10;
        BudgetRule fog = Ps1Budget.Evaluate(input).Single(r => r.Name == "Neblina");
        Assert.Contains("1 tri na tela somem nela", fog.Value, StringComparison.Ordinal);
        Assert.Contains("12.5 m de largura", fog.Value, StringComparison.Ordinal); // 2·10·160/256
    }
}

/// <summary>O campo "neblina (m)" no painel da sala: grava, recusa o inválido e a Prévia usa a distância.</summary>
[Collection("Studio")]
public sealed class RoomFogUiTests : IDisposable
{
    private static readonly int[] Vermelho = [200, 40, 10];
    private readonly string _project;
    private readonly string _oldCwd;

    public RoomFogUiTests()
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

    [AvaloniaFact]
    public void FogFieldSavesAndDrivesThePreview()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 3: Rua");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var fog = w.FindControl<TextBox>("VpRoomFog")!;
        Assert.Equal("0 0", fog.Text);
        Assert.False(v.Atmosphere!.HasFog);

        fog.Text = "9 2";
        Assert.False(w.ApplyRoomFog());
        Assert.Equal(0, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).FogFar);

        fog.Text = "2 6,5";
        Assert.True(w.ApplyRoomFog());
        WorldRoomDef saved = w.WorldFromGraph().Rooms.Single(r => r.Id == 3);
        Assert.Equal(2f, saved.FogNear);
        Assert.Equal(6.5f, saved.FogFar);
        Assert.Equal(6656, v.Atmosphere!.FarZ);
        Assert.Contains(w.RoomBudgetRules, r => r.Name == "Neblina");

        // Prévia PS1 pela câmera da rua: o fundo da rua some na neblina
        Assert.True(w.ViewThroughGameCamera());
        v.Ps1Preview = true;
        v.InvalidateVisual();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "rua_neblina_6m.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void FogColorPickerSavesAndDrivesThePreview()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 3: Rua");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var on = w.FindControl<CheckBox>("VpFogColorOn")!;
        var sliders = w.FindControl<Grid>("VpFogColorSliders")!;
        Assert.False(on.IsChecked);
        Assert.False(sliders.IsVisible);
        Ps1AtmospherePresets.Preset before = v.Atmosphere!;

        // marcar: começa da cor da atmosfera e mostra os controles
        on.IsChecked = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(sliders.IsVisible);
        Assert.Equal(new int[] { before.R, before.G, before.B }, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).FogColor);

        // o controle vermelho muda a sala e a prévia
        w.FindControl<Slider>("VpFogColorR")!.Value = 200;
        w.FindControl<Slider>("VpFogColorG")!.Value = 40;
        w.FindControl<Slider>("VpFogColorB")!.Value = 10;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(Vermelho, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).FogColor);
        Assert.Equal((200, 40, 10), (v.Atmosphere!.R, v.Atmosphere.G, v.Atmosphere.B));
        Assert.Equal("200", w.FindControl<TextBlock>("VpFogColorRText")!.Text);

        Assert.False(w.SetRoomFogColor([1, 2, 300]));
        Assert.Equal(Vermelho, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).FogColor);

        // desmarcar volta à cor da atmosfera
        on.IsChecked = false;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Null(w.WorldFromGraph().Rooms.Single(r => r.Id == 3).FogColor);
        Assert.Equal((before.R, before.G, before.B), (v.Atmosphere!.R, v.Atmosphere.G, v.Atmosphere.B));
        w.Close();
    }
}
