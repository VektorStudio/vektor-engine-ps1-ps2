using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Build;

/// <summary>O código gerado: o arquivo, o texto, se passou na conferência (CP7), o relatório e o registro das tentativas.</summary>
public sealed record CodigoGerado(bool Ok, string Arquivo, string Texto, RelatorioDeCodigo? Relatorio, int Tentativas, List<string> Log);

/// <summary>
/// CP8 (28/11/2026): gerar o código do jogo pela IA local, o "Gerar com IA (local)" do Lua do PS2 estendido ao C (PS1 e
/// PS2) e ao roteiro e à IA do PS1. O mesmo modelo e a mesma chamada (<see cref="Ps2ScriptIa.Responder"/>, o
/// Qwen2.5-Coder do <c>docs/IA_LOCAL_MAPA.md</c>), com a API e os ganchos no pedido. O resultado sempre passa pela
/// <see cref="ConferenciaDeCodigo"/> (CP7) numa cópia da pasta <c>codigo/</c>; o erro volta para o modelo corrigir, e nada
/// entra no projeto sem passar (quem grava é o Studio, depois do "ok"). Regra 18: o código do jogo do usuário, feito pela
/// IA dele no Studio, não é código da engine.
/// </summary>
public sealed class CodigoIa
{
    public static readonly string[] Alvos = ["c", "roteiro", "ia"];
    private readonly Ps2ScriptIa _modelo;
    private readonly string _repo;
    private readonly Func<string, IReadOnlyList<string>, (int, string)>? _rodar;

    public CodigoIa(string repo, Ps2ScriptIa modelo, Func<string, IReadOnlyList<string>, (int, string)>? rodarCompilador = null)
    {
        _repo = repo;
        _modelo = modelo;
        _rodar = rodarCompilador;
    }

    public static string Arquivo(string alvo, string nome) => alvo switch { "roteiro" => nome + ".ps1s", "ia" => nome + ".ps1ia", _ => nome + ".c" };

    /// <summary>As regras e a API do alvo (o "system" do modelo).</summary>
    public static string Regras(string alvo, bool ps2) => alvo switch
    {
        "c" => $"""
            Você escreve o código C do jogo de {(ps2 ? "PS2 (EE MIPS R5900, ps2sdk)" : "PS1 (MIPS R3000 sem ponto flutuante, PSn00bSDK)")}.
            O jogo só fala com a engine por estes ganchos (o arquivo ganchos.h, já incluído); defina só os que precisar, com
            a assinatura exata, e nada de main():
            {GanchosDoJogo.TextoCabecalho()}
            Regras: C99; compila com -Wall -Wextra -Werror (marque com (void) o parâmetro sem uso; compare int com int, nunca
            com sizeof: escreva o tamanho como número, ex. if (maximo < 4)); nenhum #include além do ganchos.h e nenhuma função de biblioteca (nada de memcpy, string.h ou
            stdio: copie byte a byte num laço); só os ganchos que o pedido usa; sem malloc, printf ou
            leitura de arquivo dentro do jogo_quadro; {(ps2 ? "float pode" : "nada de float nem double: inteiros em ponto fixo (1 m = 1024)")};
            variáveis do jogo como static no arquivo. Responda com um bloco ```c com o arquivo inteiro.
            """,
        "ia" => """
            Você escreve a IA de um inimigo do PS1 na linguagem .ps1ia (uma VM de estados). Sem ponto e vírgula; um comando
            por linha; o número com a unidade colada (4m, 1.5m, 3s, 500ms). Um arquivo certo, para copiar o formato:
            personagem "Emboscador"
            var perto = 3m
            estado esperar
              parar
              se distancia < perto
                ir bote
              fim
            estado bote
              se distancia <= alcance
                atacar
              senao
                andar_para_jogador correndo
              fim
              se tempo > 4s e distancia > visao
                ir esperar
              fim
            Formato: personagem "Nome"; até 8 linhas var nome = valor; estado nome; dentro, se/senao/fim e ir estado.
            Ações: parar, atacar, alertar, atirar, perseguir_entre_salas, olhar_para_jogador, andar_para_jogador [correndo],
            fugir_do_jogador [correndo], andar_frente [correndo], ir_para_cobertura [correndo], girar N (só o número de graus por
            segundo, ex. girar 90; ve sem parênteses),
            animar "clipe", som "NOME", emitir N. Funções: distancia, angulo, ve, ouviu, vida, vida_max, vida_jogador, tempo
            (ms no estado), aleatorio(n), alcance, visao, de_costas, alerta, aliados, cobertura, abs(x), min(a,b), max(a,b).
            Operadores: e, ou, nao, < <= > >= == !=, + - * /. Responda com um bloco ``` com o arquivo inteiro.
            """,
        _ => """
            Você escreve o roteiro de eventos do PS1 (eventos.ps1s). Cada evento começa com "quando <gatilho> [n]" (entrar_sala N,
            inimigo_morto, sinal N, pegar_item N, interagir N); um comando por linha: mensagem "texto", som NOME, musica N,
            esperar quadros, escurecer, clarear, ligar_flag N, desligar_flag N, se_flag N / se_item N ... senao ... fim, dar_item N,
            tirar_item N, emitir N, cena N, teleportar sala x z, tremer, parar. Responda com um bloco ``` com o arquivo inteiro.
            """,
    };

