using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Video.Editing;

/// <summary>
/// As operações do editor de vídeo (sem interface, para os testes e a aba): pedaços na linha do tempo, selecionar,
/// mover e aparar com ímã, dividir no cursor, copiar/colar, apagar, faixas, legendas de um .srt e desfazer/refazer
/// (cópias da edição em JSON).
/// </summary>
public sealed partial class VideoEditEditor
{
    private readonly List<string> _undo = [], _redo = [];
    private EditClip? _clipboard;
    private EditTrackKind _clipboardKind;
    private string? _dragStart;

    public VideoEdit Edit { get; private set; } = VideoEdit.New("EDICAO", "Nova edição");

    /// <summary>Faixa e pedaço selecionados (-1 = nada).</summary>
    public int Track { get; private set; } = -1;

    public int Clip { get; private set; } = -1;

    public double Playhead { get; set; }

    public bool Dirty { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public event Action? Changed;

    /// <summary>Distância do ímã (s): começo/fim de outros pedaços, o cursor e o zero.</summary>
    public double SnapDistance { get; set; } = 0.1;

    public EditClip? Selected => Track >= 0 && Track < Edit.Tracks.Count && Clip >= 0 && Clip < Edit.Tracks[Track].Clips.Count ? Edit.Tracks[Track].Clips[Clip] : null;

    public EditTrack? SelectedTrack => Track >= 0 && Track < Edit.Tracks.Count ? Edit.Tracks[Track] : null;

    public void Open(VideoEdit e)
    {
        Edit = e;
        _undo.Clear();
        _redo.Clear();
        Track = Clip = -1;
        Playhead = 0;
        Dirty = false;
        Changed?.Invoke();
    }

    public void MarkSaved() => Dirty = false;

    private void Snapshot()
    {
        _undo.Add(Edit.ToJson());
        if (_undo.Count > 200) _undo.RemoveAt(0);
        _redo.Clear();
        Dirty = true;
    }

    private void Done() => Changed?.Invoke();

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _redo.Add(Edit.ToJson());
        Edit = VideoEdit.FromJson(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        FixSelection();
        Dirty = true;
        Done();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        _undo.Add(Edit.ToJson());
        Edit = VideoEdit.FromJson(_redo[^1]);
        _redo.RemoveAt(_redo.Count - 1);
        FixSelection();
        Dirty = true;
        Done();
        return true;
    }

    private void FixSelection()
    {
        if (SelectedTrack == null) Track = -1;
        if (Selected == null) Clip = -1;
    }

    public void Select(int track, int clip)
    {
        Track = track;
        Clip = clip;
        FixSelection();
        Done();
    }

    /// <summary>O pedaço sob o tempo t na faixa (o de cima se houver dois), ou -1.</summary>
    public int ClipAt(int track, double t)
    {
        if (track < 0 || track >= Edit.Tracks.Count) return -1;
        List<EditClip> clips = Edit.Tracks[track].Clips;
        for (int i = clips.Count - 1; i >= 0; i--)
        {
            if (t >= clips[i].Start && t < clips[i].End) return i;
        }
        return -1;
    }

    /// <summary>Gruda t num ponto próximo (começo/fim dos outros pedaços, cursor, zero).</summary>
    public double Snap(double t, EditClip? ignore = null)
    {
        double best = t, dist = SnapDistance;
        IEnumerable<double> points = Edit.Tracks.SelectMany(tr => tr.Clips).Where(c => !ReferenceEquals(c, ignore)).SelectMany(c => new[] { c.Start, c.End }).Append(Playhead).Append(0);
        foreach (double p in points)
        {
            if (Math.Abs(p - t) < dist)
            {
                dist = Math.Abs(p - t);
                best = p;
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ faixas e pedaços

    public int AddTrack(EditTrackKind kind)
    {
        Snapshot();
        int i = AddTrackNoUndo(kind);
        Done();
        return i;
    }

    private int AddTrackNoUndo(EditTrackKind kind)
    {
        int n = Edit.Tracks.Count(t => t.Kind == kind) + 1;
        string name = kind switch
        {
            EditTrackKind.Video => "Vídeo",
            EditTrackKind.Imagem => "Imagem",
            EditTrackKind.Audio => "Som",
            EditTrackKind.Legenda => "Legenda",
            _ => "Título",
        } + " " + n.ToString(CultureInfo.InvariantCulture);
        Edit.Tracks.Add(new EditTrack { Kind = kind, Name = name });
        Track = Edit.Tracks.Count - 1;
        Clip = -1;
        return Track;
    }

    public bool RemoveTrack(int track)
    {
        if (track < 0 || track >= Edit.Tracks.Count) return false;
        Snapshot();
        Edit.Tracks.RemoveAt(track);
        Track = Clip = -1;
        Done();
        return true;
    }

    public bool MoveTrack(int track, int delta)
    {
        int to = track + delta;
        if (track < 0 || track >= Edit.Tracks.Count || to < 0 || to >= Edit.Tracks.Count) return false;
        Snapshot();
        (Edit.Tracks[track], Edit.Tracks[to]) = (Edit.Tracks[to], Edit.Tracks[track]);
        Track = to;
        Done();
        return true;
    }

    public bool SetMuted(int track, bool muted)
    {
        if (track < 0 || track >= Edit.Tracks.Count) return false;
        Snapshot();
        Edit.Tracks[track].Muted = muted;
        Done();
        return true;
    }

    /// <summary>A 1ª faixa do tipo (cria uma se não houver).</summary>
    public int TrackOf(EditTrackKind kind)
    {
        int i = Edit.Tracks.FindIndex(t => t.Kind == kind);
        return i >= 0 ? i : AddTrack(kind);
    }

    /// <summary>Põe um pedaço na faixa, no tempo dado (ou no fim da faixa), e seleciona.</summary>
    public int AddClip(int track, EditClip clip, double? at = null)
    {
        if (track < 0 || track >= Edit.Tracks.Count) return -1;
        Snapshot();
        List<EditClip> clips = Edit.Tracks[track].Clips;
        clip.Start = Math.Max(0, at ?? (clips.Count > 0 ? clips.Max(c => c.End) : 0));
        clips.Add(clip);
        Sort(track);
        Track = track;
        Clip = clips.IndexOf(clip);
        Done();
        return Clip;
    }

    /// <summary>Um arquivo do projeto na faixa certa pelo tipo (vídeo, imagem/GIF, som), no cursor; a duração vem de fora (ffprobe) ou o padrão.</summary>
    public int AddMedia(string relPath, double? duration = null)
    {
        if (VideoEdit.KindOf(relPath) is not { } kind) return -1;
        int track = Track >= 0 && Edit.Tracks[Track].Kind == kind ? Track : TrackOf(kind);
        return AddClip(track, new EditClip { Source = relPath, Duration = duration is > 0 ? duration.Value : kind == EditTrackKind.Imagem ? 3 : 5 }, Playhead);
    }

    public int AddText(EditTrackKind kind, string text, double duration = 3)
    {
        int track = Track >= 0 && Edit.Tracks[Track].Kind == kind ? Track : TrackOf(kind);
        return AddClip(track, new EditClip { Text = text, Duration = duration, Y = kind == EditTrackKind.Titulo ? 100 : 0 }, Playhead);
    }

    private void Sort(int track)
    {
        EditClip? sel = Track == track ? Selected : null;
        Edit.Tracks[track].Clips.Sort((a, b) => a.Start.CompareTo(b.Start));
        if (sel != null) Clip = Edit.Tracks[track].Clips.IndexOf(sel);
    }

    /// <summary>Muda campos do pedaço selecionado (uma entrada no desfazer).</summary>
    public bool Change(Action<EditClip> change)
    {
        if (Selected is not { } c) return false;
        Snapshot();
        change(c);
        c.Duration = Math.Max(1.0 / Edit.Fps, c.Duration);
        c.Start = Math.Max(0, c.Start);
        c.In = Math.Max(0, c.In);
        Sort(Track);
        Done();
        return true;
    }

    /// <summary>Muda a edição inteira (tamanho, quadros por segundo, som...).</summary>
    public void ChangeEdit(Action<VideoEdit> change)
    {
        Snapshot();
        change(Edit);
        Done();
    }

    public bool DeleteSelected()
    {
        if (Selected == null) return false;
        Snapshot();
        Edit.Tracks[Track].Clips.RemoveAt(Clip);
        Clip = -1;
        Done();
        return true;
    }

    /// <summary>Divide o pedaço selecionado no cursor: a 2ª parte começa no cursor e corta a origem no mesmo ponto.</summary>
    public bool SplitAtPlayhead()
    {
        if (Selected is not { } c || Playhead <= c.Start + 1e-6 || Playhead >= c.End - 1e-6) return false;
        Snapshot();
        double cut = Playhead - c.Start;
        EditClip second = c.Clone();
        second.Start = Playhead;
        second.In = c.In + cut;
        second.Duration = c.Duration - cut;
        second.FadeIn = 0;
        c.Duration = cut;
        c.FadeOut = 0;
        Edit.Tracks[Track].Clips.Add(second);
        Sort(Track);
        Clip = Edit.Tracks[Track].Clips.IndexOf(second);
        Done();
        return true;
    }

    public bool Copy()
    {
        if (Selected is not { } c) return false;
        _clipboard = c.Clone();
        _clipboardKind = Edit.Tracks[Track].Kind;
        return true;
    }

    public bool Cut() => Copy() && DeleteSelected();

    /// <summary>Cola no cursor, na faixa selecionada se for do mesmo tipo (senão na 1ª do tipo).</summary>
    public bool Paste()
    {
        if (_clipboard == null) return false;
        int track = Track >= 0 && Edit.Tracks[Track].Kind == _clipboardKind ? Track : TrackOf(_clipboardKind);
        return AddClip(track, _clipboard.Clone(), Playhead) >= 0;
    }

    public bool Duplicate()
    {
        if (Selected is not { } c) return false;
        EditClip copy = c.Clone();
        return AddClip(Track, copy, c.End) >= 0;
    }

    // ------------------------------------------------------------------ arrastar (uma entrada no desfazer por arrasto)

    public void BeginDrag() => _dragStart = Edit.ToJson();

    /// <summary>Move o pedaço selecionado para start (com ímã) e, se pedido, para outra faixa do mesmo tipo.</summary>
    public void DragMove(double start, int toTrack = -1)
    {
        if (Selected is not { } c) return;
        start = Math.Max(0, start);
        double s = Snap(start, c);
        if (s == start)
        {
            double e = Snap(start + c.Duration, c); // o começo não grudou: tenta o fim
            s = e - c.Duration;
        }
        c.Start = Math.Max(0, s);
        if (toTrack >= 0 && toTrack < Edit.Tracks.Count && toTrack != Track && Edit.Tracks[toTrack].Kind == Edit.Tracks[Track].Kind)
        {
            Edit.Tracks[Track].Clips.RemoveAt(Clip);
            Edit.Tracks[toTrack].Clips.Add(c);
            Track = toTrack;
        }
        Sort(Track);
        Done();
    }

    /// <summary>Apara uma borda: left = começo (corta a origem junto), senão o fim.</summary>
    public void DragTrim(bool left, double t)
    {
        if (Selected is not { } c) return;
        double min = 1.0 / Edit.Fps;
        t = Snap(t, c);
        if (left)
        {
            double end = c.End;
            double s = Math.Clamp(t, Math.Max(0, c.Start - c.In), end - min); // não volta antes do começo da origem
            c.In += s - c.Start;
            c.Start = s;
            c.Duration = end - s;
        }
        else
        {
            c.Duration = Math.Max(min, t - c.Start);
        }
        Sort(Track);
        Done();
    }

    /// <summary>Fim do arrasto: uma entrada no desfazer; cancel (Esc) volta como estava.</summary>
    public void EndDrag(bool cancel = false)
    {
        if (cancel && _dragStart != null)
        {
            Edit = VideoEdit.FromJson(_dragStart);
            FixSelection();
        }
        else if (_dragStart != null && _dragStart != Edit.ToJson())
        {
            _undo.Add(_dragStart);
            _redo.Clear();
            Dirty = true;
        }
        _dragStart = null;
        Done();
    }

    public void Nudge(int frames)
    {
        if (Selected == null) return;
        Change(c => c.Start = Math.Max(0, c.Start + frames / (double)Edit.Fps));
    }

    // ------------------------------------------------------------------ legendas .srt

    [GeneratedRegex(@"(\d+):(\d+):(\d+)[,.](\d+)\s*-->\s*(\d+):(\d+):(\d+)[,.](\d+)")]
    private static partial Regex SrtTime();

    /// <summary>Lê um .srt (SubRip): cada bloco vira uma legenda (tempo de entrada e saída, texto com as linhas).</summary>
    public static List<EditClip> ParseSrt(string text)
    {
        var list = new List<EditClip>();
        string[] blocks = Regex.Split(text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(), @"\n\s*\n");
        foreach (string b in blocks)
        {
            string[] lines = b.Split('\n');
            int ti = Array.FindIndex(lines, l => SrtTime().IsMatch(l));
            if (ti < 0) continue;
            Match m = SrtTime().Match(lines[ti]);
            double T(int g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) * 3600 + int.Parse(m.Groups[g + 1].Value, CultureInfo.InvariantCulture) * 60 +
                               int.Parse(m.Groups[g + 2].Value, CultureInfo.InvariantCulture) + int.Parse(m.Groups[g + 3].Value.PadRight(3, '0')[..3], CultureInfo.InvariantCulture) / 1000.0;
            double s = T(1), e = T(5);
            string body = string.Join('\n', lines.Skip(ti + 1).Select(l => Regex.Replace(l.Trim(), "<[^>]+>", string.Empty)).Where(l => l.Length > 0));
            if (e > s && body.Length > 0) list.Add(new EditClip { Start = s, Duration = e - s, Text = body });
        }
        return list;
    }

    /// <summary>Põe as legendas de um .srt numa faixa de legenda nova.</summary>
    public int ImportSrt(string text)
    {
        List<EditClip> subs = ParseSrt(text);
        if (subs.Count == 0) return 0;
        Snapshot(); // a faixa nova e as legendas = uma entrada só no desfazer
        int track = AddTrackNoUndo(EditTrackKind.Legenda);
        Edit.Tracks[track].Clips.AddRange(subs);
        Sort(track);
        Done();
        return subs.Count;
    }
}
