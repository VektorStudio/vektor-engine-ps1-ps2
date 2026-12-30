using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Simplificação por recolher arestas com a métrica de erro quadrático (QEM, o método de Garland e Heckbert, 1997; código
/// próprio). Cada vértice guarda a soma das quádricas dos planos dos triângulos dele (com o peso da área); recolher a
/// aresta (a, b) num ponto p custa pᵀ(Qa + Qb)p, a distância ao quadrado de p aos planos de antes. Recolhe sempre a mais
/// barata (fila com prioridade). Diferente do agrupamento numa grade (<see cref="MeshLod"/>), ela não junta vértices
/// que só estão perto: a forma fica muito melhor com poucos triângulos.
/// <list type="bullet">
/// <item>as bordas abertas (aresta de um triângulo só) ganham um plano de pé em cima delas, com peso alto: o contorno
/// de uma placa, de uma porta, do chão não encolhe;</item>
/// <item>o ponto novo é o melhor de três (a ponta a, a ponta b, o meio): sem resolver o sistema 3x3, que fica instável
/// em superfícies planas;</item>
/// <item>um recolhimento que vira algum triângulo do avesso (a normal muda de lado) é recusado;</item>
/// <item>cada triângulo que sobra guarda a cor, a UV e a faixa do original (o mesmo do <see cref="MeshLod"/>).</item>
/// </list>
/// </summary>
public static class MeshQem
{
    /// <summary>O peso do plano de pé nas bordas abertas (vezes a área média dos triângulos).</summary>
    public const double BorderWeight = 1000.0;

    /// <summary>Simplifica até no máximo <paramref name="target"/> triângulos (ou o menor número que dá sem virar nada do avesso).</summary>
    public static SceneMesh Simplify(SceneMesh m, int target)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (m.Triangles.Count <= target || m.Positions.Count == 0) return m.Clone();
        int nv = m.Positions.Count, nf = m.Triangles.Count;
        var pos = new Vector3[nv];
        for (int i = 0; i < nv; i++) pos[i] = m.Positions[i];
        var f = new int[nf * 3];
        var alive = new bool[nf];
        for (int i = 0; i < nf; i++)
        {
            MeshTriangle t = m.Triangles[i];
            f[i * 3] = t.I0;
            f[i * 3 + 1] = t.I1;
            f[i * 3 + 2] = t.I2;
            alive[i] = t.I0 != t.I1 && t.I1 != t.I2 && t.I0 != t.I2 && (uint)t.I0 < nv && (uint)t.I1 < nv && (uint)t.I2 < nv;
        }
        var faces = new List<int>[nv];
        for (int i = 0; i < nv; i++) faces[i] = [];
        for (int i = 0; i < nf; i++)
        {
            if (!alive[i]) continue;
            for (int k = 0; k < 3; k++) faces[f[i * 3 + k]].Add(i);
        }

        // as quádricas: os planos dos triângulos, com o peso da área
        var q = new double[nv][];
        for (int i = 0; i < nv; i++) q[i] = new double[10];
        double areaSum = 0;
        int areaN = 0;
        for (int i = 0; i < nf; i++)
        {
            if (!alive[i]) continue;
            Vector3 a = pos[f[i * 3]], b = pos[f[i * 3 + 1]], c = pos[f[i * 3 + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            double area = n.Length() * 0.5;
            if (area <= 0) continue;
            areaSum += area;
            areaN++;
            Vector3 u = Vector3.Normalize(n);
            double[] pl = Plane(u, a);
            for (int k = 0; k < 3; k++) AddPlane(q[f[i * 3 + k]], pl, area);
        }
        double areaMean = areaN > 0 ? areaSum / areaN : 1;

        // as bordas abertas: o plano de pé (contém a aresta e a normal do triângulo)
        var edgeCount = new Dictionary<(int, int), int>();
        var edgeFace = new Dictionary<(int, int), int>();
        for (int i = 0; i < nf; i++)
        {
            if (!alive[i]) continue;
            for (int k = 0; k < 3; k++)
            {
                int a = f[i * 3 + k], b = f[i * 3 + (k + 1) % 3];
                var key = a < b ? (a, b) : (b, a);
                edgeCount[key] = edgeCount.GetValueOrDefault(key) + 1;
                edgeFace[key] = i;
            }
        }
        foreach (var (key, count) in edgeCount)
        {
            if (count != 1) continue;
            int fi = edgeFace[key];
            Vector3 a = pos[key.Item1], b = pos[key.Item2];
            Vector3 fn = Vector3.Cross(pos[f[fi * 3 + 1]] - pos[f[fi * 3]], pos[f[fi * 3 + 2]] - pos[f[fi * 3]]);
            Vector3 side = Vector3.Cross(b - a, fn);
            if (side.LengthSquared() < 1e-20f) continue;
            double[] pl = Plane(Vector3.Normalize(side), a);
            AddPlane(q[key.Item1], pl, BorderWeight * areaMean);
            AddPlane(q[key.Item2], pl, BorderWeight * areaMean);
        }

        // a fila: as arestas pelo custo (com a versão dos vértices, para jogar fora as entradas velhas)
        var version = new int[nv];
        var removed = new bool[nv];
        var heap = new PriorityQueue<(int A, int B, int Va, int Vb, Vector3 P), double>();
        void Push(int a, int b)
        {
            (double cost, Vector3 p) = Best(q[a], q[b], pos[a], pos[b]);
            heap.Enqueue((a, b, version[a], version[b], p), cost);
        }
        foreach (var key in edgeCount.Keys) Push(key.Item1, key.Item2);

        int active = 0;
        for (int i = 0; i < nf; i++) if (alive[i]) active++;
        while (active > target && heap.TryDequeue(out var e, out _))
        {
            int a = e.A, b = e.B;
            if (removed[a] || removed[b] || version[a] != e.Va || version[b] != e.Vb) continue;
            if (!SafeCollapse(a, b, e.P, pos, f, alive, faces)) continue;
            // b vira a
            pos[a] = e.P;
            for (int k = 0; k < 10; k++) q[a][k] += q[b][k];
            removed[b] = true;
            foreach (int fi in faces[b])
            {
                if (!alive[fi]) continue;
                for (int k = 0; k < 3; k++) if (f[fi * 3 + k] == b) f[fi * 3 + k] = a;
                int x = f[fi * 3], y = f[fi * 3 + 1], z = f[fi * 3 + 2];
                if (x == y || y == z || x == z)
                {
                    alive[fi] = false;
                    active--;
                }
                else if (!faces[a].Contains(fi)) faces[a].Add(fi);
            }
            faces[b].Clear();
            faces[a].RemoveAll(fi => !alive[fi]);
            version[a]++;
            // as arestas novas em volta de a
            var near = new HashSet<int>();
            foreach (int fi in faces[a])
                for (int k = 0; k < 3; k++)
                    if (f[fi * 3 + k] != a) near.Add(f[fi * 3 + k]);
            foreach (int v in near) Push(Math.Min(a, v), Math.Max(a, v));
        }

        // a malha que sobrou: os vértices em uso, os triângulos com os dados do original
        var map = new int[nv];
        Array.Fill(map, -1);
        var outM = new SceneMesh { Name = m.Name, Texture = m.Texture, Faixas = m.Faixas == null ? null : [] };
        var seen = new HashSet<(int, int, int)>();
        for (int i = 0; i < nf; i++)
        {
            if (!alive[i]) continue;
            int a = f[i * 3], b = f[i * 3 + 1], c = f[i * 3 + 2];
            var k = a < b && a < c ? (a, b, c) : b < c ? (b, c, a) : (c, a, b);
            if (!seen.Add(k)) continue;
            if (Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).LengthSquared() < 1e-14f) continue;
            foreach (int v in new[] { a, b, c })
                if (map[v] < 0)
                {
                    map[v] = outM.Positions.Count;
                    outM.Positions.Add(pos[v]);
                }
            outM.Triangles.Add(m.Triangles[i] with { I0 = map[a], I1 = map[b], I2 = map[c] });
            if (outM.Faixas != null && m.Faixas != null && i < m.Faixas.Count) outM.Faixas.Add(m.Faixas[i]);
        }
        return outM;
    }

    // a quádrica como os 10 números da matriz 4x4 simétrica [a² ab ac ad b² bc bd c² cd d²]
    private static double[] Plane(Vector3 n, Vector3 p)
    {
        double a = n.X, b = n.Y, c = n.Z, d = -(a * p.X + b * p.Y + c * p.Z);
        return [a, b, c, d];
    }

    private static void AddPlane(double[] q, double[] pl, double w)
    {
        double a = pl[0], b = pl[1], c = pl[2], d = pl[3];
        q[0] += w * a * a; q[1] += w * a * b; q[2] += w * a * c; q[3] += w * a * d;
        q[4] += w * b * b; q[5] += w * b * c; q[6] += w * b * d;
        q[7] += w * c * c; q[8] += w * c * d;
        q[9] += w * d * d;
    }

    private static double Error(double[] qa, double[] qb, Vector3 p)
    {
        double x = p.X, y = p.Y, z = p.Z;
        double e = 0;
        foreach (double[] q in new[] { qa, qb })
        {
            e += q[0] * x * x + 2 * q[1] * x * y + 2 * q[2] * x * z + 2 * q[3] * x
               + q[4] * y * y + 2 * q[5] * y * z + 2 * q[6] * y
               + q[7] * z * z + 2 * q[8] * z
               + q[9];
        }
        return e;
    }

    private static (double, Vector3) Best(double[] qa, double[] qb, Vector3 a, Vector3 b)
    {
        Vector3 mid = (a + b) * 0.5f;
        double ea = Error(qa, qb, a), eb = Error(qa, qb, b), em = Error(qa, qb, mid);
        if (em <= ea && em <= eb) return (em, mid);
        return ea <= eb ? (ea, a) : (eb, b);
    }

    /// <summary>O recolhimento de b em a no ponto p não vira nenhum triângulo que sobra (a normal não muda de lado).</summary>
    private static bool SafeCollapse(int a, int b, Vector3 p, Vector3[] pos, int[] f, bool[] alive, List<int>[] faces)
    {
        foreach (int v in new[] { a, b })
        {
            foreach (int fi in faces[v])
            {
                if (!alive[fi]) continue;
                int x = f[fi * 3], y = f[fi * 3 + 1], z = f[fi * 3 + 2];
                bool hasA = x == a || y == a || z == a, hasB = x == b || y == b || z == b;
                if (hasA && hasB) continue; // some no recolhimento
                Vector3 px = pos[x], py = pos[y], pz = pos[z];
                Vector3 before = Vector3.Cross(py - px, pz - px);
                if (x == v) px = p;
                if (y == v) py = p;
                if (z == v) pz = p;
                Vector3 after = Vector3.Cross(py - px, pz - px);
                if (Vector3.Dot(before, after) <= 0) return false;
            }
        }
        return true;
    }
}
