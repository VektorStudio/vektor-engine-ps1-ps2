using System.Globalization;
using Ps1Engine.Core.Assets.Audio;

namespace Ps1Engine.Core.Audio;

/// <summary>O volume medido de um som: o pico e o RMS em dB da escala cheia (0 dB = 32767).</summary>
public sealed record VolumeSom(string Arquivo, double PicoDb, double RmsDb, string? Aviso);

/// <summary>
/// F8 (28/11/2026): a conferência do volume dos sons do projeto (PS1 e PS2). Mede o pico e o RMS de cada <c>.vag</c> e
/// <c>.wav</c> das pastas de som e avisa o que passa de −1 dB de pico (estoura no SPU depois da reverberação) ou fica
/// longe de −16 dB RMS (mais de 8 dB acima ou abaixo: o som fica alto ou baixo demais ao lado dos outros). Só aviso:
/// nada é mudado nos sons aprovados.
/// </summary>
public static class ConferenciaVolume
{
    public const double PicoMaximoDb = -1.0, RmsAlvoDb = -16.0, RmsFolgaDb = 8.0;

    /// <summary>O pico e o RMS em dB (−∞ vira −120 no silêncio).</summary>
    public static (double PicoDb, double RmsDb) Medir(ReadOnlySpan<short> s)
    {
        if (s.Length == 0) return (-120, -120);
        int pico = 0;
        double soma = 0;
        foreach (short v in s)
        {
            int a = Math.Abs((int)v);
            if (a > pico) pico = a;
            soma += (double)v * v;
        }
        static double Db(double x) => x <= 0 ? -120 : 20 * Math.Log10(x / 32767.0);
        return (Db(pico), Db(Math.Sqrt(soma / s.Length)));
    }

    /// <summary>O aviso de um som medido, ou nulo se está dentro.</summary>
    public static string? Avisar(double picoDb, double rmsDb)
    {
        var a = new List<string>();
        if (picoDb > PicoMaximoDb) a.Add(string.Create(CultureInfo.InvariantCulture, $"o pico chega a {picoDb:0.0} dB (o máximo é {PicoMaximoDb:0} dB)"));
        if (rmsDb > -120 && Math.Abs(rmsDb - RmsAlvoDb) > RmsFolgaDb)
            a.Add(string.Create(CultureInfo.InvariantCulture, $"o RMS de {rmsDb:0.0} dB está {(rmsDb > RmsAlvoDb ? "alto" : "baixo")} (o alvo é {RmsAlvoDb:0} dB, ±{RmsFolgaDb:0})"));
        return a.Count == 0 ? null : string.Join("; ", a);
    }

    /// <summary>Todos os sons do projeto (<c>assets/</c> inteiro, os <c>.vag</c> e os <c>.wav</c>), medidos, em ordem.</summary>
    public static List<VolumeSom> Conferir(string projectDir)
    {
        var r = new List<VolumeSom>();
        string assets = Path.Combine(projectDir, "assets");
        if (!Directory.Exists(assets)) return r;
        foreach (string arq in Directory.EnumerateFiles(assets, "*.*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string ext = Path.GetExtension(arq).ToLowerInvariant();
            if (ext is not (".vag" or ".wav")) continue;
            short[] s;
            try
            {
                s = ext == ".vag" ? VagDecoder.Decode(File.ReadAllBytes(arq)).Samples : WavReader.Read(arq).Samples;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or IndexOutOfRangeException)
            {
                r.Add(new VolumeSom(Path.GetRelativePath(projectDir, arq), 0, 0, "não deu para ler: " + e.Message));
                continue;
            }
            var (p, rms) = Medir(s);
            r.Add(new VolumeSom(Path.GetRelativePath(projectDir, arq), p, rms, Avisar(p, rms)));
        }
        return r;
    }
}
