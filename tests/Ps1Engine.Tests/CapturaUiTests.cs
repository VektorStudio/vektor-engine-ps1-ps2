using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A captura de movimento pela interface do PS1 (item 14 do pedido 2): o botão 📷 Captura existe na linha do tempo e a
/// captura de exemplo (.bvh) vira um clipe novo do personagem escolhido, que o Ctrl+Z tira.
/// </summary>
[Collection("Studio")]
public sealed class CapturaUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public CapturaUiTests()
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

    private static string Exemplo()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string f = Path.Combine(d.FullName, "tools", "captura_webcam", "exemplo_braco.bvh");
            if (File.Exists(f)) return f;
        }
        throw new FileNotFoundException("tools/captura_webcam/exemplo_braco.bvh");
    }

    [AvaloniaFact]
    public void ACapturaViraUmClipeDoPersonagem()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains(w.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnCaptura");
        // sem personagem escolhido, avisa
        Assert.NotNull(w.PorCaptura(Exemplo()));
        SceneObject root = w.AddCharacter("Humano");
        int antes = root.Clips!.Count;
        Assert.Null(w.PorCaptura(Exemplo()));
        SceneObject r = w.Scene.Find(root.Id)!;
        Assert.Equal(antes + 1, r.Clips!.Count);
        Assert.Equal("captura 1", r.Clips[^1].Name);
        Assert.Equal(31, r.Clips[^1].FrameCount);
        w.Scene.Undo();
        Assert.Equal(antes, w.Scene.Find(root.Id)!.Clips!.Count);
        // um arquivo que não abre diz o porquê
        string ruim = Path.Combine(_project, "ruim.bvh");
        File.WriteAllText(ruim, "nada");
        Assert.Contains("não abre", w.PorCaptura(ruim));
        w.Close();
    }
}
