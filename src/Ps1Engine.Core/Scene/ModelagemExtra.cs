using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// A modelagem extra do Modo Edição (item 2 das ferramentas estilo Blender, 04/11/2026), sobre a malha de triângulos do
/// PS1/PS2: a aresta mais perto do clique (o modo de arestas, tecla 2), separar (P), inset (I), chanfro (Ctrl+B) e o
/// corte em laço (Ctrl+R). Como as operações do <see cref="MeshOps"/>, cada uma recebe a cópia da malha e do estado e
/// devolve a malha nova, ou null quando não há o que fazer. A orientação dos triângulos novos segue a das faces de onde
/// vieram (a normal para fora, que o PS1 testa com o NCLIP). Os triângulos refeitos perdem a UV própria (voltam à
/// projeção automática); os que só mudam de lugar a mantêm.
/// </summary>
public static class ModelagemExtra
{
    /// <summary>Distância máxima, em pixels, do clique até a aresta escolhida.</summary>
    public const float RaioAresta = 8f;

    private static (int, int) Chave(int a, int b) => a < b ? (a, b) : (b, a);

    private static IEnumerable<(int A, int B)> Lados(MeshTriangle t)
    {
        yield return (t.I0, t.I1);
        yield return (t.I1, t.I2);
        yield return (t.I2, t.I0);
    }

    private static bool Tem(MeshTriangle t, int v) => t.I0 == v || t.I1 == v || t.I2 == v;

    private static MeshTriangle Trocar(MeshTriangle t, int de, int para) => t with
    {
        I0 = t.I0 == de ? para : t.I0,
        I1 = t.I1 == de ? para : t.I1,
        I2 = t.I2 == de ? para : t.I2,
    };

    private static MeshTriangle Novo(int a, int b, int c, MeshTriangle cor) => cor with { I0 = a, I1 = b, I2 = c, Uv = null, Cores = null };

    /// <summary>As faces de cada aresta (sem direção).</summary>
    private static Dictionary<(int, int), List<int>> FacesPorAresta(SceneMesh m)
    {
        var d = new Dictionary<(int, int), List<int>>();
        for (int f = 0; f < m.Triangles.Count; f++)
            foreach (var (a, b) in Lados(m.Triangles[f]))
            {
                if (!d.TryGetValue(Chave(a, b), out List<int>? l)) d[Chave(a, b)] = l = [];
                l.Add(f);
            }
        return d;
    }

    /// <summary>As arestas escolhidas: as que têm os 2 vértices na seleção (no modo face, as das faces escolhidas).</summary>
    public static List<(int A, int B)> ArestasEscolhidas(SceneMesh m, MeshEditState s)
    {
        HashSet<int> vs = s.Mode == MeshSelectMode.Face ? MeshOps.VerticesOf(m, s.Faces) : s.Vertices;
        var r = new List<(int, int)>();
        var vistas = new HashSet<(int, int)>();
        foreach (MeshTriangle t in m.Triangles)
            foreach (var (a, b) in Lados(t))
                if (vs.Contains(a) && vs.Contains(b) && vistas.Add(Chave(a, b))) r.Add(Chave(a, b));
        return r;
    }

    /// <summary>A aresta visível mais perto do ponto da tela (até <see cref="RaioAresta"/> pixels), ou null.</summary>
    public static (int A, int B)? Aresta(SceneMesh m, Matrix4x4 world, OrbitCamera cam, float w, float h, float x, float y)
    {
        var cands = new List<((int, int) E, float D, Vector3 P)>();
        var vistas = new HashSet<(int, int)>();
        foreach (MeshTriangle t in m.Triangles)
            foreach (var (a, b) in Lados(t))
            {
                if (!vistas.Add(Chave(a, b))) continue;
                Vector3 pa = Vector3.Transform(m.Positions[a], world), pb = Vector3.Transform(m.Positions[b], world);
                ScreenPoint sa = cam.Project(pa, w, h), sb = cam.Project(pb, w, h);
                if (!sa.Visible || !sb.Visible) continue;
                float dx = sb.X - sa.X, dy = sb.Y - sa.Y, len2 = dx * dx + dy * dy;
                float u = len2 < 1e-6f ? 0 : Math.Clamp(((x - sa.X) * dx + (y - sa.Y) * dy) / len2, 0, 1);
                float px = sa.X + u * dx - x, py = sa.Y + u * dy - y, dist = MathF.Sqrt(px * px + py * py);
                if (dist <= RaioAresta) cands.Add((Chave(a, b), dist, Vector3.Lerp(pa, pb, u)));
            }
        foreach (var c in cands.OrderBy(c => c.D))
            if (MeshPick.IsVisible(m, world, cam, c.P)) return c.E;
        return null;
    }

