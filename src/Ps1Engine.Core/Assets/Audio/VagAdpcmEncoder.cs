using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Ps1Engine.Core.Assets.Audio;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct VagHeader
{
    public uint Magic;          // "VAGp" (0x70474156)
    public uint Version;        // 0x00000003 ou 0x00000020
    public uint Reserved1;      // 0
    public uint DataSize;       // Tamanho em bytes dos blocos ADPCM
    public uint SampleRate;     // Taxa de amostragem em Hz
    public uint Reserved2;      // 0
    public uint Reserved3;      // 0
    public uint Reserved4;      // 0
}

/// <summary>
/// Codificador Sony VAG (ADPCM do SPU do PS1).
/// <para>
/// Formato: cabeçalho de 48 bytes com campos <b>big-endian</b> ("VAGp", versão, tamanho dos dados, taxa,
/// nome) seguido de blocos de 16 bytes: byte 0 = shift (bits 0-3) | filtro (bits 4-6), byte 1 = flags,
/// 14 bytes com 28 nibbles. O SPU decodifica cada amostra como
/// <c>((nibble &lt;&lt; 12) como int16) &gt;&gt; shift + (s1*F0 + s2*F1) &gt;&gt; 6</c>, saturada em int16.
/// </para>
/// <para>
/// O codificador usa exatamente a mesma aritmética inteira (bugs R-10/R-11: o cabeçalho era gravado em
/// little-endian e o shift era aplicado ao contrário, produzindo ruído no hardware).
/// </para>
/// </summary>
public static class VagAdpcmEncoder
{
    public const uint VagMagic = 0x70474156; // "VAGp" lido como uint little-endian
    public const int SamplesPerBlock = 28;
    private const int HeaderSize = 48;

    // Coeficientes do SPU ×64 (F0, F1)
    private static readonly int[,] SpuFilters = { { 0, 0 }, { 60, 0 }, { 115, -52 }, { 98, -55 }, { 122, -60 } };

    /// <summary>
    /// O som com laço (bloco 2 do prompt de ferramentas, 23/10): o SPU repete do bloco com o bit 2 (início do laço) até o
    /// bloco com os bits 0 e 1 (fim do laço + repetição), em blocos de 28 amostras (DOCUMENTACAO_TECNICA_COMPLETA.md, as
    /// flags do bloco). Os pontos pedidos vão para o múltiplo de 28 mais perto (o fim, pelo menos um bloco depois do
    /// início); o que vem depois do fim do laço não entra (o SPU nunca chega lá). A emenda recebe uma rampa de 2 ms: os
    /// últimos 2 ms do laço se misturam com os 2 ms antes do início dele (o fim chega na mesma onda do começo, sem estalo).
    /// Devolve o VAG e os pontos usados (em amostras).
    /// </summary>
    public static (byte[] Vag, int LoopStart, int LoopEnd) EncodeLooped(short[] pcmSamples, int loopStart, int loopEnd, uint sampleRate = 22050,
        string sampleName = "SOUND")
    {
        ArgumentNullException.ThrowIfNull(pcmSamples);
        (int ini, int fim) = SnapLoop(loopStart, loopEnd, pcmSamples.Length);
        var pcm = new short[fim];
        Array.Copy(pcmSamples, pcm, Math.Min(fim, pcmSamples.Length));
        CrossfadeSeam(pcm, ini, fim, RampSamples(sampleRate));
        return (Encode(pcm, sampleRate, sampleName, ini / SamplesPerBlock, fim / SamplesPerBlock - 1), ini, fim);
    }

    /// <summary>Os pontos do laço no múltiplo de 28 amostras mais perto (o fim, pelo menos um bloco depois do início).</summary>
    public static (int Start, int End) SnapLoop(int loopStart, int loopEnd, int sampleCount)
    {
        if (sampleCount < SamplesPerBlock) throw new ArgumentException("o som tem menos de 28 amostras (um bloco)");
        int maxFim = (sampleCount + SamplesPerBlock - 1) / SamplesPerBlock * SamplesPerBlock;
        int Perto(int v) => (int)Math.Round(v / (double)SamplesPerBlock, MidpointRounding.AwayFromZero) * SamplesPerBlock;
        int ini = Math.Clamp(Perto(loopStart), 0, maxFim - SamplesPerBlock);
        int fim = Math.Clamp(Perto(loopEnd), ini + SamplesPerBlock, maxFim);
        return (ini, fim);
    }

    /// <summary>2 ms de amostras na taxa dada (pelo menos 1).</summary>
    public static int RampSamples(uint sampleRate) => Math.Max(1, (int)(sampleRate * 2 / 1000));

