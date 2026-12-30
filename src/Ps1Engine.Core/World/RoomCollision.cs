using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>Se o objeto bloqueia o jogador e os inimigos.</summary>
public enum CollisionMode
{
    /// <summary>Automático: bloqueia o que está na altura do corpo (de 15 cm a 1,8 m do chão); piso, degrau baixo e teto não.</summary>
    Automatico = 0,

    /// <summary>Sólido: a caixa inteira do objeto bloqueia (mesmo baixo ou alto).</summary>
    Solido = 1,

    /// <summary>Atravessável: nunca bloqueia (cortina, fumaça, mato alto...).</summary>
    Atravessavel = 2,

    /// <summary>
    /// Piso: dá para subir em cima (degrau, escada, rampa, plataforma, laje de andar). As faces viradas para cima viram
    /// caixas de chão; o jogo sobe o que está até um degrau (35 cm) acima dos pés e trata o mais alto como parede.
    /// </summary>
    Piso = 3,

    /// <summary>
    /// Só chão (29/10): uma caixa de chão invisível. Vale como o Piso para andar em cima, mas não é desenhada nem
    /// bloqueia: o terreno com relevo é desenhado inclinado e anda-se em placas planas dessas por baixo (poucas caixas,
    /// em vez de uma por degrau de 2 cm do Piso inclinado).
    /// </summary>
    SoChao = 4,

    /// <summary>
    /// Só área (29/10): invisível e sem colisão; só marca o terreno do piso (o som dos passos) embaixo dele. O terreno de
    /// fora é desenhado em poucos pedaços grandes (um por textura em cada bloco de 6 m: cada objeto da cena vira um
    /// pedaço, com o custo dele no desenho) e o terreno de cada placa vem destas áreas, que se juntam no build.
    /// </summary>
    SoArea = 5,

    /// <summary>Parede/barreira invisível (ideal para fundos pré-renderizados): gera colisão sólida completa, sem ir para o TMD visível.</summary>
    ImpedimentoInvisivel = 6,

    /// <summary>Escada ou rampa invisível sobre fundo pré-renderizado: gera caixas andáveis/rampas reais sem emitir polígonos no TMD.</summary>
    EscadaRampaInvisivel = 7,

    /// <summary>Zona de queda / abismo invisível: sem geometria visível; faz o jogador cair abaixo do piso ao entrar.</summary>
    ZonaQueda = 8,

    /// <summary>Oclusor 3D pré-renderizado (Scenery depth mask): não gera bloqueio físico nem TMD, projeta máscaras de oclusão na OT.</summary>
    OclusorPreRender = 9,
}

/// <summary>Tipo de terreno do piso: escolhe o som dos passos (andar e correr).</summary>
public enum SurfaceKind : byte
{
    /// <summary>Sem tipo: no piso, vem da textura (madeira, pedra, grama...); senão, o passo padrão.</summary>
    Automatico = 0,
    Madeira = 1,
    Pedra = 2,
    Terra = 3,
    Molhado = 4,
    Grama = 5,
    Metal = 6,
    Carpete = 7,
    Agua = 8,
}

/// <summary>Caixa de colisão (metros, eixos do PS1: Y para baixo) e o item que a faz sumir (0 = nenhum).</summary>
/// <remarks>F23: <paramref name="Rampa"/> != 0 é uma caixa de chão inclinada: o topo sobe de <paramref name="RampaY"/> (o lado
/// baixo) a <c>Min.Y</c> (o alto) no sentido 1 = +X, 2 = -X, 3 = +Z, 4 = -Z (o <c>COLLIDER_RAMPA_*</c> do PS1).</remarks>
public sealed record ColliderBox(Vector3 Min, Vector3 Max, string Name, byte ItemId, bool Walk = false, byte Rampa = 0, float RampaY = 0);

/// <summary>Área de piso com um tipo de terreno (metros).</summary>
public sealed record SurfaceBox(Vector3 Min, Vector3 Max, SurfaceKind Kind, string Name);

/// <summary>
/// Colisão automática da sala: a geometria de cada objeto que passa pela faixa do corpo (de <see cref="KneeY"/> a
/// <see cref="HeadY"/>, Y para baixo) é marcada numa grade de <see cref="Cell"/> m no chão e juntada em caixas. Assim
/// o vão de uma parede com porta continua aberto, o tronco da árvore bloqueia e a copa não, o piso e o degrau baixo
/// não bloqueiam. As células dentro das áreas das portas (portais) e do final ficam livres, para o jogador chegar
/// nelas. O jogo (collision.c) faz o jogador e os inimigos deslizarem encostados nas caixas.
/// </summary>
public static class RoomCollision
{
    public const float Cell = 0.1f;
    public const float KneeY = -0.15f;
    public const float HeadY = -1.8f;
    public const int MaxBoxes = 384;

    /// <summary>Raio do jogador e dos inimigos na colisão com o cenário (metros).</summary>
    public const float PlayerRadius = 0.25f;

    /// <summary>O mesmo raio em unidades (COLLISION_RADIUS no collision.h).</summary>
    public const int PlayerRadiusUnits = 256;

    /// <summary>item_id reservado no PS1 para caixas <see cref="CollisionMode.ZonaQueda"/>.</summary>
    public const byte ColliderQueda = 0xB5;

