using System.Globalization;
using System.Numerics;
using System.Xml;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>Um prédio do OSM: o contorno no chão (metros, x e z) e a altura.</summary>
public sealed record PredioOsm(List<Vector2> Contorno, float Altura);

/// <summary>Uma rua do OSM: a linha no chão (metros) e a largura.</summary>
public sealed record RuaOsm(List<Vector2> Linha, float Largura);

/// <summary>
/// O recorte do OpenStreetMap → prédios e ruas (item 38, a seção 1 da aba Modelagem 3D). Lê o arquivo <c>.osm</c> (XML)
/// que o usuário exporta no openstreetmap.org (os dados são ODbL: o uso comercial vale com a atribuição "© OpenStreetMap
/// contributors", que vai para a origem do asset e para os créditos). A latitude e a longitude viram metros em volta do
/// centro do recorte (a projeção equirretangular, boa para alguns quilômetros). Os prédios (as vias com "building") sobem
/// pela altura ("height"), pelos andares ("building:levels" × 3 m) ou 6 m; o telhado é fechado pelo corte de orelhas. As
/// ruas (as vias com "highway") viram faixas no chão, com a largura pelo tipo.
/// </summary>
public static class Osm
{
    public const string Atribuicao = "© OpenStreetMap contributors (ODbL 1.0)";
    public const float AlturaPadrao = 6f, AlturaAndar = 3f;

    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    public static (List<PredioOsm> Predios, List<RuaOsm> Ruas) Ler(string xml)
    {
        var doc = new XmlDocument { XmlResolver = null };
        using (var sr = new StringReader(xml))
        using (var xr = XmlReader.Create(sr, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            doc.Load(xr);
        var nos = new Dictionary<string, (double Lat, double Lon)>();
        foreach (XmlElement n in doc.GetElementsByTagName("node"))
            if (double.TryParse(n.GetAttribute("lat"), NumberStyles.Float, Ci, out double la) && double.TryParse(n.GetAttribute("lon"), NumberStyles.Float, Ci, out double lo))
                nos[n.GetAttribute("id")] = (la, lo);
        if (nos.Count == 0) return ([], []);
        double lat0 = nos.Values.Average(v => v.Lat), lon0 = nos.Values.Average(v => v.Lon);
        double mPorGrauLat = 111_132.0, mPorGrauLon = 111_320.0 * Math.Cos(lat0 * Math.PI / 180);
        // o norte para o -Z (na tela, para frente): x = leste, z = sul
        Vector2 Metros((double Lat, double Lon) g) => new((float)((g.Lon - lon0) * mPorGrauLon), (float)(-(g.Lat - lat0) * mPorGrauLat));
        var predios = new List<PredioOsm>();
        var ruas = new List<RuaOsm>();
        foreach (XmlElement w in doc.GetElementsByTagName("way"))
        {
            var tags = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (XmlElement t in w.GetElementsByTagName("tag")) tags[t.GetAttribute("k")] = t.GetAttribute("v");
            var pts = new List<Vector2>();
            foreach (XmlElement nd in w.GetElementsByTagName("nd"))
                if (nos.TryGetValue(nd.GetAttribute("ref"), out var g)) pts.Add(Metros(g));
            if (pts.Count < 2) continue;
            if (tags.ContainsKey("building") && pts.Count >= 4)
            {
                if (Vector2.DistanceSquared(pts[0], pts[^1]) < 1e-6f) pts.RemoveAt(pts.Count - 1); // a via fechada repete o 1º nó
                if (pts.Count < 3) continue;
                float h = AlturaPadrao;
                if (tags.TryGetValue("height", out string? hs) && float.TryParse(hs.Replace("m", "", StringComparison.Ordinal).Trim(), NumberStyles.Float, Ci, out float hv) && hv > 0) h = hv;
                else if (tags.TryGetValue("building:levels", out string? ls) && float.TryParse(ls, NumberStyles.Float, Ci, out float lv) && lv > 0) h = lv * AlturaAndar;
                predios.Add(new PredioOsm(pts, h));
            }
            else if (tags.TryGetValue("highway", out string? tipo))
            {
                float largura = tipo switch
                {
                    "motorway" or "trunk" or "primary" => 10f,
                    "secondary" or "tertiary" => 8f,
                    "footway" or "path" or "cycleway" or "steps" or "pedestrian" => 2.5f,
                    _ => 6f,
                };
                ruas.Add(new RuaOsm(pts, largura));
            }
        }
        return (predios, ruas);
    }

    private static float Area(IReadOnlyList<Vector2> p)
    {
        float a = 0;
        for (int i = 0; i < p.Count; i++) a += p[i].X * p[(i + 1) % p.Count].Y - p[(i + 1) % p.Count].X * p[i].Y;
        return a / 2;
    }

    /// <summary>O polígono em triângulos pelo corte de orelhas (os índices do contorno; o contorno no sentido anti-horário).</summary>
    public static List<(int, int, int)> Triangular(IReadOnlyList<Vector2> p)
    {
        var r = new List<(int, int, int)>();
        var idx = Enumerable.Range(0, p.Count).ToList();
        if (Area(p) < 0) idx.Reverse();
        static float Cruz(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        int guarda = 0;
        while (idx.Count > 3 && guarda++ < 10_000)
        {
            bool cortou = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                if (Cruz(p[a], p[b], p[c]) <= 1e-9f) continue; // côncavo
                bool dentro = false;
                foreach (int k in idx)
                {
                    if (k == a || k == b || k == c) continue;
                    if (Cruz(p[a], p[b], p[k]) >= 0 && Cruz(p[b], p[c], p[k]) >= 0 && Cruz(p[c], p[a], p[k]) >= 0)
                    {
                        dentro = true;
                        break;
                    }
                }
                if (dentro) continue;
                r.Add((a, b, c));
                idx.RemoveAt(i);
                cortou = true;
                break;
            }
            if (!cortou) break; // polígono degenerado: o resto fica de fora
        }
        if (idx.Count == 3) r.Add((idx[0], idx[1], idx[2]));
        return r;
    }

    /// <summary>A malha da cidade (Y para baixo: os prédios sobem para o -Y; as ruas a 5 cm acima do chão).</summary>
    public static SceneMesh Malha(IReadOnlyList<PredioOsm> predios, IReadOnlyList<RuaOsm> ruas, string nome = "cidade")
    {
        var m = new SceneMesh { Name = nome };
        foreach (PredioOsm pr in predios)
        {
            var c = pr.Contorno;
            int b = m.Positions.Count, n = c.Count;
            foreach (Vector2 q in c) m.Positions.Add(new Vector3(q.X, 0, q.Y));
            foreach (Vector2 q in c) m.Positions.Add(new Vector3(q.X, -pr.Altura, q.Y));
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                m.Triangles.Add(new MeshTriangle(b + i, b + n + i, b + n + j, 186, 180, 170));
                m.Triangles.Add(new MeshTriangle(b + i, b + n + j, b + j, 186, 180, 170));
            }
            foreach (var (x, y, z) in Triangular(c)) m.Triangles.Add(new MeshTriangle(b + n + x, b + n + z, b + n + y, 120, 70, 60));
        }
        foreach (RuaOsm rua in ruas)
        {
            for (int i = 0; i + 1 < rua.Linha.Count; i++)
            {
                Vector2 a = rua.Linha[i], d = rua.Linha[i + 1], dir = d - a;
                if (dir.LengthSquared() < 1e-6f) continue;
                Vector2 lado = Vector2.Normalize(new Vector2(-dir.Y, dir.X)) * (rua.Largura / 2);
                int b = m.Positions.Count;
                foreach (Vector2 q in new[] { a - lado, a + lado, d + lado, d - lado }) m.Positions.Add(new Vector3(q.X, -0.05f, q.Y));
                m.Triangles.Add(new MeshTriangle(b, b + 1, b + 2, 70, 70, 74));
                m.Triangles.Add(new MeshTriangle(b, b + 2, b + 3, 70, 70, 74));
            }
        }
        return m;
    }
}
