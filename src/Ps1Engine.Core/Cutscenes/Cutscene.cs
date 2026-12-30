using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Cutscenes;

/// <summary>Quando a cena começa.</summary>
public enum CutsceneTrigger : byte
{
    /// <summary>O jogador entra na área (na sala da cena).</summary>
    Area = 0,

    /// <summary>Logo no começo do Novo jogo (na primeira sala).</summary>
    InicioDoJogo = 1,

    /// <summary>Quando o jogador chega à área do final, antes da tela do final.</summary>
    AntesDoFinal = 2,
}

/// <summary>Transição entre um ponto-chave e o próximo.</summary>
public enum CutsceneEase : byte
{
    Linear = 0,
    Suave = 1,
    /// <summary>P37 (14/11/2026): a curva Catmull-Rom pelos vizinhos (só na câmera): passa pelas chaves sem tranco.</summary>
    Curva = 2,
}

/// <summary>Fade: escurece/clareia a tela inteira entre Start e End.</summary>
public enum FadeKind : byte
{
    DoPreto = 0,
    ParaPreto = 1,
    DoBranco = 2,
    ParaBranco = 3,
}

/// <summary>Ponto-chave da câmera: posição (m) e direção (giro e inclinação em graus, como o objeto Câmera da cena).</summary>
public sealed class CameraKey
{
    public float Time { get; set; }
    public float[] Position { get; set; } = [0, -1.6f, -3];
    public float Yaw { get; set; }
    public float Pitch { get; set; } = -10;
    public CutsceneEase Ease { get; set; } = CutsceneEase.Suave;

    public CameraKey Clone() => new() { Time = Time, Position = [.. Position], Yaw = Yaw, Pitch = Pitch, Ease = Ease };
}

/// <summary>Ponto-chave do jogador: onde está (pés, m), para onde olha (graus) e a animação a partir deste ponto.</summary>
public sealed class ActorKey
{
    public float Time { get; set; }
    public float[] Position { get; set; } = [0, 0, 0];
    public float Yaw { get; set; }
    public string Clip { get; set; } = "parado";
    public CutsceneEase Ease { get; set; } = CutsceneEase.Linear;

    public ActorKey Clone() => new() { Time = Time, Position = [.. Position], Yaw = Yaw, Clip = Clip, Ease = Ease };
}

/// <summary>Legenda/fala na tela de Start a End: quem fala e até 2 linhas.</summary>
public sealed class TextClip
{
    public float Start { get; set; }
    public float End { get; set; } = 2;
    public string Speaker { get; set; } = string.Empty;
    public List<string> Lines { get; set; } = ["..."];

    /// <summary>G7 (27/10): a cor desta fala ("#RRGGBB"); vazio = a cor de quem fala (SpeakerColors) ou a do estilo.</summary>
    public string Color { get; set; } = string.Empty;

    /// <summary>G7: o texto treme (o grito, o medo).</summary>
    public bool Shake { get; set; }

    public TextClip Clone() => new() { Start = Start, End = End, Speaker = Speaker, Lines = [.. Lines], Color = Color, Shake = Shake };

    /// <summary>A cor "#RRGGBB" (ou "RRGGBB") em bytes; null se vazia ou inválida.</summary>
    public static (byte R, byte G, byte B)? ParseColor(string? hex)
    {
        string h = (hex ?? string.Empty).Trim().TrimStart('#');
        if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return null;
        return ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}

/// <summary>Som (um espaço de som do jogo) que toca no instante Time.</summary>
public sealed class SoundCue
{
    public float Time { get; set; }
    public string Sound { get; set; } = "PASSO";

    public SoundCue Clone() => new() { Time = Time, Sound = Sound };
}

/// <summary>Tremor da câmera no instante Time (um trovão, uma explosão): soma Amount de trauma (0..1) ao tremor do jogo.</summary>
public sealed class ShakeCue
{
    public float Time { get; set; }
    public float Amount { get; set; } = 0.5f;

    public ShakeCue Clone() => new() { Time = Time, Amount = Amount };
}

/// <summary>
/// DT-333 (23/10): o volume da música do CD a partir de Time (o "ducking": baixar a música para a fala e voltar depois),
/// em % do volume de agora (100 = sem mudar). O jogo leva ~0,25 s para chegar e volta a 100 no fim da cena.
/// </summary>
public sealed class MusicCue
{
    public float Time { get; set; }
    public int Volume { get; set; } = 40;

    public MusicCue Clone() => new() { Time = Time, Volume = Volume };
}

/// <summary>Fade de Start a End.</summary>
public sealed class FadeClip
{
    public float Start { get; set; }
    public float End { get; set; } = 1;
    public FadeKind Kind { get; set; } = FadeKind.DoPreto;

    public FadeClip Clone() => new() { Start = Start, End = End, Kind = Kind };
}

/// <summary>
/// Cena (cutscene) feita com o próprio motor, como em Resident Evil e Silent Hill: câmera que anda por pontos-chave, o
/// jogador que anda e muda de animação, legendas, sons e fades, numa linha do tempo. O jogo para o controle enquanto ela
/// toca; START pula (se permitido). Cada cena tocada fica marcada no save (uma vez só, se pedido).
/// </summary>
public sealed class CutsceneDef
{
    public const int MaxCutscenes = 16, MaxKeys = 32, MaxTexts = 16, MaxSounds = 16, MaxFades = 8, MaxShakes = 16, MaxMusic = 16, MaxLines = 2;
    public const float MaxDuration = 120;

