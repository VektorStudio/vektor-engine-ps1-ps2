using System.Numerics;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// A cópia reduzida do personagem só para o ícone do cartão (DT-128): o ícone aceita até 600 triângulos (450 para animar)
/// e o jogador da Produção IA tem 4.500. A redução junta os vértices de uma aresta num deles (o colapso de meia aresta,
/// com o erro quadrático de Garland e Heckbert), por isso todo vértice que sobra é um vértice do personagem original, com
/// os ossos, os pesos, a cor e o S,T dele: a pose do clipe e as formas do ícone animado saem do mesmo jeito que do
/// personagem inteiro. O personagem do jogo não muda (a cópia só vai para o JOGO.ICN).
/// </summary>
public static class Ps2IconeReducao
{
    /// <summary>
    /// O personagem com no máximo <paramref name="maxTriangulos"/> triângulos (os triângulos degenerados e os repetidos
    /// saem primeiro). Devolve null se a malha não deixar chegar lá sem dobrar faces.
    /// </summary>
    public static Ps2PersonagemDados? Reduzir(Ps2PersonagemDados d, int maxTriangulos)
    {
        int n = d.Pos.Count / 3;
        // os vértices soldados pela posição (as costuras de UV ficam no mesmo vértice soldado)
        var ids = new Dictionary<(long, long, long), int>();
        var wid = new int[n * 3];
        var pos = new List<Vector3>();
        var cantos = new List<List<int>>(); // os cantos (índices da lista original) de cada vértice soldado
        for (int i = 0; i < n * 3; i++)
        {
            Vector3 p = d.Pos[i];
            var k = ((long)MathF.Round(p.X * 1e5f), (long)MathF.Round(p.Y * 1e5f), (long)MathF.Round(p.Z * 1e5f));
            if (!ids.TryGetValue(k, out int w))
            {
                w = pos.Count;
                ids[k] = w;
                pos.Add(p);
                cantos.Add([]);
            }
            wid[i] = w;
            cantos[w].Add(i);
        }
        // os triângulos (3 cantos cada), sem os degenerados e os repetidos
        var tris = new List<int[]>();
        var vistos = new HashSet<(int, int, int)>();
        for (int t = 0; t < n; t++)
        {
            int a = wid[3 * t], b = wid[3 * t + 1], c = wid[3 * t + 2];
            if (a == b || b == c || a == c) continue;
            int[] o = [a, b, c];
            Array.Sort(o);
            if (vistos.Add((o[0], o[1], o[2]))) tris.Add([3 * t, 3 * t + 1, 3 * t + 2]);
        }
        int nv = pos.Count;
        var vivo = Enumerable.Repeat(true, tris.Count).ToArray();
        var morto = new bool[nv];
        var dosVert = new List<int>[nv];
        for (int v = 0; v < nv; v++) dosVert[v] = [];
        for (int t = 0; t < tris.Count; t++)
            foreach (int c in tris[t]) dosVert[wid[c]].Add(t);
        // o erro quadrático de cada vértice: os planos das faces dele (pesados pela área) e, nas bordas, um plano em pé
        var q = new double[nv][];
        for (int v = 0; v < nv; v++) q[v] = new double[10];
        var arestas = new Dictionary<(int, int), int>();
        for (int t = 0; t < tris.Count; t++)
        {
            int a = wid[tris[t][0]], b = wid[tris[t][1]], c = wid[tris[t][2]];
            Vector3 nr = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
            float area = nr.Length();
            if (area > 1e-12f)
            {
                nr /= area;
                foreach (int v in new[] { a, b, c }) Somar(q[v], nr, -Vector3.Dot(nr, pos[a]), area);
            }
            foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) })
            {
                var k = x < y ? (x, y) : (y, x);
                arestas[k] = arestas.GetValueOrDefault(k) + 1;
            }
        }
        foreach (var ((x, y), uso) in arestas)
        {
            if (uso != 1) continue;
            // a borda: o plano que passa pela aresta, em pé sobre a face dela (segura o contorno no lugar)
            int t = dosVert[x].First(tt => dosVert[y].Contains(tt));
            Vector3 nf = Vector3.Cross(pos[wid[tris[t][1]]] - pos[wid[tris[t][0]]], pos[wid[tris[t][2]]] - pos[wid[tris[t][0]]]);
            Vector3 e = pos[y] - pos[x];
            Vector3 np = Vector3.Cross(e, nf);
            if (np.LengthSquared() < 1e-20f) continue;
            np = Vector3.Normalize(np);
            float peso = e.LengthSquared() * 10f;
            Somar(q[x], np, -Vector3.Dot(np, pos[x]), peso);
            Somar(q[y], np, -Vector3.Dot(np, pos[x]), peso);
        }
        int vivos = tris.Count;
        while (vivos > maxTriangulos)
        {
            // uma passada: os colapsos de menor erro primeiro, cada vértice mexido no máximo uma vez
            var cand = new List<(double Custo, int U, int V)>();
            var feitas = new HashSet<(int, int)>();
            for (int t = 0; t < tris.Count; t++)
            {
                if (!vivo[t]) continue;
                for (int j = 0; j < 3; j++)
                {
                    int u = wid[tris[t][j]], v = wid[tris[t][(j + 1) % 3]];
                    if (!feitas.Add((u, v))) continue;
                    cand.Add((Custo(q[u], q[v], pos[v]), u, v));
                    if (feitas.Add((v, u))) cand.Add((Custo(q[u], q[v], pos[u]), v, u));
                }
            }
            cand.Sort((x, y) => x.Custo.CompareTo(y.Custo));
            var mexido = new bool[nv];
            int feitosNaPassada = 0;
            foreach (var (_, u, v) in cand)
            {
                if (vivos <= maxTriangulos) break;
                if (mexido[u] || mexido[v] || morto[u] || morto[v]) continue;
                if (!PodeJuntar(u, v)) continue;
                // junta u em v
                foreach (int t in dosVert[u])
                {
                    if (!vivo[t]) continue;
                    int[] tc = tris[t];
                    if (tc.Any(c => wid[c] == v))
                    {
                        vivo[t] = false;
                        vivos--;
                        continue;
                    }
                    for (int j = 0; j < 3; j++)
                        if (wid[tc[j]] == u) tc[j] = CantoMaisPerto(d, tc[j], cantos[v]);
                    dosVert[v].Add(t);
                }
                for (int i = 0; i < 10; i++) q[v][i] += q[u][i];
                morto[u] = true;
                dosVert[u].Clear();
                mexido[u] = mexido[v] = true;
                foreach (int t in dosVert[v])
                    if (vivo[t]) foreach (int c in tris[t]) mexido[wid[c]] = true;
                feitosNaPassada++;
            }
            if (feitosNaPassada == 0) return null;
        }
        var pOut = new List<Vector3>();
        var cOut = new List<Vector3>();
        var sOut = d.St == null ? null : new List<Vector2>();
        var oOut = new List<byte[]>();
        var wOut = new List<byte[]>();
        for (int t = 0; t < tris.Count; t++)
        {
            if (!vivo[t]) continue;
            foreach (int c in tris[t])
            {
                pOut.Add(d.Pos[c]);
                cOut.Add(c < d.Cor.Count ? d.Cor[c] : Vector3.One);
                sOut?.Add(d.St![c]);
                oOut.Add(d.Ossos[c]);
                wOut.Add(d.Pesos[c]);
            }
        }
        // os alvos de morph têm um deslocamento por vértice da lista original: o ícone não usa, ficam de fora
        return d with { Pos = pOut, Cor = cOut, St = sOut, Ossos = oOut, Pesos = wOut, Morphs = null };

        // o colapso não pode dobrar uma face (a normal virar mais de ~80 graus) nem criar uma aresta com 3 faces
        bool PodeJuntar(int u, int v)
        {
            var vizU = new HashSet<int>();
            var vizV = new HashSet<int>();
            foreach (int t in dosVert[u])
                if (vivo[t]) foreach (int c in tris[t]) vizU.Add(wid[c]);
            foreach (int t in dosVert[v])
                if (vivo[t]) foreach (int c in tris[t]) vizV.Add(wid[c]);
            vizU.Remove(u);
            vizU.Remove(v);
            vizV.Remove(u);
            vizV.Remove(v);
            vizU.IntersectWith(vizV);
            if (vizU.Count > 2) return false;
            foreach (int t in dosVert[u])
            {
                if (!vivo[t]) continue;
                int[] tc = tris[t];
                if (tc.Any(c => wid[c] == v)) continue;
                Vector3 a0 = pos[wid[tc[0]]], b0 = pos[wid[tc[1]]], c0 = pos[wid[tc[2]]];
                Vector3 antes = Vector3.Cross(b0 - a0, c0 - a0);
                Vector3 a1 = wid[tc[0]] == u ? pos[v] : a0, b1 = wid[tc[1]] == u ? pos[v] : b0, c1 = wid[tc[2]] == u ? pos[v] : c0;
                Vector3 depois = Vector3.Cross(b1 - a1, c1 - a1);
                float la = antes.Length(), ld = depois.Length();
                if (ld < 1e-12f) return false;
                if (la > 1e-12f && Vector3.Dot(antes, depois) < 0.2f * la * ld) return false;
            }
            return true;
        }
    }

    /// <summary>O canto de v que fica no lugar do canto de u: o de S,T mais perto (segura as costuras da textura).</summary>
    private static int CantoMaisPerto(Ps2PersonagemDados d, int deU, List<int> deV)
    {
        if (d.St == null) return deV[0];
        Vector2 st = d.St[deU];
        int melhor = deV[0];
        float dm = float.MaxValue;
        foreach (int c in deV)
        {
            float dist = Vector2.DistanceSquared(d.St[c], st);
            if (dist < dm)
            {
                dm = dist;
                melhor = c;
            }
        }
        return melhor;
    }

    // a matriz simétrica 4x4 do plano (a, b, c, d) guardada em 10 números
    private static void Somar(double[] q, Vector3 n, float dd, float peso)
    {
        double a = n.X, b = n.Y, c = n.Z, d = dd;
        q[0] += peso * a * a; q[1] += peso * a * b; q[2] += peso * a * c; q[3] += peso * a * d;
        q[4] += peso * b * b; q[5] += peso * b * c; q[6] += peso * b * d;
        q[7] += peso * c * c; q[8] += peso * c * d; q[9] += peso * d * d;
    }

    private static double Custo(double[] qa, double[] qb, Vector3 p)
    {
        double x = p.X, y = p.Y, z = p.Z;
        double[] q = new double[10];
        for (int i = 0; i < 10; i++) q[i] = qa[i] + qb[i];
        return q[0] * x * x + 2 * q[1] * x * y + 2 * q[2] * x * z + 2 * q[3] * x
             + q[4] * y * y + 2 * q[5] * y * z + 2 * q[6] * y
             + q[7] * z * z + 2 * q[8] * z + q[9];
    }
}
