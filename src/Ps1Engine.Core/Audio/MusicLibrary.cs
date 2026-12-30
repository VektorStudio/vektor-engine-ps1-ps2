using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Audio;

/// <summary>O que o arquivo é dentro do jogo.</summary>
public enum MusicKind
{
    /// <summary>Música (vira faixa do CD).</summary>
    Musica = 0,

    /// <summary>Ambiente em loop (misturado na faixa da sala).</summary>
    Ambiente = 1,

    /// <summary>Efeito curto (susto, trovão: vai para a memória de som, a SPU).</summary>
    Efeito = 2,

    /// <summary>Instrumento (nota ou amostra para compor).</summary>
    Instrumento = 3,

    /// <summary>Batida, bateria ou loop de percussão.</summary>
    Batida = 4,
}

/// <summary>Em que momento do jogo combina.</summary>
public enum MusicMode
{
    Exploracao = 0,
    Tensao = 1,
    Perseguicao = 2,
    Menu = 3,
    Abertura = 4,
    Final = 5,
    Ambiente = 6,
    Susto = 7,
    Composicao = 8,
}

/// <summary>Um arquivo da biblioteca de músicas, já separado.</summary>
public sealed record MusicEntry(
    string RelPath, string Title, int Order, string Pack, string Genre, string Style, MusicKind Kind, MusicMode Mode, string Where, double Seconds, bool Loop)
{
    public string Extension => Path.GetExtension(RelPath).ToLowerInvariant();
}

/// <summary>
/// Biblioteca de músicas e ambientes do usuário (padrão: <c>DocumentaçãoExterna/sounds/Agrupados</c>, ou a variável
/// <c>PS1_MUSIC_LIBRARY</c>). Cada arquivo é separado por título, ordem, pacote, gênero, estilo, tipo, modo no jogo e
/// onde aplicar <b>pelo nome do pacote, do arquivo e pela duração</b> (o Studio não ouve os arquivos): é uma sugestão
/// que o usuário confere ouvindo e troca na aba Músicas. A duração vem do ffprobe (guardada num cache).
/// </summary>
public static partial class MusicLibrary
{
    public static readonly string[] Extensions = [".wav", ".mp3", ".ogg", ".flac", ".m4a", ".aac", ".opus"];

    public static readonly string[] KindNames = ["Música", "Ambiente", "Efeito", "Instrumento", "Batida"];

    public static readonly string[] ModeNames = ["Exploração", "Tensão", "Perseguição", "Menu", "Abertura", "Final e créditos", "Ambiente de sala", "Susto", "Composição"];

    public static string? FindDefault(string? startDir = null)
    {
        string? env = Environment.GetEnvironmentVariable("PS1_MUSIC_LIBRARY");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
        foreach (string? start in new[] { startDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
            {
                string c = Path.Combine(d.FullName, "DocumentaçãoExterna", "sounds", "Agrupados");
                if (Directory.Exists(c)) return c;
            }
        }
        return null;
    }

    /// <summary>Todos os arquivos de som da pasta, separados (ordem: pacote, ordem, título).</summary>
    public static List<MusicEntry> Scan(string root, Func<string, double?>? duration = null)
    {
        var cache = DurationCache.Load();
        var list = new List<MusicEntry>();
        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string f in files)
        {
            double secs = cache.Get(f) ?? duration?.Invoke(f) ?? WavSeconds(f) ?? 0;
            cache.Set(f, secs);
            list.Add(Classify(Path.GetRelativePath(root, f).Replace('\\', '/'), secs));
        }
        cache.Save();
        // ordem dentro do pacote: o número do arquivo, senão a posição em ordem alfabética
        var result = new List<MusicEntry>();
        foreach (var g in list.GroupBy(e => e.Pack))
        {
            int n = 0;
            foreach (MusicEntry e in g.OrderBy(e => e.Order == 0 ? int.MaxValue : e.Order).ThenBy(e => e.RelPath, StringComparer.OrdinalIgnoreCase))
            {
                n++;
                result.Add(e.Order == 0 ? e with { Order = n } : e);
            }
        }
        return [.. result.OrderBy(e => e.Pack, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Order)];
    }

