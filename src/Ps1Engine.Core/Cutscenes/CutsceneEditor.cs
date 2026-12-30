using System.Numerics;

namespace Ps1Engine.Core.Cutscenes;

/// <summary>As trilhas da linha do tempo, de cima para baixo.</summary>
public enum CutTrack
{
    Camera = 0,
    Actor = 1,
    Text = 2,
    Sound = 3,
    Fade = 4,
    Shake = 5,
    Music = 6,
}

/// <summary>
/// O editor de linha do tempo das cenas (o "editor de vídeo"), sem interface: escolher a cena, a agulha (playhead),
/// selecionar itens, mover, aparar as pontas, cortar na agulha, duplicar, copiar e colar, apagar, acrescentar itens e
/// desfazer/refazer. Os itens são os próprios objetos das trilhas (CameraKey, ActorKey, TextClip, SoundCue, FadeClip,
/// ShakeCue, MusicCue);
/// pontos-chave têm um instante, legendas e fades têm começo e fim. Os tempos ficam dentro da cena (0 a Duration) e,
/// com o encaixe ligado, grudam nas bordas dos outros itens, na agulha e nos quadros de 1/60 s.
/// </summary>
public sealed class CutsceneEditor
{
    public const float Frame = 1f / 60f;      // um quadro de vídeo (NTSC)
    public const float MinClip = 0.05f;       // legenda/fade com pelo menos 50 ms
    private const int MaxUndo = 200;

    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private readonly List<object> _selection = [];
    private List<(CutTrack Track, object Item, float Offset)> _clipboard = [];
    private string? _dragSnapshot;
    private List<(object Item, float Start, float End)>? _dragStart;

    public CutsceneEditor(CutscenesFile file) => File = file;

    public CutscenesFile File { get; private set; }

    /// <summary>A cena aberta (índice em File.Cutscenes, -1 = nenhuma).</summary>
    public int CurrentIndex { get; private set; } = -1;

    public CutsceneDef? Current => CurrentIndex >= 0 && CurrentIndex < File.Cutscenes.Count ? File.Cutscenes[CurrentIndex] : null;

    /// <summary>A agulha (segundos).</summary>
    public float Playhead { get; private set; }

    public bool SnapEnabled { get; set; } = true;

    /// <summary>Distância (s) em que o encaixe gruda numa borda (a interface ajusta pelo zoom: ~6 pixels).</summary>
    public float SnapDistance { get; set; } = 0.08f;

    public IReadOnlyList<object> Selection => _selection;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public bool HasClipboard => _clipboard.Count > 0;

    /// <summary>Alguma coisa mudou (para a interface redesenhar e marcar "não salvo").</summary>
    public event Action? Changed;

    public bool Dirty { get; set; }

    // ------------------------------------------------------------------ cenas


    public void Open(int index)
    {
        CurrentIndex = index >= 0 && index < File.Cutscenes.Count ? index : -1;
        _selection.Clear();
        Playhead = 0;
        Changed?.Invoke();
    }

    /// <summary>Nova cena com uma câmera no começo (posição e direção dadas) e o nome curto livre seguinte.</summary>
    public CutsceneDef NewCutscene(uint room, Vector3 camPos, float yaw, float pitch)
    {
        string id = FreeId("CENA");
        var c = new CutsceneDef { Id = id, Name = "Nova cena", Room = room, Duration = 5 };
        c.Camera.Add(new CameraKey { Time = 0, Position = [camPos.X, camPos.Y, camPos.Z], Yaw = yaw, Pitch = pitch });
        Do(() => File.Cutscenes.Add(c));
        Open(File.Cutscenes.Count - 1);
        return c;
    }

    public CutsceneDef? DuplicateCutscene()
    {
        if (Current is not { } cur) return null;
        CutsceneDef c = cur.Clone();
        c.Id = FreeId(cur.Id.Length > 12 ? cur.Id[..12] : cur.Id);
        c.Name = cur.Name + " (cópia)";
        Do(() => File.Cutscenes.Insert(CurrentIndex + 1, c));
        Open(CurrentIndex + 1);
        return c;
    }

