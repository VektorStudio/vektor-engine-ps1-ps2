using System.Text.Json;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Core.Ps2;

public sealed record ModeloPadraoPs2(
    string Id,
    string Nome,
    string Categoria,
    string Arquivo,
    long Bytes,
    string PerfilSugerido,
    int TriangulosAlvoPs2);

/// <summary>
/// Catálogo padrão de modelos 3D low-poly incluído na engine do PS2 (<c>biblioteca_ps2/modelos_padrao/</c> no repositório
/// e <c>modelos_padrao/</c> dentro do SDK PS2 Lite / pacotes Windows e Debian).
/// </summary>
public static class Ps2ModelosPadrao
{
    private static readonly JsonSerializerOptions s_json = new() { PropertyNameCaseInsensitive = true };

    public static string? ResolverPasta(string? baseDir = null)
    {
        var candidatos = new List<string>();
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            candidatos.Add(Path.Combine(baseDir, "modelos_padrao"));
            candidatos.Add(Path.Combine(baseDir, "biblioteca_ps2", "modelos_padrao"));
            candidatos.Add(Path.Combine(baseDir, "VektorEngineLite", "PS2", "modelos_padrao"));
        }
        if (Ps2Ferramentas.ResolverLiteHome() is { } lite)
        {
            candidatos.Add(Path.Combine(lite, "tools", "modelos_padrao"));
            candidatos.Add(Path.Combine(lite, "modelos_padrao"));
        }
        if (WorkspaceLocator.FindRoot() is { } root)
        {
            candidatos.Add(Path.Combine(root, "biblioteca_ps2", "modelos_padrao"));
            candidatos.Add(Path.Combine(root, "VektorEngineLite", "PS2", "tools", "modelos_padrao"));
            candidatos.Add(Path.Combine(root, "VektorEngineLite", "PS2", "modelos_padrao"));
        }
        candidatos.Add(Path.Combine(AppContext.BaseDirectory, "tools", "modelos_padrao"));
        candidatos.Add(Path.Combine(AppContext.BaseDirectory, "modelos_padrao"));
        candidatos.Add("/opt/vektor-engine-ps2-lite/tools/modelos_padrao");
        candidatos.Add("/opt/vektor-engine-ps2-lite/modelos_padrao");
        return candidatos.FirstOrDefault(d => File.Exists(Path.Combine(d, "catalogo.json")));
    }

    public static List<ModeloPadraoPs2> Listar(string? baseDir = null, string? categoria = null)
    {
        string? pasta = ResolverPasta(baseDir);
        if (pasta == null) return [];
        string jsonPath = Path.Combine(pasta, "catalogo.json");
        List<ModeloPadraoPs2> itens = JsonSerializer.Deserialize<List<ModeloPadraoPs2>>(File.ReadAllText(jsonPath), s_json) ?? [];
        if (!string.IsNullOrWhiteSpace(categoria) && !string.Equals(categoria, "Todos", StringComparison.OrdinalIgnoreCase))
            itens = [.. itens.Where(i => string.Equals(i.Categoria, categoria, StringComparison.OrdinalIgnoreCase))];
        return itens;
    }

    public static IReadOnlyList<string> Categorias(string? baseDir = null) =>
        ["Todos", .. Listar(baseDir).Select(i => i.Categoria).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static (ModeloPadraoPs2 Modelo, Ps2Importacao Importacao, RelatorioLowPolyPs2? Otimizacao) ImportarParaProjeto(
        string projectDir, string idOuNome, string? nomeDestino = null, bool otimizarParaPs2 = true, string? baseDir = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        ArgumentException.ThrowIfNullOrWhiteSpace(idOuNome);
        string? pasta = ResolverPasta(baseDir)
            ?? throw new DirectoryNotFoundException("Pasta de modelos padrão do PS2 (modelos_padrao/catalogo.json) não encontrada.");

        List<ModeloPadraoPs2> todos = Listar(baseDir);
        ModeloPadraoPs2 item = todos.FirstOrDefault(i =>
            string.Equals(i.Id, idOuNome, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(i.Nome, idOuNome, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException($"Modelo padrão '{idOuNome}' não encontrado no catálogo PS2.");

        string caminhoArq = Path.Combine(pasta, item.Arquivo.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(caminhoArq))
            throw new FileNotFoundException($"Arquivo do modelo padrão não encontrado: {caminhoArq}");

        string nome = string.IsNullOrWhiteSpace(nomeDestino) ? item.Id : nomeDestino.Trim();
        if (otimizarParaPs2 || item.Bytes > 512 * 1024)
        {
            OpcoesLowPolyPs2 op = Ps2LowPolyConversor.OpcoesDoPerfil(item.PerfilSugerido, item.TriangulosAlvoPs2);
            var (rel, imp) = Ps2LowPolyConversor.ConverterEImportarParaProjeto(caminhoArq, projectDir, nome, op);
            return (item, imp, rel);
        }

        PerfilLowPolyPs2 perfil = Ps2LowPolyConversor.ObterPerfil(item.PerfilSugerido);
        float alt = perfil.AlturaSugerida >= 0.02f ? perfil.AlturaSugerida : 1.0f;
        return (item, Ps2Importar.Modelo(projectDir, caminhoArq, nome, alt), null);
    }
}
