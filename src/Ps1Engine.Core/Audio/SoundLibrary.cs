using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Audio;

/// <summary>Uma amostra da biblioteca de sons, já classificada.</summary>
/// <param name="RelativePath">Caminho dentro da biblioteca, com '/' (ex.: <c>percussion_strange/door.wav</c>).</param>
/// <param name="Category">Família (Baixo, Guitarra, Percussão, Voz: rap, Efeito sonoro...).</param>
/// <param name="Subcategory">Tipo dentro da família (ex.: "bumbo", "elétrico (riffs)", o nome do cantor).</param>
/// <param name="Usage">Uso sugerido no jogo: efeito, instrumento, loop de música, voz ou ambiente.</param>
/// <param name="Style">Estilo musical sugerido pelo instrumento (o Music 2000 não marca gênero nas amostras).</param>
public sealed record LibrarySample(string RelativePath, string Folder, string Name, string Category, string Subcategory,
    string Usage, string Style, double Seconds, int Channels, int Rate, int Bits, long DataBytes);

/// <summary>Medição de nível de uma amostra (lê o áudio inteiro).</summary>
public sealed record SampleLevels(double PeakDb, double RmsDb, double SoundSeconds, double LeadingSilenceSeconds);

/// <summary>
/// Biblioteca local de sons (ex.: a "Sample library" do Music 2000, 2.888 WAV PCM 16 bits 44,1 kHz organizados em
/// pastas <c>família_tipo</c>). Fica só no computador do usuário (a licença do Music 2000 não permite pôr os sons
/// dentro de um produto de criação de música ou vídeo): o Studio lê a pasta, mostra o catálogo e converte só os sons
/// escolhidos para o jogo (que também não vão para o git).
/// <para>A classificação vem do nome da pasta. O gênero musical não existe nas amostras (no Music 2000 os gêneros
/// Beat, Drum'n'Bass, House, Rock, Techno e Trance são da biblioteca de riffs, que não faz parte desta cópia): o
/// estilo mostrado é uma sugestão pelo tipo de instrumento.</para>
/// </summary>
public static class SoundLibrary
{
    public const string UsageEffect = "Efeito do jogo";
    public const string UsageInstrument = "Instrumento (nota)";
    public const string UsageLoop = "Loop/riff de música";
    public const string UsageVoice = "Voz";
    public const string UsageAmbience = "Ambiente (fundo)";