    public string Id { get; set; } = "CENA1";
    public string Name { get; set; } = "Nova cena";
    public uint Room { get; set; } = 1;
    public CutsceneTrigger Trigger { get; set; } = CutsceneTrigger.Area;
    public float[] AreaMin { get; set; } = [-1, -2, -1];
    public float[] AreaMax { get; set; } = [1, 0, 1];
    public bool Once { get; set; } = true;
    public bool Skippable { get; set; } = true;
    public bool Letterbox { get; set; } = true;
    public float Duration { get; set; } = 5;

    /// <summary>Vídeo gravado (id do videos.json): a cena toca o vídeo (FMV) em vez das trilhas. Vazio = cena do motor.</summary>
    public string Video { get; set; } = string.Empty;

    public bool IsVideo => !string.IsNullOrEmpty(Video);

    public List<CameraKey> Camera { get; set; } = [];
    public List<ActorKey> Actor { get; set; } = [];
    public List<TextClip> Texts { get; set; } = [];
    public List<SoundCue> Sounds { get; set; } = [];
    public List<FadeClip> Fades { get; set; } = [];

    /// <summary>A trilha "Tremor" (os cutscenes.json antigos não têm: abre vazia).</summary>
    public List<ShakeCue> Shakes { get; set; } = [];

    /// <summary>O volume da música (DT-333): a trilha 🔉 Música.</summary>
    public List<MusicCue> Music { get; set; } = [];

    public CutsceneDef Clone() => new()
    {
        Id = Id, Name = Name, Room = Room, Trigger = Trigger, AreaMin = [.. AreaMin], AreaMax = [.. AreaMax], Once = Once,
        Skippable = Skippable, Letterbox = Letterbox, Duration = Duration, Video = Video,
        Camera = [.. Camera.Select(k => k.Clone())], Actor = [.. Actor.Select(k => k.Clone())], Texts = [.. Texts.Select(k => k.Clone())],
        Sounds = [.. Sounds.Select(k => k.Clone())], Fades = [.. Fades.Select(k => k.Clone())],
        Shakes = [.. (Shakes ?? []).Select(k => k.Clone())],
        Music = [.. (Music ?? []).Select(k => k.Clone())],
    };

    /// <summary>Põe cada trilha em ordem de tempo (o editor e o jogo esperam assim).</summary>
    public void Sort()
    {
        Camera.Sort((a, b) => a.Time.CompareTo(b.Time));
        Actor.Sort((a, b) => a.Time.CompareTo(b.Time));
        Texts.Sort((a, b) => a.Start.CompareTo(b.Start));
        Sounds.Sort((a, b) => a.Time.CompareTo(b.Time));
        Fades.Sort((a, b) => a.Start.CompareTo(b.Start));
        Shakes ??= [];
        Shakes.Sort((a, b) => a.Time.CompareTo(b.Time));
        Music ??= [];
        Music.Sort((a, b) => a.Time.CompareTo(b.Time));
    }

    public static readonly string[] Clips = ["parado", "andar", "correr", "mirar", "atirar"];

    /// <summary>O clipe de um filme da aba 🎬 Filme 3D (item 54d): "f3d_" e o nome do filme.</summary>
    public static bool EhClipeDeFilme(string clip) => clip.StartsWith(Filme3d.Filme3dExportar.PrefixoClipe, StringComparison.Ordinal) &&
                                                       Filme3d.Filme3dArquivo.NomeValidoPublico(clip[Filme3d.Filme3dExportar.PrefixoClipe.Length..]);

    /// <summary>O som de um filme no banco (F3D01, F3D02...).</summary>
    public static bool EhSomDeFilme(string som) => som.Length == 5 && som.StartsWith(Filme3d.Filme3dPs1.PrefixoSom, StringComparison.Ordinal) && char.IsAsciiDigit(som[3]) && char.IsAsciiDigit(som[4]);

