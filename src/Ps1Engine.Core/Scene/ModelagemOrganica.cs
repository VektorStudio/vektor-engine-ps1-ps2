using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Operações de escultura e deformação orgânica sobre uma <see cref="SceneMesh"/> (suavizar quinas sem murchar,
/// subdividir arredondando, engrossar/afinar ao longo das normais, abaular o meio-termo e pintar vértices para AO/luz
/// Gouraud no PS1).
/// </summary>
public static class ModelagemOrganica
{
    /// <summary>Normal suave normalizada de cada vértice (média das normais das faces incidentes).</summary>
    public static Vector3[] NormaisSuaves(SceneMesh m)
    {
        var acc = new Vector3[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 fn = MeshOps.FaceNormal(m, t);
            float len = fn.Length();
            if (len < 1e-12f) continue;
            Vector3 unit = fn / len;
            acc[t.I0] += unit;
            acc[t.I1] += unit;
            acc[t.I2] += unit;
        }
        for (int i = 0; i < acc.Length; i++)
            acc[i] = acc[i].LengthSquared() > 1e-12f ? Vector3.Normalize(acc[i]) : -Vector3.UnitY;
        return acc;
    }

    private static HashSet<int> AlvosOuTodos(SceneMesh m, MeshEditState s)
    {
        HashSet<int> v = s.AffectedVertices(m);
        if (v.Count > 0) return v;
        return Enumerable.Range(0, m.Positions.Count).ToHashSet();
    }

    /// <summary>
    /// Suavização Taubin (sem encolhimento de volume): cada vértice puxa para a média dos vizinhos (+λ) e compensa (-μ).
    /// Se nada estiver escolhido, suaviza a malha inteira.
    /// </summary>
    public static SceneMesh? Suavizar(SceneMesh m, MeshEditState s, float forca = 0.45f, int passos = 2)
    {
        if (m.Positions.Count == 0 || m.Triangles.Count == 0) return null;
        HashSet<int> targets = AlvosOuTodos(m, s);
        var adj = new HashSet<int>[m.Positions.Count];
        for (int i = 0; i < adj.Length; i++) adj[i] = [];
        foreach (MeshTriangle t in m.Triangles)
        {
            adj[t.I0].Add(t.I1); adj[t.I0].Add(t.I2);
            adj[t.I1].Add(t.I0); adj[t.I1].Add(t.I2);
            adj[t.I2].Add(t.I0); adj[t.I2].Add(t.I1);
        }
        float lambda = Math.Clamp(forca, 0.05f, 0.85f);
        float mu = -lambda * 1.04f;
        void Step(float w)
        {
            Vector3[] snap = [.. m.Positions];
            foreach (int i in targets)
            {
                if (adj[i].Count == 0) continue;
                Vector3 avg = Vector3.Zero;
                foreach (int nb in adj[i]) avg += snap[nb];
                avg /= adj[i].Count;
                m.Positions[i] = snap[i] + (avg - snap[i]) * w;
            }
        }
        for (int p = 0; p < Math.Max(1, passos); p++)
        {
            Step(lambda);
            Step(mu);
        }
        m.Touch();
        return m;
    }

    /// <summary>Subdivide e suaviza com preservação de volume: transforma blocos quadrados em volumes orgânicos.</summary>
    public static SceneMesh? SubdividirSuave(SceneMesh m, MeshEditState s, float forcaSuavizar = 0.5f)
    {
        if (m.Triangles.Count == 0) return null;
        MeshEditState sub = s.Clone();
        if (sub.Count == 0)
        {
            sub.SetMode(MeshSelectMode.Face, m);
            sub.SelectAll(m);
        }
        SceneMesh? r = MeshOps.Subdivide(m, sub);
        if (r == null) return null;
        MeshEditState all = new();
        if (s.Count > 0) all = sub;
        Suavizar(r, all, forcaSuavizar, 2);
        s.CopyFrom(sub);
        return r;
    }

    /// <summary>Engrossa (> 0) ou afina (&lt; 0) deslocando vértices ao longo das normais suaves.</summary>
    public static SceneMesh? Inflar(SceneMesh m, MeshEditState s, float metros)
    {
        if (m.Positions.Count == 0 || MathF.Abs(metros) < 1e-6f) return null;
        HashSet<int> targets = AlvosOuTodos(m, s);
        Vector3[] normals = NormaisSuaves(m);
        foreach (int i in targets)
            m.Positions[i] += normals[i] * metros;
        m.Touch();
        return m;
    }

    /// <summary>
    /// Abaúla ou afunila radialmente ao longo de um eixo (1 = altura Y por padrão):
    /// <paramref name="meioTermo"/> &gt; 0 engrossa o meio (barrigas/músculos); &lt; 0 afina a cintura;
    /// <paramref name="afunilarTopo"/> afina ou alarga as pontas sem deformar o comprimento.
    /// </summary>
    public static SceneMesh? Abaular(SceneMesh m, MeshEditState s, float meioTermo, float afunilarTopo = 0f, int eixo = 1)
    {
        if (m.Positions.Count == 0) return null;
        HashSet<int> targets = AlvosOuTodos(m, s);
        float GetAxis(Vector3 p) => eixo == 0 ? p.X : eixo == 1 ? p.Y : p.Z;
        float lo = targets.Min(i => GetAxis(m.Positions[i]));
        float hi = targets.Max(i => GetAxis(m.Positions[i]));
        float span = hi - lo;
        if (span < 1e-5f) return null;
        Vector3 mean = targets.Aggregate(Vector3.Zero, (acc, i) => acc + m.Positions[i]) / targets.Count;
        foreach (int i in targets)
        {
            Vector3 p = m.Positions[i];
            float t = (GetAxis(p) - lo) / span; // 0..1
            float k = MathF.Max(0.15f, 1f + meioTermo * MathF.Sin(MathF.PI * t) + afunilarTopo * (t - 0.5f) * 2f);
            m.Positions[i] = eixo switch
            {
                0 => new Vector3(p.X, mean.Y + (p.Y - mean.Y) * k, mean.Z + (p.Z - mean.Z) * k),
                1 => new Vector3(mean.X + (p.X - mean.X) * k, p.Y, mean.Z + (p.Z - mean.Z) * k),
                _ => new Vector3(mean.X + (p.X - mean.X) * k, mean.Y + (p.Y - mean.Y) * k, p.Z),
            };
        }
        m.Touch();
        return m;
    }

    /// <summary>
    /// Pincel de cor por vértice (Gouraud / AO Paint): pinta suavemente dentro de <paramref name="raio"/> metros no mundo.
    /// Quando <paramref name="escurecerAo"/> é verdadeiro, escurece progressivamente para criar oclusão de cantos.
    /// Devolve true se algum canto mudou.
    /// </summary>
    public static bool PintarVertices(SceneMesh m, Matrix4x4 world, Vector3 hitWorld, float raio, CorCanto cor, float forca = 0.45f, bool escurecerAo = false)
    {
        if (raio <= 1e-4f || forca <= 0f || m.Triangles.Count == 0) return false;
        float r2 = raio * raio;
        bool mudou = false;
        var worldPos = new Vector3[m.Positions.Count];
        for (int i = 0; i < worldPos.Length; i++) worldPos[i] = Vector3.Transform(m.Positions[i], world);

        CorCanto Mistura(CorCanto atual, float dist2)
        {
            float d = MathF.Sqrt(dist2);
            float w = Math.Clamp(forca * 0.5f * (1f + MathF.Cos(MathF.PI * d / raio)), 0f, 1f);
            if (w <= 1e-4f) return atual;
            mudou = true;
            if (escurecerAo)
            {
                float k = Math.Clamp(1f - w * 0.55f, 0.1f, 1f);
                return new((byte)Math.Round(atual.R * k), (byte)Math.Round(atual.G * k), (byte)Math.Round(atual.B * k));
            }
            return new(
                (byte)Math.Clamp(MathF.Round(atual.R + (cor.R - atual.R) * w), 0, 255),
                (byte)Math.Clamp(MathF.Round(atual.G + (cor.G - atual.G) * w), 0, 255),
                (byte)Math.Clamp(MathF.Round(atual.B + (cor.B - atual.B) * w), 0, 255));
        }

        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            float d0 = Vector3.DistanceSquared(worldPos[t.I0], hitWorld);
            float d1 = Vector3.DistanceSquared(worldPos[t.I1], hitWorld);
            float d2 = Vector3.DistanceSquared(worldPos[t.I2], hitWorld);
            if (d0 >= r2 && d1 >= r2 && d2 >= r2) continue;

            TriangleCores baseCores = t.Cores ?? new TriangleCores(new(t.R, t.G, t.B), new(t.R, t.G, t.B), new(t.R, t.G, t.B));
            CorCanto ca = d0 < r2 ? Mistura(baseCores.A, d0) : baseCores.A;
            CorCanto cb = d1 < r2 ? Mistura(baseCores.B, d1) : baseCores.B;
            CorCanto cc = d2 < r2 ? Mistura(baseCores.C, d2) : baseCores.C;
            m.Triangles[f] = t with
            {
                R = (byte)((ca.R + cb.R + cc.R) / 3),
                G = (byte)((ca.G + cb.G + cc.G) / 3),
                B = (byte)((ca.B + cb.B + cc.B) / 3),
                Cores = new TriangleCores(ca, cb, cc),
            };
        }
        if (mudou) m.Touch();
        return mudou;
    }
}
