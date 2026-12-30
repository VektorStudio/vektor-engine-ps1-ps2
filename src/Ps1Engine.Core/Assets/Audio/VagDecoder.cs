using System.Buffers.Binary;

namespace Ps1Engine.Core.Assets.Audio;

/// <summary>
/// Decodificador Sony VAG no padrão do SPU (para preview no Studio).
/// Cabeçalho big-endian (taxa no offset 0x10); amostra = ((nibble &lt;&lt; 12) como int16) &gt;&gt; shift +
/// (s1*F0 + s2*F1) &gt;&gt; 6, saturada em int16; para no bloco com a flag de fim (bit 0).
/// Substitui o ParseVagPcm do Studio, que lia a taxa no offset errado (DT-13).
/// </summary>
public static class VagDecoder
{
    private static readonly int[,] SpuFilters = { { 0, 0 }, { 60, 0 }, { 115, -52 }, { 98, -55 }, { 122, -60 } };

    public static (short[] Samples, uint SampleRate) Decode(ReadOnlySpan<byte> vag)
    {
        List<string> problems = AssetValidator.Vag(vag);
        if (problems.Count > 0)
        {
            throw new InvalidDataException("VAG inválido: " + string.Join("; ", problems));
        }
        uint rate = BinaryPrimitives.ReadUInt32BigEndian(vag[0x10..]);
        var output = new List<short>((vag.Length - 48) / 16 * 28);
        int s1 = 0, s2 = 0;
        for (int off = 48; off + 16 <= vag.Length; off += 16)
        {
            int shift = vag[off] & 0x0F;
            int filter = Math.Min((vag[off] >> 4) & 0x07, 4);
            byte flags = vag[off + 1];
            for (int i = 0; i < 28; i++)
            {
                int nibble = (vag[off + 2 + (i >> 1)] >> ((i & 1) * 4)) & 0x0F;
                int sample = (short)(nibble << 12) >> Math.Min(shift, 12);
                sample += (s1 * SpuFilters[filter, 0] + s2 * SpuFilters[filter, 1]) >> 6;
                sample = Math.Clamp(sample, short.MinValue, short.MaxValue);
                s2 = s1;
                s1 = sample;
                output.Add((short)sample);
            }
            if ((flags & 0x01) != 0)
            {
                break;
            }
        }
        return (output.ToArray(), rate);
    }
}
