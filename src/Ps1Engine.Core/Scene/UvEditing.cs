using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Um canto de face na UV: a face e o canto (0 = A, 1 = B, 2 = C).</summary>
public readonly record struct UvCorner(int Face, int Corner);

/// <summary>Uma aresta de costura na UV: dois cantos da mesma face cuja aresta, na outra face, tem outra UV.</summary>
public readonly record struct UvSeam(int Face, Vector2 A, Vector2 B);

/// <summary>
/// O editor de UV (item 3 das ferramentas estilo Blender, 04/11/2026): a conta que a janela usa no PS1 e no PS2. A UV fica
/// em cada canto de cada triângulo (<see cref="TriangleUv"/>); um "ponto" da UV são os cantos do mesmo vértice da malha
/// que estão no mesmo lugar da textura (mover um leva os outros), e uma ilha são as faces ligadas por esses pontos.
/// Mover, girar, escalar e espelhar valem para os cantos escolhidos; encaixar no pixel põe cada canto no meio do texel
/// (o byte que o PS1 grava sai exato); costurar junta os cantos do mesmo vértice na média deles.
/// </summary>
public static class UvEditing
{
    /// <summary>Dois pontos da UV são o mesmo abaixo desta distância (fração da textura).</summary>
    public const float Mesmo = 1e-5f;

    /// <summary>O índice do vértice da malha no canto.</summary>
    public static int Vertex(SceneMesh m, UvCorner c)
    {
        MeshTriangle t = m.Triangles[c.Face];
        return c.Corner switch { 0 => t.I0, 1 => t.I1, _ => t.I2 };
    }

    /// <summary>A UV do canto (a face precisa ter UV).</summary>
    public static Vector2 Get(SceneMesh m, UvCorner c)
    {
        TriangleUv uv = m.Triangles[c.Face].Uv ?? throw new ArgumentException($"a face {c.Face} não tem UV");
        return c.Corner switch { 0 => uv.A, 1 => uv.B, _ => uv.C };
    }

    /// <summary>As faces com UV entre as pedidas (todas, se nenhuma).</summary>
    public static List<int> FacesComUv(SceneMesh m, IEnumerable<int>? faces = null)
    {
        IEnumerable<int> fs = faces == null ? Enumerable.Range(0, m.Triangles.Count) : faces.Where(f => f >= 0 && f < m.Triangles.Count);
        List<int> r = [.. fs.Where(f => m.Triangles[f].Uv != null).Distinct().Order()];
        return r;
    }

    /// <summary>Os cantos das faces (com UV).</summary>
    public static List<UvCorner> Corners(SceneMesh m, IEnumerable<int> faces) =>
        [.. FacesComUv(m, faces).SelectMany(f => new[] { new UvCorner(f, 0), new UvCorner(f, 1), new UvCorner(f, 2) })];

    /// <summary>
    /// Os cantos que formam o mesmo ponto da UV que <paramref name="c"/>, entre as faces dadas: o mesmo vértice da malha
    /// e o mesmo lugar da textura (o próprio canto vem junto).
    /// </summary>
    public static List<UvCorner> Coincident(SceneMesh m, UvCorner c, IEnumerable<int> faces)
    {
        int v = Vertex(m, c);
        Vector2 p = Get(m, c);
        return [.. Corners(m, faces).Where(k => Vertex(m, k) == v && Vector2.Distance(Get(m, k), p) < Mesmo)];
    }

    /// <summary>As ilhas: as faces ligadas por um ponto da UV em comum (cada lista em ordem crescente).</summary>
    public static List<List<int>> Islands(SceneMesh m, IEnumerable<int>? faces = null)
    {
        List<int> fs = FacesComUv(m, faces);
        // a chave do ponto: o vértice e a UV arredondada (dois cantos a menos de Mesmo caem juntos quase sempre; os da
        // borda do arredondamento são conferidos pela distância)
        var porVertice = new Dictionary<int, List<UvCorner>>();
        foreach (UvCorner c in fs.SelectMany(f => new[] { new UvCorner(f, 0), new UvCorner(f, 1), new UvCorner(f, 2) }))
        {
            int v = Vertex(m, c);
            if (!porVertice.TryGetValue(v, out var l)) porVertice[v] = l = [];
            l.Add(c);
        }
        var ilhas = new List<List<int>>();
        var visto = new HashSet<int>();
        foreach (int f0 in fs)
        {
            if (!visto.Add(f0)) continue;
            var ilha = new List<int>();
            var fila = new Queue<int>([f0]);
            while (fila.Count > 0)
            {
                int f = fila.Dequeue();
                ilha.Add(f);
                for (int k = 0; k < 3; k++)
                {
                    var c = new UvCorner(f, k);
                    Vector2 p = Get(m, c);
                    foreach (UvCorner o in porVertice[Vertex(m, c)])
                    {
                        if (!visto.Contains(o.Face) && Vector2.Distance(Get(m, o), p) < Mesmo)
                        {
                            visto.Add(o.Face);
                            fila.Enqueue(o.Face);
                        }
                    }
                }
            }
            ilha.Sort();
            ilhas.Add(ilha);
        }
        return ilhas;
    }

