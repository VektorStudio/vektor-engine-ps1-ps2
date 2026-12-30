using Avalonia.Headless.XUnit;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// (05/11/2026) O app do celular dentro da janela do PS1: o quadro no alto da aba 🎬 Filme 3D, com o estado do APK
/// (achado a partir do programa, que roda dentro do repositório) e os botões de gerar, instalar pelo cabo e abrir a pasta.
/// </summary>
[Collection("Studio")]
public sealed class AppCelularPs1Tests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public AppCelularPs1Tests()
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
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void Filme3dTabShowsThePhoneApp()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var painel = w.AppCelularPs1;
        Assert.NotNull(painel);
        Assert.NotNull(w.Filme3dView);
        string estado = painel!.Estado.Text ?? "";
        Assert.Contains("APK", estado, StringComparison.Ordinal);
        Assert.DoesNotContain("Não achei a pasta do app", estado, StringComparison.Ordinal);
        Assert.True(painel.Gerar.IsEnabled);
        Assert.True(painel.Instalar.IsEnabled);
        Assert.True(painel.Pasta.IsEnabled);
        w.Close();
    }
}
