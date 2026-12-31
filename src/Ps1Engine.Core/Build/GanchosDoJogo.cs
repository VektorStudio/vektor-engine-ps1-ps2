using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>Um ponto fixo onde a engine chama o código do jogo: o nome, o retorno, os parâmetros e a versão em que entrou ou mudou.</summary>
public sealed record GanchoDoJogo(string Nome, string Retorno, string Parametros, int Versao, string ParaQue);

/// <summary>
/// CP5 (28/11/2026): o código do projeto. A pasta <c>codigo/</c> do jogo tem o C dele, ligado à engine pelos pontos fixos
/// (os ganchos), com a API numerada por versão. O Core gera o <c>codigo/ganchos.h</c> (da engine: refeito a cada
/// atualização, nunca o código do jogo) e o <c>codigo/jogo.c</c> de partida (só se não existe), e confere o código do
/// jogo: o gancho com a assinatura diferente da API e o jogo escrito para uma versão antiga em que um ponto mudou viram
/// avisos com o arquivo e a linha. A engine chamar cada ponto é do C das duas engines (falta, CP5 no estado).
/// </summary>
public static partial class GanchosDoJogo
{
    public const int VersaoApi = 1;
    public const string Pasta = "codigo";
    public const string Cabecalho = "ganchos.h";
    public const string ArquivoVersao = "API_VERSAO";

    public static readonly IReadOnlyList<GanchoDoJogo> Api =
    [
        new("jogo_iniciar", "void", "void", 1, "uma vez, depois que a engine sobe"),
        new("jogo_quadro", "void", "int quadro", 1, "a cada quadro, antes do desenho"),
        new("jogo_entrar_sala", "void", "int sala", 1, "a sala acabou de carregar"),
        new("jogo_sair_sala", "void", "int sala", 1, "antes de trocar de sala"),
        new("jogo_pegar_item", "void", "int item, int quantidade", 1, "o jogador pegou um item"),
        new("jogo_interagir", "int", "int alvo", 1, "o jogador apertou ação em algo (1 = o jogo tratou)"),
        new("jogo_bater", "void", "int alvo, int dano", 1, "o jogador acertou um inimigo"),
        new("jogo_levar_golpe", "int", "int dano", 1, "o jogador vai levar dano (devolve o dano que vale)"),
        new("jogo_morrer", "void", "void", 1, "a vida do jogador chegou a 0"),
        new("jogo_salvar", "int", "unsigned char *dados, int maximo", 1, "devolve quantos bytes do jogo vão no save"),
        new("jogo_carregar", "void", "const unsigned char *dados, int tamanho", 1, "os bytes do jogo voltando do save"),
    ];

    /// <summary>O cabeçalho que o jogo inclui: a versão e cada gancho (gerado, refeito a cada atualização da engine).</summary>
    public static string TextoCabecalho()
    {
        string linhas = string.Concat(Api.Select(g => $"/* {g.ParaQue} (API {g.Versao}) */\n{g.Retorno} {g.Nome}({g.Parametros});\n"));
        return $"/* AUTO-GERADO pela engine (GanchosDoJogo): os pontos onde a engine chama o código do jogo. Não edite: a\n" +
               $" * atualização da engine refaz este arquivo; o código do jogo fica nos outros arquivos desta pasta. */\n" +
               $"#ifndef JOGO_GANCHOS_H\n#define JOGO_GANCHOS_H\n\n#define JOGO_API_VERSAO {VersaoApi}\n\n{linhas}\n#endif\n";
    }

    /// <summary>O jogo.c de partida: cada gancho vazio (o jogo escreve só os que usa; os outros podem sair).</summary>
    public static string TextoJogoC() =>
        "/* O código do jogo: a engine chama estas funções nos pontos fixos (ganchos.h). Apague as que não usar. */\n" +
        "#include \"ganchos.h\"\n\n" +
        string.Concat(Api.Select(g => $"{g.Retorno} {g.Nome}({g.Parametros})\n{{\n{(g.Nome == "jogo_levar_golpe" ? "" : SemUso(g.Parametros))}{(g.Retorno == "void" ? "" : g.Nome == "jogo_levar_golpe" ? "    return dano;\n" : "    return 0;\n")}}}\n\n"));

