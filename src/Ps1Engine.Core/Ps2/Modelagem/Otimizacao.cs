using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>A memória que um modelo ocupa no jogo de PS2: a RAM do EE (a lista de triângulos do modelos_ia.c) e a VRAM do GS (a textura).</summary>
public sealed record MemoriaModelo(int Triangulos, int Vertices, int BytesRam, int BytesVram)
{
    public override string ToString() =>
        $"{Triangulos} triângulos ({Vertices} vértices soltos): {BytesRam / 1024.0:0.0} KB na RAM do EE e {BytesVram / 1024.0:0.0} KB na VRAM do GS";
}

/// <summary>
/// A otimização para o PS2 (item 38, a seção 6 da aba Modelagem 3D), em C# e sem dependência nova:
/// <list type="bullet">
/// <item>a redução de polígonos pelo colapso de arestas com a métrica quádrica (Garland e Heckbert, 1997): cada vértice
/// guarda a soma dos planos das faces dele; a aresta que custa menos é juntada primeiro, no ponto (um dos dois ou o
/// meio) de menor erro; a borda aberta ganha planos perpendiculares de peso alto (ela não encolhe) e um colapso que
/// vira alguma face ao contrário é recusado;</item>
/// <item>a solda dos vértices repetidos (a mesma posição até a tolerância);</item>
/// <item>os 3 níveis de LOD para o <c>lod.c</c> (as frações do <see cref="MeshLod.Ratios"/>);</item>
/// <item>a estimativa de memória antes de importar.</item>
/// </list>
/// </summary>
public static class Otimizacao
{
    /// <summary>Os bytes por vértice na tabela do modelos_ia.c: a posição (3 floats), a cor (3 floats) e o S,T (2 floats).</summary>
    public const int BytesPorVertice = 32;

