using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Core.Audio;

/// <summary>Onde uma música toca fora das salas.</summary>
public enum MusicUse
{
    Inicio = 0,
    Menu = 1,
    Final = 2,
    Creditos = 3,
    FimDeJogo = 4,
    Abertura = 5,
    Perseguicao = 6,
}

/// <summary>Quando um susto toca.</summary>
public enum ScareKind
{
    /// <summary>Em tempos aleatórios enquanto o jogador está na sala.</summary>
    Aleatorio = 0,

    /// <summary>Quando o jogador entra na área (caixa).</summary>
    Area = 1,

    /// <summary>Um tempo depois de entrar na sala.</summary>
    AoEntrar = 2,

    /// <summary>Quando o jogador aperta Interagir dentro da área (examinar um quadro, uma porta, um objeto).</summary>
    AoExaminar = 3,
}

/// <summary>Uma música do jogo (vira faixa do CD, CD-DA).</summary>
public sealed class MusicTrackDef
{
    /// <summary>Nome curto (A-Z, 0-9, _; até 8).</summary>
    public string Id { get; set; } = "MUSICA1";

    public string Title { get; set; } = "Nova música";

    /// <summary>Arquivo no projeto (audio/musicas/...), copiado da biblioteca.</summary>
    public string Source { get; set; } = string.Empty;

    public int Order { get; set; }

    public string Genre { get; set; } = string.Empty;

    public string Style { get; set; } = string.Empty;

    public MusicMode Mode { get; set; }

    /// <summary>Repete ao acabar.</summary>
    public bool Loop { get; set; } = true;

    /// <summary>Volume (0 a 200%), depois de igualar a altura de todas as músicas.</summary>
    public int Volume { get; set; } = 100;

    /// <summary>Começo e duração dentro do arquivo (s; duração 0 = até o fim).</summary>
    public double Start { get; set; }

    public double Length { get; set; }

    public double FadeIn { get; set; }

    public double FadeOut { get; set; } = 2;

    /// <summary>Aparece na sala de som do jogo (e por isso vai para o CD mesmo sem uso).</summary>
    public bool SoundTest { get; set; } = true;

    /// <summary>Capa na sala de som: imagem do projeto (audio/capas/...); vazio = capa gerada (cor do modo, número e título).</summary>
    public string Cover { get; set; } = string.Empty;

    public MusicTrackDef Clone() => (MusicTrackDef)MemberwiseClone();
}

/// <summary>O som de uma sala: música (faixa) e ambiente em loop misturado nela.</summary>
public sealed class RoomMusicDef
{
    /// <summary>Id da música, ou vazio (só o ambiente, ou silêncio).</summary>
    public string Music { get; set; } = string.Empty;

    /// <summary>Ambiente em loop (arquivo no projeto), misturado na faixa da sala; vazio = nenhum.</summary>
    public string Ambience { get; set; } = string.Empty;

    /// <summary>Volume do ambiente (0 a 200%).</summary>
    public int AmbienceVolume { get; set; } = 60;

    /// <summary>Volume da faixa nesta sala (0 a 200%): mais baixo em salas pequenas, mais alto em salas grandes. O
    /// jogo muda o volume do CD na hora (a mesma faixa serve salas com volumes diferentes).</summary>
    public int Volume { get; set; } = 100;

    /// <summary>G1 (27/10): a variante tensa (id de outra música, vazio = nenhuma): com o inimigo perto (a tensão em 60 de
    /// 100) o jogo troca para ela e, calmo de novo (25), volta. No formato XA as duas ficam no mesmo arquivo e a troca é só
    /// o canal: na hora, no mesmo ponto do tempo (componha as duas com o mesmo tamanho e andamento). Leva o mesmo ambiente.</summary>
    public string TenseMusic { get; set; } = string.Empty;

    public RoomMusicDef Clone() => (RoomMusicDef)MemberwiseClone();
}

/// <summary>
/// Um susto: um som curto (memória de som, SPU) que toca numa sala sem precisar de inimigo — em tempos aleatórios,
/// ao pisar numa área ou um tempo depois de entrar. Pode acender um relâmpago (a tela pisca de branco).
/// </summary>
public sealed class ScareDef
{
    /// <summary>Nome curto (A-Z, 0-9; até 6): vira o som \ASSETS\AUDIO\S_&lt;ID&gt;.VAG.</summary>
    public string Id { get; set; } = "SUSTO1";

    public string Name { get; set; } = "Novo susto";

    /// <summary>Arquivo no projeto (audio/sustos/...).</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Sala (id do rooms.json); 0 = todas.</summary>
    public int Room { get; set; }

    public ScareKind Kind { get; set; }

    /// <summary>Área (metros, como no Viewport), para <see cref="ScareKind.Area"/>.</summary>
    public float[] Min { get; set; } = [-1, -3, -1];

    public float[] Max { get; set; } = [1, 0, 1];

    /// <summary>Intervalo (s): aleatório = entre um susto e outro; ao entrar = espera antes de tocar.</summary>
    public double MinSeconds { get; set; } = 20;

    public double MaxSeconds { get; set; } = 60;

    /// <summary>Chance (%) de tocar quando a hora chega. 0: nunca sozinho, só pelo roteiro (<c>som ID</c> no .ps1s).</summary>
    public int Chance { get; set; } = 100;

    /// <summary>Só uma vez por jogo (até desligar o console).</summary>
    public bool Once { get; set; }

    public int Volume { get; set; } = 90;

