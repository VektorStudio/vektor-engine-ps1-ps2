using System.Globalization;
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
/// Viewport 3D do Studio testado pela interface (Avalonia.Headless): abre arquivos reais exportados do Blender,
/// gira/move/aproxima com o mouse e o teclado como o usuário faria, troca o modo de exibição e compila para TMD.
/// Com a variável VP_SHOTS definida, salva as imagens do viewport nessa pasta para conferência visual.
/// </summary>
[Collection("Studio")]
public sealed class Viewport3DTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public Viewport3DTests()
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

    private static string Data(string name) => Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "tests", "Ps1Engine.Tests", "Data", "Modelos", name);

    private static (MainWindow W, Viewport3DControl V) Open()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return (w, v);
    }

    private static void Shot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "viewport_" + name + ".png"));
    }

    private static Point Center(Window w, Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;

    private static Button Button(Window w, string content) =>
        StudioHeadlessTests.BotoesDaJanela(w).First(b => (b.Content?.ToString() ?? "").StartsWith(content, StringComparison.Ordinal));

    [AvaloniaTheory]
    [InlineData("eixos_blender.obj", 1)]
    [InlineData("eixos_blender.glb", 1)]
    [InlineData("eixos_blender.ply", 1)]
    [InlineData("blender_dois_objetos.obj", 2)]
    [InlineData("blender_suzanne.glb", 1)]
    [InlineData("blender_suzanne.fbx", 1)]
    public void OpensBlenderFilesAndDrawsThem(string file, int objects)
    {
        var (w, v) = Open();
        w.LoadMeshIntoViewport(Data(file));
        w.CaptureRenderedFrame(); // força o desenho
        Assert.Equal(objects, v.Items.Count);
        Assert.True(v.LastDrawnTriangles > 0, "nenhum triângulo desenhado");
        Assert.Equal("🎮 Viewport 3D", w.AbaAtual?.Header);
        Assert.Contains("Último arquivo: " + file, w.FindControl<TextBlock>("VpModelInfo")!.Text, StringComparison.Ordinal);
        // enquadrado: o centro do modelo cai no meio do viewport
        var world = v.Items.SelectMany(i => i.Mesh.Positions.Select(p => Vector3.Transform(p, i.World))).ToList();
        var (min, max) = (world.Aggregate(Vector3.Min), world.Aggregate(Vector3.Max));
        ScreenPoint c = v.Camera.Project((min + max) / 2, (float)v.Bounds.Width, (float)v.Bounds.Height);
        Assert.InRange(c.X, v.Bounds.Width / 2 - 2, v.Bounds.Width / 2 + 2);
        Shot(w, Path.GetFileNameWithoutExtension(file) + "_" + Path.GetExtension(file).TrimStart('.'));
        w.Close();
    }

    [AvaloniaFact]
    public void MouseOrbitsPansAndZoomsLikeBlender()
    {
        var (w, v) = Open();
        w.LoadMeshIntoViewport(Data("blender_suzanne.glb"));
        Point c = Center(w, v);
        float yaw = v.Camera.Yaw;
        // botão do meio + arrastar 100 px = girar 40° (0,4°/pixel, padrão do Blender)
        w.MouseDown(c, MouseButton.Middle, RawInputModifiers.None);
        w.MouseMove(c + new Point(100, 0), RawInputModifiers.MiddleMouseButton);
        w.MouseUp(c + new Point(100, 0), MouseButton.Middle, RawInputModifiers.None);
        Assert.Equal((yaw + 40f) % 360f, v.Camera.Yaw, 2);
        // arrastar com o botão esquerdo no vazio também gira (para quem não tem botão do meio); em cima do objeto, move
        Point corner = v.TranslatePoint(new Point(20, 20), w)!.Value;
        w.MouseDown(corner, MouseButton.Left, RawInputModifiers.None);
        w.MouseMove(corner + new Point(0, 50), RawInputModifiers.LeftMouseButton);
        w.MouseUp(corner + new Point(0, 50), MouseButton.Left, RawInputModifiers.None);
        Assert.NotEqual(25f, v.Camera.Pitch);
        // Shift + arrastar = mover a vista; o alvo da câmera sai do lugar
        Vector3 target = v.Camera.Target;
        w.MouseDown(c, MouseButton.Middle, RawInputModifiers.Shift);
        w.MouseMove(c + new Point(80, 30), RawInputModifiers.MiddleMouseButton | RawInputModifiers.Shift);
        w.MouseUp(c + new Point(80, 30), MouseButton.Middle, RawInputModifiers.Shift);
        Assert.NotEqual(target, v.Camera.Target);
        // roda = zoom no passo 1,2
        float dist = v.Camera.Distance;
        w.MouseWheel(c, new Avalonia.Vector(0, 1), RawInputModifiers.None);
        Assert.Equal(dist / 1.2f, v.Camera.Distance, 3);
        Shot(w, "suzanne_girada");
        w.Close();
    }

    [AvaloniaFact]
    public void KeyboardViewsFollowTheBlenderKeymap()
    {
        var (w, v) = Open();
        w.LoadMeshIntoViewport(Data("blender_suzanne.glb"));
        Point c = Center(w, v);
        w.MouseDown(c, MouseButton.Left, RawInputModifiers.None); // foco no viewport
        w.MouseUp(c, MouseButton.Left, RawInputModifiers.None);
        w.KeyPress(Key.NumPad1, RawInputModifiers.None, PhysicalKey.NumPad1, null);
        Assert.Equal("Frente", v.Camera.ViewName);
        Shot(w, "suzanne_frente");
        w.KeyPress(Key.NumPad3, RawInputModifiers.None, PhysicalKey.NumPad3, null);
        Assert.Equal("Direita", v.Camera.ViewName);
        w.KeyPress(Key.D7, RawInputModifiers.None, PhysicalKey.Digit7, null); // fileira de cima, para teclados sem numérico
        Assert.Equal("Topo", v.Camera.ViewName);
        w.KeyPress(Key.NumPad1, RawInputModifiers.Control, PhysicalKey.NumPad1, null);
        Assert.Equal("Trás", v.Camera.ViewName);
        bool ortho = v.Camera.Orthographic;
        w.KeyPress(Key.NumPad5, RawInputModifiers.None, PhysicalKey.NumPad5, null);
        Assert.NotEqual(ortho, v.Camera.Orthographic);
        v.Camera.Distance = 1000;
        w.KeyPress(Key.Home, RawInputModifiers.None, PhysicalKey.Home, null);
        Assert.InRange(v.Camera.Distance, 1, 10); // Home enquadrou a Suzanne (~2,7 m)
        w.Close();
    }

    [AvaloniaFact]
    public void ToolbarButtonsChangeTheShading()
    {
        var (w, v) = Open();
        w.LoadMeshIntoViewport(Data("blender_dois_objetos.obj"));
        StudioHeadlessTests.Click(Button(w, "Arame"));
        Assert.Equal(ViewportShading.Wireframe, v.Shading);
        Shot(w, "dois_objetos_arame");
        StudioHeadlessTests.Click(Button(w, "Sólido + arame"));
        Assert.Equal(ViewportShading.SolidWire, v.Shading);
        Assert.True(v.Ps1Preview); // ligada por padrão
        StudioHeadlessTests.Click(Button(w, "Prévia PS1"));
        Assert.False(v.Ps1Preview);
        StudioHeadlessTests.Click(Button(w, "Prévia PS1"));
        Assert.True(v.Ps1Preview);
        StudioHeadlessTests.Click(Button(w, "Topo (7)")); // no menu Exibir ▾ (DSU8 c); só "Topo" acha outro botão
        Assert.Equal("Topo", v.Camera.ViewName);
        Shot(w, "dois_objetos_previa_ps1_topo");
        StudioHeadlessTests.Click(Button(w, "Sólido"));
        Assert.Equal(ViewportShading.Solid, v.Shading);
        w.Close();
    }

    [AvaloniaFact]
    public void CompileToTmdWritesARealModelWithPs1Axes()
    {
        var (w, _) = Open();
        w.LoadMeshIntoViewport(Data("eixos_blender.obj"));
        StudioHeadlessTests.Click(Button(w, "⚡ Compilar para TMD"));
        string tmd = Path.Combine(_project, "assets", "models", "cubodesl.tmd"); // nome do objeto ativo (CuboDeslocado)
        Assert.True(File.Exists(tmd), StudioHeadlessTests.LogText(w));
        var mesh = TmdMesh.Parse(File.ReadAllBytes(tmd));
        Assert.Equal(12, mesh.Triangles.Count);
        Assert.All(mesh.Vertices, p => Assert.True(p.Y < 0)); // acima do chão no PS1
        w.Close();
    }

    [AvaloniaFact]
    public void BigModelOpensAndCompilesWithTheSuggestedScale()
    {
        string obj = Path.Combine(_project, "assets", "source", "esfera_grande.obj");
        File.WriteAllText(obj, "v -40 0 0\nv 40 0 0\nv 0 40 0\nv 0 0 40\nf 1 2 3\nf 1 3 4\n");
        var (w, v) = Open();
        w.LoadMeshIntoViewport(obj);
        Assert.Single(v.Items); // antes: "malha inválida" e nada na tela
        Assert.Equal("0.799", w.FindControl<TextBox>("VpScaleBox")!.Text);
        Assert.StartsWith("✔", w.FindControl<TextBlock>("VpPs1Report")!.Text, StringComparison.Ordinal);
        w.FindControl<TextBox>("VpScaleBox")!.Text = "1";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("✖", w.FindControl<TextBlock>("VpPs1Report")!.Text, StringComparison.Ordinal);
        StudioHeadlessTests.Click(Button(w, "Usar sugerida"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("✔", w.FindControl<TextBlock>("VpPs1Report")!.Text, StringComparison.Ordinal);
        StudioHeadlessTests.Click(Button(w, "⚡ Compilar para TMD"));
        Assert.True(File.Exists(Path.Combine(_project, "assets", "models", "esfera_g.tmd")), StudioHeadlessTests.LogText(w));
        w.Close();
    }

    [AvaloniaFact]
    public void FbxFromBlenderOpensWithItsHierarchy()
    {
        var (w, v) = Open();
        w.LoadMeshIntoViewport(Data("hierarquia_blender.fbx"));
        Assert.Single(v.Items);
        Assert.Contains("(FBX 7.", w.FindControl<TextBlock>("VpModelInfo")!.Text, StringComparison.Ordinal);
        Shot(w, "hierarquia_fbx");
        w.Close();
    }

    [AvaloniaFact]
    public void BrokenFileShowsTheReasonAndKeepsTheViewportUsable()
    {
        string bad = Path.Combine(_project, "assets", "source", "quebrado.fbx");
        File.WriteAllText(bad, "texto qualquer");
        var (w, v) = Open();
        w.LoadMeshIntoViewport(Data("blender_suzanne.glb"));
        w.LoadMeshIntoViewport(bad);
        Assert.Single(v.Items); // o modelo anterior continua aberto
        Assert.Contains("Não foi possível abrir 'quebrado.fbx'", StudioHeadlessTests.LogText(w), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void CodeFilesOpenInTheEditorTab()
    {
        var (w, _) = Open();
        w.SelectMainTab("📝");
        string header = w.AbaAtual!.Header!.ToString()!;
        Assert.StartsWith("📝 Editor", header, StringComparison.Ordinal); // antes o índice 1 abria o Grafo de Salas
        w.Close();
    }
}
