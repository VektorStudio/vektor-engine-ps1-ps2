using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Uma chave na folha de chaves: a peça e o quadro.</summary>
public sealed record KeyRef(string Part, int Frame);

/// <summary>Uma chave copiada: a peça, o quadro contado da primeira chave copiada e a chave.</summary>
public sealed record CopiedKey(string Part, int Offset, Keyframe Key);

/// <summary>
/// A folha de chaves (o Dope Sheet do Blender; item 6 das ferramentas estilo Blender, 04/11/2026): mover, apagar,
/// copiar e colar várias chaves de uma vez, a suavização (<see cref="KeyEase"/>) e o ciclo espelhado do andar (a
/// primeira metade do laço vira a segunda com o lado esquerdo no direito). Tudo devolve um clipe novo (o desfazer
/// guarda o antigo). No console não custa nada: o .CHR guarda a pose de cada quadro já calculada.
/// </summary>
public static class ClipEditing
{
    /// <summary>As chaves que existem entre as pedidas (as que não existem são ignoradas).</summary>
    public static List<KeyRef> Existing(AnimationClip clip, IEnumerable<KeyRef> refs) =>
        [.. refs.Distinct().Where(r => clip.Tracks.TryGetValue(r.Part, out var k) && k.Any(x => x.Frame == r.Frame))];

    /// <summary>Todas as chaves do clipe.</summary>
    public static List<KeyRef> All(AnimationClip clip) =>
        [.. clip.Tracks.SelectMany(kv => kv.Value.Select(k => new KeyRef(kv.Key, k.Frame)))];