    /// <summary>Corte do som (s) e a taxa na SPU: 11025 Hz cabe 4 vezes mais que 44100.</summary>
    public double Clip { get; set; } = 4;

    public int Rate { get; set; } = 11025;

    /// <summary>Relâmpago: a tela pisca de branco quando toca.</summary>
    public bool Flash { get; set; }

    /// <summary>
    /// Vibrato (modulação de tom da SPU, PMON): o tom do susto treme pelo som de "inimigo ferido", tocado mudo na voz
    /// de antes. Dá voz de monstro / sirene sem gastar outro som na Sound RAM.
    /// </summary>
    public bool Vibrato { get; set; }

    /// <summary>Abafado atrás da parede (DT-181): uma cópia com o passa-baixa vai junto para a Sound RAM (ver <see cref="GameSounds.Abafar"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Abafar { get; set; }

    public ScareDef Clone() => (ScareDef)MemberwiseClone();
}

/// <summary>
/// As músicas, ambientes e sustos do projeto (<c>music.json</c>). Os arquivos escolhidos são copiados para
/// <c>audio/</c> do projeto (versionados: o usuário tem licença). O build converte com o FFmpeg as faixas usadas
/// para o formato do CD (WAV 44,1 kHz 16 bits estéreo, volume igualado) em <c>music/NN_&lt;id&gt;.wav</c> e gera o
/// <c>music_data.c</c>; os sustos vão para o banco de sons (GameSounds).
/// </summary>
public sealed class MusicFile
{
    public const string FileName = "music.json";
    public const int MaxTracks = 60, MaxScares = 32;

    public static readonly string[] UseNames = ["Tela de início", "Menu", "Tela do final", "Créditos", "Fim de jogo (morte)", "Abertura do estúdio", "Perseguição (inimigo viu)"];

    public int Version { get; set; } = 1;

    public List<MusicTrackDef> Tracks { get; set; } = [];

    public Dictionary<MusicUse, string> Uses { get; set; } = [];

    /// <summary>Som de cada sala (chave = id da sala).</summary>
    public Dictionary<int, RoomMusicDef> Rooms { get; set; } = [];

    public List<ScareDef> Scares { get; set; } = [];

    /// <summary>Música dinâmica: segundos sem inimigo perseguindo até voltar à música da sala.</summary>
    public double ChaseCalmSeconds { get; set; } = 5;

    /// <summary>Faixas de áudio do CD (CD-DA) ou XA intercalado (menor, troca instantânea; ver XaMusic).</summary>
    public MusicFormat Format { get; set; } = MusicFormat.CdDa;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() },
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static MusicFile Load(string projectDir)
    {
        string p = PathIn(projectDir);
        return File.Exists(p) ? JsonSerializer.Deserialize<MusicFile>(File.ReadAllText(p), Options) ?? new MusicFile() : new MusicFile();
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }

    public MusicFile Clone() => new()
    {
        Version = Version, Tracks = [.. Tracks.Select(t => t.Clone())], Uses = new(Uses), Rooms = Rooms.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
        Scares = [.. Scares.Select(s => s.Clone())], ChaseCalmSeconds = ChaseCalmSeconds, Format = Format,
    };

    private static bool ValidId(string id, int max) => !string.IsNullOrEmpty(id) && id.Length <= max && id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Tracks.Count > MaxTracks) p.Add($"no máximo {MaxTracks} músicas (o CD tem até 99 faixas)");
        if (Scares.Count > MaxScares) p.Add($"no máximo {MaxScares} sustos");
        foreach (var g in Tracks.GroupBy(t => t.Id).Where(g => g.Count() > 1)) p.Add($"duas músicas com o nome '{g.Key}'");
        foreach (var g in Scares.GroupBy(t => t.Id).Where(g => g.Count() > 1)) p.Add($"dois sustos com o nome '{g.Key}'");
        foreach (MusicTrackDef t in Tracks)
        {
            string who = $"música '{t.Id}'";
            if (!ValidId(t.Id, 8)) p.Add($"{who}: nome curto com A-Z, 0-9 e _, até 8");
            if (string.IsNullOrWhiteSpace(t.Source)) p.Add($"{who}: sem arquivo");
            if (t.Volume is < 0 or > 200) p.Add($"{who}: volume de 0 a 200%");
            if (t.Start < 0 || t.Length < 0 || t.FadeIn < 0 || t.FadeOut < 0) p.Add($"{who}: tempos não podem ser negativos");
        }
        foreach (var (use, id) in Uses)
        {
            if (Tracks.All(t => t.Id != id)) p.Add($"'{UseNames[(int)use]}' usa a música '{id}', que não existe");
        }
        foreach (var (room, r) in Rooms)
        {
            if (r.Music.Length > 0 && Tracks.All(t => t.Id != r.Music)) p.Add($"sala {room}: a música '{r.Music}' não existe");
            if (r.AmbienceVolume is < 0 or > 200) p.Add($"sala {room}: volume do ambiente de 0 a 200%");
            if (r.Volume is < 0 or > 200) p.Add($"sala {room}: volume da música de 0 a 200%");
        }
        foreach (ScareDef s in Scares)
        {
            string who = $"susto '{s.Id}'";
            if (!ValidId(s.Id, 6)) p.Add($"{who}: nome curto com A-Z, 0-9 e _, até 6");
            if (string.IsNullOrWhiteSpace(s.Source)) p.Add($"{who}: sem arquivo");
            if (s.MinSeconds < 0 || s.MaxSeconds < s.MinSeconds) p.Add($"{who}: intervalo de tempo inválido (mínimo ≤ máximo)");
            if (s.Chance is < 0 or > 100) p.Add($"{who}: chance de 0 (só pelo roteiro) a 100%");
            if (s.Volume is < 0 or > 100) p.Add($"{who}: volume de 0 a 100");
            if (s.Clip is <= 0 or > 8) p.Add($"{who}: corte de até 8 s");
            else if (s.Clip * s.Rate * 16 / 28 > 64000) p.Add(string.Create(CultureInfo.InvariantCulture, $"{who}: {s.Clip:0.#} s a {s.Rate} Hz passa dos 64 KB que o jogo lê de uma vez (diminua o corte ou a taxa)"));
            if (!GameSounds.Rates.Contains(s.Rate)) p.Add($"{who}: taxa de 11025, 22050 ou 44100 Hz");
            if (s.Kind is ScareKind.Area or ScareKind.AoExaminar && s.Room == 0) p.Add($"{who}: susto por área ou ao examinar precisa de uma sala");
            if (s.Min is not { Length: 3 } || s.Max is not { Length: 3 }) p.Add($"{who}: área com 3 números");
        }
        return p;
    }
}