    public bool DeleteCutscene()
    {
        if (Current == null) return false;
        int i = CurrentIndex;
        Do(() => File.Cutscenes.RemoveAt(i));
        Open(Math.Min(i, File.Cutscenes.Count - 1));
        return true;
    }

    private string FreeId(string prefix)
    {
        for (int n = 1; ; n++)
        {
            string id = prefix + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (File.Cutscenes.All(c => c.Id != id)) return id;
        }
    }

    // ------------------------------------------------------------------ agulha

    public void SetPlayhead(float t)
    {
        float d = Current?.Duration ?? 0;
        Playhead = Math.Clamp(float.IsFinite(t) ? t : 0, 0, d);
        Changed?.Invoke();
    }

    /// <summary>Anda n quadros (1/60 s) para a frente ou para trás.</summary>
    public void StepFrames(int n) => SetPlayhead(MathF.Round((Playhead + n * Frame) / Frame) * Frame);

    /// <summary>Vai para o ponto-chave/borda anterior (dir &lt; 0) ou seguinte (dir &gt; 0) de qualquer trilha.</summary>
    public void JumpToEdge(int dir)
    {
        if (Current is not { } c) return;
        IEnumerable<float> edges = AllItems(c).SelectMany(x => new[] { Start(x.Item), End(x.Item) }).Append(0).Append(c.Duration);
        float? t = dir < 0 ? edges.Where(e => e < Playhead - 1e-4f).DefaultIfEmpty(0).Max() : edges.Where(e => e > Playhead + 1e-4f).DefaultIfEmpty(c.Duration).Min();
        SetPlayhead(t ?? Playhead);
    }

    // ------------------------------------------------------------------ itens

    public static IEnumerable<(CutTrack Track, object Item)> AllItems(CutsceneDef c) =>
        c.Camera.Select(x => (CutTrack.Camera, (object)x))
            .Concat(c.Actor.Select(x => (CutTrack.Actor, (object)x)))
            .Concat(c.Texts.Select(x => (CutTrack.Text, (object)x)))
            .Concat(c.Sounds.Select(x => (CutTrack.Sound, (object)x)))
            .Concat(c.Fades.Select(x => (CutTrack.Fade, (object)x)))
            .Concat((c.Shakes ?? []).Select(x => (CutTrack.Shake, (object)x)))
            .Concat((c.Music ?? []).Select(x => (CutTrack.Music, (object)x)));

    public static CutTrack TrackOf(object item) => item switch
    {
        CameraKey => CutTrack.Camera,
        ActorKey => CutTrack.Actor,
        TextClip => CutTrack.Text,
        SoundCue => CutTrack.Sound,
        FadeClip => CutTrack.Fade,
        ShakeCue => CutTrack.Shake,
        MusicCue => CutTrack.Music,
        _ => throw new ArgumentException("item desconhecido", nameof(item)),
    };

    /// <summary>Itens com duração (legenda e fade); os outros são pontos.</summary>
    public static bool IsClip(object item) => item is TextClip or FadeClip;

    public static float Start(object item) => item switch
    {
        CameraKey k => k.Time,
        ActorKey k => k.Time,
        SoundCue k => k.Time,
        ShakeCue k => k.Time,
        MusicCue k => k.Time,
        TextClip t => t.Start,
        FadeClip f => f.Start,
        _ => 0,
    };

    public static float End(object item) => item switch
    {
        TextClip t => t.End,
        FadeClip f => f.End,
        _ => Start(item),
    };

    private static void SetSpan(object item, float start, float end)
    {
        switch (item)
        {
            case CameraKey k: k.Time = start; break;
            case ActorKey k: k.Time = start; break;
            case SoundCue k: k.Time = start; break;
            case ShakeCue k: k.Time = start; break;
            case MusicCue k: k.Time = start; break;
            case TextClip t: t.Start = start; t.End = end; break;
            case FadeClip f: f.Start = start; f.End = end; break;
        }
    }

    private static object CloneItem(object item) => item switch
    {
        CameraKey k => k.Clone(),
        ActorKey k => k.Clone(),
        SoundCue k => k.Clone(),
        ShakeCue k => k.Clone(),
        MusicCue k => k.Clone(),
        TextClip t => t.Clone(),
        FadeClip f => f.Clone(),
        _ => throw new ArgumentException("item desconhecido", nameof(item)),
    };

