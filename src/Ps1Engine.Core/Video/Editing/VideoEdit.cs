using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Video.Editing;

/// <summary>Tipo de faixa da linha do tempo do editor de vídeo.</summary>
public enum EditTrackKind
{
    /// <summary>Vídeo (MP4, AVI, MKV, MOV, WEBM...), com o som dele.</summary>
    Video = 0,

    /// <summary>Imagem parada ou GIF animado (PNG, JPG, BMP, GIF).</summary>
    Imagem = 1,

    /// <summary>Som (WAV, MP3, OGG, FLAC, M4A...).</summary>
    Audio = 2,

    /// <summary>Legenda embaixo da tela (texto num estilo do fonts.json).</summary>
    Legenda = 3,

    /// <summary>Título livre na tela (texto, estilo e posição).</summary>
    Titulo = 4,
}

/// <summary>Como a imagem de origem entra no quadro do PS1.</summary>
public enum EditFit
{
    /// <summary>Inteira, com faixas pretas se a proporção for outra.</summary>
    Encaixar = 0,

    /// <summary>Enche a tela e corta o que sobra.</summary>
    Preencher = 1,

    /// <summary>Estica para o tamanho da tela.</summary>
    Esticar = 2,
}

/// <summary>Um pedaço na linha do tempo.</summary>
public sealed class EditClip
{
    /// <summary>Arquivo de origem, relativo ao projeto (vídeo, imagem, GIF ou som).</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Onde começa na linha do tempo (s).</summary>
    public double Start { get; set; }

    /// <summary>Quanto dura (s).</summary>
    public double Duration { get; set; } = 3;

    /// <summary>De onde começa dentro da origem (s): o corte do começo.</summary>
    public double In { get; set; }

    /// <summary>Volume (0 a 200%) do som da origem.</summary>
    public int Volume { get; set; } = 100;

    /// <summary>Entrada e saída suaves (s): imagem do transparente (ou do preto) e som do silêncio.</summary>
    public double FadeIn { get; set; }

    public double FadeOut { get; set; }

    public EditFit Fit { get; set; }

    /// <summary>Texto da legenda ou do título ('\n' quebra a linha).</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Estilo do fonts.json para a legenda ou o título (vazio = o 1º estilo com fonte própria).</summary>
    public string Style { get; set; } = string.Empty;

    /// <summary>Posição do título (pixels da tela: x pelo alinhamento do estilo, y = topo).</summary>
    public int X { get; set; } = 160;

    public int Y { get; set; } = 100;

    public double End => Start + Duration;

    public EditClip Clone() => (EditClip)MemberwiseClone();
}

public sealed class EditTrack
{
    public EditTrackKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Faixa desligada (não entra na prévia nem no vídeo).</summary>
    public bool Muted { get; set; }

    public List<EditClip> Clips { get; set; } = [];

    public EditTrack Clone() => new() { Kind = Kind, Name = Name, Muted = Muted, Clips = [.. Clips.Select(c => c.Clone())] };
}

/// <summary>
/// Uma edição (edits/&lt;id&gt;.edit.json): faixas de vídeo, imagem/GIF, som, legenda e título numa linha do tempo, no
/// tamanho e na velocidade do vídeo do PS1. O build monta os quadros (EditRenderer) e converte com o psxavenc como
/// qualquer vídeo do jogo (videos.json, origem "edicao:&lt;id&gt;").
/// </summary>
public sealed class VideoEdit
{
    public const string Prefix = "edicao:";

    public int Version { get; set; } = 1;

    public string Id { get; set; } = "EDICAO";

    public string Name { get; set; } = "Nova edição";

    public int Width { get; set; } = 320;

    public int Height { get; set; } = 240;

    public int Fps { get; set; } = 15;

    public int AudioRate { get; set; } = 37800;

    public bool Stereo { get; set; } = true;

    /// <summary>Para qual console é a edição: "ps1" (o padrão: o MDEC e o som XA) ou "ps2" (as regras de <see cref="Ps2VideoRules"/>).</summary>
    public string Console { get; set; } = "ps1";

    /// <summary>Cor do fundo onde não há imagem.</summary>
    public byte[] Background { get; set; } = [0, 0, 0];

    public List<EditTrack> Tracks { get; set; } = [];

    /// <summary>Fim do último pedaço (s).</summary>
    public double Duration => Tracks.Where(t => !t.Muted).SelectMany(t => t.Clips).Select(c => c.End).DefaultIfEmpty(0).Max();