    /// <summary>
    /// Separar (P): as faces escolhidas saem da malha e viram a malha <paramref name="parte"/> (para um objeto novo, no
    /// mesmo lugar). Devolve o resto, ou null se não há faces escolhidas ou se elas são a malha inteira.
    /// </summary>
    public static SceneMesh? Separar(SceneMesh m, MeshEditState s, out SceneMesh parte)
    {
        var nova = new SceneMesh { Name = m.Name + " separado" };
        parte = nova;
        HashSet<int> faces = MeshOps.RegionFaces(m, s);
        if (faces.Count == 0 || faces.Count == m.Triangles.Count) return null;
        var mapa = new Dictionary<int, int>();
        int Copiar(int v)
        {
            if (!mapa.TryGetValue(v, out int n))
            {
                mapa[v] = n = nova.Positions.Count;
                nova.Positions.Add(m.Positions[v]);
            }
            return n;
        }
        foreach (int f in faces.Order())
        {
            MeshTriangle t = m.Triangles[f];
            nova.Triangles.Add(t with { I0 = Copiar(t.I0), I1 = Copiar(t.I1), I2 = Copiar(t.I2) });
        }
        var resto = m.Triangles.Where((_, f) => !faces.Contains(f)).ToList();
        m.Triangles.Clear();
        m.Triangles.AddRange(resto);
        s.Clear();
        MeshOps.Compact(m, s);
        parte.Touch();
        return m;
    }

    /// <summary>
    /// Inset (I): a região das faces escolhidas encolhe para o centro dela (<paramref name="fracao"/> do caminho, de 0,01
    /// a 0,95) e ganha uma moldura de faces em volta, ligando a borda antiga à nova. A seleção fica na região de dentro.
    /// </summary>
    public static SceneMesh? Inset(SceneMesh m, MeshEditState s, float fracao = 0.25f)
    {
        HashSet<int> regiao = MeshOps.RegionFaces(m, s);
        if (regiao.Count == 0 || !float.IsFinite(fracao)) return null;
        fracao = Math.Clamp(fracao, 0.01f, 0.95f);
        var conta = new Dictionary<(int, int), int>();
        foreach (int f in regiao)
            foreach (var (a, b) in Lados(m.Triangles[f])) conta[Chave(a, b)] = conta.GetValueOrDefault(Chave(a, b)) + 1;
        var bordas = new List<(int A, int B, int F)>();
        foreach (int f in regiao.Order())
            foreach (var (a, b) in Lados(m.Triangles[f]))
                if (conta[Chave(a, b)] == 1) bordas.Add((a, b, f));
        if (bordas.Count == 0) return null; // uma malha fechada inteira não tem borda
        HashSet<int> vs = MeshOps.VerticesOf(m, regiao);
        Vector3 centro = vs.Aggregate(Vector3.Zero, (acc, v) => acc + m.Positions[v]) / vs.Count;
        var dentro = new Dictionary<int, int>();
        foreach (var (a, b, _) in bordas)
            foreach (int v in new[] { a, b })
                if (!dentro.ContainsKey(v))
                {
                    dentro[v] = m.Positions.Count;
                    m.Positions.Add(Vector3.Lerp(m.Positions[v], centro, fracao));
                }
        foreach (int f in regiao)
        {
            MeshTriangle t = m.Triangles[f];
            foreach (var (de, para) in dentro) t = Trocar(t, de, para);
            m.Triangles[f] = t;
        }
        // a moldura: cada aresta da borda a→b vira o quadrado a, b, b', a' (a mesma volta da face de onde veio)
        foreach (var (a, b, f) in bordas)
        {
            MeshTriangle cor = m.Triangles[f];
            m.Triangles.Add(Novo(a, b, dentro[b], cor));
            m.Triangles.Add(Novo(a, dentro[b], dentro[a], cor));
        }
        s.Clear();
        if (s.Mode == MeshSelectMode.Face) s.Faces.UnionWith(regiao);
        else s.Vertices.UnionWith(MeshOps.VerticesOf(m, regiao));
        m.Touch();
        return m;
    }

