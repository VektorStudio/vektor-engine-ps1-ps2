using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// FBX binário (versões 7.x). Implementação própria, escrita a partir da estrutura do formato documentada no
/// importador do Blender (scripts/addons_core/io_scene_fbx/parse_fbx.py e import_fbx.py, no código-fonte da
/// documentação do projeto): cabeçalho "Kaydara FBX Binary", elementos aninhados com deslocamentos de 32 bits
/// (versão &lt; 7500) ou 64 bits, propriedades tipadas e arrays opcionalmente comprimidos com zlib.
/// <para>
/// Lê: GlobalSettings (eixos Up/Front/Coord e UnitScaleFactor em centímetros), objetos Model com a hierarquia
/// (Connections "OO") e as transformações locais (translação, rotação com a ordem de eixos, escala, pré/pós
/// rotação, pivôs e transformação geométrica), Geometry (Vertices + PolygonVertexIndex, polígonos em leque) e a
/// cor difusa dos materiais por polígono. Saída nos eixos do Blender (Z para cima), convertida depois para o PS1.
/// FBX em texto (ASCII, antigo) não é lido.
/// </para>
/// </summary>
public static class FbxReader
{
    private static readonly byte[] Magic = "Kaydara FBX Binary  \0\x1a\0"u8.ToArray();

    /// <summary>Um elemento do FBX: o nome, as propriedades (números em double, textos, bytes e arrays em double[]) e os filhos.</summary>
    internal sealed class Elem(string id, List<object> props)
    {
        public string Id { get; } = id;
        public List<object> Props { get; } = props;
        public List<Elem> Children { get; } = [];

        public Elem? Child(string id) => Children.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>Lê o arquivo e devolve as malhas em metros, nos eixos do Blender (X direita, Y frente, Z cima).</summary>
    public static LoadedModel Read(string path)
    {
        List<Elem> roots = ReadRoots(File.ReadAllBytes(path), out uint version);
        return Build(roots, path, version);
    }

    /// <summary>Os elementos do topo do arquivo (FBXHeaderExtension, GlobalSettings, Objects, Connections...) e a versão.</summary>
    internal static List<Elem> ReadRoots(byte[] data, out uint version)
    {
        if (data.Length < 27 || !data.AsSpan(0, 23).SequenceEqual(Magic))
        {
            throw new NotSupportedException("FBX em texto (ASCII) ou arquivo inválido: exporte como FBX binário, glTF ou OBJ.");
        }
        version = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(23));
        bool wide = version >= 7500;
        int pos = 27;
        var roots = new List<Elem>();
        while (pos < data.Length)
        {
            Elem? e = ReadElem(data, ref pos, wide);
            if (e == null) break;
            roots.Add(e);
        }
        return roots;
    }

