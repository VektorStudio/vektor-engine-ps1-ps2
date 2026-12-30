using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>O que o clique escolhe no Modo Edição (teclas 1, 2 e 3 do Blender).</summary>
public enum MeshSelectMode
{
    Vertex,
    Face,

    /// <summary>
    /// Item 2 das ferramentas estilo Blender (04/11/2026): o clique escolhe a aresta mais perto, guardada como os seus
    /// 2 vértices (uma aresta está escolhida quando os 2 vértices dela estão). G/R/S, o chanfro e o corte em laço usam.
    /// </summary>
    Edge,
}

/// <summary>
/// Estado do Modo Edição (Tab no Blender) de um objeto: modo de seleção e os vértices/faces escolhidos (índices da
/// malha do objeto). No modo vértice valem os vértices; no modo face valem as faces (e os vértices delas).
/// </summary>
public sealed class MeshEditState
{
    public Guid ObjectId { get; init; }
    public MeshSelectMode Mode { get; private set; } = MeshSelectMode.Vertex;
    public HashSet<int> Vertices { get; } = [];
    public HashSet<int> Faces { get; } = [];

    /// <summary>
    /// H / Shift+H / Alt+H (item 2): as faces escondidas só no Modo Edição, para mexer no que está atrás. Não vão para o
    /// histórico nem para o arquivo; não são desenhadas, não se escolhem e o "escolher tudo" as pula. Uma operação que
    /// muda o número de faces mostra tudo de novo (os números das faces mudam).
    /// </summary>
    public HashSet<int> Ocultas { get; } = [];

    public MeshEditState Clone()
    {
        var c = new MeshEditState { ObjectId = ObjectId, Mode = Mode };
        c.Vertices.UnionWith(Vertices);
        c.Faces.UnionWith(Faces);
        c.Ocultas.UnionWith(Ocultas);
        return c;
    }

    /// <summary>H: esconde as faces escolhidas (com <paramref name="outras"/>, Shift+H, as que não estão escolhidas).</summary>
    public int Ocultar(SceneMesh mesh, bool outras)
    {
        HashSet<int> regiao = MeshOps.RegionFaces(mesh, this);
        if (PorVertices && !outras)
        {
            // no modo vértice esconde também as faces que tocam um vértice escolhido
            for (int f = 0; f < mesh.Triangles.Count; f++)
            {
                MeshTriangle t = mesh.Triangles[f];
                if (Vertices.Contains(t.I0) || Vertices.Contains(t.I1) || Vertices.Contains(t.I2)) regiao.Add(f);
            }
        }
        int antes = Ocultas.Count;
        for (int f = 0; f < mesh.Triangles.Count; f++)
            if (regiao.Contains(f) != outras) Ocultas.Add(f);
        Clear();
        return Ocultas.Count - antes;
    }

    /// <summary>Os vértices que só aparecem em faces escondidas (somem junto).</summary>
    public HashSet<int> VerticesOcultos(SceneMesh mesh)
    {
        if (Ocultas.Count == 0) return [];
        var vistos = new HashSet<int>();
        var todos = new HashSet<int>();
        for (int f = 0; f < mesh.Triangles.Count; f++)
        {
            MeshTriangle t = mesh.Triangles[f];
            todos.UnionWith([t.I0, t.I1, t.I2]);
            if (!Ocultas.Contains(f)) vistos.UnionWith([t.I0, t.I1, t.I2]);
        }
        todos.ExceptWith(vistos);
        return todos;
    }

    public void CopyFrom(MeshEditState s)
    {
        Ocultas.Clear();
        Ocultas.UnionWith(s.Ocultas);
        Mode = s.Mode;
        Vertices.Clear();
        Vertices.UnionWith(s.Vertices);
        Faces.Clear();
        Faces.UnionWith(s.Faces);
    }

    /// <summary>A seleção mora nos vértices (modos vértice e aresta) e não nas faces.</summary>
    public bool PorVertices => Mode != MeshSelectMode.Face;

    /// <summary>Quantos itens estão escolhidos no modo atual (no modo aresta, os vértices).</summary>
    public int Count => PorVertices ? Vertices.Count : Faces.Count;

    /// <summary>Troca o modo convertendo a seleção como o Blender: faces → os vértices delas; vértices → as faces completas.</summary>
    public void SetMode(MeshSelectMode mode, SceneMesh mesh)
    {
        if (mode == Mode) return;
        if (mode != MeshSelectMode.Face)
        {
            if (Mode != MeshSelectMode.Face)
            {
                Mode = mode; // vértice ↔ aresta: os mesmos vértices
                return;
            }
            Vertices.Clear();
            Vertices.UnionWith(MeshOps.VerticesOf(mesh, Faces));
        }
        else
        {
            Faces.Clear();
            for (int f = 0; f < mesh.Triangles.Count; f++)
            {
                MeshTriangle t = mesh.Triangles[f];
                if (Vertices.Contains(t.I0) && Vertices.Contains(t.I1) && Vertices.Contains(t.I2)) Faces.Add(f);
            }
        }
        Mode = mode;
    }

    /// <summary>Vértices que G/R/S movem.</summary>
    public HashSet<int> AffectedVertices(SceneMesh mesh) =>
        PorVertices ? [.. Vertices] : MeshOps.VerticesOf(mesh, Faces);

    public void Clear()
    {
        Vertices.Clear();
        Faces.Clear();
    }

    public void SelectAll(SceneMesh mesh)
    {
        Clear();
        if (PorVertices)
        {
            Vertices.UnionWith(Enumerable.Range(0, mesh.Positions.Count));
            Vertices.ExceptWith(VerticesOcultos(mesh));
        }
        else
        {
            Faces.UnionWith(Enumerable.Range(0, mesh.Triangles.Count));
            Faces.ExceptWith(Ocultas);
        }
    }

    public void Invert(SceneMesh mesh)
    {
        HashSet<int> set = PorVertices ? Vertices : Faces;
        int n = PorVertices ? mesh.Positions.Count : mesh.Triangles.Count;
        var inv = Enumerable.Range(0, n).Where(i => !set.Contains(i)).ToList();
        set.Clear();
        set.UnionWith(inv);
    }

    /// <summary>Clique: escolhe só este item; com Shift, alterna.</summary>
    public void Pick(int index, bool toggle)
    {
        HashSet<int> set = PorVertices ? Vertices : Faces;
        if (!toggle)
        {
            Clear();
            set.Add(index);
        }
        else if (!set.Remove(index))
        {
            set.Add(index);
        }
    }

