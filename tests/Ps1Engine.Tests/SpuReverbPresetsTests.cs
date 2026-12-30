using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Controllers;
using Xunit;

namespace Ps1Engine.Tests;

public partial class SpuReverbPresetsTests
{
    private static readonly int[] s_officialSizes = [0, 9920, 8000, 18496, 28640, 44512, 63168, 98368, 98368, 15360];

    [Fact]
    public void SizesMatchTheOfficialSonyTable()
    {
        // Run-time Library 3.0 Reference, p. 638 (via BBS da SCEA): OFF 0, ROOM 9920, STUDIO_A 8000, STUDIO_B 18496,
        // STUDIO_C 28640, HALL 44512, SPACE 63168, ECHO 98368, DELAY 98368, PIPE 15360
        Assert.Equal(s_officialSizes, SpuReverbPresets.WorkAreaBytes);
    }

    [Fact]
    public void EveryBufferAddressFitsInsideTheDocumentedArea()
    {
        // verificação cruzada entre as duas fontes: os endereços (x8 bytes) dos presets do psx-spx cabem nos
        // tamanhos da Sony. Um tamanho ou um valor errado quebraria esta relação.
        for (int mode = 1; mode < 10; mode++)
        {
            int max = SpuReverbPresets.AddressRegisterIndices.Max(i => SpuReverbPresets.Registers[mode][i]) * 8;
            Assert.True(max < SpuReverbPresets.WorkAreaBytes[mode], $"modo {mode}: {max} >= {SpuReverbPresets.WorkAreaBytes[mode]}");
            Assert.All(SpuReverbPresets.Registers, r => Assert.Equal(32, r.Length));
        }
    }

    [Fact]
    public void ReservedAreaIsRoundedTo2KbAndSitsAtTheTop()
    {
        Assert.Equal(0x75000, SpuReverbPresets.WorkAreaStart(5));          // Hall: 44512 -> 45056
        Assert.Equal(0x80000 - 0x18800, SpuReverbPresets.WorkAreaStart(7)); // Echo: 98368 -> 100352
        Assert.Equal(0x80000, SpuReverbPresets.WorkAreaStart(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpuReverbPresets.ReservedBytes(10));
    }

    [Fact]
    public void OtherCoreModulesUseTheSameTable()
    {
        for (int mode = 0; mode < 10; mode++)
        {
            Assert.Equal(SpuReverbPresets.ReservedBytes(mode), (int)Ps1VabSoundBank.GetReverbWorkAreaSize(mode));
            Assert.Equal(SpuReverbPresets.ReservedBytes(mode), Ps1ControllerPalSubsystem.GetReverbWorkAreaSize((Ps1ReverbMode)mode));
        }
    }

    [GeneratedRegex(@"s_ReverbSize\[SPU_REVERB_MODE_COUNT\]\s*=\s*\{([^}]*)\}")]
    private static partial Regex CSizeTable();

    [GeneratedRegex(@"s_ReverbRegs\[SPU_REVERB_MODE_COUNT\]\[32\]\s*=\s*\{(.*?)\n\};", RegexOptions.Singleline)]
    private static partial Regex CRegTable();

    [Fact]
    public void GameCTableIsIdenticalToTheCoreTable()
    {
        string c = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "src", "spu_audio.c"));
        string sizes = CSizeTable().Match(c).Groups[1].Value;
        var sizeValues = Regex.Matches(sizes, "0x([0-9A-Fa-f]+)|\\b(0)\\b").Select(m => m.Groups[1].Success
            ? int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0).ToArray();
        Assert.Equal(SpuReverbPresets.WorkAreaBytes, sizeValues);

        string regsText = Regex.Replace(CRegTable().Match(c).Groups[1].Value, @"/\*.*?\*/", "");
        var regs = Regex.Matches(regsText, "0x([0-9A-Fa-f]{4})")
            .Select(m => ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(SpuReverbPresets.Registers.SelectMany(r => r).ToArray(), regs);
    }
}
