using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 61f: o clima e as poças no painel Sala do jogo. O texto vira o clima e as poças da sala no rooms.json (o que o
/// build exporta), o inválido é recusado sem mudar nada e o Viewport mostra as poças e a amostra das gotas.
/// </summary>
[Collection("Studio")]
public sealed class ClimaUiTests : IDisposable
{
    private static readonly float[] PocaEsperada = [-1f, 2f, 1f, 4f];
    private readonly string _project;
    private readonly string _oldCwd;

    public ClimaUiTests()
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

    [Fact]
    public void TheTextRoundTrips()
    {
        WorldWeatherDef w = WorldWeatherDef.Parse("neve 30 -1,5 2", out List<string> p)!;
        Assert.Empty(p);
        Assert.Equal((WeatherKind.Neve, 30, -1.5f, 2f), (w.Tipo, w.Intensidade, w.VentoX, w.VentoZ));
        Assert.Equal("neve 30 -1.5 2", WorldWeatherDef.Format(w));
        Assert.Null(WorldWeatherDef.Parse("", out p));
        Assert.Empty(p);
        Assert.Null(WorldWeatherDef.Parse("granizo", out p));
        Assert.NotEmpty(p);
        Assert.Null(WorldWeatherDef.Parse("chuva 300", out p));
        Assert.NotEmpty(p);
        List<float[]> q = WorldWeatherDef.ParsePocas("-1 2 1 4; 3 3 4 5", out p)!;
        Assert.Empty(p);
        Assert.Equal("-1 2 1 4; 3 3 4 5", WorldWeatherDef.FormatPocas(q));
        Assert.Null(WorldWeatherDef.ParsePocas("1 2 3", out p));
        Assert.NotEmpty(p);
    }

    [AvaloniaFact]
    public void ThePanelSavesTheWeatherAndThePuddles()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 3: Rua");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var clima = w.FindControl<TextBox>("VpRoomClima")!;
        var pocas = w.FindControl<TextBox>("VpRoomPocas")!;
        Assert.Equal("", clima.Text);
        int antes = v.Overlays.Count;

        clima.Text = "chuva 120";
        Assert.False(w.ApplyRoomClima());
        Assert.Null(w.WorldFromGraph().Rooms.Single(r => r.Id == 3).Clima);

        clima.Text = "chuva 90 2 0";
        Assert.True(w.ApplyRoomClima());
        pocas.Text = "-1 2 1 4";
        Assert.True(w.ApplyRoomPocas());
        WorldRoomDef saved = w.WorldFromGraph().Rooms.Single(r => r.Id == 3);
        Assert.Equal((WeatherKind.Chuva, 90, 2f), (saved.Clima!.Tipo, saved.Clima.Intensidade, saved.Clima.VentoX));
        Assert.Equal(PocaEsperada, saved.Pocas!.Single());
        // a poça e a amostra das gotas no Viewport
        Assert.Contains(v.Overlays, o => o.Label.StartsWith("Poça", StringComparison.Ordinal));
        Assert.True(v.Overlays.Count > antes + 10);
        // a prévia animada: as gotas caem com o tempo (a mesma gota, mais embaixo ou de volta ao topo)
        var gotas = v.Overlays.Where(o => o.Id == MainWindow.ClimaOverlayId).ToList();
        Assert.NotEmpty(gotas);
        Thread.Sleep(120);
        w.ClimaPreviewTick();
        var depois = v.Overlays.Where(o => o.Id == MainWindow.ClimaOverlayId).ToList();
        Assert.Equal(gotas.Count, depois.Count);
        Assert.NotEqual(gotas[0].Max.Y, depois[0].Max.Y);
        // sem clima, as partículas somem do Viewport
        clima.Text = "";
        Assert.True(w.ApplyRoomClima());
        Assert.DoesNotContain(v.Overlays, o => o.Id == MainWindow.ClimaOverlayId);
        w.Close();
    }
}