    /// <summary>Clique no modo aresta: escolhe só os 2 vértices dela; com Shift, alterna a aresta.</summary>
    public void PickAresta(int a, int b, bool toggle)
    {
        if (!toggle) Clear();
        if (toggle && Vertices.Contains(a) && Vertices.Contains(b))
        {
            Vertices.Remove(a);
            Vertices.Remove(b);
            return;
        }
        Vertices.Add(a);
        Vertices.Add(b);
    }

    /// <summary>Tira índices que não existem mais (depois de desfazer, por exemplo).</summary>
    public void Prune(SceneMesh mesh)
    {
        Ocultas.RemoveWhere(f => f < 0 || f >= mesh.Triangles.Count);
        Vertices.RemoveWhere(v => v < 0 || v >= mesh.Positions.Count);
        Faces.RemoveWhere(f => f < 0 || f >= mesh.Triangles.Count);
    }
}

/// <summary>
/// Operações do Modo Edição sobre uma malha de triângulos (a malha do PS1 é de triângulos lisos com cor por face).
/// Cada operação recebe uma cópia da malha e do estado, altera os dois e devolve a malha, ou null quando não há o
/// que fazer (o chamador então não grava nada no histórico). Atalhos conferidos no keymap do Blender
/// (<c>km_edit_mesh</c>): E extrudar, F criar face, M mesclar, X/Delete apagar, Shift+D duplicar, L/Ctrl+L ligados.
/// A orientação (ordem dos vértices) segue a do motor: normal = (v1−v0)×(v2−v0) para fora, que o jogo testa com o
/// NCLIP da GTE.
/// </summary>
public static class MeshOps
{
    public static readonly (byte R, byte G, byte B) DefaultColor = (180, 180, 180);

    private static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

    public static HashSet<int> VerticesOf(SceneMesh m, IEnumerable<int> faces)
    {
        var v = new HashSet<int>();
        foreach (int f in faces)
        {
            if (f < 0 || f >= m.Triangles.Count) continue;
            MeshTriangle t = m.Triangles[f];
            v.Add(t.I0);
            v.Add(t.I1);
            v.Add(t.I2);
        }
        return v;
    }

