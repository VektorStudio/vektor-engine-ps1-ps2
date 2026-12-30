using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Capítulo 4 do viewport pela interface: Tab, clique em vértice/face, 1/3, G com eixo e número, E extrudar, F criar
/// face, B caixa, X apagar, Alt+N, paleta de cor, desfazer e a malha editada indo para o TMD. Imagens em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class ViewportMeshUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportMeshUiTests()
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

    /// <summary>Janela com um cubo ativo, vista de frente meio de cima (a câmera olha para +Z).</summary>
    private static (MainWindow W, Viewport3DControl V, SceneObject Cube) Open()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SceneObject cube = w.AddPrimitive("Cubo");
        v.Scene.SelectOnly(cube.Id);
        v.Camera.Target = Vector3.Zero;
        v.Camera.Distance = 7;
        v.Camera.Yaw = 25;
        v.Camera.Pitch = 20;
        v.Focus();
        return (w, v, cube);
    }

    private static void Shot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "malha_" + name + ".png"));
    }

    private static Point ScreenOf(Window w, Viewport3DControl v, Vector3 world)
    {
        ScreenPoint p = v.Camera.Project(world, (float)v.Bounds.Width, (float)v.Bounds.Height);
        return v.TranslatePoint(new Point(p.X, p.Y), w)!.Value;
    }

    private static void Click(Window w, Point p, RawInputModifiers mods = RawInputModifiers.None)
    {
        w.MouseDown(p, MouseButton.Left, mods);
        w.MouseUp(p, MouseButton.Left, mods);
    }

    private static readonly Dictionary<Key, PhysicalKey> Physical = new()
    {
        [Key.Tab] = PhysicalKey.Tab, [Key.G] = PhysicalKey.G, [Key.Y] = PhysicalKey.Y, [Key.E] = PhysicalKey.E,
        [Key.F] = PhysicalKey.F, [Key.B] = PhysicalKey.B, [Key.X] = PhysicalKey.X, [Key.N] = PhysicalKey.N, [Key.Z] = PhysicalKey.Z,
        [Key.A] = PhysicalKey.A, [Key.M] = PhysicalKey.M, [Key.D] = PhysicalKey.D, [Key.Enter] = PhysicalKey.Enter, [Key.Escape] = PhysicalKey.Escape,
        [Key.D1] = PhysicalKey.Digit1, [Key.D3] = PhysicalKey.Digit3, [Key.D2] = PhysicalKey.Digit2, [Key.OemMinus] = PhysicalKey.Minus,
    };

    private static void Keys(Window w, params Key[] keys)
    {
        foreach (Key k in keys) w.KeyPress(k, RawInputModifiers.None, Physical[k], null);
    }

    private static void Key1(Window w, Key k, RawInputModifiers mods) => w.KeyPress(k, mods, Physical[k], null);

    private static Button Button(Window w, string content) =>
        StudioHeadlessTests.BotoesDaJanela(w).First(b => (b.Content?.ToString() ?? "").Contains(content, StringComparison.Ordinal));

    private static int Vertex(SceneObject o, Vector3 p) => o.Mesh.Positions.FindIndex(x => Vector3.Distance(x, p) < 1e-4f);

    /// <summary>Fechada e coerente: cada aresta uma vez em cada sentido.</summary>
    private static bool IsClosed(SceneMesh m)
    {
        var edges = new HashSet<(int, int)>();
        foreach (MeshTriangle t in m.Triangles)
        {
            if (!edges.Add((t.I0, t.I1)) || !edges.Add((t.I1, t.I2)) || !edges.Add((t.I2, t.I0))) return false;
        }
        return edges.All(e => edges.Contains((e.Item2, e.Item1)));
    }

    private static void AssertClosed(SceneMesh m) => Assert.True(IsClosed(m), "malha aberta ou com faces viradas ao contrário");

    [AvaloniaFact]
    public void TabClickVertexMoveWithKeysAndUndo()
    {
        var (w, v, cube) = Open();
        Keys(w, Key.Tab);
        Assert.NotNull(v.Scene.Edit);
        Assert.True(w.FindControl<StackPanel>("VpMeshPanel")!.IsVisible);
        Assert.Contains("✔ Malha pronta para o PS1", w.FindControl<TextBlock>("VpMeshInfo")!.Text, StringComparison.Ordinal);
        // vértice da frente, em cima à direita: (1, −1, −1)
        int corner = Vertex(cube, new Vector3(1, -1, -1));
        Click(w, ScreenOf(w, v, new Vector3(1, -1, -1)));
        Assert.Equal(new HashSet<int> { corner }, v.Scene.Edit!.Vertices);
        int other = Vertex(cube, new Vector3(-1, -1, -1));
        Click(w, ScreenOf(w, v, new Vector3(-1, -1, -1)), RawInputModifiers.Shift);
        Assert.Equal(2, v.Scene.Edit.Vertices.Count);
        Shot(w, "dois_vertices");
        Keys(w, Key.G, Key.Y, Key.OemMinus, Key.D1, Key.Enter); // sobe 1 m
        SceneMesh m = v.Scene.EditObject!.Mesh;
        Assert.Equal(-2f, m.Positions[corner].Y, 3);
        Assert.Equal(-2f, m.Positions[other].Y, 3);
        Assert.Equal(6, m.Positions.Count(p => MathF.Abs(MathF.Abs(p.Y) - 1) < 1e-4f)); // os outros não mexeram
        Shot(w, "vertices_movidos");
        Key1(w, Key.Z, RawInputModifiers.Control);
        Assert.Equal(-1f, v.Scene.EditObject!.Mesh.Positions[corner].Y, 3);
        Keys(w, Key.Tab);
        Assert.Null(v.Scene.Edit);
        Assert.False(w.FindControl<StackPanel>("VpMeshPanel")!.IsVisible);
        w.Close();
    }

    [AvaloniaFact]
    public void FaceModeExtrudeWithEAndTheTmdHasTheNewShape()
    {
        var (w, v, cube) = Open();
        Keys(w, Key.Tab, Key.D3);
        Assert.Equal(MeshSelectMode.Face, v.Scene.Edit!.Mode);
        // um triângulo do topo (Y = −1): clica um pouco para dentro do canto
        Click(w, ScreenOf(w, v, new Vector3(0.6f, -1, -0.3f)));
        Assert.Single(v.Scene.Edit.Faces);
        // o outro triângulo do topo, com Shift
        Click(w, ScreenOf(w, v, new Vector3(-0.6f, -1, 0.3f)), RawInputModifiers.Shift);
        Assert.Equal(2, v.Scene.Edit.Faces.Count);
        Keys(w, Key.E);
        Assert.NotNull(v.Session);
        Assert.Contains("(normal)", v.Session!.Description, StringComparison.Ordinal);
        Keys(w, Key.D1, Key.Enter); // 1 m para cima, na normal
        SceneMesh m = v.Scene.EditObject!.Mesh;
        AssertClosed(m);
        Assert.Equal(20, m.Triangles.Count);
        Assert.Equal(4, m.Positions.Count(p => MathF.Abs(p.Y + 2) < 1e-4f));
        Shot(w, "extrudado");
        // a cor: paleta (Vermelho) nas faces escolhidas
        StudioHeadlessTests.Click(w.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) is string t && t.StartsWith("Vermelho", StringComparison.Ordinal)));
        m = v.Scene.EditObject!.Mesh;
        Assert.Equal(2, m.Triangles.Count(t => (t.R, t.G, t.B) == (190, 40, 40)));
        Shot(w, "extrudado_pintado");
        Keys(w, Key.Tab);
        StudioHeadlessTests.Click(Button(w, "⚡ Compilar para TMD"));
        var tmd = TmdMesh.Parse(File.ReadAllBytes(Path.Combine(_project, "assets", "models", "cubo.tmd")));
        Assert.Equal(20, tmd.Triangles.Count);
        Assert.Equal(2, tmd.Triangles.Count(t => (t.R, t.G, t.B) == (190, 40, 40)));
        Assert.Contains(tmd.Vertices, p => p.Y == -2 * 1024); // topo novo a 2 m
        w.Close();
    }

    [AvaloniaFact]
    public void BoxSelectDeleteAndFillWithKeys()
    {
        var (w, v, cube) = Open();
        v.Camera.Yaw = 0;
        v.Camera.Pitch = 0; // de frente: só a face Z = −1 aparece
        Keys(w, Key.Tab);
        Point a = v.TranslatePoint(new Point(5, 5), w)!.Value;
        Point b = v.TranslatePoint(new Point(v.Bounds.Width - 5, v.Bounds.Height - 5), w)!.Value;
        Keys(w, Key.B);
        Assert.True(v.BoxSelectArmed);
        w.MouseDown(a, MouseButton.Left, RawInputModifiers.None);
        w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        Shot(w, "caixa");
        w.MouseUp(b, MouseButton.Left, RawInputModifiers.None);
        Assert.Equal(4, v.Scene.Edit!.Vertices.Count); // os 4 da frente; os de trás estão escondidos
        Assert.All(v.Scene.Edit.Vertices, i => Assert.Equal(-1f, v.Scene.EditObject!.Mesh.Positions[i].Z));
        // modo face: apaga a frente (as 2 faces que têm os 4 vértices)
        Keys(w, Key.D3, Key.X);
        Assert.Equal(10, v.Scene.EditObject!.Mesh.Triangles.Count);
        // volta a vértices, escolhe os 4 da frente de novo e F tampa, de frente para a vista
        Keys(w, Key.D1);
        Keys(w, Key.B);
        w.MouseDown(a, MouseButton.Left, RawInputModifiers.None);
        w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        w.MouseUp(b, MouseButton.Left, RawInputModifiers.None);
        Assert.Equal(8, v.Scene.Edit.Vertices.Count); // com a frente aberta, os de trás aparecem
        Keys(w, Key.A); // tudo
        Key1(w, Key.A, RawInputModifiers.Alt); // nada
        Assert.Empty(v.Scene.Edit.Vertices);
        foreach (Vector3 p in new[] { new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, 1, -1), new Vector3(-1, 1, -1) })
        {
            Click(w, ScreenOf(w, v, p), RawInputModifiers.Shift);
        }
        Assert.Equal(4, v.Scene.Edit.Vertices.Count);
        Keys(w, Key.F);
        SceneMesh m = v.Scene.EditObject!.Mesh;
        Assert.Equal(12, m.Triangles.Count);
        AssertClosed(m);
        // Alt+N vira as faces novas; Ctrl+Z desfaz
        Keys(w, Key.D3);
        Key1(w, Key.N, RawInputModifiers.Alt);
        Assert.False(IsClosed(v.Scene.EditObject!.Mesh)); // as 2 faces novas ficaram do avesso
        Key1(w, Key.Z, RawInputModifiers.Control);
        AssertClosed(v.Scene.EditObject!.Mesh);
        Shot(w, "tampado");
        w.Close();
    }

    [AvaloniaFact]
    public void EditingOneCopyDoesNotChangeTheOtherAndCamerasAreNotEdited()
    {
        var (w, v, cube) = Open();
        Key1(w, Key.D, RawInputModifiers.Shift); // Shift+D no Modo Objeto: cópia já em movimento
        Keys(w, Key.Escape);
        SceneObject copy = v.Scene.Active!;
        Assert.NotEqual(cube.Id, copy.Id);
        Assert.Same(cube.Mesh, copy.Mesh);
        Keys(w, Key.Tab, Key.A, Key.G, Key.Y, Key.D2, Key.Enter);
        Assert.NotSame(v.Scene.Find(cube.Id)!.Mesh, v.Scene.Find(copy.Id)!.Mesh);
        Assert.DoesNotContain(v.Scene.Find(cube.Id)!.Mesh.Positions, p => p.Y > 1.5f);
        Keys(w, Key.Tab);
        SceneObject cam = w.AddPrimitive("Câmera");
        v.Scene.SelectOnly(cam.Id);
        Keys(w, Key.Tab);
        Assert.Null(v.Scene.Edit);
        w.Close();
    }
}