    public static string Prompt(string alvo, bool ps2, string pedido, string? anterior, string? erro)
    {
        var sb = new StringBuilder();
        sb.Append("<|im_start|>system\n").Append(Regras(alvo, ps2).Trim()).Append("<|im_end|>\n<|im_start|>user\n").Append(pedido.Trim()).Append('\n');
        if (anterior != null)
            sb.Append("\nEste código não passou na conferência:\n```\n").Append(anterior.Trim()).Append("\n```\nErros:\n").Append(erro).Append("\nCorrija e mande o arquivo inteiro.\n");
        return sb.Append("<|im_end|>\n<|im_start|>assistant\n").ToString();
    }

    /// <summary>O código do 1º bloco ``` da resposta (ou o texto inteiro).</summary>
    public static string Extrair(string resposta)
    {
        string t = resposta.Replace("[end of text]", "", StringComparison.Ordinal).Replace("<|im_end|>", "", StringComparison.Ordinal);
        Match m = Regex.Match(t, "```[A-Za-z0-9]*[ \\t]*\\r?\\n(.*?)```", RegexOptions.Singleline);
        return (m.Success ? m.Groups[1].Value : t).Replace("\r\n", "\n", StringComparison.Ordinal).Trim() + "\n";
    }

    /// <summary>Gera, confere numa cópia do codigo/ e pede a correção até <see cref="Ps2ScriptIa.Tentativas"/> vezes.</summary>
    public async Task<CodigoGerado> Gerar(string projeto, string alvo, bool ps2, string nome, string pedido, Action<string>? progresso = null, CancellationToken ct = default)
    {
        var log = new List<string>();
        void Diz(string s)
        {
            log.Add(s);
            progresso?.Invoke(s);
        }
        string arquivo = Arquivo(alvo, nome);
        if (!Alvos.Contains(alvo) || (ps2 && alvo != "c")) return new(false, arquivo, "", null, 0, ["o alvo vale só no PS1 (no PS2 o Lua tem o gerador próprio)"]);
        string? anterior = null, erro = null, texto = "";
        RelatorioDeCodigo? rel = null;
        for (int t = 1; t <= Ps2ScriptIa.Tentativas; t++)
        {
            Diz($"Tentativa {t}: a IA local está escrevendo {arquivo}...");
            var r = await _modelo.Responder(Prompt(alvo, ps2, pedido, anterior, erro), t, ct).ConfigureAwait(false);
            if (r.Saida != 0 || r.Estourou) return new(false, arquivo, texto, rel, t, [.. log, "o llama.cpp falhou: " + r.Erros.Trim()]);
            texto = Extrair(r.Texto);
            rel = ConferirNumaCopia(projeto, arquivo, texto, ps2);
            Diz(rel.Ok ? "A conferência (CP7) passou." : "A conferência reprovou: " + string.Join("; ", rel.Erros));
            if (rel.Ok) return new(true, arquivo, texto, rel, t, log);
            anterior = texto;
            erro = string.Join("\n", rel.Erros);
        }
        return new(false, arquivo, texto, rel, Ps2ScriptIa.Tentativas, log);
    }

    /// <summary>A conferência do arquivo novo junto do código que o jogo já tem, numa pasta temporária (o projeto fica intocado).</summary>
    public RelatorioDeCodigo ConferirNumaCopia(string projeto, string arquivo, string texto, bool ps2)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "codigo_ia_" + Guid.NewGuid().ToString("N")[..8]);
        string dir = Path.Combine(tmp, GanchosDoJogo.Pasta);
        Directory.CreateDirectory(dir);
        try
        {
            string orig = Path.Combine(projeto, GanchosDoJogo.Pasta);
            if (Directory.Exists(orig))
                foreach (string f in Directory.GetFiles(orig)) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
            File.WriteAllText(Path.Combine(dir, arquivo), texto);
            RegistrarOrigem(dir, arquivo, _modelo.NomeModelo);
            return ConferenciaDeCodigo.Conferir(_repo, tmp, ps2, _rodar);
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    /// <summary>Grava o código aprovado no codigo/ do projeto, com a origem (a IA local) no origem.json. Recusa o reprovado.</summary>
    public static void Gravar(string projeto, CodigoGerado g, string nomeModelo)
    {
        if (!g.Ok) throw new InvalidOperationException("o código não passou na conferência (CP7): não entra no projeto");
        string dir = Path.Combine(projeto, GanchosDoJogo.Pasta);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, g.Arquivo), g.Texto);
        RegistrarOrigem(dir, g.Arquivo, nomeModelo);
    }

    /// <summary>A origem do arquivo junto das que o jogo já tem no codigo/origem.json.</summary>
    private static void RegistrarOrigem(string dir, string arquivo, string nomeModelo)
    {
        string arqOrigem = Path.Combine(dir, ConferenciaDeCodigo.ArquivoOrigem);
        var origem = File.Exists(arqOrigem) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(arqOrigem))?.AsObject() ?? [] : new System.Text.Json.Nodes.JsonObject();
        origem[arquivo] = new System.Text.Json.Nodes.JsonObject { ["origem"] = "ia", ["licenca"] = $"do jogo (gerado pela IA local, {nomeModelo}, Apache-2.0)" };
        File.WriteAllText(arqOrigem, origem.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
