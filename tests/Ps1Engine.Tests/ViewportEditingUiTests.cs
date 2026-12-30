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
/// Capítulo 2 do viewport pela interface (Studio sem janela): seleção com o mouse, G/R/S com eixo e número,
/// cancelar, duplicar, apagar, desfazer, gizmo arrastável, painel de propriedades, lista de objetos, pai/filho,
/// adicionar formas, salvar/abrir cena e compilar a cena para TMD. Imagens em VP_SHOTS, se definido.
/// </summary>
[Collection("Studio")]
public sealed class ViewportEditingUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportEditingUiTests()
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

    private static (MainWindow W, Viewport3DControl V) Open()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        v.Camera.Target = Vector3.Zero;
        v.Camera.Distance = 12;
        v.Camera.SetView(ViewPreset.Front);
        return (w, v);
    }

    private static void Shot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "edicao_" + name + ".png"));
    }

    /// <summary>Ponto da janela onde aparece um ponto do mundo.</summary>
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
        [Key.G] = PhysicalKey.G, [Key.R] = PhysicalKey.R, [Key.S] = PhysicalKey.S, [Key.X] = PhysicalKey.X, [Key.Y] = PhysicalKey.Y,
        [Key.Z] = PhysicalKey.Z, [Key.D] = PhysicalKey.D, [Key.A] = PhysicalKey.A, [Key.H] = PhysicalKey.H, [Key.P] = PhysicalKey.P,
        [Key.Enter] = PhysicalKey.Enter, [Key.Escape] = PhysicalKey.Escape, [Key.Delete] = PhysicalKey.Delete,
        [Key.D0] = PhysicalKey.Digit0, [Key.D1] = PhysicalKey.Digit1, [Key.D2] = PhysicalKey.Digit2, [Key.D3] = PhysicalKey.Digit3,
        [Key.D5] = PhysicalKey.Digit5, [Key.D9] = PhysicalKey.Digit9, [Key.OemMinus] = PhysicalKey.Minus, [Key.OemPeriod] = PhysicalKey.Period,
    };

    private static void Keys(Window w, params Key[] keys)
    {
        foreach (Key k in keys) w.KeyPress(k, RawInputModifiers.None, Physical[k], null);
    }

    private static void Key1(Window w, Key k, RawInputModifiers mods) => w.KeyPress(k, mods, Physical[k], null);

    private static void AssertVec(Vector3 expected, Vector3 actual, float tol = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < tol, $"esperado {expected}, veio {actual}");

    private static Button Button(Window w, string content) =>
        StudioHeadlessTests.BotoesDaJanela(w).First(b => (b.Content?.ToString() ?? "").Contains(content, StringComparison.Ordinal));

    [AvaloniaFact]
    public void ClickSelectsShiftClickAddsAndEmptyClickClears()
    {
        var (w, v) = Open();
        SceneObject a = w.AddPrimitive("Cubo");
        a.Position = new Vector3(-3, 0, 0);
        SceneObject b = w.AddPrimitive("Esfera");
        b.Position = new Vector3(3, 0, 0);
        v.Scene.NotifyChanged();
        Click(w, ScreenOf(w, v, a.Position));
        Assert.Equal(a.Id, v.Scene.ActiveId);
        Assert.Single(v.Scene.Selected);
        Click(w, ScreenOf(w, v, b.Position), RawInputModifiers.Shift);
        Assert.Equal(2, v.Scene.Selected.Count);
        Assert.Equal(b.Id, v.Scene.ActiveId);
        Shot(w, "selecao_dupla");
        Click(w, ScreenOf(w, v, new Vector3(0, -4, 0)));
        Assert.Empty(v.Scene.Selected);
        w.Close();
    }

    [AvaloniaFact]
    public void KeyboardGrabRotateScaleWithAxisAndNumbers()
    {
        var (w, v) = Open();
        SceneObject cube = w.AddPrimitive("Cubo");
        Click(w, ScreenOf(w, v, cube.Position));
        Keys(w, Key.G, Key.X, Key.D2, Key.Enter); // G X 2 Enter: 2 m em X
        AssertVec(new Vector3(2, 0, 0), cube.Position);
        Assert.Equal("2", w.FindControl<TextBox>("VpPosX")!.Text);
        Keys(w, Key.R, Key.Y, Key.D9, Key.D0, Key.Enter); // R Y 90 Enter
        Assert.Equal(90f, cube.RotationDegrees.Y, 3);
        Keys(w, Key.S, Key.Z, Key.D3, Key.Enter); // S Z 3 Enter
        AssertVec(new Vector3(1, 1, 3), cube.Scale);
        Keys(w, Key.G, Key.Y, Key.OemMinus, Key.D1, Key.Escape); // Esc cancela: nada muda
        AssertVec(new Vector3(2, 0, 0), cube.Position);
        Assert.Null(v.Session);
        Shot(w, "cubo_transformado");
        w.Close();
    }

    [AvaloniaFact]
    public void DuplicateDeleteAndUndoFromKeyboardAndToolbar()
    {
        var (w, v) = Open();
        SceneObject cube = w.AddPrimitive("Cubo");
        Click(w, ScreenOf(w, v, cube.Position));
        Key1(w, Key.D, RawInputModifiers.Shift); // Shift+D duplica e já começa a mover
        Assert.NotNull(v.Session);
        Keys(w, Key.X, Key.D3, Key.Enter);
        Assert.Equal(2, v.Scene.Objects.Count);
        SceneObject copy = v.Scene.Objects.Single(o => o.Id != cube.Id);
        Assert.Equal("Cubo.001", copy.Name);
        AssertVec(new Vector3(3, 0, 0), copy.Position);
        Keys(w, Key.X); // X apaga o selecionado (a cópia)
        Assert.Single(v.Scene.Objects);
        Key1(w, Key.Z, RawInputModifiers.Control); // Ctrl+Z traz de volta
        Assert.Equal(2, v.Scene.Objects.Count);
        StudioHeadlessTests.Click(Button(w, "↶ Desfazer")); // botão da barra desfaz o "mover"
        AssertVec(Vector3.Zero, v.Scene.Objects.Single(o => o.Name == "Cubo.001").Position);
        StudioHeadlessTests.Click(w.FindControl<Button>("BtnDesfazerGeral")!); // botão de cima da janela também, na aba do viewport
        Assert.Single(v.Scene.Objects);
        w.Close();
    }

    [AvaloniaFact]
    public void DraggingTheMoveGizmoArrowMovesOnlyOnThatAxis()
    {
        var (w, v) = Open();
        v.Camera.Yaw = 30;
        v.Camera.Pitch = 25;
        SceneObject cube = w.AddPrimitive("Cubo");
        StudioHeadlessTests.Click(Button(w, "Mover (G)"));
        Assert.Equal(ViewportTool.Move, v.Tool);
        // ponta da seta X do gizmo (80 px na tela a partir do centro do objeto)
        ScreenPoint c = v.Camera.Project(cube.Position, (float)v.Bounds.Width, (float)v.Bounds.Height);
        float worldLen = Viewport3DControl.GizmoPixels * v.Camera.WorldPerPixel((float)v.Bounds.Height) * c.Depth / v.Camera.Distance;
        Point tip = ScreenOf(w, v, cube.Position + Vector3.UnitX * worldLen * 0.9f);
        Point far = ScreenOf(w, v, cube.Position + Vector3.UnitX * (worldLen * 0.9f + 2f));
        w.MouseDown(tip, MouseButton.Left, RawInputModifiers.None);
        Assert.NotNull(v.Session);
        Assert.Equal(AxisLock.X, v.Session!.Lock);
        w.MouseMove(far, RawInputModifiers.LeftMouseButton);
        Shot(w, "gizmo_mover_x");
        w.MouseUp(far, MouseButton.Left, RawInputModifiers.None);
        Assert.Null(v.Session);
        Assert.Equal(2f, cube.Position.X, 2); // exato: interseção do raio com o eixo
        Assert.Equal(0f, cube.Position.Y, 4);
        Assert.Equal(0f, cube.Position.Z, 4);
        w.Close();
    }

    [AvaloniaFact]
    public void DraggingAnObjectMovesItOnTheFloorAndAltMovesItUp()
    {
        var (w, v) = Open();
        v.Camera.Yaw = 30;
        v.Camera.Pitch = 35; // vista de cima em ângulo: o chão aparece
        SceneObject cube = w.AddPrimitive("Cubo");
        v.Scene.DeselectAll();
        Point at = ScreenOf(w, v, cube.Position);
        // clique sem arrastar: só seleciona
        Click(w, at);
        Assert.True(v.Scene.IsSelected(cube.Id));
        AssertVec(Vector3.Zero, cube.Position);
        // arrastar o objeto: anda pelo chão (Y não muda), soltar confirma
        Point to = ScreenOf(w, v, new Vector3(2, 0, 1));
        w.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
        w.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Assert.NotNull(v.Session);
        Assert.Equal(AxisLock.PlaneY, v.Session!.Lock);
        w.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
        Assert.Null(v.Session);
        Assert.Equal(0f, cube.Position.Y, 4);
        Assert.True(Vector3.Distance(cube.Position, new Vector3(2, 0, 1)) < 0.05f, $"foi para {cube.Position}");
        Shot(w, "arrastar_objeto");
        // Alt + arrastar: só na vertical
        Vector3 before = cube.Position;
        Point here = ScreenOf(w, v, cube.Position);
        w.MouseDown(here, MouseButton.Left, RawInputModifiers.Alt);
        w.MouseMove(here + new Point(0, -60), RawInputModifiers.LeftMouseButton | RawInputModifiers.Alt);
        w.MouseUp(here + new Point(0, -60), MouseButton.Left, RawInputModifiers.Alt);
        Assert.Equal(before.X, cube.Position.X, 4);
        Assert.Equal(before.Z, cube.Position.Z, 4);
        Assert.True(cube.Position.Y < before.Y - 0.1f, "subiu (Y para baixo)");
        // desfazer volta ao chão, no lugar do arrasto
        v.Scene.Undo(); // o desfazer recria os objetos: busca pelo id
        Assert.Equal(before, v.Scene.Find(cube.Id)!.Position);
        // arrastar no vazio continua girando a câmera
        float yaw = v.Camera.Yaw;
        Point empty = v.TranslatePoint(new Point(20, 20), w)!.Value;
        w.MouseDown(empty, MouseButton.Left, RawInputModifiers.None);
        w.MouseMove(empty + new Point(80, 0), RawInputModifiers.LeftMouseButton);
        w.MouseUp(empty + new Point(80, 0), MouseButton.Left, RawInputModifiers.None);
        Assert.NotEqual(yaw, v.Camera.Yaw);
        Assert.Equal(before, v.Scene.Find(cube.Id)!.Position);
        w.Close();
    }

    [AvaloniaFact]
    public void PropertyPanelEditsTheActiveObject()
    {
        var (w, v) = Open();
        SceneObject cube = w.AddPrimitive("Cubo");
        w.FindControl<TextBox>("VpPosY")!.Text = "-1.5";
        w.FindControl<TextBox>("VpRotZ")!.Text = "45";
        w.FindControl<TextBox>("VpObjName")!.Text = "Caixa";
        w.ApplyObjectProperties();
        AssertVec(new Vector3(0, -1.5f, 0), cube.Position);
        Assert.Equal(45f, cube.RotationDegrees.Z, 3);
        Assert.Equal("Caixa", cube.Name);
        Assert.Equal("Editar propriedades", v.Scene.LastUndoLabel);
        w.FindControl<TextBox>("VpPosX")!.Text = "abc"; // inválido: nada muda
        w.ApplyObjectProperties();
        Assert.Equal(0f, cube.Position.X);
        w.Close();
    }

    [AvaloniaFact]
    public void OutlinerShowsHierarchyAndSelectsObjects()
    {
        var (w, v) = Open();
        SceneObject parent = w.AddPrimitive("Cubo");
        SceneObject child = w.AddPrimitive("Esfera");
        child.Position = new Vector3(0, -3, 0);
        v.Scene.SelectOnly(child.Id);
        v.Scene.ToggleSelect(parent.Id); // pai por último = ativo
        v.Focus();
        Key1(w, Key.P, RawInputModifiers.Control); // Ctrl+P
        Assert.Equal(parent.Id, child.ParentId);
        var list = w.FindControl<ListBox>("VpOutliner")!;
        var names = ((List<string>)list.ItemsSource!).ToList();
        Assert.StartsWith("● Cubo", names[0], StringComparison.Ordinal);
        Assert.Contains("└ ● Esfera", names[1], StringComparison.Ordinal); // filho recuado abaixo do pai
        list.SelectedItems!.Clear();
        list.SelectedItems.Add(names[1]);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(child.Id, v.Scene.ActiveId);
        // mover o pai leva o filho
        v.Scene.SelectOnly(parent.Id);
        v.Focus();
        Keys(w, Key.G, Key.X, Key.D5, Key.Enter);
        AssertVec(new Vector3(5, -3, 0), v.Scene.WorldPosition(child));
        Shot(w, "hierarquia");
        w.Close();
    }

    [AvaloniaFact]
    public void HideRevealAndSelectAllFromKeyboard()
    {
        var (w, v) = Open();
        SceneObject a = w.AddPrimitive("Cubo");
        SceneObject b = w.AddPrimitive("Cone");
        v.Focus();
        Keys(w, Key.A);
        Assert.Equal(2, v.Scene.Selected.Count);
        Key1(w, Key.A, RawInputModifiers.Alt);
        Assert.Empty(v.Scene.Selected);
        v.Scene.SelectOnly(a.Id);
        Keys(w, Key.H);
        Assert.True(a.Hidden);
        Assert.Single(v.Items);
        Key1(w, Key.H, RawInputModifiers.Alt);
        Assert.False(a.Hidden);
        Assert.False(b.Hidden);
        w.Close();
    }

    [AvaloniaFact]
    public void SceneSavesAndOpensAgain()
    {
        var (w, v) = Open();
        SceneObject cube = w.AddPrimitive("Cubo");
        cube.Position = new Vector3(1, -2, 3);
        w.AddPrimitive("Cilindro");
        string? path = w.SaveViewportScene();
        Assert.NotNull(path);
        Assert.StartsWith(Path.Combine(_project, "scenes"), path, StringComparison.OrdinalIgnoreCase);
        StudioHeadlessTests.Click(Button(w, "🗋 Nova cena"));
        Assert.Empty(v.Scene.Objects);
        Assert.True(w.OpenViewportScene(path!));
        Assert.Equal(2, v.Scene.Objects.Count);
        AssertVec(new Vector3(1, -2, 3), v.Scene.Objects.Single(o => o.Name == "Cubo").Position);
        w.Close();
    }

    [AvaloniaFact]
    public void CompileSceneToTmdAppliesTransforms()
    {
        var (w, v) = Open();
        SceneObject cube = w.AddPrimitive("Cubo");
        v.Focus();
        Keys(w, Key.G, Key.Y, Key.OemMinus, Key.D3, Key.Enter); // sobe 3 m (Y negativo no PS1)
        StudioHeadlessTests.Click(Button(w, "⚡ Compilar para TMD"));
        string tmd = Path.Combine(_project, "assets", "models", "cubo.tmd");
        Assert.True(File.Exists(tmd), StudioHeadlessTests.LogText(w));
        var mesh = TmdMesh.Parse(File.ReadAllBytes(tmd));
        Assert.All(mesh.Vertices, p => Assert.InRange(p.Y, -4 * 1024 - 1, -2 * 1024 + 1)); // cubo de 2 m centrado em Y = -3 m
        w.Close();
    }
}