    /// <summary>
    /// A emenda do laço: as últimas <paramref name="n"/> amostras antes do fim vão, aos poucos, das delas para as que vêm
    /// antes do início (quando o SPU pula para o início, a onda continua de onde parou). Sem amostras antes do início
    /// (laço desde a amostra 0), a rampa vai do som até o valor do começo.
    /// </summary>
    public static void CrossfadeSeam(short[] pcm, int start, int end, int n)
    {
        n = Math.Min(n, end - start);
        for (int k = 0; k < n; k++)
        {
            int i = end - n + k;            // a amostra perto do fim
            int j = start - n + k;          // a que viria antes do início, no mesmo ponto da rampa
            int alvo = j >= 0 ? pcm[j] : pcm[start];
            // k = n - 1 é a última antes do pulo: já quase toda a onda de antes do início
            int peso = (k + 1) * 256 / (n + 1);
            pcm[i] = (short)((pcm[i] * (256 - peso) + alvo * peso) >> 8);
        }
    }

    /// <summary>O som tocado uma vez com a rampa de 2 ms entrando e saindo (sem estalo no começo e no fim).</summary>
    public static short[] WithEdgeRamps(short[] pcm, uint sampleRate)
    {
        var r = (short[])pcm.Clone();
        int n = Math.Min(RampSamples(sampleRate), r.Length / 2);
        for (int k = 0; k < n; k++)
        {
            r[k] = (short)(r[k] * k / n);
            r[r.Length - 1 - k] = (short)(r[r.Length - 1 - k] * k / n);
        }
        return r;
    }

    public static byte[] Encode(short[] pcmSamples, uint sampleRate = 22050, string sampleName = "SOUND") =>
        Encode(pcmSamples, sampleRate, sampleName, -1, -1);

    /// <summary>
    /// Bloco 3 (29/10): vários sons curtos num VAG só (o banco de fonemas), cada pedaço com um número inteiro de blocos de
    /// 28 amostras. O pedaço com laço repete do primeiro ao último bloco dele (0x04 no primeiro, 0x03 no último); o sem
    /// laço termina mudo (0x01). O primeiro bloco de cada pedaço usa o filtro 0 (não depende das amostras de antes): a
    /// voz que começa no meio do arquivo, ou volta ao começo do laço, decodifica igual ao que o codificador previu.
    /// </summary>
    public static byte[] EncodeSegments(IReadOnlyList<(short[] Pcm, bool Loop)> segments, uint sampleRate, string sampleName)
    {
        ArgumentNullException.ThrowIfNull(segments);
        int totalBlocks = 0;
        foreach (var (pcm, _) in segments)
        {
            if (pcm.Length == 0 || pcm.Length % SamplesPerBlock != 0)
                throw new ArgumentException($"cada pedaço tem de ter um múltiplo de {SamplesPerBlock} amostras (veio {pcm.Length})");
            totalBlocks += pcm.Length / SamplesPerBlock;
        }
        int dataSize = (totalBlocks + 1) * 16;
        byte[] output = new byte[HeaderSize + dataSize];
        WriteVagHeader(output, (uint)dataSize, sampleRate, sampleName);
        Span<short> block = stackalloc short[SamplesPerBlock];
        int b = 0;
        foreach (var (pcm, loop) in segments)
        {
            int n = pcm.Length / SamplesPerBlock;
            int s1 = 0, s2 = 0;
            for (int k = 0; k < n; k++, b++)
            {
                pcm.AsSpan(k * SamplesPerBlock, SamplesPerBlock).CopyTo(block);
                byte flags = loop
                    ? (byte)((k == 0 ? 0x04 : 0) | (k == n - 1 ? 0x03 : 0))
                    : k == n - 1 ? (byte)0x01 : (byte)0x00;
                EncodeBlock(block, ref s1, ref s2, flags, output.AsSpan(HeaderSize + b * 16, 16), k == 0);
            }
        }
        output[HeaderSize + totalBlocks * 16 + 1] = 0x07;
        return output;
    }