    private static readonly Dictionary<string, string> Families = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bass"] = "Baixo", ["guitar"] = "Guitarra", ["melody"] = "Melodia", ["organ"] = "Órgão", ["pad"] = "Pad (fundo)",
        ["percussion"] = "Percussão", ["rapping"] = "Voz: rap", ["singing"] = "Voz: canto", ["sound effect"] = "Efeito sonoro",
        ["vinyl"] = "Vinil",
    };

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["acoustic"] = "acústico", ["electric notes"] = "elétrico (notas)", ["electric riffs"] = "elétrico (riffs)", ["synth"] = "sintetizado",
        ["acoustic notes"] = "acústico (notas)", ["acoustic riffs"] = "acústico (riffs)", ["distorted notes"] = "distorcido (notas)",
        ["distorted riffs"] = "distorcido (riffs)", ["distorted wah"] = "distorcido (wah)", ["effects"] = "efeitos",
        ["electric wah"] = "elétrico (wah)", ["hardsynth"] = "sintetizador forte", ["softsynth"] = "sintetizador suave", ["stab"] = "ataque curto",
        ["electric"] = "elétrico", ["cymbal"] = "pratos", ["hi hat"] = "chimbal", ["human"] = "corpo e voz", ["kickdrum"] = "bumbo",
        ["metal"] = "metal", ["snare"] = "caixa", ["strange"] = "estranha", ["toms"] = "tons", ["wooden"] = "madeira", ["world"] = "do mundo",
        ["animal"] = "animais", ["musical"] = "musical/sintético", ["objects"] = "objetos e natureza", ["crackle"] = "chiado",
        ["rocking"] = "scratch", ["stops"] = "paradas",
    };

    /// <summary>Procura a biblioteca do Music 2000 na documentação do projeto (a primeira pasta "Sample library").</summary>
    public static string? FindDefault(string startDir)
    {
        for (DirectoryInfo? d = new(Path.GetFullPath(startDir)); d != null; d = d.Parent)
        {
            string docs = Path.Combine(d.FullName, "DocumentaçãoExterna", "sounds");
            if (!Directory.Exists(docs)) continue;
            return Directory.EnumerateDirectories(docs, "Sample library", SearchOption.AllDirectories).OrderBy(x => x.Length).FirstOrDefault();
        }
        return null;
    }

    /// <summary>Família, tipo, uso e estilo a partir do nome da pasta (<c>família_tipo</c>) e da duração.</summary>
    public static (string Category, string Subcategory, string Usage, string Style) Classify(string folder, double seconds)
    {
        int us = folder.IndexOf('_', StringComparison.Ordinal);
        string fam = us < 0 ? folder : folder[..us];
        string type = us < 0 ? string.Empty : folder[(us + 1)..];
        string category = Families.GetValueOrDefault(fam, "Outros");
        string sub;
        if (fam.Equals("singing", StringComparison.OrdinalIgnoreCase) && type.StartsWith("spoken", StringComparison.OrdinalIgnoreCase))
        {
            category = "Voz: falada";
            sub = type.Length > 7 ? Capitalize(type[7..]) : "falada";
        }
        else if (fam is "rapping" or "singing")
        {
            sub = Capitalize(type);
        }
        else
        {
            sub = Types.GetValueOrDefault(type, type);
        }

        string usage = fam.ToLowerInvariant() switch
        {
            "sound effect" => seconds > 3 ? UsageAmbience : UsageEffect,
            "percussion" => type.Equals("world", StringComparison.OrdinalIgnoreCase) && seconds > 2 ? UsageLoop : UsageEffect,
            "vinyl" => type.Equals("stops", StringComparison.OrdinalIgnoreCase) ? UsageEffect : UsageLoop,
            "rapping" or "singing" => UsageVoice,
            "pad" => UsageAmbience,
            _ => type.Contains("riffs", StringComparison.OrdinalIgnoreCase) || type.Contains("wah", StringComparison.OrdinalIgnoreCase) ? UsageLoop : UsageInstrument,
        };

        string style = (fam.ToLowerInvariant(), type.ToLowerInvariant()) switch
        {
            ("bass", "synth") or ("melody", "hardsynth") or ("melody", "softsynth") or ("pad", "hardsynth") or ("pad", "softsynth")
                or ("melody", "stab") => "Eletrônica (techno, trance, house)",
            ("percussion", "kickdrum") or ("percussion", "snare") or ("percussion", "hi hat") or ("percussion", "cymbal") or ("percussion", "toms")
                => "Bateria (eletrônica e rock)",
            ("guitar", var t) when t.StartsWith("distorted", StringComparison.Ordinal) => "Rock pesado / metal",
            ("guitar", var t) when t.StartsWith("electric", StringComparison.Ordinal) || t == "effects" => "Rock / funk",
            ("bass", var t) when t.StartsWith("electric", StringComparison.Ordinal) => "Rock / funk",
            ("organ", "electric") => "Rock / soul",
            ("guitar", _) or ("bass", _) or ("melody", "acoustic") or ("organ", _) or ("pad", "acoustic") => "Acústico / pop",
            ("rapping", _) or ("vinyl", _) or ("percussion", "human") => "Hip hop",
            ("singing", _) => "Pop / dance (vocal)",
            ("percussion", "world") or ("percussion", "wooden") => "Do mundo / étnico",
            ("percussion", "strange") or ("percussion", "metal") or ("sound effect", "musical") => "Terror / suspense / industrial",
            ("sound effect", _) => "Natureza / ambiente",
            _ => "—",
        };
        return (category, sub, usage, style);
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Lê só o cabeçalho de cada WAV (rápido: a biblioteca inteira em poucos segundos).</summary>
    public static List<LibrarySample> Scan(string root)
    {
        var result = new List<LibrarySample>();
        if (!Directory.Exists(root)) return result;
        var buf = new byte[4096];
        foreach (string file in Directory.EnumerateFiles(root, "*.wav", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            int n;
            using (FileStream fs = File.OpenRead(file)) n = fs.Read(buf, 0, buf.Length);
            if (!TryReadHeader(buf.AsSpan(0, n), out int ch, out int rate, out int bits, out long data)) continue;
            string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            string folder = Path.GetFileName(Path.GetDirectoryName(file)) ?? string.Empty;
            double seconds = rate > 0 && ch > 0 && bits > 0 ? data / (double)(rate * ch * (bits / 8)) : 0;
            var (cat, sub, usage, style) = Classify(folder, seconds);
            result.Add(new LibrarySample(rel, folder, Path.GetFileNameWithoutExtension(file), cat, sub, usage, style, seconds, ch, rate, bits, data));
        }
        return result;
    }

    public static bool TryReadHeader(ReadOnlySpan<byte> d, out int channels, out int rate, out int bits, out long dataBytes)
    {
        channels = rate = bits = 0;
        dataBytes = 0;
        if (d.Length < 12 || !d[..4].SequenceEqual("RIFF"u8) || !d[8..12].SequenceEqual("WAVE"u8)) return false;
        int pos = 12;
        bool fmt = false;
        while (pos + 8 <= d.Length)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(d[(pos + 4)..]);
            if (d.Slice(pos, 4).SequenceEqual("fmt "u8) && pos + 24 <= d.Length)
            {
                channels = BinaryPrimitives.ReadUInt16LittleEndian(d[(pos + 10)..]);
                rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(d[(pos + 12)..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(d[(pos + 22)..]);
                fmt = BinaryPrimitives.ReadUInt16LittleEndian(d[(pos + 8)..]) == 1;
            }
            else if (d.Slice(pos, 4).SequenceEqual("data"u8))
            {
                dataBytes = size;
                return fmt;
            }
            pos += 8 + (int)size + (int)(size & 1);
        }
        return false;
    }

    /// <summary>Pico e RMS (dBFS), duração com som (acima de −50 dBFS) e silêncio no começo.</summary>
    public static SampleLevels Measure(short[] samples, uint rate)
    {
        if (samples.Length == 0 || rate == 0) return new SampleLevels(double.NegativeInfinity, double.NegativeInfinity, 0, 0);
        int peak = 0;
        double sum = 0;
        int first = -1, last = -1;
        const int Threshold = 103; // −50 dBFS de 32768
        for (int i = 0; i < samples.Length; i++)
        {
            int a = Math.Abs((int)samples[i]);
            if (a > peak) peak = a;
            sum += (double)samples[i] * samples[i];
            if (a >= Threshold)
            {
                if (first < 0) first = i;
                last = i;
            }
        }
        double Db(double v) => v <= 0 ? double.NegativeInfinity : 20 * Math.Log10(v / 32768.0);
        double rms = Math.Sqrt(sum / samples.Length);
        double sound = first < 0 ? 0 : (last - first + 1) / (double)rate;
        return new SampleLevels(Db(peak), Db(rms), sound, first < 0 ? 0 : first / (double)rate);
    }

    /// <summary>Relatório da biblioteca em Markdown (contagens por família, tipo, uso e estilo; formatos; durações).</summary>
    public static string Report(IReadOnlyList<LibrarySample> samples, string title)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("# ").Append(title).Append("\n\n");
        sb.Append(ci, $"**{samples.Count} amostras**, {samples.Sum(s => s.DataBytes) / 1048576.0:0} MB de áudio, ");
        sb.Append(ci, $"{samples.Sum(s => s.Seconds) / 60:0} minutos no total.\n\n");
        sb.Append("Formatos: ").Append(string.Join(", ", samples.GroupBy(s => $"{s.Bits} bits {s.Rate} Hz {(s.Channels == 1 ? "mono" : "estéreo")}")
            .OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ({g.Count()})"))).Append(".\n\n");
        if (samples.Count > 0)
        {
            var d = samples.Select(s => s.Seconds).OrderBy(x => x).ToList();
            sb.Append(ci, $"Duração: de {d[0]:0.00} s a {d[^1]:0.00} s (metade tem até {d[d.Count / 2]:0.00} s; 90% até {d[(int)(d.Count * 0.9)]:0.00} s).\n\n");
        }
        sb.Append("## Por família e tipo\n\n| Família | Tipo | Amostras | Duração média | Uso no jogo | Estilo sugerido |\n|---|---|---|---|---|---|\n");
        foreach (var g in samples.GroupBy(s => (s.Category, s.Subcategory)).OrderBy(g => g.Key.Category, StringComparer.Ordinal).ThenBy(g => g.Key.Subcategory, StringComparer.Ordinal))
        {
            string usage = string.Join(", ", g.Select(s => s.Usage).Distinct());
            sb.Append(ci, $"| {g.Key.Category} | {g.Key.Subcategory} | {g.Count()} | {g.Average(s => s.Seconds):0.0} s | {usage} | {g.First().Style} |\n");
        }
        sb.Append("\n## Por uso no jogo\n\n| Uso | Amostras |\n|---|---|\n");
        foreach (var g in samples.GroupBy(s => s.Usage).OrderByDescending(g => g.Count())) sb.Append(ci, $"| {g.Key} | {g.Count()} |\n");
        sb.Append("\n## Por estilo sugerido\n\n| Estilo (pelo instrumento) | Amostras |\n|---|---|\n");
        foreach (var g in samples.GroupBy(s => s.Style).OrderByDescending(g => g.Count())) sb.Append(ci, $"| {g.Key} | {g.Count()} |\n");
        return sb.ToString();
    }
}