    /// <summary>
    /// Chanfro (Ctrl+B): cada aresta escolhida entre duas faces que fazem quina vira uma face estreita de
    /// <paramref name="largura"/> metros (cada lado recua para dentro da sua face). As faces da ponta (que só tocam o
    /// canto) são refeitas em leque para fechar o buraco. null (e <paramref name="motivo"/>) quando não há aresta que dê:
    /// a aresta precisa de 2 faces, de uma quina (faces não planas) e de cantos que não sejam de outra aresta escolhida.
    /// </summary>
    public static SceneMesh? Chanfrar(SceneMesh m, MeshEditState s, float largura, out string? motivo)
    {
        motivo = null;
        List<(int A, int B)> arestas = ArestasEscolhidas(m, s);
        if (arestas.Count == 0)
        {
            motivo = "Chanfro: escolha arestas (os 2 vértices de cada uma, ou o modo de arestas, tecla 2).";
            return null;
        }
        var usos = arestas.SelectMany(e => new[] { e.A, e.B }).GroupBy(v => v).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        if (usos.Count > 0)
        {
            motivo = "Chanfro: duas arestas escolhidas dividem um canto; chanfre uma de cada vez nesses cantos.";
            return null;
        }
        if (!float.IsFinite(largura) || largura <= 0)
        {
            motivo = "Chanfro: a largura precisa ser maior que zero.";
            return null;
        }
        int feitas = 0;
        foreach (var (a0, b0) in arestas)
        {
            if (ChanfrarUma(m, a0, b0, largura)) feitas++;
        }
        if (feitas == 0)
        {
            motivo = "Chanfro: nenhuma aresta escolhida faz quina entre 2 faces.";
            return null;
        }
        s.Clear();
        MeshOps.Compact(m, s);
        m.Touch();
        return m;
    }

