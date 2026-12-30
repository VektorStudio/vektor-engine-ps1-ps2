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
/// A folha de chaves pela interface (item 6 das ferramentas estilo Blender): clicar no losango do Resumo escolhe as
/// chaves do quadro, arrastar move de quadro em quadro (Ctrl+Z desfaz), a suavização pela lista, X apaga, Ctrl+C e
/// Ctrl+V colam no quadro atual, o ciclo espelhado e o fantasma no Viewport. Imagem em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class ViewportFolhaDeChavesUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportFolhaDeChavesUiTests()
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
    public void FolhaDeChavesFantasmaECicloPelaInterface()
    {
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SceneObject root = w.AddCharacter("Humano");
        // um clipe novo de 20 quadros: a pose de agora no 0 e o braço erguido no 10
        w.NewClip();
        var frames = w.FindControl<TextBox>("VpClipFrames")!;
        frames.Text = "20";
        w.ApplyClipFields();
        w.SetAnimFrame(10);
        SceneObject braco = CharacterRig.Parts(v.Scene, root).Single(p => p.Name == "BraçoE");
        v.Scene.SelectOnly(braco.Id);
        braco.RotationDegrees = new Vector3(0, 0, 60);
        Assert.True(w.InsertKey());
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var folha = w.FindControl<DopeSheetControl>("VpDopeSheet")!;
        Assert.False(w.FolhaVisivel); // desligada de começo: não tira o espaço do Viewport
        StudioHeadlessTests.Click(w.FindControl<Button>("BtnFolha")!);
        Assert.True(w.FolhaVisivel);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(v.Bounds.Height > 150, $"o Viewport ficou com {v.Bounds.Height} px de altura (a linha do tempo com {w.FindControl<Border>("VpTimeline")!.Bounds.Height} px)");
        Assert.Contains("BraçoE", folha.Rows);
        Point P(int frame, int row) => folha.TranslatePoint(new Point(folha.XOf(frame), DopeSheetControl.YOf(row)), w)!.Value;

        // clicar no losango do Resumo no quadro 10 escolhe a chave do braço
        w.MouseDown(P(10, 0), MouseButton.Left);
        w.MouseUp(P(10, 0), MouseButton.Left);
        Assert.Equal([new KeyRef("BraçoE", 10)], folha.Selected);
        // arrastar para o 14
        w.MouseDown(P(10, 0), MouseButton.Left);
        w.MouseMove(P(12, 0));
        w.MouseMove(P(14, 0));
        w.MouseUp(P(14, 0), MouseButton.Left);
        AnimationClip clip = w.ActiveClip!;
        Assert.Equal([0, 14], clip.Tracks["BraçoE"].Select(k => k.Frame));
        Assert.Equal([new KeyRef("BraçoE", 14)], folha.Selected);
        // Ctrl+Z desfaz o arraste
        v.Focus();
        w.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        Assert.Equal([0, 10], w.ActiveClip!.Tracks["BraçoE"].Select(k => k.Frame));

        // a suavização pela lista vale para a escolhida e muda o meio do trecho
        folha.Select([new KeyRef("BraçoE", 0)]);
        var ease = w.FindControl<ComboBox>("VpEaseCombo")!;
        ease.SelectedIndex = (int)KeyEase.Constante;
        Assert.Equal(KeyEase.Constante, w.ActiveClip!.Tracks["BraçoE"][0].Ease);
        w.SetAnimFrame(9);
        float z0 = SceneDocument.WrapDegrees(w.ActiveClip!.Tracks["BraçoE"][0].RotationDegrees.Z);
        Assert.Equal(z0, SceneDocument.WrapDegrees(CharacterRig.Parts(v.Scene, v.Scene.Find(root.Id)!).Single(p => p.Name == "BraçoE").RotationDegrees.Z), 2); // segura até o 10

        // Ctrl+C na folha e Ctrl+V no quadro 15; X apaga
        folha.Select([new KeyRef("BraçoE", 10)]);
        folha.Focus();
        w.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
        Assert.Single(w.ChavesCopiadas!);
        w.SetAnimFrame(15);
        folha.Focus();
        w.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, null);
        Assert.Equal([0, 10, 15], w.ActiveClip!.Tracks["BraçoE"].Select(k => k.Frame));
        folha.Select([new KeyRef("BraçoE", 15)]);
        folha.Focus();
        w.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, null);
        Assert.Equal([0, 10], w.ActiveClip!.Tracks["BraçoE"].Select(k => k.Frame));

        // o fantasma: as chaves vizinhas em arame no Viewport
        w.SetAnimFrame(5);
        StudioHeadlessTests.Click(w.FindControl<Button>("BtnFantasma")!);
        Assert.True(w.FantasmaLigado);
        Assert.NotEmpty(v.Fantasmas);
        Assert.Equal((0, 10), (MainWindow.ChavesVizinhas(w.ActiveClip!, 5).Antes, MainWindow.ChavesVizinhas(w.ActiveClip!, 5).Depois));
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "folha_de_chaves.png"));
        StudioHeadlessTests.Click(w.FindControl<Button>("BtnFantasma")!);
        Assert.Empty(v.Fantasmas);

        // o ciclo espelhado: a chave do braço esquerdo erguido vai para o 5 e vira a do direito no 15
        folha.Select([new KeyRef("BraçoE", 10)]);
        Assert.Equal(1, w.MoverChaves(-5));
        Assert.True(w.CicloEspelhado());
        AnimationClip c = w.ActiveClip!;
        Assert.Equal(SceneDocument.WrapDegrees(-60), c.Tracks["BraçoD"].Single(k => k.Frame == 15).RotationDegrees.Z, 3);
        Assert.Equal(60, c.Tracks["BraçoE"].Single(k => k.Frame == 5).RotationDegrees.Z, 3);
        Assert.True(c.Loop);
        w.Close();
    }
}
