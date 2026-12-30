using Ps1Engine.Core.Build;
using Ps1Engine.Core.CdRom;
using Xunit;

namespace Ps1Engine.Tests;

[CollectionDefinition("LiteEnv", DisableParallelization = true)]
public sealed class LiteEnvFixture;

[Collection("LiteEnv")]
public sealed class Ps1LiteBuildTests
{
    private static string FindRepoRoot() =>
        WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");

    [Fact]
    public void LiteHomeResolvesModulesAndToolsWithoutWorkspace()
    {
        string repo = FindRepoRoot();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS1");
        string? prevLite = Environment.GetEnvironmentVariable("PS1ENGINE_LITE");
        string? prevHome = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");
        try
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", liteHome);

            Assert.Equal(Path.GetFullPath(liteHome), AtualizarEngine.LiteHomePs1());
            string fakeProject = Path.Combine(Path.GetTempPath(), "nonexistent_ps1_proj");
            Assert.True(AtualizarEngine.TemModuloPs1(fakeProject, "sprite3d.c"));
            Assert.True(AtualizarEngine.TemModuloPs1(fakeProject, "lang.c"));

            var tc = new ToolchainManager(Path.Combine(Path.GetTempPath(), "no_workspace_here"));
            Assert.Equal(Path.Combine(liteHome, "bin", OperatingSystem.IsWindows() ? "elf2exe.exe" : "elf2exe"), tc.GetElf2ExePath());
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", prevLite);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", prevHome);
        }
    }

    [Fact]
    public void ExternalLiteProjectBuildsNormalAndFinalIsoWithoutEngineSources()
    {
        string repo = FindRepoRoot();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS1");
        string tempRoot = Path.Combine(Path.GetTempPath(), "vektor_lite_ps1_e2e");
        if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        Directory.CreateDirectory(tempRoot);

        string? prevLite = Environment.GetEnvironmentVariable("PS1ENGINE_LITE");
        string? prevHome = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");
        string? prevGcc = Environment.GetEnvironmentVariable("PS1_GCC_BIN");
        string? prevTape = Environment.GetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable);
        try
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", liteHome);
            string repoGcc = Path.Combine(repo, "tools", "toolchains", "ps1", "bin");
            if (Directory.Exists(repoGcc)) Environment.SetEnvironmentVariable("PS1_GCC_BIN", repoGcc);

            string projDir = ProjectTemplate.Create(tempRoot, "JogoLiteTeste", ProjectStarter.Referencia);
            Assert.True(Directory.Exists(projDir));
            Assert.False(File.Exists(Path.Combine(projDir, "src", "main.c")), "Projeto Lite não pode conter main.c da engine.");

            // Build normal (dev)
            Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, null);
            var logNormal = new List<string>();
            Ps1BuildResult resNormal = Ps1ProjectBuilder.BuildProject(projDir, logNormal.Add, new ToolchainManager(tempRoot));
            Assert.True(resNormal.Success, "Build PS1 Lite dev falhou:\n" + string.Join("\n", resNormal.Errors) + "\n" + resNormal.CompilerOutput);
            Assert.True(File.Exists(resNormal.ExePath));
            Assert.True(File.Exists(resNormal.BinPath));
            Assert.True(File.Exists(resNormal.CuePath));

            // Build final
            Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, "final");
            var logFinal = new List<string>();
            Ps1BuildResult resFinal = Ps1ProjectBuilder.BuildProject(projDir, logFinal.Add, new ToolchainManager(tempRoot));
            Assert.True(resFinal.Success, "Build PS1 Lite final falhou:\n" + string.Join("\n", resFinal.Errors) + "\n" + resFinal.CompilerOutput);
            Assert.True(File.Exists(Path.Combine(projDir, "output", "game_final.bin")));
            Assert.True(File.Exists(Path.Combine(projDir, "output", "game_final.cue")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", prevLite);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", prevHome);
            Environment.SetEnvironmentVariable("PS1_GCC_BIN", prevGcc);
            Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, prevTape);
        }
    }
}
