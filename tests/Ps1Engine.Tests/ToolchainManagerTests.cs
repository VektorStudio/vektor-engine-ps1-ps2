using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Xunit;

namespace Ps1Engine.Tests;

public class ToolchainManagerTests
{
    [Fact]
    public void Ps1FlagsAreSiliconSafe()
    {
        string ps1Flags = ToolchainManager.GetPs1DefaultFlags();
        Assert.Contains("-march=r3000", ps1Flags, StringComparison.Ordinal);
        Assert.Contains("-msoft-float", ps1Flags, StringComparison.Ordinal);
        Assert.Contains("-mno-hard-float", ps1Flags, StringComparison.Ordinal);
        Assert.Contains("-nostdlib", ps1Flags, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingElf2ExeIsReportedAndToolchainNotReady()
    {
        // no container Linux a variável ELF2EXE aponta o elf2x do Linux: aqui ela some enquanto o teste roda
        string? antes = Environment.GetEnvironmentVariable("ELF2EXE");
        Environment.SetEnvironmentVariable("ELF2EXE", null);
        try
        {
            var manager = new ToolchainManager(Path.Combine(Path.GetTempPath(), "nao_existe_" + Guid.NewGuid().ToString("N")));
            Ps1ToolchainReport report = manager.CheckPs1();
            Assert.False(report.Elf2Exe.Ok);
            Assert.False(report.Ready);
            ToolchainStatus status = manager.CheckPlatformToolchain(EnginePlatform.PlayStation1);
            Assert.False(status.IsAvailable);
            Assert.Contains("elf2exe", status.MissingReason, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ELF2EXE", antes);
        }
    }


    [Fact]
    public void FoundToolsReportRealVersions()
    {
        Ps1ToolchainReport report = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot()).CheckPs1();
        foreach (ToolInfo t in report.All.Where(t => t.Ok && t.Name != "elf2exe"))
        {
            Assert.Matches(@"\d+\.\d+", t.Version); // versão lida da saída real de --version
        }
    }

    [Fact]
    public void WorkspaceLocatorFindsSolution()
    {
        string? root = WorkspaceLocator.FindRoot(AppContext.BaseDirectory);
        Assert.NotNull(root);
        Assert.True(File.Exists(Path.Combine(root!, WorkspaceLocator.SolutionFile)));
    }
}
