using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Producao;

/// <summary>Um asset do jogo no manifesto: o arquivo, o hash e de onde veio (a IA, o prompt, a semente, o workflow).</summary>
public sealed class AssetDoManifesto
{
    [JsonPropertyName("arquivo")] public string Arquivo { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    [JsonPropertyName("modelo")] public string Modelo { get; set; } = "";
    [JsonPropertyName("versao_modelo")] public string VersaoModelo { get; set; } = "";
    [JsonPropertyName("licenca")] public string Licenca { get; set; } = "";
    [JsonPropertyName("prompt")] public string Prompt { get; set; } = "";
    [JsonPropertyName("semente")] public long? Semente { get; set; }
    [JsonPropertyName("hash_referencias")] public List<string> HashReferencias { get; set; } = [];
    [JsonPropertyName("workflow")] public string Workflow { get; set; } = "";
    [JsonPropertyName("versao_comfyui")] public string VersaoComfyUi { get; set; } = "";
}

/// <summary>
/// AG2 (28/11/2026): o <c>ASSET_MANIFEST.json</c> do jogo, um registro por arquivo gerado ou trazido, com o sha256 do
/// arquivo para o manifesto e o disco não se desencontrarem. O AG6 usa a licença de cada um no gate <c>material</c>.
/// </summary>
public sealed class ManifestoDeAssets
{
    public const string Arquivo = "ASSET_MANIFEST.json";

    [JsonPropertyName("assets")] public List<AssetDoManifesto> Assets { get; set; } = [];

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static ManifestoDeAssets Carregar(string projeto)
    {
        string arq = Path.Combine(projeto, Arquivo);
        return File.Exists(arq) ? JsonSerializer.Deserialize<ManifestoDeAssets>(File.ReadAllText(arq), Opcoes) ?? new() : new();
    }

    public void Gravar(string projeto) => File.WriteAllText(Path.Combine(projeto, Arquivo), JsonSerializer.Serialize(this, Opcoes) + "\n");

    /// <summary>Põe (ou troca) o registro do arquivo, com o sha256 lido do disco; o caminho fica relativo ao projeto.</summary>
    public AssetDoManifesto Registrar(string projeto, string arquivo, AssetDoManifesto origem)
    {
        string rel = Path.GetRelativePath(projeto, Path.GetFullPath(arquivo, projeto)).Replace('\\', '/');
        origem.Arquivo = rel;
        origem.Sha256 = Hash(Path.Combine(projeto, rel));
        Assets.RemoveAll(a => a.Arquivo == rel);
        Assets.Add(origem);
        return origem;
    }

    /// <summary>Os registros cujo arquivo sumiu ou mudou desde o registro.</summary>
    public List<string> Desencontrados(string projeto) =>
        Assets.Where(a => !File.Exists(Path.Combine(projeto, a.Arquivo)) || Hash(Path.Combine(projeto, a.Arquivo)) != a.Sha256)
            .Select(a => a.Arquivo).ToList();

    /// <summary>
    /// AG6: as licenças que proíbem distribuir (só pesquisa) e as não conferidas; a mesma lista do
    /// <c>tools/verify/material_audit.py</c>, que reprova o gate <c>material</c> (o teste de lá confere as duas).
    /// </summary>
    public static readonly string[] LicencasSoPesquisa = ["qwen research", "só pesquisa", "research only", "non-commercial research", "avaliação apenas"];
    public static readonly string[] LicencasAConferir = ["", "a conferir", "não conferida", "desconhecida"];

    /// <summary>Os assets que não podem ir para um disco distribuído (sem licença conferida ou só de pesquisa).</summary>
    public List<string> ProblemasParaDistribuir()
    {
        var r = new List<string>();
        foreach (AssetDoManifesto a in Assets)
        {
            string l = a.Licenca.Trim().ToLowerInvariant();
            if (LicencasAConferir.Contains(l)) r.Add($"{a.Arquivo}: sem licença conferida ('{a.Licenca}')");
            else if (LicencasSoPesquisa.Any(l.Contains)) r.Add($"{a.Arquivo}: a licença '{a.Licenca}' é só de pesquisa");
        }
        return r;
    }

    public static string Hash(string arquivo)
    {
        using FileStream f = File.OpenRead(arquivo);
        return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
    }
}