/// <summary>Uma faixa do CD montada pelo build: uma música, um ambiente, ou os dois misturados (sala).</summary>
public sealed record CdMusicItem(string Key, string? TrackId, string? Ambience, int AmbienceVolume)
{
    public string FileName(int index) => $"{index + 1:00}_{Key}.wav";
}

public sealed record MusicBuildResult(List<string> Problems, List<string> Log, List<(CdMusicItem Item, int CdTrack, int Sectors, double Seconds)> Tracks)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>Converte as músicas usadas para faixas do CD e gera o music_data.c.</summary>
public static class MusicBuilder
{
    /// <summary>Faixas de áudio do CD têm pelo menos 4 s (300 setores de 2352 bytes), como o cdrom_master.py.</summary>
    public const int MinSectors = 300, SectorBytes = 2352;

    /// <summary>A lista das faixas do CD, na ordem: usos, salas (por id), e as músicas da sala de som que ainda não estão no CD.</summary>
    public static List<CdMusicItem> Plan(MusicFile f)
    {
        var items = new List<CdMusicItem>();
        void Add(CdMusicItem it)
        {
            if (!items.Any(x => x.TrackId == it.TrackId && x.Ambience == it.Ambience && x.AmbienceVolume == it.AmbienceVolume)) items.Add(it);
        }
        foreach (MusicUse u in Enum.GetValues<MusicUse>())
        {
            if (f.Uses.TryGetValue(u, out string? id) && f.Tracks.Any(t => t.Id == id)) Add(new CdMusicItem(id, id, null, 0));
        }
        foreach (var (room, r) in f.Rooms.OrderBy(kv => kv.Key))
        {
            bool music = r.Music.Length > 0 && f.Tracks.Any(t => t.Id == r.Music);
            bool amb = r.Ambience.Length > 0;
            if (music && !amb) Add(new CdMusicItem(r.Music, r.Music, null, 0));
            else if (amb) Add(new CdMusicItem((music ? r.Music[..Math.Min(r.Music.Length, 5)] : "AMB") + "_S" + room.ToString(CultureInfo.InvariantCulture), music ? r.Music : null, r.Ambience, r.AmbienceVolume));
            // G1: a variante tensa logo depois (no XA, no mesmo grupo de 8 canais da música da sala)
            if (r.TenseMusic.Length > 0 && f.Tracks.Any(t => t.Id == r.TenseMusic))
            {
                if (!amb) Add(new CdMusicItem(r.TenseMusic, r.TenseMusic, null, 0));
                else Add(new CdMusicItem(r.TenseMusic[..Math.Min(r.TenseMusic.Length, 5)] + "_T" + room.ToString(CultureInfo.InvariantCulture), r.TenseMusic, r.Ambience, r.AmbienceVolume));
            }
        }
        // sala de som: só as músicas que ainda não estão no CD (as de sala já entram misturadas com o ambiente)
        foreach (MusicTrackDef t in f.Tracks.Where(t => t.SoundTest).OrderBy(t => t.Order))
        {
            if (items.All(x => x.TrackId != t.Id)) Add(new CdMusicItem(t.Id, t.Id, null, 0));
        }
        return items;
    }

    /// <summary>
    /// 12/11/2026 (o Hollow Creek: o disco de 135 MB tinha a música da casa e a do porão em duas faixas cada, que só
    /// diferiam em 5% no volume do ambiente): as faixas com a mesma música e o mesmo ambiente e o volume do ambiente até
    /// 10 pontos de diferença, que ocupam o disco duas vezes (cada minuto de CD-DA são ~10 MB). Devolve os avisos.
    /// </summary>
    public static List<string> Repetidas(List<CdMusicItem> plan)
    {
        var avisos = new List<string>();
        for (int i = 0; i < plan.Count; i++)
            for (int k = i + 1; k < plan.Count; k++)
            {
                CdMusicItem a = plan[i], b = plan[k];
                if (a.Ambience == null || a.TrackId != b.TrackId || a.Ambience != b.Ambience || a.AmbienceVolume == b.AmbienceVolume) continue;
                if (Math.Abs(a.AmbienceVolume - b.AmbienceVolume) <= 10)
                    avisos.Add($"as faixas {a.Key} e {b.Key} são a mesma música com o mesmo ambiente ({a.AmbienceVolume}% e {b.AmbienceVolume}%): " +
                               "com o mesmo volume do ambiente nas salas, viram uma faixa só e o disco fica menor");
            }
        return avisos;
    }

