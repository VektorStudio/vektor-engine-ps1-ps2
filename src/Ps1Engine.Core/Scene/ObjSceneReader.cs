using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Wavefront OBJ para a cena: <c>v</c> (com cor opcional "v x y z r g b"), <c>f</c> (triangulação em leque,
/// índices negativos), <c>o</c> (cada objeto vira uma malha), <c>usemtl</c> + <c>mtllib</c> (cor difusa Kd e a
/// imagem <c>map_Kd</c>), <c>vt</c> (UV; o OBJ mede V de baixo para cima). Cada material com imagem vira um objeto
/// separado (no PS1 cada objeto usa uma textura). Normais do arquivo são ignoradas (o TMD usa normal por face).
/// </summary>
public static class ObjSceneReader
{
    public static LoadedModel Read(string path)
    {
        string[] lines = File.ReadAllLines(path);
        var materials = new Dictionary<string, (byte R, byte G, byte B)>(StringComparer.Ordinal);
        var textures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string lib in lines.Where(l => l.TrimStart().StartsWith("mtllib ", StringComparison.Ordinal)))
        {
            string file = Path.Combine(Path.GetDirectoryName(path) ?? ".", lib.Trim()[7..].Trim());
            if (File.Exists(file)) ReadMtl(file, materials, textures);
        }
        return Parse(lines, Path.GetFileNameWithoutExtension(path), materials, path, textures);
    }

    /// <param name="textures">Material → caminho da imagem (map_Kd, já completo).</param>
    public static LoadedModel Parse(IEnumerable<string> lines, string name,
        IReadOnlyDictionary<string, (byte R, byte G, byte B)>? materials = null, string sourcePath = "",
        IReadOnlyDictionary<string, string>? textures = null)
    {
        var model = new LoadedModel { SourcePath = sourcePath, Format = "OBJ" };
        var positions = new List<Vector3>();
        var vcolors = new List<(byte, byte, byte)?>();
        var texcoords = new List<Vector2>();
        (byte R, byte G, byte B) current = (200, 200, 200);
        string? currentImage = null;
        var images = new Dictionary<string, ImportedImage?>(StringComparer.OrdinalIgnoreCase);
        // uma malha por (objeto, imagem); o mapa de vértices é de cada malha
        var meshes = new Dictionary<string, (SceneMesh Mesh, Dictionary<int, int> Remap)>(StringComparer.Ordinal);
        string objName = name;
        int lineNo = 0;
        int missingMtl = 0;

        (SceneMesh Mesh, Dictionary<int, int> Remap) Current()
        {
            string key = currentImage ?? string.Empty;
            if (!meshes.TryGetValue(key, out var e))
            {
                var m = new SceneMesh { Name = meshes.Count == 0 ? objName : $"{objName} ({(currentImage == null ? "cor" : Path.GetFileNameWithoutExtension(currentImage))})" };
                if (currentImage != null)
                {
                    if (!images.TryGetValue(currentImage, out ImportedImage? img))
                    {
                        img = File.Exists(currentImage) ? new ImportedImage(Path.GetFileNameWithoutExtension(currentImage), File.ReadAllBytes(currentImage)) : null;
                        if (img == null) model.Warnings.Add($"Imagem de textura não encontrada: {currentImage} (o objeto fica sem textura).");
                        images[currentImage] = img;
                    }
                    m.SourceImage = img;
                }
                e = (m, []);
                meshes[key] = e;
                model.Meshes.Add(m);
            }
            return e;
        }

        foreach (string raw in lines)
        {
            lineNo++;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] t = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            switch (t[0])
            {
                case "v":
                    if (t.Length < 4) throw new FormatException(Msg(lineNo, "vértice precisa de 3 coordenadas"));
                    positions.Add(new Vector3(F(t[1], lineNo), F(t[2], lineNo), F(t[3], lineNo)));
                    vcolors.Add(t.Length >= 7
                        ? (ModelLoader.ToByte(F(t[4], lineNo)), ModelLoader.ToByte(F(t[5], lineNo)), ModelLoader.ToByte(F(t[6], lineNo)))
                        : null);
                    break;
                case "vt":
                    if (t.Length < 3) throw new FormatException(Msg(lineNo, "coordenada de textura precisa de U e V"));
                    texcoords.Add(new Vector2(F(t[1], lineNo), F(t[2], lineNo)));
                    break;
                case "o":
                    objName = t.Length > 1 ? string.Join(' ', t.Skip(1)) : name;
                    meshes.Clear();
                    break;
                case "usemtl":
                    string mtl = t.Length > 1 ? t[1] : string.Empty;
                    if (materials != null && materials.TryGetValue(mtl, out var c)) current = c;
                    else if (textures == null || !textures.ContainsKey(mtl)) missingMtl++;
                    currentImage = textures != null && textures.TryGetValue(mtl, out string? img0) ? img0 : null;
                    break;
                case "f":
                    if (t.Length < 4) throw new FormatException(Msg(lineNo, "face precisa de pelo menos 3 vértices"));
                    var (m, remap) = Current();
                    int[] idx = new int[t.Length - 1];
                    var vt = new int[t.Length - 1];
                    for (int i = 1; i < t.Length; i++)
                    {
                        string[] parts = t[i].Split('/');
                        string first = parts[0];
                        vt[i - 1] = -1;
                        if (parts.Length > 1 && parts[1].Length > 0 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tk) && tk != 0)
                        {
                            int tg = tk > 0 ? tk - 1 : texcoords.Count + tk;
                            if (tg >= 0 && tg < texcoords.Count) vt[i - 1] = tg;
                        }
                        if (!int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) || k == 0)
                        {
                            throw new FormatException(Msg(lineNo, $"índice inválido '{t[i]}'"));
                        }
                        int g = k > 0 ? k - 1 : positions.Count + k;
                        if (g < 0 || g >= positions.Count) throw new FormatException(Msg(lineNo, $"índice {k} fora do intervalo"));
                        if (!remap.TryGetValue(g, out int local))
                        {
                            local = m.Positions.Count;
                            m.Positions.Add(positions[g]);
                            remap[g] = local;
                        }
                        idx[i - 1] = local;
                    }
                    var color = current;
                    if (vcolors[ToGlobal(t[1], positions.Count)] is { } vc0) color = vc0;
                    bool textured = m.SourceImage != null && vt.All(x => x >= 0);
                    if (m.SourceImage != null) color = (128, 128, 128); // a textura sem mudar (modulação 128 do PS1)
                    for (int i = 1; i + 1 < idx.Length; i++)
                    {
                        var tri = new MeshTriangle(idx[0], idx[i], idx[i + 1], color.R, color.G, color.B);
                        if (textured) tri = tri with { Uv = TriangleUv.FromTexcoords(texcoords[vt[0]], texcoords[vt[i]], texcoords[vt[i + 1]], flipV: true) };
                        m.Triangles.Add(tri);
                    }
                    break;
            }
        }
        if (positions.Count == 0 || model.Meshes.Sum(x => x.Triangles.Count) == 0) throw new FormatException("OBJ sem vértices ou sem faces.");
        if (missingMtl > 0 && materials is { Count: > 0 })
        {
            model.Warnings.Add($"{missingMtl} materiais citados no OBJ não estão no .mtl: cor cinza usada.");
        }
        return model;
    }

    private static int ToGlobal(string token, int count)
    {
        int k = int.Parse(token.Split('/')[0], NumberStyles.Integer, CultureInfo.InvariantCulture);
        return k > 0 ? k - 1 : count + k;
    }

    private static void ReadMtl(string file, Dictionary<string, (byte, byte, byte)> into, Dictionary<string, string> textures)
    {
        string? name = null;
        foreach (string raw in File.ReadAllLines(file))
        {
            string[] t = raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            if (t[0] == "newmtl" && t.Length > 1) name = t[1];
            else if (t[0].Equals("map_Kd", StringComparison.OrdinalIgnoreCase) && t.Length > 1 && name != null)
            {
                // a imagem é o último campo (antes dele podem vir opções como -s 1 1 1)
                textures[name] = Path.Combine(Path.GetDirectoryName(file) ?? ".", t[^1].Replace('\\', Path.DirectorySeparatorChar));
            }
            else if (t[0] == "Kd" && t.Length >= 4 && name != null &&
                     float.TryParse(t[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) &&
                     float.TryParse(t[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) &&
                     float.TryParse(t[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float b))
            {
                into[name] = (ModelLoader.ToByte(r), ModelLoader.ToByte(g), ModelLoader.ToByte(b));
            }
        }
    }

    private static float F(string s, int lineNo) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)
            ? v
            : throw new FormatException(Msg(lineNo, $"número inválido '{s}'"));

    private static string Msg(int line, string what) => string.Create(CultureInfo.InvariantCulture, $"OBJ linha {line}: {what}");
}
