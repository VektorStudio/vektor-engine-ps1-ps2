using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Audio;
using Xunit;

namespace Ps1Engine.Tests;

public class VagBlockRulesTests
{
    private static byte[] Encoded()
    {
        var pcm = new short[28 * 20];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(8000 * Math.Sin(i * 0.05));
        return VagAdpcmEncoder.Encode(pcm, 22050, "TESTE");
    }

    [Fact]
    public void EncoderOutputPassesIncludingEndMuteFlag()
    {
        byte[] vag = Encoded();
        Assert.Empty(AssetValidator.Vag(vag));
        bool hasEndMute = false;
        for (int b = 48; b < vag.Length; b += 16) hasEndMute |= vag[b + 1] == 0x01;
        Assert.True(hasEndMute, "o encoder usa 01h (fim + silêncio), válido pelo psx-spx");
    }

    [Fact]
    public void MissingLoopEndIsReported()
    {
        byte[] vag = Encoded();
        for (int b = 48; b < vag.Length; b += 16) vag[b + 1] = 0;
        Assert.Contains(AssetValidator.Vag(vag), m => m.Contains("Loop End", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0x50, 0x00, "filtro")]   // filtro 5
    [InlineData(0x0D, 0x00, "shift")]    // shift 13
    [InlineData(0x00, 0x08, "bits 3..7")]
    public void InvalidBlockHeadersAreReported(byte head, byte flags, string expected)
    {
        byte[] vag = Encoded();
        vag[48 + 16] = head;
        vag[48 + 17] = flags;
        Assert.Contains(AssetValidator.Vag(vag), m => m.Contains(expected, StringComparison.Ordinal));
    }
}