    /// <summary>A faixa do CD (2 = a 1ª de áudio) da música ou da combinação; 0 = nenhuma.</summary>
    public static int CdTrackOf(List<CdMusicItem> plan, string? trackId, string? ambience = null, int ambienceVolume = 0)
    {
        int i = plan.FindIndex(x => x.TrackId == trackId && x.Ambience == ambience && (ambience == null || x.AmbienceVolume == ambienceVolume));
        return i < 0 ? 0 : i + 2;
    }

    public static int CdTrackOfRoom(MusicFile f, List<CdMusicItem> plan, RoomMusicDef r)
    {
        bool music = r.Music.Length > 0 && f.Tracks.Any(t => t.Id == r.Music);
        if (r.Ambience.Length > 0) return CdTrackOf(plan, music ? r.Music : null, r.Ambience, r.AmbienceVolume);
        return music ? CdTrackOf(plan, r.Music) : 0;
    }

    /// <summary>G1: a faixa da variante tensa da sala (0 = nenhuma).</summary>
    public static int CdTrackOfRoomTense(MusicFile f, List<CdMusicItem> plan, RoomMusicDef r)
    {
        if (r.TenseMusic.Length == 0 || !f.Tracks.Any(t => t.Id == r.TenseMusic)) return 0;
        return r.Ambience.Length > 0 ? CdTrackOf(plan, r.TenseMusic, r.Ambience, r.AmbienceVolume) : CdTrackOf(plan, r.TenseMusic);
    }

    /// <summary>Os argumentos do FFmpeg para a faixa (volume igualado, fades, ambiente em loop misturado).</summary>
    public static List<string> Arguments(MusicFile f, CdMusicItem it, string projectDir, string outFile, Func<string, double?> duration)
    {
        var ci = CultureInfo.InvariantCulture;
        var a = new List<string> { "-v", "error", "-y" };
        MusicTrackDef? t = it.TrackId == null ? null : f.Tracks.Find(x => x.Id == it.TrackId);
        string? amb = it.Ambience == null ? null : Path.Combine(projectDir, it.Ambience);
        double total;
        var filters = new List<string>();
        if (t != null)
        {
            string src = Path.Combine(projectDir, t.Source);
            double full = (duration(src) ?? 0) - t.Start;
            total = t.Length > 0 ? Math.Min(t.Length, Math.Max(0.1, full)) : Math.Max(0.1, full);
            a.AddRange(["-ss", t.Start.ToString("0.###", ci), "-t", total.ToString("0.###", ci), "-i", src]);
            string chain = string.Create(ci, $"[0:a]aformat=sample_rates=44100:channel_layouts=stereo,loudnorm=I=-16:TP=-1.5:LRA=11,volume={t.Volume / 100.0:0.###}");
            if (t.FadeIn > 0) chain += string.Create(ci, $",afade=t=in:d={t.FadeIn:0.###}");
            if (t.FadeOut > 0 && !t.Loop) chain += string.Create(ci, $",afade=t=out:st={Math.Max(0, total - t.FadeOut):0.###}:d={t.FadeOut:0.###}");
            filters.Add(chain + "[m]");
        }
        else
        {
            // só o ambiente: a faixa dura o ambiente (no mínimo 30 s; o jogo repete a faixa)
            total = Math.Max(30, duration(amb!) ?? 30);
        }
        if (amb != null)
        {
            a.AddRange(["-stream_loop", "-1", "-t", total.ToString("0.###", ci), "-i", amb]);
            int idx = t != null ? 1 : 0;
            filters.Add(string.Create(ci, $"[{idx}:a]aformat=sample_rates=44100:channel_layouts=stereo,loudnorm=I=-20:TP=-3:LRA=11,volume={it.AmbienceVolume / 100.0:0.###}[b]"));
            filters.Add(t != null ? "[m][b]amix=inputs=2:duration=first:normalize=0,alimiter=limit=0.95[o]" : "[b]anull[o]");
        }
        else
        {
            filters.Add("[m]anull[o]");
        }
        a.AddRange(["-filter_complex", string.Join(';', filters), "-map", "[o]", "-ar", "44100", "-ac", "2", "-c:a", "pcm_s16le", outFile]);
        return a;
    }

