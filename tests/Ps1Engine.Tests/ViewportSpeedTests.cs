using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Studio;
using Xunit;
using Xunit.Abstractions;

namespace Ps1Engine.Tests;

/// <summary>
/// Velocidade do Viewport 3D com a sala padrão do projeto (sala 1, com inimigos): tempo de desenho de um quadro
/// girando a câmera, no modo sólido e na Prévia PS1. Medido no desenho completo da janela (sem GPU no teste).
/// </summary>
[Collection("Studio")]
public sealed class ViewportSpeedTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;
    private readonly ITestOutputHelper _out;

    public ViewportSpeedTests(ITestOutputHelper output)
    {
        _out = output;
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

    /// <summary>Milissegundos por quadro (mediana de 15) girando a câmera: a janela inteira e só o viewport.</summary>
    private static (double Window, double Viewport) FrameMs(MainWindow w, Viewport3DControl v)
    {
        var times = new List<double>();
        var own = new List<double>();
        for (int i = 0; i < 18; i++)
        {
            v.Camera.Orbit(4, 0);
            v.InvalidateVisual();
            var sw = Stopwatch.StartNew();
            w.CaptureRenderedFrame();
            sw.Stop();
            if (i >= 3)
            {
                times.Add(sw.Elapsed.TotalMilliseconds);
                own.Add(v.LastRenderMilliseconds);
            }
        }
        times.Sort();
        own.Sort();
        return (times[times.Count / 2], own[own.Count / 2]);
    }

    [AvaloniaFact]
    public void RoomRendersFastEnoughToOrbit()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var items = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = items.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        MainWindow.AbrirAba(w.FindControl<TabItem>("ViewportTab")); // a Cena (Mundo › Viewport 3D, DSU8)
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        v.Ps1Preview = false; // a prévia começa ligada: primeiro o modo de edição
        var (solid, solidOwn) = FrameMs(w, v);
        int tris = v.LastDrawnTriangles;
        v.Ps1Preview = true;
        var (preview, previewOwn) = FrameMs(w, v);
        int previewTris = v.LastDrawnTriangles;
        string report = $"sala 1: {tris} triângulos; janela inteira {solid:0.0} ms (prévia PS1 {preview:0.0} ms, {previewTris} triângulos depois de dividir); " +
                        $"só o viewport {solidOwn:0.0} ms (prévia PS1 {previewOwn:0.0} ms)";
        _out.WriteLine(report);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "viewport_velocidade.txt"), report + Environment.NewLine);
        // 30 quadros por segundo com folga, mesmo nesta máquina de teste sem GPU
        Assert.True(solidOwn < 33 && previewOwn < 33, report);
        Assert.True(tris > 0);

        // mover um objeto: cada passo do arraste avisa a cena; os painéis em volta não podem travar o arraste
        var piso = v.Scene.Objects.First(o => o.Name == "Piso");
        v.Scene.SelectOnly(piso.Id);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) v.Scene.NotifyChanged();
        double perChange = sw.Elapsed.TotalMilliseconds / 20;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        File.AppendAllText(Path.Combine(Path.GetTempPath(), "viewport_velocidade.txt"), $"aviso de mudança da cena: {perChange:0.0} ms" + Environment.NewLine);
        _out.WriteLine($"aviso de mudança da cena: {perChange:0.0} ms");
        w.Close();
    }
}
