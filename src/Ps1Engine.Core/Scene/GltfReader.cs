using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// glTF 2.0 (especificação pública do Khronos Group): <c>.gltf</c> (JSON + buffers externos ou embutidos em base64)
/// e <c>.glb</c> (binário: cabeçalho "glTF", bloco JSON e bloco BIN). Lê a hierarquia de nós com as transformações
/// (matriz ou translação/rotação/escala), cada primitiva de triângulos (modos 4, 5 e 6), índices de 8/16/32 bits,
/// a cor por vértice COLOR_0 ou a cor base do material, a UV (TEXCOORD_0) e a imagem da textura de cor do material
/// (baseColorTexture, embutida no .glb, em base64 ou em arquivo ao lado). Cada material com textura vira um objeto
/// separado (no PS1 cada objeto usa uma textura). Skins e animações são ignoradas.
/// </summary>
public static class GltfReader
{
    private const uint GlbMagic = 0x46546C67;      // "glTF"
    private const uint ChunkJson = 0x4E4F534A;     // "JSON"
    private const uint ChunkBin = 0x004E4942;      // "BIN\0"

    public static LoadedModel Read(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        string json;
        byte[]? glbBin = null;
        if (file.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(file) == GlbMagic)
        {
            int pos = 12;
            json = string.Empty;
            while (pos + 8 <= file.Length)
            {
                int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pos));
                uint type = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pos + 4));
                if (pos + 8 + len > file.Length) throw new InvalidDataException("GLB truncado.");
                if (type == ChunkJson) json = Encoding.UTF8.GetString(file, pos + 8, len);
                else if (type == ChunkBin) glbBin = file.AsSpan(pos + 8, len).ToArray();
                pos += 8 + len;
            }
            if (json.Length == 0) throw new InvalidDataException("GLB sem bloco JSON.");
        }
        else
        {
            json = Encoding.UTF8.GetString(file);
        }
        using JsonDocument doc = JsonDocument.Parse(json);
        return new Context(doc.RootElement, Path.GetDirectoryName(path) ?? ".", glbBin, path).Build();
    }

    private sealed class Context(JsonElement root, string dir, byte[]? glbBin, string path)
    {
        private readonly Dictionary<int, byte[]> _buffers = [];
        private readonly LoadedModel _model = new() { SourcePath = path, Format = "glTF" };

        public LoadedModel Build()
        {
            if (root.TryGetProperty("asset", out var asset) && asset.TryGetProperty("version", out var ver) &&
                !(ver.GetString() ?? "").StartsWith('2'))
            {
                throw new NotSupportedException("Só glTF 2.0 é suportado.");
            }
            var roots = new List<int>();
            if (root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0)
            {
                int s = root.TryGetProperty("scene", out var si) ? si.GetInt32() : 0;
                if (scenes[s].TryGetProperty("nodes", out var nodes)) roots.AddRange(nodes.EnumerateArray().Select(n => n.GetInt32()));
            }
            else if (root.TryGetProperty("nodes", out var all))
            {
                roots.AddRange(Enumerable.Range(0, all.GetArrayLength()));
            }
            foreach (int n in roots) VisitNode(n, Matrix4x4.Identity, 0);
            if (_model.Meshes.Count == 0 && root.TryGetProperty("meshes", out var meshes))
            {
                for (int m = 0; m < meshes.GetArrayLength(); m++) AddMesh(m, Matrix4x4.Identity, null);
            }
            return _model;
        }

        private void VisitNode(int index, Matrix4x4 parent, int depth)
        {
            if (depth > 64) throw new InvalidDataException("Hierarquia de nós grande demais ou cíclica.");
            JsonElement node = root.GetProperty("nodes")[index];
            Matrix4x4 local = Matrix4x4.Identity;
            if (node.TryGetProperty("matrix", out var mat))
            {
                float[] m = mat.EnumerateArray().Select(e => e.GetSingle()).ToArray();
                // glTF guarda a matriz por colunas (vetor coluna); lida em ordem ela já é a transposta usada pelo System.Numerics
                local = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
            }
            else
            {
                Vector3 t = node.TryGetProperty("translation", out var tr) ? V3(tr) : Vector3.Zero;
                Vector3 s = node.TryGetProperty("scale", out var sc) ? V3(sc) : Vector3.One;
                Quaternion q = Quaternion.Identity;
                if (node.TryGetProperty("rotation", out var ro))
                {
                    float[] r = ro.EnumerateArray().Select(e => e.GetSingle()).ToArray();
                    q = new Quaternion(r[0], r[1], r[2], r[3]);
                }
                local = Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(t);
            }
            Matrix4x4 world = local * parent;
            string? name = node.TryGetProperty("name", out var nm) ? nm.GetString() : null;
            if (node.TryGetProperty("mesh", out var mi)) AddMesh(mi.GetInt32(), world, name);
            if (node.TryGetProperty("children", out var ch))
            {
                foreach (var c in ch.EnumerateArray()) VisitNode(c.GetInt32(), world, depth + 1);
            }
        }

        private void AddMesh(int meshIndex, Matrix4x4 world, string? nodeName)
        {
            JsonElement mesh = root.GetProperty("meshes")[meshIndex];
            string baseName = nodeName ?? (mesh.TryGetProperty("name", out var n) ? n.GetString() : null) ??
                              string.Create(CultureInfo.InvariantCulture, $"Malha {meshIndex}");
            // uma malha por imagem de textura (-1 = sem textura); a primeira fica com o nome da malha
            var parts = new Dictionary<int, SceneMesh>();
            SceneMesh Part(int image)
            {
                if (parts.TryGetValue(image, out SceneMesh? m)) return m;
                m = new SceneMesh { Name = parts.Count == 0 ? baseName : $"{baseName} ({(image < 0 ? "cor" : ImageName(image))})" };
                if (image >= 0) m.SourceImage = Image(image);
                parts[image] = m;
                return m;
            }
            foreach (JsonElement prim in mesh.GetProperty("primitives").EnumerateArray())
            {
                int mode = prim.TryGetProperty("mode", out var md) ? md.GetInt32() : 4;
                if (mode is < 4 or > 6)
                {
                    _model.Warnings.Add($"'{baseName}': primitiva de pontos/linhas ignorada (modo {mode}).");
                    continue;
                }
                JsonElement attrs = prim.GetProperty("attributes");
                if (!attrs.TryGetProperty("POSITION", out var posAcc)) continue;
                float[][] pos = ReadAccessor(posAcc.GetInt32());
                float[][]? col = attrs.TryGetProperty("COLOR_0", out var ca) ? ReadAccessor(ca.GetInt32()) : null;
                int image = TextureImage(prim, out int texCoordSet);
                float[][]? uv = image >= 0 && attrs.TryGetProperty($"TEXCOORD_{texCoordSet}", out var ta) ? ReadAccessor(ta.GetInt32()) : null;
                if (uv == null || Image(image) == null) image = -1;
                // com textura a cor é 128 (a textura sem mudar, como a modulação do PS1)
                (byte R, byte G, byte B) baseColor = image >= 0 ? ((byte)128, (byte)128, (byte)128) : MaterialColor(prim);
                SceneMesh sm = Part(image);
                int baseIndex = sm.Positions.Count;
                foreach (float[] p in pos) sm.Positions.Add(Vector3.Transform(new Vector3(p[0], p[1], p[2]), world));

                int[] idx = prim.TryGetProperty("indices", out var ia)
                    ? ReadAccessor(ia.GetInt32()).Select(v => (int)v[0]).ToArray()
                    : Enumerable.Range(0, pos.Length).ToArray();
                var tris = new List<(int, int, int)>();
                if (mode == 4) for (int i = 0; i + 2 < idx.Length; i += 3) tris.Add((idx[i], idx[i + 1], idx[i + 2]));
                else if (mode == 5) for (int i = 0; i + 2 < idx.Length; i++) tris.Add(i % 2 == 0 ? (idx[i], idx[i + 1], idx[i + 2]) : (idx[i + 1], idx[i], idx[i + 2]));
                else for (int i = 1; i + 1 < idx.Length; i++) tris.Add((idx[0], idx[i], idx[i + 1]));
                bool mirrored = world.GetDeterminant() < 0;
                foreach (var (a, b, c) in tris)
                {
                    if (a >= pos.Length || b >= pos.Length || c >= pos.Length) throw new InvalidDataException($"'{sm.Name}': índice de vértice fora do intervalo.");
                    var color = baseColor;
                    if (col != null && image < 0)
                    {
                        float r = (col[a][0] + col[b][0] + col[c][0]) / 3, g = (col[a][1] + col[b][1] + col[c][1]) / 3,
                              bl = (col[a][2] + col[b][2] + col[c][2]) / 3;
                        color = (ModelLoader.ToByte(ModelLoader.LinearToSrgb(r)), ModelLoader.ToByte(ModelLoader.LinearToSrgb(g)),
                            ModelLoader.ToByte(ModelLoader.LinearToSrgb(bl)));
                    }
                    var tri = mirrored
                        ? new MeshTriangle(baseIndex + a, baseIndex + c, baseIndex + b, color.R, color.G, color.B)
                        : new MeshTriangle(baseIndex + a, baseIndex + b, baseIndex + c, color.R, color.G, color.B);
                    if (image >= 0 && uv != null && a < uv.Length && b < uv.Length && c < uv.Length)
                    {
                        Vector2 ua = new(uv[a][0], uv[a][1]), ub = new(uv[b][0], uv[b][1]), uc = new(uv[c][0], uv[c][1]);
                        tri = tri with { Uv = mirrored ? TriangleUv.FromTexcoords(ua, uc, ub) : TriangleUv.FromTexcoords(ua, ub, uc) };
                    }
                    sm.Triangles.Add(tri);
                }
            }
            foreach (SceneMesh sm in parts.Values)
            {
                if (sm.Triangles.Count > 0) _model.Meshes.Add(sm);
            }
        }

        /// <summary>A imagem da textura de cor do material da primitiva (-1 = nenhuma) e o conjunto de UV dela.</summary>
        private int TextureImage(JsonElement prim, out int texCoordSet)
        {
            texCoordSet = 0;
            if (!prim.TryGetProperty("material", out var mi) || !root.TryGetProperty("materials", out var mats)) return -1;
            JsonElement mat = mats[mi.GetInt32()];
            if (!mat.TryGetProperty("pbrMetallicRoughness", out var pbr) || !pbr.TryGetProperty("baseColorTexture", out var bct)) return -1;
            if (bct.TryGetProperty("texCoord", out var tc)) texCoordSet = tc.GetInt32();
            if (!root.TryGetProperty("textures", out var texs)) return -1;
            JsonElement tex = texs[bct.GetProperty("index").GetInt32()];
            return tex.TryGetProperty("source", out var src) ? src.GetInt32() : -1;
        }

        private string ImageName(int image)
        {
            JsonElement img = root.GetProperty("images")[image];
            if (img.TryGetProperty("name", out var nm) && nm.GetString() is { Length: > 0 } s) return s;
            if (img.TryGetProperty("uri", out var u) && u.GetString() is { } uri && !uri.StartsWith("data:", StringComparison.Ordinal))
            {
                return Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(uri));
            }
            return string.Create(CultureInfo.InvariantCulture, $"textura {image}");
        }

        private readonly Dictionary<int, ImportedImage?> _images = [];

        /// <summary>Os bytes de uma imagem do glTF (bufferView do .glb, data: base64 ou arquivo ao lado).</summary>
        private ImportedImage? Image(int image)
        {
            if (image < 0) return null;
            if (_images.TryGetValue(image, out ImportedImage? cached)) return cached;
            JsonElement img = root.GetProperty("images")[image];
            byte[]? data = null;
            if (img.TryGetProperty("bufferView", out var bvEl))
            {
                JsonElement bv = root.GetProperty("bufferViews")[bvEl.GetInt32()];
                byte[] buf = Buffer(bv.GetProperty("buffer").GetInt32());
                int off = bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0, len = bv.GetProperty("byteLength").GetInt32();
                if (off + len > buf.Length) throw new InvalidDataException("Imagem do glTF passa do fim do buffer.");
                data = buf.AsSpan(off, len).ToArray();
            }
            else if (img.TryGetProperty("uri", out var uriEl) && uriEl.GetString() is { } uri)
            {
                if (uri.StartsWith("data:", StringComparison.Ordinal))
                {
                    int comma = uri.IndexOf(',', StringComparison.Ordinal);
                    if (comma > 0 && uri[..comma].EndsWith(";base64", StringComparison.Ordinal)) data = Convert.FromBase64String(uri[(comma + 1)..]);
                }
                else
                {
                    string file = Path.Combine(dir, Uri.UnescapeDataString(uri));
                    if (File.Exists(file)) data = File.ReadAllBytes(file);
                    else _model.Warnings.Add($"Imagem de textura não encontrada: {uri} (o objeto fica sem textura).");
                }
            }
            ImportedImage? result = data == null ? null : new ImportedImage(ImageName(image), data);
            _images[image] = result;
            return result;
        }

        private (byte, byte, byte) MaterialColor(JsonElement prim)
        {
            if (prim.TryGetProperty("material", out var mi) && root.TryGetProperty("materials", out var mats))
            {
                JsonElement mat = mats[mi.GetInt32()];
                if (mat.TryGetProperty("pbrMetallicRoughness", out var pbr) && pbr.TryGetProperty("baseColorFactor", out var bc))
                {
                    float[] c = bc.EnumerateArray().Select(e => e.GetSingle()).ToArray();
                    // baseColorFactor é linear (especificação): converter para sRGB, como o Blender mostra
                    return (ModelLoader.ToByte(ModelLoader.LinearToSrgb(c[0])), ModelLoader.ToByte(ModelLoader.LinearToSrgb(c[1])),
                        ModelLoader.ToByte(ModelLoader.LinearToSrgb(c[2])));
                }
            }
            return (200, 200, 200);
        }

        private static Vector3 V3(JsonElement a)
        {
            float[] v = a.EnumerateArray().Select(e => e.GetSingle()).ToArray();
            return new Vector3(v[0], v[1], v[2]);
        }

        private byte[] Buffer(int index)
        {
            if (_buffers.TryGetValue(index, out byte[]? b)) return b;
            JsonElement buf = root.GetProperty("buffers")[index];
            if (!buf.TryGetProperty("uri", out var uriEl))
            {
                b = glbBin ?? throw new InvalidDataException("Buffer sem 'uri' fora de um arquivo .glb.");
            }
            else
            {
                string uri = uriEl.GetString() ?? string.Empty;
                if (uri.StartsWith("data:", StringComparison.Ordinal))
                {
                    int comma = uri.IndexOf(',', StringComparison.Ordinal);
                    if (comma < 0 || !uri[..comma].EndsWith(";base64", StringComparison.Ordinal)) throw new InvalidDataException("Buffer 'data:' sem base64.");
                    b = Convert.FromBase64String(uri[(comma + 1)..]);
                }
                else
                {
                    string file = Path.Combine(dir, Uri.UnescapeDataString(uri));
                    if (!File.Exists(file)) throw new FileNotFoundException($"Buffer externo do glTF não encontrado: {uri}", file);
                    b = File.ReadAllBytes(file);
                }
            }
            _buffers[index] = b;
            return b;
        }

        /// <summary>Lê um accessor como valores float (normalizando inteiros quando 'normalized').</summary>
        private float[][] ReadAccessor(int index)
        {
            JsonElement acc = root.GetProperty("accessors")[index];
            if (acc.TryGetProperty("sparse", out _)) throw new NotSupportedException("Accessor 'sparse' do glTF não suportado.");
            int count = acc.GetProperty("count").GetInt32();
            int comps = (acc.GetProperty("type").GetString() ?? "") switch
            {
                "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4,
                var t => throw new NotSupportedException($"Tipo de accessor '{t}' não suportado."),
            };
            int ctype = acc.GetProperty("componentType").GetInt32();
            int csize = ctype switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException($"componentType {ctype} inválido.") };
            bool normalized = acc.TryGetProperty("normalized", out var nz) && nz.GetBoolean();
            var result = new float[count][];
            if (!acc.TryGetProperty("bufferView", out var bvEl))
            {
                for (int i = 0; i < count; i++) result[i] = new float[comps];
                return result;
            }
            JsonElement bv = root.GetProperty("bufferViews")[bvEl.GetInt32()];
            byte[] data = Buffer(bv.GetProperty("buffer").GetInt32());
            int offset = (bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0) +
                         (acc.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            int stride = bv.TryGetProperty("byteStride", out var bs) ? bs.GetInt32() : comps * csize;
            if (count > 0 && offset + (count - 1) * stride + comps * csize > data.Length) throw new InvalidDataException("Accessor passa do fim do buffer.");
            for (int i = 0; i < count; i++)
            {
                var v = new float[comps];
                for (int c = 0; c < comps; c++)
                {
                    ReadOnlySpan<byte> s = data.AsSpan(offset + i * stride + c * csize);
                    v[c] = ctype switch
                    {
                        5126 => BinaryPrimitives.ReadSingleLittleEndian(s),
                        5125 => BinaryPrimitives.ReadUInt32LittleEndian(s),
                        5123 => normalized ? BinaryPrimitives.ReadUInt16LittleEndian(s) / 65535f : BinaryPrimitives.ReadUInt16LittleEndian(s),
                        5122 => normalized ? Math.Max(BinaryPrimitives.ReadInt16LittleEndian(s) / 32767f, -1f) : BinaryPrimitives.ReadInt16LittleEndian(s),
                        5121 => normalized ? s[0] / 255f : s[0],
                        _ => normalized ? Math.Max((sbyte)s[0] / 127f, -1f) : (sbyte)s[0],
                    };
                }
                result[i] = v;
            }
            return result;
        }
    }
}
