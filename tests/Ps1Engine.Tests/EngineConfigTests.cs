using Ps1Engine.Core.Common;
using Xunit;

namespace Ps1Engine.Tests;

public class EngineConfigTests
{
    [Fact]
    public void CorruptedJsonProducesAWarningInsteadOfSilentDefaults()
    {
        string dir = Directory.CreateTempSubdirectory("ps1cfg_").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "config.json"), "{ isto não é json");
            EngineConfig cfg = EngineConfig.Load(Path.Combine(dir, "config.ini"));
            Assert.Contains(cfg.Warnings, w => w.Contains("config.json", StringComparison.Ordinal));
            Assert.True(cfg.FastBoot); // padrão
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SaveAndLoadRoundTripWithoutWarnings()
    {
        string dir = Directory.CreateTempSubdirectory("ps1cfg_").FullName;
        try
        {
            string ini = Path.Combine(dir, "config.ini");
            var cfg = new EngineConfig { DuckStationPath = @"C:\emu\duck.exe", FastBoot = false, LastProjectPath = "projects/X" };
            cfg.Save(ini);
            Assert.Empty(cfg.Warnings);
            EngineConfig back = EngineConfig.Load(ini);
            Assert.Empty(back.Warnings);
            Assert.Equal(@"C:\emu\duck.exe", back.DuckStationPath);
            Assert.False(back.FastBoot);
            Assert.Equal("projects/X", back.LastProjectPath);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
