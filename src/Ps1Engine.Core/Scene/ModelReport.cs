using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Assets.Model;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Confere uma malha contra os limites do formato TMD/GTE usado pela engine: coordenadas de vértice em int16
/// (com 1 m = <c>unitsPerMeter</c>, o padrão 1024 dá ±31,99 m) e índices de 16 bits (até 65535 vértices e faces).
/// </summary>
public sealed record ModelReport(int Vertices, int Triangles, Vector3 Min, Vector3 Max, float MaxAbsMeters,
    bool FitsInt16, float SuggestedScale, List<string> Problems)
{
    public Vector3 Size => Max - Min;

    public static ModelReport Analyze(IEnumerable<SceneMesh> meshes, int unitsPerMeter = 1024)
    {
        var list = meshes.ToList();
        int verts = list.Sum(m => m.Positions.Count), tris = list.Sum(m => m.Triangles.Count);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        float maxAbs = 0;
        foreach (Vector3 p in list.SelectMany(m => m.Positions))
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
            maxAbs = Math.Max(maxAbs, Math.Max(Math.Abs(p.X), Math.Max(Math.Abs(p.Y), Math.Abs(p.Z))));
        }
        if (verts == 0) min = max = Vector3.Zero;
        float limit = short.MaxValue / (float)unitsPerMeter;
        bool fits = maxAbs * unitsPerMeter <= short.MaxValue;
        float suggested = fits || maxAbs <= 0 ? 1f : MathF.Floor(limit / maxAbs * 1000f) / 1000f;
        var problems = new List<string>();
        if (!fits)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture,
                $"O modelo vai até {maxAbs:0.##} m do centro; o TMD aceita até {limit:0.##} m (int16 com 1 m = {unitsPerMeter}). Use a escala {suggested:0.###}."));
        }
        if (verts > ushort.MaxValue) problems.Add($"{verts} vértices: o TMD aceita até 65535 por objeto.");
        if (tris > ushort.MaxValue) problems.Add($"{tris} triângulos: o TMD aceita até 65535 por objeto.");
        return new ModelReport(verts, tris, min, max, maxAbs, fits, suggested, problems);
    }

    /// <summary>Junta as malhas num único modelo intermediário (um objeto TMD), com cor por face.</summary>
    public static IntermediateModel ToIntermediate(IEnumerable<SceneMesh> meshes, string id, float scale = 1f)
    {
        var data = new MeshData();
        foreach (SceneMesh m in meshes)
        {
            int baseIndex = data.Positions.Count;
            data.Positions.AddRange(m.Positions.Select(p => p * scale));
            foreach (MeshTriangle t in m.Triangles)
            {
                data.Triangles.Add(new TriangleFace(baseIndex + t.I0, baseIndex + t.I1, baseIndex + t.I2, 0, Vector3.Zero));
                data.FaceColors.Add(new Vector4(t.R / 255f, t.G / 255f, t.B / 255f, 1f));
            }
        }
        return new IntermediateModel { ModelId = id, VisualMesh = data };
    }
}
