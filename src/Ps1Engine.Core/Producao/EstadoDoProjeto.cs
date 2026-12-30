using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Producao;

/// <summary>Uma tarefa do jogo no modo autônomo: o estado ("pendente", "andando", "feita", "falhou") e as dependências.</summary>
public sealed class TarefaDoProjeto
{
    public const string Pendente = "pendente", Andando = "andando", Feita = "feita", Falhou = "falhou";

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    [JsonPropertyName("estado")] public string Estado { get; set; } = Pendente;
    [JsonPropertyName("depende")] public List<string> Depende { get; set; } = [];
}

/// <summary>O último estado aprovado do jogo (AG9): a tag do git e a data, gravados antes de uma mudança grande.</summary>
public sealed class PontoDeVolta
{
    [JsonPropertyName("tag")] public string Tag { get; set; } = "";
    [JsonPropertyName("commit")] public string Commit { get; set; } = "";
    [JsonPropertyName("data")] public string Data { get; set; } = "";
    [JsonPropertyName("motivo")] public string Motivo { get; set; } = "";
}

/// <summary>
/// AG2 (28/11/2026): o estado persistente do jogo no modo autônomo, o <c>PROJECT_STATE.json</c> na pasta do projeto
/// (a etapa, as tarefas com as dependências, os assets, as sementes e os problemas), com o <c>DEVELOPMENT_LOG.md</c> ao
/// lado e apontando para a filosofia e o mapa do jogo. O progresso sai só das tarefas (as feitas sobre o total), nunca de
/// um número escrito à mão. Gravar é atômico (o arquivo novo ao lado, depois a troca) e o anterior fica no <c>.bak</c>:
/// um arquivo estragado (a gravação cortada) volta do último estado válido.
/// </summary>
public sealed class EstadoDoProjeto
{
    public const string Arquivo = "PROJECT_STATE.json";
    public const string Log = "DEVELOPMENT_LOG.md";
    public const int VersaoAtual = 1;

    [JsonPropertyName("versao")] public int Versao { get; set; } = VersaoAtual;
    [JsonPropertyName("etapa")] public string Etapa { get; set; } = "planejamento";
    [JsonPropertyName("filosofia")] public string Filosofia { get; set; } = "FILOSOFIA_DO_JOGO.md";
    [JsonPropertyName("mapa")] public string Mapa { get; set; } = "MAPA_DO_JOGO.md";
    [JsonPropertyName("manifesto")] public string Manifesto { get; set; } = ManifestoDeAssets.Arquivo;
    [JsonPropertyName("tarefas")] public List<TarefaDoProjeto> Tarefas { get; set; } = [];
    [JsonPropertyName("assets")] public List<string> Assets { get; set; } = [];
    [JsonPropertyName("sementes")] public Dictionary<string, long> Sementes { get; set; } = [];
    [JsonPropertyName("problemas")] public List<string> Problemas { get; set; } = [];
    [JsonPropertyName("ultimo_aprovado")] public PontoDeVolta? UltimoAprovado { get; set; }

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>A fração das tarefas feitas (0 sem tarefa).</summary>
    [JsonIgnore]
    public double Progresso => Tarefas.Count == 0 ? 0 : Tarefas.Count(t => t.Estado == TarefaDoProjeto.Feita) / (double)Tarefas.Count;

    /// <summary>A próxima tarefa que pode andar: a primeira pendente com todas as dependências feitas (nula se nenhuma).</summary>
    public TarefaDoProjeto? Proxima()
    {
        var feitas = Tarefas.Where(t => t.Estado == TarefaDoProjeto.Feita).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        return Tarefas.FirstOrDefault(t => t.Estado == TarefaDoProjeto.Pendente && t.Depende.All(feitas.Contains));
    }

