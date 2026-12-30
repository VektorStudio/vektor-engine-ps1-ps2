using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Níveis de detalhe (LOD) de uma malha: LOD0 é a malha inteira; LOD1, LOD2 e LOD3 ficam com cerca de 50%, 25% e 10%
/// dos triângulos. A simplificação é pelo <see cref="MeshQem"/> (24/10); a reserva é o agrupamento de vértices numa grade (vertex clustering): os vértices que
/// caem na mesma célula viram um só (a média), os triângulos que ficam sem área somem e os repetidos também. A grade
/// vai ficando mais grossa (busca binária) até caber no alvo. Cada triângulo que sobra guarda a cor e a UV do original.
/// O jogo troca de nível pela distância à câmera (<see cref="DistancesMeters"/>).
/// </summary>
public static class MeshLod
{
    /// <summary>Fração dos triângulos de cada nível (LOD1..LOD3).</summary>
    public static readonly float[] Ratios = [0.5f, 0.25f, 0.1f];

    /// <summary>Distância (metros, profundidade na câmera) a partir da qual cada nível (LOD1..LOD3) é usado.</summary>
    public static readonly float[] DistancesMeters = [8f, 16f, 28f];

    /// <summary>Malhas com menos triângulos que isto não ganham LOD (não vale a memória).</summary>
    public const int MinTriangles = 24;

    /// <summary>
    /// Simplifica para no máximo <paramref name="target"/> triângulos. Primeiro pelo <see cref="MeshQem"/> (recolher
    /// arestas pelo menor erro de forma, 24/10, item 60a); se ele não chega ao alvo (uma malha que viraria do avesso),
    /// pelo agrupamento na grade, o de antes.
    /// </summary>
    public static SceneMesh Simplify(SceneMesh m, int target)
    {
        if (m.Triangles.Count <= target || m.Positions.Count == 0) return m.Clone();
        SceneMesh qem = MeshQem.Simplify(m, target);
        if (qem.Triangles.Count > 0 && qem.Triangles.Count <= target) return qem;
        return SimplifyGrid(m, target);
    }

    /// <summary>O agrupamento de vértices na grade (o redutor de antes do QEM; a reserva).</summary>
    public static SceneMesh SimplifyGrid(SceneMesh m, int target)
    {
        if (m.Triangles.Count <= target || m.Positions.Count == 0) return m.Clone();
        var (min, max) = m.Bounds();
        float size = MathF.Max(max.X - min.X, MathF.Max(max.Y - min.Y, max.Z - min.Z));
        if (size <= 0) return m.Clone();
        // a grade com mais células cujo resultado tem triângulos e cabe no alvo; o número de triângulos não cai sempre
        // junto com a grade (uma grade grossa pode sumir com tudo e uma um pouco mais fina passar do alvo), então
        // varre as grades de 1 a 128 células por lado (a reserva é a menor malha que ainda tem triângulos)
        SceneMesh? best = null, smallest = null;
        for (int n = 1; n <= 128; n++)
        {
            SceneMesh s = Cluster(m, min, size / n);
            int c = s.Triangles.Count;
            if (c == 0) continue;
            if (c <= target) best = s;
            if (smallest == null || c < smallest.Triangles.Count) smallest = s;
        }
        return best ?? smallest ?? m.Clone();
    }

    private static SceneMesh Cluster(SceneMesh m, Vector3 min, float cell)
    {
        var map = new int[m.Positions.Count];
        var cells = new Dictionary<(int, int, int), int>();
        var sums = new List<(Vector3 Sum, int Count)>();
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 q = (m.Positions[i] - min) / cell;
            var key = ((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), (int)MathF.Floor(q.Z));
            if (!cells.TryGetValue(key, out int id))
            {
                id = sums.Count;
                cells[key] = id;
                sums.Add((Vector3.Zero, 0));
            }
            sums[id] = (sums[id].Sum + m.Positions[i], sums[id].Count + 1);
            map[i] = id;
        }
        var outM = new SceneMesh { Name = m.Name, Texture = m.Texture };
        foreach (var (sum, count) in sums) outM.Positions.Add(sum / count);
        var seen = new HashSet<(int, int, int)>();
        foreach (MeshTriangle t in m.Triangles)
        {
            int a = map[t.I0], b = map[t.I1], c = map[t.I2];
            if (a == b || b == c || a == c) continue;
            // o mesmo triângulo (em qualquer rotação) só uma vez
            var k = a < b && a < c ? (a, b, c) : b < c ? (b, c, a) : (c, a, b);
            if (!seen.Add(k)) continue;
            Vector3 n = Vector3.Cross(outM.Positions[b] - outM.Positions[a], outM.Positions[c] - outM.Positions[a]);
            if (n.LengthSquared() < 1e-14f) continue;
            outM.Triangles.Add(t with { I0 = a, I1 = b, I2 = c });
        }
        return outM;
    }

    /// <summary>Os níveis LOD1..LOD3 de uma malha (vazio se ela é pequena demais; um nível que não diminui é pulado).</summary>
    public static List<SceneMesh?> Levels(SceneMesh m)
    {
        var levels = new List<SceneMesh?>();
        if (m.Triangles.Count < MinTriangles) return levels;
        int previous = m.Triangles.Count;
        foreach (float r in Ratios)
        {
            SceneMesh s = Simplify(m, Math.Max(4, (int)MathF.Round(m.Triangles.Count * r)));
            if (s.Triangles.Count == 0 || s.Triangles.Count >= previous)
            {
                levels.Add(null); // não ficou menor: o jogo usa o nível anterior
                continue;
            }
            levels.Add(s);
            previous = s.Triangles.Count;
        }
        return levels;
    }
}
