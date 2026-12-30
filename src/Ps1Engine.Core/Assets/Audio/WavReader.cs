using System.Buffers.Binary;
using System.Globalization;

namespace Ps1Engine.Core.Assets.Audio;

/// <summary>
/// Leitor de WAV PCM de 16 bits (mono ou estéreo; estéreo é convertido para mono pela média dos canais).
/// Outros formatos geram <see cref="InvalidDataException"/> com o motivo.
/// </summary>
public static class WavReader
{
    public static (short[] Samples, uint SampleRate) Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Decode(File.ReadAllBytes(path));
    }

    public static (short[] Samples, uint SampleRate) Decode(ReadOnlySpan<byte> d)
    {
        if (d.Length < 12 || !d[..4].SequenceEqual("RIFF"u8) || !d[8..12].SequenceEqual("WAVE"u8))
        {
            throw new InvalidDataException("Não é um arquivo WAV (RIFF/WAVE ausente).");
        }
        int pos = 12;
        int channels = 0, bits = 0, format = 0;
        uint rate = 0;
        while (pos + 8 <= d.Length)
        {
            ReadOnlySpan<byte> id = d.Slice(pos, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(d[(pos + 4)..]);
            int body = pos + 8;
            if (size < 0 || body + size > d.Length)
            {
                throw new InvalidDataException("WAV truncado: bloco além do fim do arquivo.");
            }
            if (id.SequenceEqual("fmt "u8))
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(d[body..]);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(d[(body + 2)..]);
                rate = BinaryPrimitives.ReadUInt32LittleEndian(d[(body + 4)..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(d[(body + 14)..]);
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (format != 1 || bits != 16 || channels is < 1 or > 2)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"WAV não suportado (formato {format}, {bits} bits, {channels} canais). Use PCM 16 bits mono ou estéreo."));
                }
                int frames = size / (2 * channels);
                var samples = new short[frames];
                for (int i = 0; i < frames; i++)
                {
                    int acc = 0;
                    for (int c = 0; c < channels; c++)
                    {
                        acc += BinaryPrimitives.ReadInt16LittleEndian(d[(body + (i * channels + c) * 2)..]);
                    }
                    samples[i] = (short)(acc / channels);
                }
                return (samples, rate);
            }
            pos = body + size + (size & 1);
        }
        throw new InvalidDataException("WAV sem bloco 'data'.");
    }
}
