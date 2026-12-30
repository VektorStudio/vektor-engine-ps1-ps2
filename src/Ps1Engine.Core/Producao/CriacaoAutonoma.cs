using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Producao;

/// <summary>O pedido da tela "Criação autônoma" (AG4).</summary>
public sealed record PedidoCriacao(string Ideia, string Plataforma, string Escopo, string Autonomia, int OrcamentoGeracoes)
{
    public static readonly string[] Plataformas = ["PS1", "PS2", "duplo"];
    public static readonly string[] Escopos = ["micro (uma sala, uma mecânica, um objetivo)", "curto (um ato)", "médio (vários atos)"];
    /// <summary>"planejamento" só escreve as tarefas; "assistido" faz uma tarefa e para; "autônomo" segue até o fim.</summary>
    public static readonly string[] Autonomias = ["planejamento", "assistido", "autônomo"];

    public List<string> Validar()
    {
        var e = new List<string>();
        if (Ideia.Trim().Length < 10) e.Add("descreva a ideia com pelo menos 10 letras");
        if (!Plataformas.Contains(Plataforma)) e.Add($"plataforma '{Plataforma}' desconhecida");
        if (!Autonomias.Contains(Autonomia)) e.Add($"autonomia '{Autonomia}' desconhecida");
        if (OrcamentoGeracoes is < 0 or > 500) e.Add("o orçamento de gerações vai de 0 a 500");
        return e;
    }
}

/// <summary>Quem roda o Claude Code (trocado nos testes): os argumentos, a pasta, e devolve a saída e o código.</summary>
public interface IExecutorClaude
{
    (int Codigo, string Saida) Rodar(string exe, IReadOnlyList<string> args, string pasta, TimeSpan limite);
}

/// <summary>
/// AG4 (28/11/2026): a criação autônoma de um jogo pela tela do Studio. Chama o Claude Code sem janela
/// (<c>claude -p</c>, na conta do usuário, na pasta do repositório: o CLAUDE.md e as regras valem), com o pedido montado
/// aqui. No planejamento o Claude só responde (modo <c>plan</c>, sem editar) com as tarefas em JSON, e o Core grava o
/// <see cref="EstadoDoProjeto"/>; no assistido e no autônomo ele faz a próxima tarefa (ou todas) e o Core marca o estado
/// pelo que o Claude respondeu. O progresso da tela sai só das tarefas (AG2).
/// </summary>
public sealed class CriacaoAutonoma
{
    private readonly IExecutorClaude _exec;
    public string Repositorio { get; }
    public string? ClaudeExe { get; }
    public TimeSpan Limite { get; init; } = TimeSpan.FromMinutes(30);
    /// <summary>O ponto de volta (AG9) antes do modo autônomo; desligado só nos testes sem repositório git.</summary>
    public bool ComPontoDeVolta { get; init; } = true;

    public CriacaoAutonoma(string repositorio, IExecutorClaude? exec = null, string? claudeExe = null)
    {
        Repositorio = repositorio;
        _exec = exec ?? new ExecutorClaudeProcesso();
        ClaudeExe = claudeExe ?? AcharClaude();
    }