    private static void AddItem(CutsceneDef c, object item)
    {
        switch (item)
        {
            case CameraKey k: c.Camera.Add(k); break;
            case ActorKey k: c.Actor.Add(k); break;
            case SoundCue k: c.Sounds.Add(k); break;
            case ShakeCue k: c.Shakes.Add(k); break;
            case MusicCue k: c.Music.Add(k); break;
            case TextClip t: c.Texts.Add(t); break;
            case FadeClip f: c.Fades.Add(f); break;
        }
    }

    private static bool RemoveItem(CutsceneDef c, object item) => item switch
    {
        CameraKey k => c.Camera.Remove(k),
        ActorKey k => c.Actor.Remove(k),
        SoundCue k => c.Sounds.Remove(k),
        ShakeCue k => c.Shakes.Remove(k),
        MusicCue k => c.Music.Remove(k),
        TextClip t => c.Texts.Remove(t),
        FadeClip f => c.Fades.Remove(f),
        _ => false,
    };

    // ------------------------------------------------------------------ seleção

    public void Select(object? item, bool add = false)
    {
        if (!add) _selection.Clear();
        if (item != null)
        {
            if (add && _selection.Contains(item)) _selection.Remove(item);
            else if (!_selection.Contains(item)) _selection.Add(item);
        }
        Changed?.Invoke();
    }

    public void SelectAll()
    {
        _selection.Clear();
        if (Current is { } c) _selection.AddRange(AllItems(c).Select(x => x.Item));
        Changed?.Invoke();
    }