    public List<string> Validate(WorldFile? world)
    {
        var p = new List<string>();
        string who = $"cena '{Id}'";
        if (string.IsNullOrEmpty(Id) || Id.Length > 16 || !Id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) p.Add($"{who}: o nome curto (id) usa A-Z, 0-9 e _, até 16");
        if (!float.IsFinite(Duration) || Duration < 0.5f || Duration > MaxDuration) p.Add($"{who}: duração de 0,5 a {MaxDuration} s");
        if (world != null && world.Rooms.All(r => r.Id != Room)) p.Add($"{who}: a sala {Room} não existe");
        if (Trigger == CutsceneTrigger.Area)
        {
            if (AreaMin is not { Length: 3 } || AreaMax is not { Length: 3 } || Enumerable.Range(0, 3).Any(i => !(AreaMin[i] < AreaMax[i]))) p.Add($"{who}: área com o mínimo menor que o máximo");
        }
        if (Camera.Count == 0 && !IsVideo) p.Add($"{who}: precisa de pelo menos 1 ponto-chave de câmera (ou de um vídeo)");
        if (Camera.Count > MaxKeys || Actor.Count > MaxKeys) p.Add($"{who}: no máximo {MaxKeys} pontos-chave por trilha");
        if (Texts.Count > MaxTexts) p.Add($"{who}: no máximo {MaxTexts} legendas");
        if (Sounds.Count > MaxSounds) p.Add($"{who}: no máximo {MaxSounds} sons");
        if (Fades.Count > MaxFades) p.Add($"{who}: no máximo {MaxFades} fades");
        Shakes ??= [];
        if (Shakes.Count > MaxShakes) p.Add($"{who}: no máximo {MaxShakes} tremores");
        if (Shakes.Any(k => !float.IsFinite(k.Amount) || k.Amount < 0.01f || k.Amount > 1)) p.Add($"{who}: tremor com a força de 0,01 a 1");
        Music ??= [];
        if (Music.Count > MaxMusic) p.Add($"{who}: no máximo {MaxMusic} mudanças no volume da música");
        if (Music.Any(k => k.Volume is < 0 or > 100)) p.Add($"{who}: volume da música de 0 a 100 %");
        if (Music.Any(k => !InTime(k.Time))) p.Add($"{who}: volume da música fora da duração");
        bool InTime(float t) => float.IsFinite(t) && t >= 0 && t <= Duration + 1e-4f;
        if (Camera.Any(k => !InTime(k.Time)) || Actor.Any(k => !InTime(k.Time)) || Sounds.Any(k => !InTime(k.Time)) || Shakes.Any(k => !InTime(k.Time))) p.Add($"{who}: ponto-chave fora da duração");
        if (Texts.Any(t => !InTime(t.Start) || !InTime(t.End) || t.End <= t.Start) || Fades.Any(f => !InTime(f.Start) || !InTime(f.End) || f.End <= f.Start))
        {
            p.Add($"{who}: legenda ou fade com o fim antes do começo, ou fora da duração");
        }
        if (Camera.Concat<object>(Actor).Any(k => k is CameraKey c && (c.Position is not { Length: 3 } || c.Position.Any(v => MathF.Abs(v) > 31)) ||
                                                  k is ActorKey a && (a.Position is not { Length: 3 } || a.Position.Any(v => MathF.Abs(v) > 31))))
        {
            p.Add($"{who}: posição além de 31 m do centro da sala");
        }
        if (Actor.Any(a => !Clips.Contains(a.Clip) && !EhClipeDeFilme(a.Clip))) p.Add($"{who}: animação do jogador desconhecida (use {string.Join(", ", Clips)} ou o clipe de um filme, f3d_nome)");
        foreach (TextClip t in Texts)
        {
            if (t.Lines is null || t.Lines.Count == 0 || t.Lines.Count > MaxLines) p.Add($"{who}: legenda com 1 ou 2 linhas");
            else if (t.Lines.Concat([t.Speaker ?? string.Empty]).Any(l => GameFlowDef.ForBiosFont(l ?? string.Empty).Length > GameFlowDef.MaxColumns)) p.Add($"{who}: legenda com mais de {GameFlowDef.MaxColumns} letras");
        }
        foreach (SoundCue s in Sounds.Where(s => GameSounds.Slots.All(x => x.Id != s.Sound) && !EhSomDeFilme(s.Sound))) p.Add($"{who}: som '{s.Sound}' não existe (veja a aba Sons)");
        return p;
    }
}

/// <summary>As cenas do projeto (<c>cutscenes.json</c>).</summary>
public sealed class CutscenesFile
{
    public const string FileName = "cutscenes.json";
    public int Version { get; set; } = 1;
    public List<CutsceneDef> Cutscenes { get; set; } = [];

    /// <summary>G7 (27/10): a cor da legenda de cada personagem (quem fala → "#RRGGBB"), para todas as cenas.</summary>
    public Dictionary<string, string> SpeakerColors { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() },
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static CutscenesFile Load(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return new CutscenesFile();
        CutscenesFile f = JsonSerializer.Deserialize<CutscenesFile>(File.ReadAllText(p), Options) ?? new CutscenesFile();
        foreach (CutsceneDef c in f.Cutscenes) c.Sort();
        return f;
    }

    public void Save(string projectDir)
    {
        foreach (CutsceneDef c in Cutscenes) c.Sort();
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static CutscenesFile FromJson(string json) => JsonSerializer.Deserialize<CutscenesFile>(json, Options) ?? new CutscenesFile();

    public List<string> Validate(WorldFile? world)
    {
        var p = new List<string>();
        if (Cutscenes.Count > CutsceneDef.MaxCutscenes) p.Add($"no máximo {CutsceneDef.MaxCutscenes} cenas");
        foreach (var g in Cutscenes.GroupBy(c => c.Id).Where(g => g.Count() > 1)) p.Add($"duas cenas com o id '{g.Key}'");
        foreach (CutsceneDef c in Cutscenes) p.AddRange(c.Validate(world));
        return p;
    }
}

/// <summary>
/// As contas da cena num instante (a mesma do cutscene.c do jogo): pontos-chave interpolados (linear ou suave =
/// smoothstep), giro pelo caminho mais curto, legenda e fade ativos. A câmera vira a vista da GTE com a mesma conta da
/// câmera da sala (<see cref="WorldBuilder.ViewFromCamera"/>).
/// </summary>
public static class CutsceneMath
{
    public static float Ease(CutsceneEase e, float t) => e == CutsceneEase.Suave ? t * t * (3 - 2 * t) : t;

