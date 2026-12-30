using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Audio;

/// <summary>Uma amostra de sampler no catálogo (caminho relativo à raiz da biblioteca de samplers, com '/').</summary>
public sealed record SamplerSample(string RelativePath, string Sampler, string Program, string Category, string Usage, string Style,
    double Seconds, int Channels, int Rate, int Bits, long DataBytes);

/// <summary>Uma mudança feita ao organizar (para desfazer): origem e destino absolutos.</summary>
public sealed record SamplerMove(string From, string To);

/// <summary>Resultado de organizar: quantos arquivos foram, o que ficou (já estava lá) e o catálogo.</summary>
public sealed record SamplerOrganizeResult(int Moved, int Skipped, List<SamplerSample> Catalog, List<string> Log);

/// <summary>
/// Biblioteca de samplers clássicos (E-mu Emax, E-mu Emulator II, Fairlight CMI, Roland S-50/550/770, convertidos para
/// o Akai S5000: WAV + programas AKP). São bibliotecas de fábrica de terceiros: ficam só no computador do usuário, em
/// <c>biblioteca/samplers</c> (fora do git), e só os sons escolhidos viram VAG para o jogo (também fora do git).
/// <para>Organizar move cada programa (o AKP e os WAV que ele usa, juntos, para o AKP continuar valendo) para
/// <c>&lt;Categoria&gt;/&lt;Sampler&gt;/&lt;pasta de origem&gt;/</c>; os WAV sem programa vão pela classificação do
/// próprio nome. O manifesto (<c>manifesto.json</c>) guarda cada mudança para desfazer; o catálogo
/// (<c>catalogo.json</c>) evita reler 17 mil cabeçalhos a cada abertura.</para>
/// <para>Classificação: palavras do nome do programa, da pasta e do arquivo (bass, string, kick, choir...) e, no
/// Emulator II, a pasta de categoria da própria biblioteca (BASS, DRUMS, SFX...). O estilo vem da época do sampler e,
/// para terror, de sons de clima (atmosferas, coros, sinos, trovão).</para>
/// </summary>
public static class SamplerLibrary
{
    public const string Prefix = "sampler:";
    public const string ManifestName = "manifesto.json", CatalogName = "catalogo.json";

    public const string Drums = "Bateria e percussão", Bass = "Baixo", Keys = "Piano e teclas", Organ = "Órgão", Strings = "Cordas e orquestra",
        Brass = "Metais", Winds = "Sopros e madeiras", Voices = "Vozes e coros", Plucked = "Guitarra e dedilhados", Bells = "Sinos e mallets",
        Synth = "Synth e pads", Ethnic = "Étnico", Effects = "Efeitos sonoros", Other = "Outros";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // ordem importa: a primeira categoria com palavra encontrada vence (efeitos antes de bateria: "crash" de vidro etc.)
    private static readonly (string Category, string[] Words)[] Keywords =
    [
        (Effects, ["sfx", "fx", "thunder", "crowd", "engine", "copter", "brook", "water", "wind", "rain", "door", "explos", "gun", "laser",
            "machine", "hydraul", "latch", "bolt", "noise", "boing", "bang", "scream", "laugh", "animal", "dog", "bird", "storm", "siren",
            "train", "car ", "glass", "footstep", "heart", "alien", "zap", "ghost", "creak", "metal hit", "battle", "effect", "ambien",
            "outdoor", "industrial"]),
        (Voices, ["choir", "vox", "voice", "vocal", "aah", "ooh", "sing", "chant", "breath"]),
        (Drums, ["kick", "kik", "kix", "snare", "snr", "hat", "hh", "chh", "ohh", "cymb", "crash", "ride", "tom", "drum", "perc", "clap",
            "808", "909", "606", "rim", "cowbell", "conga", "bongo", "shaker", "tamb", "timbal", "bd ", "sd "]),
        (Bass, ["bass", "bas ", "fretless", "slap"]),
        (Organ, ["organ", "orgn", "b3", "hammond", "pipe org"]),
        (Keys, ["piano", "grand", "rhodes", "epiano", "e.p", "clav", "harpsi", "cembalo", "dx7", "keys", "wurli", "rhod", "pno", "pian"]),
        (Brass, ["brass", "bras", "trump", "tpt", "horn", "trombone", "tbn", "tuba", "fanfare"]),
        (Winds, ["sax", "flute", "flt", "clarinet", "oboe", "bassoon", "recorder", "pan pipe", "panpipe", "whistle", "harmonica", "accordi"]),
        (Strings, ["string", "str ", "strs", "violin", "viola", "cello", "arco", "pizz", "orch", "ensembl", "ensmbl", "harp", "contrab", "strg", "bowed", "bowd", "viol"]),
        (Plucked, ["guitar", "gtr", "mandolin", "bandolim", "banjo", "uke", "dulcimer", "autoharp", "zither", "12str"]),
        (Bells, ["bell", "marimba", "vibe", "vibra", "xylo", "glock", "chime", "celest", "kalimba", "anklung", "balaphone", "bala-", "mallet", "steel drum"]),
        (Ethnic, ["ethnic", "koto", "sitar", "shaku", "tabla", "gamelan", "shamisen", "bagpipe", "didge", "arab", "afric", "india", "japan", "oriental"]),
        (Synth, ["synth", "pad", "analog", "swell", "atmos", "textur", "sweep", "wave", "digital", "fm ", "poly", "lead", "saw", "square",
            "prophet", "juno", "jupiter", "jx", "moog", "obx", "ob-x", "oberheim", "arp", "proteus", "space", "dream", "bliss", "cold", "giant"]),
    ];