    /// <summary>A ilha (entre as faces dadas) que tem a face <paramref name="face"/>, ou vazio.</summary>
    public static List<int> IslandOf(SceneMesh m, int face, IEnumerable<int>? faces = null) =>
        Islands(m, faces).FirstOrDefault(i => i.Contains(face)) ?? [];

    /// <summary>O centro da caixa dos cantos (o pivô de girar e escalar, como o "centro da caixa" do Blender).</summary>
    public static Vector2 Center(SceneMesh m, IEnumerable<UvCorner> corners)
    {
        var ps = corners.Select(c => Get(m, c)).ToList();
        if (ps.Count == 0) return new Vector2(0.5f);
        return (ps.Aggregate(Vector2.Min) + ps.Aggregate(Vector2.Max)) / 2;
    }

    /// <summary>Uma cópia da malha com cada canto escolhido levado por <paramref name="f"/> (os outros ficam).</summary>
    public static SceneMesh Transform(SceneMesh m, IEnumerable<UvCorner> corners, Func<Vector2, Vector2> f)
    {
        SceneMesh r = m.Clone();
        foreach (var g in corners.Distinct().GroupBy(c => c.Face))
        {
            MeshTriangle t = r.Triangles[g.Key];
            if (t.Uv is not { } uv) continue;
            Vector2 a = uv.A, b = uv.B, c = uv.C;
            foreach (UvCorner k in g)
            {
                if (k.Corner == 0) a = f(a);
                else if (k.Corner == 1) b = f(b);
                else c = f(c);
            }
            r.Triangles[g.Key] = t with { Uv = new TriangleUv(a, b, c) };
        }
        r.Touch();
        return r;
    }

    public static SceneMesh Move(SceneMesh m, IEnumerable<UvCorner> corners, Vector2 delta) => Transform(m, corners, p => p + delta);

    /// <summary>Gira os cantos em <paramref name="degrees"/> graus em volta do pivô (positivo = horário na tela, V para baixo).</summary>
    public static SceneMesh Rotate(SceneMesh m, IEnumerable<UvCorner> corners, float degrees, Vector2 pivot)
    {
        float r = degrees * MathF.PI / 180f, cos = MathF.Cos(r), sin = MathF.Sin(r);
        // os ângulos de 90 em 90 saem exatos (sem o resto do seno e do cosseno em float)
        if (MathF.Abs(degrees % 90) < 1e-4f)
        {
            int q = ((int)MathF.Round(degrees / 90) % 4 + 4) % 4;
            (cos, sin) = q switch { 0 => (1f, 0f), 1 => (0f, 1f), 2 => (-1f, 0f), _ => (0f, -1f) };
        }
        return Transform(m, corners, p =>
        {
            Vector2 d = p - pivot;
            return pivot + new Vector2(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos);
        });
    }

    public static SceneMesh Scale(SceneMesh m, IEnumerable<UvCorner> corners, Vector2 factor, Vector2 pivot) =>
        Transform(m, corners, p => pivot + (p - pivot) * factor);

    /// <summary>Espelha os cantos na horizontal (U) ou na vertical (V) em volta do pivô.</summary>
    public static SceneMesh Flip(SceneMesh m, IEnumerable<UvCorner> corners, bool horizontal, Vector2 pivot) =>
        Scale(m, corners, horizontal ? new Vector2(-1, 1) : new Vector2(1, -1), pivot);

    /// <summary>A UV no meio do texel (de uma textura com <paramref name="size"/> texels nesse eixo), dentro da textura.</summary>
    public static float SnapTexel(float f, int size)
    {
        if (size <= 0) return f;
        int n = Math.Clamp((int)MathF.Floor(f * size), 0, size - 1);
        return (n + 0.5f) / size;
    }