    /// <summary>O "(void)nome;" de cada parâmetro: o jogo.c vazio passa no -Wall -Wextra -Werror da conferência (CP7).</summary>
    private static string SemUso(string parametros) => parametros == "void" ? ""
        : string.Concat(parametros.Split(',').Select(p => $"    (void){p.Trim().Split(' ', '*')[^1]};\n"));

    /// <summary>Cria a pasta codigo/ (o cabeçalho sempre; o jogo.c e o API_VERSAO só se faltam). Devolve o que escreveu.</summary>
    public static List<string> Preparar(string projeto)
    {
        string dir = Path.Combine(projeto, Pasta);
        Directory.CreateDirectory(dir);
        var r = new List<string>();
        File.WriteAllText(Path.Combine(dir, Cabecalho), TextoCabecalho());
        r.Add(Cabecalho);
        if (!File.Exists(Path.Combine(dir, "jogo.c")))
        {
            File.WriteAllText(Path.Combine(dir, "jogo.c"), TextoJogoC());
            r.Add("jogo.c");
        }
        if (!File.Exists(Path.Combine(dir, ArquivoVersao)))
        {
            File.WriteAllText(Path.Combine(dir, ArquivoVersao), VersaoApi.ToString(CultureInfo.InvariantCulture) + "\n");
            r.Add(ArquivoVersao);
        }
        return r;
    }

    /// <summary>
    /// Os avisos do código do jogo: o gancho definido com outra assinatura (arquivo:linha) e, quando o jogo foi escrito
    /// para uma versão anterior, cada ponto que entrou ou mudou depois dela. Vazio = o código casa com a API.
    /// </summary>
    public static List<string> Conferir(string projeto)
    {
        string dir = Path.Combine(projeto, Pasta);
        var avisos = new List<string>();
        if (!Directory.Exists(dir)) return avisos;
        int versaoJogo = File.Exists(Path.Combine(dir, ArquivoVersao)) && int.TryParse(File.ReadAllText(Path.Combine(dir, ArquivoVersao)).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        var usados = new HashSet<string>(StringComparer.Ordinal);
        foreach (string arq in Directory.GetFiles(dir, "*.c").OrderBy(f => f, StringComparer.Ordinal))
        {
            string[] linhas = File.ReadAllLines(arq);
            for (int i = 0; i < linhas.Length; i++)
            {
                Match m = ReDefinicao().Match(linhas[i]);
                if (!m.Success) continue;
                GanchoDoJogo? g = Api.FirstOrDefault(x => x.Nome == m.Groups[2].Value);
                if (g == null) continue;
                usados.Add(g.Nome);
                if (Normal(m.Groups[1].Value) != Normal(g.Retorno) || Normal(m.Groups[3].Value) != Normal(g.Parametros))
                    avisos.Add($"{Path.Combine(Pasta, Path.GetFileName(arq))}:{i + 1}: {g.Nome} está como '{m.Groups[1].Value.Trim()} {g.Nome}({m.Groups[3].Value.Trim()})'; a API {VersaoApi} pede '{g.Retorno} {g.Nome}({g.Parametros})'");
            }
        }
        foreach (GanchoDoJogo g in Api.Where(g => g.Versao > versaoJogo && usados.Contains(g.Nome)))
            avisos.Add($"{g.Nome} mudou na API {g.Versao} (o jogo foi escrito para a {versaoJogo}): confira e ponha {VersaoApi} no codigo/{ArquivoVersao}");
        return avisos;
    }

    private static string Normal(string s) => Regex.Replace(s.Trim(), @"\s+", " ").Replace(" *", "*", StringComparison.Ordinal).Replace("* ", "*", StringComparison.Ordinal);

    [GeneratedRegex(@"^\s*((?:const\s+)?(?:unsigned\s+)?\w+\s*\**)\s*(jogo_\w+)\s*\(([^)]*)\)\s*\{?\s*$")]
    private static partial Regex ReDefinicao();
}