    /// <summary>Faces da seleção: no modo face, as escolhidas; no modo vértice, as que têm os 3 vértices escolhidos.</summary>
    public static HashSet<int> RegionFaces(SceneMesh m, MeshEditState s)
    {
        if (s.Mode == MeshSelectMode.Face) return [.. s.Faces.Where(f => f >= 0 && f < m.Triangles.Count)];
        var r = new HashSet<int>();
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            if (s.Vertices.Contains(t.I0) && s.Vertices.Contains(t.I1) && s.Vertices.Contains(t.I2)) r.Add(f);
        }
        return r;
    }

    /// <summary>Vértices da seleção (modo vértice: os escolhidos; modo face: os das faces).</summary>
    public static HashSet<int> SelectedVertices(SceneMesh m, MeshEditState s) => s.AffectedVertices(m);

    public static Vector3 FaceNormal(SceneMesh m, MeshTriangle t) =>
        Vector3.Cross(m.Positions[t.I1] - m.Positions[t.I0], m.Positions[t.I2] - m.Positions[t.I0]);

    /// <summary>Tira vértices sem nenhum triângulo e renumera; devolve o mapa antigo → novo (−1 = removido).</summary>
    public static int[] Compact(SceneMesh m, MeshEditState? s = null)
    {
        var used = new bool[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            used[t.I0] = used[t.I1] = used[t.I2] = true;
        }
        var map = new int[m.Positions.Count];
        var pos = new List<Vector3>();
        for (int i = 0; i < used.Length; i++)
        {
            map[i] = used[i] ? pos.Count : -1;
            if (used[i]) pos.Add(m.Positions[i]);
        }
        var tris = m.Triangles.Select(t => t with { I0 = map[t.I0], I1 = map[t.I1], I2 = map[t.I2] }).ToList();
        m.Positions.Clear();
        m.Positions.AddRange(pos);
        m.Triangles.Clear();
        m.Triangles.AddRange(tris);
        if (s != null)
        {
            var v = s.Vertices.Where(i => i < map.Length && map[i] >= 0).Select(i => map[i]).ToList();
            s.Vertices.Clear();
            s.Vertices.UnionWith(v);
        }
        m.Touch();
        return map;
    }

    /// <summary>X / Delete: modo vértice apaga os vértices (e as faces que os usam); modo face apaga as faces.</summary>
    public static SceneMesh? Delete(SceneMesh m, MeshEditState s)
    {
        int before = m.Triangles.Count;
        var keep = new List<MeshTriangle>();
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            bool remove = s.PorVertices
                ? s.Vertices.Contains(t.I0) || s.Vertices.Contains(t.I1) || s.Vertices.Contains(t.I2)
                : s.Faces.Contains(f);
            if (!remove) keep.Add(t);
        }
        bool loose = s.PorVertices && s.Vertices.Count > 0;
        if (keep.Count == before && !loose) return null;
        m.Triangles.Clear();
        m.Triangles.AddRange(keep);
        s.Clear();
        Compact(m, s);
        return m;
    }

    /// <summary>
    /// E: extrudar a região escolhida. As faces escolhidas ganham vértices novos (no mesmo lugar) e cada aresta da
    /// borda da região ganha uma parede de 2 triângulos ligando o antigo ao novo, na cor da face. Depois disso o
    /// chamador move a região ao longo de <paramref name="normal"/> (média das normais da região, no espaço local).
    /// </summary>
    public static SceneMesh? Extrude(SceneMesh m, MeshEditState s, out Vector3 normal)
    {
        normal = Vector3.Zero;
        HashSet<int> region = RegionFaces(m, s);
        if (region.Count == 0 && s.Mode == MeshSelectMode.Edge && s.Vertices.Count >= 2)
        {
            var seen = new HashSet<(int, int)>();
            var edges = new List<(int A, int B, int Owner)>();
            for (int f = 0; f < m.Triangles.Count; f++)
            {
                MeshTriangle t = m.Triangles[f];
                foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (s.Vertices.Contains(a) && s.Vertices.Contains(b) && seen.Add(key))
                        edges.Add((a, b, f));
                }
            }
            if (edges.Count == 0) return null;
            var edgeMap = new Dictionary<int, int>();
            int NewEdgeV(int v)
            {
                if (!edgeMap.TryGetValue(v, out int n))
                {
                    n = m.Positions.Count;
                    m.Positions.Add(m.Positions[v]);
                    edgeMap[v] = n;
                }
                return n;
            }
            foreach (var (a, b, fOwner) in edges)
            {
                MeshTriangle owner = m.Triangles[fOwner];
                int na = NewEdgeV(a), nb = NewEdgeV(b);
                m.Triangles.Add(owner with { I0 = b, I1 = a, I2 = na, Uv = null, Cores = null });
                m.Triangles.Add(owner with { I0 = b, I1 = na, I2 = nb, Uv = null, Cores = null });
                if (m.Faixas != null)
                {
                    byte fx = fOwner < m.Faixas.Count ? m.Faixas[fOwner] : (byte)0;
                    m.Faixas.Add(fx);
                    m.Faixas.Add(fx);
                }
                normal += FaceNormal(m, owner);
            }
            normal = normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : Vector3.UnitY * -1;
            s.Vertices.Clear();
            s.Vertices.UnionWith(edgeMap.Values);
            s.Faces.Clear();
            m.Touch();
            return m;
        }
        if (region.Count == 0 && s.Mode == MeshSelectMode.Vertex && s.Vertices.Count >= 1)
        {
            var vertMap = new Dictionary<int, int>();
            foreach (int v in s.Vertices.Where(i => i >= 0 && i < m.Positions.Count).OrderBy(x => x))
            {
                int n = m.Positions.Count;
                m.Positions.Add(m.Positions[v]);
                vertMap[v] = n;
                foreach (MeshTriangle t in m.Triangles)
                {
                    if (t.I0 == v || t.I1 == v || t.I2 == v) normal += FaceNormal(m, t);
                }
            }
            if (vertMap.Count == 0) return null;
            normal = normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : Vector3.UnitY * -1;
            s.Vertices.Clear();
            s.Vertices.UnionWith(vertMap.Values);
            s.Faces.Clear();
            m.Touch();
            return m;
        }
        if (region.Count == 0) return null;
        var directed = new HashSet<(int, int)>();
        foreach (int f in region)
        {
            MeshTriangle t = m.Triangles[f];
            directed.Add((t.I0, t.I1));
            directed.Add((t.I1, t.I2));
            directed.Add((t.I2, t.I0));
            normal += FaceNormal(m, t);
        }
        var map = new Dictionary<int, int>();
        int New(int v)
        {
            if (!map.TryGetValue(v, out int n))
            {
                n = m.Positions.Count;
                m.Positions.Add(m.Positions[v]);
                map[v] = n;
            }
            return n;
        }
        var sides = new List<MeshTriangle>();
        foreach (int f in region.OrderBy(x => x))
        {
            MeshTriangle t = m.Triangles[f];
            foreach (var (a, b) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
            {
                if (directed.Contains((b, a))) continue; // aresta interna da região
                int na = New(a), nb = New(b);
                // as paredes novas não têm ilha de UV: ficam na projeção automática
                sides.Add(t with { I0 = a, I1 = b, I2 = nb, Uv = null });
                sides.Add(t with { I0 = a, I1 = nb, I2 = na, Uv = null });
            }
        }
        foreach (int f in region)
        {
            MeshTriangle t = m.Triangles[f];
            m.Triangles[f] = t with { I0 = New(t.I0), I1 = New(t.I1), I2 = New(t.I2) };
        }
        m.Triangles.AddRange(sides);
        normal = normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : Vector3.UnitY * -1;
        s.Vertices.Clear();
        s.Vertices.UnionWith(map.Values);
        s.Faces.Clear();
        s.Faces.UnionWith(region);
        m.Touch();
        return m;
    }

    /// <summary>
    /// F: cria uma face com 3 vértices escolhidos (ou 2 triângulos com 4). A face fica de frente para quem olha
    /// (<paramref name="viewForward"/>, direção da câmera no espaço local); a cor vem de uma face vizinha.
    /// </summary>
    public static SceneMesh? Fill(SceneMesh m, MeshEditState s, Vector3 viewForward)
    {
        List<int> v = [.. SelectedVertices(m, s).OrderBy(i => i)];
        if (v.Count is not (3 or 4)) return null;
        if (v.Count == 4)
        {
            Vector3 c = v.Aggregate(Vector3.Zero, (acc, i) => acc + m.Positions[i]) / 4;
            Vector3 n = Vector3.Zero;
            for (int i = 0; i < 4; i++) n += Vector3.Cross(m.Positions[v[i]] - c, m.Positions[v[(i + 1) % 4]] - c);
            if (n.LengthSquared() < 1e-12f) n = Vector3.Cross(m.Positions[v[1]] - m.Positions[v[0]], m.Positions[v[2]] - m.Positions[v[0]]);
            if (n.LengthSquared() < 1e-12f) return null;
            Vector3 u = m.Positions[v[0]] - c;
            u -= Vector3.Normalize(n) * Vector3.Dot(u, Vector3.Normalize(n));
            if (u.LengthSquared() < 1e-12f) return null;
            u = Vector3.Normalize(u);
            Vector3 w = Vector3.Cross(Vector3.Normalize(n), u);
            v = [.. v.OrderBy(i => MathF.Atan2(Vector3.Dot(m.Positions[i] - c, w), Vector3.Dot(m.Positions[i] - c, u)))];
        }
        var set = v.ToHashSet();
        // já existe face sobre estes vértices? (preencher de novo não duplica)
        if (m.Triangles.Any(t => set.Contains(t.I0) && set.Contains(t.I1) && set.Contains(t.I2))) return null;
        (byte R, byte G, byte B) col = DefaultColor;
        foreach (MeshTriangle t in m.Triangles)
        {
            int shared = (set.Contains(t.I0) ? 1 : 0) + (set.Contains(t.I1) ? 1 : 0) + (set.Contains(t.I2) ? 1 : 0);
            if (shared >= 2)
            {
                col = (t.R, t.G, t.B);
                break;
            }
        }
        var tris = new List<MeshTriangle> { new(v[0], v[1], v[2], col.R, col.G, col.B) };
        if (v.Count == 4) tris.Add(new MeshTriangle(v[0], v[2], v[3], col.R, col.G, col.B));
        Vector3 total = tris.Aggregate(Vector3.Zero, (acc, t) => acc + FaceNormal(m, t));
        if (total.LengthSquared() < 1e-12f) return null; // vértices em linha: não dá face
        if (Vector3.Dot(total, viewForward) > 0) tris = [.. tris.Select(t => t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() })];
        int first = m.Triangles.Count;
        m.Triangles.AddRange(tris);
        s.Faces.Clear();
        s.Faces.UnionWith(Enumerable.Range(first, tris.Count));
        s.Vertices.Clear();
        s.Vertices.UnionWith(v);
        m.Touch();
        return m;
    }

    /// <summary>M → "No centro": junta os vértices escolhidos num só, no centro deles; faces que somem são tiradas.</summary>
    public static SceneMesh? MergeAtCenter(SceneMesh m, MeshEditState s)
    {
        List<int> v = [.. SelectedVertices(m, s).OrderBy(i => i)];
        if (v.Count < 2) return null;
        int target = v[0];
        Vector3 c = v.Aggregate(Vector3.Zero, (acc, i) => acc + m.Positions[i]) / v.Count;
        m.Positions[target] = c;
        var set = v.ToHashSet();
        int R(int i) => set.Contains(i) ? target : i;
        var tris = m.Triangles.Select(t => t with { I0 = R(t.I0), I1 = R(t.I1), I2 = R(t.I2) })
            .Where(t => t.I0 != t.I1 && t.I1 != t.I2 && t.I2 != t.I0).ToList();
        m.Triangles.Clear();
        m.Triangles.AddRange(tris);
        s.Clear();
        s.Vertices.Add(target); // o Compact renumera
        Compact(m, s);
        return m;
    }

    /// <summary>Shift+D: copia as faces escolhidas (com vértices próprios); a cópia fica escolhida para mover.</summary>
    public static SceneMesh? Duplicate(SceneMesh m, MeshEditState s)
    {
        HashSet<int> region = RegionFaces(m, s);
        if (region.Count == 0) return null;
        var map = new Dictionary<int, int>();
        int New(int i)
        {
            if (!map.TryGetValue(i, out int n))
            {
                n = m.Positions.Count;
                m.Positions.Add(m.Positions[i]);
                map[i] = n;
            }
            return n;
        }
        int first = m.Triangles.Count;
        foreach (int f in region.OrderBy(x => x))
        {
            MeshTriangle t = m.Triangles[f];
            m.Triangles.Add(t with { I0 = New(t.I0), I1 = New(t.I1), I2 = New(t.I2) });
        }
        s.Faces.Clear();
        s.Faces.UnionWith(Enumerable.Range(first, m.Triangles.Count - first));
        s.Vertices.Clear();
        s.Vertices.UnionWith(map.Values);
        m.Touch();
        return m;
    }

    /// <summary>Alt+N → Virar: inverte a ordem dos vértices (a face passa a olhar para o outro lado; o PS1 desenha só a frente).</summary>
    public static SceneMesh? Flip(SceneMesh m, MeshEditState s)
    {
        HashSet<int> region = RegionFaces(m, s);
        if (region.Count == 0) return null;
        foreach (int f in region)
        {
            MeshTriangle t = m.Triangles[f];
            m.Triangles[f] = t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() };
        }
        m.Touch();
        return m;
    }

    /// <summary>Pinta as faces escolhidas (cor por face, como o TMD liso do PS1).</summary>
    public static SceneMesh? Paint(SceneMesh m, MeshEditState s, byte r, byte g, byte b)
    {
        HashSet<int> region = RegionFaces(m, s);
        if (region.Count == 0) return null;
        foreach (int f in region) m.Triangles[f] = m.Triangles[f] with { R = r, G = g, B = b };
        m.Touch();
        return m;
    }

    /// <summary>
    /// Subdividir: cada face escolhida vira 4 (pontos médios das arestas). As vizinhas que encostam numa aresta
    /// dividida também são divididas (em 2 ou 3), para não abrir fresta em T.
    /// </summary>
    public static SceneMesh? Subdivide(SceneMesh m, MeshEditState s)
    {
        HashSet<int> region = RegionFaces(m, s);
        if (region.Count == 0) return null;
        var split = new HashSet<(int, int)>();
        foreach (int f in region)
        {
            MeshTriangle t = m.Triangles[f];
            split.Add(Key(t.I0, t.I1));
            split.Add(Key(t.I1, t.I2));
            split.Add(Key(t.I2, t.I0));
        }
        var mids = new Dictionary<(int, int), int>();
        var parents = new Dictionary<int, (int, int)>(); // vértice do meio -> as pontas (para a UV do meio)
        int Mid(int a, int b)
        {
            var k = Key(a, b);
            if (!mids.TryGetValue(k, out int n))
            {
                n = m.Positions.Count;
                parents[n] = (a, b);
                m.Positions.Add((m.Positions[a] + m.Positions[b]) * 0.5f);
                mids[k] = n;
            }
            return n;
        }
        var result = new List<MeshTriangle>();
        var selected = new List<int>();
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            int[] v = [t.I0, t.I1, t.I2];
            bool[] cut = [split.Contains(Key(v[0], v[1])), split.Contains(Key(v[1], v[2])), split.Contains(Key(v[2], v[0]))];
            // a UV de um canto ou de um meio de aresta deste triângulo
            Vector2 U(int idx) => idx == v[0] ? t.Uv!.Value.A : idx == v[1] ? t.Uv!.Value.B : idx == v[2] ? t.Uv!.Value.C
                : parents.TryGetValue(idx, out var pq) ? (U(pq.Item1) + U(pq.Item2)) * 0.5f : Vector2.Zero;
            int k = cut.Count(c => c);
            int start = result.Count;
            if (k == 0)
            {
                result.Add(t);
            }
            else if (k == 3)
            {
                int m01 = Mid(v[0], v[1]), m12 = Mid(v[1], v[2]), m20 = Mid(v[2], v[0]);
                result.Add(t with { I0 = v[0], I1 = m01, I2 = m20 });
                result.Add(t with { I0 = m01, I1 = v[1], I2 = m12 });
                result.Add(t with { I0 = m20, I1 = m12, I2 = v[2] });
                result.Add(t with { I0 = m01, I1 = m12, I2 = m20 });
            }
            else
            {
                // gira para a aresta dividida (k = 1) ou a não dividida (k = 2) ficar numa posição fixa
                int r = 0;
                if (k == 1) r = Array.IndexOf(cut, true);       // aresta (v0, v1) dividida
                else r = (Array.IndexOf(cut, false) + 1) % 3;  // aresta (v2, v0) inteira
                int a = v[r], b = v[(r + 1) % 3], c = v[(r + 2) % 3];
                if (k == 1)
                {
                    int mab = Mid(a, b);
                    result.Add(t with { I0 = a, I1 = mab, I2 = c });
                    result.Add(t with { I0 = mab, I1 = b, I2 = c });
                }
                else
                {
                    int mab = Mid(a, b), mbc = Mid(b, c);
                    result.Add(t with { I0 = mab, I1 = b, I2 = mbc });
                    result.Add(t with { I0 = a, I1 = mab, I2 = mbc });
                    result.Add(t with { I0 = a, I1 = mbc, I2 = c });
                }
            }
            if (t.Uv != null)
            {
                // os pedaços herdam a UV pela mesma divisão (meio da aresta = média das pontas)
                for (int i = start; i < result.Count; i++)
                {
                    MeshTriangle nt = result[i];
                    result[i] = nt with { Uv = new TriangleUv(U(nt.I0), U(nt.I1), U(nt.I2)) };
                }
            }
            if (region.Contains(f)) selected.AddRange(Enumerable.Range(start, result.Count - start));
        }
        m.Triangles.Clear();
        m.Triangles.AddRange(result);
        s.Faces.Clear();
        s.Faces.UnionWith(selected);
        s.Vertices.Clear();
        s.Vertices.UnionWith(VerticesOf(m, selected));
        m.Touch();
        return m;
    }

    /// <summary>Ctrl+L: soma à seleção tudo o que está ligado (por faces) ao que já está escolhido.</summary>
    public static void SelectLinked(SceneMesh m, MeshEditState s, int? seedVertex = null)
    {
        var adj = new Dictionary<int, List<int>>();
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            foreach (int v in new[] { t.I0, t.I1, t.I2 })
            {
                if (!adj.TryGetValue(v, out var l)) adj[v] = l = [];
                l.Add(f);
            }
        }
        var seen = new HashSet<int>(seedVertex is { } sv ? [sv] : SelectedVertices(m, s));
        var stack = new Stack<int>(seen);
        var faces = new HashSet<int>();
        while (stack.Count > 0)
        {
            int v = stack.Pop();
            if (!adj.TryGetValue(v, out var fl)) continue;
            foreach (int f in fl)
            {
                if (!faces.Add(f)) continue;
                MeshTriangle t = m.Triangles[f];
                foreach (int n in new[] { t.I0, t.I1, t.I2 })
                {
                    if (seen.Add(n)) stack.Push(n);
                }
            }
        }
        s.Vertices.UnionWith(seen);
        if (s.Mode == MeshSelectMode.Face) s.Faces.UnionWith(faces);
    }

    /// <summary>
    /// Simetrizar (22/10, "tudo dentro da engine"): modela-se meia peça e o lado positivo do eixo vai espelhado para o
    /// negativo. As faces com o centro no lado negativo saem; as do lado positivo ganham a cópia espelhada (o giro dos
    /// cantos trocado, para a frente continuar para fora); as faces inteiras no plano saem (ficariam dentro); os vértices a menos de <paramref name="solda"/> metros do plano
    /// ficam no plano e são os mesmos nas duas metades (sem fresta no meio). A cor, a UV e a faixa de cada face vão junto.
    /// As faces que atravessam o meio são cortadas no plano antes (DT-411, 23/10): fica o pedaço do lado positivo, com os
    /// pontos de corte compartilhados pelas faces vizinhas e a UV dividida na mesma proporção.
    /// Eixo: 0 = X, 1 = Y, 2 = Z (os do PS1; no X, a direita vai para a esquerda).
    /// </summary>
    public static SceneMesh? Symmetrize(SceneMesh m, int axis, float solda = 0.002f)
    {
        if (axis is < 0 or > 2 || m.Triangles.Count == 0) return null;
        static float C(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;
        static Vector3 NoPlano(Vector3 v, int a) => a == 0 ? v with { X = 0 } : a == 1 ? v with { Y = 0 } : v with { Z = 0 };
        static Vector3 Espelho(Vector3 v, int a) => a == 0 ? v with { X = -v.X } : a == 1 ? v with { Y = -v.Y } : v with { Z = -v.Z };
        var pos = m.Positions.Select(p => MathF.Abs(C(p, axis)) < solda ? NoPlano(p, axis) : p).ToList();
        CortarNoPlano(m, pos, axis);
        var ficam = new List<int>();
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            // a face toda no plano sai: com as duas metades ela fica dentro da peça (ou dobrada)
            if (C(pos[t.I0], axis) == 0 && C(pos[t.I1], axis) == 0 && C(pos[t.I2], axis) == 0) continue;
            if ((C(pos[t.I0], axis) + C(pos[t.I1], axis) + C(pos[t.I2], axis)) / 3 >= -solda) ficam.Add(f);
        }
        if (ficam.Count == 0) return null;
        // os vértices novos do lado espelhado (os do plano são os mesmos)
        var espelhado = new Dictionary<int, int>();
        int Par(int i)
        {
            if (C(pos[i], axis) == 0) return i;
            if (!espelhado.TryGetValue(i, out int j))
            {
                j = pos.Count;
                pos.Add(Espelho(pos[i], axis));
                espelhado[i] = j;
            }
            return j;
        }
        var tris = new List<MeshTriangle>();
        List<byte>? faixas = m.Faixas != null ? [] : null;
        foreach (int f in ficam)
        {
            tris.Add(m.Triangles[f]);
            faixas?.Add(f < m.Faixas!.Count ? m.Faixas[f] : (byte)0);
        }
        foreach (int f in ficam)
        {
            MeshTriangle t = m.Triangles[f];
            tris.Add(t with { I0 = Par(t.I0), I1 = Par(t.I2), I2 = Par(t.I1), Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() });
            faixas?.Add(f < m.Faixas!.Count ? m.Faixas[f] : (byte)0);
        }
        m.Positions.Clear();
        m.Positions.AddRange(pos);
        m.Triangles.Clear();
        m.Triangles.AddRange(tris);
        if (faixas != null) m.Faixas = faixas;
        Compact(m);
        m.Touch();
        return m;
    }

    /// <summary>
    /// O corte do Simetrizar (DT-411): cada face com vértices dos dois lados do plano vira o pedaço do lado positivo (a
    /// face recortada no plano, em leque, na mesma ordem dos cantos: a frente continua para o mesmo lado). O ponto de corte
    /// de cada aresta é um vértice só, usado pelas duas faces que a dividem; a UV e a faixa vão junto.
    /// </summary>
    private static void CortarNoPlano(SceneMesh m, List<Vector3> pos, int axis)
    {
        static float C(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;
        var corte = new Dictionary<(int, int), int>();
        int Corte(int a, int b)
        {
            var k = a < b ? (a, b) : (b, a);
            if (corte.TryGetValue(k, out int j)) return j;
            float ca = C(pos[k.Item1], axis), cb = C(pos[k.Item2], axis);
            Vector3 p = Vector3.Lerp(pos[k.Item1], pos[k.Item2], ca / (ca - cb));
            p = axis == 0 ? p with { X = 0 } : axis == 1 ? p with { Y = 0 } : p with { Z = 0 };
            j = pos.Count;
            pos.Add(p);
            corte[k] = j;
            return j;
        }
        var tris = new List<MeshTriangle>();
        var faixas = new List<byte>();
        bool mudou = false;
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            byte faixa = m.Faixas != null && f < m.Faixas.Count ? m.Faixas[f] : (byte)0;
            int[] idx = [t.I0, t.I1, t.I2];
            float[] c = [C(pos[t.I0], axis), C(pos[t.I1], axis), C(pos[t.I2], axis)];
            if (!(c.Any(v => v < 0) && c.Any(v => v > 0)))
            {
                tris.Add(t);
                faixas.Add(faixa);
                continue;
            }
            mudou = true;
            Vector2[] uv = t.Uv is { } u ? [u.A, u.B, u.C] : [default, default, default];
            var poly = new List<(int I, Vector2 Uv)>(4);
            for (int k = 0; k < 3; k++)
            {
                int n = (k + 1) % 3;
                if (c[k] >= 0) poly.Add((idx[k], uv[k]));
                if ((c[k] > 0 && c[n] < 0) || (c[k] < 0 && c[n] > 0))
                {
                    float tt = c[k] / (c[k] - c[n]);
                    poly.Add((Corte(idx[k], idx[n]), Vector2.Lerp(uv[k], uv[n], tt)));
                }
            }
            for (int k = 1; k + 1 < poly.Count; k++)
            {
                tris.Add(t with
                {
                    I0 = poly[0].I, I1 = poly[k].I, I2 = poly[k + 1].I,
                    Uv = t.Uv.HasValue ? new TriangleUv(poly[0].Uv, poly[k].Uv, poly[k + 1].Uv) : null,
                });
                faixas.Add(faixa);
            }
        }
        if (!mudou) return;
        m.Triangles.Clear();
        m.Triangles.AddRange(tris);
        if (m.Faixas != null) m.Faixas = faixas;
    }

    /// <summary>
    /// UV automática (22/10): as faces escolhidas (ou todas) viram ilhas de UV sem programa de fora. Cada face vai para a
    /// direção do eixo mais perto da normal dela (as 6 de uma caixa); as faces da mesma direção que se tocam formam uma
    /// ilha, projetada no plano dela (sem espelhar: a textura fica de pé nas paredes); as ilhas mantêm a proporção entre si
    /// (a mesma escala em metros) e são arrumadas em prateleiras dentro da textura (0..1), com uma margem entre elas.
    /// </summary>
    public static SceneMesh? AutoUv(SceneMesh m, MeshEditState s, float margem = 0.02f)
    {
        HashSet<int> region = RegionFaces(m, s);
        if (region.Count == 0) region = [.. Enumerable.Range(0, m.Triangles.Count)];
        if (region.Count == 0) return null;
        int Dir(int f)
        {
            Vector3 n = FaceNormal(m, m.Triangles[f]);
            Vector3 a = Vector3.Abs(n);
            return a.X >= a.Y && a.X >= a.Z ? (n.X >= 0 ? 0 : 1) : a.Y >= a.Z ? (n.Y >= 0 ? 2 : 3) : (n.Z >= 0 ? 4 : 5);
        }
        // as 2 coordenadas do plano de cada direção (U para a direita e V para baixo olhando a face de frente; Y já é para baixo)
        static Vector2 Plano(Vector3 p, int d) => d switch
        {
            0 => new(-p.Z, p.Y),
            1 => new(p.Z, p.Y),
            2 => new(p.X, -p.Z),
            3 => new(p.X, p.Z),
            4 => new(p.X, p.Y),
            _ => new(-p.X, p.Y),
        };
        // as ilhas: a mesma direção e um vértice em comum
        var dir = region.ToDictionary(f => f, Dir);
        var porVertice = new Dictionary<int, List<int>>();
        foreach (int f in region)
        {
            MeshTriangle t = m.Triangles[f];
            foreach (int v in new[] { t.I0, t.I1, t.I2 })
            {
                if (!porVertice.TryGetValue(v, out var l)) porVertice[v] = l = [];
                l.Add(f);
            }
        }
        var ilhas = new List<List<int>>();
        var visto = new HashSet<int>();
        foreach (int f0 in region.Order())
        {
            if (!visto.Add(f0)) continue;
            var ilha = new List<int>();
            var fila = new Queue<int>([f0]);
            while (fila.Count > 0)
            {
                int f = fila.Dequeue();
                ilha.Add(f);
                MeshTriangle t = m.Triangles[f];
                foreach (int v in new[] { t.I0, t.I1, t.I2 })
                {
                    foreach (int g in porVertice[v])
                    {
                        if (dir[g] == dir[f] && visto.Add(g)) fila.Enqueue(g);
                    }
                }
            }
            ilhas.Add(ilha);
        }
        // a caixa 2D de cada ilha (em metros), da mais alta para a mais baixa
        var caixas = ilhas.Select(il =>
        {
            int d = dir[il[0]];
            var pts = il.SelectMany(f => new[] { m.Triangles[f].I0, m.Triangles[f].I1, m.Triangles[f].I2 }).Select(v => Plano(m.Positions[v], d)).ToList();
            Vector2 lo = pts.Aggregate(Vector2.Min), hi = pts.Aggregate(Vector2.Max);
            return (Ilha: il, Dir: d, Lo: lo, Tam: Vector2.Max(hi - lo, new Vector2(1e-4f)));
        }).OrderByDescending(c => c.Tam.Y).ThenByDescending(c => c.Tam.X).ToList();
        // a escala: a maior que faz as prateleiras caberem em 1 x 1 (de uma estimada pela área, diminuindo aos poucos)
        float area = caixas.Sum(c => c.Tam.X * c.Tam.Y);
        float k = 1f / MathF.Sqrt(Math.Max(area, 1e-8f) * 1.1f);
        List<Vector2>? lugares = null;
        for (int tent = 0; tent < 80 && lugares == null; tent++)
        {
            lugares = Prateleiras([.. caixas.Select(c => c.Tam * k)], margem);
            if (lugares == null) k *= 0.93f;
        }
        if (lugares == null) return null;
        for (int i = 0; i < caixas.Count; i++)
        {
            var c = caixas[i];
            Vector2 canto = lugares[i];
            Vector2 U(int v) => Vector2.Clamp(canto + (Plano(m.Positions[v], c.Dir) - c.Lo) * k, Vector2.Zero, Vector2.One);
            foreach (int f in c.Ilha)
            {
                MeshTriangle t = m.Triangles[f];
                m.Triangles[f] = t with { Uv = new TriangleUv(U(t.I0), U(t.I1), U(t.I2)) };
            }
        }
        m.Touch();
        return m;
    }

    /// <summary>Prateleiras: o canto de cada caixa (na ordem dada) dentro de 1 x 1 com a margem, ou null se não cabem.</summary>
    private static List<Vector2>? Prateleiras(List<Vector2> tam, float margem)
    {
        var r = new List<Vector2>(tam.Count);
        float x = margem, y = margem, alt = 0;
        foreach (Vector2 t in tam)
        {
            if (x + t.X + margem > 1)
            {
                x = margem;
                y += alt + margem;
                alt = 0;
            }
            if (x + t.X + margem > 1 || y + t.Y + margem > 1) return null;
            r.Add(new Vector2(x, y));
            x += t.X + margem;
            alt = MathF.Max(alt, t.Y);
        }
        return r;
    }

    /// <summary>Conferência para o PS1: triângulos degenerados (área zero, o NCLIP não decide o lado) e vértices soltos.</summary>
    public static (int Degenerate, int LooseVertices) Check(SceneMesh m)
    {
        int deg = m.Triangles.Count(t => t.I0 == t.I1 || t.I1 == t.I2 || t.I2 == t.I0 || FaceNormal(m, t).LengthSquared() < 1e-14f);
        var used = new HashSet<int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            used.Add(t.I0);
            used.Add(t.I1);
            used.Add(t.I2);
        }
        return (deg, m.Positions.Count - used.Count);
    }
}

