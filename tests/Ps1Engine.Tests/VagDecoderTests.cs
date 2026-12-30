using Ps1Engine.Core.Assets.Audio;
using Xunit;

namespace Ps1Engine.Tests;

public class VagDecoderTests
{
    [Fact]
    public void CoreDecoderMatchesIndependentReferenceAndReadsRate()
    {
        short[] pcm = VagRoundTripTests.TwoTones(28 * 50);
        byte[] vag = VagAdpcmEncoder.Encode(pcm, 11025, "T");
        var (decoded, rate) = VagDecoder.Decode(vag);
        Assert.Equal(11025u, rate); // o ParseVagPcm antigo lia o offset 0x14 e caía sempre em 22050 (DT-13)
        Assert.Equal(VagRoundTripTests.ReferenceDecode(vag), decoded);
    }

    [Fact]
    public void InvalidVagIsRejected()
    {
        byte[] bad = new byte[64];
        "VAGp"u8.CopyTo(bad);
        Assert.Throws<InvalidDataException>(() => VagDecoder.Decode(bad));
    }
}
