using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Arquivo de cena do viewport (<c>.ps1scene.json</c>, gravado em <c>&lt;projeto&gt;/scenes/</c>): objetos com
/// nome, pai, posição/rotação/escala e a malha embutida (malhas compartilhadas são gravadas uma vez só).
/// Formato de texto para poder ser lido em diffs e reparado à mão.
/// </summary>
public static class SceneFile
{
    public const string Extension = ".ps1scene.json";
    public const int CurrentVersion = 1;

    private sealed class FileDto
    {
        public int Version { get; set; } = CurrentVersion;
        public List<MeshDto> Meshes { get; set; } = [];
        public List<ObjectDto> Objects { get; set; } = [];
    }

    private sealed class MeshDto
    {
        public string Name { get; set; } = string.Empty;
        public float[] Positions { get; set; } = [];        // x, y, z por vértice (metros, eixos do PS1)
        public int[] Triangles { get; set; } = [];          // i0, i1, i2, rgb (0xRRGGBB) por triângulo

        /// <summary>UV própria (ilhas): u0, v0, u1, v1, u2, v2 por triângulo (0..1); NaN no u0 = sem UV. null = nenhuma.</summary>
        public float[]? Uvs { get; set; }

        /// <summary>A faixa da paleta de cada triângulo (item 53f); null = nenhuma.</summary>
        public byte[]? Faixas { get; set; }

        /// <summary>Textura por triângulo (null = usa a textura do objeto); null na malha = nenhuma face tem override.</summary>
        public string?[]? FaceTextures { get; set; }

        /// <summary>Cor RGB por vértice de cada triângulo (9 bytes/tri); null = nenhuma face tem pintura por vértice.</summary>
        public byte[]? VertexColors { get; set; }
    }

    private sealed class ObjectDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Mesh { get; set; }
        public float[] Position { get; set; } = [0, 0, 0];
        public float[] Rotation { get; set; } = [0, 0, 0];
        public float[] Scale { get; set; } = [1, 1, 1];
        public Guid? Parent { get; set; }
        public bool Hidden { get; set; }
        public ObjectKind Kind { get; set; }
        public List<ClipDto>? Clips { get; set; }
        public CharacterProfile? Profile { get; set; }
        public Textures.ObjectTexture? Texture { get; set; }
        public World.CollisionMode Collision { get; set; }
        public World.SurfaceKind Surface { get; set; }

        /// <summary>Material de prévia (só o Studio; o PS1 não tem PBR).</summary>
        public PreviewMaterial? Material { get; set; }

        /// <summary>O gatilho da câmera no chão (x0, z0, x1, z1 em metros); null = nenhum.</summary>
        public float[]? Gatilho { get; set; }

        /// <summary>O reflexo de metal no jogo (item 60e; 0 = nenhum).</summary>
        public float Reflexo { get; set; }

        /// <summary>A mistura no jogo (DT-421; 0 = opaco).</summary>
        public byte Mistura { get; set; }

        /// <summary>B5: o objeto é um decalque (1 = recorte, 2 = multiplicar; 0 = não é).</summary>
        public byte Decalque { get; set; }

        /// <summary>Nome do prefab de origem para propagação de edições em lote; null = sem vínculo.</summary>
        public string? PrefabSource { get; set; }