    /// <summary>Ângulo de a até b (graus) pelo caminho mais curto, na fração t.</summary>
    public static float LerpAngle(float a, float b, float t)
    {
        float d = ((b - a) % 360 + 540) % 360 - 180;
        return a + d * t;
    }

    /// <summary>P37: a curva Catmull-Rom de um eixo entre p1 e p2 (t de 0 a 1).</summary>
    public static float Curva(float p0, float p1, float p2, float p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3);
    }

    /// <summary>
    /// P37: a mesma curva do console em inteiros (<c>Cutscene_CurvaQ12</c> do cutscene.c): t em Q12, cada termo por
    /// &gt;&gt; 12 antes da soma, a divisão por 2 no fim truncando para o zero como no C. O CUTCURVA compara as duas.
    /// </summary>
    public static int CurvaQ12(int p0, int p1, int p2, int p3, int t)
    {
        int t2 = (t * t) >> 12, t3 = (t2 * t) >> 12;
        int c1 = p2 - p0, c2 = 2 * p0 - 5 * p1 + 4 * p2 - p3, c3 = -p0 + 3 * p1 - 3 * p2 + p3;
        int s = 2 * p1 + ((c1 * t) >> 12) + ((c2 * t2) >> 12) + ((c3 * t3) >> 12);
        return s / 2;
    }

    /// <summary>
    /// P37: o CUTCURVA. As 4 chaves fixas do autoteste (as mesmas do main.c do console) e a soma dos 200 pontos do
    /// trecho do meio, eixo por eixo, pela conta inteira: o console tem de dar o mesmo número.
    /// </summary>
    public static int CurvaTesteSoma()
    {
        int[] p = [-3000, 1200, 5000, 2600];
        int soma = 0;
        for (int i = 0; i < 200; i++)
        {
            int t = i * 4096 / 199;
            soma = unchecked(soma * 31 + CurvaQ12(p[0], p[1], p[2], p[3], t));
        }
        return soma;
    }

    /// <summary>Câmera no instante t: posição (m), giro e inclinação (graus).</summary>
    public static (Vector3 Position, float Yaw, float Pitch) CameraAt(CutsceneDef c, float t)
    {
        if (c.Camera.Count == 0) return (Vector3.Zero, 0, 0);
        var (a, b, f) = Segment(c.Camera, k => k.Time, t);
        CameraKey ka = c.Camera[a], kb = c.Camera[b];
        if (ka.Ease == CutsceneEase.Curva)
        {
            // os vizinhos do trecho (nas pontas, a própria chave) e os giros desenrolados em volta da chave a
            CameraKey kp = c.Camera[Math.Max(a - 1, 0)], kd = c.Camera[Math.Min(b + 1, c.Camera.Count - 1)];
            if (b == a) kd = kb;
            Vector3 vp = V(kp.Position), va = V(ka.Position), vb = V(kb.Position), vd = V(kd.Position);
            float y1 = ka.Yaw, y0 = y1 + LerpAngle(y1, kp.Yaw, 1) - y1, y2 = LerpAngle(y1, kb.Yaw, 1), y3 = LerpAngle(y2, kd.Yaw, 1);
            return (new Vector3(Curva(vp.X, va.X, vb.X, vd.X, f), Curva(vp.Y, va.Y, vb.Y, vd.Y, f), Curva(vp.Z, va.Z, vb.Z, vd.Z, f)),
                Curva(y0, y1, y2, y3, f), Curva(kp.Pitch, ka.Pitch, kb.Pitch, kd.Pitch, f));
        }
        float e = Ease(ka.Ease, f);
        return (Vector3.Lerp(V(ka.Position), V(kb.Position), e), LerpAngle(ka.Yaw, kb.Yaw, e), ka.Pitch + (kb.Pitch - ka.Pitch) * e);
    }

    /// <summary>Jogador no instante t: posição, giro e a animação do ponto-chave em que está (null sem trilha).</summary>
    public static (Vector3 Position, float Yaw, string Clip)? ActorAt(CutsceneDef c, float t)
    {
        if (c.Actor.Count == 0) return null;
        var (a, b, f) = Segment(c.Actor, k => k.Time, t);
        ActorKey ka = c.Actor[a], kb = c.Actor[b];
        float e = Ease(ka.Ease, f);
        return (Vector3.Lerp(V(ka.Position), V(kb.Position), e), LerpAngle(ka.Yaw, kb.Yaw, e), ka.Clip);
    }

    public static TextClip? TextAt(CutsceneDef c, float t) => c.Texts.LastOrDefault(x => t >= x.Start && t < x.End);

