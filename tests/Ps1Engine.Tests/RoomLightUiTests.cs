using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Painel "Luz da sala": predefinição, campos (com recusa do inválido), gravação no mundo e a Prévia PS1 mudando.</summary>
[Collection("Studio")]
public sealed class RoomLightUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public RoomLightUiTests()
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

    private static readonly int[] Noon = [75, 72, 65];
    private static readonly int[] Red = [100, 20, 20];

    /// <summary>Brilho médio (0..255) do que o rasterizador desenhou.</summary>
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
    public void PresetFieldsAndPreview()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 2: Corredor");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var preset = w.FindControl<ComboBox>("VpLightPreset")!;
        Assert.Equal("Noite azulada", preset.SelectedItem as string);
        Assert.Equal("30 38 60", w.FindControl<TextBox>("VpLightColor")!.Text);
        Assert.True(w.ViewThroughGameCamera());
        double night = Brightness(w, v);

        // predefinição "Meio-dia forte": a prévia fica mais clara
        preset.SelectedIndex = Array.FindIndex(WorldLightDef.Presets, p => p.Name == "Meio-dia forte");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        double noon = Brightness(w, v);
        Assert.True(noon > night * 1.5, $"meio-dia {noon:0} x noite {night:0}");
        Assert.Equal(Noon, w.WorldFromGraph().Rooms.Single(r => r.Id == 2).Light.Color);

        // campos: valor inválido recusado; válidos gravados (vira "personalizada")
        w.FindControl<TextBox>("VpLightColor")!.Text = "300 0 0";
        Assert.False(w.ApplyLightFields());
        w.FindControl<TextBox>("VpLightAngles")!.Text = "90 30";
        w.FindControl<TextBox>("VpLightColor")!.Text = "100 20 20";
        w.FindControl<TextBox>("VpLightAmbient")!.Text = "10 5 5";
        Assert.True(w.ApplyLightFields());
        WorldLightDef saved = w.WorldFromGraph().Rooms.Single(r => r.Id == 2).Light;
        Assert.Equal(Red, saved.Color);
        var (yaw, height) = saved.Angles();
        Assert.Equal(90f, yaw, 1);
        Assert.Equal(30f, height, 1);
        Assert.Equal("(personalizada)", preset.SelectedItem as string);
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "luz_sala2_vermelha.png"));
        w.Close();
    }
}