    /// <summary>Terreno pelo nome da textura de exemplo (tijo, made, pedr, ladr, conc, meta, gram, terr).</summary>
    public static SurfaceKind FromTexture(string? texture) => texture switch
    {
        "made" => SurfaceKind.Madeira,
        "pedr" or "ladr" or "conc" or "tijo" => SurfaceKind.Pedra,
        "meta" => SurfaceKind.Metal,
        "gram" => SurfaceKind.Grama,
        "terr" => SurfaceKind.Terra,
        _ => SurfaceKind.Automatico,
    };

    /// <summary>As caixas de colisão dos objetos (sem câmera nem peças de personagem). openAreas: portais e final.</summary>
    public static List<ColliderBox> Colliders(IReadOnlyList<SceneObject> objects, Func<SceneObject, Matrix4x4> world,
        IReadOnlyCollection<(Vector3 Min, Vector3 Max)> openAreas, Func<SceneObject, byte> itemOf, ISet<Guid>? skip = null,
        IReadOnlyList<float>? levels = null)
    {
        var boxes = new List<ColliderBox>();
        // cada andar tem a sua faixa do corpo (o chão e os pisos altos): uma parede do 2º andar bloqueia lá em cima
        foreach (float level in levels ?? [0f])
        {
            foreach (ColliderBox b in CollidersAt(objects, world, openAreas, itemOf, skip, level))
            {
                if (!boxes.Any(x => x.Min == b.Min && x.Max == b.Max)) boxes.Add(b);
            }
        }
        return boxes;
    }

    /// <summary>
    /// Todas as caixas da sala, como o build exporta: as paredes na faixa do corpo de cada andar e as caixas de chão
    /// (<see cref="ColliderBox.Walk"/>) dos objetos "Piso".
    /// </summary>
    public static List<ColliderBox> AllColliders(IReadOnlyList<SceneObject> objects, Func<SceneObject, Matrix4x4> world,
        IReadOnlyCollection<(Vector3 Min, Vector3 Max)> openAreas, Func<SceneObject, byte> itemOf, ISet<Guid>? skip = null)
    {
        List<ColliderBox> walk = WalkBoxes(objects, world, skip);
        return [.. Colliders(objects, world, openAreas, itemOf, skip, Levels(walk)), .. walk];
    }

    /// <summary>
    /// Os andares: o chão (0) e o topo dos pisos grandes (de 1 × 1 m para cima: plataforma, laje) a partir de 1 m de
    /// altura, arredondado a 10 cm; um andar a menos de 0,5 m do anterior não conta (degraus não viram andar).
    /// </summary>
    public static List<float> Levels(IEnumerable<ColliderBox> walk)
    {
        var all = new SortedSet<float>();
        foreach (ColliderBox w in walk)
        {
            if (w.Rampa == 0 && w.Min.Y <= -1f &&w.Max.X - w.Min.X >= 0.99f && w.Max.Z - w.Min.Z >= 0.99f) all.Add(MathF.Round(w.Min.Y * 10f) / 10f);
        }
        var l = new List<float> { 0f };
        foreach (float y in all.Reverse()) // do mais baixo (perto de 0) para o mais alto
        {
            if (y < l[^1] - 0.5f) l.Add(y);
        }
        return l;
    }