    /// <summary>
    /// DT-360 (23/10): o tremor da câmera da cena no instante t, a mesma conta do jogo (o <c>Shake_Update</c> do main.c,
    /// quadro a quadro a 60 por segundo): cada chave soma a força em Q12 ao trauma (até 4096), o trauma cai 4096 por
    /// segundo (69 por quadro, arredondado para cima), e a vista anda <c>amp · trauma² · seno</c> (os senos de
    /// frequências diferentes em X, Y e no giro) pelo nível do tremor do roteiro (0 = desligado, 1 fraco, 2 normal, 3
    /// forte). Devolve o deslocamento da vista em metros (X para a direita, Y para baixo, como a GTE) e o giro em graus.
    /// </summary>
    public static (float Dx, float Dy, float RollDegrees) ShakeAt(CutsceneDef c, float t, int level)
    {
        int lvl = Math.Clamp(level, 0, 3);
        if (lvl == 0 || c.Shakes.Count == 0 || t < 0) return (0, 0, 0);
        int[] amp = [0, 24, 48, 80], rollAmp = [0, 6, 11, 17];
        List<ShakeCue> cues = [.. c.Shakes.OrderBy(k => k.Time)];
        int frames = (int)MathF.Floor(t * 60f), next = 0, trauma = 0;
        for (int f = 0; f <= frames; f++)
        {
            int ms = f * 1000 / 60;
            while (next < cues.Count && (int)MathF.Round(cues[next].Time * 1000f) <= ms)
                trauma = Math.Min(4096, trauma + CutsceneCodegen.ShakeQ12(cues[next++].Amount));
            if (trauma > 0) trauma -= (4096 + 59) / 60;
            if (trauma < 0) trauma = 0;
        }
        if (trauma == 0) return (0, 0, 0);
        long sh = (long)trauma * trauma >> 12;
        int q = (frames + 1) & 4095; // o contador de quadros do tremor (o s_shake_t)
        static long Isin(long a) => (long)(Math.Sin(2 * Math.PI * (a & 4095) / 4096.0) * 4096.0);
        long dx = amp[lvl] * sh * Isin(q * 397L) >> 24, dy = amp[lvl] * sh * Isin(q * 541L + 1365) >> 24;
        long roll = rollAmp[lvl] * sh * Isin(q * 263L + 2730) >> 24;
        return (dx / 1024f, dy / 1024f, roll * 360f / 4096f);
    }

    /// <summary>Quanto da tela o fade cobre no instante t (0 = nada, 1 = tudo) e se é branco.</summary>
    public static (float Amount, bool White) FadeAt(CutsceneDef c, float t)
    {
        FadeClip? f = c.Fades.LastOrDefault(x => t >= x.Start && t < x.End) ?? c.Fades.Where(x => t >= x.End).OrderBy(x => x.End).LastOrDefault();
        if (f == null) return (0, false);
        float u = Math.Clamp((t - f.Start) / (f.End - f.Start), 0, 1);
        float amount = f.Kind switch { FadeKind.DoPreto or FadeKind.DoBranco => 1 - u, _ => u };
        return (amount, f.Kind is FadeKind.DoBranco or FadeKind.ParaBranco);
    }

    /// <summary>Vista da GTE da câmera da cena no instante t (mundo → câmera).</summary>
    public static Matrix4x4 ViewAt(CutsceneDef c, float t)
    {
        var (pos, yaw, pitch) = CameraAt(c, t);
        return WorldBuilder.ViewFromCamera(CameraWorld(pos, yaw, pitch));
    }

    /// <summary>Matriz de mundo de uma câmera (como o objeto Câmera: RotX(inclinação) · RotY(giro) · translação).</summary>
    public static Matrix4x4 CameraWorld(Vector3 pos, float yaw, float pitch) =>
        Matrix4x4.CreateRotationX(pitch * MathF.PI / 180) * Matrix4x4.CreateRotationY(yaw * MathF.PI / 180) * Matrix4x4.CreateTranslation(pos);

    private static Vector3 V(float[] p) => new(p[0], p[1], p[2]);

