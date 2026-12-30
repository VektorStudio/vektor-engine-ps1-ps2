using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O "Material do console" pela interface do PS1 (item 7 das ferramentas estilo Blender): o botão 🎨 Material abre a
/// janela sobre o objeto escolhido; trocar a textura, a repetição, a mistura e o reflexo muda o objeto da cena (com
/// desfazer) e o resumo do custo; câmera não tem material. Imagem em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class MaterialUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public MaterialUiTests()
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
    public void OMaterialMudaOObjetoEMostraOCusto()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains(w.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnMaterial");
        SceneObject caixa = w.Scene.Add(Primitives.Create("Cubo"), "Caixa material", default, ObjectKind.Scenery);
        w.Scene.SelectOnly(caixa.Id);
        int passos = w.Scene.UndoCount;

        MaterialWindow m = w.AbrirMaterial();
        m.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains("Textura: nenhuma", m.Resumo);
        string tex = w.TextureLibraryItems[0].Name;

        m.EscolherTextura(tex);
        Assert.Equal(tex, caixa.Texture!.Name);
        Assert.Contains($"Textura: {tex}", m.Resumo);
        Assert.Contains("bytes de VRAM", m.Resumo);
        m.Repeticao = 0.5;
        Assert.Equal(0.5f, caixa.Texture!.TileMeters, 3);
        m.Mistura = 1;
        Assert.Equal(1, caixa.Mistura);
        Assert.Contains("Meio a meio (vidro)", m.Resumo);
        // o reflexo só nas entidades: no cenário o campo fica desligado
        Assert.False(m.GetLogicalDescendants().OfType<Slider>().Single().IsEnabled);
        w.Scene.SetKind(caixa.Id, ObjectKind.Entity);
        m.Reflexo = 40;
        Assert.Equal(0.4f, caixa.Reflexo, 3);
        Assert.Contains("2 passadas", m.Resumo);
        // cada mudança é um passo de desfazer
        Assert.True(w.Scene.UndoCount >= passos + 5);
        w.Scene.Undo();
        Assert.Equal(0f, w.Scene.Find(caixa.Id)!.Reflexo); // o desfazer devolve uma cópia do objeto
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("2 passadas", m.Resumo);

        m.Vista.FrameAll();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        m.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "material_ps1.png"));
        m.Close();
        w.Close();
    }
}
