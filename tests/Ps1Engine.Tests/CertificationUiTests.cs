using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O seletor de perfil do build no Studio grava o certificacao.json do projeto (mantendo os orçamentos).</summary>
[Collection("Studio")]
public sealed class CertificationUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public CertificationUiTests()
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
    public void BiosCardIdentifiesTheRealFile()
    {
        // a BIOS configurada é só zeros: o card diz isso (antes era um texto fixo "BIOS Sony Validada")
        string zeros = Path.Combine(Path.GetTempPath(), $"zeros_{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(zeros, new byte[Ps1Engine.Core.Silicon.BiosInfo.Size]);
        try
        {
            var w = new MainWindow { Width = 1600, Height = 900 };
            w.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            string openBios = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "tools", "openbios", "openbios.bin");
            w.UseBios(Ps1Engine.Core.Silicon.BiosInfo.Identify(openBios));
            Assert.StartsWith("✔ OpenBIOS", w.BiosTitleText, StringComparison.Ordinal);
            w.UseBios(Ps1Engine.Core.Silicon.BiosInfo.Identify(zeros));          // não serve: não troca
            Assert.StartsWith("✔ OpenBIOS", w.BiosTitleText, StringComparison.Ordinal);
            Assert.DoesNotContain("Validada", w.BiosTitleText, StringComparison.Ordinal);
            w.Close();
        }
        finally
        {
            File.Delete(zeros);
        }
    }

    [AvaloniaFact]
    public void ProfileComboSavesTheProjectProfile()
    {
        new CertificationFile { Objetos = { ["Mesa"] = 80 } }.Save(_project);
        string? old = Environment.GetEnvironmentVariable("PS1_BUILD_PROFILE");
        Environment.SetEnvironmentVariable("PS1_BUILD_PROFILE", null);
        try
        {
            var w = new MainWindow { Width = 1600, Height = 900 };
            w.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var combo = w.FindControl<ComboBox>("BuildProfileCombo")!;
            Assert.Equal(0, combo.SelectedIndex);
            combo.SelectedIndex = 2;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            CertificationFile f = CertificationFile.LoadOrDefault(_project);
            Assert.Equal(BuildProfile.Distribuicao, f.Profile);
            Assert.Equal(80, f.Objetos["Mesa"]);
            w.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS1_BUILD_PROFILE", old);
        }
    }
}
