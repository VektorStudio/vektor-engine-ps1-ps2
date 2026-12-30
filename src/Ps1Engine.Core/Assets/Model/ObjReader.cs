using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.Assets.Model;

/// <summary>
/// Leitor mínimo de Wavefront OBJ: vértices (<c>v</c>) e faces (<c>f</c>, triangulação em leque).
/// Coordenadas de textura e normais do arquivo são ignoradas (normais de face são calculadas).
/// Erros de sintaxe geram <see cref="FormatException"/> com o número da linha.
/// </summary>
public static class ObjReader
{
    public static IntermediateModel Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Parse(File.ReadAllLines(path), Path.GetFileNameWithoutExtension(path));
    }

    public static IntermediateModel Parse(IEnumerable<string> lines, string modelId)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var mesh = new MeshData();
        int lineNo = 0;
        foreach (string raw in lines)
        {
            lineNo++;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }
            string[] t = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (t[0] == "v")
            {
                if (t.Length < 4)
                {
                    throw new FormatException(Msg(lineNo, "vértice precisa de 3 coordenadas"));
                }
                mesh.Positions.Add(new Vector3(F(t[1], lineNo), F(t[2], lineNo), F(t[3], lineNo)));
            }
            else if (t[0] == "f")
            {
                if (t.Length < 4)
                {
                    throw new FormatException(Msg(lineNo, "face precisa de pelo menos 3 vértices"));
                }
                int[] idx = new int[t.Length - 1];
                for (int i = 1; i < t.Length; i++)
                {
                    string first = t[i].Split('/')[0];
                    if (!int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) || k == 0)
                    {
                        throw new FormatException(Msg(lineNo, $"índice inválido '{t[i]}'"));
                    }
                    idx[i - 1] = k > 0 ? k - 1 : mesh.Positions.Count + k;
                    if (idx[i - 1] < 0 || idx[i - 1] >= mesh.Positions.Count)
                    {
                        throw new FormatException(Msg(lineNo, $"índice {k} fora do intervalo"));
                    }
                }
                for (int i = 1; i + 1 < idx.Length; i++)
                {
                    mesh.Triangles.Add(new TriangleFace(idx[0], idx[i], idx[i + 1], 0, Vector3.Zero));
                }
            }
        }
        if (mesh.Positions.Count == 0 || mesh.Triangles.Count == 0)
        {
            throw new FormatException("OBJ sem vértices ou sem faces.");
        }
        return new IntermediateModel { ModelId = modelId, VisualMesh = mesh };
    }

    private static float F(string s, int lineNo) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)
            ? v
            : throw new FormatException(Msg(lineNo, $"número inválido '{s}'"));

    private static string Msg(int line, string what) => string.Create(CultureInfo.InvariantCulture, $"OBJ linha {line}: {what}");
}