/// <summary>Escolha com o mouse no Modo Edição: vértice mais perto na tela, face sob o mouse e seleção por caixa (B).</summary>
public static class MeshPick
{
    /// <summary>Distância máxima na tela, em pixels, para o clique pegar um vértice.</summary>
    public const float VertexRadius = 12f;

    /// <summary>Raio contra triângulo (Möller–Trumbore); devolve a distância ou null.</summary>
    public static float? RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-12f) return null;
        float inv = 1f / det;
        Vector3 tv = o - a;
        float u = Vector3.Dot(tv, p) * inv;
        if (u < 0 || u > 1) return null;
        Vector3 q = Vector3.Cross(tv, e1);
        float v = Vector3.Dot(d, q) * inv;
        if (v < 0 || u + v > 1) return null;
        float t = Vector3.Dot(e2, q) * inv;
        return t > 1e-6f ? t : null;
    }

    /// <summary>Face mais perto atravessada pelo raio (mundo).</summary>
    public static int? Face(SceneMesh m, Matrix4x4 world, Vector3 o, Vector3 d)
    {
        int? best = null;
        float bestT = float.MaxValue;
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            if (RayTriangle(o, d, Vector3.Transform(m.Positions[t.I0], world), Vector3.Transform(m.Positions[t.I1], world),
                    Vector3.Transform(m.Positions[t.I2], world)) is { } hit && hit < bestT)
            {
                bestT = hit;
                best = f;
            }
        }
        return best;
    }

    /// <summary>O vértice não está atrás de uma face da própria malha (sem "raio X", como o padrão do Blender).</summary>
    public static bool IsVisible(SceneMesh m, Matrix4x4 world, OrbitCamera cam, Vector3 worldPoint)
    {
        Vector3 eye = cam.Orthographic ? worldPoint - cam.Basis().Forward * (cam.Distance * 4) : cam.Eye;
        Vector3 d = worldPoint - eye;
        float len = d.Length();
        if (len < 1e-6f) return true;
        d /= len;
        foreach (MeshTriangle t in m.Triangles)
        {
            if (RayTriangle(eye, d, Vector3.Transform(m.Positions[t.I0], world), Vector3.Transform(m.Positions[t.I1], world),
                    Vector3.Transform(m.Positions[t.I2], world)) is { } hit && hit < len - Math.Max(1e-3f, len * 1e-3f))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Vértice visível mais perto do ponto da tela, até <see cref="VertexRadius"/> pixels.</summary>
    public static int? Vertex(SceneMesh m, Matrix4x4 world, OrbitCamera cam, float w, float h, float x, float y)
    {
        var cands = new List<(int I, float D, Vector3 P)>();
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = Vector3.Transform(m.Positions[i], world);
            ScreenPoint s = cam.Project(p, w, h);
            if (!s.Visible) continue;
            float dist = MathF.Sqrt((s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y));
            if (dist <= VertexRadius) cands.Add((i, dist, p));
        }
        foreach (var c in cands.OrderBy(c => c.D))
        {
            if (IsVisible(m, world, cam, c.P)) return c.I;
        }
        return null;
    }

    /// <summary>B: vértices (ou faces, pelo centro) visíveis dentro do retângulo da tela.</summary>
    public static List<int> InRect(SceneMesh m, Matrix4x4 world, OrbitCamera cam, float w, float h, MeshSelectMode mode,
        float x0, float y0, float x1, float y1)
    {
        float minX = MathF.Min(x0, x1), maxX = MathF.Max(x0, x1), minY = MathF.Min(y0, y1), maxY = MathF.Max(y0, y1);
        var result = new List<int>();
        bool Inside(Vector3 p)
        {
            ScreenPoint s = cam.Project(p, w, h);
            return s.Visible && s.X >= minX && s.X <= maxX && s.Y >= minY && s.Y <= maxY && IsVisible(m, world, cam, p);
        }
        if (mode != MeshSelectMode.Face)
        {
            for (int i = 0; i < m.Positions.Count; i++)
            {
                if (Inside(Vector3.Transform(m.Positions[i], world))) result.Add(i);
            }
        }
        else
        {
            var (fwd, _, _) = cam.Basis();
            for (int f = 0; f < m.Triangles.Count; f++)
            {
                MeshTriangle t = m.Triangles[f];
                Vector3 a = Vector3.Transform(m.Positions[t.I0], world), b = Vector3.Transform(m.Positions[t.I1], world),
                    c = Vector3.Transform(m.Positions[t.I2], world);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), fwd) >= 0) continue; // de costas: não é escolhida
                // centro levemente para fora da face, para o teste de visibilidade não bater na própria face
                Vector3 n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                if (Inside((a + b + c) / 3 + n * 1e-3f)) result.Add(f);
            }
        }
        return result;
    }
}

