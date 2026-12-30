using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Scripting;

/// <summary>
/// CP3 (28/11/2026): os perfis prontos de IA do PS1 (<c>engines/ps1/ia_perfis/*.ps1ia</c>): o patrulheiro, o
/// perseguidor, o emboscador, o que foge, o NPC que segue e o adversário de luta. Rodam na VM da IA que já existe
/// (<c>ai_vm.c</c>, o mesmo <see cref="AiCompiler"/>); o jogo escolhe o perfil e ajusta os números do topo (as linhas
/// <c>var</c>), e a cópia vai para o <c>ia/</c> do projeto, onde o build já compila.
/// </summary>
public static partial class AiPerfis
{
    public static string Pasta(string repo) => Path.Combine(repo, "engines", "ps1", "ia_perfis");

    /// <summary>Os perfis (o nome do arquivo sem a extensão).</summary>
    public static List<string> Lista(string repo) =>
        Directory.Exists(Pasta(repo)) ? Directory.GetFiles(Pasta(repo), "*.ps1ia").Select(f => Path.GetFileNameWithoutExtension(f)).OrderBy(n => n, StringComparer.Ordinal).ToList() : [];

    /// <summary>Os números ajustáveis do perfil: o nome da var e o valor como está escrito (com a unidade).</summary>
    public static Dictionary<string, string> Numeros(string fonte) =>
        ReVar().Matches(fonte).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);

    /// <summary>
    /// O perfil com os números trocados e o nome do personagem: confere que cada número existe e que o resultado
    /// compila (o <see cref="AiCompiler"/> recusa com a linha). Nada é gravado se falhar.
    /// </summary>
    public static string Montar(string fonte, string personagem, IReadOnlyDictionary<string, string> valores)
    {
        var nums = Numeros(fonte);
        foreach (string k in valores.Keys.Where(k => !nums.ContainsKey(k)))
            throw new ArgumentException($"o perfil não tem o número '{k}' (tem: {string.Join(", ", nums.Keys)})");
        string r = ReVar().Replace(fonte, m => valores.TryGetValue(m.Groups[1].Value, out string? v) ? $"var {m.Groups[1].Value} = {v}" : m.Value);
        r = RePersonagem().Replace(r, $"personagem \"{personagem.Replace("\"", "'", StringComparison.Ordinal)}\"", 1);
        AiProgram p = AiCompiler.Compile(r, "perfil");
        if (!p.Ok) throw new ArgumentException("o perfil montado não compila: " + string.Join("; ", p.Errors));
        return r;
    }

    /// <summary>Copia o perfil montado para <c>ia/&lt;arquivo&gt;.ps1ia</c> do projeto e devolve o caminho.</summary>
    public static string Aplicar(string repo, string projeto, string perfil, string arquivo, string personagem, IReadOnlyDictionary<string, string> valores)
    {
        string fonte = File.ReadAllText(Path.Combine(Pasta(repo), perfil + ".ps1ia"));
        string texto = Montar(fonte, personagem, valores);
        string destino = Path.Combine(projeto, "ia", arquivo + ".ps1ia");
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.WriteAllText(destino, texto);
        return destino;
    }

    [GeneratedRegex(@"^var (\w+) = (\S+)", RegexOptions.Multiline)]
    private static partial Regex ReVar();

    [GeneratedRegex("^personagem \"[^\"]*\"", RegexOptions.Multiline)]
    private static partial Regex RePersonagem();
}
