using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// A suavização do trecho que começa numa chave e vai até a próxima (as "interpolações" e "easing" do Blender):
/// <see cref="Linear"/> (velocidade igual), <see cref="Suave"/> (sai e chega devagar: 3t² − 2t³), <see cref="Entrada"/>
/// (sai devagar: t²), <see cref="Saida"/> (chega devagar: 1 − (1 − t)²) e <see cref="Constante"/> (segura a pose até a
/// próxima chave). No console não custa nada: o .CHR guarda a pose de cada quadro já calculada.
/// </summary>
public enum KeyEase : byte
{
    Linear,
    Suave,
    Entrada,
    Saida,
    Constante,
}

/// <summary>
/// Chave de animação de uma peça: no quadro dado, posição local (metros) e rotação (graus, ordem X→Y→Z), e a
/// suavização do trecho até a próxima chave.
/// </summary>
public sealed record Keyframe(int Frame, Vector3 Position, Vector3 RotationDegrees, KeyEase Ease = KeyEase.Linear);

/// <summary>
/// Clipe de animação de um personagem de peças rígidas (cada peça é um objeto filho, como os ossos com malha
/// presa dos jogos de PS1). Trilhas por nome da peça; os valores entre as chaves são interpolados (posição linear,
/// rotação esférica). Imutável: editar devolve um clipe novo (o desfazer guarda o antigo).
/// <para>Tempo em quadros de <see cref="Fps"/> por segundo. Clipe em laço: depois da última chave volta para a
/// primeira (no quadro <see cref="FrameCount"/>). Clipe sem laço: para na última pose.</para>
/// </summary>
public sealed class AnimationClip
{
    /// <summary>Quadros por segundo das animações (a metade dos 60 Hz do vídeo NTSC, como a maioria dos jogos de PS1).</summary>
    public const int Fps = 30;

    public const int MaxFrames = 600;

    public AnimationClip(string name, int frameCount, bool loop, IReadOnlyDictionary<string, IReadOnlyList<Keyframe>>? tracks = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Clipe sem nome.", nameof(name));
        if (frameCount < 1 || frameCount > MaxFrames) throw new ArgumentOutOfRangeException(nameof(frameCount), $"Duração de 1 a {MaxFrames} quadros.");
        Name = name.Trim();
        FrameCount = frameCount;
        Loop = loop;
        var t = new Dictionary<string, IReadOnlyList<Keyframe>>(StringComparer.Ordinal);
        if (tracks != null)
        {
            foreach (var (part, keys) in tracks)
            {
                if (keys.Count > 0) t[part] = [.. keys.OrderBy(k => k.Frame)];
            }
        }
        Tracks = t;
    }

    public string Name { get; }
    public int FrameCount { get; }
    public bool Loop { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<Keyframe>> Tracks { get; }

    /// <summary>Insere (ou troca) a chave da peça no quadro dela.</summary>
    public AnimationClip WithKey(string part, Keyframe key)
    {
        if (key.Frame < 0 || key.Frame >= FrameCount) throw new ArgumentOutOfRangeException(nameof(key), "Quadro fora do clipe.");
        var tracks = Tracks.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        List<Keyframe> keys = tracks.TryGetValue(part, out var old) ? [.. old.Where(k => k.Frame != key.Frame)] : [];
        keys.Add(key);
        tracks[part] = keys;
        return new AnimationClip(Name, FrameCount, Loop, tracks);
    }

    /// <summary>Tira a chave da peça naquele quadro (null se não havia).</summary>
    public AnimationClip? WithoutKey(string part, int frame)
    {
        if (!Tracks.TryGetValue(part, out var old) || old.All(k => k.Frame != frame)) return null;
        var tracks = Tracks.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        tracks[part] = [.. old.Where(k => k.Frame != frame)];
        return new AnimationClip(Name, FrameCount, Loop, tracks);
    }

    /// <summary>Mesmo clipe com outro nome, duração ou laço (chaves depois do fim são descartadas).</summary>
    public AnimationClip With(string? name = null, int? frameCount = null, bool? loop = null)
    {
        int n = frameCount ?? FrameCount;
        var tracks = Tracks.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Keyframe>)[.. kv.Value.Where(k => k.Frame < n)], StringComparer.Ordinal);
        return new AnimationClip(name ?? Name, n, loop ?? Loop, tracks);
    }

    /// <summary>Quadros com chave em qualquer peça (para a linha do tempo).</summary>
    public IReadOnlyList<int> KeyFrames => [.. Tracks.Values.SelectMany(k => k).Select(k => k.Frame).Distinct().OrderBy(f => f)];

    private static Quaternion Rot(Vector3 deg)
    {
        Matrix4x4 m = Matrix4x4.CreateRotationX(deg.X * MathF.PI / 180f) *
                      Matrix4x4.CreateRotationY(deg.Y * MathF.PI / 180f) *
                      Matrix4x4.CreateRotationZ(deg.Z * MathF.PI / 180f);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
    }

    /// <summary>A fração do trecho depois da suavização (t de 0 a 1).</summary>
    public static float Ease(KeyEase ease, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return ease switch
        {
            KeyEase.Suave => t * t * (3 - 2 * t),
            KeyEase.Entrada => t * t,
            KeyEase.Saida => 1 - (1 - t) * (1 - t),
            KeyEase.Constante => t >= 1 ? 1 : 0,
            _ => t,
        };
    }

    /// <summary>
    /// Posição e rotação da peça no quadro (pode ser fracionário), ou null se a peça não tem trilha. A rotação vem
    /// como quatérnio (a interpolação esférica não tem os saltos dos ângulos de Euler).
    /// </summary>
    public (Vector3 Position, Quaternion Rotation)? Sample(string part, float frame)
    {
        if (!Tracks.TryGetValue(part, out var keys) || keys.Count == 0) return null;
        if (Loop)
        {
            frame %= FrameCount;
            if (frame < 0) frame += FrameCount;
        }
        else
        {
            frame = Math.Clamp(frame, 0, FrameCount - 1);
        }
        Keyframe? a = null, b = null;
        float fa = 0, fb = 0;
        foreach (Keyframe k in keys)
        {
            if (k.Frame <= frame) a = k;
            if (k.Frame >= frame && b == null) b = k;
        }
        if (a != null) fa = a.Frame;
        if (b != null) fb = b.Frame;
        if (Loop)
        {
            // antes da primeira chave: vem da última (do ciclo anterior); depois da última: vai para a primeira
            if (a == null)
            {
                a = keys[^1];
                fa = a.Frame - FrameCount;
            }
            if (b == null)
            {
                b = keys[0];
                fb = b.Frame + FrameCount;
            }
        }
        else
        {
            a ??= keys[0];
            b ??= keys[^1];
            fa = a.Frame;
            fb = b.Frame;
        }
        float t = Ease(a.Ease, fb > fa ? (frame - fa) / (fb - fa) : 0f);
        Vector3 p = Vector3.Lerp(a.Position, b.Position, t);
        Quaternion q = Quaternion.Slerp(Rot(a.RotationDegrees), Rot(b.RotationDegrees), t);
        return (p, q);
    }
}