    /// <summary>Junta os vértices a até <paramref name="tolerancia"/> metros (os triângulos que ficam sem área saem).</summary>
    public static SceneMesh Soldar(SceneMesh m, float tolerancia = 1e-4f)
    {
        var r = new SceneMesh { Name = m.Name };
        var mapa = new int[m.Positions.Count];
        var celula = new Dictionary<(long, long, long), List<int>>();
        float inv = 1f / MathF.Max(tolerancia, 1e-9f);
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            var k = ((long)MathF.Floor(p.X * inv), (long)MathF.Floor(p.Y * inv), (long)MathF.Floor(p.Z * inv));
            int achado = -1;
            for (long dx = -1; dx <= 1 && achado < 0; dx++)
                for (long dy = -1; dy <= 1 && achado < 0; dy++)
                    for (long dz = -1; dz <= 1 && achado < 0; dz++)
                        if (celula.TryGetValue((k.Item1 + dx, k.Item2 + dy, k.Item3 + dz), out var lista))
                            foreach (int j in lista)
                                if (Vector3.DistanceSquared(r.Positions[j], p) <= tolerancia * tolerancia)
                                {
                                    achado = j;
                                    break;
                                }
            if (achado < 0)
            {
                achado = r.Positions.Count;
                r.Positions.Add(p);
                if (!celula.TryGetValue(k, out var l)) celula[k] = l = [];
                l.Add(achado);
            }
            mapa[i] = achado;
        }
        foreach (MeshTriangle t in m.Triangles)
        {
            int a = mapa[t.I0], b = mapa[t.I1], c = mapa[t.I2];
            if (a == b || b == c || a == c) continue;
            r.Triangles.Add(t with { I0 = a, I1 = b, I2 = c });
        }
        return r;
    }

    private struct Quadrica
    {
        public double A00, A01, A02, A03, A11, A12, A13, A22, A23, A33;

        public static Quadrica DoPlano(double a, double b, double c, double d, double peso) => new()
        {
            A00 = peso * a * a, A01 = peso * a * b, A02 = peso * a * c, A03 = peso * a * d,
            A11 = peso * b * b, A12 = peso * b * c, A13 = peso * b * d,
            A22 = peso * c * c, A23 = peso * c * d, A33 = peso * d * d,
        };

        public static Quadrica operator +(Quadrica p, Quadrica q) => new()
        {
            A00 = p.A00 + q.A00, A01 = p.A01 + q.A01, A02 = p.A02 + q.A02, A03 = p.A03 + q.A03,
            A11 = p.A11 + q.A11, A12 = p.A12 + q.A12, A13 = p.A13 + q.A13,
            A22 = p.A22 + q.A22, A23 = p.A23 + q.A23, A33 = p.A33 + q.A33,
        };

        public readonly double Erro(Vector3 v)
        {
            double x = v.X, y = v.Y, z = v.Z;
            return A00 * x * x + 2 * A01 * x * y + 2 * A02 * x * z + 2 * A03 * x
                 + A11 * y * y + 2 * A12 * y * z + 2 * A13 * y
                 + A22 * z * z + 2 * A23 * z + A33;
        }
    }

    /// <summary>
    /// Reduz até <paramref name="alvo"/> triângulos (ou o mínimo que a borda e as faces viradas deixam). A cor e a UV de
    /// cada face vão junto; os vértices que sobram são renumerados.
    /// </summary>
    public static SceneMesh Reduzir(SceneMesh entrada, int alvo)
    {
        SceneMesh m = Soldar(entrada);
        if (m.Triangles.Count <= alvo) return m;
        int nv = m.Positions.Count;
        var pos = m.Positions.ToArray();
        var tris = m.Triangles.ToArray();
        var vivo = Enumerable.Repeat(true, tris.Length).ToArray();
        var vertVivo = Enumerable.Repeat(true, nv).ToArray();
        var faces = Enumerable.Range(0, nv).Select(_ => new HashSet<int>()).ToArray();
        for (int f = 0; f < tris.Length; f++)
            foreach (int v in new[] { tris[f].I0, tris[f].I1, tris[f].I2 }) faces[v].Add(f);
        var q = new Quadrica[nv];
        Vector3 Normal(MeshTriangle t) => Vector3.Cross(pos[t.I1] - pos[t.I0], pos[t.I2] - pos[t.I0]);
        for (int f = 0; f < tris.Length; f++)
        {
            Vector3 n = Normal(tris[f]);
            float area = n.Length();
            if (area < 1e-12f) continue;
            n /= area;
            var k = Quadrica.DoPlano(n.X, n.Y, n.Z, -Vector3.Dot(n, pos[tris[f].I0]), area);
            q[tris[f].I0] += k;
            q[tris[f].I1] += k;
            q[tris[f].I2] += k;
        }
        // a borda: a aresta que só uma face usa ganha um plano perpendicular de peso alto nos dois vértices
        var usoAresta = new Dictionary<(int, int), int>();
        static (int, int) Chave(int a, int b) => a < b ? (a, b) : (b, a);
        foreach (MeshTriangle t in tris)
            foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
                usoAresta[Chave(a, b)] = usoAresta.GetValueOrDefault(Chave(a, b)) + 1;
        float tamanho = Vector3.Distance(pos.Aggregate(Vector3.Min), pos.Aggregate(Vector3.Max));
        double pesoBorda = 1000.0 * MathF.Max(tamanho * tamanho, 1e-6f);
        foreach (MeshTriangle t in tris)
        {
            Vector3 nf = Normal(t);
            if (nf.LengthSquared() < 1e-20f) continue;
            nf = Vector3.Normalize(nf);
            foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
            {
                if (usoAresta[Chave(a, b)] != 1) continue;
                Vector3 e = pos[b] - pos[a];
                if (e.LengthSquared() < 1e-20f) continue;
                Vector3 np = Vector3.Normalize(Vector3.Cross(e, nf));
                var k = Quadrica.DoPlano(np.X, np.Y, np.Z, -Vector3.Dot(np, pos[a]), pesoBorda);
                q[a] += k;
                q[b] += k;
            }
        }
        var versao = new int[nv];
        var fila = new PriorityQueue<(int A, int B, int Va, int Vb, Vector3 P), double>();
        void Por(int a, int b)
        {
            Quadrica s = q[a] + q[b];
            Vector3 meio = (pos[a] + pos[b]) / 2;
            Vector3 melhor = pos[a];
            double e = s.Erro(pos[a]);
            foreach (Vector3 c in new[] { pos[b], meio })
            {
                double ec = s.Erro(c);
                if (ec < e)
                {
                    e = ec;
                    melhor = c;
                }
            }
            fila.Enqueue((a, b, versao[a], versao[b], melhor), e);
        }
        foreach (var (a, b) in usoAresta.Keys) Por(a, b);
        int vivas = tris.Length;
        while (vivas > alvo && fila.TryDequeue(out var c, out _))
        {
            if (!vertVivo[c.A] || !vertVivo[c.B] || versao[c.A] != c.Va || versao[c.B] != c.Vb) continue;
            // as faces que ficam (as de A ou B que não têm os dois): nenhuma pode virar ao contrário nem sumir
            bool ok = true;
            foreach (int f in faces[c.A].Concat(faces[c.B]))
            {
                if (!vivo[f]) continue;
                MeshTriangle t = tris[f];
                bool temA = t.I0 == c.A || t.I1 == c.A || t.I2 == c.A, temB = t.I0 == c.B || t.I1 == c.B || t.I2 == c.B;
                if (temA && temB) continue;
                Vector3 antes = Normal(t);
                Vector3 p0 = pos[t.I0], p1 = pos[t.I1], p2 = pos[t.I2];
                if (t.I0 == c.A || t.I0 == c.B) p0 = c.P;
                if (t.I1 == c.A || t.I1 == c.B) p1 = c.P;
                if (t.I2 == c.A || t.I2 == c.B) p2 = c.P;
                Vector3 depois = Vector3.Cross(p1 - p0, p2 - p0);
                if (Vector3.Dot(antes, depois) <= 0 || depois.LengthSquared() < 1e-24f)
                {
                    ok = false;
                    break;
                }
            }
            if (!ok) continue;
            // B entra em A, no ponto escolhido
            pos[c.A] = c.P;
            q[c.A] += q[c.B];
            vertVivo[c.B] = false;
            versao[c.A]++;
            foreach (int f in faces[c.B].ToList())
            {
                if (!vivo[f]) continue;
                MeshTriangle t = tris[f];
                bool temA = t.I0 == c.A || t.I1 == c.A || t.I2 == c.A;
                if (temA)
                {
                    vivo[f] = false;
                    vivas--;
                    foreach (int v in new[] { t.I0, t.I1, t.I2 }) faces[v].Remove(f);
                    continue;
                }
                tris[f] = t with { I0 = t.I0 == c.B ? c.A : t.I0, I1 = t.I1 == c.B ? c.A : t.I1, I2 = t.I2 == c.B ? c.A : t.I2 };
                faces[c.A].Add(f);
            }
            faces[c.B].Clear();
            // as arestas novas em volta de A
            var vizinhos = new HashSet<int>();
            foreach (int f in faces[c.A])
                foreach (int v in new[] { tris[f].I0, tris[f].I1, tris[f].I2 })
                    if (v != c.A) vizinhos.Add(v);
            foreach (int v in vizinhos) Por(c.A, v);
        }
        var r = new SceneMesh { Name = entrada.Name };
        var novo = new Dictionary<int, int>();
        int Idx(int i)
        {
            if (!novo.TryGetValue(i, out int n))
            {
                n = r.Positions.Count;
                novo[i] = n;
                r.Positions.Add(pos[i]);
            }
            return n;
        }
        for (int f = 0; f < tris.Length; f++)
            if (vivo[f]) r.Triangles.Add(tris[f] with { I0 = Idx(tris[f].I0), I1 = Idx(tris[f].I1), I2 = Idx(tris[f].I2) });
        return r;
    }

    /// <summary>
    /// Reduz malhas gigantes (dezenas ou centenas de milhares de triângulos) via clustering espacial determinístico
    /// em grade 3D adaptativa, preservando cores médias, UVs e caixa delimitadora. Ideal como pré-passe rápido
    /// antes do refino fino por métrica quádrica (Garland-Heckbert).
    /// </summary>
    public static SceneMesh ClusteringEspacial(SceneMesh entrada, int alvoTriangulos)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        alvoTriangulos = Math.Max(4, alvoTriangulos);
        if (entrada.Triangles.Count <= alvoTriangulos || entrada.Positions.Count == 0) return entrada;

        var (mn, mx) = entrada.Bounds();
        Vector3 tam = Vector3.Max(mx - mn, new Vector3(1e-5f));
        float maior = MathF.Max(tam.X, MathF.Max(tam.Y, tam.Z));
        // Estimativa inicial de células por eixo baseada na raiz cúbica da meta de vértices
        double razao = Math.Clamp((double)alvoTriangulos / Math.Max(1, entrada.Triangles.Count), 0.001, 1.0);
        int divisoes = Math.Clamp((int)Math.Round(Math.Cbrt(entrada.Positions.Count * razao) * 1.45), 6, 128);
        SceneMesh melhor = entrada;

        for (int tentativa = 0; tentativa < 6; tentativa++)
        {
            float passo = maior / divisoes;
            var mapaVert = new int[entrada.Positions.Count];
            var acumPos = new List<Vector3>();
            var acumCnt = new List<int>();
            var celula = new Dictionary<(int, int, int), int>();

            for (int i = 0; i < entrada.Positions.Count; i++)
            {
                Vector3 p = entrada.Positions[i];
                var chave = (
                    (int)MathF.Floor((p.X - mn.X) / passo),
                    (int)MathF.Floor((p.Y - mn.Y) / passo),
                    (int)MathF.Floor((p.Z - mn.Z) / passo));
                if (!celula.TryGetValue(chave, out int id))
                {
                    id = acumPos.Count;
                    celula[chave] = id;
                    acumPos.Add(p);
                    acumCnt.Add(1);
                }
                else
                {
                    acumPos[id] += p;
                    acumCnt[id]++;
                }
                mapaVert[i] = id;
            }

            var cand = new SceneMesh { Name = entrada.Name, SourceImage = entrada.SourceImage };
            for (int i = 0; i < acumPos.Count; i++) cand.Positions.Add(acumPos[i] / acumCnt[i]);
            var vistos = new HashSet<(int, int, int)>();
            foreach (MeshTriangle t in entrada.Triangles)
            {
                int a = mapaVert[t.I0], b = mapaVert[t.I1], c = mapaVert[t.I2];
                if (a == b || b == c || a == c) continue;
                int x = Math.Min(a, Math.Min(b, c));
                int z = Math.Max(a, Math.Max(b, c));
                int y = a + b + c - x - z;
                if (!vistos.Add((x, y, z))) continue;
                cand.Triangles.Add(t with { I0 = a, I1 = b, I2 = c });
            }

            if (cand.Triangles.Count >= 4) melhor = cand;
            if (cand.Triangles.Count <= alvoTriangulos * 1.4 && cand.Triangles.Count >= alvoTriangulos * 0.45) break;
            if (cand.Triangles.Count > alvoTriangulos * 1.4) divisoes = Math.Max(4, (int)(divisoes * 0.72));
            else divisoes = Math.Min(192, (int)(divisoes * 1.32) + 1);
        }
        return melhor;
    }

    /// <summary>
    /// Redução de polígonos preservando qualidade para o hardware do PS2:
    /// combina clustering espacial (somente se a malha for muito densa) + métrica quádrica Garland-Heckbert
    /// protegendo bordas abertas, quinas vivas (creases acima de <paramref name="anguloQuinaGraus"/>) e costuras de UV.
    /// </summary>
    public static SceneMesh ReduzirQualidade(SceneMesh entrada, int alvo, bool preservarQuinas = true, bool preservarUvSeams = true, float anguloQuinaGraus = 50f)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        alvo = Math.Max(4, alvo);
        SceneMesh baseMalha = entrada;
        if (baseMalha.Triangles.Count > 25_000)
            baseMalha = ClusteringEspacial(baseMalha, Math.Min(baseMalha.Triangles.Count, Math.Max(alvo * 3, 6000)));
        if (baseMalha.Triangles.Count <= alvo) return Soldar(baseMalha);

        SceneMesh m = Soldar(baseMalha);
        if (m.Triangles.Count <= alvo) return m;

        int nv = m.Positions.Count;
        var pos = m.Positions.ToArray();
        var tris = m.Triangles.ToArray();
        var vivo = Enumerable.Repeat(true, tris.Length).ToArray();
        var vertVivo = Enumerable.Repeat(true, nv).ToArray();
        var faces = Enumerable.Range(0, nv).Select(_ => new HashSet<int>()).ToArray();
        for (int f = 0; f < tris.Length; f++)
            foreach (int v in new[] { tris[f].I0, tris[f].I1, tris[f].I2 }) faces[v].Add(f);

        var q = new Quadrica[nv];
        Vector3 Normal(MeshTriangle t) => Vector3.Cross(pos[t.I1] - pos[t.I0], pos[t.I2] - pos[t.I0]);
        for (int f = 0; f < tris.Length; f++)
        {
            Vector3 n = Normal(tris[f]);
            float area = n.Length();
            if (area < 1e-12f) continue;
            n /= area;
            var k = Quadrica.DoPlano(n.X, n.Y, n.Z, -Vector3.Dot(n, pos[tris[f].I0]), area);
            q[tris[f].I0] += k;
            q[tris[f].I1] += k;
            q[tris[f].I2] += k;
        }

        static (int, int) Chave(int a, int b) => a < b ? (a, b) : (b, a);
        var facesAresta = new Dictionary<(int, int), List<(int Face, Vector2? UvA, Vector2? UvB)>>();
        for (int f = 0; f < tris.Length; f++)
        {
            MeshTriangle t = tris[f];
            (int A, int B, Vector2? Ua, Vector2? Ub)[] arestas =
            [
                (t.I0, t.I1, t.Uv?.A, t.Uv?.B),
                (t.I1, t.I2, t.Uv?.B, t.Uv?.C),
                (t.I2, t.I0, t.Uv?.C, t.Uv?.A)
            ];
            foreach (var (a, b, ua, ub) in arestas)
            {
                var ch = Chave(a, b);
                if (!facesAresta.TryGetValue(ch, out var l)) facesAresta[ch] = l = [];
                l.Add(a < b ? (f, ua, ub) : (f, ub, ua));
            }
        }

        float tamanho = Vector3.Distance(pos.Aggregate(Vector3.Min), pos.Aggregate(Vector3.Max));
        double diag2 = MathF.Max(tamanho * tamanho, 1e-6f);
        double pesoBorda = 1000.0 * diag2;
        double pesoQuina = 250.0 * diag2;
        double pesoUv = 180.0 * diag2;
        float cosQuina = MathF.Cos(anguloQuinaGraus * MathF.PI / 180f);

        foreach (var ((a, b), lista) in facesAresta)
        {
            Vector3 e = pos[b] - pos[a];
            if (e.LengthSquared() < 1e-20f) continue;

            double pesoExtra = 0.0;
            if (lista.Count == 1) pesoExtra = pesoBorda;
            else if (lista.Count == 2)
            {
                if (preservarQuinas)
                {
                    Vector3 n0 = Normal(tris[lista[0].Face]);
                    Vector3 n1 = Normal(tris[lista[1].Face]);
                    if (n0.LengthSquared() > 1e-20f && n1.LengthSquared() > 1e-20f &&
                        Vector3.Dot(Vector3.Normalize(n0), Vector3.Normalize(n1)) < cosQuina)
                        pesoExtra = Math.Max(pesoExtra, pesoQuina);
                }
                if (preservarUvSeams && lista[0].UvA is { } u0a && lista[1].UvA is { } u1a &&
                    lista[0].UvB is { } u0b && lista[1].UvB is { } u1b)
                {
                    if (Vector2.DistanceSquared(u0a, u1a) > 1e-4f || Vector2.DistanceSquared(u0b, u1b) > 1e-4f)
                        pesoExtra = Math.Max(pesoExtra, pesoUv);
                }
            }
            if (pesoExtra <= 0.0) continue;

            Vector3 nf = Normal(tris[lista[0].Face]);
            if (nf.LengthSquared() < 1e-20f) continue;
            nf = Vector3.Normalize(nf);
            Vector3 np = Vector3.Cross(e, nf);
            if (np.LengthSquared() < 1e-20f) continue;
            np = Vector3.Normalize(np);
            var k = Quadrica.DoPlano(np.X, np.Y, np.Z, -Vector3.Dot(np, pos[a]), pesoExtra);
            q[a] += k;
            q[b] += k;
        }

        var versao = new int[nv];
        var fila = new PriorityQueue<(int A, int B, int Va, int Vb, Vector3 P), double>();
        void Por(int a, int b)
        {
            Quadrica s = q[a] + q[b];
            Vector3 meio = (pos[a] + pos[b]) * 0.5f;
            Vector3 melhor = pos[a];
            double e = s.Erro(pos[a]);
            foreach (Vector3 c in new[] { pos[b], meio })
            {
                double ec = s.Erro(c);
                if (ec < e) { e = ec; melhor = c; }
            }
            fila.Enqueue((a, b, versao[a], versao[b], melhor), e);
        }
        foreach (var (a, b) in facesAresta.Keys) Por(a, b);

        int vivas = tris.Length;
        while (vivas > alvo && fila.TryDequeue(out var c, out _))
        {
            if (!vertVivo[c.A] || !vertVivo[c.B] || versao[c.A] != c.Va || versao[c.B] != c.Vb) continue;
            bool ok = true;
            foreach (int f in faces[c.A].Concat(faces[c.B]))
            {
                if (!vivo[f]) continue;
                MeshTriangle t = tris[f];
                bool temA = t.I0 == c.A || t.I1 == c.A || t.I2 == c.A;
                bool temB = t.I0 == c.B || t.I1 == c.B || t.I2 == c.B;
                if (temA && temB) continue;
                Vector3 antes = Normal(t);
                Vector3 p0 = t.I0 == c.A || t.I0 == c.B ? c.P : pos[t.I0];
                Vector3 p1 = t.I1 == c.A || t.I1 == c.B ? c.P : pos[t.I1];
                Vector3 p2 = t.I2 == c.A || t.I2 == c.B ? c.P : pos[t.I2];
                Vector3 depois = Vector3.Cross(p1 - p0, p2 - p0);
                if (Vector3.Dot(antes, depois) <= 0 || depois.LengthSquared() < 1e-24f) { ok = false; break; }
            }
            if (!ok) continue;

            pos[c.A] = c.P;
            q[c.A] += q[c.B];
            vertVivo[c.B] = false;
            versao[c.A]++;
            foreach (int f in faces[c.B].ToList())
            {
                if (!vivo[f]) continue;
                MeshTriangle t = tris[f];
                bool temA = t.I0 == c.A || t.I1 == c.A || t.I2 == c.A;
                if (temA)
                {
                    vivo[f] = false;
                    vivas--;
                    foreach (int v in new[] { t.I0, t.I1, t.I2 }) faces[v].Remove(f);
                    continue;
                }
                tris[f] = t with { I0 = t.I0 == c.B ? c.A : t.I0, I1 = t.I1 == c.B ? c.A : t.I1, I2 = t.I2 == c.B ? c.A : t.I2 };
                faces[c.A].Add(f);
            }
            faces[c.B].Clear();
            var vizinhos = new HashSet<int>();
            foreach (int f in faces[c.A])
                foreach (int v in new[] { tris[f].I0, tris[f].I1, tris[f].I2 })
                    if (v != c.A) vizinhos.Add(v);
            foreach (int v in vizinhos) Por(c.A, v);
        }

        var r = new SceneMesh { Name = entrada.Name, SourceImage = entrada.SourceImage };
        var novo = new Dictionary<int, int>();
        int Idx(int i)
        {
            if (!novo.TryGetValue(i, out int n))
            {
                n = r.Positions.Count;
                novo[i] = n;
                r.Positions.Add(pos[i]);
            }
            return n;
        }
        for (int f = 0; f < tris.Length; f++)
            if (vivo[f]) r.Triangles.Add(tris[f] with { I0 = Idx(tris[f].I0), I1 = Idx(tris[f].I1), I2 = Idx(tris[f].I2) });
        return r;
    }

    /// <summary>Os 3 níveis de LOD (as frações do MeshLod.Ratios dos triângulos do modelo).</summary>
    public static List<SceneMesh> Lods(SceneMesh m) => [.. MeshLod.Ratios.Select(f => Reduzir(m, Math.Max(4, (int)(m.Triangles.Count * f))))];

    /// <summary>
    /// A memória do modelo no jogo: na RAM, cada triângulo leva 3 vértices soltos de <see cref="BytesPorVertice"/> bytes
    /// (a lista do modelos_ia.c); na VRAM, a textura de 8 bits (ou 4) do lado dado com a paleta (a mesma conta do CarregarUma).
    /// </summary>
    public static MemoriaModelo Memoria(SceneMesh m, int ladoTextura = 0, int bitsTextura = 8)
    {
        int tri = m.Triangles.Count, vert = tri * 3;
        int vram = ladoTextura <= 0 ? 0 : new Ps2Projeto.Ps2Textura(ladoTextura, [], [], bitsTextura).BytesVram;
        return new MemoriaModelo(tri, vert, vert * BytesPorVertice, vram);
    }
}
