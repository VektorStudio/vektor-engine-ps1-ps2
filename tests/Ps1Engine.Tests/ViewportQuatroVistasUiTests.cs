using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A tela em 4 vistas do Viewport 3D (Ctrl+Alt+Q, como no Blender): Topo, Frente e Direita ortográficas e travadas
/// (arrastar move, não gira) e a vista livre; as quatro mexem na mesma cena (escolher, mover e desfazer numa vista
/// valem nas outras). Imagem em VP_SHOTS, se definido.
/// </summary>
[Collection("Studio")]
public sealed class ViewportQuatroVistasUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportQuatroVistasUiTests()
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
            // o log do Studio pode ainda estar aberto; a pasta é temporária
        }
    }

    private static readonly Dictionary<Key, PhysicalKey> Physical = new()
    {
        [Key.G] = PhysicalKey.G, [Key.X] = PhysicalKey.X, [Key.Z] = PhysicalKey.Z, [Key.Q] = PhysicalKey.Q,
        [Key.D2] = PhysicalKey.Digit2, [Key.Enter] = PhysicalKey.Enter,
    };

    private static void Key1(Window w, Key k, RawInputModifiers mods = RawInputModifiers.None) => w.KeyPress(k, mods, Physical[k], null);

    private static Point ScreenOf(Window w, Viewport3DControl v, Vector3 world)
    {
        ScreenPoint p = v.Camera.Project(world, (float)v.Bounds.Width, (float)v.Bounds.Height);
        return v.TranslatePoint(new Point(p.X, p.Y), w)!.Value;
    }

    private static Point Centro(Window w, Viewport3DControl v) => v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), w)!.Value;

    [AvaloniaFact]
    public void QuatroVistasMexemNaMesmaCenaETravamOGiro()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SceneObject cube = w.AddPrimitive("Cubo");
        var host = (Border)v.Parent!;

        // o botão liga: 3 vistas fixas + a livre, na mesma cena
        StudioHeadlessTests.Click(StudioHeadlessTests.BotoesDaJanela(w).First(b => (b.Content?.ToString() ?? "") == "▦ 4 vistas")); // no menu Exibir ▾ (DSU8 c)
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.QuatroVistasLigada);
        Assert.Equal(["Topo", "Frente", "Direita"], w.VistasFixas.Select(f => f.Camera.ViewName));
        Assert.All(w.VistasFixas, f =>
        {
            Assert.Same(v.Scene, f.Scene);
            Assert.True(f.Camera.Orthographic);
            Assert.True(f.GiroTravado);
            Assert.True(f.Bounds.Width > 100 && f.Bounds.Height > 100, $"vista sem tamanho: {f.Bounds}");
        });
        Assert.False(v.GiroTravado);
        Assert.True(v.Bounds.Width < 900, "a vista livre deve ocupar só um quadro");

        // escolher e mover na vista de Frente vale na cena de todas
        Viewport3DControl frente = w.VistasFixas[1];
        w.MouseDown(ScreenOf(w, frente, cube.Position), MouseButton.Left);
        w.MouseUp(ScreenOf(w, frente, cube.Position), MouseButton.Left);
        Assert.True(v.Scene.IsSelected(cube.Id));
        Key1(w, Key.G);
        Key1(w, Key.X);
        Key1(w, Key.D2);
        Key1(w, Key.Enter);
        Assert.True(Vector3.Distance(new Vector3(2, 0, 0), cube.Position) < 1e-3f, $"veio {cube.Position}");
        Key1(w, Key.Z, RawInputModifiers.Control);
        Vector3 depois = v.Scene.Objects.Single().Position; // o desfazer troca o objeto da cena por uma cópia
        Assert.True(depois.Length() < 1e-3f, $"o desfazer da vista fixa não voltou: {depois}");

        // arrastar no vazio da vista de Topo move a vista e não gira
        Viewport3DControl topo = w.VistasFixas[0];
        float yaw = topo.Camera.Yaw, pitch = topo.Camera.Pitch;
        Vector3 alvo = topo.Camera.Target;
        Point a = topo.TranslatePoint(new Point(10, 10), w)!.Value;
        w.MouseDown(a, MouseButton.Left);
        w.MouseMove(a + new Point(60, 40));
        w.MouseUp(a + new Point(60, 40), MouseButton.Left);
        Assert.Equal(yaw, topo.Camera.Yaw);
        Assert.Equal(pitch, topo.Camera.Pitch);
        Assert.NotEqual(alvo, topo.Camera.Target);

        // a vista livre continua girando
        float yawLivre = v.Camera.Yaw;
        Point c = Centro(w, v) + new Point(0, v.Bounds.Height / 2 - 8);
        w.MouseDown(c, MouseButton.Middle);
        w.MouseMove(c + new Point(50, 0));
        w.MouseUp(c + new Point(50, 0), MouseButton.Middle);
        Assert.NotEqual(yawLivre, v.Camera.Yaw);

        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "quatro_vistas.png"));

        // Ctrl+Alt+Q volta para uma vista, no mesmo lugar, com a cena intacta
        v.Focus();
        Key1(w, Key.Q, RawInputModifiers.Control | RawInputModifiers.Alt);
        Assert.False(w.QuatroVistasLigada);
        Assert.Empty(w.VistasFixas);
        Assert.Same(host, v.Parent);
        Assert.Single(v.Scene.Objects);
        w.Close();
    }
}