    /// <summary>
    /// Ajusta a UV das faces para caber no retângulo [<paramref name="min"/>, <paramref name="max"/>] (ex.: célula
    /// de um atlas TIM), opcionalmente encaixando no centro do texel se <paramref name="texW"/>/<paramref name="texH"/> > 0.
    /// </summary>
    public static SceneMesh FitToRect(SceneMesh m, IEnumerable<int> faces, Vector2 min, Vector2 max, int texW = 0, int texH = 0)
    {
        List<int> fs = FacesComUv(m, faces);
        if (fs.Count == 0) return m;
        Vector2 targetMin = Vector2.Min(min, max), targetMax = Vector2.Max(min, max);
        Vector2 targetSpan = targetMax - targetMin;
        List<UvCorner> corners = Corners(m, fs);
        var pts = corners.Select(c => Get(m, c)).ToList();
        Vector2 lo = pts.Aggregate(Vector2.Min), hi = pts.Aggregate(Vector2.Max);
        Vector2 span = hi - lo;
        Vector2 SnapBounded(Vector2 p)
        {
            if (texW <= 0 || texH <= 0) return p;
            int minX = Math.Clamp((int)MathF.Floor(targetMin.X * texW), 0, texW - 1);
            int maxX = targetMax.X > targetMin.X ? Math.Clamp((int)MathF.Ceiling(targetMax.X * texW) - 1, minX, texW - 1) : minX;
            int minY = Math.Clamp((int)MathF.Floor(targetMin.Y * texH), 0, texH - 1);
            int maxY = targetMax.Y > targetMin.Y ? Math.Clamp((int)MathF.Ceiling(targetMax.Y * texH) - 1, minY, texH - 1) : minY;
            int tx = Math.Clamp((int)MathF.Floor(p.X * texW), minX, maxX);
            int ty = Math.Clamp((int)MathF.Floor(p.Y * texH), minY, maxY);
            return new((tx + 0.5f) / texW, (ty + 0.5f) / texH);
        }
        SceneMesh r = m.Clone();
        if (span.X < 1e-6f || span.Y < 1e-6f)
        {
            Vector3 pLo = new(float.MaxValue), pHi = new(float.MinValue);
            foreach (int f in fs)
            {
                MeshTriangle t = r.Triangles[f];
                foreach (int vi in new[] { t.I0, t.I1, t.I2 })
                {
                    pLo = Vector3.Min(pLo, r.Positions[vi]);
                    pHi = Vector3.Max(pHi, r.Positions[vi]);
                }
            }
            Vector3 pSpan = pHi - pLo;
            Vector3 avgN = Vector3.Zero;
            foreach (int f in fs) avgN += MeshOps.FaceNormal(r, r.Triangles[f]);
            Vector3 an = Vector3.Abs(avgN);
            Vector2 Proj(Vector3 p) => an.X >= an.Y && an.X >= an.Z
                ? new((p.Z - pLo.Z) / MathF.Max(1e-6f, pSpan.Z), (p.Y - pLo.Y) / MathF.Max(1e-6f, pSpan.Y))
                : an.Z >= an.Y
                    ? new((p.X - pLo.X) / MathF.Max(1e-6f, pSpan.X), (p.Y - pLo.Y) / MathF.Max(1e-6f, pSpan.Y))
                    : new((p.X - pLo.X) / MathF.Max(1e-6f, pSpan.X), (p.Z - pLo.Z) / MathF.Max(1e-6f, pSpan.Z));
            foreach (int f in fs)
            {
                MeshTriangle t = r.Triangles[f];
                Vector2 Map(int vi) => SnapBounded(targetMin + Vector2.Clamp(Proj(r.Positions[vi]), Vector2.Zero, Vector2.One) * targetSpan);
                r.Triangles[f] = t with { Uv = new TriangleUv(Map(t.I0), Map(t.I1), Map(t.I2)) };
            }
        }
        else
        {
            foreach (int f in fs)
            {
                TriangleUv uv = r.Triangles[f].Uv!.Value;
                Vector2 Map(Vector2 p) => SnapBounded(targetMin + ((p - lo) / span) * targetSpan);
                r.Triangles[f] = r.Triangles[f] with { Uv = new TriangleUv(Map(uv.A), Map(uv.B), Map(uv.C)) };
            }
        }
        r.Touch();
        return r;
    }

    /// <summary>
    /// Encaixa cada canto no meio do texel de uma textura <paramref name="w"/>×<paramref name="h"/>: o byte que o PS1 grava
    /// (<see cref="TriangleUv.ToByte"/>) fica exato e a textura não "anda" meio texel na tela.
    /// </summary>
    public static SceneMesh SnapToTexels(SceneMesh m, IEnumerable<UvCorner> corners, int w, int h) =>
        Transform(m, corners, p => new Vector2(SnapTexel(p.X, w), SnapTexel(p.Y, h)));