    /// <summary>Os dois pontos-chave em volta de t e a fração entre eles (antes do 1º ou depois do último: ele mesmo).</summary>
    private static (int A, int B, float F) Segment<T>(List<T> keys, Func<T, float> time, float t)
    {
        if (t <= time(keys[0])) return (0, 0, 0);
        for (int i = 0; i + 1 < keys.Count; i++)
        {
            float t0 = time(keys[i]), t1 = time(keys[i + 1]);
            if (t < t1) return (i, i + 1, t1 > t0 ? (t - t0) / (t1 - t0) : 1);
        }
        return (keys.Count - 1, keys.Count - 1, 0);
    }
}

/// <summary>Gera <c>include/cutscene_data.h</c> e <c>src/cutscene_data.c</c> (tempos em ms, posições em unidades, ângulos em 4096 = 360°).</summary>
public static class CutsceneCodegen
{
    public const string Header = """
/* Gerado pelo PS1 Engine Studio (CutsceneCodegen) a partir do cutscenes.json. Não edite à mão. */
#ifndef CUTSCENE_DATA_H
#define CUTSCENE_DATA_H

#include <stdint.h>
#include "world_rooms.h"

#define CUT_TRIGGER_AREA   0
#define CUT_TRIGGER_START  1
#define CUT_TRIGGER_ENDING 2

/* tempos em milissegundos; posições em unidades (1 m = 1024); ângulos em 4096 = 360 graus; ease 0 = linear, 1 = suave */
typedef struct { uint32_t ms; SVECTOR pos; int16_t yaw, pitch; uint8_t ease, pad[3]; } CutCameraKey;
typedef struct { uint32_t ms; SVECTOR pos; int16_t yaw; uint8_t ease, clip; } CutActorKey;   /* clip: CLIP_* do main.c, ou CUT_CLIP_FILME + k */
/* flags (G7): CUT_TEXT_COLOR = a legenda na cor rgb (a de quem fala), CUT_TEXT_SHAKE = o texto treme */
#define CUT_TEXT_COLOR 1
#define CUT_TEXT_SHAKE 2
typedef struct { uint32_t start_ms, end_ms; const char *speaker; const char *lines[2]; uint8_t line_count, flags, pad[2]; uint8_t rgb[4]; } CutText;
typedef struct { uint32_t ms; const char *sound; } CutSound;
typedef struct { uint32_t start_ms, end_ms; uint8_t kind, pad[3]; } CutFade;                /* 0 do preto, 1 para o preto, 2 do branco, 3 para o branco */
typedef struct { uint32_t ms; uint16_t q12; uint16_t pad; } CutShake;                       /* tremor: trauma somado em Q12 (4096 = 1,0) */
typedef struct { uint32_t ms; uint8_t volume; uint8_t pad[3]; } CutMusic;                    /* volume da música (DT-333): % do volume de agora */

typedef struct Cutscene {
    const char *id;
    uint32_t room;
    uint8_t trigger, once, skippable, letterbox;
    RoomAABB area;
    uint32_t duration_ms;
    uint16_t camera_count, actor_count, text_count, sound_count, fade_count;
    int16_t video;         /* vídeo gravado (índice em g_Videos, video_data.h) que a cena toca; -1 = cena do motor */
    const CutCameraKey *camera;
    const CutActorKey *actor;
    const CutText *texts;
    const CutSound *sounds;
    const CutFade *fades;
    /* a trilha "Tremor" (DT-192), no fim: os campos de antes não mudam de lugar */
    uint16_t shake_count, shake_pad;
    const CutShake *shakes;
    /* a trilha "Música" (DT-333, o volume da música nas falas), no fim também */
    uint16_t music_count, music_pad;
    const CutMusic *music;
} Cutscene;

extern const Cutscene g_Cutscenes[];
extern const uint32_t g_CutsceneCount;

/* Os clipes dos filmes da aba Filme 3D (item 54d) que as cenas usam: o clip CUT_CLIP_FILME + k é o clipe g_CutsceneFilms[k]
 * do personagem do jogador (f3d_nome), achado pelo nome. */
#define CUT_CLIP_FILME 100
extern const char *const g_CutsceneFilms[];
extern const uint32_t g_CutsceneFilmCount;

/* Conferência do autoteste: a vista que o Studio calculou para a cena g_CutsceneCheckIndex em 3 instantes (ms), para comparar com a do PS1. */
typedef struct { uint32_t ms; MATRIX view; } CutCheck;
extern const int32_t g_CutsceneCheckIndex; /* a cena conferida (a 1ª do motor; -1 = nenhuma) */
extern const CutCheck g_CutsceneCheck[3];
extern const uint32_t g_CutsceneCheckCount;

#endif

""";

    private static int U(float m) => (int)MathF.Round(m * WorldBuilder.UnitsPerMeter);

    private static int Ms(float s) => (int)MathF.Round(s * 1000);

    /// <summary>Graus → 4096 = 360°, entre −2048 e 2047.</summary>
    public static int Angle(float deg)
    {
        int a = (int)MathF.Round(deg / 360f * 4096f) % 4096;
        if (a >= 2048) a -= 4096;
        if (a < -2048) a += 4096;
        return a;
    }

    // em UTF-8 com acento; o jogo tira os acentos para a fonte da BIOS (Text_Ascii)
    private static string S(string s) => World.CText.Literal(s ?? string.Empty);

    /// <summary>A cena com as câmeras como o C as vê: tempo em ms, posição em unidades e ângulos em 4096 = 360°.</summary>
    public static CutsceneDef Quantized(CutsceneDef c)
    {
        CutsceneDef q = c.Clone();
        foreach (CameraKey k in q.Camera)
        {
            k.Time = Ms(k.Time) / 1000f;
            k.Position = [.. k.Position.Select(v => U(v) / (float)WorldBuilder.UnitsPerMeter)];
            k.Yaw = Angle(k.Yaw) * 360f / 4096f;
            k.Pitch = Angle(k.Pitch) * 360f / 4096f;
        }
        return q;
    }

    /// <summary>A força do tremor (0..1) em trauma Q12 (4096 = 1,0), entre 1 e 4096.</summary>
    public static int ShakeQ12(float amount) => Math.Clamp((int)MathF.Round(amount * 4096f), 1, 4096);

