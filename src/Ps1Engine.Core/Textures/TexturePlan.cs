using System.Numerics;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>Uma textura da biblioteca já com o lugar na VRAM: o que vai em cada triângulo do TMD.</summary>
public sealed record PlannedTexture(TextureEntry Entry, string CdPath, ushort Tsb, ushort Cba, int UOffset, int VOffset, int Linhas = 1)
{
    /// <summary>B4: as faixas de acabamento da textura (as linhas de cada uma; a faixa 1 é a primeira), do faixas.json.</summary>
    public IReadOnlyList<(int Y0, int Y1)> Faixas { get; init; } = [];

    /// <summary>A faixa escolhida (1, 2...) em linhas, ou null (0 ou fora: a textura inteira).</summary>
    public (int Y0, int Y1)? FaixaDa(int faixa) => faixa >= 1 && faixa <= Faixas.Count ? Faixas[faixa - 1] : null;

    /// <summary>A paleta da variante (B3): a linha v fica logo abaixo da 0 na VRAM (CBA + v · 64, o Y da paleta + v).</summary>
    public ushort CbaDa(int variante) => (ushort)(Cba + Math.Clamp(variante, 0, Linhas - 1) * 64);
}

/// <summary>
/// Plano das texturas do projeto na VRAM: as mesmas posições que o <see cref="AssetCdStager"/> grava nas TIM do CD
/// (o alocador é determinístico, pela ordem dos nomes). Com ele o TMD da sala já sai com a página (TSB), a paleta (CBA)
/// e o UV dentro da página, sem nada calculado no PS1.
/// </summary>
public sealed class TexturePlan
{
    private readonly Dictionary<string, PlannedTexture> _byName = new(StringComparer.Ordinal);

    public List<string> Problems { get; } = [];

    public IReadOnlyCollection<PlannedTexture> All => _byName.Values;

    public PlannedTexture? Find(string name) => _byName.GetValueOrDefault(name);

    private readonly Dictionary<(ushort Cba, ushort Tsb), Vector3?> _media = [];

    /// <summary>
    /// A cor média (0..1) da textura de um triângulo, pela paleta e a página dele (DT-201: o rebote de cor da oclusão de
    /// ambiente). Os pixels transparentes (a cor 0 do PS1, alfa 0 na leitura) não contam. null = a textura não é do plano.
    /// </summary>
    public Vector3? MeanColor(FaceTexture ft)
    {
        if (_media.TryGetValue((ft.Cba, ft.Tsb), out Vector3? m)) return m;
        PlannedTexture? t = _byName.Values.FirstOrDefault(x => x.Tsb == ft.Tsb && ft.Cba >= x.Cba && ft.Cba < x.Cba + x.Linhas * 64 && (ft.Cba - x.Cba) % 64 == 0);
        int linha = t == null ? 0 : (ft.Cba - t.Cba) / 64;
        m = t == null ? null : linha == 0 ? MeanColor(t.Entry.Argb) : MeanColor(ArgbDaLinha(t.Entry.Path, linha));
        _media[(ft.Cba, ft.Tsb)] = m;
        return m;
    }

    /// <summary>Os pixels da textura com a paleta da linha dada (B3: a cor média da variante, para o rebatimento).</summary>
    public static int[] ArgbDaLinha(string timPath, int linha)
    {
        var (w, h, _, clut, idx) = TextureLibrary.DecodeIndexed(File.ReadAllBytes(timPath));
        int cores = clut.Length / Math.Max(1, VariantesDePaleta.Linhas(File.ReadAllBytes(timPath)));
        var r = new int[w * h];
        for (int i = 0; i < r.Length; i++)
        {
            int k = linha * cores + idx[i];
            r[i] = TextureLibrary.Argb(k < clut.Length ? clut[k] : (ushort)0);
        }
        return r;
    }

    /// <summary>A cor média (0..1) de pixels ARGB, sem os transparentes; null se não sobra nenhum.</summary>
    public static Vector3? MeanColor(IReadOnlyList<int> argb)
    {
        double r = 0, g = 0, b = 0;
        int n = 0;
        foreach (int p in argb)
        {
            if ((uint)p >> 24 == 0) continue;
            r += (p >> 16) & 0xFF;
            g += (p >> 8) & 0xFF;
            b += p & 0xFF;
            n++;
        }
        return n == 0 ? null : new Vector3((float)(r / n / 255), (float)(g / n / 255), (float)(b / n / 255));
    }

