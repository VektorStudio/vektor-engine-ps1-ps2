using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A modelagem extra pela interface do PS1 (item 2 das ferramentas estilo Blender): a tecla 2 e o clique na aresta, o
/// chanfro (Ctrl+B), o corte em laço (Ctrl+R), o inset (I), o ocultar (H, Alt+H) e o separar (P), cada um com desfazer.
/// Imagens em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class ModelagemExtraUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ModelagemExtraUiTests()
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
        [Key.Tab] = PhysicalKey.Tab, [Key.D2] = PhysicalKey.Digit2, [Key.D3] = PhysicalKey.Digit3, [Key.B] = PhysicalKey.B,
        [Key.R] = PhysicalKey.R, [Key.I] = PhysicalKey.I, [Key.H] = PhysicalKey.H, [Key.P] = PhysicalKey.P, [Key.Z] = PhysicalKey.Z,
    };

    private static void Key1(Window w, Key k, RawInputModifiers mods = RawInputModifiers.None) => w.KeyPress(k, mods, Physical[k], null);

    private static void Shot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "modelagem_" + name + ".png"));
    }

    private static Point ScreenOf(Window w, Viewport3DControl v, Vector3 world)
    {
        ScreenPoint p = v.Camera.Project(world, (float)v.Bounds.Width, (float)v.Bounds.Height);
        return v.TranslatePoint(new Point(p.X, p.Y), w)!.Value;
    }

    private static int Vertex(SceneObject o, Vector3 p) => o.Mesh.Positions.FindIndex(x => Vector3.Distance(x, p) < 1e-4f);

    [AvaloniaFact]
    public void ArestaChanfroLacoInsetOcultarESeparar()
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
        Key1(w, Key.Tab);
        Key1(w, Key.D2);
        Assert.Equal(MeshSelectMode.Edge, v.Scene.Edit!.Mode);
        Assert.Contains("Aresta", v.EditStatus());

        // o clique no meio da aresta de cima da frente (de (−1,−1,−1) a (1,−1,−1)) escolhe os 2 vértices dela
        int a = Vertex(cube, new Vector3(-1, -1, -1)), b = Vertex(cube, new Vector3(1, -1, -1));
        Point meio = ScreenOf(w, v, new Vector3(0, -1, -1));
        w.MouseDown(meio, MouseButton.Left);
        w.MouseUp(meio, MouseButton.Left);
        Assert.Equal(new HashSet<int> { a, b }, v.Scene.Edit!.Vertices);
        Shot(w, "aresta");

        // Ctrl+R: o corte em laço em volta do cubo (os 4 vértices novos escolhidos)
        Key1(w, Key.R, RawInputModifiers.Control);
        Assert.Equal(20, v.Scene.EditObject!.Mesh.Triangles.Count);
        Assert.Equal(4, v.Scene.Edit!.Vertices.Count);
        Shot(w, "laco");
        Key1(w, Key.Z, RawInputModifiers.Control);
        Assert.Equal(12, v.Scene.EditObject!.Mesh.Triangles.Count);

        // Ctrl+B: o chanfro da mesma aresta, com a largura do painel
        v.Scene.Edit!.Clear();
        v.Scene.Edit.PickAresta(a, b, toggle: false);
        w.FindControl<NumericUpDown>("VpChanfroLargura")!.Value = 0.3m;
        StudioHeadlessTests.Click(w.FindControl<Button>("BtnMeshChanfro")!);
        SceneMesh ch = v.Scene.EditObject!.Mesh;
        Assert.Equal(10, ch.Positions.Count);
        Assert.Contains(ch.Positions, p => Vector3.Distance(p, new Vector3(-1, -0.7f, -1)) < 1e-4f);
        Shot(w, "chanfro");
        Key1(w, Key.Z, RawInputModifiers.Control);
        Assert.Equal(8, v.Scene.EditObject!.Mesh.Positions.Count);

        // I: o inset da face de cima (modo face)
        Key1(w, Key.D3);
        SceneMesh m = v.Scene.EditObject!.Mesh;
        var cima = Enumerable.Range(0, m.Triangles.Count).Where(f => MeshOps.FaceNormal(m, m.Triangles[f]).Y < -0.5f).ToList();
        Assert.Equal(2, cima.Count);
        v.Scene.Edit!.Faces.UnionWith(cima);
        Key1(w, Key.I);
        Assert.Equal(12 + 8, v.Scene.EditObject!.Mesh.Triangles.Count);
        Shot(w, "inset");

        // H esconde as escolhidas, o escolher tudo as pula, Alt+H mostra de novo
        Key1(w, Key.H);
        Assert.Equal(2, v.Scene.Edit!.Ocultas.Count);
        v.Scene.Edit.SelectAll(v.Scene.EditObject!.Mesh);
        Assert.Equal(18, v.Scene.Edit.Faces.Count);
        Shot(w, "ocultas");
        Key1(w, Key.H, RawInputModifiers.Alt);
        Assert.Empty(v.Scene.Edit.Ocultas);

        // P: as 2 faces de dentro do inset viram um objeto novo, no mesmo lugar; um Ctrl+Z desfaz tudo
        v.Scene.Edit.Clear();
        v.Scene.Edit.Faces.UnionWith(cima);
        int objetos = v.Scene.Objects.Count;
        Key1(w, Key.P);
        Assert.Equal(objetos + 1, v.Scene.Objects.Count);
        SceneObject novo = v.Scene.Objects[^1];
        Assert.Equal(2, novo.Mesh.Triangles.Count);
        Assert.Equal(cube.Position, novo.Position);
        Assert.Equal(18, v.Scene.EditObject!.Mesh.Triangles.Count);
        Key1(w, Key.Z, RawInputModifiers.Control);
        Assert.Equal(objetos, v.Scene.Objects.Count);
        Assert.Equal(20, v.Scene.EditObject!.Mesh.Triangles.Count);
        w.Close();
    }
}
