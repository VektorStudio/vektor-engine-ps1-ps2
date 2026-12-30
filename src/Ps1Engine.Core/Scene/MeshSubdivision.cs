using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Subdivisão de triângulos grandes para o PS1. A GPU NÃO desenha polígonos com vértices a mais de 1023 pixels
/// na horizontal ou 511 na vertical, e a GTE satura as coordenadas de tela em -1024..+1023 (psx-spx, "GPU" e
/// "GTE Saturation"): um piso de 2 triângulos de 8 x 14 m some ou deforma quando a câmera chega perto. Os jogos de
/// PS1 resolvem dividindo a geometria em pedaços menores — é o que esta classe faz na exportação.
/// <para>
/// Algoritmo: bissecção pela aresta mais longa, propagada para o vizinho que divide a mesma aresta (malha
/// "conforme": não abre frestas em T entre triângulos). Repete até toda aresta ter no máximo <c>maxEdge</c> metros.
/// A cor e a orientação (ordem dos vértices) de cada triângulo são mantidas.
/// </para>
/// </summary>
public static class MeshSubdivision
{
    /// <summary>
    /// Aresta máxima padrão na exportação (metros). 4 m e não menos: cada triângulo a mais custa CPU em TODO quadro
    /// (na sala de exemplo, 2 m deu 1672 triângulos e 591 linhas de CPU, mais de 2 quadros). O resto do trabalho é
    /// do jogo: <c>room_render.c</c> divide na hora, até 3 níveis, só os triângulos que estouram a tela perto da câmera.
    /// </summary>
    public const float DefaultMaxEdge = 4.0f;

    public static SceneMesh Subdivide(SceneMesh mesh, float maxEdge = DefaultMaxEdge, int maxTriangles = 60000)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEdge);
        var pos = new List<Vector3>(mesh.Positions);
        var tris = new List<MeshTriangle>(mesh.Triangles);
        var midpoints = new Dictionary<(int, int), int>();
        float max2 = maxEdge * maxEdge;

        int Mid(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (!midpoints.TryGetValue(key, out int m))
            {
                m = pos.Count;
                pos.Add((pos[a] + pos[b]) * 0.5f);
                midpoints[key] = m;
            }
            return m;
        }

        // índice das arestas -> triângulos que as usam (atualizado a cada divisão)
        var byEdge = new Dictionary<(int, int), List<int>>();
        static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
        void Index(int t)
        {
            MeshTriangle x = tris[t];
            foreach (var e in new[] { Key(x.I0, x.I1), Key(x.I1, x.I2), Key(x.I2, x.I0) })
            {
                if (!byEdge.TryGetValue(e, out var l)) byEdge[e] = l = [];
                l.Add(t);
            }
        }
        void Unindex(int t)
        {
            MeshTriangle x = tris[t];
            foreach (var e in new[] { Key(x.I0, x.I1), Key(x.I1, x.I2), Key(x.I2, x.I0) })
            {
                if (byEdge.TryGetValue(e, out var l)) l.Remove(t);
            }
        }
        for (int t = 0; t < tris.Count; t++) Index(t);

        // divide o triângulo t na aresta (a,b), mantendo a ordem dos vértices; o novo triângulo vai para o fim
        void SplitTriangleOnEdge(int t, int a, int b, int m)
        {
            MeshTriangle x = tris[t];
            int[] v = [x.I0, x.I1, x.I2];
            // gira para que (v0, v1) seja a aresta dividida, na ordem do triângulo
            for (int r = 0; r < 3 && Key(v[0], v[1]) != Key(a, b); r++) v = [v[1], v[2], v[0]];
            Unindex(t);
            tris[t] = x with { I0 = v[0], I1 = m, I2 = v[2] };
            Index(t);
            tris.Add(x with { I0 = m, I1 = v[1], I2 = v[2] });
            Index(tris.Count - 1);
        }

        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int t = 0; t < tris.Count; t++)
            {
                MeshTriangle x = tris[t];
                // aresta mais longa do triângulo
                (int A, int B, float L)[] edges =
                [
                    (x.I0, x.I1, Vector3.DistanceSquared(pos[x.I0], pos[x.I1])),
                    (x.I1, x.I2, Vector3.DistanceSquared(pos[x.I1], pos[x.I2])),
                    (x.I2, x.I0, Vector3.DistanceSquared(pos[x.I2], pos[x.I0])),
                ];
                var longest = edges.MaxBy(e => e.L);
                if (longest.L <= max2) continue;
                if (tris.Count >= maxTriangles)
                {
                    throw new ArgumentException($"Subdivisão passou de {maxTriangles} triângulos: modelo grande demais para o PS1 ou aresta máxima pequena demais.", nameof(mesh));
                }
                int mid = Mid(longest.A, longest.B);
                // todos os triângulos que usam esta aresta são divididos juntos (nenhuma fresta em T)
                foreach (int nt in byEdge[Key(longest.A, longest.B)].ToList()) SplitTriangleOnEdge(nt, longest.A, longest.B, mid);
                changed = true;
            }
        }
        var result = new SceneMesh { Name = mesh.Name, Texture = mesh.Texture, Mistura = mesh.Mistura };
        result.Positions.AddRange(pos);
        result.Triangles.AddRange(tris);
        return result;
    }
}
