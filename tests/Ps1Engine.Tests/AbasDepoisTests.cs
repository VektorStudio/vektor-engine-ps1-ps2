using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-416 (22/10): as abas montadas por código não são montadas na abertura. Esperam 9; a aberta pelo usuário é montada
/// na hora; as outras, logo depois de a janela aparecer (em segundo plano).
/// </summary>
[Collection("Studio")]
public sealed class AbasDepoisTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public AbasDepoisTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        _root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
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
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void TheTabsAreBuiltWhenOpenedOrRightAfterTheWindowShows()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        Assert.Equal(9, w.AbasPendentes);                                  // nada das 9 montado na abertura
        MainWindow.AbrirAba(w.FindControl<TabItem>("ScriptsTab"));         // o usuário abre a aba de Scripts (dentro da etapa Lógica, DSU8)
        Assert.Equal(8, w.AbasPendentes);                                  // ela foi montada na hora
        w.Show();
        Dispatcher.UIThread.RunJobs();                                     // a janela apareceu: o resto em segundo plano
        Assert.Equal(0, w.AbasPendentes);
        w.MontarTodasAsAbas();                                             // de novo: nada muda (cada aba uma vez só)
        Assert.Equal(0, w.AbasPendentes);
        w.Close();
    }
}
