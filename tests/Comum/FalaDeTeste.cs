namespace EngineTests.Comum;

/// <summary>
/// Uma "fala" de teste para o lip-sync (item 52b), igual nas duas engines: trechos de silêncio e de senos com a frequência
/// de cada tipo de vogal (o "a" com o 1º formante perto de 800 Hz, o "u" perto de 300 Hz e o "i" com o 2º formante perto
/// de 2.500 Hz), cada trecho com um número inteiro de janelas de 1/15 s (na taxa de 11025 Hz, 735 amostras por janela).
/// </summary>
public static class FalaDeTeste
{
    public const int Taxa = 11025;

    /// <summary>Os trechos: a frequência (0 = silêncio), a amplitude e quantas janelas de 1/15 s.</summary>
    public static readonly (double Hz, double Amp, int Janelas)[] Trechos =
        [(0, 0, 3), (800, 10000, 6), (0, 0, 3), (300, 6000, 6), (2500, 3000, 6), (0, 0, 3)];

    public static short[] Pcm()
    {
        int porJanela = Taxa / 15;
        var r = new List<short>();
        foreach (var (hz, amp, janelas) in Trechos)
        {
            for (int i = 0; i < janelas * porJanela; i++) r.Add((short)Math.Round(amp * Math.Sin(2 * Math.PI * hz * i / Taxa)));
        }
        return [.. r];
    }

    /// <summary>O WAV PCM de 16 bits mono.</summary>
    public static byte[] Wav(short[] pcm, int taxa = Taxa)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + pcm.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(taxa);
        w.Write(taxa * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(pcm.Length * 2);
        foreach (short s in pcm) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }
}