    /// <summary>TSB como o getTPage do SDK: x/64, y/256 (e o bit de 512), transparência e modo de cor (0 = 4 bits, 1 = 8 bits).</summary>
    public static ushort TPage(int bpp, int x, int y) =>
        (ushort)(((x & 0x3c0) >> 6) | ((y & 0x100) >> 4) | ((y & 0x200) << 2) | ((bpp == 8 ? 1 : 0) << 7));

    /// <summary>CBA como o getClut do SDK.</summary>
    public static ushort Clut(int x, int y) => (ushort)((y << 6) | ((x >> 4) & 0x3f));

    public static TexturePlan Build(string projectDir)
    {
        var plan = new TexturePlan();
        List<(string CdName, string File, byte[] Data)> inputs = AssetCdStager.TextureInputs(projectDir);
        var (screenW, screenH) = World.ScreenMode.Of(projectDir);
        VramLayout layout = VramAllocator.Allocate(inputs.Select(t => (t.CdName, t.Data)), [], screenW, screenH);
        plan.Problems.AddRange(layout.Errors);
        var library = TextureLibrary.Scan(projectDir).ToDictionary(e => Path.GetFullPath(e.Path), StringComparer.OrdinalIgnoreCase);
        var faixas = FaixasDeAcabamento.Ler(projectDir);
        foreach (var (cdName, file, _) in inputs)
        {
            if (!library.TryGetValue(Path.GetFullPath(file), out TextureEntry? entry) || entry.Width == 0) continue; // não é da biblioteca
            VramPlacement? p = layout.Placements.FirstOrDefault(x => x.Name == cdName);
            if (p?.Clut is not { } clut)
            {
                plan.Problems.Add($"Textura '{entry.Name}' sem lugar na VRAM.");
                continue;
            }
            int perUnit = 16 / p.Bpp; // pixels por unidade de 16 bits
            plan._byName[entry.Name] = new PlannedTexture(entry, $"\\ASSETS\\TEXTURES\\{cdName};1", TPage(p.Bpp, p.Image.X, p.Image.Y),
                Clut(clut.X, clut.Y), p.Image.X % 64 * perUnit, p.Image.Y % 256, clut.H)
            {
                Faixas = faixas.TryGetValue(entry.Name, out var fl) ? [.. fl.Select(f => (f.Y0, f.Y1))] : [],
            };
        }
        return plan;
    }

    /// <summary>
    /// Malha para o TMD: triângulos lisos (cor por face) e, nas malhas com textura, os pedaços com UV na página. As
    /// posições já estão no espaço do TMD; <paramref name="uvSpace"/> leva cada posição para o espaço em que a repetição
    /// é medida (metros do mundo: para entidades, a escala do objeto).
    /// </summary>
    public MeshData ToMeshData(IEnumerable<Scene.SceneMesh> meshes, Func<Vector3, Vector3>? uvSpace, List<string> problems, ISet<string> usedTextures) =>
        ToMeshData(meshes, uvSpace, problems, usedTextures, null);

    /// <summary>Um decalque já com a textura dele no plano (B5): o retângulo, a textura e o tamanho dela em texels.</summary>
    public sealed record DecalquePlanejado(Decalques.Retangulo R, PlannedTexture Tex);