    // pastas que são o próprio sampler (não um programa)
    private static readonly HashSet<string> ContainerFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "FAIRLIGHT", "EMULATOR 2", "ROLAND S 50", "ROLAND S 550", "ROLAND S770", "E-MU Emax", "E-MU Emulator II", "Fairlight CMI",
        "Roland S 50.550.770",
    };

    // pastas de categoria da biblioteca do Emulator II
    private static readonly Dictionary<string, string> EmulatorFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BASS"] = Bass, ["DRUMS"] = Drums, ["ETHNIC"] = Ethnic, ["SFX"] = Effects, ["SYNTHS"] = Synth, ["CLASSICAL"] = Strings,
    };

    private static readonly string[] HorrorWords = ["atmos", "swell", "choir", "chant", "bell", "chime", "thunder", "scream", "ghost", "creak",
        "storm", "wind", "heart", "breath", "alien", "dark", "cold", "space", "dream", "drone", "gong"];

    /// <summary>O nome do sampler pelo caminho (a pasta de topo da origem ou a segunda pasta no destino).</summary>
    public static string SamplerOf(string path)
    {
        string p = path.Replace('\\', '/').ToUpperInvariant();
        if (p.Contains("EMULATOR II", StringComparison.Ordinal) || p.Contains("EMULATOR 2", StringComparison.Ordinal)) return "E-mu Emulator II";
        if (p.Contains("EMAX", StringComparison.Ordinal)) return "E-mu Emax";
        if (p.Contains("FAIRLIGHT", StringComparison.Ordinal)) return "Fairlight CMI";
        if (p.Contains("S770", StringComparison.Ordinal)) return "Roland S-770";
        if (p.Contains("S 550", StringComparison.Ordinal) || p.Contains("S550", StringComparison.Ordinal)) return "Roland S-550";
        if (p.Contains("ROLAND", StringComparison.Ordinal) || p.Contains("S 50", StringComparison.Ordinal)) return "Roland S-50";
        return "Sampler";
    }

    /// <summary>Estilo pela época do sampler (e "Terror / suspense" para sons de clima).</summary>
    public static string StyleOf(string sampler, string text, string category)
    {
        string t = " " + text.ToLowerInvariant() + " ";
        if (HorrorWords.Any(w => t.Contains(w, StringComparison.Ordinal)) || category == Effects && t.Contains("thunder", StringComparison.Ordinal))
        {
            return "Terror / suspense";
        }
        return sampler switch
        {
            "Fairlight CMI" => "Anos 80: new wave / art pop",
            "E-mu Emulator II" => "Anos 80: synth-pop / trilha de filme",
            "E-mu Emax" => "Anos 80: pop / house",
            "Roland S-50" or "Roland S-550" or "Roland S-770" => "Fim dos 80: pop / orquestral digital",
            _ => "Retrô",
        };
    }

    /// <summary>Palavras de um nome (separa também "BrasEnsC3" em bras, ens, c3), em minúsculas.</summary>
    public static List<string> Tokens(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, "[A-Z]?[a-z]+|[A-Z]+(?![a-z])|[0-9]+")
            .Select(m => m.Value.ToLowerInvariant()).ToList();

    /// <summary>
    /// Categoria pelas palavras de um texto: palavra-chave de 4 letras ou mais vale em qualquer parte (bowdbass → bass);
    /// as curtas (tom, hat, sax, pad...) só como começo de palavra, para "custom" não virar bateria.
    /// </summary>
    public static string ClassifyText(string text)
    {
        string flat = " " + text.ToLowerInvariant().Replace('_', ' ').Replace('-', ' ') + " ";
        List<string> tokens = Tokens(text);
        foreach (var (cat, words) in Keywords)
        {
            foreach (string w in words)
            {
                string k = w.Trim();
                bool hit = k.Length >= 4 || k.Contains(' ', StringComparison.Ordinal) || k.Contains('.', StringComparison.Ordinal)
                    ? flat.Contains(k, StringComparison.Ordinal)
                    : tokens.Any(t => t.StartsWith(k, StringComparison.Ordinal));
                if (hit) return cat;
            }
        }
        return Other;
    }

    /// <summary>
    /// Categoria em etapas: o nome do programa (pasta ou AKP), a pasta de categoria do Emulator II (BASS, SFX...), os
    /// nomes das amostras do programa e, por último, o nome do arquivo.
    /// </summary>
    public static string Classify(string text, IEnumerable<string> folders, IEnumerable<string>? more = null)
    {
        string c = ClassifyText(text);
        if (c != Other) return c;
        foreach (string f in folders)
        {
            if (EmulatorFolders.TryGetValue(f, out string? ec)) return ec;
        }
        foreach (string m in more ?? [])
        {
            c = ClassifyText(m);
            if (c != Other) return c;
        }
        return Other;
    }

    /// <summary>Uso no jogo pela categoria e duração (os mesmos usos da biblioteca de sons).</summary>
    public static string UsageOf(string category, double seconds) => category switch
    {
        Effects => seconds > 3 ? SoundLibrary.UsageAmbience : SoundLibrary.UsageEffect,
        Drums => SoundLibrary.UsageEffect,
        Voices => seconds > 2 ? SoundLibrary.UsageAmbience : SoundLibrary.UsageVoice,
        Synth => seconds > 2 ? SoundLibrary.UsageAmbience : SoundLibrary.UsageInstrument,
        _ => SoundLibrary.UsageInstrument,
    };

    /// <summary>Nomes das amostras usadas por um programa AKP (cada "zone": byte de tamanho + nome de até 20 letras).</summary>
    public static List<string> AkpSampleNames(ReadOnlySpan<byte> akp)
    {
        var names = new List<string>();
        if (akp.Length < 12 || !akp[..4].SequenceEqual("RIFF"u8) || !akp[8..12].SequenceEqual("APRG"u8)) return names;
        for (int i = 12; i + 8 + 22 <= akp.Length; i++)
        {
            if (!akp.Slice(i, 4).SequenceEqual("zone"u8)) continue;
            int len = akp[i + 9];
            if (len is > 0 and <= 20)
            {
                string n = Encoding.ASCII.GetString(akp.Slice(i + 10, len)).TrimEnd('\0', ' ');
                if (n.Length > 0 && !names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
            }
            i += 7;
        }
        return names;
    }

    /// <summary>Procura a biblioteca organizada (<c>biblioteca/samplers</c>) subindo a partir de uma pasta.</summary>
    public static string? FindDefault(string startDir)
    {
        if (Environment.GetEnvironmentVariable("PS1_SAMPLER_LIBRARY") is { Length: > 0 } env && Directory.Exists(env)) return env;
        for (DirectoryInfo? d = new(Path.GetFullPath(startDir)); d != null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "biblioteca", "samplers");
            if (Directory.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>A origem (os samplers ainda na documentação externa), subindo a partir de uma pasta.</summary>
    public static string? FindSource(string startDir)
    {
        for (DirectoryInfo? d = new(Path.GetFullPath(startDir)); d != null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "DocumentaçãoExterna", "sounds", "samples");
            if (Directory.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>
    /// Plano de organização: para cada arquivo (WAV e AKP), o destino relativo. Os WAV usados por um programa vão junto
    /// com o primeiro programa que os usa (pela categoria do programa); os soltos, pela própria classificação.
    /// </summary>
    public static List<(string From, string ToRelative)> Plan(string sourceRoot)
    {
        var plan = new List<(string, string)>();
        foreach (string dir in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories).Prepend(sourceRoot))
        {
            string[] files = Directory.GetFiles(dir);
            var wavs = files.Where(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)).ToList();
            var akps = files.Where(f => f.EndsWith(".akp", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (wavs.Count == 0 && akps.Count == 0) continue;
            string rel = Path.GetRelativePath(sourceRoot, dir).Replace('\\', '/');
            // pastas que sobram depois do sampler (sem "akai s5000" e repetições do nome do sampler)
            List<string> folders = rel.Split('/').Where(s => s != "." && !s.Equals("akai s5000", StringComparison.OrdinalIgnoreCase)).ToList();
            string sampler = SamplerOf(rel);
            string sub = string.Join('/', folders.Where(f => SamplerOf(f) == "Sampler" || f.Contains(' ', StringComparison.Ordinal) && SamplerOf(f) != sampler).DefaultIfEmpty(""));
            string inner = folders.Count > 0 ? folders[^1] : sampler;
            if (ContainerFolders.Contains(inner) || folders.Count <= 2 && SamplerOf(inner) != "Sampler" && !inner.Contains('_', StringComparison.Ordinal))
            {
                inner = string.Empty; // a pasta é o próprio sampler (Fairlight, Roland), não um programa
            }
            var byName = wavs.ToDictionary(w => Path.GetFileNameWithoutExtension(w), w => w, StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string Dest(string category, string file) =>
                string.Join('/', new[] { category, sampler, inner, Path.GetFileName(file) }.Where(s => s.Length > 0));
            // a pasta inteira de um programa (Emax, Emulator II): tudo vai junto pela categoria da pasta
            bool programFolder = inner.Length > 0;
            if (programFolder)
            {
                string cat = Classify(inner, folders,
                    akps.Select(a => Path.GetFileNameWithoutExtension(a)).Concat(wavs.Take(8).Select(w => Path.GetFileNameWithoutExtension(w))));
                foreach (string f in wavs.Concat(akps)) plan.Add((f, Dest(cat, f)));
                continue;
            }
            foreach (string akp in akps)
            {
                List<string> names = AkpSampleNames(File.ReadAllBytes(akp));
                string program = Path.GetFileNameWithoutExtension(akp);
                string cat = Classify(program.StartsWith("S50_", StringComparison.OrdinalIgnoreCase) ? program[4..] : program, folders, names);
                plan.Add((akp, Dest(cat, akp)));
                foreach (string n in names)
                {
                    if (byName.TryGetValue(n, out string? w) && taken.Add(w)) plan.Add((w, Dest(cat, w)));
                }
            }
            foreach (string w in wavs.Where(w => !taken.Contains(w)))
            {
                plan.Add((w, Dest(Classify(Path.GetFileNameWithoutExtension(w), folders), w)));
            }
            _ = sub;
        }
        return plan;
    }

    /// <summary>
    /// Move os samplers para <paramref name="destRoot"/> (por categoria) e grava o manifesto (para desfazer) e o
    /// catálogo. Arquivo com o mesmo nome no destino não é sobrescrito (fica na origem e entra em Skipped).
    /// </summary>
    public static SamplerOrganizeResult Organize(string sourceRoot, string destRoot)
    {
        var log = new List<string>();
        var moves = LoadManifest(destRoot);
        int moved = 0, skipped = 0;
        foreach (var (from, toRel) in Plan(sourceRoot))
        {
            string to = Path.Combine(destRoot, toRel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(to))
            {
                skipped++;
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to);
            moves.Add(new SamplerMove(from, to));
            moved++;
        }
        SaveManifest(destRoot, moves);
        // tira as pastas que ficaram vazias na origem
        foreach (string d in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        }
        log.Add($"Samplers: {moved} arquivos movidos para {destRoot}" + (skipped > 0 ? $", {skipped} já existiam no destino (ficaram na origem)." : "."));
        List<SamplerSample> catalog = Scan(destRoot, rebuild: true);
        foreach (var g in catalog.GroupBy(s => s.Category).OrderByDescending(g => g.Count())) log.Add($"  {g.Key}: {g.Count()} amostras");
        return new SamplerOrganizeResult(moved, skipped, catalog, log);
    }

    /// <summary>Desfaz a organização: devolve cada arquivo à origem (pelo manifesto). Devolve quantos voltaram.</summary>
    public static int Undo(string destRoot)
    {
        List<SamplerMove> moves = LoadManifest(destRoot);
        int n = 0;
        for (int i = moves.Count - 1; i >= 0; i--)
        {
            SamplerMove m = moves[i];
            if (!File.Exists(m.To) || File.Exists(m.From)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(m.From)!);
            File.Move(m.To, m.From);
            n++;
        }
        File.Delete(Path.Combine(destRoot, ManifestName));
        File.Delete(Path.Combine(destRoot, CatalogName));
        foreach (string d in Directory.EnumerateDirectories(destRoot, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        }
        return n;
    }

    private static List<SamplerMove> LoadManifest(string destRoot)
    {
        string p = Path.Combine(destRoot, ManifestName);
        return File.Exists(p) ? JsonSerializer.Deserialize<List<SamplerMove>>(File.ReadAllText(p)) ?? [] : [];
    }

    private static void SaveManifest(string destRoot, List<SamplerMove> moves)
    {
        Directory.CreateDirectory(destRoot);
        File.WriteAllText(Path.Combine(destRoot, ManifestName), JsonSerializer.Serialize(moves, Json));
    }

    /// <summary>
    /// O catálogo da biblioteca organizada: lê <c>catalogo.json</c> (se o número de WAV bate) ou relê os cabeçalhos e grava.
    /// A categoria é a primeira pasta; o sampler, a segunda; o programa, a pasta do arquivo (ou o nome dele).
    /// </summary>
    public static List<SamplerSample> Scan(string root, bool rebuild = false)
    {
        if (!Directory.Exists(root)) return [];
        string cache = Path.Combine(root, CatalogName);
        if (!rebuild && File.Exists(cache))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<List<SamplerSample>>(File.ReadAllText(cache));
                if (cached != null && cached.Count > 0 && File.Exists(Path.Combine(root, cached[^1].RelativePath))) return cached;
            }
            catch (JsonException)
            {
                // catálogo estragado: relê abaixo
            }
        }
        var list = new List<SamplerSample>();
        var buf = new byte[4096];
        foreach (string file in Directory.EnumerateFiles(root, "*.wav", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            int n;
            using (FileStream fs = File.OpenRead(file)) n = fs.Read(buf, 0, buf.Length);
            if (!SoundLibrary.TryReadHeader(buf.AsSpan(0, n), out int ch, out int rate, out int bits, out long data)) continue;
            string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            string[] parts = rel.Split('/');
            string category = parts.Length > 2 ? parts[0] : Other;
            string sampler = parts.Length > 2 ? parts[1] : SamplerOf(rel);
            string program = parts.Length > 3 ? parts[^2] : Path.GetFileNameWithoutExtension(file);
            double seconds = rate > 0 && ch > 0 && bits > 0 ? data / (double)(rate * ch * (bits / 8)) : 0;
            list.Add(new SamplerSample(rel, sampler, program, category, UsageOf(category, seconds),
                StyleOf(sampler, program + " " + Path.GetFileNameWithoutExtension(file), category), seconds, ch, rate, bits, data));
        }
        File.WriteAllText(cache, JsonSerializer.Serialize(list, Json));
        return list;
    }

    /// <summary>O caminho no disco de uma escolha <c>sampler:...</c> (null se não é de sampler).</summary>
    public static string? Resolve(string sample, string? samplerRoot) =>
        sample.StartsWith(Prefix, StringComparison.Ordinal) && samplerRoot != null
            ? Path.Combine(samplerRoot, sample[Prefix.Length..].Replace('/', Path.DirectorySeparatorChar))
            : null;

    /// <summary>A amostra como item da aba Sons (caminho com o prefixo <c>sampler:</c>).</summary>
    public static LibrarySample ToLibrarySample(SamplerSample s) =>
        new(Prefix + s.RelativePath, s.Program, Path.GetFileNameWithoutExtension(s.RelativePath), "Sampler: " + s.Category,
            s.Sampler + " · " + s.Program, s.Usage, s.Style, s.Seconds, s.Channels, s.Rate, s.Bits, s.DataBytes);
}