    private static Elem? ReadElem(byte[] d, ref int pos, bool wide)
    {
        int hdr = wide ? 25 : 13;
        if (pos + hdr > d.Length) return null;
        long end = wide ? (long)BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(pos)) : BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos));
        long nProps = wide ? (long)BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(pos + 8)) : BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos + 4));
        int nameLen = d[pos + hdr - 1];
        if (end == 0) // sentinela de fim de lista
        {
            pos += hdr;
            return null;
        }
        if (end > d.Length) throw new InvalidDataException("FBX truncado.");
        string id = Encoding.ASCII.GetString(d, pos + hdr, nameLen);
        pos += hdr + nameLen;
        var props = new List<object>((int)Math.Min(nProps, 1024));
        for (long i = 0; i < nProps; i++) props.Add(ReadProp(d, ref pos));
        var elem = new Elem(id, props);
        while (pos < end)
        {
            Elem? c = ReadElem(d, ref pos, wide);
            if (c == null) break;
            elem.Children.Add(c);
        }
        pos = (int)end;
        return elem;
    }

    private static object ReadProp(byte[] d, ref int pos)
    {
        char t = (char)d[pos++];
        ReadOnlySpan<byte> s = d.AsSpan(pos);
        switch (t)
        {
            case 'Y': pos += 2; return (double)BinaryPrimitives.ReadInt16LittleEndian(s);
            case 'C': pos += 1; return s[0] != 0 ? 1.0 : 0.0;
            case 'B': pos += 1; return s[0] != 0 ? 1.0 : 0.0;
            case 'Z': pos += 1; return (double)(sbyte)s[0];
            case 'I': pos += 4; return (double)BinaryPrimitives.ReadInt32LittleEndian(s);
            case 'F': pos += 4; return (double)BinaryPrimitives.ReadSingleLittleEndian(s);
            case 'D': pos += 8; return BinaryPrimitives.ReadDoubleLittleEndian(s);
            case 'L': pos += 8; return BinaryPrimitives.ReadInt64LittleEndian(s);
            case 'S' or 'R':
            {
                int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(s);
                pos += 4;
                byte[] raw = d.AsSpan(pos, len).ToArray();
                pos += len;
                return t == 'S' ? Encoding.UTF8.GetString(raw) : raw;
            }
            case 'f' or 'd' or 'l' or 'i' or 'b' or 'c':
            {
                int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(s);
                uint encoding = BinaryPrimitives.ReadUInt32LittleEndian(s[4..]);
                int compLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(s[8..]);
                pos += 12;
                int stride = t switch { 'f' or 'i' => 4, 'd' or 'l' => 8, _ => 1 };
                byte[] raw = d.AsSpan(pos, compLen).ToArray();
                pos += compLen;
                if (encoding == 1)
                {
                    using var z = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
                    var outp = new byte[count * stride];
                    int read = 0;
                    while (read < outp.Length)
                    {
                        int n = z.Read(outp, read, outp.Length - read);
                        if (n == 0) throw new InvalidDataException("FBX: array comprimido truncado.");
                        read += n;
                    }
                    raw = outp;
                }
                var arr = new double[count];
                for (int i = 0; i < count; i++)
                {
                    ReadOnlySpan<byte> v = raw.AsSpan(i * stride);
                    arr[i] = t switch
                    {
                        'f' => BinaryPrimitives.ReadSingleLittleEndian(v),
                        'd' => BinaryPrimitives.ReadDoubleLittleEndian(v),
                        'l' => BinaryPrimitives.ReadInt64LittleEndian(v),
                        'i' => BinaryPrimitives.ReadInt32LittleEndian(v),
                        _ => v[0],
                    };
                }
                return arr;
            }
            default:
                throw new InvalidDataException($"FBX: tipo de propriedade desconhecido '{t}'.");
        }
    }

    // ------------------------------------------------------------------ cena

    internal static Dictionary<string, List<object>> Props70(Elem? obj)
    {
        var map = new Dictionary<string, List<object>>(StringComparer.Ordinal);
        Elem? p70 = obj?.Child("Properties70");
        if (p70 == null) return map;
        foreach (Elem p in p70.Children.Where(c => c.Id == "P" && c.Props.Count > 0 && c.Props[0] is string))
        {
            map[(string)p.Props[0]] = p.Props.Skip(4).ToList();
        }
        return map;
    }

    internal static Vector3 Vec(Dictionary<string, List<object>> p, string name, Vector3 def) =>
        p.TryGetValue(name, out var v) && v.Count >= 3 && v[0] is double x && v[1] is double y && v[2] is double z
            ? new Vector3((float)x, (float)y, (float)z)
            : def;

    internal static double Num(Dictionary<string, List<object>> p, string name, double def) =>
        p.TryGetValue(name, out var v) && v.Count >= 1 && v[0] is double x ? x : def;

    internal static string NameOf(Elem e) =>
        e.Props.Count > 1 && e.Props[1] is string s ? s.Split('\0')[0] : e.Id;

    internal static long IdOf(Elem e) => e.Props.Count > 0 && e.Props[0] is long l ? l : 0;

    private static LoadedModel Build(List<Elem> roots, string path, uint version)
    {
        var model = new LoadedModel { SourcePath = path, Format = string.Create(CultureInfo.InvariantCulture, $"FBX {version / 1000}.{version % 1000 / 100}") };
        Elem objects = roots.FirstOrDefault(r => r.Id == "Objects") ?? throw new InvalidDataException("FBX sem a seção Objects.");
        var settings = Props70(roots.FirstOrDefault(r => r.Id == "GlobalSettings"));

        // eixos do arquivo -> eixos do Blender (tabela RIGHT_HAND_AXES do importador do Blender)
        int up = (int)Num(settings, "UpAxis", 2), upSign = (int)Num(settings, "UpAxisSign", 1);
        int front = (int)Num(settings, "FrontAxis", 1), frontSign = (int)Num(settings, "FrontAxisSign", 1);
        int coord = (int)Num(settings, "CoordAxis", 0), coordSign = (int)Num(settings, "CoordAxisSign", 1);
        Matrix4x4 axis = AxisToBlender(up, upSign, front, frontSign, coord, coordSign, model.Warnings);
        // a unidade-base do FBX é o centímetro: UnitScaleFactor = centímetros por unidade do arquivo
        float meters = (float)(Num(settings, "UnitScaleFactor", 1.0) / 100.0);
        Matrix4x4 global = axis * Matrix4x4.CreateScale(meters);

        var models = objects.Children.Where(c => c.Id == "Model").ToDictionary(IdOf);
        var geoms = objects.Children.Where(c => c.Id == "Geometry").ToDictionary(IdOf);
        var materials = objects.Children.Where(c => c.Id == "Material").ToDictionary(IdOf);
        var parentOf = new Dictionary<long, long>();
        var geomOf = new Dictionary<long, long>();
        var matsOf = new Dictionary<long, List<long>>();
        foreach (Elem c in roots.FirstOrDefault(r => r.Id == "Connections")?.Children.Where(c => c.Id == "C") ?? [])
        {
            if (c.Props.Count < 3 || c.Props[0] is not "OO" || c.Props[1] is not long child || c.Props[2] is not long parent) continue;
            if (geoms.ContainsKey(child) && models.ContainsKey(parent)) geomOf[parent] = child;
            else if (models.ContainsKey(child)) parentOf[child] = parent;
            else if (materials.ContainsKey(child) && models.ContainsKey(parent))
            {
                if (!matsOf.TryGetValue(parent, out var list)) matsOf[parent] = list = [];
                list.Add(child);
            }
        }

        var worldCache = new Dictionary<long, Matrix4x4>();
        Matrix4x4 World(long id, int depth)
        {
            if (worldCache.TryGetValue(id, out var w)) return w;
            if (depth > 256) throw new InvalidDataException("FBX: hierarquia cíclica.");
            Matrix4x4 local = LocalTransform(Props70(models[id]), out _);
            w = parentOf.TryGetValue(id, out long p) && models.ContainsKey(p) ? local * World(p, depth + 1) : local;
            worldCache[id] = w;
            return w;
        }

        foreach (var (modelId, geomId) in geomOf)
        {
            Elem g = geoms[geomId];
            if (g.Child("Vertices")?.Props.FirstOrDefault() is not double[] v || g.Child("PolygonVertexIndex")?.Props.FirstOrDefault() is not double[] idx) continue;
            Matrix4x4 geo = GeometricTransform(Props70(models[modelId]));
            Matrix4x4 world = geo * World(modelId, 0) * global;
            var mesh = new SceneMesh { Name = NameOf(models[modelId]) };
            for (int i = 0; i + 2 < v.Length; i += 3)
            {
                mesh.Positions.Add(Vector3.Transform(new Vector3((float)v[i], (float)v[i + 1], (float)v[i + 2]), world));
            }
            // cor por polígono: LayerElementMaterial/Materials (ByPolygon ou AllSame) + DiffuseColor do material
            var palette = (matsOf.TryGetValue(modelId, out var ml) ? ml : []).Select(m => DiffuseColor(materials[m])).ToList();
            Elem? layer = g.Child("LayerElementMaterial");
            double[]? polyMat = layer?.Child("Materials")?.Props.FirstOrDefault() as double[];
            bool allSame = layer?.Child("MappingInformationType")?.Props.FirstOrDefault() is "AllSame";
            bool mirrored = world.GetDeterminant() < 0;
            var poly = new List<int>();
            int polyIndex = 0;
            foreach (double raw in idx)
            {
                int k = (int)raw;
                bool last = k < 0;
                if (last) k = -k - 1; // índice negativo = último vértice do polígono
                if (k >= mesh.Positions.Count) throw new InvalidDataException($"FBX '{mesh.Name}': índice de vértice fora do intervalo.");
                poly.Add(k);
                if (!last) continue;
                int mi = polyMat == null ? 0 : (int)(allSame ? polyMat[0] : polyIndex < polyMat.Length ? polyMat[polyIndex] : 0);
                (byte R, byte G, byte B) c = mi >= 0 && mi < palette.Count ? palette[mi] : ((byte)200, (byte)200, (byte)200);
                for (int i = 1; i + 1 < poly.Count; i++)
                {
                    mesh.Triangles.Add(mirrored
                        ? new MeshTriangle(poly[0], poly[i + 1], poly[i], c.R, c.G, c.B)
                        : new MeshTriangle(poly[0], poly[i], poly[i + 1], c.R, c.G, c.B));
                }
                poly.Clear();
                polyIndex++;
            }
            if (mesh.Triangles.Count > 0) model.Meshes.Add(mesh);
        }
        return model;
    }

    private static (byte, byte, byte) DiffuseColor(Elem mat)
    {
        var p = Props70(mat);
        Vector3 c = Vec(p, "DiffuseColor", new Vector3(-1));
        if (c.X < 0) c = Vec(p, "Diffuse", new Vector3(0.8f));
        return (ModelLoader.ToByte(c.X), ModelLoader.ToByte(c.Y), ModelLoader.ToByte(c.Z));
    }

    /// <summary>
    /// Transformação local do FBX (vetor coluna): T · Roff · Rp · Rpre · R · Rpost⁻¹ · Rp⁻¹ · Soff · Sp · S · Sp⁻¹.
    /// Aqui em System.Numerics (vetor-linha), na ordem inversa. Pré/pós rotação só valem com RotationActive.
    /// </summary>
    private static Matrix4x4 LocalTransform(Dictionary<string, List<object>> p, out bool usedPivots)
    {
        Vector3 rp0 = Vec(p, "RotationPivot", Vector3.Zero), sp0 = Vec(p, "ScalingPivot", Vector3.Zero);
        usedPivots = rp0 != Vector3.Zero || sp0 != Vector3.Zero;
        return LocalTransform(p, Vec(p, "Lcl Translation", Vector3.Zero), Vec(p, "Lcl Rotation", Vector3.Zero), Vec(p, "Lcl Scaling", Vector3.One));
    }

    /// <summary>A mesma transformação local com a translação, a rotação (graus) e a escala dadas (os valores de um quadro
    /// da animação); o resto (pivôs, pré/pós rotação, ordem) vem das propriedades.</summary>
    internal static Matrix4x4 LocalTransform(Dictionary<string, List<object>> p, Vector3 t, Vector3 r, Vector3 s)
    {
        Vector3 roff = Vec(p, "RotationOffset", Vector3.Zero), rp = Vec(p, "RotationPivot", Vector3.Zero);
        Vector3 soff = Vec(p, "ScalingOffset", Vector3.Zero), sp = Vec(p, "ScalingPivot", Vector3.Zero);
        bool active = Num(p, "RotationActive", 0) != 0;
        int order = active ? (int)Num(p, "RotationOrder", 0) : 0;
        Matrix4x4 pre = active ? Euler(Vec(p, "PreRotation", Vector3.Zero), 0) : Matrix4x4.Identity;
        Matrix4x4 post = active ? Euler(Vec(p, "PostRotation", Vector3.Zero), 0) : Matrix4x4.Identity;
        Matrix4x4.Invert(post, out Matrix4x4 postInv);
        return Matrix4x4.CreateTranslation(-sp) * Matrix4x4.CreateScale(s) * Matrix4x4.CreateTranslation(sp) *
               Matrix4x4.CreateTranslation(soff) * Matrix4x4.CreateTranslation(-rp) * postInv * Euler(r, order) * pre *
               Matrix4x4.CreateTranslation(rp) * Matrix4x4.CreateTranslation(roff) * Matrix4x4.CreateTranslation(t);
    }

    internal static Matrix4x4 GeometricTransform(Dictionary<string, List<object>> p) =>
        Matrix4x4.CreateScale(Vec(p, "GeometricScaling", Vector3.One)) * Euler(Vec(p, "GeometricRotation", Vector3.Zero), 0) *
        Matrix4x4.CreateTranslation(Vec(p, "GeometricTranslation", Vector3.Zero));

    /// <summary>Rotação de Euler em graus. Ordem FBX 0=XYZ (gira X, depois Y, depois Z), 1=XZY, 2=YZX, 3=YXZ, 4=ZXY, 5=ZYX.</summary>
    internal static Matrix4x4 Euler(Vector3 deg, int order)
    {
        Matrix4x4 x = Matrix4x4.CreateRotationX(deg.X * MathF.PI / 180f), y = Matrix4x4.CreateRotationY(deg.Y * MathF.PI / 180f),
            z = Matrix4x4.CreateRotationZ(deg.Z * MathF.PI / 180f);
        // vetor-linha: a primeira rotação aplicada fica à esquerda
        return order switch
        {
            1 => x * z * y,
            2 => y * z * x,
            3 => y * x * z,
            4 => z * x * y,
            5 => z * y * x,
            _ => x * y * z,
        };
    }

    /// <summary>
    /// Matriz que leva coordenadas do arquivo para os eixos do Blender (cima = Z, frente = Y), a partir de
    /// GlobalSettings, invertendo a tabela RIGHT_HAND_AXES do importador do Blender.
    /// </summary>
    internal static Matrix4x4 AxisToBlender(int up, int upSign, int front, int frontSign, int coord, int coordSign, List<string> warnings)
    {
        var table = new Dictionary<(int, int, int, int, int, int), (string Up, string Fwd)>
        {
            [(0, 1, 1, 1, 2, 1)] = ("X", "-Y"), [(0, 1, 1, -1, 2, -1)] = ("X", "Y"), [(0, 1, 2, 1, 1, -1)] = ("X", "-Z"), [(0, 1, 2, -1, 1, 1)] = ("X", "Z"),
            [(0, -1, 1, 1, 2, -1)] = ("-X", "-Y"), [(0, -1, 1, -1, 2, 1)] = ("-X", "Y"), [(0, -1, 2, 1, 1, 1)] = ("-X", "-Z"), [(0, -1, 2, -1, 1, -1)] = ("-X", "Z"),
            [(1, 1, 0, 1, 2, -1)] = ("Y", "-X"), [(1, 1, 0, -1, 2, 1)] = ("Y", "X"), [(1, 1, 2, 1, 0, 1)] = ("Y", "-Z"), [(1, 1, 2, -1, 0, -1)] = ("Y", "Z"),
            [(1, -1, 0, 1, 2, 1)] = ("-Y", "-X"), [(1, -1, 0, -1, 2, -1)] = ("-Y", "X"), [(1, -1, 2, 1, 0, -1)] = ("-Y", "-Z"), [(1, -1, 2, -1, 0, 1)] = ("-Y", "Z"),
            [(2, 1, 0, 1, 1, 1)] = ("Z", "-X"), [(2, 1, 0, -1, 1, -1)] = ("Z", "X"), [(2, 1, 1, 1, 0, -1)] = ("Z", "-Y"), [(2, 1, 1, -1, 0, 1)] = ("Z", "Y"),
            [(2, -1, 0, 1, 1, -1)] = ("-Z", "-X"), [(2, -1, 0, -1, 1, 1)] = ("-Z", "X"), [(2, -1, 1, 1, 0, 1)] = ("-Z", "-Y"), [(2, -1, 1, -1, 0, -1)] = ("-Z", "Y"),
        };
        if (!table.TryGetValue((up, upSign, front, frontSign, coord, coordSign), out var names))
        {
            warnings.Add("FBX com sistema de eixos fora da tabela do Blender: usado Z para cima, Y para frente.");
            names = ("Z", "Y");
        }
        static Vector3 Dir(string n)
        {
            float s = n[0] == '-' ? -1 : 1;
            return n[^1] switch { 'X' => new Vector3(s, 0, 0), 'Y' => new Vector3(0, s, 0), _ => new Vector3(0, 0, s) };
        }
        Vector3 u = Dir(names.Up), f = Dir(names.Fwd), r = Vector3.Cross(f, u);
        // blender = (dot(v, r), dot(v, f), dot(v, u)); em vetor-linha as colunas da matriz são r, f, u
        return new Matrix4x4(r.X, f.X, u.X, 0, r.Y, f.Y, u.Y, 0, r.Z, f.Z, u.Z, 0, 0, 0, 0, 1);
    }
}
