using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("LiteEnv")]
public sealed class LiteMelhoriasTests
{
    private static string FindRepoRoot() =>
        WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");

    [Fact]
    public void IaPacoteOfflineMedeEspacoExportaImportaIdempotenteERecusaAdulterado()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "ia_offline_test_" + Guid.NewGuid().ToString("N")[..8]);
        string iaOrigem = Path.Combine(sandbox, "ia_pc");
        string pendrive = Path.Combine(sandbox, "pendrive");
        string iaNotebook = Path.Combine(sandbox, "ia_notebook");

        try
        {
            long livre = IaPacoteOffline.EspacoLivreBytes(sandbox);
            Assert.True(livre > 0);
            Assert.Contains("Espaço livre em", IaPacoteOffline.FormatarEspacoLivre(sandbox), StringComparison.Ordinal);

            string m1 = Path.Combine(iaOrigem, "modelos", "texto", "tiny-test.gguf");
            string m2 = Path.Combine(iaOrigem, "modelos", "kokoro", "voices-v1.0.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(m1)!);
            Directory.CreateDirectory(Path.GetDirectoryName(m2)!);
            byte[] dados1 = new byte[4096];
            Random.Shared.NextBytes(dados1);
            File.WriteAllBytes(m1, dados1);
            File.WriteAllBytes(m2, "VOICES-TEST-OK"u8.ToArray());

            ResultadoPacoteIaOffline exp = IaPacoteOffline.Exportar(iaOrigem, pendrive);
            Assert.True(exp.Sucesso, exp.Resumo);
            Assert.Equal(2, exp.Processados);
            Assert.Equal(0, exp.Ignorados);
            Assert.True(File.Exists(Path.Combine(pendrive, IaPacoteOffline.NomeManifesto)));

            // Segunda exportação idempotente deve pular ambos
            ResultadoPacoteIaOffline exp2 = IaPacoteOffline.Exportar(iaOrigem, pendrive);
            Assert.True(exp2.Sucesso, exp2.Resumo);
            Assert.Equal(0, exp2.Processados);
            Assert.Equal(2, exp2.Ignorados);

            // Importação inicial para outro PC
            ResultadoPacoteIaOffline imp = IaPacoteOffline.Importar(pendrive, iaNotebook);
            Assert.True(imp.Sucesso, imp.Resumo);
            Assert.Equal(2, imp.Processados);
            Assert.Equal(dados1, File.ReadAllBytes(Path.Combine(iaNotebook, "modelos", "texto", "tiny-test.gguf")));

            // Reimportação idempotente
            ResultadoPacoteIaOffline imp2 = IaPacoteOffline.Importar(pendrive, iaNotebook);
            Assert.True(imp2.Sucesso, imp2.Resumo);
            Assert.Equal(0, imp2.Processados);
            Assert.Equal(2, imp2.Ignorados);

            // Adulteração de 1 byte no pendrive deve falhar no SHA-256 e não sobrescrever o destino
            string penM1 = Path.Combine(pendrive, "texto", "tiny-test.gguf");
            byte[] corrompido = File.ReadAllBytes(penM1);
            corrompido[0] ^= 0xFF;
            File.WriteAllBytes(penM1, corrompido);

            ResultadoPacoteIaOffline impBad = IaPacoteOffline.Importar(pendrive, iaNotebook);
            Assert.False(impBad.Sucesso);
            Assert.Contains(impBad.Erros, e => e.Contains("SHA-256 divergente", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(dados1, File.ReadAllBytes(Path.Combine(iaNotebook, "modelos", "texto", "tiny-test.gguf")));
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public void Ps1Lite2dBuildCompilaStarter2dExternoSemFontes()
    {
        string repo = FindRepoRoot();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS1");
        string template2d = Path.Combine(liteHome, "templates", "starter_2d");
        Assert.True(File.Exists(Path.Combine(liteHome, "lib", "libvektor_ps1_2d.a")), "libvektor_ps1_2d.a ausente.");
        Assert.True(Directory.Exists(template2d), "templates/starter_2d ausente.");

        string proj = Path.Combine(Path.GetTempPath(), "vektor_lite_ps1_2d_e2e");
        if (Directory.Exists(proj)) Directory.Delete(proj, recursive: true);
        try
        {
            CopiarDiretorio(template2d, proj);
            Assert.False(File.Exists(Path.Combine(proj, "src", "main2d.c")));
            Assert.False(File.Exists(Path.Combine(proj, "src", "nucleo2d.c")));

            string gccBin = Path.Combine(repo, "tools", "toolchains", "ps1", "bin");
            string makeExe = File.Exists(@"C:\w64devkit\bin\make.exe") ? @"C:\w64devkit\bin\make.exe" : "make";
            string pathEnv = gccBin + Path.PathSeparator + @"C:\w64devkit\bin" + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? "");

            var psi = new ProcessStartInfo(makeExe)
            {
                WorkingDirectory = proj,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Environment["PATH"] = pathEnv;
            psi.ArgumentList.Add("-C");
            psi.ArgumentList.Add(Ps2Ferramentas.SemEspacos(proj));
            psi.ArgumentList.Add("LITE_ENGINE=1");
            psi.ArgumentList.Add("LITE_HOME=" + Ps2Ferramentas.SemEspacos(liteHome));
            psi.ArgumentList.Add("PYTHON=" + (OperatingSystem.IsWindows() ? "python" : "python3"));
            psi.ArgumentList.Add("all");
            psi.ArgumentList.Add("iso");

            using var proc = Process.Start(psi)!;
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            Assert.True(proc.ExitCode == 0, $"make PS1 2D falhou ({proc.ExitCode}):\n{stdout}\n{stderr}");

            var exeInfo = new FileInfo(Path.Combine(proj, "build", "MAIN.EXE"));
            var binInfo = new FileInfo(Path.Combine(proj, "output", "game.bin"));
            var cueInfo = new FileInfo(Path.Combine(proj, "output", "game.cue"));
            Assert.True(exeInfo.Exists && exeInfo.Length > 32_768);
            Assert.True(binInfo.Exists && binInfo.Length > 65_536);
            Assert.True(cueInfo.Exists && cueInfo.Length > 20);
        }
        finally
        {
            if (Directory.Exists(proj)) Directory.Delete(proj, recursive: true);
        }
    }

    [AvaloniaFact]
    public void JanelasManuaisPs1EDiagnosticoLiteAbremSemErros()
    {
        string repo = FindRepoRoot();
        var wMan = new Ps1ManuaisWindow(repo);
        wMan.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        wMan.Close();

        var wDiag1 = new LiteDiagnosticoWindow(ehPs2: false, liteHome: Path.Combine(repo, "VektorEngineLite", "PS1"), raiz: repo);
        wDiag1.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        wDiag1.Close();

        var wDiag2 = new LiteDiagnosticoWindow(ehPs2: true, liteHome: Path.Combine(repo, "VektorEngineLite", "PS2"), raiz: repo);
        wDiag2.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        wDiag2.Close();
    }

    private static void CopiarDiretorio(string src, string dst)
    {
        foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, file);
            if (rel.StartsWith("build", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("output", StringComparison.OrdinalIgnoreCase))
                continue;
            string outFile = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
            File.Copy(file, outFile, overwrite: true);
        }
    }
}