    public int FrameCount => (int)Math.Ceiling(Duration * Fps - 1e-9);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() },
    };

    public static string PathIn(string projectDir, string id) => Path.Combine(projectDir, "edits", id.ToLowerInvariant() + ".edit.json");

    public static VideoEdit Load(string path) =>
        JsonSerializer.Deserialize<VideoEdit>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("edição vazia");

    public static VideoEdit FromJson(string json) => JsonSerializer.Deserialize<VideoEdit>(json, Options) ?? new VideoEdit();

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir, Id);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p + ".tmp", ToJson());
        File.Move(p + ".tmp", p, overwrite: true);
    }

    public static List<string> ListIds(string projectDir)
    {
        string dir = Path.Combine(projectDir, "edits");
        if (!Directory.Exists(dir)) return [];
        return [.. Directory.GetFiles(dir, "*.edit.json").Select(f => Path.GetFileName(f)[..^".edit.json".Length].ToUpperInvariant()).Order(StringComparer.Ordinal)];
    }

    public VideoEdit Clone() => FromJson(ToJson());

    /// <summary>Uma edição nova com as faixas de sempre (vídeo, imagem, som, legenda, título).</summary>
    public static VideoEdit New(string id, string name) => new()
    {
        Id = id, Name = name,
        Tracks =
        [
            new EditTrack { Kind = EditTrackKind.Video, Name = "Vídeo 1" },
            new EditTrack { Kind = EditTrackKind.Imagem, Name = "Imagem 1" },
            new EditTrack { Kind = EditTrackKind.Audio, Name = "Som 1" },
            new EditTrack { Kind = EditTrackKind.Audio, Name = "Som 2" },
            new EditTrack { Kind = EditTrackKind.Legenda, Name = "Legenda" },
            new EditTrack { Kind = EditTrackKind.Titulo, Name = "Título" },
        ],
    };

    public static bool IsEdit(string? source) => source != null && source.StartsWith(Prefix, StringComparison.Ordinal);

    public static readonly string[] VideoExtensions = [".mp4", ".avi", ".mkv", ".mov", ".webm", ".mpg", ".mpeg", ".m4v", ".wmv", ".str"];
    public static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tga"];
    public static readonly string[] AudioExtensions = [".wav", ".mp3", ".ogg", ".flac", ".m4a", ".aac", ".opus", ".wma"];

    /// <summary>A faixa certa para um arquivo, pela extensão (null = não serve).</summary>
    public static EditTrackKind? KindOf(string path)
    {
        string e = Path.GetExtension(path).ToLowerInvariant();
        if (VideoExtensions.Contains(e)) return EditTrackKind.Video;
        if (ImageExtensions.Contains(e)) return EditTrackKind.Imagem;
        if (AudioExtensions.Contains(e)) return EditTrackKind.Audio;
        return null;
    }

    public List<string> Validate()
    {
        var p = new List<string>();
        if (string.IsNullOrEmpty(Id) || Id.Length > 8 || !Id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) p.Add("nome curto com A-Z, 0-9 e _, até 8");
        p.AddRange(Ps2VideoRules.ForPs2(this) ? Ps2VideoRules.Check(this) : Ps1VideoRules.Check(this).Where(r => r.Blocks).Select(r => r.Text));
        foreach (EditTrack t in Tracks)
        {
            foreach (EditClip c in t.Clips)
            {
                string who = $"{t.Name} em {c.Start.ToString("0.00", CultureInfo.InvariantCulture)} s";
                if (c.Duration <= 0) p.Add($"{who}: duração maior que zero");
                if (c.Start < 0 || c.In < 0) p.Add($"{who}: começo e corte não podem ser negativos");
                if (c.Volume is < 0 or > 200) p.Add($"{who}: volume de 0 a 200%");
                if (c.FadeIn < 0 || c.FadeOut < 0 || c.FadeIn + c.FadeOut > c.Duration + 1e-9) p.Add($"{who}: entrada + saída suaves cabem na duração");
                if (t.Kind is EditTrackKind.Video or EditTrackKind.Imagem or EditTrackKind.Audio && string.IsNullOrWhiteSpace(c.Source)) p.Add($"{who}: sem arquivo");
            }
        }
        return p;
    }
}

/// <summary>Um aviso ou erro das regras do vídeo no PS1.</summary>
public sealed record Ps1VideoRule(bool Blocks, string Text);

/// <summary>
/// As regras do vídeo do PS1 (psxavenc + o fmv.c do jogo; ver docs/VIDEO_FMV.md): tamanho em múltiplos de 16 até 320x240
/// (o MDEC trabalha em blocos de 16x16), quadros por segundo que dividem a leitura do CD, som XA em 37800 ou 18900 Hz e
/// o espaço: o CD em velocidade dupla lê 150 setores por segundo (2048 bytes de dados cada), e parte deles é do
/// som XA (o resto é do vídeo).
/// </summary>
public static class Ps1VideoRules
{
    public const int SectorsPerSecond = 150;   // CD em velocidade dupla
    public const int SectorBytes = 2048;       // dados (Form 1) de um setor de vídeo
    public const long CdBytes = 650L * 1024 * 1024;
    public static readonly int[] AllowedFps = [10, 12, 15, 20, 30];
    public static readonly int[] AllowedRates = [37800, 18900];

    /// <summary>
    /// Setores de som XA por segundo: um setor XA leva 4032 amostras (18 grupos de 224, ADPCM de 4 bits), somando os
    /// canais. 37800 Hz estéreo = 18,75 setores/s (1 a cada 8 na velocidade dupla); mono ou 18900 Hz, a metade.
    /// </summary>
    public static double AudioSectorsPerSecond(int rate, bool stereo) => rate * (stereo ? 2.0 : 1.0) / 4032.0;