    public static int ClipId(string clip) => Array.IndexOf(CutsceneDef.Clips, clip) switch { < 0 => 0, var i => i };

    /// <summary>A marca do clipe no C: os CLIP_* do main.c, ou <c>CUT_CLIP_FILME</c> + k para o filme k de <paramref name="filmes"/>.</summary>
    public static int ClipId(string clip, IReadOnlyList<string> filmes) =>
        CutsceneDef.EhClipeDeFilme(clip) && filmes.ToList().IndexOf(clip) is int k and >= 0 ? Filme3d.Filme3dPs1.ClipeFilmeBase + k : ClipId(clip);

    /// <summary>Os clipes de filme que as cenas usam, na ordem em que aparecem.</summary>
    public static List<string> Filmes(CutscenesFile file) =>
        [.. file.Cutscenes.SelectMany(c => c.Actor).Select(a => a.Clip).Where(CutsceneDef.EhClipeDeFilme).Distinct()];

    public static string Source(CutscenesFile file, IReadOnlyList<string>? videoIds = null)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("/* Gerado pelo PS1 Engine Studio (CutsceneCodegen) a partir do cutscenes.json. Não edite à mão. */\n#include \"cutscene_data.h\"\n\n");
        List<CutsceneDef> cuts = file.Cutscenes;
        List<string> filmes = Filmes(file);
        for (int i = 0; i < cuts.Count; i++)
        {
            CutsceneDef c = cuts[i];
            c.Sort();
            sb.Append(ci, $"/* {S(c.Name)} */\n");
            if (c.Camera.Count > 0)
            {
                sb.Append(ci, $"static const CutCameraKey s_c{i}_cam[{c.Camera.Count}] = {{\n");
                foreach (CameraKey k in c.Camera)
                {
                    sb.Append(ci, $"    {{ {Ms(k.Time)}, {{{U(k.Position[0])}, {U(k.Position[1])}, {U(k.Position[2])}, 0}}, {Angle(k.Yaw)}, {Angle(k.Pitch)}, {(int)k.Ease}, {{0, 0, 0}} }},\n");
                }
                sb.Append("};\n");
            }
            if (c.Actor.Count > 0)
            {
                sb.Append(ci, $"static const CutActorKey s_c{i}_act[{c.Actor.Count}] = {{\n");
                foreach (ActorKey k in c.Actor)
                {
                    sb.Append(ci, $"    {{ {Ms(k.Time)}, {{{U(k.Position[0])}, {U(k.Position[1])}, {U(k.Position[2])}, 0}}, {Angle(k.Yaw)}, {(int)k.Ease}, {ClipId(k.Clip, filmes)} }},\n");
                }
                sb.Append("};\n");
            }
            if (c.Texts.Count > 0)
            {
                sb.Append(ci, $"static const CutText s_c{i}_txt[{c.Texts.Count}] = {{\n");
                foreach (TextClip t in c.Texts)
                {
                    string l0 = t.Lines.Count > 0 ? $"\"{S(t.Lines[0])}\"" : "NULL", l1 = t.Lines.Count > 1 ? $"\"{S(t.Lines[1])}\"" : "NULL";
                    var cor = TextClip.ParseColor(t.Color) ?? (file.SpeakerColors.TryGetValue(t.Speaker, out string? sc) ? TextClip.ParseColor(sc) : null);
                    int flags = (cor != null ? 1 : 0) | (t.Shake ? 2 : 0);
                    var (cr, cg, cb) = cor ?? ((byte)0, (byte)0, (byte)0);
                    sb.Append(ci, $"    {{ {Ms(t.Start)}, {Ms(t.End)}, \"{S(t.Speaker)}\", {{ {l0}, {l1} }}, {Math.Min(2, t.Lines.Count)}, {flags}, {{0, 0}}, {{ {cr}, {cg}, {cb}, 0 }} }},\n");
                }
                sb.Append("};\n");
            }
            if (c.Sounds.Count > 0)
            {
                sb.Append(ci, $"static const CutSound s_c{i}_snd[{c.Sounds.Count}] = {{\n");
                foreach (SoundCue s in c.Sounds) sb.Append(ci, $"    {{ {Ms(s.Time)}, \"{S(s.Sound)}\" }},\n");
                sb.Append("};\n");
            }
            if (c.Fades.Count > 0)
            {
                sb.Append(ci, $"static const CutFade s_c{i}_fad[{c.Fades.Count}] = {{\n");
                foreach (FadeClip f in c.Fades) sb.Append(ci, $"    {{ {Ms(f.Start)}, {Ms(f.End)}, {(int)f.Kind}, {{0, 0, 0}} }},\n");
                sb.Append("};\n");
            }
            if (c.Shakes.Count > 0)
            {
                sb.Append(ci, $"static const CutShake s_c{i}_shk[{c.Shakes.Count}] = {{\n");
                foreach (ShakeCue k in c.Shakes) sb.Append(ci, $"    {{ {Ms(k.Time)}, {ShakeQ12(k.Amount)}, 0 }},\n");
                sb.Append("};\n");
            }
            if (c.Music.Count > 0)
            {
                sb.Append(ci, $"static const CutMusic s_c{i}_mus[{c.Music.Count}] = {{\n");
                foreach (MusicCue k in c.Music) sb.Append(ci, $"    {{ {Ms(k.Time)}, {Math.Clamp(k.Volume, 0, 100)}, {{0, 0, 0}} }},\n");
                sb.Append("};\n");
            }
            sb.Append('\n');
        }
        int n = Math.Max(1, cuts.Count);
        sb.Append(ci, $"const Cutscene g_Cutscenes[{n}] = {{\n");
        if (cuts.Count == 0) sb.Append("    { 0 }\n");
        for (int i = 0; i < cuts.Count; i++)
        {
            CutsceneDef c = cuts[i];
            string P(int count, string name) => count > 0 ? $"s_c{i}_{name}" : "NULL";
            float[] mn = c.AreaMin is { Length: 3 } a ? a : [0, 0, 0], mx = c.AreaMax is { Length: 3 } b ? b : [0, 0, 0];
            sb.Append(ci, $"    {{ \"{S(c.Id)}\", {c.Room}, {(int)c.Trigger}, {(c.Once ? 1 : 0)}, {(c.Skippable ? 1 : 0)}, {(c.Letterbox ? 1 : 0)}, ");
            sb.Append(ci, $"{{ {{{U(mn[0])}, {U(mn[1])}, {U(mn[2])}, 0}}, {{{U(mx[0])}, {U(mx[1])}, {U(mx[2])}, 0}} }}, {Ms(c.Duration)}, ");
            sb.Append(ci, $"{c.Camera.Count}, {c.Actor.Count}, {c.Texts.Count}, {c.Sounds.Count}, {c.Fades.Count}, {(c.IsVideo && videoIds != null ? videoIds.ToList().IndexOf(c.Video) : -1)}, ");
            sb.Append(ci, $"{P(c.Camera.Count, "cam")}, {P(c.Actor.Count, "act")}, {P(c.Texts.Count, "txt")}, {P(c.Sounds.Count, "snd")}, {P(c.Fades.Count, "fad")}, ");
            sb.Append(ci, $"{c.Shakes.Count}, 0, {P(c.Shakes.Count, "shk")}, {c.Music.Count}, 0, {P(c.Music.Count, "mus")} }},\n");
        }
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_CutsceneCount = {cuts.Count};\n\n");
        sb.Append(ci, $"const char *const g_CutsceneFilms[{Math.Max(1, filmes.Count)}] = {{ {(filmes.Count == 0 ? "NULL" : string.Join(", ", filmes.Select(x => "\"" + S(x) + "\"")))} }};\n");
        sb.Append(ci, $"const uint32_t g_CutsceneFilmCount = {filmes.Count};\n\n");
        // conferência: a vista da 1ª cena no começo, no meio e perto do fim (a mesma conta do jogo, em ponto flutuante,
        // com os pontos-chave já arredondados como foram para o C: assim só sobra o erro das contas em inteiros)
        // (a 1ª cena do motor: as de vídeo não têm câmera)
        int checkIndex = cuts.FindIndex(c => !c.IsVideo && c.Camera.Count > 0);
        CutsceneDef? first = checkIndex >= 0 ? Quantized(cuts[checkIndex]) : null;
        sb.Append(ci, $"const int32_t g_CutsceneCheckIndex = {checkIndex};\n");
        sb.Append("const CutCheck g_CutsceneCheck[3] = {\n");
        for (int k = 0; k < 3; k++)
        {
            if (first == null)
            {
                sb.Append("    { 0, { { { 0, 0, 0 }, { 0, 0, 0 }, { 0, 0, 0 } }, { 0, 0, 0 } } },\n");
                continue;
            }
            float t = first.Duration * (k == 0 ? 0 : k == 1 ? 0.5f : 0.9f);
            int ms = Ms(t);
            GteMatrix g = WorldBuilder.ToGte(CutsceneMath.ViewAt(first!, ms / 1000f));
            sb.Append(ci, $"    {{ {ms}, {{ {{ {{{g.M[0]}, {g.M[1]}, {g.M[2]}}}, {{{g.M[3]}, {g.M[4]}, {g.M[5]}}}, {{{g.M[6]}, {g.M[7]}, {g.M[8]}}} }}, {{ {g.T[0]}, {g.T[1]}, {g.T[2]} }} }} }},\n");
        }
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_CutsceneCheckCount = {(first != null ? 3 : 0)};\n");
        return sb.ToString();
    }

    public static void WriteToProject(string projectDir, CutscenesFile file)
    {
        void Write(string rel, string text)
        {
            string p = Path.Combine(projectDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            if (!File.Exists(p) || File.ReadAllText(p) != text) File.WriteAllText(p, text);
        }
        Write(Path.Combine("include", "cutscene_data.h"), Header.Replace("\r\n", "\n", StringComparison.Ordinal));
        List<string> ids;
        try
        {
            ids = Video.VideosFile.Load(projectDir).Videos.Select(v => v.Id).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            ids = [];
        }
        Write(Path.Combine("src", "cutscene_data.c"), Source(file, ids));
    }
}
