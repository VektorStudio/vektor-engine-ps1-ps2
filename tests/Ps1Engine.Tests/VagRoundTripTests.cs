using System.Buffers.Binary;
using Ps1Engine.Core.Assets.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Valida o VagAdpcmEncoder contra um decodificador de referência escrito AQUI, no padrão do SPU do PS1
/// (cabeçalho VAG big-endian; amostra = ((nibble &lt;&lt; 12) como int16) &gt;&gt; shift + predição com os
/// filtros (0,0) (60,0) (115,-52) (98,-55) (122,-60) / 64). Bugs R-10 e R-11.
/// </summary>
public class VagRoundTripTests
{
    private static readonly int[,] SpuFilters = { { 0, 0 }, { 60, 0 }, { 115, -52 }, { 98, -55 }, { 122, -60 } };

    internal static short[] ReferenceDecode(byte[] vag)
    {
        var output = new List<short>();
        int s1 = 0, s2 = 0;
        for (int off = 48; off + 16 <= vag.Length; off += 16)
        {
            int shift = vag[off] & 0x0F;
            int filter = Math.Min((vag[off] >> 4) & 0x07, 4);
            byte flags = vag[off + 1];
            for (int i = 0; i < 28; i++)
            {
                int nibble = (vag[off + 2 + (i >> 1)] >> ((i & 1) * 4)) & 0x0F;
                int sample = (short)(nibble << 12) >> shift;
                sample += (s1 * SpuFilters[filter, 0] + s2 * SpuFilters[filter, 1]) >> 6;
                sample = Math.Clamp(sample, short.MinValue, short.MaxValue);
                s2 = s1;
                s1 = sample;
                output.Add((short)sample);
            }
            if ((flags & 0x01) != 0)
            {
                break; // fim do sample (bit 0)
            }
        }
        return output.ToArray();
    }

    internal static short[] TwoTones(int count)
    {
        var pcm = new short[count];
        for (int i = 0; i < count; i++)
        {
            pcm[i] = (short)(12000 * Math.Sin(2 * Math.PI * 440 * i / 22050.0) + 4000 * Math.Sin(2 * Math.PI * 1250 * i / 22050.0));
        }
        return pcm;
    }

    internal static double SnrDb(short[] reference, short[] decoded)
    {
        double sig = 0, err = 0;
        for (int i = 0; i < reference.Length; i++)
        {
            double d = i < decoded.Length ? decoded[i] : 0;
            sig += (double)reference[i] * reference[i];
            err += (reference[i] - d) * (reference[i] - d);
        }
        return 10 * Math.Log10(sig / Math.Max(err, 1));
    }

    [Fact]
    public void HeaderIsBigEndian()
    {
        byte[] vag = VagAdpcmEncoder.Encode(TwoTones(28 * 10), 22050, "T");

        Assert.Equal("VAGp"u8.ToArray(), vag[..4]);
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32BigEndian(vag.AsSpan(4)));
        Assert.Equal((uint)(vag.Length - 48), BinaryPrimitives.ReadUInt32BigEndian(vag.AsSpan(12)));
        Assert.Equal(22050u, BinaryPrimitives.ReadUInt32BigEndian(vag.AsSpan(16)));
    }

    [Fact]
    public void RoundTripSineSnrAbove30dB()
    {
        short[] pcm = TwoTones(28 * 400);
        short[] decoded = ReferenceDecode(VagAdpcmEncoder.Encode(pcm, 22050, "T"));

        Assert.True(decoded.Length >= pcm.Length, $"decodificou {decoded.Length} de {pcm.Length} amostras");
        double snr = SnrDb(pcm, decoded);
        Assert.True(snr >= 30.0, $"SNR = {snr:F1} dB (mínimo 30 dB)");
    }

    [Fact]
    public void FullScaleSquareWaveDoesNotOverflow()
    {
        var pcm = new short[28 * 50];
        for (int i = 0; i < pcm.Length; i++)
        {
            pcm[i] = (i / 50 % 2 == 0) ? short.MaxValue : short.MinValue;
        }
        short[] decoded = ReferenceDecode(VagAdpcmEncoder.Encode(pcm, 22050, "SQ"));
        double snr = SnrDb(pcm, decoded);
        Assert.True(snr >= 15.0, $"SNR = {snr:F1} dB em onda quadrada de escala cheia (mínimo 15 dB)");
    }

    [Fact]
    public void LastDataBlockCarriesEndFlag()
    {
        byte[] vag = VagAdpcmEncoder.Encode(TwoTones(28 * 3), 22050, "T");
        int lastBlocks = (vag.Length - 48) / 16;
        bool anyEnd = false;
        for (int b = Math.Max(0, lastBlocks - 2); b < lastBlocks; b++)
        {
            anyEnd |= (vag[48 + b * 16 + 1] & 0x01) != 0;
        }
        Assert.True(anyEnd);
    }
}