    /// <summary>
    /// O Claude Code: a variável <c>CLAUDE_EXE</c>, o <c>claude</c> do PATH ou o mais novo que o app do Claude instalou
    /// (<c>%LOCALAPPDATA%\Claude-Data\*\claude-code\&lt;versão&gt;\*\claude.exe</c>).
    /// </summary>
    public static string? AcharClaude()
    {
        if (Environment.GetEnvironmentVariable("CLAUDE_EXE") is { Length: > 0 } e && File.Exists(e)) return e;
        string nome = OperatingSystem.IsWindows() ? "claude.exe" : "claude";
        foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            if (File.Exists(Path.Combine(d.Trim(), nome))) return Path.Combine(d.Trim(), nome);
        string dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude-Data");
        if (!Directory.Exists(dados)) return null;
        return Directory.EnumerateDirectories(dados).Select(c => Path.Combine(c, "claude-code")).Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories)
            .OrderByDescending(v => Version.TryParse(Path.GetFileName(v), out Version? x) ? x : new Version(0, 0))
            .SelectMany(v => Directory.EnumerateFiles(v, nome, SearchOption.AllDirectories)).FirstOrDefault();
    }

    /// <summary>O pedido do planejamento: a ideia, o console, o escopo, o orçamento, as regras e o JSON das tarefas.</summary>
    public static string PromptPlanejamento(PedidoCriacao p, string projeto) => $$"""
        Você planeja um jogo novo nesta engine de PS1/PS2 (leia o CLAUDE.md, as regras valem). Não edite nada: só responda.
        A ideia: {{p.Ideia.Trim()}}
        O console: {{p.Plataforma}}. O escopo: {{p.Escopo}}. O orçamento de gerações de IA: {{p.OrcamentoGeracoes}}.
        A pasta do projeto: {{projeto}}
        Divida o jogo em tarefas pequenas e verificáveis (cada uma com a prova: o gate, o teste ou o emulador), na ordem
        das dependências, da criação do projeto até a ISO com o gate aprovado. Imagens só com a aprovação do usuário (regra 6).
        Responda com um bloco ```json com {"etapa": "...", "tarefas": [{"id": "curto", "titulo": "...", "depende": ["id"]}]}.
        """;

    /// <summary>O pedido de uma tarefa (assistido e autônomo).</summary>
    public static string PromptTarefa(PedidoCriacao p, string projeto, TarefaDoProjeto t) => $"""
        Faça a tarefa "{t.Id}: {t.Titulo}" do jogo em {projeto} ({p.Plataforma}; a ideia: {p.Ideia.Trim()}), seguindo o
        CLAUDE.md, a FILOSOFIA_DO_JOGO.md e o MAPA_DO_JOGO.md do projeto. Prove com o gate ou o teste da área.
        Termine com uma linha só: ESTADO: feita ou ESTADO: falhou, e o motivo.
        """;

    /// <summary>Os argumentos do Claude Code: o planejamento no modo <c>plan</c> (nada é editado), as tarefas com edição.</summary>
    public static List<string> Argumentos(string prompt, bool planejamento) =>
        ["-p", prompt, "--output-format", "json", "--permission-mode", planejamento ? "plan" : "acceptEdits"];

    /// <summary>A rodada de planejamento: chama o Claude e grava as tarefas no PROJECT_STATE.json do projeto.</summary>
    public EstadoDoProjeto Planejar(PedidoCriacao p, string projeto)
    {
        var erros = p.Validar();
        if (erros.Count > 0) throw new ArgumentException(string.Join("; ", erros));
        string resposta = Chamar(PromptPlanejamento(p, projeto), planejamento: true);
        EstadoDoProjeto e = LerPlano(resposta);
        Directory.CreateDirectory(projeto);
        e.Gravar(projeto);
        EstadoDoProjeto.Anotar(projeto, $"planejamento pela Criação autônoma ({p.Plataforma}, {p.Escopo}): {e.Tarefas.Count} tarefas");
        return e;
    }

    /// <summary>Faz a próxima tarefa (o assistido) ou todas até uma falhar (o autônomo). Devolve as tarefas feitas agora.</summary>
    public int Seguir(PedidoCriacao p, string projeto)
    {
        EstadoDoProjeto e = EstadoDoProjeto.Carregar(projeto, out _);
        // AG9: o autônomo faz várias tarefas seguidas (a mudança grande): antes, a tag do último estado aprovado
        if (p.Autonomia == "autônomo" && ComPontoDeVolta && e.Proxima() != null)
            e.GravarPontoDeVolta(Repositorio, projeto, "antes do modo autônomo");
        int feitas = 0;
        while (e.Proxima() is { } t)
        {
            e.Marcar(projeto, t.Id, TarefaDoProjeto.Andando);
            e.Gravar(projeto);
            string r = Chamar(PromptTarefa(p, projeto, t), planejamento: false);
            Match m = Regex.Match(r, @"ESTADO:\s*(feita|falhou)\s*(.*)", RegexOptions.IgnoreCase);
            bool ok = m.Success && m.Groups[1].Value.Equals("feita", StringComparison.OrdinalIgnoreCase);
            e.Marcar(projeto, t.Id, ok ? TarefaDoProjeto.Feita : TarefaDoProjeto.Falhou, m.Success ? m.Groups[2].Value.Trim() : "a resposta não disse o estado");
            if (!ok) e.Problemas.Add($"{t.Id}: {(m.Success ? m.Groups[2].Value.Trim() : "sem a linha ESTADO")}");
            e.Gravar(projeto);
            if (!ok) break;
            feitas++;
            if (p.Autonomia != "autônomo") break;
        }
        return feitas;
    }

    /// <summary>Chama o Claude Code e devolve o texto da resposta (o campo "result" do JSON); erro vira exceção com a causa.</summary>
    public string Chamar(string prompt, bool planejamento)
    {
        if (ClaudeExe == null) throw new InvalidOperationException("o Claude Code não foi achado (ponha o caminho em CLAUDE_EXE)");
        var (codigo, saida) = _exec.Rodar(ClaudeExe, Argumentos(prompt, planejamento), Repositorio, Limite);
        JsonNode? j;
        try { j = JsonNode.Parse(saida); }
        catch (JsonException) { j = null; }
        string texto = j?["result"]?.GetValue<string>() ?? saida;
        if (codigo != 0 || j?["is_error"]?.GetValue<bool>() == true)
            throw new InvalidOperationException("o Claude Code falhou: " + (texto.Length > 400 ? texto[..400] : texto).Trim());
        return texto;
    }

    /// <summary>As tarefas do bloco ```json da resposta (ou do primeiro objeto { } nela).</summary>
    public static EstadoDoProjeto LerPlano(string resposta)
    {
        Match m = Regex.Match(resposta, "```json\\s*(\\{.*?\\})\\s*```", RegexOptions.Singleline);
        string json = m.Success ? m.Groups[1].Value : resposta[Math.Max(0, resposta.IndexOf('{'))..(resposta.LastIndexOf('}') + 1)];
        JsonNode? j;
        try { j = JsonNode.Parse(json); }
        catch (JsonException x) { throw new InvalidDataException("a resposta não tem o JSON das tarefas: " + x.Message); }
        var e = new EstadoDoProjeto { Etapa = j?["etapa"]?.GetValue<string>() ?? "planejamento" };
        foreach (JsonNode? t in j?["tarefas"]?.AsArray() ?? [])
        {
            e.Tarefas.Add(new TarefaDoProjeto
            {
                Id = t?["id"]?.GetValue<string>() ?? "",
                Titulo = t?["titulo"]?.GetValue<string>() ?? "",
                Depende = t?["depende"]?.AsArray().Select(d => d?.GetValue<string>() ?? "").ToList() ?? [],
            });
        }
        if (e.Tarefas.Count == 0) throw new InvalidDataException("a resposta não trouxe nenhuma tarefa");
        var erros = e.Validar();
        if (erros.Count > 0) throw new InvalidDataException("o plano veio inválido: " + string.Join("; ", erros));
        return e;
    }
}

/// <summary>O Claude Code num processo sem janela.</summary>
public sealed class ExecutorClaudeProcesso : IExecutorClaude
{
    public (int Codigo, string Saida) Rodar(string exe, IReadOnlyList<string> args, string pasta, TimeSpan limite)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException("o Claude Code não abriu");
        Task<string> o = p.StandardOutput.ReadToEndAsync(), e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit((int)limite.TotalMilliseconds))
        {
            p.Kill(true);
            return (-1, "passou do limite de " + limite.TotalMinutes + " min");
        }
        return (p.ExitCode, o.Result.Length > 0 ? o.Result : e.Result);
    }
}
