using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>As ferramentas do PS2 que faltam aparecem pelo nome (o ToolchainManager do Studio, na plataforma PS2).</summary>
public sealed class Ps2FerramentasTests
{
    [Fact]
    public void Ps2MissingToolsAreReportedByName()
    {
        var manager = new ToolchainManager(Path.Combine(Path.GetTempPath(), "nao_existe_" + Guid.NewGuid().ToString("N")));
        ToolchainStatus status = manager.CheckPlatformToolchain(EnginePlatform.PlayStation2);
        Assert.False(status.IsAvailable);
        Assert.Contains("compilador do EE (ps2dev)", status.MissingReason, StringComparison.Ordinal);
        Assert.Contains("emulador Play!", status.MissingReason, StringComparison.Ordinal);
        Assert.Contains("instalar.sh", status.MissingReason, StringComparison.Ordinal);
    }
}
