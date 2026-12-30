using System.Buffers.Binary;
using Ps1Engine.Core.Assets.Model;

namespace Ps1Engine.Core.Assets.Compilers;

/// <summary>Contagens lidas do cabeçalho real de um TMD (primeiro objeto).</summary>
public sealed record TmdInfo(int Objects, int Vertices, int Normals, int Primitives)
{
    public static TmdInfo Read(ReadOnlySpan<byte> tmd)
    {
        List<string> problems = AssetValidator.Tmd(tmd);
        if (problems.Count > 0)
        {
            throw new InvalidDataException("TMD inválido: " + string.Join("; ", problems));
        }
        ReadOnlySpan<byte> obj = tmd[12..];
        return new TmdInfo(
            (int)BinaryPrimitives.ReadUInt32LittleEndian(tmd[8..]),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[4..]),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[12..]),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[20..]));
    }
}

/// <summary>
/// Converte um arquivo de malha para TMD. OBJ → <see cref="TmdWriter"/>; TMD → validado e copiado.
/// Qualquer outro formato gera <see cref="NotSupportedException"/>, nunca um arquivo "de mentira"
/// (dívidas DT-01/DT-02: o Studio gravava TMDs de 32/128 bytes sem geometria).
/// </summary>
public static class MeshImporter
{
    /// <summary>
    /// Converte OBJ, glTF/GLB ou PLY em TMD (eixos convertidos para o PS1: Y para baixo; cor por face) ou valida
    /// um TMD. <paramref name="scale"/> multiplica o modelo antes da conversão (para caber no int16).
    /// <paramref name="limpar"/>: a malha passa antes pela <see cref="Ps1Engine.Core.Scene.MalhaLimpa"/> (a solda de
    /// 0,5 mm, os triângulos sem área e as faces para fora; o F19, 10/11), o que a importação para o projeto faz.
    /// </summary>
    public static byte[] ToTmd(string sourcePath, int unitsPerMeter = 1024, float scale = 1f,
        Ps1Engine.Core.Scene.SourceUpAxis up = Ps1Engine.Core.Scene.SourceUpAxis.Auto, bool limpar = false)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        if (Path.GetExtension(sourcePath).Equals(".tmd", StringComparison.OrdinalIgnoreCase))
        {
            byte[] data = File.ReadAllBytes(sourcePath);
            TmdInfo.Read(data); // lança se inválido
            return data;
        }
        var model = Ps1Engine.Core.Scene.ModelLoader.Load(sourcePath, up);
        if (limpar) LimparModelo(model);
        return FromScene(model.Meshes, Path.GetFileNameWithoutExtension(sourcePath), unitsPerMeter, scale);
    }

    /// <summary>
    /// Passa cada malha do modelo pela <see cref="Ps1Engine.Core.Scene.MalhaLimpa"/> (F19) e devolve o que mudou, uma
    /// linha por malha que mudou (para o registro). As malhas do modelo são trocadas pelas limpas.
    /// </summary>
    public static IReadOnlyList<string> LimparModelo(Ps1Engine.Core.Scene.LoadedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var linhas = new List<string>();
        for (int i = 0; i < model.Meshes.Count; i++)
        {
            (Ps1Engine.Core.Scene.SceneMesh limpa, Ps1Engine.Core.Scene.LimpezaMalha rel) = Ps1Engine.Core.Scene.MalhaLimpa.Limpar(model.Meshes[i]);
            if (!rel.Mudou) continue;
            model.Meshes[i] = limpa;
            linhas.Add($"{limpa.Name}: {rel}");
        }
        return linhas;
    }

    /// <summary>TMD a partir das malhas da cena (já nos eixos do PS1, em metros).</summary>
    public static byte[] FromScene(IEnumerable<Ps1Engine.Core.Scene.SceneMesh> meshes, string id, int unitsPerMeter = 1024, float scale = 1f) =>
        TmdWriter.Compile(Ps1Engine.Core.Scene.ModelReport.ToIntermediate(meshes, id, scale), unitsPerMeter);

    /// <summary>Grava malhas da cena (já com as transformações aplicadas) em &lt;projeto&gt;/assets/models/&lt;nome 8.3&gt;.tmd.</summary>
    public static (string Path, TmdInfo Info) WriteSceneToProject(IEnumerable<Ps1Engine.Core.Scene.SceneMesh> meshes, string name, string projectDir,
        int unitsPerMeter = 1024, float scale = 1f)
    {
        byte[] tmd = FromScene(meshes, name, unitsPerMeter, scale);
        TmdInfo info = TmdInfo.Read(tmd);
        string dir = Path.Combine(projectDir, "assets", "models");
        Directory.CreateDirectory(dir);
        string target = Path.Combine(dir, AssetCdStager.ToIsoBase(name).ToLowerInvariant() + ".tmd");
        File.WriteAllBytes(target, tmd);
        return (target, info);
    }

    /// <summary>Converte e grava em &lt;projeto&gt;/assets/models/&lt;nome&gt;.tmd. Devolve o caminho e as contagens reais.</summary>
    public static (string Path, TmdInfo Info) ImportIntoProject(string sourcePath, string projectDir, int unitsPerMeter = 1024,
        float scale = 1f, Ps1Engine.Core.Scene.SourceUpAxis up = Ps1Engine.Core.Scene.SourceUpAxis.Auto)
    {
        byte[] tmd = ToTmd(sourcePath, unitsPerMeter, scale, up, limpar: true);
        TmdInfo info = TmdInfo.Read(tmd);
        string dir = Path.Combine(projectDir, "assets", "models");
        Directory.CreateDirectory(dir);
        string name = AssetCdStager.ToIsoBase(Path.GetFileNameWithoutExtension(sourcePath)).ToLowerInvariant() + ".tmd";
        string target = Path.Combine(dir, name);
        File.WriteAllBytes(target, tmd);
        return (target, info);
    }
}