/// <summary>
/// Personagens: um objeto raiz (vazio, nos pés, é o ponto que o jogo posiciona) com as peças como filhos.
/// A raiz guarda os clipes (<see cref="SceneObject.Clips"/>). As peças são achadas pelo nome.
/// </summary>
public static class CharacterRig
{
    /// <summary>Raiz do personagem que contém o objeto (ele mesmo ou um ancestral com clipes), ou null.</summary>
    public static SceneObject? RootOf(SceneDocument doc, SceneObject o)
    {
        var seen = new HashSet<Guid>();
        SceneObject? cur = o;
        while (cur != null && seen.Add(cur.Id))
        {
            if (cur.Clips != null) return cur;
            cur = cur.ParentId is { } p ? doc.Find(p) : null;
        }
        return null;
    }

    /// <summary>Peças do personagem (a raiz e os descendentes), pais antes dos filhos.</summary>
    public static List<SceneObject> Parts(SceneDocument doc, SceneObject root) => Parts(doc.Objects, root);

    public static List<SceneObject> Parts(IReadOnlyList<SceneObject> objects, SceneObject root)
    {
        var result = new List<SceneObject>();
        var seen = new HashSet<Guid>();
        void Visit(SceneObject o)
        {
            if (!seen.Add(o.Id)) return;
            result.Add(o);
            foreach (SceneObject c in objects.Where(c => c.ParentId == o.Id)) Visit(c);
        }
        Visit(root);
        return result;
    }

    /// <summary>Matriz local da peça no quadro: trilha do clipe, ou a pose atual se ela não tem trilha.</summary>
    public static Matrix4x4 LocalAt(SceneObject part, AnimationClip? clip, float frame)
    {
        if (clip?.Sample(part.Name, frame) is { } s)
        {
            return Matrix4x4.CreateScale(part.Scale) * Matrix4x4.CreateFromQuaternion(s.Rotation) * Matrix4x4.CreateTranslation(s.Position);
        }
        return part.LocalMatrix;
    }

    /// <summary>Põe as peças na pose do quadro (só as que têm trilha; a escala não muda). Não entra no histórico.</summary>
    public static void ApplyPose(SceneDocument doc, SceneObject root, AnimationClip clip, float frame)
    {
        foreach (SceneObject p in Parts(doc, root))
        {
            if (p == root || clip.Sample(p.Name, frame) is not { } s) continue;
            Vector3 scale = p.Scale;
            p.Position = s.Position;
            p.RotationDegrees = SceneDocument.EulerXyzDegrees(Matrix4x4.CreateFromQuaternion(s.Rotation));
            p.Scale = scale;
        }
        doc.NotifyChanged();
    }

    /// <summary>
    /// Matrizes das peças no espaço do personagem (a raiz é a origem) num quadro: é o que o jogo desenha.
    /// A ordem é a de <see cref="Parts(SceneDocument, SceneObject)"/> sem a raiz.
    /// </summary>
    public static List<(SceneObject Part, Matrix4x4 Model)> ModelSpace(IReadOnlyList<SceneObject> objects, SceneObject root, AnimationClip? clip, float frame)
    {
        var model = new Dictionary<Guid, Matrix4x4> { [root.Id] = Matrix4x4.Identity };
        var result = new List<(SceneObject, Matrix4x4)>();
        foreach (SceneObject p in Parts(objects, root))
        {
            if (p == root) continue;
            Matrix4x4 parent = p.ParentId is { } pid && model.TryGetValue(pid, out Matrix4x4 pm) ? pm : Matrix4x4.Identity;
            Matrix4x4 m = LocalAt(p, clip, frame) * parent;
            model[p.Id] = m;
            result.Add((p, m));
        }
        return result;
    }
}