    private static bool ChanfrarUma(SceneMesh m, int a, int b, float w)
    {
        var dono = FacesPorAresta(m);
        if (!dono.TryGetValue(Chave(a, b), out List<int>? fs) || fs.Count != 2) return false;
        int f1 = fs[0], f2 = fs[1];
        Vector3 n1 = Vector3.Normalize(MeshOps.FaceNormal(m, m.Triangles[f1])), n2 = Vector3.Normalize(MeshOps.FaceNormal(m, m.Triangles[f2]));
        if (!float.IsFinite(n1.X) || !float.IsFinite(n2.X) || Vector3.Dot(n1, n2) > 0.999f) return false;
        // os dois lados: as faces que tocam a aresta e estão no plano de cada uma (o quadrado partido em 2 triângulos)
        var lado1 = new HashSet<int>();
        var lado2 = new HashSet<int>();
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            if (!Tem(t, a) && !Tem(t, b)) continue;
            Vector3 n = MeshOps.FaceNormal(m, t);
            if (n.LengthSquared() < 1e-12f) continue;
            n = Vector3.Normalize(n);
            if (Vector3.Dot(n, n1) > 0.999f && Coplanar(m, t, m.Triangles[f1], n1)) lado1.Add(f);
            else if (Vector3.Dot(n, n2) > 0.999f && Coplanar(m, t, m.Triangles[f2], n2)) lado2.Add(f);
        }
        Vector3 pa = m.Positions[a], pb = m.Positions[b], e = Vector3.Normalize(pb - pa);
        Vector3 Recuo(int f)
        {
            MeshTriangle t = m.Triangles[f];
            int c = t.I0 != a && t.I0 != b ? t.I0 : t.I1 != a && t.I1 != b ? t.I1 : t.I2;
            Vector3 d = m.Positions[c] - pa;
            d -= e * Vector3.Dot(d, e);
            return d.LengthSquared() < 1e-12f ? Vector3.Zero : Vector3.Normalize(d) * w;
        }
        Vector3 d1 = Recuo(f1), d2 = Recuo(f2);
        if (d1 == Vector3.Zero || d2 == Vector3.Zero) return false;
        int a1 = Add(m, pa + d1), b1 = Add(m, pb + d1), a2 = Add(m, pa + d2), b2 = Add(m, pb + d2);
        // f1 tem a aresta numa direção (x→y); f2 na outra (y→x)
        (int x, int y) = Lados(m.Triangles[f1]).First(l => Chave(l.A, l.B) == Chave(a, b));
        foreach (int f in lado1) m.Triangles[f] = Trocar(Trocar(m.Triangles[f], a, a1), b, b1) with { Uv = m.Triangles[f].Uv };
        foreach (int f in lado2) m.Triangles[f] = Trocar(Trocar(m.Triangles[f], a, a2), b, b2) with { Uv = m.Triangles[f].Uv };
        int X1 = x == a ? a1 : b1, Y1 = y == a ? a1 : b1, X2 = x == a ? a2 : b2, Y2 = y == a ? a2 : b2;
        MeshTriangle cor = m.Triangles[f1];
        m.Triangles.Add(Novo(Y1, X1, X2, cor));
        m.Triangles.Add(Novo(Y1, X2, Y2, cor));
        // as pontas: as faces que ainda usam o canto viram um leque que vai do lado 1 ao lado 2
        Ponta(m, a, a1, a2, lado1, lado2);
        Ponta(m, b, b1, b2, lado1, lado2);
        return true;
    }

    private static bool Coplanar(SceneMesh m, MeshTriangle t, MeshTriangle refT, Vector3 n) =>
        MathF.Abs(Vector3.Dot(m.Positions[t.I0] - m.Positions[refT.I0], n)) < 1e-4f;

    private static int Add(SceneMesh m, Vector3 p)
    {
        m.Positions.Add(p);
        return m.Positions.Count - 1;
    }

    /// <summary>
    /// Refaz as faces em volta do canto <paramref name="v"/> que não são dos dois lados do chanfro: o leque (v, u, w)
    /// vira o polígono que começa no canto novo do lado do 1º vizinho e termina no do último, triangulado em leque.
    /// </summary>
    private static void Ponta(SceneMesh m, int v, int v1, int v2, HashSet<int> lado1, HashSet<int> lado2)
    {
        var leque = new List<int>();
        for (int f = 0; f < m.Triangles.Count; f++)
            if (Tem(m.Triangles[f], v) && !lado1.Contains(f) && !lado2.Contains(f)) leque.Add(f);
        if (leque.Count == 0) return;
        var seguinte = new Dictionary<int, int>();
        foreach (int f in leque)
        {
            MeshTriangle t = m.Triangles[f];
            (int u, int w) = t.I0 == v ? (t.I1, t.I2) : t.I1 == v ? (t.I2, t.I0) : (t.I0, t.I1);
            seguinte[u] = w;
        }
        int inicio = seguinte.Keys.FirstOrDefault(u => !seguinte.ContainsValue(u), -1);
        if (inicio < 0) return; // o leque fecha em volta do canto: não é ponta de quina
        var cadeia = new List<int> { inicio };
        while (seguinte.TryGetValue(cadeia[^1], out int prox) && cadeia.Count <= seguinte.Count) cadeia.Add(prox);
        bool NoLado(HashSet<int> lado, int u) => lado.Any(f => Tem(m.Triangles[f], u));
        int comeco = NoLado(lado1, inicio) ? v1 : NoLado(lado2, inicio) ? v2 : -1;
        if (comeco < 0) return;
        int fim = comeco == v1 ? v2 : v1;
        MeshTriangle cor = m.Triangles[leque[0]];
        foreach (int f in leque.OrderDescending()) m.Triangles.RemoveAt(f);
        for (int i = 0; i + 1 < cadeia.Count; i++) m.Triangles.Add(Novo(comeco, cadeia[i], cadeia[i + 1], cor));
        m.Triangles.Add(Novo(comeco, cadeia[^1], fim, cor));
    }

    /// <summary>
    /// Corte em laço (Ctrl+R): a partir da aresta escolhida, anda pelos quadrados (2 triângulos que dividem a diagonal,
    /// o lado mais comprido dos dois) atravessando sempre o lado oposto, e corta cada um no meio, de ponta a ponta do
    /// anel. Para numa borda, num triângulo sem par ou quando o anel fecha. Os vértices novos ficam escolhidos (G move).
    /// </summary>
    public static SceneMesh? CorteEmLaco(SceneMesh m, MeshEditState s, float posicao = 0.5f)
    {
        List<(int A, int B)> arestas = ArestasEscolhidas(m, s);
        if (arestas.Count != 1 || !float.IsFinite(posicao)) return null;
        posicao = Math.Clamp(posicao, 0.05f, 0.95f);
        var dono = FacesPorAresta(m);
        int? Par(int f)
        {
            (int A, int B) d = Diagonal(m, m.Triangles[f]);
            if (!dono.TryGetValue(Chave(d.A, d.B), out List<int>? l) || l.Count != 2) return null;
            int o = l[0] == f ? l[1] : l[0];
            (int A, int B) d2 = Diagonal(m, m.Triangles[o]);
            return Chave(d2.A, d2.B) == Chave(d.A, d.B) ? o : null;
        }
        var quads = new List<(int T, int P, int[] Volta)>(); // a volta do quadrado começando pela aresta do anel
        var usados = new HashSet<int>();
        (int A, int B) inicio = arestas[0];
        foreach (int f0 in dono.GetValueOrDefault(Chave(inicio.A, inicio.B)) ?? [])
        {
            (int A, int B) aresta = inicio;
            int f = f0;
            while (true)
            {
                if (usados.Contains(f)) break;
                (int A, int B) dg = Diagonal(m, m.Triangles[f]);
                if (Chave(dg.A, dg.B) == Chave(aresta.A, aresta.B)) break;
                if (Par(f) is not { } p) break;
                int[] volta = Volta(m.Triangles[f], dg, m.Triangles[p]);
                int i = Enumerable.Range(0, 4).First(k => Chave(volta[k], volta[(k + 1) % 4]) == Chave(aresta.A, aresta.B));
                volta = [volta[i], volta[(i + 1) % 4], volta[(i + 2) % 4], volta[(i + 3) % 4]];
                usados.Add(f);
                usados.Add(p);
                quads.Add((f, p, volta));
                aresta = (volta[2], volta[3]);
                List<int> prox = (dono.GetValueOrDefault(Chave(aresta.A, aresta.B)) ?? []).Where(g => g != f && g != p).ToList();
                if (prox.Count != 1) break;
                f = prox[0];
            }
        }
        if (quads.Count == 0) return null;
        var meio = new Dictionary<(int, int), int>();
        int Meio(int a, int b)
        {
            if (meio.TryGetValue(Chave(a, b), out int n)) return n;
            (int lo, int hi) = Chave(a, b);
            n = Add(m, Vector3.Lerp(m.Positions[lo], m.Positions[hi], posicao));
            meio[Chave(a, b)] = n;
            return n;
        }
        var novos = new List<MeshTriangle>();
        foreach (var (t, p, v) in quads)
        {
            int m01 = Meio(v[0], v[1]), m23 = Meio(v[2], v[3]);
            MeshTriangle c1 = m.Triangles[t], c2 = m.Triangles[p];
            // [v0, m01, m23, v3] e [m01, v1, v2, m23], cada um em 2 triângulos com a mesma volta
            novos.Add(Novo(v[0], m01, m23, c1));
            novos.Add(Novo(v[0], m23, v[3], c1));
            novos.Add(Novo(m01, v[1], v[2], c2));
            novos.Add(Novo(m01, v[2], m23, c2));
        }
        var resto = m.Triangles.Where((_, f) => !usados.Contains(f)).ToList();
        m.Triangles.Clear();
        m.Triangles.AddRange(resto);
        m.Triangles.AddRange(novos);
        s.Clear();
        if (s.Mode != MeshSelectMode.Face) s.Vertices.UnionWith(meio.Values);
        m.Touch();
        return m;
    }

    /// <summary>A diagonal de um triângulo de quadrado: o lado mais comprido.</summary>
    private static (int A, int B) Diagonal(SceneMesh m, MeshTriangle t) =>
        Lados(t).OrderByDescending(l => Vector3.DistanceSquared(m.Positions[l.A], m.Positions[l.B])).First();

    /// <summary>A volta do quadrado (t mais o par), na ordem de t: o lado d de t dá lugar ao vértice do par.</summary>
    private static int[] Volta(MeshTriangle t, (int A, int B) d, MeshTriangle par)
    {
        int w = par.I0 != d.A && par.I0 != d.B ? par.I0 : par.I1 != d.A && par.I1 != d.B ? par.I1 : par.I2;
        int[] v = [t.I0, t.I1, t.I2];
        for (int i = 0; i < 3; i++)
            if (Chave(v[i], v[(i + 1) % 3]) == Chave(d.A, d.B))
                return [v[i], w, v[(i + 1) % 3], v[(i + 2) % 3]];
        throw new InvalidOperationException("a diagonal não é lado do triângulo");
    }

    /// <summary>
    /// Cortar aresta (K): divide no meio todas as arestas escolhidas em qualquer malha (triangulada ou quadrangulada),
    /// propagando UV, cor e textura da face; os vértices novos ficam escolhidos para mover em seguida.
    /// </summary>
    public static SceneMesh? CortarAresta(SceneMesh m, MeshEditState s)
    {
        List<(int A, int B)> arestas = ArestasEscolhidas(m, s);
        if (arestas.Count == 0) return null;
        var mids = new Dictionary<(int, int), int>();
        var parents = new Dictionary<int, (int, int)>();
        foreach (var (a, b) in arestas)
        {
            var k = Chave(a, b);
            if (mids.ContainsKey(k)) continue;
            int idx = Add(m, (m.Positions[k.Item1] + m.Positions[k.Item2]) * 0.5f);
            mids[k] = idx;
            parents[idx] = k;
        }
        var result = new List<MeshTriangle>();
        List<byte>? faixas = m.Faixas != null ? [] : null;
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            byte fx = faixas != null && f < m.Faixas!.Count ? m.Faixas[f] : (byte)0;
            int[] v = [t.I0, t.I1, t.I2];
            bool[] cut = [mids.ContainsKey(Chave(v[0], v[1])), mids.ContainsKey(Chave(v[1], v[2])), mids.ContainsKey(Chave(v[2], v[0]))];
            int start = result.Count;
            int k = cut.Count(c => c);
            if (k == 0)
            {
                result.Add(t);
            }
            else if (k == 3)
            {
                int m01 = mids[Chave(v[0], v[1])], m12 = mids[Chave(v[1], v[2])], m20 = mids[Chave(v[2], v[0])];
                result.Add(t with { I0 = v[0], I1 = m01, I2 = m20 });
                result.Add(t with { I0 = m01, I1 = v[1], I2 = m12 });
                result.Add(t with { I0 = m20, I1 = m12, I2 = v[2] });
                result.Add(t with { I0 = m01, I1 = m12, I2 = m20 });
            }
            else
            {
                int r = k == 1 ? Array.IndexOf(cut, true) : (Array.IndexOf(cut, false) + 1) % 3;
                int a = v[r], b = v[(r + 1) % 3], c = v[(r + 2) % 3];
                if (k == 1)
                {
                    int mab = mids[Chave(a, b)];
                    result.Add(t with { I0 = a, I1 = mab, I2 = c });
                    result.Add(t with { I0 = mab, I1 = b, I2 = c });
                }
                else
                {
                    int mab = mids[Chave(a, b)], mbc = mids[Chave(b, c)];
                    result.Add(t with { I0 = mab, I1 = b, I2 = mbc });
                    result.Add(t with { I0 = a, I1 = mab, I2 = mbc });
                    result.Add(t with { I0 = a, I1 = mbc, I2 = c });
                }
            }
            if (t.Uv != null)
            {
                Vector2 U(int idx) => idx == v[0] ? t.Uv.Value.A : idx == v[1] ? t.Uv.Value.B : idx == v[2] ? t.Uv.Value.C
                    : parents.TryGetValue(idx, out var pq) ? (U(pq.Item1) + U(pq.Item2)) * 0.5f : Vector2.Zero;
                for (int i = start; i < result.Count; i++)
                {
                    MeshTriangle nt = result[i];
                    result[i] = nt with { Uv = new TriangleUv(U(nt.I0), U(nt.I1), U(nt.I2)) };
                }
            }
            if (faixas != null)
            {
                for (int i = start; i < result.Count; i++) faixas.Add(fx);
            }
        }
        m.Triangles.Clear();
        m.Triangles.AddRange(result);
        if (faixas != null) m.Faixas = faixas;
        s.Clear();
        s.SetMode(MeshSelectMode.Vertex, m);
        s.Vertices.UnionWith(mids.Values);
        m.Touch();
        return m;
    }

    /// <summary>
    /// Ponte (Bridge): liga 2 arestas escolhidas disjuntas com 2 triângulos, ou liga 2 faces/regiões opostas com
    /// mesmo número de vértices na borda removendo as tampas e fechando as paredes em volta.
    /// </summary>
    public static SceneMesh? Ponte(SceneMesh m, MeshEditState s)
    {
        if (s.Mode != MeshSelectMode.Face)
        {
            List<(int A, int B)> arestas = ArestasEscolhidas(m, s);
            if (arestas.Count != 2) return null;
            var (a0, a1) = arestas[0];
            var (b0, b1) = arestas[1];
            if (a0 == b0 || a0 == b1 || a1 == b0 || a1 == b1) return null;
            float dDirect = Vector3.Distance(m.Positions[a0], m.Positions[b0]) + Vector3.Distance(m.Positions[a1], m.Positions[b1]);
            float dCross = Vector3.Distance(m.Positions[a0], m.Positions[b1]) + Vector3.Distance(m.Positions[a1], m.Positions[b0]);
            if (dCross < dDirect) (b0, b1) = (b1, b0);
            MeshTriangle refT = m.Triangles.FirstOrDefault(t => Tem(t, a0) || Tem(t, a1) || Tem(t, b0) || Tem(t, b1),
                new MeshTriangle(0, 0, 0, 180, 180, 180));
            int f0 = m.Triangles.Count;
            m.Triangles.Add(Novo(a0, a1, b1, refT));
            m.Triangles.Add(Novo(a0, b1, b0, refT));
            if (m.Faixas != null) { m.Faixas.Add(0); m.Faixas.Add(0); }
            s.Clear();
            s.Faces.Add(f0);
            s.Faces.Add(f0 + 1);
            s.Vertices.UnionWith([a0, a1, b0, b1]);
            m.Touch();
            return m;
        }
        HashSet<int> selFaces = MeshOps.RegionFaces(m, s);
        if (selFaces.Count < 2) return null;
        // separa as faces escolhidas em ilhas conectadas por vértice em comum
        var islands = new List<HashSet<int>>();
        var rem = new HashSet<int>(selFaces);
        while (rem.Count > 0)
        {
            int seed = rem.First();
            rem.Remove(seed);
            var isl = new HashSet<int> { seed };
            var verts = new HashSet<int> { m.Triangles[seed].I0, m.Triangles[seed].I1, m.Triangles[seed].I2 };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (int f in rem.ToList())
                {
                    MeshTriangle t = m.Triangles[f];
                    if (verts.Contains(t.I0) || verts.Contains(t.I1) || verts.Contains(t.I2))
                    {
                        rem.Remove(f);
                        isl.Add(f);
                        verts.Add(t.I0); verts.Add(t.I1); verts.Add(t.I2);
                        grew = true;
                    }
                }
            }
            islands.Add(isl);
        }
        if (islands.Count != 2) return null;
        List<int>? OrderedBorder(HashSet<int> faces)
        {
            var directed = new HashSet<(int, int)>();
            foreach (int f in faces)
                foreach (var (u, v) in Lados(m.Triangles[f])) directed.Add((u, v));
            var next = new Dictionary<int, int>();
            foreach (var (u, v) in directed)
                if (!directed.Contains((v, u))) next[u] = v;
            if (next.Count < 3) return null;
            var loop = new List<int>(next.Count);
            int cur = next.Keys.First();
            for (int i = 0; i < next.Count; i++)
            {
                loop.Add(cur);
                if (!next.TryGetValue(cur, out cur)) return null;
            }
            return cur == loop[0] && loop.Distinct().Count() == next.Count ? loop : null;
        }
        if (OrderedBorder(islands[0]) is not { } loopA || OrderedBorder(islands[1]) is not { } loopB) return null;
        if (loopA.Count != loopB.Count || loopA.Intersect(loopB).Any()) return null;
        loopB.Reverse(); // borda B olha em direção oposta à borda A
        int n = loopA.Count;
        int bestShift = 0;
        float bestScore = float.MaxValue;
        for (int shift = 0; shift < n; shift++)
        {
            float sum = 0;
            for (int i = 0; i < n; i++) sum += Vector3.DistanceSquared(m.Positions[loopA[i]], m.Positions[loopB[(i + shift) % n]]);
            if (sum < bestScore) { bestScore = sum; bestShift = shift; }
        }
        MeshTriangle capRef = m.Triangles[islands[0].First()];
        var toRemove = new HashSet<int>(islands[0].Concat(islands[1]));
        var keptTris = new List<MeshTriangle>();
        List<byte>? keptFaixas = m.Faixas != null ? [] : null;
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            if (toRemove.Contains(f)) continue;
            keptTris.Add(m.Triangles[f]);
            keptFaixas?.Add(f < m.Faixas!.Count ? m.Faixas[f] : (byte)0);
        }
        var addedIndices = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int a0 = loopA[i], a1 = loopA[(i + 1) % n];
            int b0 = loopB[(i + bestShift) % n], b1 = loopB[(i + 1 + bestShift) % n];
            addedIndices.Add(keptTris.Count);
            keptTris.Add(Novo(a0, a1, b1, capRef));
            addedIndices.Add(keptTris.Count);
            keptTris.Add(Novo(a0, b1, b0, capRef));
            keptFaixas?.Add(0); keptFaixas?.Add(0);
        }
        m.Triangles.Clear();
        m.Triangles.AddRange(keptTris);
        if (keptFaixas != null) m.Faixas = keptFaixas;
        s.Clear();
        s.Faces.UnionWith(addedIndices);
        s.Vertices.UnionWith(loopA.Concat(loopB));
        MeshOps.Compact(m, s);
        m.Touch();
        return m;
    }
}