/// <summary>
/// G/R/S do Modo Edição: move, gira e escala os vértices escolhidos do objeto em edição. As contas são feitas no
/// mundo (as mesmas do Modo Objeto) e voltam para o espaço do objeto. A malha original não é tocada até confirmar
/// (a edição trabalha numa cópia), então desfazer e cancelar são exatos.
/// </summary>
public sealed class MeshTransformSession : TransformSessionBase
{
    private readonly SceneDocument _doc;
    private readonly SceneObject? _obj;
    private readonly SceneMesh? _orig, _work;
    private readonly int[] _idx = [];
    private readonly HashSet<int> _selectedSet = [];
    private readonly Vector3[] _startWorld = [];
    private readonly Vector3[] _allStartWorld = [];
    private readonly float[] _minDistSq = [];
    private readonly Matrix4x4 _inv;
    private float _propRadius;
    private bool _touchedProp;

    /// <summary>Raio da edição proporcional (O): vértices vizinhos dentro desse raio acompanham suavemente (0 = desligado).</summary>
    public float ProportionalRadius
    {
        get => _propRadius;
        set => _propRadius = MathF.Max(0f, value);
    }

    public MeshTransformSession(SceneDocument doc, OrbitCamera cam, float width, float height, TransformMode mode, float mouseX, float mouseY)
        : base(cam, width, height, mode, mouseX, mouseY)
    {
        _doc = doc;
        _inv = Matrix4x4.Identity;
        if (doc.Edit is { } e && doc.EditObject is { } o)
        {
            _idx = [.. e.AffectedVertices(o.Mesh).Where(i => i >= 0 && i < o.Mesh.Positions.Count).OrderBy(i => i)];
            _selectedSet = [.. _idx];
        }
        if (_idx.Length == 0)
        {
            Start(Vector3.Zero);
            return;
        }
        _obj = doc.EditObject!;
        Matrix4x4 world = doc.WorldMatrix(_obj);
        Matrix4x4.Invert(world, out _inv);
        _orig = _obj.Mesh;
        _work = _orig.Clone();
        _obj.Mesh = _work;
        _startWorld = [.. _idx.Select(i => Vector3.Transform(_orig.Positions[i], world))];
        _allStartWorld = [.. _orig.Positions.Select(p => Vector3.Transform(p, world))];
        _minDistSq = new float[_allStartWorld.Length];
        for (int i = 0; i < _allStartWorld.Length; i++)
        {
            if (_selectedSet.Contains(i)) continue;
            float best = float.MaxValue;
            Vector3 p = _allStartWorld[i];
            for (int k = 0; k < _startWorld.Length; k++)
            {
                float d2 = Vector3.DistanceSquared(p, _startWorld[k]);
                if (d2 < best) best = d2;
            }
            _minDistSq[i] = best;
        }
        Start(_startWorld.Aggregate(Vector3.Zero, (s, p) => s + p) / _startWorld.Length);
    }