    /// <summary>Codifica; com o laço, o bloco <paramref name="loopStartBlock"/> leva 0x04 e o <paramref name="loopEndBlock"/>, 0x03.</summary>
    private static byte[] Encode(short[] pcmSamples, uint sampleRate, string sampleName, int loopStartBlock, int loopEndBlock)
    {
        ArgumentNullException.ThrowIfNull(pcmSamples);
        ArgumentNullException.ThrowIfNull(sampleName);

        int totalBlocks = Math.Max(1, (pcmSamples.Length + SamplesPerBlock - 1) / SamplesPerBlock);
        int dataSize = (totalBlocks + 1) * 16; // +1 bloco terminador
        byte[] output = new byte[HeaderSize + dataSize];
        WriteVagHeader(output, (uint)dataSize, sampleRate, sampleName);

        int s1 = 0;
        int s2 = 0;
        Span<short> block = stackalloc short[SamplesPerBlock];
        for (int b = 0; b < totalBlocks; ++b)
        {
            for (int i = 0; i < SamplesPerBlock; ++i)
            {
                int idx = b * SamplesPerBlock + i;
                block[i] = idx < pcmSamples.Length ? pcmSamples[idx] : (short)0;
            }
            // bit 0 = fim (sem o bit 1, a voz silencia); com o laço: bit 2 = início, bits 0 e 1 = fim com repetição
            byte flags = loopEndBlock >= 0
                ? (byte)((b == loopStartBlock ? 0x04 : 0) | (b == loopEndBlock ? 0x03 : 0))
                : b == totalBlocks - 1 ? (byte)0x01 : (byte)0x00;
            EncodeBlock(block, ref s1, ref s2, flags, output.AsSpan(HeaderSize + b * 16, 16));
        }

        // Bloco terminador padrão (flags 0x07), silencioso.
        output[HeaderSize + totalBlocks * 16 + 1] = 0x07;
        return output;
    }

    private static void WriteVagHeader(Span<byte> dst, uint dataSize, uint sampleRate, string name)
    {
        "VAGp"u8.CopyTo(dst);
        BinaryPrimitives.WriteUInt32BigEndian(dst[4..], 3u);          // versão
        BinaryPrimitives.WriteUInt32BigEndian(dst[8..], 0u);          // reservado
        BinaryPrimitives.WriteUInt32BigEndian(dst[12..], dataSize);   // bytes de dados após o cabeçalho
        BinaryPrimitives.WriteUInt32BigEndian(dst[16..], sampleRate);
        byte[] ascii = Encoding.ASCII.GetBytes(name);
        ascii.AsSpan(0, Math.Min(ascii.Length, 16)).CopyTo(dst[32..48]);
    }

    private static void EncodeBlock(ReadOnlySpan<short> samples, ref int s1, ref int s2, byte flags, Span<byte> dst, bool onlyFilter0 = false)
    {
        int bestFilter = 0;
        int bestShift = 0;
        long bestError = long.MaxValue;

        for (int f = 0; f < (onlyFilter0 ? 1 : 5); ++f)
        {
            for (int shift = 0; shift <= 12; ++shift)
            {
                long error = SimulateBlock(samples, s1, s2, f, shift, null);
                if (error < bestError)
                {
                    bestError = error;
                    bestFilter = f;
                    bestShift = shift;
                }
            }
        }

        Span<int> nibbles = stackalloc int[SamplesPerBlock];
        SimulateBlock(samples, s1, s2, bestFilter, bestShift, nibbles);

        dst[0] = (byte)((bestShift & 0x0F) | ((bestFilter & 0x07) << 4));
        dst[1] = flags;
        for (int i = 0; i < SamplesPerBlock; i += 2)
        {
            dst[2 + (i >> 1)] = (byte)((nibbles[i] & 0x0F) | ((nibbles[i + 1] & 0x0F) << 4));
        }

        // Avança o histórico exatamente como o decodificador do SPU fará.
        for (int i = 0; i < SamplesPerBlock; ++i)
        {
            int decoded = DecodeSample(nibbles[i], bestShift, bestFilter, s1, s2);
            s2 = s1;
            s1 = decoded;
        }
    }

    /// <summary>Quantiza o bloco com (filtro, shift); devolve o erro quadrático e, se pedido, os nibbles.</summary>
    private static long SimulateBlock(ReadOnlySpan<short> samples, int s1, int s2, int filter, int shift, Span<int> nibblesOut)
    {
        int step = 1 << (12 - shift); // o SPU multiplica o nibble por 2^(12 - shift)
        long error = 0;
        for (int i = 0; i < SamplesPerBlock; ++i)
        {
            int pred = (s1 * SpuFilters[filter, 0] + s2 * SpuFilters[filter, 1]) >> 6;
            int diff = samples[i] - pred;
            int nibble = (diff >= 0 ? diff + (step >> 1) : diff - (step >> 1)) / step;
            nibble = Math.Clamp(nibble, -8, 7);
            int decoded = DecodeSample(nibble, shift, filter, s1, s2);
            long e = samples[i] - decoded;
            error += e * e;
            if (!nibblesOut.IsEmpty)
            {
                nibblesOut[i] = nibble;
            }
            s2 = s1;
            s1 = decoded;
        }
        return error;
    }

    private static int DecodeSample(int nibble, int shift, int filter, int s1, int s2)
    {
        int sample = (short)((nibble & 0x0F) << 12) >> shift;
        sample += (s1 * SpuFilters[filter, 0] + s2 * SpuFilters[filter, 1]) >> 6;
        return Math.Clamp(sample, short.MinValue, short.MaxValue);
    }
}