        public float? CameraFov { get; set; }
        public string? FundoImagem { get; set; }
        public byte? FundoBpp { get; set; }
        public List<FundoMascaraDef>? FundoMascaras { get; set; }
        public TentaculoConfig? Tentaculo { get; set; }
        public FisicaObjetoConfig? FisicaObj { get; set; }
    }

    private sealed class ClipDto
    {
        public string Name { get; set; } = string.Empty;
        public int Frames { get; set; } = 1;
        public bool Loop { get; set; }
        public Dictionary<string, float[]> Tracks { get; set; } = []; // por peça: quadro, px, py, pz, rx, ry, rz por chave

        /// <summary>A suavização de cada chave (item 6, 04/11/2026), na ordem das chaves; ausente = todas lineares.</summary>
        public Dictionary<string, byte[]>? Eases { get; set; }
    }

    private static ClipDto ToDto(AnimationClip c) => new()
    {
        Name = c.Name, Frames = c.FrameCount, Loop = c.Loop,
        Tracks = c.Tracks.ToDictionary(kv => kv.Key, kv => kv.Value.SelectMany(k => new[]
        {
            k.Frame, k.Position.X, k.Position.Y, k.Position.Z, k.RotationDegrees.X, k.RotationDegrees.Y, k.RotationDegrees.Z,
        }).ToArray()),
        Eases = c.Tracks.Values.Any(ks => ks.Any(k => k.Ease != KeyEase.Linear))
            ? c.Tracks.Where(kv => kv.Value.Any(k => k.Ease != KeyEase.Linear)).ToDictionary(kv => kv.Key, kv => kv.Value.Select(k => (byte)k.Ease).ToArray())
            : null,
    };

    private static AnimationClip FromDto(ClipDto d)
    {
        var tracks = new Dictionary<string, IReadOnlyList<Keyframe>>(StringComparer.Ordinal);
        foreach (var (part, v) in d.Tracks)
        {
            if (v.Length % 7 != 0) throw new InvalidDataException($"Clipe '{d.Name}', peça '{part}': chaves corrompidas.");
            var keys = new List<Keyframe>();
            byte[]? eases = d.Eases != null && d.Eases.TryGetValue(part, out byte[]? e) ? e : null;
            if (eases != null && eases.Length != v.Length / 7) throw new InvalidDataException($"Clipe '{d.Name}', peça '{part}': {eases.Length} suavizações para {v.Length / 7} chaves.");
            for (int i = 0; i < v.Length; i += 7)
            {
                int f = (int)v[i];
                if (f < 0 || f >= d.Frames) throw new InvalidDataException($"Clipe '{d.Name}': chave no quadro {f}, fora de 0..{d.Frames - 1}.");
                KeyEase ease = eases == null ? KeyEase.Linear : (KeyEase)eases[i / 7];
                if (!Enum.IsDefined(ease)) throw new InvalidDataException($"Clipe '{d.Name}', peça '{part}': suavização {eases![i / 7]} desconhecida.");
                keys.Add(new Keyframe(f, new Vector3(v[i + 1], v[i + 2], v[i + 3]), new Vector3(v[i + 4], v[i + 5], v[i + 6]), ease));
            }
            tracks[part] = keys;
        }
        try
        {
            return new AnimationClip(d.Name, d.Frames, d.Loop, tracks);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException($"Clipe '{d.Name}': {ex.Message}", ex);
        }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Save(SceneDocument doc, string path) => SaveObjects(doc.Objects, path);

    /// <summary>Grava só estes objetos (ex.: um personagem em characters/).</summary>
    public static void SaveObjects(IEnumerable<SceneObject> objects, string path)
    {
        var dto = new FileDto();
        var meshIndex = new Dictionary<SceneMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (SceneObject o in objects)
        {
            if (!meshIndex.TryGetValue(o.Mesh, out int mi))
            {
                mi = dto.Meshes.Count;
                meshIndex[o.Mesh] = mi;
                dto.Meshes.Add(new MeshDto
                {
                    Name = o.Mesh.Name,
                    Positions = o.Mesh.Positions.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray(),
                    Triangles = o.Mesh.Triangles.SelectMany(t => new[] { t.I0, t.I1, t.I2, (t.R << 16) | (t.G << 8) | t.B }).ToArray(),
                    Uvs = o.Mesh.Triangles.Any(t => t.Uv != null)
                        ? o.Mesh.Triangles.SelectMany(t => t.Uv is { } u ? new[] { u.A.X, u.A.Y, u.B.X, u.B.Y, u.C.X, u.C.Y }
                            : new[] { -1f, 0f, 0f, 0f, 0f, 0f }).ToArray() // -1: o triângulo sem UV (o JSON não aceita NaN)
                        : null,
                    Faixas = o.Mesh.Faixas is { } fx && fx.Count == o.Mesh.Triangles.Count ? [.. fx] : null,
                    FaceTextures = o.Mesh.Triangles.Any(t => t.TextureName != null)
                        ? o.Mesh.Triangles.Select(t => t.TextureName).ToArray()
                        : null,
                    VertexColors = o.Mesh.Triangles.Any(t => t.Cores != null)
                        ? o.Mesh.Triangles.SelectMany(t =>
                        {
                            var c = t.Cores ?? new TriangleCores(new(t.R, t.G, t.B), new(t.R, t.G, t.B), new(t.R, t.G, t.B));
                            return new[] { c.A.R, c.A.G, c.A.B, c.B.R, c.B.G, c.B.B, c.C.R, c.C.G, c.C.B };
                        }).ToArray()
                        : null,
                });
            }
            dto.Objects.Add(new ObjectDto
            {
                Id = o.Id, Name = o.Name, Mesh = mi, Hidden = o.Hidden, Parent = o.ParentId, Kind = o.Kind,
                Position = [o.Position.X, o.Position.Y, o.Position.Z],
                Rotation = [o.RotationDegrees.X, o.RotationDegrees.Y, o.RotationDegrees.Z],
                Scale = [o.Scale.X, o.Scale.Y, o.Scale.Z],
                Clips = o.Clips?.Select(ToDto).ToList(),
                Profile = o.Profile,
                Texture = o.Texture,
                Collision = o.Collision,
                Surface = o.Surface,
                Reflexo = o.Reflexo,
                Mistura = o.Mistura,
                Decalque = o.Decalque,
                PrefabSource = o.PrefabSource,
                Material = o.Material,
                Gatilho = o.Kind == ObjectKind.Camera ? o.Gatilho : null,
                CameraFov = o.Kind == ObjectKind.Camera ? o.CameraFov : null,
                FundoImagem = o.Kind == ObjectKind.Camera && !string.IsNullOrWhiteSpace(o.FundoImagem) ? o.FundoImagem : null,
                FundoBpp = o.Kind == ObjectKind.Camera && o.FundoBpp != 0 ? o.FundoBpp : null,
                FundoMascaras = o.Kind == ObjectKind.Camera && o.FundoMascaras is { Count: > 0 } fm ? [.. fm] : null,
                Tentaculo = o.Tentaculo?.Clone(),
                FisicaObj = o.FisicaObj?.Clone(),
            });
        }
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(dto, Options));
        File.Move(tmp, path, overwrite: true);
    }

    public static List<SceneObject> Load(string path)
    {
        FileDto dto = JsonSerializer.Deserialize<FileDto>(File.ReadAllText(path), Options)
                      ?? throw new InvalidDataException("Arquivo de cena vazio.");
        if (dto.Version > CurrentVersion) throw new InvalidDataException($"Cena gravada por uma versão mais nova (v{dto.Version}).");
        var meshes = new List<SceneMesh>();
        foreach (MeshDto m in dto.Meshes)
        {
            if (m.Positions.Length % 3 != 0 || m.Triangles.Length % 4 != 0) throw new InvalidDataException($"Malha '{m.Name}' corrompida.");
            if (m.Uvs != null && m.Uvs.Length != m.Triangles.Length / 4 * 6) throw new InvalidDataException($"Malha '{m.Name}': UV com tamanho errado.");
            var sm = new SceneMesh { Name = m.Name };
            for (int i = 0; i < m.Positions.Length; i += 3) sm.Positions.Add(new Vector3(m.Positions[i], m.Positions[i + 1], m.Positions[i + 2]));
            if (m.FaceTextures != null && m.FaceTextures.Length != m.Triangles.Length / 4)
                throw new InvalidDataException($"Malha '{m.Name}': texturas por face com tamanho errado.");
            if (m.VertexColors != null && m.VertexColors.Length != m.Triangles.Length / 4 * 9)
                throw new InvalidDataException($"Malha '{m.Name}': cores de vértice com tamanho errado.");
            for (int i = 0; i < m.Triangles.Length; i += 4)
            {
                int a = m.Triangles[i], b = m.Triangles[i + 1], c = m.Triangles[i + 2], rgb = m.Triangles[i + 3];
                if (a < 0 || b < 0 || c < 0 || a >= sm.Positions.Count || b >= sm.Positions.Count || c >= sm.Positions.Count)
                {
                    throw new InvalidDataException($"Malha '{m.Name}': índice fora do intervalo.");
                }
                var tri = new MeshTriangle(a, b, c, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                int ti = i / 4;
                int ui = ti * 6;
                if (m.Uvs != null && !float.IsNaN(m.Uvs[ui]) && m.Uvs[ui] >= 0)
                {
                    tri = tri with { Uv = new TriangleUv(new Vector2(m.Uvs[ui], m.Uvs[ui + 1]), new Vector2(m.Uvs[ui + 2], m.Uvs[ui + 3]), new Vector2(m.Uvs[ui + 4], m.Uvs[ui + 5])) };
                }
                if (m.FaceTextures != null && m.FaceTextures[ti] is { } ftex)
                {
                    if (!Textures.TextureLibrary.ValidName(ftex))
                        throw new InvalidDataException($"Malha '{m.Name}': textura por face '{ftex}' inválida.");
                    tri = tri with { TextureName = ftex };
                }
                if (m.VertexColors != null)
                {
                    int vi = ti * 9;
                    tri = tri with
                    {
                        Cores = new TriangleCores(
                            new(m.VertexColors[vi], m.VertexColors[vi + 1], m.VertexColors[vi + 2]),
                            new(m.VertexColors[vi + 3], m.VertexColors[vi + 4], m.VertexColors[vi + 5]),
                            new(m.VertexColors[vi + 6], m.VertexColors[vi + 7], m.VertexColors[vi + 8])),
                    };
                }
                sm.Triangles.Add(tri);
            }
            if (m.Faixas != null)
            {
                if (m.Faixas.Length != sm.Triangles.Count) throw new InvalidDataException($"Malha '{m.Name}': faixas com tamanho errado.");
                sm.Faixas = [.. m.Faixas];
            }
            meshes.Add(sm);
        }
        var result = new List<SceneObject>();
        foreach (ObjectDto o in dto.Objects)
        {
            if (o.Mesh < 0 || o.Mesh >= meshes.Count) throw new InvalidDataException($"Objeto '{o.Name}' aponta para uma malha inexistente.");
            result.Add(new SceneObject
            {
                Id = o.Id == Guid.Empty ? Guid.NewGuid() : o.Id, Name = o.Name, Mesh = meshes[o.Mesh], Hidden = o.Hidden, ParentId = o.Parent,
                Kind = Enum.IsDefined(o.Kind) ? o.Kind : ObjectKind.Scenery,
                Position = V(o.Position, 0), RotationDegrees = V(o.Rotation, 0), Scale = V(o.Scale, 1),
                Clips = o.Clips?.Select(FromDto).ToList(),
                Profile = o.Profile is { } pr && pr.Validate() is { Count: > 0 } bad
                    ? throw new InvalidDataException($"Personagem '{o.Name}': perfil inválido ({string.Join(", ", bad)}).")
                    : o.Profile,
                Texture = o.Texture is { } tx && (!Textures.TextureLibrary.ValidName(tx.Name) || tx.TileMeters is < Textures.ObjectTexture.MinTile or > Textures.ObjectTexture.MaxTile)
                    ? throw new InvalidDataException($"Objeto '{o.Name}': textura '{tx.Name}' ou repetição {tx.TileMeters} inválida.")
                    : o.Texture,
                Collision = Enum.IsDefined(o.Collision) ? o.Collision : World.CollisionMode.Automatico,
                Surface = Enum.IsDefined(o.Surface) ? o.Surface : World.SurfaceKind.Automatico,
                Material = o.Material?.Clamped(),
                Gatilho = o.Gatilho is { Length: 4 } g && g.All(float.IsFinite) && o.Kind == ObjectKind.Camera
                    ? [MathF.Min(g[0], g[2]), MathF.Min(g[1], g[3]), MathF.Max(g[0], g[2]), MathF.Max(g[1], g[3])]
                    : null,
                Reflexo = float.IsFinite(o.Reflexo) ? Math.Clamp(o.Reflexo, 0f, 1f) : 0f,
                Mistura = o.Mistura <= 4 ? o.Mistura : (byte)0,
                Decalque = o.Decalque <= 2 ? o.Decalque : (byte)0,
                PrefabSource = string.IsNullOrWhiteSpace(o.PrefabSource) ? null : o.PrefabSource,
                CameraFov = o.Kind == ObjectKind.Camera && o.CameraFov is { } cf && float.IsFinite(cf)
                    ? Math.Clamp(cf, CameraFixaOps.MinFovGraus, CameraFixaOps.MaxFovGraus)
                    : null,
                FundoImagem = o.Kind == ObjectKind.Camera && !string.IsNullOrWhiteSpace(o.FundoImagem) ? o.FundoImagem : null,
                FundoBpp = o.Kind == ObjectKind.Camera && (o.FundoBpp ?? 0) <= 1 ? (o.FundoBpp ?? 0) : (byte)0,
                FundoMascaras = o.Kind == ObjectKind.Camera && o.FundoMascaras is { Count: > 0 } lm ? [.. lm] : null,
                Tentaculo = o.Tentaculo?.Clone(),
                FisicaObj = o.FisicaObj?.Clone(),
            });
        }
        var ids = result.Select(r => r.Id).ToHashSet();
        foreach (SceneObject o in result.Where(r => r.ParentId is { } p && !ids.Contains(p))) o.ParentId = null; // pai que sumiu
        return result;
    }

    private static Vector3 V(float[] a, float def) => a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : new Vector3(def);
}