    private static string Fingerprint(MusicFile f, CdMusicItem it, string projectDir, Func<string, double?> duration)
    {
        var sb = new StringBuilder("musica v1|").Append(string.Join(' ', Arguments(f, it, projectDir, "x", duration)));
        foreach (string? src in new[] { it.TrackId == null ? null : f.Tracks.Find(x => x.Id == it.TrackId)?.Source, it.Ambience })
        {
            if (src == null) continue;
            string p = Path.Combine(projectDir, src);
            sb.Append('|').Append(File.Exists(p) ? $"{new FileInfo(p).Length}:{File.GetLastWriteTimeUtc(p).Ticks}" : "falta");
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>Apaga o que o build fez no outro formato (CD-DA: music/*.wav com .fonte; XA: music_xa/ e assets/xa/).</summary>
    private static void CleanOther(string projectDir, bool xa)
    {
        string other = Path.Combine(projectDir, xa ? "music" : "music_xa");
        if (Directory.Exists(other))
        {
            foreach (string w in Directory.GetFiles(other, "*.wav").Where(w => File.Exists(w + ".fonte")))
            {
                File.Delete(w);
                File.Delete(w + ".fonte");
            }
        }
        string xaDir = Path.Combine(projectDir, "assets", "xa");
        if (!xa && Directory.Exists(xaDir))
        {
            foreach (string x in Directory.GetFiles(xaDir, "mus*.xa"))
            {
                File.Delete(x);
                if (File.Exists(x + ".fonte")) File.Delete(x + ".fonte");
            }
        }
    }

    /// <summary>Converte o que mudou, apaga as faixas que sobraram e gera o C. Sem músicas, gera o C vazio.</summary>
    public static MusicBuildResult Build(string projectDir, Action<string>? log = null)
    {
        var problems = new List<string>();
        var lines = new List<string>();
        var done = new List<(CdMusicItem, int, int, double)>();
        MusicFile f;
        try
        {
            f = MusicFile.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new MusicBuildResult([$"music.json inválido: {ex.Message}"], lines, done);
        }
        problems.AddRange(f.Validate().Select(p => "Músicas: " + p + "."));
        if (problems.Count > 0) return new MusicBuildResult(problems, lines, done);
        List<CdMusicItem> plan = Plan(f);
        foreach (string a in Repetidas(plan)) { lines.Add("Aviso: " + a); log?.Invoke("Aviso: " + a); }
        bool xa = f.Format == MusicFormat.Xa;
        // CD-DA: os WAV vão para music/ (o Makefile põe como faixas); XA: ficam em music_xa/ (só o caminho até o XA)
        string dir = Path.Combine(projectDir, xa ? "music_xa" : "music");
        string? ffmpeg = Ffmpeg.Find(projectDir);
        Func<string, double?> dur = p => ffmpeg != null ? Ffmpeg.Duration(ffmpeg, p) : MusicLibrary.WavSeconds(p);
        if (plan.Count > 0) Directory.CreateDirectory(dir);
        for (int i = 0; i < plan.Count; i++)
        {
            CdMusicItem it = plan[i];
            string wav = Path.Combine(dir, it.FileName(i));
            string stamp = wav + ".fonte";
            foreach (string? src in new[] { it.TrackId == null ? null : f.Tracks.Find(x => x.Id == it.TrackId)!.Source, it.Ambience })
            {
                if (src != null && !File.Exists(Path.Combine(projectDir, src))) problems.Add($"Músicas: '{src}' não existe no projeto.");
            }
            if (problems.Count > 0) continue;
            string want = Fingerprint(f, it, projectDir, dur);
            bool fresh = File.Exists(wav) && File.Exists(stamp) && File.ReadAllText(stamp) == want;
            if (!fresh)
            {
                if (ffmpeg == null)
                {
                    // sem o FFmpeg: o jogo sai sem esta faixa (as telas e salas dela ficam em silêncio), mas compila
                    if (!File.Exists(wav)) lines.Add($"Músicas: AVISO: '{it.Key}' fica de fora: falta converter e o FFmpeg não está neste computador (tools/ffmpeg).");
                    else lines.Add($"Músicas: sem o FFmpeg, uso '{Path.GetFileName(wav)}' como está (pode estar desatualizada).");
                }
                else
                {
                    log?.Invoke($"Músicas: convertendo {it.Key} para o CD...");
                    string tmp = wav + ".tmp.wav";
                    string? why = Ffmpeg.Run(ffmpeg, Arguments(f, it, projectDir, tmp, dur));
                    if (why != null || !File.Exists(tmp))
                    {
                        problems.Add($"Músicas: '{it.Key}': {why ?? "o FFmpeg não gravou a faixa"}.");
                        if (File.Exists(tmp)) File.Delete(tmp);
                        continue;
                    }
                    File.Move(tmp, wav, overwrite: true);
                    File.WriteAllText(stamp, want);
                }
            }
            if (!File.Exists(wav)) continue;
            double secs = MusicLibrary.WavSeconds(wav) ?? 0;
            long bytes = (long)Math.Round(secs * 44100) * 4;
            int sectors = (int)Math.Max(MinSectors, (bytes + SectorBytes - 1) / SectorBytes);
            done.Add((it, i + 2, sectors, secs));
            if (!xa) lines.Add(string.Create(CultureInfo.InvariantCulture, $"Música: faixa {i + 2} = {it.Key} ({secs:0.0} s, {sectors * (long)SectorBytes / 1024.0 / 1024.0:0.0} MB no CD)"));
        }
        // XA: as músicas intercaladas de 8 em 8; a outra forma sai (não vai para o CD em dobro)
        var xaInfo = new List<(int Group, int Channel, int FileSectors)>();
        if (xa && problems.Count == 0 && done.Count > 0)
        {
            var members = done.Select(d => (d.Item1, Path.Combine(dir, d.Item1.FileName(d.Item2 - 2)),
                d.Item1.TrackId == null || (f.Tracks.Find(t => t.Id == d.Item1.TrackId)?.Loop ?? true))).ToList();
            xaInfo = XaMusic.Build(projectDir, members, problems, lines);
            foreach (var (room, rm) in f.Rooms)
            {
                int ta = CdTrackOfRoom(f, plan, rm), tt = CdTrackOfRoomTense(f, plan, rm);
                int a = done.FindIndex(d => d.Item2 == ta), t = done.FindIndex(d => d.Item2 == tt);
                if (a >= 0 && t >= 0 && a < xaInfo.Count && t < xaInfo.Count && xaInfo[a].Group != xaInfo[t].Group)
                    lines.Add($"Aviso: a variante tensa da sala {room} ficou em outro arquivo XA (mais de 8 músicas): a troca recomeça a música.");
            }
            for (int k = 0; k < done.Count && k < xaInfo.Count; k++) done[k] = (done[k].Item1, done[k].Item2, xaInfo[k].FileSectors, done[k].Item4);
        }
        CleanOther(projectDir, xa);
        // faixas que sobraram (de músicas tiradas) saem: senão iriam para o CD com outro número
        if (Directory.Exists(dir))
        {
            var keep = plan.Select((it, i) => it.FileName(i)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string w in Directory.GetFiles(dir, "*.wav"))
            {
                string n = Path.GetFileName(w);
                // só as que o build fez (têm o .fonte ao lado): um WAV posto à mão em music/ nunca é apagado
                if (keep.Contains(n) || !File.Exists(w + ".fonte")) continue;
                File.Delete(w);
                File.Delete(w + ".fonte");
            }
        }
        List<(int CdTrack, byte[] Tim)> covers = problems.Count == 0 ? MusicCovers.Build(projectDir, f, done.Select(d => (d.Item1, d.Item2)), problems) : [];
        if (problems.Count == 0)
        {
            MusicCodegen.Write(projectDir, f, plan, done, covers, xa ? xaInfo : null);
            if (done.Count > 0)
            {
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Músicas: {done.Count} música(s) em {(xa ? "XA" : "CD-DA")}, {(xa ? xaInfo.GroupBy(x => x.Group).Sum(g => (long)g.First().FileSectors * XaMusic.Sector) : done.Sum(d => (long)d.Item3 * SectorBytes)) / 1024.0 / 1024.0:0.0} MB no CD, {f.Scares.Count} susto(s)."));
            }
        }
        return new MusicBuildResult(problems, lines, done);
    }
}

/// <summary>Gera o include/music_data.h e o src/music_data.c.</summary>
public static class MusicCodegen
{
    public const string Header = """
/* Gerado pelo PS1 Engine Studio (MusicCodegen) a partir do music.json. Não edite à mão. */
#ifndef MUSIC_DATA_H
#define MUSIC_DATA_H

#include <stdint.h>

/* Faixas de música do CD (a 1ª de áudio é a 2): título, capa da sala de som (TIM 96x96 de 16 bits no CD), loop e o
 * tamanho em setores (autoteste MUSICTEST). */
typedef struct {
    const char *id;
    const char *title;
    const char *cover;
    const char *xa_file;        /* formato XA: o arquivo intercalado (\ASSETS\XA\MUSn.XA); CD-DA: 0 */
    uint8_t cd_track, loop;     /* cd_track: faixa do CD (CD-DA) ou o número da música (XA; usos e salas usam ele) */
    uint8_t xa_channel, pad;    /* XA: o canal (0..7) dentro do arquivo */
    uint16_t seconds;
    uint32_t sectors;           /* CD-DA: setores da faixa; XA: setores do arquivo inteiro (2336 bytes) */
} MusicTrack;
#define MUSIC_COVER_SIZE 96
/* 1 = as músicas são XA (CdlSetfilter troca o canal na hora); 0 = faixas de áudio do CD */
extern const uint8_t g_MusicXa;

#define MUSIC_USE_TITLE    0
#define MUSIC_USE_MENU     1
#define MUSIC_USE_ENDING   2
#define MUSIC_USE_CREDITS  3
#define MUSIC_USE_GAMEOVER 4
#define MUSIC_USE_SPLASH   5
#define MUSIC_USE_CHASE    6
#define MUSIC_USE_COUNT    7

/* volume: % (0..200) da música nesta sala; o jogo aplica no volume do CD */
/* tense_track (G1): a variante tensa (0 = nenhuma), a mesma numeração de cd_track */
typedef struct { uint16_t room; uint8_t cd_track, volume, tense_track, pad; } RoomMusic;

#define SCARE_RANDOM 0
#define SCARE_AREA   1
#define SCARE_ENTER  2
#define SCARE_EXAMINE 3  /* Interagir apertado dentro da área */

/* Susto: o som (id do banco de sons), a sala (0 = todas), o tipo, a área (unidades), o intervalo (ms), a chance (%). */
typedef struct {
    const char *sound;
    uint16_t room;
    uint8_t kind, chance, once, flash, volume, vibrato; /* vibrato: tom modulado (PMON) pelo som IDANO */
    int16_t min[3], max[3];
    uint32_t min_ms, max_ms;
} MusicScare;

extern const MusicTrack g_MusicTracks[];
extern const uint32_t g_MusicTrackCount;
extern const uint8_t g_MusicUse[MUSIC_USE_COUNT];   /* faixa do CD de cada uso, 0 = nenhuma */
extern const RoomMusic g_RoomMusic[];
extern const uint32_t g_RoomMusicCount;
extern const MusicScare g_Scares[];
extern const uint32_t g_ScareCount;
extern const uint32_t g_ChaseCalmMs;
/* Autoteste SCARETEST: quantas vezes cada susto toca no roteiro de teste (semente 777, 120 s por sala em passos de
 * 100 ms, o jogador entrando e saindo da 1ª área da sala a cada 10 s e apertando Interagir a cada 2 s lá dentro),
 * calculado pelo Studio (ScareSim). */
extern const uint16_t g_ScareCheck[];
/* Autoteste COVERTEST: a cor média 8x8 do centro da capa da faixa track_index (0..255), calculada pelo Studio. */
typedef struct { int32_t track_index; uint8_t rgb[3]; uint8_t pad; } CoverCheck;
extern const CoverCheck g_CoverCheck;

#endif

""";

    private static (int, int, int) SplashImage_Center(byte[] tim) =>
        World.SplashImage.CenterColor(tim) is var (r, g, b) ? (r, g, b) : (0, 0, 0);

    public static void Write(string projectDir, MusicFile f, List<CdMusicItem> plan, List<(CdMusicItem Item, int CdTrack, int Sectors, double Seconds)> done,
        List<(int CdTrack, byte[] Tim)>? covers = null, List<(int Group, int Channel, int FileSectors)>? xa = null)
    {
        covers ??= [];
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("/* Gerado pelo PS1 Engine Studio (MusicCodegen) a partir do music.json. Não edite à mão. */\n#include \"music_data.h\"\n\n");
        sb.Append(ci, $"const MusicTrack g_MusicTracks[{Math.Max(1, done.Count)}] = {{\n");
        int row = 0;
        foreach (var (it, track, sectors, secs) in done)
        {
            string xaFile = xa != null && row < xa.Count ? $"\"{XaMusic.CdPath(xa[row].Group).Replace("\\", "\\\\", StringComparison.Ordinal)}\"" : "0";
            int xaChannel = xa != null && row < xa.Count ? xa[row].Channel : 0;
            row++;
            MusicTrackDef? t = it.TrackId == null ? null : f.Tracks.Find(x => x.Id == it.TrackId);
            string title = t?.Title ?? "Ambiente";
            if (it.Ambience != null) title += " + " + Path.GetFileNameWithoutExtension(it.Ambience);
            bool loop = t?.Loop ?? true;
            string cover = covers.Any(c => c.CdTrack == track) ? $"\"{MusicCovers.CdPath(track).Replace("\\", "\\\\", StringComparison.Ordinal)}\"" : "0";
            sb.Append(ci, $"    {{ \"{World.CText.Literal(it.Key)}\", \"{World.CText.Literal(title)}\", {cover}, {xaFile}, {track}, {(loop ? 1 : 0)}, {xaChannel}, 0, {(int)Math.Round(secs)}, {sectors} }},\n");
        }
        if (done.Count == 0) sb.Append("    { \"\", \"\", 0, 0, 0, 0, 0, 0, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_MusicTrackCount = {done.Count};\n");
        sb.Append(ci, $"const uint8_t g_MusicXa = {(xa != null ? 1 : 0)};\n");
        int Present(int track) => done.Any(d => d.CdTrack == track) ? track : 0;
        var uses = Enum.GetValues<MusicUse>().Select(u => f.Uses.TryGetValue(u, out string? id) ? Present(MusicBuilder.CdTrackOf(plan, id)) : 0);
        sb.Append(ci, $"const uint8_t g_MusicUse[MUSIC_USE_COUNT] = {{ {string.Join(", ", uses)} }};\n\n");
        var rooms = f.Rooms.OrderBy(kv => kv.Key).Select(kv => (kv.Key, Track: Present(MusicBuilder.CdTrackOfRoom(f, plan, kv.Value)))).ToList();
        sb.Append(ci, $"const RoomMusic g_RoomMusic[{Math.Max(1, rooms.Count)}] = {{\n");
        foreach (var (room, track) in rooms)
        {
            int tense = Present(MusicBuilder.CdTrackOfRoomTense(f, plan, f.Rooms[room]));
            sb.Append(ci, $"    {{ {room}, {track}, {Math.Clamp(f.Rooms[room].Volume, 0, 200)}, {tense}, 0 }},\n");
        }
        if (rooms.Count == 0) sb.Append("    { 0, 0, 100, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_RoomMusicCount = {rooms.Count};\n\n");
        sb.Append(ci, $"const MusicScare g_Scares[{Math.Max(1, f.Scares.Count)}] = {{\n");
        foreach (ScareDef s in f.Scares)
        {
            int U(float m) => (int)Math.Clamp(Math.Round(m * 1024), short.MinValue, short.MaxValue);
            sb.Append(ci, $"    {{ \"{s.Id}\", {s.Room}, {(int)s.Kind}, {s.Chance}, {(s.Once ? 1 : 0)}, {(s.Flash ? 1 : 0)}, {s.Volume}, {(s.Vibrato ? 1 : 0)}, ");
            sb.Append(ci, $"{{ {U(s.Min[0])}, {U(s.Min[1])}, {U(s.Min[2])} }}, {{ {U(s.Max[0])}, {U(s.Max[1])}, {U(s.Max[2])} }}, {(uint)Math.Round(s.MinSeconds * 1000)}, {(uint)Math.Round(s.MaxSeconds * 1000)} }}, /* {World.CText.Literal(s.Name).Replace("*/", "* /", StringComparison.Ordinal)} */\n");
        }
        if (f.Scares.Count == 0) sb.Append("    { \"\", 0, 0, 0, 0, 0, 0, 0, { 0, 0, 0 }, { 0, 0, 0 }, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_ScareCount = {f.Scares.Count};\n");
        sb.Append(ci, $"const uint32_t g_ChaseCalmMs = {(uint)Math.Round(f.ChaseCalmSeconds * 1000)};\n");
        // capa conferida: a 1ª faixa com capa
        int ci0 = done.FindIndex(d => covers.Any(c => c.CdTrack == d.CdTrack));
        var cc = ci0 >= 0 ? SplashImage_Center(covers.First(c => c.CdTrack == done[ci0].CdTrack).Tim) : (0, 0, 0);
        sb.Append(ci, $"const CoverCheck g_CoverCheck = {{ {ci0}, {{ {cc.Item1}, {cc.Item2}, {cc.Item3} }}, 0 }};\n");
        uint[] check = ScareSim.TestRun(f.Scares);
        sb.Append(ci, $"const uint16_t g_ScareCheck[{Math.Max(1, check.Length)}] = {{ {(check.Length == 0 ? "0" : string.Join(", ", check))} }};\n");
        void Write(string rel, string text)
        {
            string p = Path.Combine(projectDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            if (!File.Exists(p) || File.ReadAllText(p) != text) File.WriteAllText(p, text);
        }
        Write(Path.Combine("include", "music_data.h"), Header.Replace("\r\n", "\n", StringComparison.Ordinal));
        Write(Path.Combine("src", "music_data.c"), sb.ToString());
    }
}

/// <summary>
/// Os sustos como o jogo sorteia (music.c): LCG de 32 bits, intervalo com 30 bits (duas chamadas), chance por 100.
/// <see cref="TestRun"/> é o roteiro do autoteste SCARETEST, para o jogo conferir que dá o mesmo.
/// </summary>
public sealed class ScareSim(IReadOnlyList<ScareDef> scares, uint seed)
{
    private uint _seed = seed;
    private readonly int[] _timer = Enumerable.Repeat(-1, scares.Count).ToArray();
    private readonly bool[] _inside = new bool[scares.Count], _done = new bool[scares.Count];

    public uint[] Played { get; } = new uint[scares.Count];

    private static int U(float m) => (int)Math.Clamp(Math.Round(m * 1024), short.MinValue, short.MaxValue);

    private uint Rand()
    {
        _seed = unchecked(_seed * 1103515245u + 12345u);
        return (_seed >> 16) & 0x7FFFu;
    }

    private int Interval(ScareDef s)
    {
        uint min = (uint)Math.Round(s.MinSeconds * 1000), max = (uint)Math.Round(s.MaxSeconds * 1000);
        uint span = max > min ? max - min : 0;
        uint r = Rand();
        r = (r << 15) | Rand();
        return (int)(min + (span != 0 ? r % (span + 1) : 0));
    }

    private static bool Here(ScareDef s, int room) => s.Room == 0 || s.Room == room;

    private void Fire(int i)
    {
        if (Rand() % 100 >= (uint)scares[i].Chance) return;
        Played[i]++;
        if (scares[i].Once) _done[i] = true;
    }

    public void EnterRoom(int room)
    {
        for (int i = 0; i < scares.Count; i++)
        {
            _inside[i] = false;
            _timer[i] = -1;
            if (!Here(scares[i], room) || _done[i]) continue;
            if (scares[i].Kind is ScareKind.Aleatorio or ScareKind.AoEntrar) _timer[i] = Interval(scares[i]);
        }
    }

    public void Update(int room, int x, int y, int z, int ms, bool interact = false)
    {
        for (int i = 0; i < scares.Count; i++)
        {
            ScareDef s = scares[i];
            if (!Here(s, room) || _done[i]) continue;
            if (s.Kind is ScareKind.Area or ScareKind.AoExaminar)
            {
                bool inside = x >= U(s.Min[0]) && x <= U(s.Max[0]) && y >= U(s.Min[1]) && y <= U(s.Max[1]) && z >= U(s.Min[2]) && z <= U(s.Max[2]);
                if (s.Kind == ScareKind.Area ? inside && !_inside[i] : inside && interact) Fire(i);
                _inside[i] = inside;
            }
            else if (_timer[i] >= 0)
            {
                _timer[i] -= ms;
                if (_timer[i] < 0)
                {
                    Fire(i);
                    _timer[i] = s.Kind == ScareKind.Aleatorio && !_done[i] ? Interval(s) : -1;
                }
            }
        }
    }

    /// <summary>As salas do roteiro de teste: as dos sustos, na ordem em que aparecem (0 = todas: testa na sala 1).</summary>
    public static List<int> TestRooms(IReadOnlyList<ScareDef> scares) => [.. scares.Select(s => s.Room == 0 ? 1 : s.Room).Distinct()];

    /// <summary>
    /// Semente 777; por sala: entra, 1200 passos de 100 ms, o jogador no meio da 1ª área da sala (por área ou ao
    /// examinar) nas janelas pares de 10 s, apertando Interagir a cada 2 s (passo múltiplo de 20) lá dentro.
    /// </summary>
    public static uint[] TestRun(IReadOnlyList<ScareDef> scares)
    {
        var sim = new ScareSim(scares, 777);
        foreach (int room in TestRooms(scares))
        {
            sim.EnterRoom(room);
            ScareDef? area = scares.FirstOrDefault(s => s.Kind is ScareKind.Area or ScareKind.AoExaminar && s.Room == room);
            for (int step = 0; step < 1200; step++)
            {
                bool inside = area != null && step / 100 % 2 == 0;
                int x = inside ? (U(area!.Min[0]) + U(area.Max[0])) / 2 : 30000;
                int y = inside ? (U(area!.Min[1]) + U(area.Max[1])) / 2 : 0;
                int z = inside ? (U(area!.Min[2]) + U(area.Max[2])) / 2 : 30000;
                sim.Update(room, x, y, z, 100, inside && step % 20 == 0);
            }
        }
        return sim.Played;
    }
}