    /// <summary>Os erros que impedem gravar: id repetido ou vazio, estado desconhecido, dependência que não existe ou em ciclo.</summary>
    public List<string> Validar()
    {
        var erros = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (TarefaDoProjeto t in Tarefas)
        {
            if (string.IsNullOrWhiteSpace(t.Id) || !ids.Add(t.Id)) erros.Add($"id de tarefa vazio ou repetido: '{t.Id}'");
            if (t.Estado is not (TarefaDoProjeto.Pendente or TarefaDoProjeto.Andando or TarefaDoProjeto.Feita or TarefaDoProjeto.Falhou))
                erros.Add($"{t.Id}: estado '{t.Estado}' desconhecido");
        }
        foreach (TarefaDoProjeto t in Tarefas)
            foreach (string d in t.Depende.Where(d => !ids.Contains(d)))
                erros.Add($"{t.Id}: depende de '{d}', que não existe");
        // o ciclo: tirar as tarefas sem dependência pendente até não sobrar nada
        var resta = Tarefas.Where(t => !string.IsNullOrWhiteSpace(t.Id)).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First().Depende.Where(ids.Contains).ToHashSet(StringComparer.Ordinal));
        while (resta.Count > 0)
        {
            var livres = resta.Where(k => k.Value.All(d => !resta.ContainsKey(d))).Select(k => k.Key).ToList();
            if (livres.Count == 0)
            {
                erros.Add("as dependências têm um ciclo: " + string.Join(", ", resta.Keys));
                break;
            }
            foreach (string l in livres) resta.Remove(l);
        }
        return erros;
    }

    /// <summary>Grava o estado na pasta do projeto (o anterior vira o .bak). Recusa um estado inválido.</summary>
    public void Gravar(string projeto)
    {
        var erros = Validar();
        if (erros.Count > 0) throw new InvalidDataException("PROJECT_STATE.json recusado: " + string.Join("; ", erros));
        string arq = Path.Combine(projeto, Arquivo), novo = arq + ".novo";
        File.WriteAllText(novo, JsonSerializer.Serialize(this, Opcoes) + "\n");
        if (File.Exists(arq) && Ler(arq) != null) File.Copy(arq, arq + ".bak", overwrite: true);
        File.Move(novo, arq, overwrite: true);
    }

    /// <summary>
    /// O estado do projeto: o PROJECT_STATE.json, ou o .bak quando o principal está estragado ou inválido (o último estado
    /// válido); um estado novo quando não há nenhum. <paramref name="deOnde"/> diz qual foi lido.
    /// </summary>
    public static EstadoDoProjeto Carregar(string projeto, out string deOnde)
    {
        string arq = Path.Combine(projeto, Arquivo);
        foreach (string c in new[] { arq, arq + ".bak" })
        {
            if (File.Exists(c) && Ler(c) is { } e)
            {
                deOnde = Path.GetFileName(c);
                return e;
            }
        }
        deOnde = "novo";
        return new EstadoDoProjeto();
    }

    private static EstadoDoProjeto? Ler(string arq)
    {
        try
        {
            var e = JsonSerializer.Deserialize<EstadoDoProjeto>(File.ReadAllText(arq), Opcoes);
            return e != null && e.Versao <= VersaoAtual && e.Validar().Count == 0 ? e : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Muda o estado de uma tarefa e anota no DEVELOPMENT_LOG.md (a data, a tarefa e a nota).</summary>
    public void Marcar(string projeto, string id, string estado, string nota = "")
    {
        TarefaDoProjeto t = Tarefas.FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException($"tarefa '{id}' não existe");
        t.Estado = estado;
        Anotar(projeto, $"{t.Id} ({t.Titulo}): {estado}" + (nota.Length > 0 ? " — " + nota : ""));
    }

    /// <summary>
    /// AG9: o ponto de volta antes de uma mudança grande. Grava a tag anotada <c>volta/&lt;jogo&gt;/&lt;data&gt;</c> no
    /// commit atual do repositório e anota no estado (e no registro) o último estado aprovado. Recusa se o repositório
    /// tem mudanças não gravadas no projeto: a tag não guardaria o que está só no disco.
    /// </summary>
    public PontoDeVolta GravarPontoDeVolta(string repositorio, string projeto, string motivo, DateTime? quando = null)
    {
        string rel = Path.GetRelativePath(repositorio, projeto).Replace('\\', '/');
        // os arquivos do próprio modo autônomo (o estado, o registro e o uso da IA) não contam
        string[] doModo = [Arquivo, Arquivo + ".bak", Log, "IA_USO.json"];
        string sujo = string.Join("\n", Git(repositorio, "status", "--porcelain", "--untracked-files=all", "--", rel).Split('\n')
            .Where(l => l.Trim().Length > 0 && !doModo.Any(d => l.TrimEnd().EndsWith("/" + d, StringComparison.Ordinal) || l.TrimEnd().EndsWith(" " + d, StringComparison.Ordinal))));
        if (sujo.Trim().Length > 0)
            throw new InvalidOperationException($"o projeto tem mudanças fora do git ({sujo.Split('\n')[0].Trim()}...): faça o commit antes do ponto de volta");
        DateTime t = quando ?? DateTime.Now;
        string jogo = Regex.Replace(Path.GetFileName(Path.GetFullPath(projeto)), "[^A-Za-z0-9_-]", "_");
        string tag = $"volta/{jogo}/{t.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        Git(repositorio, "tag", "-a", tag, "-m", "ponto de volta: " + motivo);
        UltimoAprovado = new PontoDeVolta
        {
            Tag = tag, Commit = Git(repositorio, "rev-parse", "HEAD").Trim(), Data = t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), Motivo = motivo,
        };
        Gravar(projeto);
        Anotar(projeto, $"ponto de volta {tag} ({UltimoAprovado.Commit[..Math.Min(8, UltimoAprovado.Commit.Length)]}): {motivo}");
        return UltimoAprovado;
    }

    private static string Git(string pasta, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi) ?? throw new InvalidOperationException("o git não abriu");
        string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"git {args[0]} falhou: {e.Trim()}");
        return o;
    }

    /// <summary>Uma linha no DEVELOPMENT_LOG.md (criado com o título na primeira vez).</summary>
    public static void Anotar(string projeto, string linha)
    {
        string arq = Path.Combine(projeto, Log);
        if (!File.Exists(arq)) File.WriteAllText(arq, "# Registro do desenvolvimento\n\n");
        File.AppendAllText(arq, $"- {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}: {linha}\n");
    }
}
