using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O editor de UV pela interface do PS1 (item 3 das ferramentas estilo Blender): o humanoide de teste abre na janela,
/// clicar escolhe o ponto (com os cantos que estão no mesmo lugar), arrastar move de texel em texel, a ilha gira 90°,
/// encaixar no pixel deixa os bytes exatos, Ctrl+Z desfaz dentro da janela e o Aplicar troca a malha na cena com
/// desfazer. Imagem em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class UvEditorUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public UvEditorUiTests()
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

    [AvaloniaFact]
    public void EditorDeUvPeloInspetor()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        SceneDocument cena = w.FindControl<Viewport3DControl>("Viewport3D")!.Scene;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        // sem objeto: não abre
        Assert.Null(w.AbrirEditorUv());
        SceneObject o = w.AddUvHumanoid()!;
        SceneMesh antes = o.Mesh;
        UvEditorWindow ed = w.AbrirEditorUv()!;
        ed.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        UvEditorControl uv = ed.Uv;
        Assert.Equal(antes.Triangles.Count(t => t.Uv != null), uv.Faces.Count);
        Assert.Equal(256, uv.TexWidth); // a textura de teste
        Assert.Contains("ilhas", ed.InfoText);

        // clicar no canto A da 1ª face escolhe o ponto (e os cantos do mesmo vértice no mesmo lugar)
        var c0 = new UvCorner(uv.Faces[0], 0);
        Point Tela(Vector2 p) => uv.TranslatePoint(uv.ToScreen(p), ed)!.Value;
        Vector2 p0 = UvEditing.Get(ed.Malha, c0);
        var pedidos = new List<Vector2>();
        uv.MoveRequested += d => pedidos.Add(d * 256);
        ed.MouseDown(Tela(p0), MouseButton.Left);
        ed.MouseUp(Tela(p0), MouseButton.Left);
        Assert.Equal(UvEditing.Coincident(ed.Malha, c0, uv.Faces).ToHashSet(), uv.Selected);
        Assert.Contains("byte", ed.InfoText);

        // arrastar 10 texels para a direita: com o encaixe ligado, anda exatamente 10/256
        double texelPx = uv.ToScreen(new Vector2(1f / 256, 0)).X - uv.ToScreen(Vector2.Zero).X;
        // (começa 5 px abaixo do ponto, dentro do raio: no mesmo lugar do clique de antes seria um duplo clique, que escolhe a ilha)
        Point de = Tela(p0) + new Point(0, 5), ate = new(de.X + 10 * texelPx + texelPx * 0.3, de.Y);
        ed.MouseDown(de, MouseButton.Left);
        ed.MouseMove(new Point(de.X + 5 * texelPx, de.Y));
        ed.MouseMove(ate);
        ed.MouseUp(ate, MouseButton.Left);
        Vector2 p1 = UvEditing.Get(ed.Malha, c0);
        Assert.Equal(10f, (p1.X - p0.X) * 256, 3);
        Assert.Equal(p0.Y, p1.Y, 5);
        Assert.Equal([new Vector2(10, 0)], pedidos); // o clique sem arrastar não move nada
        // Ctrl+Z na janela desfaz o arraste; Ctrl+Y refaz
        ed.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        Assert.Equal(p0, UvEditing.Get(ed.Malha, c0));
        ed.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, null);
        Assert.Equal(p1, UvEditing.Get(ed.Malha, c0));

        // a ilha da 1ª face: gira 90° e a caixa dela troca largura por altura
        uv.SelectIsland(uv.Faces[0]);
        List<int> ilha = UvEditing.IslandOf(ed.Malha, uv.Faces[0], uv.Faces);
        Assert.True(ilha.Count > 1);
        (Vector2 lo, Vector2 hi) Caixa() => (uv.Selected.Select(c => UvEditing.Get(ed.Malha, c)).Aggregate(Vector2.Min), uv.Selected.Select(c => UvEditing.Get(ed.Malha, c)).Aggregate(Vector2.Max));
        var (lo0, hi0) = Caixa();
        Assert.True(ed.Girar(90));
        var (lo1, hi1) = Caixa();
        Assert.Equal(hi0.X - lo0.X, hi1.Y - lo1.Y, 4);
        Assert.Equal(hi0.Y - lo0.Y, hi1.X - lo1.X, 4);
        // encaixar no pixel: nenhum canto escolhido fora do meio do texel
        ed.Encaixar();
        Assert.Equal(0, UvEditing.ForaDoTexel(ed.Malha, uv.Selected, 256, 256));

        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        ed.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "editor_uv.png"));

        // aplicar: a malha da cena fica com a UV nova; Ctrl+Z na cena volta a de antes
        StudioHeadlessTests.Click(ed.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "BtnAplicarUv"));
        Assert.True(ed.Aplicado);
        SceneObject depois = cena.Find(o.Id)!;
        Assert.Equal(UvEditing.Get(ed.Malha, c0), UvEditing.Get(depois.Mesh, c0));
        Assert.NotEqual(UvEditing.Get(antes, c0), UvEditing.Get(depois.Mesh, c0));
        Assert.Equal("Editar UV", cena.Undo());
        Assert.Equal(UvEditing.Get(antes, c0), UvEditing.Get(cena.Find(o.Id)!.Mesh, c0));
        ed.Close();
        w.Close();
    }
}
