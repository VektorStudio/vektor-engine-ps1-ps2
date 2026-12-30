using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Um osso do boneco palito (no espaço do personagem, eixos do PS1: Y para baixo).</summary>
public sealed record StickBone(string Part, Vector3 A, Vector3 B, bool Prop);

/// <summary>O boneco palito num quadro: ossos, juntas e a cabeça (círculo).</summary>
public sealed record StickPose(List<StickBone> Bones, List<Vector3> Joints, Vector3? HeadCenter, float HeadRadius);

/// <summary>
/// Boneco palito de um personagem de peças rígidas (área de controles do Studio): cada peça vira um osso que sai da
/// junta dela na direção da malha (até a ponta da malha nessa direção); a peça presa fora do osso do pai ganha uma
/// ligação até o ponto mais perto dele (ombros, quadril). A cabeça vira um círculo. As poses são as mesmas que o jogo
/// desenha (<see cref="CharacterRig.ModelSpace"/>).
/// </summary>
public static class StickFigure
{
    private sealed record Shape(Vector3 Dir, float Length, Vector3 Center, float Radius);

    private static Shape ShapeOf(SceneMesh mesh)
    {
        if (mesh.Positions.Count == 0) return new Shape(Vector3.Zero, 0, Vector3.Zero, 0);
        Vector3 sum = Vector3.Zero;
        foreach (Vector3 p in mesh.Positions) sum += p;
        Vector3 center = sum / mesh.Positions.Count;
        float radius = mesh.Positions.Max(p => Vector3.Distance(p, center));
        if (center.Length() < 1e-4f) return new Shape(Vector3.Zero, 0, center, radius);
        Vector3 dir = Vector3.Normalize(center);
        float len = mesh.Positions.Max(p => Vector3.Dot(p, dir));
        return new Shape(dir, len, center, radius);
    }

    private static bool IsHead(string name) => name.StartsWith("Cabe", StringComparison.OrdinalIgnoreCase);

    private static bool IsProp(string name) => name.StartsWith("Arma", StringComparison.OrdinalIgnoreCase);

    private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float l2 = ab.LengthSquared();
        if (l2 < 1e-8f) return a;
        float t = Math.Clamp(Vector3.Dot(p - a, ab) / l2, 0, 1);
        return a + ab * t;
    }

    public static StickPose Evaluate(IReadOnlyList<SceneObject> objects, SceneObject root, AnimationClip? clip, float frame)
    {
        var bones = new List<StickBone>();
        var joints = new List<Vector3>();
        var segs = new Dictionary<Guid, (Vector3 A, Vector3 B)>();
        Vector3? head = null;
        float headR = 0;
        foreach (var (part, m) in CharacterRig.ModelSpace(objects, root, clip, frame))
        {
            Shape s = ShapeOf(part.Mesh);
            Vector3 a = Vector3.Transform(Vector3.Zero, m);
            if (IsHead(part.Name))
            {
                head = Vector3.Transform(s.Center, m);
                headR = s.Radius * 0.75f;
                segs[part.Id] = (a, a);
            }
            else
            {
                Vector3 b = s.Length > 0 ? Vector3.Transform(s.Dir * s.Length, m) : a;
                if (b != a) bones.Add(new StickBone(part.Name, a, b, IsProp(part.Name)));
                segs[part.Id] = (a, b);
            }
            if (!IsProp(part.Name)) joints.Add(a);
            // ligação até o osso do pai (ombro, quadril)
            if (part.ParentId is { } pid && segs.TryGetValue(pid, out var ps))
            {
                Vector3 c = ClosestOnSegment(ps.A, ps.B, a);
                if (Vector3.Distance(c, a) > 0.01f) bones.Add(new StickBone(part.Name + " (ligação)", c, a, false));
            }
        }
        return new StickPose(bones, joints, head, headR);
    }
}