    /// <summary>Setores de vídeo por quadro: o que sobra da leitura depois do som, dividido pelos quadros.</summary>
    public static double VideoSectorsPerFrame(int fps, int rate = 37800, bool stereo = true) => (SectorsPerSecond - AudioSectorsPerSecond(rate, stereo)) / fps;

    /// <summary>Bytes que o vídeo ocupa no CD (setores brutos de 2352 bytes, como o .STR).</summary>
    public static long CdSize(double seconds) => (long)Math.Ceiling(seconds * SectorsPerSecond) * 2352;

    public static List<Ps1VideoRule> Check(VideoEdit e)
    {
        var r = new List<Ps1VideoRule>();
        var ci = CultureInfo.InvariantCulture;
        if (e.Width is < 16 or > 320 || e.Width % 16 != 0) r.Add(new(true, "largura em múltiplos de 16, até 320 (o MDEC monta blocos de 16x16)"));
        if (e.Height is < 16 or > 240 || e.Height % 16 != 0) r.Add(new(true, "altura em múltiplos de 16, até 240"));
        if (!AllowedFps.Contains(e.Fps)) r.Add(new(true, "quadros por segundo: 10, 12, 15, 20 ou 30"));
        if (!AllowedRates.Contains(e.AudioRate)) r.Add(new(true, "som XA em 37800 ou 18900 Hz"));
        double spf = VideoSectorsPerFrame(e.Fps, e.AudioRate, e.Stereo), kb = spf * SectorBytes / 1024.0;
        r.Add(new(false, string.Create(ci, $"cada quadro tem ~{spf:0.00} setores ({kb:0.0} KB comprimidos): com {e.Width}x{e.Height}, {(kb * 1024 / (e.Width * e.Height)):0.00} bytes por pixel")));
        if (e.Fps == 30 && e.Width * e.Height > 320 * 240 / 2) r.Add(new(false, "30 quadros/s em tela cheia: cada quadro fica com só ~4,4 setores (imagem mais borrada); 15 é o comum"));
        double secs = e.Duration;
        long bytes = CdSize(secs);
        r.Add(new(false, string.Create(ci, $"{secs:0.0} s = {bytes / 1024.0 / 1024.0:0.0} MB no CD ({SectorsPerSecond} setores por segundo, 300 KB/s)")));
        if (bytes > CdBytes) r.Add(new(true, "não cabe num CD de 650 MB"));
        if (secs <= 0) r.Add(new(true, "a edição está vazia"));
        return r;
    }
}

/// <summary>
/// As regras da edição feita para o PS2 (o 🎞 Editor de vídeo da janela do PS2). O resultado é um .mp4 em
/// assets/videos/, que o build passa pela mesma conversão da intro (Ps2Projeto.ConverterVideo): ela leva o quadro a no
/// máximo 640x448 em múltiplos de 16 (o IPU monta macroblocos de 16x16), a 30 quadros por segundo, e o som a Vorbis de
/// 24000 Hz. Por isso a edição já nasce nesses limites: o que passa deles seria jogado fora na conversão.
/// </summary>
public static class Ps2VideoRules
{
    public const string Console = "ps2";
    public const int MaxWidth = 640, MaxHeight = 448, Block = 16, MaxFps = 30;

    /// <summary>24000 Hz é a taxa do som no jogo; 44100 e 48000 são as taxas comuns das origens (a conversão reamostra).</summary>
    public static readonly int[] AllowedRates = [24000, 44100, 48000];

    public static bool ForPs2(VideoEdit e) => string.Equals(e.Console, Console, StringComparison.OrdinalIgnoreCase);

    /// <summary>Uma edição nova para o PS2: as faixas de sempre, 640x448, 30 quadros por segundo e som de 48000 Hz.</summary>
    public static VideoEdit New(string id, string name)
    {
        VideoEdit e = VideoEdit.New(id, name);
        (e.Console, e.Width, e.Height, e.Fps, e.AudioRate, e.Stereo) = (Console, MaxWidth, MaxHeight, MaxFps, 48000, true);
        return e;
    }

    /// <summary>O que impede a edição de ir para o PS2 (vazio = pode gerar).</summary>
    public static List<string> Check(VideoEdit e)
    {
        var p = new List<string>();
        if (e.Width is < Block or > MaxWidth || e.Width % Block != 0) p.Add($"largura em múltiplos de {Block}, até {MaxWidth} (o IPU monta blocos de 16x16)");
        if (e.Height is < Block or > MaxHeight || e.Height % Block != 0) p.Add($"altura em múltiplos de {Block}, até {MaxHeight}");
        if (e.Fps is < 1 or > MaxFps) p.Add($"de 1 a {MaxFps} quadros por segundo (o jogo toca a {MaxFps})");
        if (!AllowedRates.Contains(e.AudioRate)) p.Add("som a 24000, 44100 ou 48000 Hz");
        else if (e.Fps > 0 && e.AudioRate % e.Fps != 0) p.Add($"a taxa do som ({e.AudioRate} Hz) tem de dividir certinho pelos quadros por segundo ({e.Fps})");
        return p;
    }
}
