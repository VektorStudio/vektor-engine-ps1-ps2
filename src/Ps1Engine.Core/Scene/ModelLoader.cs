using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Assets.Compilers;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Abre arquivos 3D para o viewport e para a conversão em TMD: OBJ (+ cores do MTL e objetos separados),
/// glTF 2.0 (.gltf e .glb), FBX binário 7.x, PLY (ASCII e binário) e TMD. Tudo sai em metros e nos eixos do PS1
/// (Y para baixo).
/// </summary>
public static class ModelLoader
{
    public static readonly string[] SupportedExtensions = [".obj", ".gltf", ".glb", ".fbx", ".ply", ".dae", ".tmd"];

    /// <summary>Filtros para a janela de abrir arquivo (só formatos que realmente são lidos).</summary>
    public static readonly string[] FilePatterns = ["*.obj", "*.gltf", "*.glb", "*.fbx", "*.ply", "*.dae", "*.tmd", "*.OBJ", "*.GLTF", "*.GLB", "*.FBX", "*.PLY", "*.DAE", "*.TMD"];

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static LoadedModel Load(string path, SourceUpAxis up = SourceUpAxis.Auto, int tmdUnitsPerMeter = 1024)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!File.Exists(path)) throw new FileNotFoundException("Arquivo não encontrado.", path);
        string ext = Path.GetExtension(path).ToLowerInvariant();
        LoadedModel model = ext switch
        {
            ".obj" => ObjSceneReader.Read(path),
            ".gltf" or ".glb" => GltfReader.Read(path),
            ".ply" => PlyReader.Read(path),
            ".tmd" => ReadTmd(path, tmdUnitsPerMeter),
            ".fbx" => FbxReader.Read(path),
            ".dae" => ColladaReader.Read(path), /* 10/11/2026: já em metros e Y para cima */
            _ => throw new NotSupportedException($"Formato '{ext}' não suportado. Use .obj, .gltf, .glb, .fbx, .ply, .dae ou .tmd."),
        };
        if (ext != ".tmd")
        {
            // o FbxReader já devolve nos eixos do Blender (Z para cima), lidos do próprio arquivo
            SourceUpAxis axis = up != SourceUpAxis.Auto ? up : (ext is ".ply" or ".fbx" ? SourceUpAxis.Z : SourceUpAxis.Y);
            foreach (SceneMesh m in model.Meshes)
            {
                for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] = ToPs1(m.Positions[i], axis);
            }
        }
        model.Meshes.RemoveAll(m => m.Triangles.Count == 0);
        if (model.Meshes.Count == 0) throw new InvalidDataException("O arquivo não tem nenhum triângulo.");
        return model;
    }

    /// <summary>
    /// Converte para os eixos do PS1. Y para cima (OBJ/glTF; câmera olhando para -Z): (x, -y, -z), uma rotação de
    /// 180° em X (não espelha, mantém a ordem dos vértices). Z para cima (Blender, frente = -Y): (x, -z, y).
    /// </summary>
    public static Vector3 ToPs1(Vector3 v, SourceUpAxis up) =>
        up == SourceUpAxis.Z ? new Vector3(v.X, -v.Z, v.Y) : new Vector3(v.X, -v.Y, -v.Z);

    private static LoadedModel ReadTmd(string path, int unitsPerMeter)
    {
        var tmd = TmdMesh.Parse(File.ReadAllBytes(path));
        var model = new LoadedModel { SourcePath = path, Format = "TMD" };
        var mesh = new SceneMesh { Name = Path.GetFileNameWithoutExtension(path) };
        foreach (var (x, y, z) in tmd.Vertices)
        {
            mesh.Positions.Add(new Vector3(x, y, z) / unitsPerMeter);
        }
        foreach (TmdTriangle t in tmd.Triangles)
        {
            mesh.Triangles.Add(new MeshTriangle(t.I0, t.I1, t.I2, t.R, t.G, t.B));
        }
        model.Meshes.Add(mesh);
        if (tmd.SkippedPrimitives > 0)
        {
            model.Warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"{tmd.SkippedPrimitives} primitivas do TMD não são exibidas (só F3/F4 lisas são lidas)."));
        }
        return model;
    }

    internal static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);

    /// <summary>Cor linear (glTF) para sRGB (tela e TMD).</summary>
    internal static float LinearToSrgb(float c)
    {
        c = Math.Clamp(c, 0f, 1f);
        return c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f;
    }
}
