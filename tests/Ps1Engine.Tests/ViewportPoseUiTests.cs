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
/// As ferramentas de pose pela interface (item 5 das ferramentas estilo Blender): o 🦾 IK (arrastar o antebraço leva a
/// mão ao mouse, Ctrl+Z desfaz o arraste inteiro), os grupos de peças, Ctrl+C e Ctrl+Shift+V (a pose do braço esquerdo
/// no direito) e o personagem aberto de fora do characters/ gravado de volta na origem, com a textura. Imagem em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class ViewportPoseUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportPoseUiTests()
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

    private static Point ScreenOf(Window w, Viewport3DControl v, Vector3 world)
    {
        ScreenPoint p = v.Camera.Project(world, (float)v.Bounds.Width, (float)v.Bounds.Height);
        return v.TranslatePoint(new Point(p.X, p.Y), w)!.Value;
    }

    private static Button Button(Window w, string content) =>
        StudioHeadlessTests.BotoesDaJanela(w).First(b => (b.Content?.ToString() ?? "").Contains(content, StringComparison.Ordinal));

    [AvaloniaFact]
    public void IkGruposEColarEspelhadoPelaInterface()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SceneObject root = w.AddCharacter("Humano");
        v.Camera.Target = new Vector3(0, -1.0f, 0);
        v.Camera.Distance = 3.2f;
        v.Camera.SetView(ViewPreset.Front);
        v.Camera.Orthographic = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        // os grupos na lista e escolher um
        var combo = w.FindControl<ComboBox>("VpGrupoCombo")!;
        Assert.Equal(["Cabeça e tronco", "Braço esquerdo", "Braço direito", "Perna esquerda", "Perna direita"], (List<string>)combo.ItemsSource!);
        Assert.Equal(2, w.EscolherGrupo("Braço esquerdo"));
        PartGroup be = CharacterPose.Groups(v.Scene, root).Single(g => g.Name == "Braço esquerdo");
        Assert.All(be.Parts, p => Assert.True(v.Scene.IsSelected(p.Id)));

        // IK: ligar e arrastar o antebraço esquerdo; a mão vai para onde o mouse soltou
        StudioHeadlessTests.Click(Button(w, "🦾 IK"));
        Assert.True(v.IkLigado);
        IkChain c = CharacterPose.ChainFor(v.Scene, be.Parts[1])!;
        Vector3 mao = CharacterPose.TipWorld(v.Scene, c.Lower)!.Value;
        Vector3 meio = (v.Scene.WorldPosition(c.Lower) + mao) / 2; // apertar no meio do antebraço
        Vector3 alvo = mao + new Vector3(-0.15f, -0.35f, 0); // para fora e para cima, no plano da vista de frente
        Point a = ScreenOf(w, v, meio), b = ScreenOf(w, v, alvo);
        w.MouseDown(a, MouseButton.Left);
        w.MouseMove(a + new Point(5, 0));
        w.MouseMove(b);
        w.MouseUp(b, MouseButton.Left);
        Vector3 maoDepois = CharacterPose.TipWorld(v.Scene, CharacterPose.ChainFor(v.Scene, v.Scene.Find(c.Lower.Id)!)!.Lower)!.Value;
        Assert.True(MathF.Abs(maoDepois.X - alvo.X) < 0.02f && MathF.Abs(maoDepois.Y - alvo.Y) < 0.02f, $"a mão foi para {maoDepois}, o alvo era {alvo}");
        Assert.True(v.Scene.IsSelected(c.Lower.Id));
        // Ctrl+Z desfaz o arraste inteiro (um passo só)
        v.Focus();
        w.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        Vector3 maoDesfeita = CharacterPose.TipWorld(v.Scene, v.Scene.Find(c.Lower.Id)!)!.Value;
        Assert.True(Vector3.Distance(mao, maoDesfeita) < 1e-3f, $"o desfazer deixou a mão em {maoDesfeita}");
        // de novo, para copiar
        w.MouseDown(a, MouseButton.Left);
        w.MouseMove(a + new Point(5, 0));
        w.MouseMove(b);
        w.MouseUp(b, MouseButton.Left);
        StudioHeadlessTests.Click(Button(w, "🦾 IK"));
        Assert.False(v.IkLigado);

        // Ctrl+C no braço esquerdo, Ctrl+Shift+V: o direito fica em espelho
        w.EscolherGrupo("Braço esquerdo");
        v.Focus();
        w.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
        Assert.Equal(2, w.PoseCopiada!.Count);
        w.KeyPress(Key.V, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.V, null);
        var parts = CharacterRig.Parts(v.Scene, v.Scene.Find(root.Id)!).ToDictionary(p => p.Id);
        SceneObject bracoE = parts[c.Upper.Id], bracoD = parts.Values.Single(p => p.Name == CharacterPose.MirrorName(bracoE.Name));
        Assert.Equal(bracoE.RotationDegrees.X, bracoD.RotationDegrees.X, 3);
        Assert.Equal(SceneDocument.WrapDegrees(-bracoE.RotationDegrees.Y), bracoD.RotationDegrees.Y, 3);
        Assert.Equal(SceneDocument.WrapDegrees(-bracoE.RotationDegrees.Z), bracoD.RotationDegrees.Z, 3);
        Vector3 me = CharacterPose.TipWorld(v.Scene, parts[c.Lower.Id])!.Value;
        Vector3 md = CharacterPose.TipWorld(v.Scene, parts.Values.Single(p => p.Name == CharacterPose.MirrorName(c.Lower.Name)))!.Value;
        Assert.True(MathF.Abs(me.X + md.X) < 0.01f && MathF.Abs(me.Y - md.Y) < 0.01f, $"as mãos não ficaram em espelho: {me} e {md}");
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "pose_espelhada.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void AbrirDeForaEGravarNaOrigemGuardaTudo()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        // um personagem fora do characters/, com textura numa peça (como os de ferramentas/ do Hollow Creek)
        var doc = new SceneDocument();
        List<SceneObject> objs = doc.AddGroup(CharacterPresets.Create("Humano", Vector3.Zero), "t");
        objs[2].Texture = new Ps1Engine.Core.Textures.ObjectTexture("pele", 2f);
        string origem = Path.Combine(_project, "ferramentas_teste", "heroi.ps1char.json");
        Directory.CreateDirectory(Path.GetDirectoryName(origem)!);
        SceneFile.SaveObjects(objs, origem);

        SceneObject? root = w.AbrirPersonagemDe(origem);
        Assert.NotNull(root);
        Assert.Equal(Path.GetFullPath(origem), w.OrigemDoPersonagem);
        Assert.True(w.FindControl<Button>("BtnGravarOrigem")!.IsEnabled);
        SceneObject peca = CharacterRig.Parts(v.Scene, root!).Single(p => p.Name == objs[2].Name);
        Assert.Equal("pele", peca.Texture?.Name); // a textura veio junto (o menu antigo a perdia)
        peca.RotationDegrees = new Vector3(0, 0, 33);
        Assert.Equal(Path.GetFullPath(origem), w.GravarNaOrigem());
        List<SceneObject> lido = SceneFile.Load(origem);
        SceneObject l = lido.Single(o => o.Name == objs[2].Name);
        Assert.Equal(33f, l.RotationDegrees.Z, 3);
        Assert.Equal("pele", l.Texture?.Name);
        Assert.Equal(objs.Count, lido.Count);
        Assert.False(File.Exists(Path.Combine(_project, "characters", "humano.ps1char.json"))); // não escreveu no characters/
        w.Close();
    }
}