    public override bool HasTargets => _idx.Length > 0;

    public override void Cancel()
    {
        if (_obj == null) return;
        _obj.Mesh = _orig!;
        _doc.NotifyChanged();
    }

    public override void Confirm()
    {
        if (_obj == null) return;
        _obj.Mesh = _orig!;
        _doc.Checkpoint(UndoLabel + " (vértices)");
        _obj.Mesh = _work!;
        _doc.NotifyChanged();
    }

    protected override void NotifyChanged()
    {
        if (_obj != null) _doc.NotifyChanged();
    }

    private void Set(Func<Vector3, Vector3> op)
    {
        if (_work == null) return;
        for (int k = 0; k < _idx.Length; k++) _work.Positions[_idx[k]] = Vector3.Transform(op(_startWorld[k]), _inv);
        if (_propRadius > 1e-5f)
        {
            _touchedProp = true;
            float r2 = _propRadius * _propRadius;
            for (int i = 0; i < _allStartWorld.Length; i++)
            {
                if (_selectedSet.Contains(i)) continue;
                float d2 = _minDistSq[i];
                if (d2 >= r2)
                {
                    _work.Positions[i] = _orig!.Positions[i];
                    continue;
                }
                float w = 0.5f * (1f + MathF.Cos(MathF.PI * MathF.Sqrt(d2) / _propRadius));
                Vector3 wp = Vector3.Lerp(_allStartWorld[i], op(_allStartWorld[i]), w);
                _work.Positions[i] = Vector3.Transform(wp, _inv);
            }
        }
        else if (_touchedProp)
        {
            for (int i = 0; i < _allStartWorld.Length; i++)
                if (!_selectedSet.Contains(i)) _work.Positions[i] = _orig!.Positions[i];
            _touchedProp = false;
        }
        _work.Touch();
    }

    protected override void ApplyMove(Vector3 delta) => Set(p => p + delta);

    protected override void ApplyRotate(Vector3 pivot, Vector3 axis, float degrees)
    {
        Matrix4x4 r = Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f) * Matrix4x4.CreateTranslation(pivot);
        Set(p => Vector3.Transform(p, r));
    }

    protected override void ApplyScale(Vector3 pivot, Vector3 factor) => Set(p => pivot + (p - pivot) * factor);
}