    /// <summary>
    /// Move as chaves <paramref name="delta"/> quadros. O movimento é limitado para nenhuma sair do clipe; uma chave que
    /// cai em cima de outra da mesma peça (não movida) a substitui, como no Blender. Devolve o clipe e as chaves no
    /// lugar novo.
    /// </summary>
    public static (AnimationClip Clip, List<KeyRef> Moved) Move(AnimationClip clip, IEnumerable<KeyRef> refs, int delta)
    {
        List<KeyRef> sel = Existing(clip, refs);
        if (sel.Count == 0 || delta == 0) return (clip, sel);
        int min = sel.Min(r => r.Frame), max = sel.Max(r => r.Frame);
        delta = Math.Clamp(delta, -min, clip.FrameCount - 1 - max);
        if (delta == 0) return (clip, sel);
        var tracks = clip.Tracks.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.Ordinal);
        var moved = new List<KeyRef>();
        foreach (var grupo in sel.GroupBy(r => r.Part))
        {
            List<Keyframe> keys = tracks[grupo.Key];
            var frames = grupo.Select(r => r.Frame).ToHashSet();
            List<Keyframe> indo = [.. keys.Where(k => frames.Contains(k.Frame)).Select(k => k with { Frame = k.Frame + delta })];
            var destino = indo.Select(k => k.Frame).ToHashSet();
            keys = [.. keys.Where(k => !frames.Contains(k.Frame) && !destino.Contains(k.Frame)), .. indo];
            tracks[grupo.Key] = keys;
            moved.AddRange(indo.Select(k => new KeyRef(grupo.Key, k.Frame)));
        }
        return (Rebuild(clip, tracks), moved);
    }

    /// <summary>Apaga as chaves. Uma peça que fica sem chave nenhuma sai do clipe (fica na pose de agora).</summary>
    public static AnimationClip Delete(AnimationClip clip, IEnumerable<KeyRef> refs)
    {
        var porPeca = Existing(clip, refs).GroupBy(r => r.Part).ToDictionary(g => g.Key, g => g.Select(r => r.Frame).ToHashSet(), StringComparer.Ordinal);
        if (porPeca.Count == 0) return clip;
        var tracks = clip.Tracks.ToDictionary(
            kv => kv.Key,
            kv => porPeca.TryGetValue(kv.Key, out var f) ? kv.Value.Where(k => !f.Contains(k.Frame)).ToList() : kv.Value.ToList(),
            StringComparer.Ordinal);
        return Rebuild(clip, tracks);
    }

    /// <summary>Copia as chaves (o quadro de cada uma contado a partir da primeira).</summary>
    public static List<CopiedKey> Copy(AnimationClip clip, IEnumerable<KeyRef> refs)
    {
        List<KeyRef> sel = Existing(clip, refs);
        if (sel.Count == 0) return [];
        int min = sel.Min(r => r.Frame);
        return [.. sel.Select(r => new CopiedKey(r.Part, r.Frame - min, clip.Tracks[r.Part].First(k => k.Frame == r.Frame)))];
    }

    /// <summary>
    /// Cola as chaves a partir do quadro (a primeira cai nele). As que passariam do fim do clipe ficam de fora. Devolve o
    /// clipe e as chaves coladas.
    /// </summary>
    public static (AnimationClip Clip, List<KeyRef> Pasted) Paste(AnimationClip clip, IEnumerable<CopiedKey> keys, int frame)
    {
        AnimationClip c = clip;
        var pasted = new List<KeyRef>();
        foreach (CopiedKey k in keys)
        {
            int f = frame + k.Offset;
            if (f < 0 || f >= clip.FrameCount) continue;
            c = c.WithKey(k.Part, k.Key with { Frame = f });
            pasted.Add(new KeyRef(k.Part, f));
        }
        return (c, pasted);
    }

    /// <summary>Troca a suavização das chaves (vale do trecho que começa nela até a próxima chave).</summary>
    public static AnimationClip SetEase(AnimationClip clip, IEnumerable<KeyRef> refs, KeyEase ease)
    {
        var porPeca = Existing(clip, refs).GroupBy(r => r.Part).ToDictionary(g => g.Key, g => g.Select(r => r.Frame).ToHashSet(), StringComparer.Ordinal);
        if (porPeca.Count == 0) return clip;
        var tracks = clip.Tracks.ToDictionary(
            kv => kv.Key,
            kv => porPeca.TryGetValue(kv.Key, out var f) ? kv.Value.Select(k => f.Contains(k.Frame) ? k with { Ease = ease } : k).ToList() : kv.Value.ToList(),
            StringComparer.Ordinal);
        return Rebuild(clip, tracks);
    }

    /// <summary>
    /// O ciclo espelhado (o andar pela metade): as chaves da primeira metade do clipe (quadros 0 até N/2 − 1) são
    /// copiadas para a segunda metade (+N/2) com o lado trocado: a pose da perna esquerda vai para a direita e vice-versa;
    /// a peça do meio espelha nela mesma (o X da posição troca de sinal, os giros em Y e Z também). As chaves que já
    /// estavam na segunda metade saem. O clipe fica em laço. Precisa de duração par.
    /// </summary>
    public static AnimationClip MirrorCycle(AnimationClip clip)
    {
        if (clip.FrameCount < 2 || clip.FrameCount % 2 != 0) throw new ArgumentException("O ciclo espelhado precisa de uma duração par (o meio do ciclo é N/2).");
        int half = clip.FrameCount / 2;
        var tracks = clip.Tracks.ToDictionary(kv => kv.Key, kv => kv.Value.Where(k => k.Frame < half).ToList(), StringComparer.Ordinal);
        foreach (var (part, keys) in clip.Tracks)
        {
            string destino = CharacterPose.MirrorName(part) is { } outro && clip.Tracks.ContainsKey(outro) ? outro : part;
            if (!tracks.TryGetValue(destino, out var lista)) tracks[destino] = lista = [];
            foreach (Keyframe k in keys.Where(k => k.Frame < half))
            {
                lista.Add(new Keyframe(k.Frame + half, new Vector3(-k.Position.X, k.Position.Y, k.Position.Z),
                    new Vector3(k.RotationDegrees.X, SceneDocument.WrapDegrees(-k.RotationDegrees.Y), SceneDocument.WrapDegrees(-k.RotationDegrees.Z)), k.Ease));
            }
        }
        return new AnimationClip(clip.Name, clip.FrameCount, true, tracks.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Keyframe>)kv.Value, StringComparer.Ordinal));
    }

    private static AnimationClip Rebuild(AnimationClip clip, Dictionary<string, List<Keyframe>> tracks) =>
        new(clip.Name, clip.FrameCount, clip.Loop, tracks.Where(kv => kv.Value.Count > 0).ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Keyframe>)kv.Value, StringComparer.Ordinal));
}