    /// <summary>Duração de um WAV PCM pelo cabeçalho (sem o FFmpeg); null se não for um WAV simples.</summary>
    public static double? WavSeconds(string path)
    {
        if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var fs = File.OpenRead(path);
            using var r = new BinaryReader(fs);
            if (new string(r.ReadChars(4)) != "RIFF") return null;
            r.ReadInt32();
            if (new string(r.ReadChars(4)) != "WAVE") return null;
            int byteRate = 0;
            while (fs.Position + 8 <= fs.Length)
            {
                string id = new(r.ReadChars(4));
                int size = r.ReadInt32();
                if (id == "fmt ")
                {
                    r.ReadInt16();
                    r.ReadInt16();
                    r.ReadInt32();
                    byteRate = r.ReadInt32();
                    fs.Seek(size - 12, SeekOrigin.Current);
                }
                else if (id == "data")
                {
                    return byteRate > 0 ? Math.Min(size, fs.Length - fs.Position) / (double)byteRate : null;
                }
                else
                {
                    fs.Seek(size + (size & 1), SeekOrigin.Current);
                }
            }
        }
        catch (IOException)
        {
            return null; // inclui o fim do arquivo antes da hora
        }
        return null;
    }

    [GeneratedRegex(@"^(\d+)\s*[-._ ]\s*(.+)$")]
    private static partial Regex Numbered();

    private static bool Has(string s, params string[] words) => words.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static string Clean(string name) =>
        Regex.Replace(name.Replace('_', ' ').Replace("ÔÇÖ", "'", StringComparison.Ordinal), @"\s+", " ").Trim();

    /// <summary>Separa um arquivo pelo caminho (pacote/pasta/nome) e pela duração.</summary>
    public static MusicEntry Classify(string relPath, double seconds)
    {
        string[] parts = relPath.Split('/');
        string pack = parts.Length > 1 ? parts[0] : "Avulsos";
        string folder = parts.Length > 2 ? parts[^2] : string.Empty;
        string name = Clean(Path.GetFileNameWithoutExtension(relPath));
        int order = 0;
        Match m = Numbered().Match(name);
        if (m.Success)
        {
            order = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            name = m.Groups[2].Value.Trim();
        }
        string p = pack.ToLowerInvariant();
        string all = relPath.ToLowerInvariant();
        (string Genre, string Style, MusicKind Kind, MusicMode Mode, string Where, bool Loop) c;

        if (Has(p, "analog terror"))
        {
            c = TerrorTrack(name);
        }
        else if (Has(name, "fear") || Has(name, "bad omens"))
        {
            name = name.Replace("Fear Vol1 01", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(" Loop", " (loop)", StringComparison.OrdinalIgnoreCase).Trim();
            c = ("Terror", "Loop de tensão", MusicKind.Musica, MusicMode.Perseguicao, "Música de perseguição (inimigo viu o jogador) ou sala de perigo", true);
        }
        else if (Has(p, "soundscapes"))
        {
            c = Soundscape(name, seconds);
        }
        else if (Has(p, "rain", "thunder"))
        {
            c = RainThunder(folder, ref name);
        }
        else if (Has(p, "electro drums"))
        {
            c = Has(folder, "fx")
                ? ("Eletrônica", "Efeito eletrônico", MusicKind.Efeito, MusicMode.Susto, "Susto curto (choque, estalo) ou efeito de interface", false)
                : ("Eletrônica", "Bateria eletrônica: " + folder.Replace("Electro ", string.Empty, StringComparison.Ordinal).Replace(" 1", string.Empty, StringComparison.Ordinal), MusicKind.Batida, MusicMode.Composicao, "Instrumento para compor (aba Sons)", false);
        }
        else if (Has(p, "retro drum"))
        {
            c = ("Eletrônica retrô", "Bateria eletrônica dos anos 80 (" + folder + ")", MusicKind.Batida, MusicMode.Composicao, "Instrumento para compor (aba Sons)", false);
        }
        else if (Has(p, "factory"))
        {
            c = Has(folder, "soundfx")
                ? ("Industrial", "Efeito de fábrica", MusicKind.Efeito, MusicMode.Susto, "Susto em fábrica, porão ou sala de máquinas (sem inimigo)", false)
                : Has(folder, "percussion")
                    ? ("Industrial", "Percussão industrial", MusicKind.Batida, MusicMode.Composicao, "Instrumento para compor ou golpe metálico de susto", false)
                    : ("Industrial", "Instrumento industrial", MusicKind.Instrumento, MusicMode.Composicao, "Instrumento para compor (aba Sons)", false);
        }
        else if (Has(p, "vbr mp3"))
        {
            c = Music2000Demo(ref name);
        }
        else
        {
            c = seconds >= 45
                ? ("Sem gênero", "Música", MusicKind.Musica, MusicMode.Exploracao, "Música de sala", true)
                : ("Sem gênero", "Efeito", MusicKind.Efeito, MusicMode.Susto, "Susto ou efeito", false);
        }
        return new MusicEntry(relPath, name, order, pack, c.Genre, c.Style, c.Kind, c.Mode, c.Where, seconds, c.Loop);
    }

    private static (string, string, MusicKind, MusicMode, string, bool) TerrorTrack(string t)
    {
        const string g = "Terror";
        if (Has(t, "menu")) return (g, "Downtempo saturado", MusicKind.Musica, MusicMode.Menu, "Tela de início e menu", true);
        if (Has(t, "intro")) return (g, "Vinheta VHS", MusicKind.Musica, MusicMode.Abertura, "Abertura do estúdio ou vídeo de abertura", false);
        if (Has(t, "no more running", "not looking", "shifting creatures")) return (g, "Tensão crescente", MusicKind.Musica, MusicMode.Perseguicao, "Música de perseguição (inimigo viu o jogador)", true);
        if (Has(t, "growling", "consumed", "glitched")) return (g, "Experimental / ruído", MusicKind.Musica, MusicMode.Tensao, "Sala de perigo, antes de um susto", true);
        if (Has(t, "tension", "dread", "found archive", "bad discoveries")) return (g, "Tensão", MusicKind.Musica, MusicMode.Tensao, "Sala com perigo ou segredo", true);
        if (Has(t, "no one left", "remember")) return (g, Has(t, "synth") ? "Synth retrô de terror" : "Melancólica", MusicKind.Musica, MusicMode.Final, "Tela do final e créditos", false);
        if (Has(t, "dungeon", "tunnel", "deep roaming")) return (g, "Drone subterrâneo", MusicKind.Musica, MusicMode.Exploracao, "Porões, túneis e masmorras", true);
        if (Has(t, "dead city", "nocturnal")) return (g, "Ambiente urbano noturno", MusicKind.Musica, MusicMode.Exploracao, "Ruas e áreas externas à noite", true);
        if (Has(t, "cosmic", "liminal", "entities", "drone")) return (g, "Drone / espaço liminar", MusicKind.Musica, MusicMode.Exploracao, "Salas vazias e corredores (exploração)", true);
        return (g, "Ambiente sombrio", MusicKind.Musica, MusicMode.Exploracao, "Salas (exploração)", true);
    }

    private static (string, string, MusicKind, MusicMode, string, bool) RainThunder(string folder, ref string name)
    {
        const string g = "Ambiente natural";
        string num = Regex.Match(name, @"(\d+)$").Value;
        if (Has(folder, "heavy"))
        {
            name = $"Trovão forte {num}";
            return (g, "Trovão forte", MusicKind.Efeito, MusicMode.Susto, "Susto: trovão em tempo aleatório (corta os primeiros segundos para a memória de som)", false);
        }
        if (Has(folder, "distant"))
        {
            name = $"Trovão distante {num}";
            return (g, "Tempestade ao longe", MusicKind.Ambiente, MusicMode.Ambiente, "Ambiente de tempestade ao longe (misturado na faixa da sala) ou susto curto", true);
        }
        (string where, string title) = name.ToLowerInvariant() switch
        {
            var n when n.Contains("sewer", StringComparison.Ordinal) => ("Esgoto, porão alagado", "Chuva no esgoto"),
            var n when n.Contains("traffic", StringComparison.Ordinal) => ("Rua com carros, cidade", "Chuva com trânsito"),
            var n when n.Contains("umbrella", StringComparison.Ordinal) => ("Área externa coberta, varanda", "Chuva no guarda-chuva"),
            var n when n.Contains("window", StringComparison.Ordinal) => ("Quarto ou sala com janela", "Chuva na janela"),
            _ => ("Rua, quintal, área externa", "Chuva na rua"),
        };
        name = $"{title} {num}";
        return (g, "Chuva", MusicKind.Ambiente, MusicMode.Ambiente, $"Ambiente em loop: {where} (misturado na faixa da sala)", true);
    }

    private static (string, string, MusicKind, MusicMode, string, bool) Soundscape(string n, double seconds)
    {
        const string g = "Ambiente / sound design";
        if (seconds < 3) return (g, "Efeito curto", MusicKind.Efeito, MusicMode.Susto, "Susto curto", false);
        if (Has(n, "ghost", "haunted", "make it stop", "otherverse", "wrong deck", "tonal"))
            return (g, "Sobrenatural", MusicKind.Ambiente, MusicMode.Susto, "Susto ou ambiente de sala assombrada (quarto, sótão)", true);
        if (Has(n, "nightfall", "night respiration", "sleeping"))
            return (g, "Noturno", MusicKind.Ambiente, MusicMode.Ambiente, "Ambiente de quarto, corredor ou exterior à noite", true);
        if (Has(n, "jungle", "bugs", "critters", "creepers", "cicadas", "creek", "infested"))
            return (g, "Natureza / insetos", MusicKind.Ambiente, MusicMode.Ambiente, "Ambiente de jardim, mata, esgoto ou porão úmido", true);
        if (Has(n, "volt", "voltage", "reactor", "radar", "control", "computer", "tractor"))
            return (g, "Elétrico / máquinas", MusicKind.Ambiente, MusicMode.Ambiente, "Ambiente de laboratório, sala de controle ou gerador", true);
        if (Has(n, "metal", "mechanical", "lathe", "hammers", "wheels", "robot", "engine", "boiling", "bowed steel", "foundations", "clock", "copy room"))
            return (g, "Industrial / mecânico", MusicKind.Ambiente, MusicMode.Ambiente, "Ambiente de fábrica, porão, sala de máquinas ou escritório", true);
        return (g, "Atmosférico", MusicKind.Ambiente, MusicMode.Ambiente, "Ambiente de sala", true);
    }

    private static (string, string, MusicKind, MusicMode, string, bool) Music2000Demo(ref string name)
    {
        // "Tutorial Tracks - Lesson 1", "Example Riffs - Industrial", "Drumloops - Jazzy", "Instrument Samples - Bass - Phatter"
        string[] s = name.Split(" - ", StringSplitOptions.TrimEntries);
        string group = s[0];
        name = s.Length > 1 ? string.Join(" - ", s.Skip(1)) : name;
        const string lib = " (demonstração do Music 2000: siga a licença dele)";
        if (Has(group, "tutorial")) return ("Eletrônica", "Faixa de aula", MusicKind.Musica, MusicMode.Menu, "Música de menu ou sala de som" + lib, true);
        if (Has(group, "riffs")) return (s.Length > 1 ? s[1] : "Eletrônica", "Riff de exemplo", MusicKind.Musica, MusicMode.Exploracao, "Música curta em loop" + lib, true);
        if (Has(group, "drumloops")) return (DrumGenre(name), "Loop de bateria", MusicKind.Batida, MusicMode.Composicao, "Base para compor" + lib, true);
        string cat = s.Length > 2 ? s[1] : "Amostra";
        if (s.Length > 2) name = s[2];
        return ("Instrumento", cat, MusicKind.Instrumento, MusicMode.Composicao, "Instrumento para compor" + lib, false);
    }

    private static string DrumGenre(string n) =>
        Has(n, "drum&bass", "drum & bass") ? "Drum'n'Bass" :
        Has(n, "industry", "kraft", "metal") ? "Industrial" :
        Has(n, "r&b", "rnb") ? "R&B" :
        Has(n, "jazzy") ? "Jazz" :
        Has(n, "rave", "club", "warehouse", "transgroove") ? "House / rave" :
        Has(n, "funky") ? "Funk" : "Eletrônica";

    /// <summary>Cache das durações (ffprobe é lento para 400 arquivos): caminho + tamanho + data → segundos.</summary>
    private sealed class DurationCache
    {
        private static string FilePath => Path.Combine(Path.GetTempPath(), "ps1engine_musicas_duracoes.json");
        private Dictionary<string, double> _d = new(StringComparer.Ordinal);
        private bool _dirty;

        private static string Key(string f)
        {
            var i = new FileInfo(f);
            return $"{i.FullName}|{i.Length}|{i.LastWriteTimeUtc.Ticks}";
        }

        public static DurationCache Load()
        {
            var c = new DurationCache();
            try
            {
                if (File.Exists(FilePath)) c._d = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(FilePath)) ?? c._d;
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                c._d = new Dictionary<string, double>(StringComparer.Ordinal); // cache estragado: começa vazio e mede tudo de novo
            }
            return c;
        }

        public double? Get(string f) => _d.TryGetValue(Key(f), out double s) && s > 0 ? s : null;

        public void Set(string f, double s)
        {
            if (s <= 0 || Get(f) is not null) return;
            _d[Key(f)] = s;
            _dirty = true;
        }

        public void Save()
        {
            if (!_dirty) return;
            try
            {
                File.WriteAllText(FilePath, JsonSerializer.Serialize(_d));
            }
            catch (IOException)
            {
                // sem cache: mede de novo da próxima vez
            }
        }
    }
}