    /// <summary>
    /// Igual; com <paramref name="decalques"/> (B5), a parede embaixo de cada decalque é recortada e o pedaço de dentro
    /// sai com a textura do decalque (a parede e a mancha já juntas no PC).
    /// </summary>
    public MeshData ToMeshData(IEnumerable<Scene.SceneMesh> meshes, Func<Vector3, Vector3>? uvSpace, List<string> problems, ISet<string> usedTextures,
                               IReadOnlyList<DecalquePlanejado>? decalques)
    {
        var data = new MeshData();
        uvSpace ??= p => p;
        decalques ??= [];
        // um triângulo pronto: a textura (null = liso com a cor) e a UV em texels da textura dele
        void Emitir(Vector3 a, Vector3 b, Vector3 c, Vector3 n, PlannedTexture? t, Vector2 ua, Vector2 ub, Vector2 uc, Vector4 cor, byte mistura, ushort cba)
        {
            int i0 = data.Positions.Count;
            data.Positions.Add(a);
            data.Positions.Add(b);
            data.Positions.Add(c);
            data.Triangles.Add(new TriangleFace(i0, i0 + 1, i0 + 2, 0, n));
            data.FaceBlend.Add(mistura);
            if (t == null)
            {
                data.FaceColors.Add(cor);
                data.FaceTextures.Add(null);
                return;
            }
            data.FaceColors.Add(Vector4.One);
            byte U(float u) => (byte)Math.Clamp((int)MathF.Round(u) + t.UOffset, 0, 255);
            byte Vb(float v) => (byte)Math.Clamp((int)MathF.Round(v) + t.VOffset, 0, 255);
            data.FaceTextures.Add(new FaceTexture(U(ua.X), Vb(ua.Y), U(ub.X), Vb(ub.Y), U(uc.X), Vb(uc.Y), cba, t.Tsb));
        }
        // um triângulo de parede, recortado pelos decalques que encostam nele (sem decalque: sai como está)
        void ComDecalques(Vector3 a, Vector3 b, Vector3 c, Vector3 n, PlannedTexture? t, Vector2 ua, Vector2 ub, Vector2 uc, Vector4 cor, byte mistura, ushort cba)
        {
            var paredes = new List<Vector3[]> { new[] { a, b, c } };
            var feitos = new List<(Vector3[] Poly, DecalquePlanejado D)>();
            foreach (DecalquePlanejado d in decalques)
            {
                if (!Decalques.NaParede(d.R, a, b, c)) continue;
                var resto = new List<Vector3[]>();
                foreach (Vector3[] poly in paredes)
                {
                    for (int k = 1; k + 1 < poly.Length; k++)
                    {
                        var (fora, dentro) = Decalques.Recortar(d.R, poly[0], poly[k], poly[k + 1]);
                        resto.AddRange(fora);
                        if (dentro != null) feitos.Add((dentro, d));
                    }
                }
                paredes = resto;
            }
            if (feitos.Count == 0)
            {
                Emitir(a, b, c, n, t, ua, ub, uc, cor, mistura, cba);
                return;
            }
            foreach (Vector3[] poly in paredes)
                for (int k = 1; k + 1 < poly.Length; k++)
                    Emitir(poly[0], poly[k], poly[k + 1], n, t, Decalques.UvEm(poly[0], a, b, c, ua, ub, uc),
                        Decalques.UvEm(poly[k], a, b, c, ua, ub, uc), Decalques.UvEm(poly[k + 1], a, b, c, ua, ub, uc), cor, mistura, cba);
            foreach (var (poly, d) in feitos)
            {
                usedTextures.Add(d.Tex.Entry.Name);
                Vector2 Uv(Vector3 p)
                {
                    Vector2 l = d.R.Local(p);
                    return new Vector2(Math.Clamp(l.X / d.R.Largura * d.Tex.Entry.Width - 0.5f, 0, d.Tex.Entry.Width - 1),
                                       Math.Clamp(l.Y / d.R.Altura * d.Tex.Entry.Height - 0.5f, 0, d.Tex.Entry.Height - 1));
                }
                for (int k = 1; k + 1 < poly.Length; k++)
                    Emitir(poly[0], poly[k], poly[k + 1], n, d.Tex, Uv(poly[0]), Uv(poly[k]), Uv(poly[k + 1]), Vector4.One, mistura, d.Tex.Cba);
            }
        }
        var expandedMeshes = new List<Scene.SceneMesh>();
        foreach (Scene.SceneMesh m0 in meshes)
        {
            if (!m0.Triangles.Any(t => t.TextureName != null))
            {
                expandedMeshes.Add(m0);
                continue;
            }
            string? fallback = m0.Texture?.Name;
            foreach (var grp in m0.Triangles.GroupBy(t => t.TextureName ?? fallback ?? string.Empty))
            {
                string? texKey = grp.Key.Length == 0 ? null : grp.Key;
                var sub = new Scene.SceneMesh
                {
                    Name = m0.Name,
                    Mistura = m0.Mistura,
                    Decalque = m0.Decalque,
                    Texture = texKey == null ? null : (m0.Texture != null ? m0.Texture with { Name = texKey } : new ObjectTexture(texKey)),
                };
                sub.Positions.AddRange(m0.Positions);
                sub.Triangles.AddRange(grp);
                expandedMeshes.Add(sub);
            }
        }
        foreach (Scene.SceneMesh m in expandedMeshes)
        {
            PlannedTexture? tex = m.Texture is { } ot ? Find(ot.Name) : null;
            if (m.Texture is { } missing && tex == null) problems.Add($"'{m.Name}': a textura '{missing.Name}' não está na biblioteca (assets/textures/tex_{missing.Name}.tim).");
            int baseIndex = data.Positions.Count;
            if (tex == null && decalques.Count > 0)
            {
                // B5: a parede lisa também recebe o decalque (a cor dela entra na textura do decalque)
                foreach (Scene.MeshTriangle t in m.Triangles)
                {
                    Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
                    ComDecalques(a, b, c, Vector3.Zero, null, default, default, default, new Vector4(t.R / 255f, t.G / 255f, t.B / 255f, 1f), m.Mistura, 0);
                }
                continue;
            }
            if (tex == null)
            {
                data.Positions.AddRange(m.Positions);
                foreach (Scene.MeshTriangle t in m.Triangles)
                {
                    data.Triangles.Add(new TriangleFace(baseIndex + t.I0, baseIndex + t.I1, baseIndex + t.I2, 0, Vector3.Zero));
                    data.FaceColors.Add(new Vector4(t.R / 255f, t.G / 255f, t.B / 255f, 1f));
                    data.FaceTextures.Add(null);
                    data.FaceBlend.Add(m.Mistura);
                }
                continue;
            }
            usedTextures.Add(tex.Entry.Name);
            int variante = m.Texture!.Variante;
            if (variante < 0 || variante >= tex.Linhas)
            {
                problems.Add($"'{m.Name}': a textura '{tex.Entry.Name}' não tem a variante {variante} (tem {tex.Linhas - 1}; veja assets/textures/variantes.json).");
                variante = 0;
            }
            ushort cba = tex.CbaDa(variante);
            List<(TexturedTriangle Piece, Vector3 Normal)> pieces;
            try
            {
                if (m.Texture!.Faixa > 0 && tex.FaixaDa(m.Texture.Faixa) == null)
                    problems.Add($"'{m.Name}': a textura '{tex.Entry.Name}' não tem a faixa {m.Texture.Faixa} (veja assets/textures/faixas.json).");
                pieces = MapMesh(m, uvSpace, m.Texture!.TileMeters, tex.Entry.Width, tex.Entry.Height, tex.FaixaDa(m.Texture.Faixa));
            }
            catch (ArgumentException ex)
            {
                problems.Add($"'{m.Name}': {ex.Message}");
                continue;
            }
            foreach (var (piece, n) in pieces)
                ComDecalques(piece.P0, piece.P1, piece.P2, n, tex, piece.Uv0, piece.Uv1, piece.Uv2, Vector4.One, m.Mistura, cba);
        }
        return data;
    }