    /// <summary>
    /// As caixas de chão dos objetos "Piso": as faces viradas para cima (normal com Y &lt; −0,5; Y para baixo) são
    /// rasterizadas numa grade de <see cref="WalkCell"/> m; cada célula guarda a altura do topo (a do plano da face no
    /// centro dela, a mais alta) e o fundo do objeto; células vizinhas com o mesmo topo viram uma caixa. Uma rampa vira
    /// degraus de até <see cref="WalkCell"/> m de profundidade, que o jogo sobe como escada.
    /// </summary>
    public static List<ColliderBox> WalkBoxes(IReadOnlyList<SceneObject> objects, Func<SceneObject, Matrix4x4> world, ISet<Guid>? skip = null)
    {
        var list = new List<ColliderBox>();
        foreach (SceneObject o in objects)
        {
            if (o.Hidden || o.Decalque > 0 || o.Kind == ObjectKind.Camera || (skip?.Contains(o.Id) ?? false)) continue;
            if (o.Collision == CollisionMode.ZonaQueda && o.Mesh.Positions.Count > 0)
            {
                Matrix4x4 wz = world(o);
                var ptz = o.Mesh.Positions.Select(p => Vector3.Transform(p, wz)).ToArray();
                Vector3 mn = ptz.Aggregate(Vector3.Min), mx = ptz.Aggregate(Vector3.Max);
                float pitY = MathF.Max(2f, mx.Y);
                list.Add(new ColliderBox(new Vector3(mn.X, pitY, mn.Z), new Vector3(mx.X, pitY, mx.Z), o.Name, ColliderQueda, Walk: true));
                continue;
            }
            if (o.Collision is not (CollisionMode.Piso or CollisionMode.SoChao or CollisionMode.EscadaRampaInvisivel)) continue;
            if (o.Mesh.Triangles.Count == 0) continue;
            Matrix4x4 w = world(o);
            var pts = o.Mesh.Positions.Select(p => Vector3.Transform(p, w)).ToArray();
            float bottom = pts.Max(p => p.Y);
            if (Rampa(o, pts, bottom) is { } rampa)
            {
                list.Add(rampa);
                continue;
            }
            var top = new Dictionary<(int X, int Z), float>();
            foreach (MeshTriangle t in o.Mesh.Triangles)
            {
                Vector3 a = pts[t.I0], b = pts[t.I1], c = pts[t.I2];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() < 1e-10f) continue;
                n = Vector3.Normalize(n);
                if (MathF.Abs(n.Y) < 0.5f) continue; // parede: não é chão
                float x0 = MathF.Min(a.X, MathF.Min(b.X, c.X)), x1 = MathF.Max(a.X, MathF.Max(b.X, c.X));
                float z0 = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)), z1 = MathF.Max(a.Z, MathF.Max(b.Z, c.Z));
                for (int cx = (int)MathF.Floor(x0 / WalkCell); cx * WalkCell < x1; cx++)
                {
                    for (int cz = (int)MathF.Floor(z0 / WalkCell); cz * WalkCell < z1; cz++)
                    {
                        float px = (cx + 0.5f) * WalkCell, pz = (cz + 0.5f) * WalkCell;
                        if (!Inside2D(px, pz, a, b, c)) continue;
                        float y = MathF.Round(PlaneY(px, pz, a, n) * 50f) / 50f; // 2 cm
                        if (!top.TryGetValue((cx, cz), out float old) || y < old) top[(cx, cz)] = y;
                    }
                }
            }
            // junta as células com o mesmo topo em retângulos
            foreach (var group in top.GroupBy(kv => kv.Value))
            {
                var cells = group.Select(kv => kv.Key).ToHashSet();
                foreach (var (x0, z0, x1, z1) in Merge(cells))
                {
                    list.Add(new ColliderBox(new Vector3(x0 * WalkCell, group.Key, z0 * WalkCell), new Vector3(x1 * WalkCell, bottom, z1 * WalkCell), o.Name, 0, true));
                }
            }
        }
        return list;
    }

    public const float WalkCell = 0.2f;

    /// <summary>
    /// F23: o piso cujo chão (as faces viradas para cima) é um plano só, inclinado em X ou em Z (até 1° de desvio), vira
    /// uma caixa de rampa: o topo vai do lado baixo ao alto sem degraus. Outro formato: null (a grade de degraus).
    /// </summary>
    private static ColliderBox? Rampa(SceneObject o, Vector3[] pts, float bottom)
    {
        Vector3? n0 = null;
        Vector3 a0 = default;
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
        foreach (MeshTriangle t in o.Mesh.Triangles)
        {
            Vector3 a = pts[t.I0], b = pts[t.I1], c = pts[t.I2];
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-10f) continue;
            n = Vector3.Normalize(n);
            if (MathF.Abs(n.Y) < 0.5f) continue;
            if (MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) > bottom - 0.005f) continue; // a face de baixo do objeto
            if (n.Y > 0) n = -n; // o mesmo plano visto de qualquer lado
            if (n0 is null) (n0, a0) = (n, a);
            else if (Vector3.Dot(n, n0.Value) < 0.99985f || MathF.Abs(Vector3.Dot(a - a0, n0.Value)) > 0.02f) return null;
            foreach (Vector3 p in (ReadOnlySpan<Vector3>)[a, b, c])
            {
                x0 = MathF.Min(x0, p.X); x1 = MathF.Max(x1, p.X); z0 = MathF.Min(z0, p.Z); z1 = MathF.Max(z1, p.Z);
            }
        }
        if (n0 is not { } nn || MathF.Abs(nn.Y) > 0.9998f) return null; // plano (ou nenhum chão): não é rampa
        bool emX = MathF.Abs(nn.Z) < 0.0175f, emZ = MathF.Abs(nn.X) < 0.0175f;
        if (emX == emZ) return null; // inclinada nos dois eixos: a grade
        float yIni = emX ? PlaneY(x0, a0.Z, a0, nn) : PlaneY(a0.X, z0, a0, nn);
        float yFim = emX ? PlaneY(x1, a0.Z, a0, nn) : PlaneY(a0.X, z1, a0, nn);
        bool sobeNoFim = yFim < yIni; // Y para baixo: o menor é o mais alto
        byte sentido = emX ? (byte)(sobeNoFim ? 1 : 2) : (byte)(sobeNoFim ? 3 : 4);
        float alto = MathF.Min(yIni, yFim), baixo = MathF.Max(yIni, yFim);
        return new ColliderBox(new Vector3(x0, alto, z0), new Vector3(x1, MathF.Max(bottom, baixo), z1), o.Name, 0, true, sentido, baixo);
    }

    private static bool Inside2D(float px, float pz, Vector3 a, Vector3 b, Vector3 c)
    {
        static float Side(float px, float pz, Vector3 p, Vector3 q) => (q.X - p.X) * (pz - p.Z) - (q.Z - p.Z) * (px - p.X);
        float d1 = Side(px, pz, a, b), d2 = Side(px, pz, b, c), d3 = Side(px, pz, c, a);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    private static float PlaneY(float x, float z, Vector3 a, Vector3 n) => a.Y - (n.X * (x - a.X) + n.Z * (z - a.Z)) / n.Y;

    private static List<ColliderBox> CollidersAt(IReadOnlyList<SceneObject> objects, Func<SceneObject, Matrix4x4> world,
        IReadOnlyCollection<(Vector3 Min, Vector3 Max)> openAreas, Func<SceneObject, byte> itemOf, ISet<Guid>? skip, float level)
    {
        var boxes = new List<ColliderBox>();
        foreach (SceneObject o in objects)
        {
            if (o.Hidden || o.Decalque > 0 || o.Kind == ObjectKind.Camera ||
                o.Collision is CollisionMode.Atravessavel or CollisionMode.Piso or CollisionMode.SoChao or CollisionMode.SoArea or CollisionMode.EscadaRampaInvisivel or CollisionMode.ZonaQueda or CollisionMode.OclusorPreRender ||
                (skip?.Contains(o.Id) ?? false)) continue;
            if (o.Mesh.Triangles.Count == 0) continue;
            Matrix4x4 w = world(o);
            var pts = o.Mesh.Positions.Select(p => Vector3.Transform(p, w)).ToArray();
            byte item = itemOf(o);
            if (o.Collision is CollisionMode.Solido or CollisionMode.ImpedimentoInvisivel)
            {
                Vector3 mn = pts.Aggregate(Vector3.Min), mx = pts.Aggregate(Vector3.Max);
                // a pegada pelo envelope convexo (visto de cima): um objeto girado (mesa na diagonal) não vira uma caixa
                // larga demais; quase retangular (85% da caixa ou mais), fica a caixa exata
                List<Vector3> hull = HullXZ(pts);
                float boxArea = (mx.X - mn.X) * (mx.Z - mn.Z);
                if (hull.Count < 3 || boxArea <= 0f || AreaXZ(hull) >= 0.85f * boxArea)
                {
                    boxes.Add(new ColliderBox(mn, mx, o.Name, item));
                    continue;
                }
                var solid = new HashSet<(int X, int Z)>();
                MarkPolygon(hull, solid);
                foreach (var (x0, z0, x1, z1) in Merge(solid))
                {
                    boxes.Add(new ColliderBox(new Vector3(x0 * Cell, mn.Y, z0 * Cell), new Vector3(x1 * Cell, mx.Y, z1 * Cell), o.Name, item));
                }
                continue;
            }
            // automático: marca na grade o que a geometria ocupa na faixa do corpo
            var cells = new HashSet<(int X, int Z)>();
            float yMin = float.MaxValue, yMax = float.MinValue;
            foreach (MeshTriangle t in o.Mesh.Triangles)
            {
                List<Vector3> poly = ClipToSlab([pts[t.I0], pts[t.I1], pts[t.I2]], level);
                if (poly.Count == 0) continue;
                foreach (Vector3 p in poly)
                {
                    yMin = MathF.Min(yMin, p.Y);
                    yMax = MathF.Max(yMax, p.Y);
                }
                MarkPolygon(poly, cells);
            }
            if (cells.Count == 0) continue;
            FillInside(cells);
            // livre dentro das áreas de portas e do final (com folga do raio do jogador)
            cells.RemoveWhere(c =>
            {
                float cx = (c.X + 0.5f) * Cell, cz = (c.Z + 0.5f) * Cell;
                return openAreas.Any(a => cx >= a.Min.X - PlayerRadius && cx <= a.Max.X + PlayerRadius && cz >= a.Min.Z - PlayerRadius && cz <= a.Max.Z + PlayerRadius);
            });
            foreach (var (x0, z0, x1, z1) in Merge(cells))
            {
                boxes.Add(new ColliderBox(new Vector3(x0 * Cell, yMin, z0 * Cell), new Vector3(x1 * Cell, yMax, z1 * Cell), o.Name, item));
            }
        }
        return boxes;
    }

    /// <summary>O envelope convexo dos pontos vistos de cima (XZ), em ordem (cadeia monótona de Andrew); Y = 0.</summary>
    public static List<Vector3> HullXZ(IEnumerable<Vector3> points)
    {
        var p = points.Select(v => new Vector3(v.X, 0f, v.Z)).Distinct().OrderBy(v => v.X).ThenBy(v => v.Z).ToList();
        if (p.Count < 3) return p;
        static float Cross(Vector3 o, Vector3 a, Vector3 b) => (a.X - o.X) * (b.Z - o.Z) - (a.Z - o.Z) * (b.X - o.X);
        var h = new List<Vector3>();
        for (int pass = 0; pass < 2; pass++)
        {
            int start = h.Count;
            foreach (Vector3 v in pass == 0 ? p : Enumerable.Reverse(p))
            {
                while (h.Count >= start + 2 && Cross(h[^2], h[^1], v) <= 0) h.RemoveAt(h.Count - 1);
                h.Add(v);
            }
            h.RemoveAt(h.Count - 1); // o último ponto é o primeiro da outra metade
        }
        return h;
    }

    /// <summary>A área do polígono visto de cima (XZ).</summary>
    public static float AreaXZ(IReadOnlyList<Vector3> poly)
    {
        float a = 0f;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++) a += (poly[j].X * poly[i].Z) - (poly[i].X * poly[j].Z);
        return MathF.Abs(a) * 0.5f;
    }

    /// <summary>As áreas de piso com terreno: objetos baixos (até 15 cm) com terreno escolhido ou textura conhecida.</summary>
    public static List<SurfaceBox> Surfaces(IReadOnlyList<SceneObject> objects, Func<SceneObject, Matrix4x4> world, ISet<Guid>? skip = null)
    {
        var list = new List<SurfaceBox>();
        foreach (SceneObject o in objects)
        {
            if (o.Hidden || o.Decalque > 0 || o.Kind == ObjectKind.Camera ||
                o.Collision is CollisionMode.SoChao or CollisionMode.ImpedimentoInvisivel or CollisionMode.ZonaQueda or CollisionMode.OclusorPreRender ||
                o.Mesh.Positions.Count == 0 || (skip?.Contains(o.Id) ?? false)) continue;
            SurfaceKind kind = o.Surface != SurfaceKind.Automatico ? o.Surface : FromTexture(o.Texture?.Name);
            if (kind == SurfaceKind.Automatico) continue;
            Matrix4x4 w = world(o);
            var pts = o.Mesh.Positions.Select(p => Vector3.Transform(p, w)).ToArray();
            Vector3 mn = pts.Aggregate(Vector3.Min), mx = pts.Aggregate(Vector3.Max);
            // piso: perto do chão (o jogo procura a área embaixo dos pés); objetos altos com terreno escolhido também valem
            if (o.Surface == SurfaceKind.Automatico && (mx.Y - mn.Y > -KneeY || mn.Y < KneeY - 0.05f)) continue;
            list.Add(new SurfaceBox(mn, mx, kind, o.Name));
        }
        return MergeSurfaces(list);
    }

    /// <summary>
    /// 29/10: junta as áreas do mesmo terreno que encostam por um lado inteiro (o chão em placas: o terreno de fora tem
    /// 80 placas por sala) num retângulo só. Cada área custa 12 bytes na RAM do jogo; o resultado no chão é o mesmo (a
    /// área menor que contém o ponto continua ganhando: um tapete dentro do chão de madeira segue sendo o tapete).
    /// </summary>
    public static List<SurfaceBox> MergeSurfaces(List<SurfaceBox> list)
    {
        const float eps = 0.01f;
        static bool Near(float a, float b) => MathF.Abs(a - b) < eps;
        bool merged = true;
        while (merged)
        {
            merged = false;
            for (int i = 0; i < list.Count && !merged; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    SurfaceBox a = list[i], b = list[j];
                    if (a.Kind != b.Kind) continue;
                    bool sameZ = Near(a.Min.Z, b.Min.Z) && Near(a.Max.Z, b.Max.Z), sameX = Near(a.Min.X, b.Min.X) && Near(a.Max.X, b.Max.X);
                    bool touchX = sameZ && (Near(a.Max.X, b.Min.X) || Near(b.Max.X, a.Min.X));
                    bool touchZ = sameX && (Near(a.Max.Z, b.Min.Z) || Near(b.Max.Z, a.Min.Z));
                    if (!touchX && !touchZ) continue;
                    list[i] = new SurfaceBox(Vector3.Min(a.Min, b.Min), Vector3.Max(a.Max, b.Max), a.Kind, a.Name);
                    list.RemoveAt(j);
                    merged = true;
                    break;
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Preenche o miolo: um objeto fechado (parede, caixa) visto de cima marca só o contorno, porque as faces de cima e
    /// de baixo ficam fora da faixa do corpo. O que não se alcança de fora (andando pelas células livres) é miolo.
    /// </summary>
    private static void FillInside(HashSet<(int X, int Z)> cells)
    {
        int x0 = cells.Min(c => c.X) - 1, x1 = cells.Max(c => c.X) + 1, z0 = cells.Min(c => c.Z) - 1, z1 = cells.Max(c => c.Z) + 1;
        if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 4_000_000) return; // objeto enorme (mais de 200 x 200 m): fica o contorno
        var outside = new HashSet<(int, int)>();
        var stack = new Stack<(int X, int Z)>();
        stack.Push((x0, z0));
        while (stack.Count > 0)
        {
            var (x, z) = stack.Pop();
            if (x < x0 || x > x1 || z < z0 || z > z1 || cells.Contains((x, z)) || !outside.Add((x, z))) continue;
            stack.Push((x + 1, z));
            stack.Push((x - 1, z));
            stack.Push((x, z + 1));
            stack.Push((x, z - 1));
        }
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                if (!outside.Contains((x, z))) cells.Add((x, z));
            }
        }
    }

    /// <summary>Corta o triângulo na faixa do corpo do andar (level + HeadY ≤ y ≤ level + KneeY).</summary>
    private static List<Vector3> ClipToSlab(List<Vector3> poly, float level = 0f)
    {
        poly = ClipPlane(poly, p => p.Y - (level + HeadY));  // y ≥ HeadY
        if (poly.Count == 0) return poly;
        return ClipPlane(poly, p => level + KneeY - p.Y);    // y ≤ KneeY
    }

    private static List<Vector3> ClipPlane(List<Vector3> poly, Func<Vector3, float> dist)
    {
        var outp = new List<Vector3>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector3 a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = dist(a), db = dist(b);
            if (da >= 0) outp.Add(a);
            if ((da >= 0) != (db >= 0)) outp.Add(Vector3.Lerp(a, b, da / (da - db)));
        }
        return outp;
    }

    /// <summary>Marca as células que o polígono (projetado no chão, XZ) toca: as arestas (paredes viram linhas) e o interior.</summary>
    private static void MarkPolygon(List<Vector3> poly, HashSet<(int X, int Z)> cells)
    {
        for (int i = 0; i < poly.Count; i++)
        {
            Vector3 a = poly[i], b = poly[(i + 1) % poly.Count];
            float len = MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            int steps = Math.Max(1, (int)MathF.Ceiling(len / (Cell * 0.5f)));
            for (int s = 0; s <= steps; s++)
            {
                Vector3 p = Vector3.Lerp(a, b, s / (float)steps);
                cells.Add(((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Z / Cell)));
            }
        }
        // interior (tampos de mesa, caixas vistas de cima): centros de célula dentro do polígono projetado
        float minX = poly.Min(p => p.X), maxX = poly.Max(p => p.X), minZ = poly.Min(p => p.Z), maxZ = poly.Max(p => p.Z);
        if (maxX - minX < Cell || maxZ - minZ < Cell) return;
        for (int x = (int)MathF.Floor(minX / Cell); x <= (int)MathF.Floor(maxX / Cell); x++)
        {
            for (int z = (int)MathF.Floor(minZ / Cell); z <= (int)MathF.Floor(maxZ / Cell); z++)
            {
                if (Inside(poly, (x + 0.5f) * Cell, (z + 0.5f) * Cell)) cells.Add((x, z));
            }
        }
    }

    private static bool Inside(List<Vector3> poly, float x, float z)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vector3 a = poly[i], b = poly[j];
            if ((a.Z > z) != (b.Z > z) && x < (b.X - a.X) * (z - a.Z) / (b.Z - a.Z) + a.X) inside = !inside;
        }
        return inside;
    }

    /// <summary>Junta células em retângulos (gulosamente: corridas em X, depois estica em Z enquanto a corrida se repete).</summary>
    public static List<(int X0, int Z0, int X1, int Z1)> Merge(HashSet<(int X, int Z)> cells)
    {
        var left = new HashSet<(int, int)>(cells);
        var rects = new List<(int, int, int, int)>();
        foreach (var c in cells.OrderBy(c => c.Z).ThenBy(c => c.X))
        {
            if (!left.Contains(c)) continue;
            int x1 = c.X;
            while (left.Contains((x1 + 1, c.Z))) x1++;
            int z1 = c.Z;
            while (Enumerable.Range(c.X, x1 - c.X + 1).All(x => left.Contains((x, z1 + 1)))) z1++;
            for (int z = c.Z; z <= z1; z++) for (int x = c.X; x <= x1; x++) left.Remove((x, z));
            rects.Add((c.X, c.Z, x1 + 1, z1 + 1));
        }
        return rects;
    }

    /// <summary>
    /// A conta do collision.c do jogo, igual (inteiros, unidades, divisão truncada): o autoteste COLLISIONTEST compara
    /// a posição que o PS1 calcula com esta. footY = altura dos pés (Y para baixo).
    /// </summary>
    public static (int X, int Z) ResolveUnits(IReadOnlyList<RoomColliderExport> boxes, int x, int z, int footY, int radius)
    {
        const int body = 1843;
        int r2 = radius * radius;
        for (int pass = 0; pass < 2; pass++)
        {
            bool pushed = false;
            foreach (RoomColliderExport b in boxes)
            {
                if (x + radius <= b.X0 || x - radius >= b.X1 || z + radius <= b.Z0 || z - radius >= b.Z1) continue;
                int topo = TopoUnits(b, x, z); // F23: a rampa no ponto (o mesmo do C)
                if (b.Y1 < footY - body || topo > footY) continue;
                if ((b.Flags & ColliderFloor) != 0 && topo >= footY - StepUpUnits) continue; // chão baixo: sobe nele
                if (b.ItemId >= FormaCirculo)
                {
                    pushed |= FormaEmpurra(b, ref x, ref z, radius); // KR3: o círculo ou a linha
                    continue;
                }
                int cx = Math.Clamp(x, b.X0, b.X1), cz = Math.Clamp(z, b.Z0, b.Z1);
                int dx = x - cx, dz = z - cz;
                int d2 = dx * dx + dz * dz;
                if (d2 >= r2) continue;
                if (d2 > 0)
                {
                    int d = (int)Physics.Ps1CollisionManifold.Sqrt64(d2);
                    if (d == 0) d = 1;
                    x = cx + dx * radius / d;
                    z = cz + dz * radius / d;
                }
                else
                {
                    int l = x - b.X0, rr = b.X1 - x, t = z - b.Z0, bt = b.Z1 - z;
                    int m = Math.Min(Math.Min(l, rr), Math.Min(t, bt));
                    if (m == l) x = b.X0 - radius;
                    else if (m == rr) x = b.X1 + radius;
                    else if (m == t) z = b.Z0 - radius;
                    else z = b.Z1 + radius;
                }
                pushed = true;
            }
            if (!pushed) break;
        }
        return (x, z);
    }

    /// <summary>
    /// KR3 (o collision.h do PS1): o item_id da caixa que faz dela outra forma dentro do envelope: o círculo inscrito
    /// (0xC1), a linha de (x0, z0) a (x1, z1) (0xC2) ou de (x0, z1) a (x1, z0) (0xC3), com a folga da linha.
    /// </summary>
    public const byte FormaCirculo = 0xC1, FormaLinha = 0xC2, FormaLinha2 = 0xC3;
    /// <summary>F23: a caixa de chão com item_id RampaBase + 1..4 é rampa (o <c>COLLIDER_RAMPA_*</c> do PS1) e o y1 dela é o
    /// topo do lado baixo (o y0, o do alto).</summary>
    public const byte RampaBase = 0xB0;

    /// <summary>A folga de cada lado da linha (COLLIDER_LINHA_ESPESSURA, ~6 cm).</summary>
    public const int LinhaEspessura = 64;

    /// <summary>O ponto da forma mais perto de (px, pz) e a folga em volta dela (o forma_perto do collision.c).</summary>
    public static (int X, int Z, int Folga) FormaPerto(RoomColliderExport b, int px, int pz)
    {
        if (b.ItemId == FormaCirculo) return ((b.X0 + b.X1) / 2, (b.Z0 + b.Z1) / 2, (b.X1 - b.X0) / 2);
        bool l1 = b.ItemId == FormaLinha;
        int ax = b.X0, bx = b.X1, az = l1 ? b.Z0 : b.Z1, bz = l1 ? b.Z1 : b.Z0;
        long dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
        long t = l2 > 0 ? ((long)(px - ax) * dx + (long)(pz - az) * dz) * 4096 / l2 : 0;
        t = Math.Clamp(t, 0, 4096);
        return (ax + (int)(dx * t / 4096), az + (int)(dz * t / 4096), LinhaEspessura);
    }

    /// <summary>Empurra (x, z) para fora da forma: a distância do ponto mais perto fica o raio + a folga (o forma_push).</summary>
    private static bool FormaEmpurra(RoomColliderExport b, ref int x, ref int z, int radius)
    {
        var (cx, cz, folga) = FormaPerto(b, x, z);
        int lim = radius + folga;
        long dx = x - cx, dz = z - cz, d2 = dx * dx + dz * dz;
        if (d2 >= (long)lim * lim) return false;
        int d = (int)Physics.Ps1CollisionManifold.Sqrt64(d2);
        if (d == 0)
        {
            (dx, dz, d) = (1, 0, 1); // em cima da forma: sai para +x
        }
        x = cx + (int)(dx * lim / d);
        z = cz + (int)(dz * lim / d);
        return true;
    }

    /// <summary>Bit de <see cref="RoomColliderExport.Flags"/> (COLLIDER_PISO no C): caixa de chão.</summary>
    public const byte ColliderFloor = 1;

    /// <summary>O degrau mais alto que se sobe andando: 35 cm (STEP_UP no collision.c).</summary>
    public const int StepUpUnits = 358;

    /// <summary>
    /// Quanto o jogador sobe por quadro num degrau (STEP_RISE), a queda (GRAVITY, por quadro²), o limite dela (FALL_MAX)
    /// e a velocidade de saída do pulo (JUMP_SPEED).
    /// </summary>
    public const int StepRise = 60, Gravity = 3, FallMax = 160, JumpSpeed = 55; // EF39 (21/11): FallMax de 80 para 160
    /// <summary>F23: a descida por quadro que, na rampa, ainda é andar (o RAMPA_COLA do collision.c).</summary>
    public const int RampaCola = 160;
    /// <summary>F23: fora da rampa, a descida que ainda é andar (5 cm, o DEGRAU_COLA do collision.c).</summary>
    public const int DegrauCola = 51;

    /// <summary>
    /// A conta do Collision_Penetra do jogo (sem os itens e as entidades escondidas): o círculo em (x, z), com os pés em
    /// footY, entra numa caixa mais de 4 unidades? O passo vertical usa para o teto do pulo (EF39).
    /// </summary>
    public static bool PenetraUnits(IReadOnlyList<RoomColliderExport> boxes, int x, int z, int footY, int radius)
    {
        const int body = 1843;
        int r = radius - 4;
        foreach (RoomColliderExport b in boxes)
        {
            if (x + r <= b.X0 || x - r >= b.X1 || z + r <= b.Z0 || z - r >= b.Z1) continue;
            int topo = TopoUnits(b, x, z);
            if (b.Y1 < footY - body || topo > footY) continue;
            if ((b.Flags & ColliderFloor) != 0 && topo >= footY - StepUpUnits) continue;
            if (b.ItemId >= FormaCirculo)
            {
                var (fx, fz, folga) = FormaPerto(b, x, z);
                long lim = r + folga, ex = x - fx, ez = z - fz;
                if (ex * ex + ez * ez < lim * lim) return true;
                continue;
            }
            int dx = x - Math.Clamp(x, b.X0, b.X1), dz = z - Math.Clamp(z, b.Z0, b.Z1);
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    /// <summary>
    /// A conta do Collision_GroundY do jogo: a altura do chão em (x, z) para quem está com os pés em footY (Y para
    /// baixo; 0 = o chão da sala): o topo mais alto das caixas de chão que contêm o ponto e estão até um degrau acima
    /// dos pés. Devolve false se a sala não tem caixa de chão (aí o jogo não mexe na altura).
    /// </summary>
    public static bool GroundUnits(IReadOnlyList<RoomColliderExport> boxes, int x, int z, int footY, out int ground) =>
        GroundUnits(boxes, x, z, footY, out ground, out _);

    private static bool GroundUnits(IReadOnlyList<RoomColliderExport> boxes, int x, int z, int footY, out int ground, out bool rampa)
    {
        ground = 0;
        rampa = false;
        bool any = false;
        foreach (RoomColliderExport b in boxes)
        {
            if ((b.Flags & ColliderFloor) == 0) continue;
            any = true;
            if (x < b.X0 || x >= b.X1 || z < b.Z0 || z >= b.Z1) continue;
            int topo = TopoUnits(b, x, z);
            if (topo < footY - StepUpUnits) continue; // alto demais: é parede
            if (topo < ground || (topo == ground && IsRampa(b))) (ground, rampa) = (topo, IsRampa(b)); // o pé da rampa ainda é rampa
        }
        return any;
    }

    private static bool IsRampa(RoomColliderExport b) => b.ItemId is > RampaBase and <= RampaBase + 4;

    /// <summary>F23: o piso_topo do collision.c: o topo no ponto (preso à caixa); na rampa, de Y1 (o lado baixo) a Y0.</summary>
    public static int TopoUnits(RoomColliderExport b, int x, int z)
    {
        (int de, int ate, int p) = (b.ItemId - RampaBase) switch
        {
            1 => (b.X0, b.X1, x),
            2 => (b.X1, b.X0, x),
            3 => (b.Z0, b.Z1, z),
            4 => (b.Z1, b.Z0, z),
            _ => (0, 0, 0),
        };
        if (ate == de) return b.Y0;
        int t = Math.Clamp((p - de) * 4096 / (ate - de), 0, 4096);
        return b.Y1 + ((b.Y0 - b.Y1) * t >> 12);
    }

    /// <summary>
    /// A conta do Collision_StepY: sobe o degrau aos poucos, cai com gravidade, para no chão. Sala sem caixa de chão: o
    /// chão é restY (a altura antes do pulo) e, parado no chão, nada muda.
    /// </summary>
    public static void StepUnits(IReadOnlyList<RoomColliderExport> boxes, int x, int z, ref int footY, ref int fall, int restY = 0)
    {
        if (!GroundUnits(boxes, x, z, footY, out int g, out bool rampa))
        {
            if (fall == 0 && footY >= restY) return;
            g = restY;
        }
        if (g < footY)
        {
            footY = Math.Max(g, footY - StepRise);
            fall = 0;
        }
        else if (fall == 0 && g - footY <= (rampa ? RampaCola : DegrauCola))
        {
            footY = g; // F23: descendo a rampa andando, os pés colam nela; o pé dela (até 5 cm) também
        }
        else if (g > footY)
        {
            fall = Math.Min(fall + Gravity, FallMax);
            // EF39 (21/11): subindo no pulo, a cabeça bate no teto e começa a cair (o mesmo do collision.c)
            // começa a cair na hora: o fall nunca fica 0 no ar, que é o sinal de pé no chão
            if (fall < 0 && PenetraUnits(boxes, x, z, footY + fall, 256)) fall = Gravity;
            footY += fall;
            if (footY >= g)
            {
                footY = g;
                fall = 0;
            }
        }
        else
        {
            fall = 0;
        }
    }

    /// <summary>A conta do Collision_TryJump: pula só parado no chão; devolve true se começou.</summary>
    public static bool TryJumpUnits(IReadOnlyList<RoomColliderExport> boxes, int x, int z, ref int footY, ref int fall, int restY = 0)
    {
        if (!GroundUnits(boxes, x, z, footY, out int g)) g = restY;
        if (fall != 0 || footY != g) return false;
        fall = -JumpSpeed;
        footY += fall;
        return true;
    }

    /// <summary>
    /// A mesma conta do collision.c do jogo, em metros: empurra o círculo (centro x, z; raio r) para fora das caixas
    /// (2 passadas, para os cantos). Devolve a posição final. Usada pelos testes e pela prévia do Studio.
    /// </summary>
    public static (float X, float Z) Resolve(IReadOnlyList<ColliderBox> boxes, float x, float z, float r)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (ColliderBox b in boxes)
            {
                if (b.Walk && (b.Rampa != 0 ? b.RampaY : b.Min.Y) >= -StepUpUnits / 1024f) continue; // degrau baixo ou o pé da rampa: sobe nele
                float cx = Math.Clamp(x, b.Min.X, b.Max.X), cz = Math.Clamp(z, b.Min.Z, b.Max.Z);
                float dx = x - cx, dz = z - cz, d2 = dx * dx + dz * dz;
                if (d2 >= r * r) continue;
                if (d2 > 1e-10f)
                {
                    float d = MathF.Sqrt(d2);
                    x = cx + dx / d * r;
                    z = cz + dz / d * r;
                }
                else
                {
                    // centro dentro da caixa: sai pelo lado mais perto
                    float l = x - b.Min.X, rr = b.Max.X - x, t = z - b.Min.Z, bt = b.Max.Z - z, m = MathF.Min(MathF.Min(l, rr), MathF.Min(t, bt));
                    if (m == l) x = b.Min.X - r;
                    else if (m == rr) x = b.Max.X + r;
                    else if (m == t) z = b.Min.Z - r;
                    else z = b.Max.Z + r;
                }
            }
        }
        return (x, z);
    }
}