    /// <summary>Quantos cantos estão fora do meio do texel (mais de 1/1000 de texel).</summary>
    public static int ForaDoTexel(SceneMesh m, IEnumerable<UvCorner> corners, int w, int h) =>
        corners.Count(c =>
        {
            Vector2 p = Get(m, c);
            return MathF.Abs(p.X * w - (MathF.Floor(p.X * w) + 0.5f)) > 1e-3f || MathF.Abs(p.Y * h - (MathF.Floor(p.Y * h) + 0.5f)) > 1e-3f;
        });

    /// <summary>
    /// Costura: entre as faces dadas, os cantos do mesmo vértice da malha que estão em lugares diferentes da UV vão para a
    /// média deles (as ilhas se juntam nessas arestas). Devolve a malha nova e quantos vértices foram costurados (0 = nada).
    /// </summary>
    public static (SceneMesh Malha, int Costurados) Stitch(SceneMesh m, IEnumerable<int> faces)
    {
        var porVertice = Corners(m, faces).GroupBy(c => Vertex(m, c)).ToList();
        var novo = new Dictionary<UvCorner, Vector2>();
        int n = 0;
        foreach (var g in porVertice)
        {
            List<UvCorner> cs = [.. g];
            if (cs.Count < 2) continue;
            List<Vector2> ps = [.. cs.Select(c => Get(m, c))];
            if (ps.All(p => Vector2.Distance(p, ps[0]) < Mesmo)) continue;
            Vector2 media = ps.Aggregate(Vector2.Add) / ps.Count;
            foreach (UvCorner c in cs) novo[c] = media;
            n++;
        }
        if (n == 0) return (m, 0);
        SceneMesh r = m.Clone();
        foreach (var g in novo.GroupBy(kv => kv.Key.Face))
        {
            TriangleUv uv = r.Triangles[g.Key].Uv!.Value;
            Vector2 a = uv.A, b = uv.B, c = uv.C;
            foreach (var (k, p) in g)
            {
                if (k.Corner == 0) a = p;
                else if (k.Corner == 1) b = p;
                else c = p;
            }
            r.Triangles[g.Key] = r.Triangles[g.Key] with { Uv = new TriangleUv(a, b, c) };
        }
        r.Touch();
        return (r, n);
    }

    /// <summary>
    /// As costuras (para desenhar em vermelho): cada aresta de face com UV que, na face vizinha (com o mesmo par de
    /// vértices), tem outra UV, ou que não tem vizinha com UV (a borda). Uma linha por lado da costura.
    /// </summary>
    public static List<UvSeam> Seams(SceneMesh m, IEnumerable<int>? faces = null)
    {
        List<int> fs = FacesComUv(m, faces);
        var porAresta = new Dictionary<(int, int), List<(int Face, int Ca, int Cb)>>();
        foreach (int f in fs)
        {
            for (int k = 0; k < 3; k++)
            {
                int a = Vertex(m, new UvCorner(f, k)), b = Vertex(m, new UvCorner(f, (k + 1) % 3));
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!porAresta.TryGetValue(key, out var l)) porAresta[key] = l = [];
                l.Add((f, k, (k + 1) % 3));
            }
        }
        var r = new List<UvSeam>();
        foreach (var (_, lados) in porAresta)
        {
            foreach (var (f, ca, cb) in lados)
            {
                int va = Vertex(m, new UvCorner(f, ca));
                Vector2 pa = Get(m, new UvCorner(f, ca)), pb = Get(m, new UvCorner(f, cb));
                bool ligada = lados.Any(o => o.Face != f && Igual(o, va, pa, pb));
                if (!ligada) r.Add(new UvSeam(f, pa, pb));
            }
        }
        return r;

        bool Igual((int Face, int Ca, int Cb) o, int va, Vector2 pa, Vector2 pb)
        {
            UvCorner oa = new(o.Face, o.Ca), ob = new(o.Face, o.Cb);
            // o mesmo par de vértices pode vir na ordem contrária na vizinha
            (Vector2 qa, Vector2 qb) = Vertex(m, oa) == va ? (Get(m, oa), Get(m, ob)) : (Get(m, ob), Get(m, oa));
            return Vector2.Distance(qa, pa) < Mesmo && Vector2.Distance(qb, pb) < Mesmo;
        }
    }
}