    /// <summary>
    /// Pedaços com textura de uma malha (posições no espaço da malha, UV em texels de uma textura w×h) e a normal da face
    /// de origem. É a conta da exportação; a Prévia PS1 do viewport usa a mesma.
    /// </summary>
    public static List<(TexturedTriangle Piece, Vector3 Normal)> MapMesh(Scene.SceneMesh m, Func<Vector3, Vector3>? uvSpace, float tileMeters, int w, int h,
                                                                       (int Y0, int Y1)? faixa = null)
    {
        uvSpace ??= p => p;
        var result = new List<(TexturedTriangle, Vector3)>();
        // UV própria (ilhas feitas à mão ou vindas do modelo): o triângulo vai inteiro, com a UV no centro dos texels
        // (U·w − ½: o texel X vira o byte X), sem corte por repetição
        foreach (Scene.MeshTriangle t in m.Triangles)
        {
            if (t.Uv is not { } uv) continue;
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            Vector2 Tx(Vector2 q) => new(Math.Clamp(q.X * w - 0.5f, 0, w - 1), Math.Clamp(q.Y * h - 0.5f, 0, h - 1));
            result.Add((new TexturedTriangle(a, b, c, Tx(uv.A), Tx(uv.B), Tx(uv.C)), Vector3.Cross(b - a, c - a)));
        }
        foreach (List<int> poly in Faces(m))
        {
            Vector3 a = m.Positions[poly[0]], b = m.Positions[poly[1]], c = m.Positions[poly[2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            // a face (1 triângulo, ou o retângulo de 2) é cortada inteira: cada repetição vira 2 triângulos
            var face = poly.Select(i => uvSpace(m.Positions[i])).ToList();
            List<TexturedTriangle> pieces = TextureMapping.MapPolygon(face, tileMeters, w, h, faixa);
            // a UV é medida no espaço da repetição; as posições voltam pela mesma proporção (a face é plana)
            Vector3 ua = face[0], ub = face[1], uc = face[2];
            foreach (TexturedTriangle piece in pieces)
            {
                result.Add((piece with { P0 = Back(piece.P0, ua, ub, uc, a, b, c), P1 = Back(piece.P1, ua, ub, uc, a, b, c), P2 = Back(piece.P2, ua, ub, uc, a, b, c) }, n));
            }
        }
        return result;
    }

    /// <summary>
    /// Faces da malha: cada triângulo, ou dois vizinhos que formam um quadrilátero plano e convexo (a face de uma caixa)
    /// juntos num polígono só — na ordem dos vértices do primeiro (mesma face para fora).
    /// </summary>
    public static List<List<int>> Faces(Scene.SceneMesh m)
    {
        var faces = new List<List<int>>();
        var used = new bool[m.Triangles.Count];
        var byEdge = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            Scene.MeshTriangle t = m.Triangles[i];
            foreach (var (x, y) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
            {
                var key = x < y ? (x, y) : (y, x);
                if (!byEdge.TryGetValue(key, out var l)) byEdge[key] = l = [];
                l.Add(i);
            }
        }
        Vector3 Normal(Scene.MeshTriangle t) => Vector3.Cross(m.Positions[t.I1] - m.Positions[t.I0], m.Positions[t.I2] - m.Positions[t.I0]);
        for (int i = 0; i < m.Triangles.Count; i++) used[i] = m.Triangles[i].Uv != null; // esses vão com a própria UV
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            Scene.MeshTriangle t = m.Triangles[i];
            int[] v = [t.I0, t.I1, t.I2];
            Vector3 n = Normal(t);
            List<int>? merged = null;
            for (int e = 0; e < 3 && merged == null; e++)
            {
                int a = v[e], b = v[(e + 1) % 3], c = v[(e + 2) % 3];
                foreach (int j in byEdge[a < b ? (a, b) : (b, a)])
                {
                    if (j == i || used[j]) continue;
                    Scene.MeshTriangle u = m.Triangles[j];
                    int d = u.I0 != a && u.I0 != b ? u.I0 : u.I1 != a && u.I1 != b ? u.I1 : u.I2;
                    Vector3 nu = Normal(u);
                    if (n.LengthSquared() < 1e-14f || nu.LengthSquared() < 1e-14f || Vector3.Dot(Vector3.Normalize(n), Vector3.Normalize(nu)) < 0.9999f) continue;
                    List<int> quad = [a, d, b, c];
                    if (!Convex(quad, n)) continue;
                    used[j] = true;
                    merged = quad;
                    break;
                }
            }
            faces.Add(merged ?? [.. v]);
        }
        return faces;

        bool Convex(List<int> q, Vector3 n)
        {
            for (int k = 0; k < q.Count; k++)
            {
                Vector3 p0 = m.Positions[q[k]], p1 = m.Positions[q[(k + 1) % q.Count]], p2 = m.Positions[q[(k + 2) % q.Count]];
                if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p1), n) <= 0) return false;
            }
            return true;
        }
    }

    /// <summary>Ponto do espaço da UV de volta ao espaço do TMD, pelas coordenadas baricêntricas no triângulo original.</summary>
    private static Vector3 Back(Vector3 q, Vector3 ua, Vector3 ub, Vector3 uc, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 v0 = ub - ua, v1 = uc - ua, v2 = q - ua;
        float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1), d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
        float den = d00 * d11 - d01 * d01;
        if (MathF.Abs(den) < 1e-20f) return a;
        float wb = (d11 * d20 - d01 * d21) / den, wc = (d00 * d21 - d01 * d20) / den;
        return a + (b - a) * wb + (c - a) * wc;
    }
}
