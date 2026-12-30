using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

[Collection("Ps2")]
public sealed class Ps2LiteBuildTests
{
    [Fact]
    public void PacotePs2LiteTemManifestoValidoESemFontesDaEngine()
    {
        string repo = Raiz.Repo();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS2");

        ManifestoPs2Lite m = Ps2LiteVariantes.Carregar(liteHome);
        Assert.Equal(12, m.Variantes.Count);
        Assert.True(Ps2LiteVariantes.ValidarHashes(liteHome, m, out List<string> erros),
            "Hashes PS2 Lite falharam:\n" + string.Join("\n", erros));

        string incDir = Path.Combine(liteHome, "include");
        Assert.True(Directory.Exists(incDir));
        Assert.Empty(Directory.EnumerateFiles(incDir, "*.*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".c" or ".cpp" or ".s" or ".vsm"));

        string starterSrc = Path.Combine(liteHome, "templates", "starter", "src");
        Assert.False(File.Exists(Path.Combine(starterSrc, "main.c")));
        Assert.False(File.Exists(Path.Combine(starterSrc, "mundo.c")));
        Assert.False(File.Exists(Path.Combine(starterSrc, "vu1.vsm")));
    }

    [Fact]
    public void ProjetoPs2LiteCompilaDevDiscoIsoERodaNoPlayForaDoWorkspace()
    {
        string repo = Raiz.Repo();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS2");
        string ps2Dev = Path.Combine(repo, "tools", "ps2", "ps2dev", "ps2dev");
        string playExe = Path.Combine(repo, "tools", "ps2", "play", "Play.exe");

        string tempRoot = Path.Combine(Path.GetTempPath(), "vektor_lite_ps2_e2e");
        if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        Directory.CreateDirectory(tempRoot);

        string? prevLite = Environment.GetEnvironmentVariable("PS2ENGINE_LITE");
        string? prevHome = Environment.GetEnvironmentVariable("PS2ENGINE_LITE_HOME");
        string? prevDev = Environment.GetEnvironmentVariable("PS2DEV");
        string? prevPlay = Environment.GetEnvironmentVariable("VEKTOR_PS2_PLAY");
        try
        {
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE_HOME", liteHome);
            Environment.SetEnvironmentVariable("PS2DEV", ps2Dev);
            Environment.SetEnvironmentVariable("VEKTOR_PS2_PLAY", playExe);

            // Raiz externa (não é o workspace)
            var f = new Ps2Ferramentas(tempRoot);
            Assert.Equal(Path.GetFullPath(liteHome), f.LiteHome);
            Assert.True(f.ProntoParaCompilar, "ps2dev ausente.");

            string projDir = Ps2Projeto.Criar(f, Path.Combine(tempRoot, "projects_ps2"), "JogoPs2LiteTeste");
            Assert.False(File.Exists(Path.Combine(projDir, "src", "main.c")));

            // 1) Compila build dev (vu1_t32_dev)
            Ps2Build dev = Ps2Projeto.Compilar(f, projDir, limpar: true, disco: false);
            Assert.True(dev.Ok, "Build PS2 Lite dev falhou:\n" + string.Join("\n", dev.Problemas) + "\n" + string.Join("\n", dev.Log.TakeLast(25)));
            Assert.NotNull(dev.Elf);
            Assert.True(File.Exists(dev.Elf));

            // 2) Roda no Play! e confirma boot + quadro
            if (File.Exists(f.Play))
            {
                Ps2Execucao exec = Ps2Projeto.Rodar(f, dev.Elf!, TimeSpan.FromSeconds(90), ate: "PS2ENGINE:FRAME");
                Assert.True(exec.Abriu, "Play! não abriu: " + exec.Problema);
                Assert.Contains(exec.Linhas, l => l.StartsWith("PS2ENGINE:FRAME", StringComparison.Ordinal));
            }

            // 3) Compila build disco + entrega (vu1_t32_disco) e empacota ISO
            Ps2Build disco = Ps2Projeto.Compilar(f, projDir, limpar: true, disco: true, entrega: true);
            Assert.True(disco.Ok, "Build PS2 Lite disco falhou:\n" + string.Join("\n", disco.Problemas) + "\n" + string.Join("\n", disco.Log.TakeLast(25)));
            Assert.True(File.Exists(disco.Elf));

            string iso = Path.Combine(projDir, "build", "jogo_lite.iso");
            var arquivos = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            string pac = Path.Combine(projDir, "build", Ps2Projeto.ArquivoPacote);
            if (File.Exists(pac)) arquivos["ASSETS/PACOTE.BIN"] = File.ReadAllBytes(pac);
            int setores = Ps2Iso.Gravar(iso, File.ReadAllBytes(disco.Elf!), arquivos, volume: "PS2LITE");
            Assert.True(setores > 20 && File.Exists(iso));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE", prevLite);
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE_HOME", prevHome);
            Environment.SetEnvironmentVariable("PS2DEV", prevDev);
            Environment.SetEnvironmentVariable("VEKTOR_PS2_PLAY", prevPlay);
        }
    }

    [Fact]
    public void Ps2Lite2dBuildCompilaStarter2dExternoSemFontes()
    {
        string repo = Raiz.Repo();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS2");
        string template2d = Path.Combine(liteHome, "templates", "starter_2d");
        string ps2Dev = Path.Combine(repo, "tools", "ps2", "ps2dev", "ps2dev");

        Assert.True(File.Exists(Path.Combine(liteHome, "lib", "ee", "libvektor_ps2_2d.a")), "libvektor_ps2_2d.a ausente.");
        Assert.True(File.Exists(Path.Combine(template2d, "src", "jogo2d_dados.c")), "starter_2d/src/jogo2d_dados.c ausente.");

        string proj = Path.Combine(Path.GetTempPath(), "vektor_lite_ps2_2d_e2e");
        if (Directory.Exists(proj)) Directory.Delete(proj, recursive: true);
        try
        {
            foreach (string file in Directory.EnumerateFiles(template2d, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(template2d, file);
                if (rel.StartsWith("build", StringComparison.OrdinalIgnoreCase)) continue;
                string dst = Path.Combine(proj, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(file, dst, overwrite: true);
            }
            Assert.False(File.Exists(Path.Combine(proj, "src", "main2d.c")));
            Assert.False(File.Exists(Path.Combine(proj, "src", "nucleo2d.c")));

            string ps2DevShort = Ps2Ferramentas.SemEspacos(ps2Dev);
            string makeExe = File.Exists(@"C:\w64devkit\bin\make.exe") ? @"C:\w64devkit\bin\make.exe" : "make";
            var psi = new System.Diagnostics.ProcessStartInfo(makeExe)
            {
                WorkingDirectory = proj,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Environment["PS2DEV"] = ps2DevShort;
            psi.Environment["PS2SDK"] = ps2DevShort + "/ps2sdk";
            psi.Environment["PATH"] = Path.Combine(ps2Dev, "ee", "bin") + Path.PathSeparator +
                @"C:\w64devkit\bin" + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? "");
            psi.ArgumentList.Add("-C");
            psi.ArgumentList.Add(Ps2Ferramentas.SemEspacos(proj));
            psi.ArgumentList.Add("LITE_ENGINE=1");
            psi.ArgumentList.Add("LITE_HOME=" + Ps2Ferramentas.SemEspacos(liteHome));

            using var proc = System.Diagnostics.Process.Start(psi)!;
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            Assert.True(proc.ExitCode == 0, $"make PS2 2D falhou ({proc.ExitCode}):\n{stdout}\n{stderr}");

            var elf = new FileInfo(Path.Combine(proj, "build", "jogo.elf"));
            Assert.True(elf.Exists && elf.Length > 32_768);
        }
        finally
        {
            if (Directory.Exists(proj)) Directory.Delete(proj, recursive: true);
        }
    }
}