    /// <summary>Os itens que encostam no intervalo [t0, t1] nas trilhas dadas (seleção por caixa).</summary>
    public void SelectRange(float t0, float t1, IEnumerable<CutTrack> tracks, bool add)
    {
        if (!add) _selection.Clear();
        if (Current is { } c)
        {
            (float a, float b) = t0 <= t1 ? (t0, t1) : (t1, t0);
            var set = tracks.ToHashSet();
            foreach (var (tr, it) in AllItems(c))
            {
                if (set.Contains(tr) && End(it) >= a && Start(it) <= b && !_selection.Contains(it)) _selection.Add(it);
            }
        }
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ encaixe

    /// <summary>O tempo t encaixado: na agulha, no 0/fim, nas bordas dos outros itens (menos os ignorados) ou no quadro.</summary>
    public float Snap(float t, IReadOnlyCollection<object>? ignore = null)
    {
        if (Current is not { } c) return t;
        t = Math.Clamp(t, 0, c.Duration);
        if (!SnapEnabled) return t;
        return SnapEdge(t, ignore) ?? Math.Clamp(MathF.Round(t / Frame) * Frame, 0, c.Duration);
    }

    /// <summary>A borda mais perto de t (agulha, 0, fim, outros itens) dentro da distância de encaixe, ou null.</summary>
    private float? SnapEdge(float t, IReadOnlyCollection<object>? ignore)
    {
        if (Current is not { } c || !SnapEnabled) return null;
        float best = t, bestD = SnapDistance;
        void Try(float e)
        {
            float d = MathF.Abs(e - t);
            if (d < bestD)
            {
                bestD = d;
                best = e;
            }
        }
        Try(0);
        Try(c.Duration);
        Try(Playhead);
        foreach (var (_, it) in AllItems(c))
        {
            if (ignore != null && ignore.Contains(it)) continue;
            Try(Start(it));
            Try(End(it));
        }
        return bestD < SnapDistance ? best : null;
    }

    // ------------------------------------------------------------------ arrastar (uma ação de desfazer)

    /// <summary>Começa a mover a seleção (o arrasto vai e volta sem encher o desfazer; EndDrag grava uma vez).</summary>
    public bool BeginDrag()
    {
        if (Current == null || _selection.Count == 0) return false;
        _dragSnapshot = Snapshot();
        _dragStart = _selection.Select(x => (x, Start(x), End(x))).ToList();
        return true;
    }

    /// <summary>Move a seleção dt segundos a partir de onde estava no BeginDrag (sem sair da cena; o 1º item encaixa).</summary>
    public void DragMove(float dt)
    {
        if (Current is not { } c || _dragStart == null || _dragStart.Count == 0) return;
        float minStart = _dragStart.Min(x => x.Start), maxEnd = _dragStart.Max(x => x.End);
        dt = Math.Clamp(dt, -minStart, c.Duration - maxEnd);
        // encaixe: o começo ou o fim do item principal (o 1º da seleção) gruda na borda mais perto; sem borda perto,
        // o começo cai no quadro (1/60 s). Os outros andam junto.
        var lead = _dragStart[0];
        if (SnapEnabled)
        {
            float? es = SnapEdge(lead.Start + dt, _selection), ee = SnapEdge(lead.End + dt, _selection);
            float? ds = es - (lead.Start + dt), de = ee - (lead.End + dt);
            if (ds != null && (de == null || MathF.Abs(ds.Value) <= MathF.Abs(de.Value))) dt += ds.Value;
            else if (de != null) dt += de.Value;
            else dt = MathF.Round((lead.Start + dt) / Frame) * Frame - lead.Start;
            dt = Math.Clamp(dt, -minStart, c.Duration - maxEnd);
        }
        foreach (var (item, s, e) in _dragStart) SetSpan(item, s + dt, e + dt);
        Changed?.Invoke();
    }

    /// <summary>Apara a ponta de um clipe (legenda/fade) a partir do BeginDrag: start = true mexe no começo.</summary>
    public void DragTrim(object clip, bool start, float t)
    {
        if (Current == null || _dragStart == null || !IsClip(clip)) return;
        var orig = _dragStart.FirstOrDefault(x => ReferenceEquals(x.Item, clip));
        if (orig.Item == null) return;
        t = Snap(t, [clip]);
        if (start) SetSpan(clip, Math.Min(t, orig.End - MinClip), orig.End);
        else SetSpan(clip, orig.Start, Math.Max(t, orig.Start + MinClip));
        Changed?.Invoke();
    }

    public bool EndDrag(bool cancel = false)
    {
        if (_dragSnapshot == null) return false;
        bool moved = _dragStart!.Any(x => MathF.Abs(Start(x.Item) - x.Start) > 1e-5f || MathF.Abs(End(x.Item) - x.End) > 1e-5f);
        if (cancel)
        {
            foreach (var (item, s, e) in _dragStart!) SetSpan(item, s, e);
            moved = false;
        }
        if (moved)
        {
            Push(_dragSnapshot);
            Current?.Sort();
            Dirty = true;
        }
        _dragSnapshot = null;
        _dragStart = null;
        Changed?.Invoke();
        return moved;
    }

    /// <summary>Move a seleção dt (pelo teclado ou pelo inspetor), numa ação só.</summary>
    public bool Nudge(float dt)
    {
        if (!BeginDrag()) return false;
        bool snap = SnapEnabled;
        SnapEnabled = false;
        DragMove(dt);
        SnapEnabled = snap;
        return EndDrag();
    }

    // ------------------------------------------------------------------ edição

    /// <summary>Corta na agulha: a legenda/fade selecionado (ou o que está sob a agulha) vira dois; na trilha de câmera ou
    /// do jogador, acrescenta um ponto-chave com a pose daquele instante.</summary>
    public string? SplitAtPlayhead(CutTrack? track = null)
    {
        if (Current is not { } c) return "abra uma cena";
        float t = Playhead;
        object? target = _selection.FirstOrDefault(x => IsClip(x) && Start(x) < t - 1e-4f && End(x) > t + 1e-4f);
        if (target == null && track is CutTrack.Text) target = c.Texts.FirstOrDefault(x => x.Start < t - 1e-4f && x.End > t + 1e-4f);
        if (target == null && track is CutTrack.Fade) target = c.Fades.FirstOrDefault(x => x.Start < t - 1e-4f && x.End > t + 1e-4f);
        if (target is TextClip text)
        {
            if (t - text.Start < MinClip || text.End - t < MinClip) return "perto demais da ponta";
            if (c.Texts.Count >= CutsceneDef.MaxTexts) return $"no máximo {CutsceneDef.MaxTexts} legendas";
            TextClip right = text.Clone();
            Do(() =>
            {
                text.End = t;
                right.Start = t;
                c.Texts.Add(right);
            });
            Select(right);
            return null;
        }
        if (target is FadeClip)
        {
            return "o fade não se corta (mude o começo ou o fim dele)";
        }
        CutTrack tr = track ?? (_selection.Count > 0 ? TrackOf(_selection[0]) : CutTrack.Camera);
        if (tr == CutTrack.Camera)
        {
            if (c.Camera.Count >= CutsceneDef.MaxKeys) return $"no máximo {CutsceneDef.MaxKeys} pontos-chave";
            var (pos, yaw, pitch) = CutsceneMath.CameraAt(c, t);
            return SetCameraKey(pos, yaw, pitch) != null ? null : "não deu para pôr o ponto-chave";
        }
        if (tr == CutTrack.Actor)
        {
            if (c.Actor.Count >= CutsceneDef.MaxKeys) return $"no máximo {CutsceneDef.MaxKeys} pontos-chave";
            var a = CutsceneMath.ActorAt(c, t);
            return SetActorKey(a?.Position ?? Vector3.Zero, a?.Yaw ?? 0, a?.Clip ?? "parado") != null ? null : "não deu";
        }
        return "selecione uma legenda sob a agulha (ou a trilha de câmera/jogador)";
    }

    /// <summary>Duplica a seleção logo depois dela (o espaço que ela ocupa), sem sair da cena.</summary>
    public string? DuplicateSelection()
    {
        if (Current is not { } c || _selection.Count == 0) return "selecione algo";
        float s0 = _selection.Min(Start), e0 = _selection.Max(End);
        float shift = Math.Max(e0 - s0, Frame * 6);
        if (e0 + shift > c.Duration) shift = c.Duration - e0;
        if (shift <= 0) return "não cabe depois (aumente a duração)";
        var copies = _selection.Select(x => CloneItem(x)).ToList();
        if (Overflow(c, copies) is { } why) return why;
        Do(() =>
        {
            foreach (object it in copies)
            {
                SetSpan(it, Start(it) + shift, End(it) + shift);
                AddItem(c, it);
            }
        });
        _selection.Clear();
        _selection.AddRange(copies);
        Changed?.Invoke();
        return null;
    }

    public bool CopySelection()
    {
        if (_selection.Count == 0) return false;
        float s0 = _selection.Min(Start);
        _clipboard = _selection.Select(x => (TrackOf(x), CloneItem(x), Start(x) - s0)).ToList();
        return true;
    }

    public string? CutSelection()
    {
        if (!CopySelection()) return "selecione algo";
        return DeleteSelection() ? null : "nada apagado";
    }

    /// <summary>Cola o que foi copiado na agulha (o 1º item copiado começa nela); o que passar do fim encosta no fim.</summary>
    public string? Paste()
    {
        if (Current is not { } c || _clipboard.Count == 0) return "nada copiado";
        var items = _clipboard.Select(x => (Item: CloneItem(x.Item), x.Offset)).ToList();
        if (Overflow(c, items.Select(x => x.Item).ToList()) is { } why) return why;
        Do(() =>
        {
            foreach (var (it, off) in items)
            {
                float len = End(it) - Start(it);
                float s = Math.Clamp(Playhead + off, 0, Math.Max(0, c.Duration - len));
                SetSpan(it, s, s + len);
                AddItem(c, it);
            }
        });
        _selection.Clear();
        _selection.AddRange(items.Select(x => x.Item));
        Changed?.Invoke();
        return null;
    }

    public bool DeleteSelection()
    {
        if (Current is not { } c || _selection.Count == 0) return false;
        var items = _selection.ToList();
        Do(() =>
        {
            foreach (object it in items) RemoveItem(c, it);
        });
        _selection.Clear();
        Changed?.Invoke();
        return true;
    }

    private static string? Overflow(CutsceneDef c, IReadOnlyCollection<object> add)
    {
        if (c.Camera.Count + add.Count(x => x is CameraKey) > CutsceneDef.MaxKeys || c.Actor.Count + add.Count(x => x is ActorKey) > CutsceneDef.MaxKeys) return $"no máximo {CutsceneDef.MaxKeys} pontos-chave por trilha";
        if (c.Texts.Count + add.Count(x => x is TextClip) > CutsceneDef.MaxTexts) return $"no máximo {CutsceneDef.MaxTexts} legendas";
        if (c.Sounds.Count + add.Count(x => x is SoundCue) > CutsceneDef.MaxSounds) return $"no máximo {CutsceneDef.MaxSounds} sons";
        if (c.Fades.Count + add.Count(x => x is FadeClip) > CutsceneDef.MaxFades) return $"no máximo {CutsceneDef.MaxFades} fades";
        if (c.Shakes.Count + add.Count(x => x is ShakeCue) > CutsceneDef.MaxShakes) return $"no máximo {CutsceneDef.MaxShakes} tremores";
        if (c.Music.Count + add.Count(x => x is MusicCue) > CutsceneDef.MaxMusic) return $"no máximo {CutsceneDef.MaxMusic} mudanças no volume da música";
        return null;
    }

    // ------------------------------------------------------------------ acrescentar na agulha

    /// <summary>Ponto-chave de câmera na agulha (troca o que já estiver no mesmo quadro).</summary>
    public CameraKey? SetCameraKey(Vector3 pos, float yaw, float pitch)
    {
        if (Current is not { } c) return null;
        float t = Playhead;
        CameraKey? same = c.Camera.FirstOrDefault(k => MathF.Abs(k.Time - t) < Frame / 2);
        if (same == null && c.Camera.Count >= CutsceneDef.MaxKeys) return null;
        CameraKey key = same ?? new CameraKey { Time = t, Ease = CutsceneEase.Suave };
        Do(() =>
        {
            key.Position = [Round(pos.X), Round(pos.Y), Round(pos.Z)];
            key.Yaw = Round(yaw, 10);
            key.Pitch = Round(pitch, 10);
            if (same == null) c.Camera.Add(key);
        });
        Select(key);
        return key;
    }

    public ActorKey? SetActorKey(Vector3 pos, float yaw, string clip)
    {
        if (Current is not { } c) return null;
        float t = Playhead;
        ActorKey? same = c.Actor.FirstOrDefault(k => MathF.Abs(k.Time - t) < Frame / 2);
        if (same == null && c.Actor.Count >= CutsceneDef.MaxKeys) return null;
        ActorKey key = same ?? new ActorKey { Time = t };
        Do(() =>
        {
            key.Position = [Round(pos.X), Round(pos.Y), Round(pos.Z)];
            key.Yaw = Round(yaw, 10);
            key.Clip = CutsceneDef.Clips.Contains(clip) ? clip : "parado";
            if (same == null) c.Actor.Add(key);
        });
        Select(key);
        return key;
    }

    public TextClip? AddText(string line, float length = 2)
    {
        if (Current is not { } c || c.Texts.Count >= CutsceneDef.MaxTexts) return null;
        float s = Math.Min(Playhead, Math.Max(0, c.Duration - MinClip));
        var t = new TextClip { Start = s, End = Math.Min(c.Duration, s + length), Lines = [line] };
        Do(() => c.Texts.Add(t));
        Select(t);
        return t;
    }

    public SoundCue? AddSound(string sound)
    {
        if (Current is not { } c || c.Sounds.Count >= CutsceneDef.MaxSounds) return null;
        var s = new SoundCue { Time = Playhead, Sound = sound };
        Do(() => c.Sounds.Add(s));
        Select(s);
        return s;
    }

    /// <summary>Tremor da câmera na agulha (força 0..1 de trauma; 0,5 = meio golpe).</summary>
    public ShakeCue? AddShake(float amount = 0.5f)
    {
        if (Current is not { } c || c.Shakes.Count >= CutsceneDef.MaxShakes) return null;
        var k = new ShakeCue { Time = Playhead, Amount = Math.Clamp(float.IsFinite(amount) ? amount : 0.5f, 0.01f, 1f) };
        Do(() => c.Shakes.Add(k));
        Select(k);
        return k;
    }

    /// <summary>DT-333: o volume da música na agulha (% do volume de agora; 100 = volta ao normal).</summary>
    public MusicCue? AddMusic(int volume = 40)
    {
        if (Current is not { } c || c.Music.Count >= CutsceneDef.MaxMusic) return null;
        var k = new MusicCue { Time = Playhead, Volume = Math.Clamp(volume, 0, 100) };
        Do(() => c.Music.Add(k));
        Select(k);
        return k;
    }

    public FadeClip? AddFade(FadeKind kind, float length = 1)
    {
        if (Current is not { } c || c.Fades.Count >= CutsceneDef.MaxFades) return null;
        float s = Math.Min(Playhead, Math.Max(0, c.Duration - MinClip));
        var f = new FadeClip { Start = s, End = Math.Min(c.Duration, s + length), Kind = kind };
        Do(() => c.Fades.Add(f));
        Select(f);
        return f;
    }

    /// <summary>Muda a cena ou um item (pelo inspetor) numa ação de desfazer; recusa e volta se ficar inválida.</summary>
    public string? Change(Action change, Func<string?>? check = null)
    {
        if (Current == null) return "abra uma cena";
        string before = Snapshot();
        var sel = SelectionPath();
        change();
        if (check?.Invoke() is { } why)
        {
            Restore(before, sel);
            return why;
        }
        Push(before);
        Current?.Sort();
        Dirty = true;
        Changed?.Invoke();
        return null;
    }

    /// <summary>Muda a duração; os itens que passariam do fim encostam nele (legendas/fades encurtam).</summary>
    public string? SetDuration(float d)
    {
        if (!float.IsFinite(d) || d < 0.5f || d > CutsceneDef.MaxDuration) return $"duração de 0,5 a {CutsceneDef.MaxDuration} s";
        CutsceneDef c = Current!;
        return Change(() =>
        {
            c.Duration = d;
            foreach (var (_, it) in AllItems(c).ToList())
            {
                float s = Math.Min(Start(it), IsClip(it) ? d - MinClip : d), e = Math.Min(End(it), d);
                SetSpan(it, s, Math.Max(e, IsClip(it) ? s + MinClip : s));
            }
            Playhead = Math.Min(Playhead, d);
        });
    }

    // ------------------------------------------------------------------ desfazer

    private string Snapshot() => File.ToJson();

    private void Do(Action change)
    {
        Push(Snapshot());
        change();
        Current?.Sort();
        Dirty = true;
        Changed?.Invoke();
    }

    private void Push(string snapshot)
    {
        _undo.Add(snapshot);
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
    }

    public bool Undo() => Swap(_undo, _redo);

    public bool Redo() => Swap(_redo, _undo);

    private bool Swap(List<string> from, List<string> to)
    {
        if (from.Count == 0) return false;
        var sel = SelectionPath();
        to.Add(Snapshot());
        string s = from[^1];
        from.RemoveAt(from.Count - 1);
        Restore(s, sel);
        Dirty = true;
        Changed?.Invoke();
        return true;
    }

    // a seleção sobrevive ao desfazer pela posição (trilha, índice), já que os objetos são recriados
    private List<(CutTrack, int)> SelectionPath()
    {
        if (Current is not { } c) return [];
        return _selection.Select(x => (TrackOf(x), AllItems(c).Where(i => i.Track == TrackOf(x)).Select(i => i.Item).ToList().IndexOf(x))).ToList();
    }

    private void Restore(string snapshot, List<(CutTrack Track, int Index)> sel)
    {
        int idx = CurrentIndex;
        File = CutscenesFile.FromJson(snapshot);
        CurrentIndex = idx < File.Cutscenes.Count ? idx : File.Cutscenes.Count - 1;
        _selection.Clear();
        if (Current is { } c)
        {
            foreach (var (tr, i) in sel)
            {
                var list = AllItems(c).Where(x => x.Track == tr).Select(x => x.Item).ToList();
                if (i >= 0 && i < list.Count) _selection.Add(list[i]);
            }
            Playhead = Math.Min(Playhead, c.Duration);
        }
    }

    /// <summary>Troca o arquivo inteiro (abrir outro projeto, recarregar do disco): zera desfazer e seleção.</summary>
    public void Reset(CutscenesFile file)
    {
        File = file;
        _undo.Clear();
        _redo.Clear();
        _selection.Clear();
        CurrentIndex = file.Cutscenes.Count > 0 ? 0 : -1;
        Playhead = 0;
        Dirty = false;
        Changed?.Invoke();
    }

    private static float Round(float v, float scale = 1000) => MathF.Round(v * scale) / scale;
}
