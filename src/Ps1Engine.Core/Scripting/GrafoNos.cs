using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Scripting;

/// <summary>Para qual linguagem o grafo vira texto (cada uma é a que a engine já roda).</summary>
public enum AlvoGrafo
{
    /// <summary>O <c>eventos.ps1s</c> do PS1 (<see cref="ScriptCompiler"/> → script_vm.c).</summary>
    Ps1Eventos = 0,

    /// <summary>Um <c>ia/&lt;nome&gt;.ps1ia</c> do PS1 (<see cref="AiCompiler"/> → ai_vm.c).</summary>
    Ps1Ia = 1,

    /// <summary>O <c>scripts/jogo.lua</c> do PS2 (conferido pelo tools/ps2_lua/validar.lua e no jogo pelo LUAJOGO).</summary>
    Ps2Lua = 2,
}

/// <summary>O papel do nó: o começo de um bloco (evento/estado), uma pergunta, uma ação ou uma variável.</summary>
public enum CategoriaNo
{
    Evento = 0,
    Condicao = 1,
    Acao = 2,
    Variavel = 3,
}

/// <summary>O tipo do valor que o nó pede (o editor mostra a caixa certa; o gerador confere).</summary>
public enum TipoValor
{
    Inteiro = 0,
    Numero = 1,
    Texto = 2,
    Escolha = 3,
    Expressao = 4,
    Nome = 5,

    /// <summary>O texto livre (DT-210): uma ou mais linhas que vão para o arquivo exatamente como estão.</summary>
    Bruto = 6,
}

/// <summary>Um valor do nó: a chave no JSON, o rótulo na tela, o tipo, o padrão e os limites (inteiro) ou as opções.</summary>
public sealed record ValorNo(string Chave, string Rotulo, TipoValor Tipo, string Padrao, int Min = 0, int Max = 0,
    IReadOnlyList<string>? Opcoes = null, bool Opcional = false);

/// <summary>
/// Um tipo de nó do catálogo. <see cref="Linha"/> recebe os valores já conferidos e devolve a linha da linguagem (o
/// cabeçalho do evento, a abertura do "se" ou a ação).
/// </summary>
public sealed record TipoNo(string Id, string Rotulo, CategoriaNo Categoria, IReadOnlyList<ValorNo> Valores,
    Func<IReadOnlyDictionary<string, string>, string> Linha, string Grupo = "");

/// <summary>Um nó posto no grafo (o tipo, o lugar na tela e os valores).</summary>
public sealed class NoGrafo
{
    public string Id { get; set; } = "";
    public string Tipo { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public SortedDictionary<string, string> Valores { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Uma ligação: da saída de um nó ("seguinte", "sim" ou "nao") para a entrada de outro.</summary>
public sealed class LigacaoGrafo
{
    public string De { get; set; } = "";
    public string Saida { get; set; } = GrafoScript.Seguinte;
    public string Para { get; set; } = "";
}

/// <summary>O resultado de gerar o texto: o texto, os erros (o texto não serve) e os avisos (nós soltos).</summary>
public sealed record TextoGerado(string Texto, List<string> Erros, List<string> Avisos)
{
    public bool Ok => Erros.Count == 0;
}

/// <summary>
/// Um script visual por nós (item 52c, parte 2.3): os nós e as ligações que o editor do Studio mostra, salvos em
/// <c>&lt;script&gt;.nos.json</c> ao lado do texto. O grafo gera o texto das linguagens que as engines já rodam
/// (<see cref="AlvoGrafo"/>); nada muda nos consoles. O mesmo grafo gera sempre o mesmo texto (os eventos na ordem da
/// lista, os valores conferidos e escritos sempre do mesmo jeito). O texto gerado continua editável: o grafo guarda o
/// <see cref="TextoHash"/> do último texto gerado e <see cref="MudadoAMao"/> diz se alguém mudou o arquivo depois.
/// <para>O fluxo é em árvore: cada evento puxa uma corrente pela saída "seguinte"; o "se" abre os ramos "sim" e "nao"
/// e continua pela "seguinte" depois do "fim". Cada nó tem no máximo uma entrada (ligar duas vezes é erro).</para>
/// </summary>
public sealed class GrafoScript
{
    public const string Extensao = ".nos.json";
    public const string Seguinte = "seguinte", Sim = "sim", Nao = "nao";
    public const int VersaoAtual = 1;

    public int Versao { get; set; } = VersaoAtual;
    public AlvoGrafo Alvo { get; set; }

    /// <summary>Na IA do PS1: o nome do personagem (o <c>personagem "..."</c>).</summary>
    public string Nome { get; set; } = "";

    public List<NoGrafo> Nos { get; set; } = [];
    public List<LigacaoGrafo> Ligacoes { get; set; } = [];

    /// <summary>O SHA-256 do último texto gerado (vazio = nunca gerado).</summary>
    public string TextoHash { get; set; } = "";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static GrafoScript Ler(string caminho)
    {
        GrafoScript g = JsonSerializer.Deserialize<GrafoScript>(File.ReadAllText(caminho), Json) ?? throw new InvalidDataException("grafo vazio");
        if (g.Versao > VersaoAtual) throw new InvalidDataException($"grafo de uma versão mais nova (v{g.Versao})");
        foreach (NoGrafo n in g.Nos) n.Valores = new SortedDictionary<string, string>(n.Valores ?? [], StringComparer.Ordinal);
        return g;
    }

    public string ParaJson() => JsonSerializer.Serialize(this, Json);

    public void Salvar(string caminho)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(caminho))!);
        File.WriteAllText(caminho, ParaJson());
    }

    /// <summary>A extensão do texto do alvo.</summary>
    public static string ExtensaoTexto(AlvoGrafo a) => a switch
    {
        AlvoGrafo.Ps1Eventos => ".ps1s",
        AlvoGrafo.Ps1Ia => AiCompiler.Extension,
        _ => ".lua",
    };

    /// <summary>O arquivo de texto que o grafo gera: o mesmo nome, sem o ".nos.json" (eventos.nos.json → eventos.ps1s).</summary>
    public static string ArquivoDoTexto(string caminhoGrafo, AlvoGrafo alvo)
    {
        string p = caminhoGrafo.EndsWith(Extensao, StringComparison.OrdinalIgnoreCase) ? caminhoGrafo[..^Extensao.Length] : Path.ChangeExtension(caminhoGrafo, null);
        return p + ExtensaoTexto(alvo);
    }

    /// <summary>O arquivo do grafo de um texto (jogo.lua → jogo.nos.json).</summary>
    public static string ArquivoDoGrafo(string caminhoTexto) => Path.ChangeExtension(caminhoTexto, null) + Extensao;

    /// <summary>O SHA-256 do texto (o fim de linha não conta: CRLF e LF dão o mesmo).</summary>
    public static string Hash(string texto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto.Replace("\r\n", "\n", StringComparison.Ordinal)))).ToLowerInvariant();

    /// <summary>O texto do arquivo não é mais o último que o grafo gerou (alguém editou à mão).</summary>
    public bool MudadoAMao(string? textoAtual) => TextoHash.Length > 0 && textoAtual != null && Hash(textoAtual) != TextoHash;

    // ------------------------------------------------------------------ edição

    public NoGrafo? No(string id) => Nos.FirstOrDefault(n => n.Id == id);

    /// <summary>Põe um nó novo do tipo (com os valores padrão) e devolve.</summary>
    public NoGrafo Adicionar(string tipo, double x, double y)
    {
        TipoNo t = CatalogoNos.Tipo(Alvo, tipo) ?? throw new ArgumentException($"tipo de nó desconhecido para {Alvo}: {tipo}", nameof(tipo));
        int i = 1;
        while (Nos.Any(n => n.Id == "n" + i.ToString(CultureInfo.InvariantCulture))) i++;
        var no = new NoGrafo { Id = "n" + i.ToString(CultureInfo.InvariantCulture), Tipo = t.Id, X = x, Y = y };
        foreach (ValorNo v in t.Valores) no.Valores[v.Chave] = v.Padrao;
        Nos.Add(no);
        return no;
    }

    /// <summary>Tira o nó e as ligações dele.</summary>
    public void Apagar(string id)
    {
        Nos.RemoveAll(n => n.Id == id);
        Ligacoes.RemoveAll(l => l.De == id || l.Para == id);
    }

    /// <summary>As saídas que o nó tem (pela categoria).</summary>
    public static IReadOnlyList<string> SaidasDe(CategoriaNo c) => c switch
    {
        CategoriaNo.Evento or CategoriaNo.Acao => [Seguinte],
        CategoriaNo.Condicao => [Sim, Nao, Seguinte],
        _ => [],
    };

    /// <summary>O nó recebe ligação (evento e variável não).</summary>
    public static bool TemEntrada(CategoriaNo c) => c is CategoriaNo.Condicao or CategoriaNo.Acao;

    /// <summary>
    /// Liga a saída de um nó à entrada de outro. A saída só leva a um lugar e a entrada só recebe uma ligação: a ligação
    /// antiga de cada lado é trocada. Recusa (false) o que fecharia um laço ou não existe.
    /// </summary>
    public bool Ligar(string de, string saida, string para)
    {
        NoGrafo? a = No(de), b = No(para);
        if (a == null || b == null || de == para) return false;
        TipoNo? ta = CatalogoNos.Tipo(Alvo, a.Tipo), tb = CatalogoNos.Tipo(Alvo, b.Tipo);
        if (ta == null || tb == null || !SaidasDe(ta.Categoria).Contains(saida) || !TemEntrada(tb.Categoria)) return false;
        // um laço: o destino já chega (por ligações) até a origem
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var fila = new Stack<string>();
        fila.Push(para);
        while (fila.Count > 0)
        {
            string x = fila.Pop();
            if (x == de) return false;
            if (!vistos.Add(x)) continue;
            foreach (LigacaoGrafo l in Ligacoes.Where(l => l.De == x)) fila.Push(l.Para);
        }
        Ligacoes.RemoveAll(l => (l.De == de && l.Saida == saida) || l.Para == para);
        Ligacoes.Add(new LigacaoGrafo { De = de, Saida = saida, Para = para });
        return true;
    }

    public void Desligar(string de, string saida) => Ligacoes.RemoveAll(l => l.De == de && l.Saida == saida);

    // ------------------------------------------------------------------ geração

    /// <summary>Gera o texto da linguagem do alvo. Com erro, o texto vem vazio.</summary>
    public TextoGerado Gerar() => GeradorNos.Gerar(this);
}

/// <summary>Os nós de cada alvo: só o que as linguagens já têm (nenhuma função nova nas engines).</summary>
public static class CatalogoNos
{
    private static readonly string[] Botoes = ["cima", "baixo", "esquerda", "direita", "x", "quadrado", "circulo", "triangulo", "l1", "r1", "l2", "r2", "start", "select"];
    private static readonly string[] Comparacoes = ["<", "<=", ">", ">=", "==", "!="];

    private static ValorNo Int(string k, string r, int min, int max, int padrao) => new(k, r, TipoValor.Inteiro, padrao.ToString(CultureInfo.InvariantCulture), min, max);
    private static ValorNo Num(string k, string r, string padrao) => new(k, r, TipoValor.Numero, padrao);
    private static ValorNo Txt(string k, string r, string padrao, bool opcional = false) => new(k, r, TipoValor.Texto, padrao, Opcional: opcional);
    private static ValorNo Nome(string k, string r, string padrao) => new(k, r, TipoValor.Nome, padrao);
    private static ValorNo Expr(string k, string r, string padrao) => new(k, r, TipoValor.Expressao, padrao);
    private static ValorNo Esc(string k, string r, IReadOnlyList<string> op, string padrao) => new(k, r, TipoValor.Escolha, padrao, Opcoes: op);

    private static TipoNo N(string id, string rot, CategoriaNo c, Func<IReadOnlyDictionary<string, string>, string> linha, params ValorNo[] v) =>
        new(id, rot, c, v, linha);

    /// <summary>A sala (vazia = onde o jogador está) e o nome do objeto entre aspas: o começo de esconder, mostrar e girar.</summary>
    private static string SalaEObjeto(IReadOnlyDictionary<string, string> v) => Sala(v) + "\"" + v["objeto"] + "\"";

    private static string Sala(IReadOnlyDictionary<string, string> v) => v["sala"] is "" or "0" ? "" : v["sala"] + " ";

    /// <summary>A sala que pode faltar (vazia = a sala onde o jogador está).</summary>
    private static ValorNo SalaOpc() => new("sala", "Sala (vazio = onde o jogador está)", TipoValor.Inteiro, "", 1, 255, Opcional: true);

    // ---- PS1: eventos.ps1s
    private static readonly TipoNo[] Ps1Eventos =
    [
        N("quando_inicio", "Quando o jogo começa", CategoriaNo.Evento, _ => "quando inicio"),
        N("quando_entrar_sala", "Quando entra na sala", CategoriaNo.Evento, v => $"quando entrar_sala {v["sala"]}", Int("sala", "Sala (0 = qualquer)", 0, 65535, 1)),
        N("quando_pegar_item", "Quando pega o item", CategoriaNo.Evento, v => $"quando pegar_item {v["item"]}", Int("item", "Item (0 = qualquer)", 0, 65535, 1)),
        N("quando_inimigo_morto", "Quando um inimigo morre", CategoriaNo.Evento, _ => "quando inimigo_morto"),
        N("quando_interagir", "Quando interage", CategoriaNo.Evento, v => $"quando interagir {v["n"]}", Int("n", "Interação (0 = qualquer)", 0, 65535, 1)),
        N("quando_sinal", "Quando recebe o sinal", CategoriaNo.Evento, v => $"quando sinal {v["n"]}", Int("n", "Sinal", 0, 65535, 1)),
        N("se_flag", "Se a flag está ligada", CategoriaNo.Condicao, v => $"se_flag {v["flag"]}", Int("flag", "Flag", 1, ScriptCompiler.MaxFlags, 1)),
        N("se_item", "Se tem o item", CategoriaNo.Condicao, v => $"se_item {v["item"]}", Int("item", "Item", 1, ScriptCompiler.MaxItems, 1)),
        N("mensagem", "Mostrar mensagem", CategoriaNo.Acao, v => "mensagem " + string.Join(" | ", new[] { v["l1"], v["l2"], v["l3"] }.Where(l => l.Length > 0).Select(l => "\"" + l + "\"")),
            Txt("l1", "Linha 1", "..."), Txt("l2", "Linha 2", "", true), Txt("l3", "Linha 3", "", true)),
        N("falar", "Falar (texto + timbre de voz)", CategoriaNo.Acao,
            v => $"falar {v["timbre"]} " + string.Join(" | ", new[] { v["l1"], v["l2"], v["l3"] }.Where(l => l.Length > 0).Select(l => "\"" + l + "\"")),
            Esc("timbre", "Timbre de voz", ["homem", "mulher", "idoso", "monstro", "radio", "sem_voz"], "homem"),
            Txt("l1", "Linha 1", "..."), Txt("l2", "Linha 2", "", true), Txt("l3", "Linha 3", "", true)),
        N("enigma", "Abrir Puzzle / Enigma", CategoriaNo.Acao,
            v => $"enigma {v["tipo"]} {v["flag"]} {v["item"]} \"{v["titulo"]}\" \"{v["dados"]}\" \"{v["dica"]}\"",
            Esc("tipo", "Tipo de puzzle", ["cofre", "tubos", "codigo", "sequencia", "deslizante", "luzes", "charada"], "codigo"),
            Int("flag", "Flag ao resolver (0 = nenhuma)", 0, ScriptCompiler.MaxFlags, 10),
            Int("item", "Item ao resolver (0 = nenhum)", 0, ScriptCompiler.MaxItems, 0),
            Txt("titulo", "Título", "PAINEL"),
            Txt("dados", "Dados / Solução", "4281"),
            Txt("dica", "Dica (opcional)", "", true)),
        N("som", "Tocar som", CategoriaNo.Acao, v => $"som {v["id"]}", Nome("id", "Som (nome)", "SINO")),
        N("musica", "Trocar a música", CategoriaNo.Acao, v => $"musica {v["faixa"]}", Int("faixa", "Faixa", 0, 99, 1)),
        N("esperar", "Esperar", CategoriaNo.Acao, v => $"esperar {v["quadros"]}", Int("quadros", "Quadros (60 = 1 s)", 1, 65535, 60)),
        N("escurecer", "Escurecer a tela", CategoriaNo.Acao, v => $"escurecer {v["quadros"]}", Int("quadros", "Quadros", 1, 600, 20)),
        N("clarear", "Clarear a tela", CategoriaNo.Acao, v => $"clarear {v["quadros"]}", Int("quadros", "Quadros", 1, 600, 20)),
        N("ligar_flag", "Ligar a flag", CategoriaNo.Acao, v => $"ligar_flag {v["flag"]}", Int("flag", "Flag", 1, ScriptCompiler.MaxFlags, 1)),
        N("desligar_flag", "Desligar a flag", CategoriaNo.Acao, v => $"desligar_flag {v["flag"]}", Int("flag", "Flag", 1, ScriptCompiler.MaxFlags, 1)),
        N("dar_item", "Dar o item", CategoriaNo.Acao, v => $"dar_item {v["item"]}", Int("item", "Item", 1, ScriptCompiler.MaxItems, 1)),
        N("tirar_item", "Tirar o item", CategoriaNo.Acao, v => $"tirar_item {v["item"]}", Int("item", "Item", 1, ScriptCompiler.MaxItems, 1)),
        N("emitir", "Emitir o sinal", CategoriaNo.Acao, v => $"emitir {v["n"]}", Int("n", "Sinal", 1, 65535, 1)),
        N("cena", "Tocar a cena", CategoriaNo.Acao, v => $"cena {v["id"]}", Nome("id", "Cena (nome)", "INTRO")),
        N("teleportar", "Teleportar o jogador", CategoriaNo.Acao, v => $"teleportar {v["x"]} {v["z"]}", Num("x", "X (m)", "0"), Num("z", "Z (m)", "0")),
        N("tremer", "Tremer a câmera", CategoriaNo.Acao, v => $"tremer {v["forca"]}", Int("forca", "Força (% do trauma, 100 = golpe que mata)", 1, 100, 50)),
        // 22/10: a entidade do Viewport some e volta (com a colisão) e gira; a luz pontual da sala apaga e acende
        N("esconder", "Esconder o objeto", CategoriaNo.Acao, v => $"esconder {SalaEObjeto(v)}", SalaOpc(), Txt("objeto", "Objeto (o nome no Viewport)", "Porta")),
        N("mostrar", "Mostrar o objeto", CategoriaNo.Acao, v => $"mostrar {SalaEObjeto(v)}", SalaOpc(), Txt("objeto", "Objeto (o nome no Viewport)", "Porta")),
        N("girar", "Girar o objeto", CategoriaNo.Acao, v => $"girar {SalaEObjeto(v)} {v["graus"]} {v["quadros"]}", SalaOpc(),
            Txt("objeto", "Objeto (o nome no Viewport)", "Porta"), Int("graus", "Graus (em volta do eixo de pé)", -3600, 3600, 90), Int("quadros", "Em quantos quadros (60 = 1 s)", 1, 3600, 30)),
        N("apagar_luz", "Apagar a luz", CategoriaNo.Acao, v => $"apagar_luz {Sala(v)}{v["n"]}", SalaOpc(), Int("n", "Luz pontual da sala (1 a 4)", 1, ScriptCompiler.MaxPointLights, 1)),
        N("acender_luz", "Acender a luz", CategoriaNo.Acao, v => $"acender_luz {Sala(v)}{v["n"]}", SalaOpc(), Int("n", "Luz pontual da sala (1 a 4)", 1, ScriptCompiler.MaxPointLights, 1)),
        N("expressao", "Expressão do rosto do jogador", CategoriaNo.Acao, v => $"expressao \"{v["nome"]}\"", Txt("nome", "Expressão (o nome no editor de personagem)", "medo")),
        N("parar", "Parar o evento", CategoriaNo.Acao, _ => "parar"),
        // FR3 (20/11/2026): os comandos que o compilador já aceitava e não tinham bloco (a mesma sintaxe do ScriptCompiler)
        N("quando_interagir_sala", "Quando interage numa sala", CategoriaNo.Evento, v => $"quando interagir {v["sala"]} {v["n"]}",
            Int("sala", "Sala", 1, 4095, 1), Int("n", "Interação da sala", 1, ScriptCompiler.WorldInteractionMax, 1)),
        N("quando_entrar_area", "Quando entra na área", CategoriaNo.Evento, v => $"quando entrar_area {v["n"]}", Int("n", "Área", 1, ScriptCompiler.AreasMax, 1)),
        N("quando_ficar_area", "Enquanto fica na área", CategoriaNo.Evento, v => $"quando ficar_area {v["n"]}", Int("n", "Área", 1, ScriptCompiler.AreasMax, 1)),
        N("quando_sair_area", "Quando sai da área", CategoriaNo.Evento, v => $"quando sair_area {v["n"]}", Int("n", "Área", 1, ScriptCompiler.AreasMax, 1)),
        N("area", "Área do chão (para os eventos de área)", CategoriaNo.Variavel,
            v => $"area {v["n"]} sala {v["sala"]} {v["x0"]} {v["z0"]} {v["x1"]} {v["z1"]}" + (v["cada"] is "" ? "" : $" cada {v["cada"]}") + (v["vez"] == "uma vez" ? " uma_vez" : ""),
            Int("n", "Área", 1, ScriptCompiler.AreasMax, 1), Int("sala", "Sala", 1, 4095, 1), Num("x0", "X de um canto (m)", "-1"), Num("z0", "Z de um canto (m)", "-1"),
            Num("x1", "X do outro canto (m)", "1"), Num("z1", "Z do outro canto (m)", "1"),
            new ValorNo("cada", "O \"ficar\" a cada (quadros; vazio = 30)", TipoValor.Inteiro, "", 1, ScriptCompiler.AreaCadaMax, Opcional: true),
            Esc("vez", "Quantas vezes", ["sempre", "uma vez"], "sempre")),
        N("dar_itens", "Dar vários do item", CategoriaNo.Acao, v => $"dar_item {v["item"]} {v["qtd"]}",
            Int("item", "Item", 1, ScriptCompiler.MaxItems, 1), Int("qtd", "Quantidade", 1, 255, 2)),
        N("curar", "Curar o jogador", CategoriaNo.Acao, v => $"curar {v["vida"]}", Int("vida", "Vida", 1, 255, 20)),
        N("ferir", "Ferir o jogador", CategoriaNo.Acao, v => $"ferir {v["vida"]}", Int("vida", "Vida", 1, 255, 20)),
        N("matar_inimigos", "Matar os inimigos da sala", CategoriaNo.Acao, _ => "matar_inimigos"),
        N("queimar_inimigos", "Queimar os inimigos", CategoriaNo.Acao, v => "queimar_inimigos" + (v["seg"] is "" ? "" : " " + v["seg"]),
            new ValorNo("seg", "Segundos do fogo (vazio = 4)", TipoValor.Inteiro, "", 1, 60, Opcional: true)),
        N("final", "Ir para o final", CategoriaNo.Acao, v => $"final {v["n"]}", Int("n", "Final (0 = o principal)", 0, Ps1Engine.Core.World.GameFlowDef.MaxOtherEndings, 0)),
        N("terminar", "Terminar o jogo", CategoriaNo.Acao, _ => "terminar"),
        N("virar_sprite", "Virar o sprite da sala", CategoriaNo.Acao, v => $"virar_sprite {v["n"]} {v["graus"]}",
            Int("n", "Sprite (a ordem na sala, 1 a 32)", 1, 32, 1), Int("graus", "Graus (0 = +Z, 90 = +X)", -360, 360, 90)),
        N("relampago", "Clarão do relâmpago", CategoriaNo.Acao, v => $"relampago {v["quadros"]}" + (v["forca"] is "" ? "" : " " + v["forca"]),
            Int("quadros", "Quadros", 1, 120, 6), new ValorNo("forca", "Força (vazio = 200)", TipoValor.Inteiro, "", 1, 255, Opcional: true)),
        N("raio", "Raio com trovão", CategoriaNo.Acao, v => "raio" + (v["metros"] is "" ? "" : " " + v["metros"] + (v["forca"] is "" ? "" : " " + v["forca"])),
            new ValorNo("metros", "Distância (m; vazio = 800; o trovão chega depois)", TipoValor.Inteiro, "", 0, 3000, Opcional: true),
            new ValorNo("forca", "Força (vazio = 220; só com a distância)", TipoValor.Inteiro, "", 1, 255, Opcional: true)),
        N("clima", "Trocar o clima", CategoriaNo.Acao, v => $"clima {v["tipo"]}" + (v["intens"] is "" ? "" : " " + v["intens"]),
            Esc("tipo", "Clima", ["nenhum", "chuva", "neve", "folhas"], "chuva"),
            new ValorNo("intens", "Intensidade (0 a 100; vazio = a da sala)", TipoValor.Inteiro, "", 0, 100, Opcional: true)),
        N("rastro", "Rastro na tela", CategoriaNo.Acao, v => $"rastro {v["quadros"]}", Int("quadros", "Quadros (até 600)", 1, 600, 60)),
        N("distorcer", "Distorcer a tela", CategoriaNo.Acao, v => $"distorcer {v["quadros"]}" + (v["forca"] is "" ? "" : " " + v["forca"]),
            Int("quadros", "Quadros (até 600)", 1, 600, 60), new ValorNo("forca", "Força (pixels, 1 a 16; vazio = 4)", TipoValor.Inteiro, "", 1, 16, Opcional: true)),
        N("pele", "Trocar a pele do personagem", CategoriaNo.Acao, v => $"pele \"{v["personagem"]}\" \"{v["variacao"]}\"",
            Txt("personagem", "Personagem", "Claire"), Txt("variacao", "Variação (vazio = a pele original)", "", true)),
        Livre("# texto livre"),
        LivreFora("# texto livre"),
    ];

    // ---- PS1: ia/<nome>.ps1ia
    private static readonly TipoNo[] Ps1Ia =
    [
        N("var", "Variável", CategoriaNo.Variavel, v => $"var {v["nome"]} = {v["valor"]}", Nome("nome", "Nome", "raiva"), Int("valor", "Valor inicial", -1000000, 1000000, 0)),
        N("estado", "Estado", CategoriaNo.Evento, v => $"estado {v["nome"]}", Nome("nome", "Nome do estado", "vigiar")),
        N("se", "Se (expressão)", CategoriaNo.Condicao, v => $"se {v["expr"]}", Expr("expr", "Expressão", "distancia < visao")),
        N("se_distancia", "Se a distância do jogador", CategoriaNo.Condicao, v => $"se distancia {v["op"]} {v["valor"]}",
            Esc("op", "Comparação", Comparacoes, "<"), Expr("valor", "Valor", "visao")),
        N("se_ve", "Se vê o jogador", CategoriaNo.Condicao, _ => "se ve"),
        N("ir", "Ir para o estado", CategoriaNo.Acao, v => $"ir {v["estado"]}", Nome("estado", "Estado", "perseguir")),
        N("parar", "Parar", CategoriaNo.Acao, _ => "parar"),
        N("atacar", "Atacar", CategoriaNo.Acao, _ => "atacar"),
        N("olhar_para_jogador", "Olhar para o jogador", CategoriaNo.Acao, _ => "olhar_para_jogador"),
        N("andar_para_jogador", "Andar para o jogador", CategoriaNo.Acao, v => "andar_para_jogador" + Correndo(v), Esc("passo", "Passo", ["andando", "correndo"], "andando")),
        N("fugir_do_jogador", "Fugir do jogador", CategoriaNo.Acao, v => "fugir_do_jogador" + Correndo(v), Esc("passo", "Passo", ["andando", "correndo"], "andando")),
        N("andar_frente", "Andar para a frente", CategoriaNo.Acao, v => "andar_frente" + Correndo(v), Esc("passo", "Passo", ["andando", "correndo"], "andando")),
        N("girar", "Girar", CategoriaNo.Acao, v => $"girar {v["graus"]}", Expr("graus", "Graus por segundo", "20")),
        N("animar", "Tocar a animação", CategoriaNo.Acao, v => $"animar \"{v["clipe"]}\"", Txt("clipe", "Clipe", "andar")),
        N("som", "Tocar som", CategoriaNo.Acao, v => $"som \"{v["som"]}\"", Txt("som", "Som", "ROSNADO")),
        N("emitir", "Emitir o sinal", CategoriaNo.Acao, v => $"emitir {v["n"]}", Expr("n", "Sinal", "1")),
        N("mudar", "Mudar a variável", CategoriaNo.Acao, v => $"{v["nome"]} = {v["expr"]}", Nome("nome", "Variável", "raiva"), Expr("expr", "Valor (expressão)", "raiva + 1")),
        // FR3 (20/11/2026): as ações que o AiCompiler já aceitava e não tinham bloco
        N("agarrar", "Agarrar o jogador", CategoriaNo.Acao, _ => "agarrar"),
        N("arremessar", "Arremessar", CategoriaNo.Acao, _ => "arremessar"),
        N("alertar", "Alertar os aliados", CategoriaNo.Acao, _ => "alertar"),
        N("atirar", "Atirar", CategoriaNo.Acao, _ => "atirar"),
        N("perseguir_entre_salas", "Perseguir entre as salas", CategoriaNo.Acao, _ => "perseguir_entre_salas"),
        N("ir_para_cobertura", "Ir para a cobertura", CategoriaNo.Acao, v => "ir_para_cobertura" + Correndo(v), Esc("passo", "Passo", ["andando", "correndo"], "andando")),
        Livre("# texto livre"),
        LivreFora("# texto livre"),
    ];

    /// <summary>O nó "texto livre" dentro de uma corrente (DT-210): as linhas que nenhum nó gera, guardadas como estão.</summary>
    public const string IdLivre = "texto_livre";

    /// <summary>O "texto livre" fora dos eventos (no começo do arquivo, entre os eventos ou, no Lua, fora das funções).</summary>
    public const string IdLivreFora = "texto_livre_fora";

    /// <summary>A chave (fora do catálogo) onde a leitura do texto guarda o comentário do fim da linha do nó.</summary>
    public const string ChaveComentario = "_comentario";

    /// <summary>No Lua: o texto livre de fora vai antes ou depois das funções da engine.</summary>
    public const string LugarAntes = "antes", LugarDepois = "depois";

    private static TipoNo Livre(string padrao) =>
        N(IdLivre, "Texto livre (o que nenhum nó faz)", CategoriaNo.Acao, v => v["texto"], new ValorNo("texto", "Texto (vai igual para o arquivo)", TipoValor.Bruto, padrao));

    private static TipoNo LivreFora(string padrao, params ValorNo[] mais) =>
        N(IdLivreFora, "Texto livre fora dos eventos", CategoriaNo.Variavel, v => v["texto"],
            [new ValorNo("texto", "Texto (vai igual para o arquivo)", TipoValor.Bruto, padrao), .. mais]);

    private static string Correndo(IReadOnlyDictionary<string, string> v) => v["passo"] == "correndo" ? " correndo" : "";

    // ---- PS2: scripts/jogo.lua. Grupo = a função do Lua onde o corpo do evento entra.
    private static readonly TipoNo[] Ps2Lua =
    [
        N("var", "Variável", CategoriaNo.Variavel, v => $"local {v["nome"]} = {v["valor"]}", Nome("nome", "Nome", "pontos"), Expr("valor", "Valor inicial", "0")),
        N("ao_iniciar", "Ao iniciar", CategoriaNo.Evento, _ => "") with { Grupo = "iniciar" },
        N("a_cada_quadro", "A cada quadro", CategoriaNo.Evento, _ => "") with { Grupo = "quadro" },
        N("a_cada_n", "A cada N quadros", CategoriaNo.Evento, v => $"if n % {v["n"]} == 0 then", Int("n", "Quadros (60 = 1 s)", 1, 100000, 60)) with { Grupo = "quadro" },
        N("no_quadro", "No quadro número", CategoriaNo.Evento, v => $"if n == {v["n"]} then", Int("n", "Quadro", 1, 1000000, 30)) with { Grupo = "quadro" },
        N("ao_entrar_sala", "Ao entrar na sala", CategoriaNo.Evento, v => v["sala"].Length == 0 ? "" : $"if nome == {Lua(v["sala"])} then", Txt("sala", "Sala (vazio = qualquer)", "", true)) with { Grupo = "entrar_sala" },
        N("evento_entidade", "Evento de entidade", CategoriaNo.Evento, v => $"if evento == {Lua(v["evento"])} then", Esc("evento", "Evento", ["falar", "ataque", "morte", "estagio"], "falar")) with { Grupo = "entidade_evento" },
        // o corpo da entidade_evento fora de um "if evento == ..." (a leitura do texto, DT-210, precisa de um lugar para ele)
        N("entidade_qualquer", "Qualquer evento de entidade", CategoriaNo.Evento, _ => "") with { Grupo = "entidade_evento" },
        N("fim_dialogo", "Fim do diálogo", CategoriaNo.Evento, _ => "") with { Grupo = "dialogo_fim" },
        // DS11 k (20/11/2026): os eventos do online (os argumentos: semente, meu_id, lider; quem, tipo, v1..v4; quem, item,
        // qtd; lider; quem, frase, texto_frase)
        N("online_comecou", "Online: a partida começou", CategoriaNo.Evento, _ => "") with { Grupo = "online_comecar" },
        N("online_evento_tipo", "Online: chegou o evento do tipo", CategoriaNo.Evento, v => $"if tipo == {v["tipo"]} then", Int("tipo", "Tipo", 0, 255, 1)) with { Grupo = "online_evento" },
        N("online_evento_qualquer", "Online: chegou um evento", CategoriaNo.Evento, _ => "") with { Grupo = "online_evento" },
        N("online_item_chegou", "Online: um jogador mostrou um item", CategoriaNo.Evento, _ => "") with { Grupo = "online_item" },
        N("online_novo_lider", "Online: o líder mudou", CategoriaNo.Evento, _ => "") with { Grupo = "online_lider" },
        N("online_frase_chegou", "Online: um jogador falou uma frase", CategoriaNo.Evento, _ => "") with { Grupo = "online_frase" },
        N("se_botao", "Se o botão está apertado", CategoriaNo.Condicao, v => $"if ps2.botao({Lua(v["botao"])}) then", Esc("botao", "Botão", Botoes, "x")),
        N("se_marca", "Se a marca está ligada", CategoriaNo.Condicao, v => $"if ps2.marca({v["n"]}) then", Int("n", "Marca", 0, 32767, 1)),
        N("se_no_chao", "Se o jogador está no chão", CategoriaNo.Condicao, _ => "if select(4, ps2.jogador()) then"),
        N("se", "Se (expressão)", CategoriaNo.Condicao, v => $"if {v["expr"]} then", Expr("expr", "Expressão do Lua", "pontos > 10")),
        N("log", "Escrever no registro", CategoriaNo.Acao, v => $"ps2.log({Lua(v["texto"])})", Txt("texto", "Texto", "olá")),
        N("log_valor", "Escrever um valor no registro", CategoriaNo.Acao, v => $"ps2.log({Lua(v["texto"])} .. tostring({v["expr"]}))", Txt("texto", "Texto", "valor="), Expr("expr", "Expressão", "pontos")),
        N("texto", "Texto no HUD", CategoriaNo.Acao, v => $"ps2.texto({v["linha"]}, {v["x"]}, {v["y"]}, {Lua(v["texto"])})",
            Int("linha", "Linha do HUD", 1, 6, 1), Int("x", "X (pixels)", 0, 639, 24), Int("y", "Y (pixels)", 0, 447, 40), Txt("texto", "Texto", "olá", true)),
        N("texto_valor", "Valor no HUD", CategoriaNo.Acao, v => $"ps2.texto({v["linha"]}, {v["x"]}, {v["y"]}, {Lua(v["texto"])} .. tostring({v["expr"]}))",
            Int("linha", "Linha do HUD", 1, 6, 1), Int("x", "X (pixels)", 0, 639, 24), Int("y", "Y (pixels)", 0, 447, 40), Txt("texto", "Texto", "pontos: ", true), Expr("expr", "Expressão", "pontos")),
        N("apagar_texto", "Apagar a linha do HUD", CategoriaNo.Acao, v => $"ps2.texto({v["linha"]}, 0, 0, \"\")", Int("linha", "Linha do HUD", 1, 6, 1)),
        N("teleportar", "Teleportar o jogador", CategoriaNo.Acao, v => $"ps2.teleportar({v["x"]}, {v["y"]}, {v["z"]})", Num("x", "X (m)", "0"), Num("y", "Y (m)", "0"), Num("z", "Z (m)", "-4")),
        N("som", "Tocar som", CategoriaNo.Acao, v => $"ps2.som({v["som"]}, {v["volume"]})", Int("som", "Som (número)", 0, 255, 0), Int("volume", "Volume", 0, 100, 100)),
        N("vibrar", "Vibrar o controle", CategoriaNo.Acao, v => $"ps2.vibrar({v["pequeno"]}, {v["forca"]}, {v["grande"]})", Num("pequeno", "Motor pequeno (s)", "0.2"), Int("forca", "Força do grande", 0, 255, 128), Num("grande", "Motor grande (s)", "0.2")),
        N("particulas", "Partículas", CategoriaNo.Acao, v => $"ps2.particulas({v["x"]}, {v["y"]}, {v["z"]}, {v["n"]}, {v["r"]}, {v["g"]}, {v["b"]})",
            Num("x", "X (m)", "0"), Num("y", "Y (m)", "1"), Num("z", "Z (m)", "0"), Int("n", "Quantas", 1, 512, 32), Num("r", "Vermelho", "1"), Num("g", "Verde", "0.6"), Num("b", "Azul", "0.2")),
        N("luz_ambiente", "Luz ambiente", CategoriaNo.Acao, v => $"ps2.luz_ambiente({v["r"]}, {v["g"]}, {v["b"]})", Num("r", "Vermelho", "1"), Num("g", "Verde", "1"), Num("b", "Azul", "1")),
        N("neblina", "Ligar a neblina", CategoriaNo.Acao, v => $"ps2.neblina({v["comeco"]}, {v["fim"]})", Num("comeco", "Começo (m)", "10"), Num("fim", "Fim (m)", "40")),
        N("neblina_desligar", "Desligar a neblina", CategoriaNo.Acao, _ => "ps2.neblina_desligar()"),
        N("bloom", "Brilho (bloom)", CategoriaNo.Acao, v => $"ps2.bloom({v["forca"]})", Int("forca", "Força", 0, 128, 40)),
        N("dialogo", "Abrir o diálogo", CategoriaNo.Acao, v => $"ps2.dialogo({Lua(v["nome"])}, {Lua(v["texto"])})", Txt("nome", "Quem fala", "Faroleiro"), Txt("texto", "Texto", "Olá.")),
        N("legenda", "Mostrar a legenda", CategoriaNo.Acao, v => $"ps2.legenda({Lua(v["texto"])}, {v["segundos"]})", Txt("texto", "Texto", "..."), Num("segundos", "Segundos", "3")),
        N("marca", "Mudar a marca", CategoriaNo.Acao, v => $"ps2.marca({v["n"]}, {(v["estado"] == "ligar" ? "true" : "false")})", Int("n", "Marca", 0, 32767, 1), Esc("estado", "Fazer", ["ligar", "desligar"], "ligar")),
        N("ir_para", "Ir para a sala", CategoriaNo.Acao, v => $"ps2.ir_para({Lua(v["sala"])})", Txt("sala", "Sala", "sala1")),
        N("mudar", "Mudar a variável", CategoriaNo.Acao, v => $"{v["nome"]} = {v["expr"]}", Nome("nome", "Variável", "pontos"), Expr("expr", "Valor (expressão)", "pontos + 1")),
        // DS11 g (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): a câmera e o clima, funções que a engine já tinha (script.c)
        // e que só se usavam escrevendo o jogo.lua. Cada nó escreve a chamada com os argumentos do script.c.
        N("camera_fixa", "Câmera fixa na zona", CategoriaNo.Acao,
            v => $"ps2.camera_fixa({v["x1"]}, {v["y1"]}, {v["z1"]}, {v["x2"]}, {v["y2"]}, {v["z2"]}, {v["cx"]}, {v["cy"]}, {v["cz"]})",
            Num("x1", "Zona: X mínimo (m)", "-4"), Num("y1", "Zona: Y mínimo (m)", "-1"), Num("z1", "Zona: Z mínimo (m)", "-4"),
            Num("x2", "Zona: X máximo (m)", "4"), Num("y2", "Zona: Y máximo (m)", "4"), Num("z2", "Zona: Z máximo (m)", "4"),
            Num("cx", "Câmera: X (m)", "3"), Num("cy", "Câmera: Y (m)", "2.5"), Num("cz", "Câmera: Z (m)", "-3")),
        N("camera_trilho", "Câmera em trilho na zona", CategoriaNo.Acao,
            v => $"ps2.camera_trilho({v["x1"]}, {v["y1"]}, {v["z1"]}, {v["x2"]}, {v["y2"]}, {v["z2"]}, {v["pontos"]})",
            Num("x1", "Zona: X mínimo (m)", "-4"), Num("y1", "Zona: Y mínimo (m)", "-1"), Num("z1", "Zona: Z mínimo (m)", "-4"),
            Num("x2", "Zona: X máximo (m)", "4"), Num("y2", "Zona: Y máximo (m)", "4"), Num("z2", "Zona: Z máximo (m)", "4"),
            Expr("pontos", "Pontos do trilho {x, y, z, x, y, z, ...} (de 2 a 16)", "{ -3, 2.5, -3, 3, 2.5, -3 }")),
        N("camera_limpar", "Tirar as câmeras da sala", CategoriaNo.Acao, _ => "ps2.camera_limpar()"),
        N("camera_suave", "Câmera suave", CategoriaNo.Acao, v => $"ps2.camera_suave({v["atraso"]}, {v["frente"]})",
            Num("atraso", "Atraso (0 = exata)", "0.15"), Num("frente", "Vai à frente (s, até 1,5)", "0.3")),
        N("camera_parede", "Câmera e paredes", CategoriaNo.Acao, v => $"ps2.camera_parede({(v["estado"] == "encostar" ? "true" : "false")})",
            Esc("estado", "O braço da câmera", ["encostar", "atravessar"], "encostar")),
        N("tremor", "Tremer a câmera", CategoriaNo.Acao, v => $"ps2.tremor({v["quanto"]})", Num("quanto", "Trauma (0 a 1)", "0.5")),
        N("modo_foto", "Modo foto na pausa", CategoriaNo.Acao, v => $"ps2.modo_foto({(v["estado"] == "ligar" ? "true" : "false")})",
            Esc("estado", "O Triângulo na pausa", ["ligar", "desligar"], "ligar")),
        N("clima", "Clima (chuva ou neve)", CategoriaNo.Acao, v => $"ps2.clima({Lua(v["tipo"])}, {v["forca"]}, {v["vento_x"]}, {v["vento_z"]})",
            Esc("tipo", "Tipo", ["chuva", "neve", "nada"], "chuva"), Num("forca", "Intensidade (0 a 1)", "0.7"), Num("vento_x", "Vento X", "0"), Num("vento_z", "Vento Z", "0")),
        N("relampago", "Relâmpago agora", CategoriaNo.Acao, v => $"ps2.relampago({v["atraso"]}, {v["som"]}, {v["volume"]})",
            Num("atraso", "O trovão depois de (s)", "1.5"), Int("som", "Som do trovão (-1 = sem)", -1, 255, -1), Int("volume", "Volume", 0, 100, 100)),
        N("relampagos", "Relâmpagos sozinhos", CategoriaNo.Acao, v => $"ps2.relampagos({v["min"]}, {v["max"]}, {v["som"]}, {v["volume"]})",
            Num("min", "A cada, no mínimo (s; 0 desliga)", "8"), Num("max", "No máximo (s)", "20"), Int("som", "Som do trovão (-1 = sem)", -1, 255, -1), Int("volume", "Volume", 0, 100, 100)),
        N("poca", "Poça de chuva", CategoriaNo.Acao, v => $"ps2.poca({v["x"]}, {v["y"]}, {v["z"]}, {v["raio"]})",
            Num("x", "X (m)", "0"), Num("y", "Y (m)", "0"), Num("z", "Z (m)", "0"), Num("raio", "Raio (m)", "1")),
        N("pocas_limpar", "Tirar as poças", CategoriaNo.Acao, _ => "ps2.pocas_limpar()"),
        N("grao", "Grão na tela", CategoriaNo.Acao, v => $"ps2.grao({v["forca"]})", Num("forca", "Força (0 desliga)", "0.3")),
        // FR3 (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md, DS12): o HUD 2D, as paletas, o lip-sync, o Filme 3D, os sprites
        // durante o jogo, o inventário, a câmera e a entidade; os argumentos do script.c (o ps2.boca e o ps2.lugar_bom só
        // devolvem valores: ficam nas expressões)
        N("retangulo", "HUD: retângulo", CategoriaNo.Acao, v => $"ps2.retangulo({v["n"]}, {v["x"]}, {v["y"]}, {v["l"]}, {v["a"]}, {v["r"]}, {v["g"]}, {v["b"]}, {v["alfa"]})",
            Int("n", "Camada (0 a 31; a maior fica por cima)", 0, 31, 0), Int("x", "X (pixels)", 0, 639, 24), Int("y", "Y (pixels)", 0, 447, 24),
            Int("l", "Largura", 1, 640, 120), Int("a", "Altura", 1, 448, 16), Int("r", "Vermelho (0 a 255)", 0, 255, 0), Int("g", "Verde", 0, 255, 0), Int("b", "Azul", 0, 255, 0),
            Int("alfa", "Opacidade (0 a 128)", 0, 128, 128)),
        N("barra", "HUD: barra", CategoriaNo.Acao, v => $"ps2.barra({v["n"]}, {v["x"]}, {v["y"]}, {v["l"]}, {v["a"]}, {v["valor"]}, {v["r"]}, {v["g"]}, {v["b"]})",
            Int("n", "Camada (0 a 31)", 0, 31, 1), Int("x", "X (pixels)", 0, 639, 24), Int("y", "Y (pixels)", 0, 447, 24),
            Int("l", "Largura", 1, 640, 120), Int("a", "Altura", 1, 448, 10), Expr("valor", "Quanto (0 a 1)", "1"),
            Int("r", "Vermelho", 0, 255, 200), Int("g", "Verde", 0, 255, 40), Int("b", "Azul", 0, 255, 40)),
        N("imagem2d", "HUD: imagem de um atlas", CategoriaNo.Acao, v => $"ps2.imagem2d({v["n"]}, {Lua(v["atlas"])}, {v["quadro"]}, {v["x"]}, {v["y"]}, {v["escala"]})",
            Int("n", "Camada (0 a 31)", 0, 31, 2), Txt("atlas", "Atlas (a pasta em assets/sprites)", "icones"), Int("quadro", "Quadro", 0, 255, 0),
            Int("x", "X (pixels)", 0, 639, 24), Int("y", "Y (pixels)", 0, 447, 24), Num("escala", "Escala", "1")),
        N("camada2d_apagar", "HUD: apagar a camada", CategoriaNo.Acao, v => $"ps2.camada2d_apagar({v["n"]})", Int("n", "Camada (0 a 31)", 0, 31, 0)),
        N("camada2d_limpar", "HUD: apagar todas as camadas", CategoriaNo.Acao, _ => "ps2.camada2d_limpar()"),
        N("paleta", "Paleta do jogador", CategoriaNo.Acao, v => $"ps2.paleta({v["k"]})", Int("k", "Variação (0 = a base; até 7)", 0, 7, 0)),
        N("entidade_paleta", "Paleta da entidade", CategoriaNo.Acao, v => $"ps2.entidade_paleta({v["n"]}, {v["k"]})",
            Int("n", "Entidade", 1, 64, 1), Int("k", "Variação do editor de personagem (0 = a base; até 7)", 0, 7, 1)),
        N("falante", "Quem mexe a boca (lip-sync)", CategoriaNo.Acao, v => v["quem"] switch { "jogador" => "ps2.falante(\"jogador\")", "ninguém" => "ps2.falante(0)", _ => $"ps2.falante({v["n"]})" },
            Esc("quem", "Quem", ["entidade", "jogador", "ninguém"], "entidade"), Int("n", "Entidade (só com \"entidade\")", 1, 64, 1)),
        N("filme", "Tocar o Filme 3D no jogador", CategoriaNo.Acao, v => $"ps2.filme({Lua(v["nome"])}, {v["x"]}, {v["z"]}, {v["graus"]})",
            Txt("nome", "Filme", "cena1"), Num("x", "Âncora X (m)", "0"), Num("z", "Âncora Z (m)", "0"), Num("graus", "Giro (graus)", "0")),
        N("filme_parar", "Parar o Filme 3D", CategoriaNo.Acao, _ => "ps2.filme_parar()"),
        N("clipe", "Clipe do jogador por cima", CategoriaNo.Acao, v => $"ps2.clipe({Lua(v["nome"])}, {(v["laco"] == "repetir" ? "true" : "false")}, {Lua(v["mascara"])})",
            Txt("nome", "Clipe", "acenar"), Esc("laco", "Tocar", ["uma vez", "repetir"], "uma vez"), Esc("mascara", "Onde", ["todo", "tronco", "pernas"], "todo")),
        N("clipe_parar", "Parar o clipe por cima", CategoriaNo.Acao, _ => "ps2.clipe_parar()"),
        N("sprite_quadro", "Sprite: parar no quadro", CategoriaNo.Acao, v => $"ps2.sprite_quadro({v["n"]}, {v["q"]})", Expr("n", "Sprite (o número)", "1"), Int("q", "Quadro", 0, 255, 0)),
        N("sprite_animar", "Sprite: animar", CategoriaNo.Acao, v => $"ps2.sprite_animar({v["n"]}, {v["ini"]}, {v["quantos"]}, {v["fps"]})",
            Expr("n", "Sprite (o número)", "1"), Int("ini", "Primeiro quadro", 0, 255, 0), Int("quantos", "Quantos quadros", 1, 256, 4), Int("fps", "Quadros por segundo", 1, 60, 8)),
        N("sprite_mover", "Sprite: mover", CategoriaNo.Acao, v => $"ps2.sprite_mover({v["n"]}, {v["x"]}, {v["y"]}, {v["z"]})",
            Expr("n", "Sprite (o número)", "1"), Num("x", "X (m)", "0"), Num("y", "Y (m)", "0"), Num("z", "Z (m)", "0")),
        N("sprite_modo", "Sprite: virar para a câmera", CategoriaNo.Acao, v => $"ps2.sprite_modo({v["n"]}, {Lua(v["modo"])})",
            Expr("n", "Sprite (o número)", "1"), Esc("modo", "Como", ["cilindrico", "esferico"], "cilindrico")),
        N("sprite_frente", "Sprite: frente", CategoriaNo.Acao, v => $"ps2.sprite_frente({v["n"]}, {v["graus"]})",
            Expr("n", "Sprite (o número)", "1"), Num("graus", "Graus (0 = +Z, 90 = +X)", "0")),
        N("sprite_apagar", "Sprite: apagar", CategoriaNo.Acao, v => $"ps2.sprite_apagar({v["n"]})", Expr("n", "Sprite (o número)", "1")),
        N("inventario_remover", "Inventário: tirar o item", CategoriaNo.Acao, v => $"ps2.inventario_remover({v["n"]}, {v["qtd"]})",
            Int("n", "Item", 1, 65535, 1), Int("qtd", "Quantos", 1, 9999, 1)),
        N("inventario_limpar", "Inventário: esvaziar", CategoriaNo.Acao, _ => "ps2.inventario_limpar()"),
        N("inventario_salvar", "Inventário: gravar no cartão", CategoriaNo.Acao, _ => "ps2.inventario_salvar()"),
        N("inventario_carregar", "Inventário: ler do cartão", CategoriaNo.Acao, _ => "ps2.inventario_carregar()"),
        N("girar_camera", "Girar a câmera para", CategoriaNo.Acao, v => $"ps2.girar_camera({v["giro"]})", Expr("giro", "Giro (radianos; math.pi = meia volta)", "0")),
        N("entidades_longe", "Distância das entidades", CategoriaNo.Acao, v => $"ps2.entidades_longe({v["metros"]})",
            Num("metros", "Além disso a entidade para (m; 0 = desligado; o padrão é 48)", "48")),
        N("entidade_mover", "Pôr a entidade no lugar", CategoriaNo.Acao, v => $"ps2.entidade_mover({v["n"]}, {v["x"]}, {v["y"]}, {v["z"]}, {v["giro"]})",
            Int("n", "Entidade", 1, 64, 1), Num("x", "X (m)", "0"), Num("y", "Y (m)", "0"), Num("z", "Z (m)", "0"), Num("giro", "Giro (radianos)", "0")),
        N("vinheta", "Vinheta (bordas escuras)", CategoriaNo.Acao, v => $"ps2.vinheta({v["forca"]})", Num("forca", "Força (0 desliga)", "0.5")),
        N("brilho", "Brilho da tela", CategoriaNo.Acao, v => $"ps2.brilho({v["valor"]})", Num("valor", "Brilho (-1 a 1)", "0")),
        N("eco", "Rastro da imagem (eco)", CategoriaNo.Acao, v => $"ps2.eco({v["forca"]})", Num("forca", "Força (0 desliga, até 0,5)", "0.3")),
        N("gradacao", "Gradação de cor", CategoriaNo.Acao, v => $"ps2.gradacao({Lua(v["nome"])})", Esc("nome", "Estilo", ["hospital", "frio", "sepia", "nenhuma"], "frio")),
        N("corte", "Corte na tela", CategoriaNo.Acao, v => $"ps2.corte({v["quadros"]})", Int("quadros", "Quadros", 1, 600, 12)),
        N("clarao", "Clarão na tela", CategoriaNo.Acao, v => $"ps2.clarao({v["r"]}, {v["g"]}, {v["b"]}, {v["alfa"]}, {v["quadros"]})",
            Num("r", "Vermelho (0 a 1)", "1"), Num("g", "Verde (0 a 1)", "1"), Num("b", "Azul (0 a 1)", "1"), Num("alfa", "Força (0 a 1)", "0.6"), Int("quadros", "Quadros", 1, 600, 12)),
        N("profundidade", "Profundidade de campo", CategoriaNo.Acao, v => $"ps2.profundidade({v["foco"]}, {v["fim"]})",
            Num("foco", "Nítido até (m)", "4"), Num("fim", "Borrado em (m)", "20")),
        N("profundidade_desligar", "Desligar a profundidade de campo", CategoriaNo.Acao, _ => "ps2.profundidade_desligar()"),
        // DS11 i (20/11/2026): os que tinham ficado de fora do grupo do clima (script.c: L_reflexo, L_decal, L_sombra_luz)
        N("reflexo", "Reflexo do objeto", CategoriaNo.Acao, v => $"ps2.reflexo({v["objeto"]}, {v["forca"]})",
            Int("objeto", "Objeto da IA (1 = o 1º)", 1, 4096, 1), Int("forca", "Força (0 = sem)", 0, 128, 64)),
        N("decal", "Marca colada na superfície (decal)", CategoriaNo.Acao,
            v => $"ps2.decal({v["x"]}, {v["y"]}, {v["z"]}, {v["nx"]}, {v["ny"]}, {v["nz"]}, {v["tamanho"]}, {v["r"]}, {v["g"]}, {v["b"]}, {v["giro"]})",
            Expr("x", "X (m ou expressão)", "0"), Expr("y", "Y (m ou expressão)", "0"), Expr("z", "Z (m ou expressão)", "0"),
            Num("nx", "Normal X", "0"), Num("ny", "Normal Y", "1"), Num("nz", "Normal Z", "0"), Num("tamanho", "Tamanho (m)", "0.3"),
            Num("r", "Vermelho (0 a 1)", "0.5"), Num("g", "Verde (0 a 1)", "0.05"), Num("b", "Azul (0 a 1)", "0.05"), Num("giro", "Giro (radianos)", "0")),
        N("decals_limpar", "Tirar as marcas (decals)", CategoriaNo.Acao, _ => "ps2.decals_limpar()"),
        N("sombra_luz", "Direção da luz das sombras", CategoriaNo.Acao, v => $"ps2.sombra_luz({v["dx"]}, {v["dy"]}, {v["dz"]})",
            Num("dx", "Direção X", "0.3"), Num("dy", "Direção Y", "-1"), Num("dz", "Direção Z", "0.2")),
        N("diario", "Anotar no diário de testes", CategoriaNo.Acao, v => $"ps2.diario({Lua(v["tipo"])}, {v["valor"]})",
            Esc("tipo", "Tipo", ["lento", "morte", "save", "erro"], "erro"), Int("valor", "Valor", 0, 32767, 0)),
        // DS11 k (20/11/2026): o morph, a pausa e o online, funções que a engine já tinha (script.c: L_morph, L_pausa,
        // L_pausa_item, L_online_lobby, L_online_sair, L_online_evento, L_online_item, L_online_item_modelo, L_online_falas)
        N("morph", "Morph do personagem", CategoriaNo.Acao, v => $"ps2.morph({Lua(v["alvo"])}, {v["peso"]})",
            Txt("alvo", "Alvo (o nome do morph do GLB)", "boca_a"), Num("peso", "Peso (0 a 1)", "1")),
        N("pausa", "Start pausa o jogo", CategoriaNo.Acao, v => $"ps2.pausa({Sim(v["estado"])})", Esc("estado", "Pausar", ["sim", "nao"], "sim")),
        N("pausa_item", "Objeto que gira na pausa", CategoriaNo.Acao, v => $"ps2.pausa_item({v["objeto"]})", Int("objeto", "Objeto da IA (1 = o 1º)", 1, 4096, 1)),
        N("pausa_item_tirar", "Tirar o objeto da pausa", CategoriaNo.Acao, _ => "ps2.pausa_item(nil)"),
        N("online_lobby", "Abrir a sala de espera online", CategoriaNo.Acao, _ => "ps2.online_lobby()"),
        N("online_sair", "Sair do online", CategoriaNo.Acao, _ => "ps2.online_sair()"),
        N("online_mandar", "Mandar um evento online", CategoriaNo.Acao, v => $"ps2.online_evento({v["tipo"]}, {v["v1"]}, {v["v2"]}, {v["v3"]}, {v["v4"]})",
            Int("tipo", "Tipo (0 a 255)", 0, 255, 1), Expr("v1", "Valor 1 (número inteiro)", "0"), Expr("v2", "Valor 2", "0"), Expr("v3", "Valor 3", "0"), Expr("v4", "Valor 4", "0")),
        N("online_mostrar_item", "Mostrar um item na sala de espera", CategoriaNo.Acao, v => $"ps2.online_item({v["item"]}, {v["qtd"]})",
            Int("item", "Item (o número do inventário)", 1, 32767, 1), Int("qtd", "Quantidade", 1, 999, 1)),
        N("online_esconder_item", "Esconder o item da sala de espera", CategoriaNo.Acao, _ => "ps2.online_item(nil)"),
        N("online_item_modelo", "Modelo 3D do item online", CategoriaNo.Acao, v => $"ps2.online_item_modelo({v["item"]}, {Lua(v["modelo"])}, {Lua(v["osso"])}, {v["escala"]})",
            Int("item", "Item (o número do inventário)", 1, 32767, 1), Txt("modelo", "Modelo (o nome)", "lanterna"), Txt("osso", "Osso da mão (vazio = flutua ao lado)", "", true), Num("escala", "Escala", "1")),
        N("online_falas", "Vozes da sala de espera", CategoriaNo.Acao, v => $"ps2.online_falas({Lua(v["prefixo"])})", Txt("prefixo", "Prefixo dos sons (o padrão: VOZ/RODA)", "VOZ/RODA")),
        N("online_falas_desligar", "Desligar as vozes da sala de espera", CategoriaNo.Acao, _ => "ps2.online_falas(false)"),
        // DS11 j (20/11/2026): a física (os corpos do ODE, fisica.c) e a água e o mar (agua.c, o bloco AQ), funções que a
        // engine já tinha (script.c: L_corpo, L_corpo_*, L_impacto, L_agua, L_mar, L_mar_jogar, L_boia)
        N("corpo", "Corpo com física", CategoriaNo.Acao,
            v => $"{v["var"]} = ps2.corpo({Lua(v["forma"])}, {v["x"]}, {v["y"]}, {v["z"]}, {(v["forma"] == "capsula" ? $"{{ {v["tamanho"]}, {v["altura"]} }}" : v["tamanho"])}, {v["massa"]})",
            Nome("var", "Guardar o número em (crie a variável antes)", "caixa1"), Esc("forma", "Forma", ["caixa", "esfera", "capsula"], "caixa"),
            Expr("x", "X (m ou expressão)", "0"), Expr("y", "Y (m ou expressão)", "2"), Expr("z", "Z (m ou expressão)", "0"),
            Num("tamanho", "Lado da caixa ou raio (m)", "0.5"), Num("altura", "Altura do meio (só a cápsula, m)", "1"), Num("massa", "Massa", "1")),
        N("corpo_empurrar", "Empurrar o corpo", CategoriaNo.Acao, v => $"ps2.corpo_empurrar({v["id"]}, {v["vx"]}, {v["vy"]}, {v["vz"]})",
            Expr("id", "Corpo (variável)", "caixa1"), Num("vx", "Velocidade X (m/s)", "0"), Num("vy", "Velocidade Y (m/s)", "4"), Num("vz", "Velocidade Z (m/s)", "0")),
        N("corpo_material", "Material do corpo", CategoriaNo.Acao, v => $"ps2.corpo_material({v["id"]}, {v["quique"]}, {v["atrito"]})",
            Expr("id", "Corpo (variável)", "caixa1"), Num("quique", "Quique (0 a 1)", "0.3"), Num("atrito", "Atrito (0 a 1)", "0.6")),
        N("corpo_colocar", "Pôr o corpo no lugar", CategoriaNo.Acao, v => $"ps2.corpo_colocar({v["id"]}, {v["x"]}, {v["y"]}, {v["z"]})",
            Expr("id", "Corpo (variável)", "caixa1"), Expr("x", "X (m ou expressão)", "0"), Expr("y", "Y (m ou expressão)", "2"), Expr("z", "Z (m ou expressão)", "0")),
        N("corpo_apagar", "Tirar o corpo", CategoriaNo.Acao, v => $"ps2.corpo_apagar({v["id"]})", Expr("id", "Corpo (variável)", "caixa1")),
        N("corpos_limpar", "Tirar todos os corpos", CategoriaNo.Acao, _ => "ps2.corpos_limpar()"),
        N("impacto", "Impacto (partículas)", CategoriaNo.Acao, v => $"ps2.impacto({Lua(v["tipo"])}, {v["x"]}, {v["y"]}, {v["z"]}, {v["forca"]})",
            Esc("tipo", "Tipo", ["sangue", "faisca", "poeira", "respingo", "labareda"], "poeira"),
            Expr("x", "X (m ou expressão)", "0"), Expr("y", "Y (m ou expressão)", "0.5"), Expr("z", "Z (m ou expressão)", "0"), Num("forca", "Força", "1")),
        N("agua", "Lago com ondas", CategoriaNo.Acao,
            v => $"ps2.agua({v["x"]}, {v["z"]}, {v["largura"]}, {v["profundidade"]}, {v["nivel"]}, {v["onda"]}, {v["r"]}, {v["g"]}, {v["b"]})",
            Num("x", "Canto X (m)", "-10"), Num("z", "Canto Z (m)", "-10"), Num("largura", "Tamanho em X (m)", "20"), Num("profundidade", "Tamanho em Z (m)", "20"),
            Num("nivel", "Nível da água (m)", "0"), Num("onda", "Altura da onda (m)", "0.1"), Num("r", "Vermelho (0 a 1)", "0.3"), Num("g", "Verde (0 a 1)", "0.5"), Num("b", "Azul (0 a 1)", "0.7")),
        N("agua_desligar", "Tirar a água", CategoriaNo.Acao, _ => "ps2.agua_desligar()"),
        N("mar", "Mar", CategoriaNo.Acao,
            v => $"ps2.mar({v["x"]}, {v["z"]}, {v["largura"]}, {v["profundidade"]}, {v["nivel"]}, {v["cx"]}, {v["cz"]}, {v["r"]}, {v["g"]}, {v["b"]})",
            Num("x", "Canto X (m)", "-60"), Num("z", "Canto Z (m)", "20"), Num("largura", "Tamanho em X (m)", "120"), Num("profundidade", "Tamanho em Z (m)", "60"),
            Num("nivel", "Nível da água (m)", "0"), Num("cx", "Correnteza X (m/s)", "0"), Num("cz", "Correnteza Z (m/s)", "0"),
            Num("r", "Tom vermelho (0 a 1; 1 = as cores do mar)", "1"), Num("g", "Tom verde (0 a 1)", "1"), Num("b", "Tom azul (0 a 1)", "1")),
        N("mar_jogar", "Anel na água (algo caiu)", CategoriaNo.Acao, v => $"ps2.mar_jogar({v["x"]}, {v["z"]}, {v["forca"]})",
            Expr("x", "X (m ou expressão)", "0"), Expr("z", "Z (m ou expressão)", "0"), Int("forca", "Força", 1, 32767, 1500)),
        N("boia", "Bloco que boia no mar", CategoriaNo.Acao, v => $"ps2.boia({v["x"]}, {v["y"]}, {v["z"]}, {v["lado"]}, {v["densidade"]})",
            Num("x", "X (m)", "0"), Num("y", "Y (m)", "0"), Num("z", "Z (m)", "10"), Num("lado", "Lado (m)", "1"), Num("densidade", "Quanto fica embaixo (0 a 1)", "0.4")),
        N("boias_limpar", "Tirar as boias", CategoriaNo.Acao, _ => "ps2.boias_limpar()"),
        // DS11 h (20/11/2026): o terror e o combate, também funções que a engine já tinha (script.c: L_susto, L_tensao,
        // L_folego, L_envenenar, L_nota, L_visao_paredes, L_ouvir, L_mirar, L_hitbox, L_dano, L_acertar, L_entidade_ik)
        N("susto_entrar", "Susto ao entrar na sala", CategoriaNo.Acao,
            v => $"ps2.susto({{ sala = {Lua(v["sala"])}, entrar = {v["entrar"]}, som = {v["som"]}, clarao = {Sim(v["clarao"])}, tremor = {v["tremor"]}, vibrar = {Sim(v["vibrar"])}, marca = {v["marca"]} }})",
            Txt("sala", "Sala", "porao"), Num("entrar", "Depois de entrar (s)", "1.5"), Int("som", "Som (-1 = sem)", -1, 255, -1),
            Esc("clarao", "Clarão", ["sim", "nao"], "sim"), Num("tremor", "Tremor (0 a 1)", "0.6"), Esc("vibrar", "Vibrar", ["sim", "nao"], "sim"),
            Int("marca", "Marca (uma vez no jogo; 0 = sempre)", 0, 32767, 0)),
        N("susto_area", "Susto ao pisar na área", CategoriaNo.Acao,
            v => $"ps2.susto({{ sala = {Lua(v["sala"])}, area = {{ {v["x0"]}, {v["z0"]}, {v["x1"]}, {v["z1"]} }}, som = {v["som"]}, clarao = {Sim(v["clarao"])}, tremor = {v["tremor"]}, vibrar = {Sim(v["vibrar"])}, marca = {v["marca"]} }})",
            Txt("sala", "Sala", "porao"), Num("x0", "Área: X0 (m)", "-1"), Num("z0", "Área: Z0 (m)", "-1"), Num("x1", "Área: X1 (m)", "1"), Num("z1", "Área: Z1 (m)", "1"),
            Int("som", "Som (-1 = sem)", -1, 255, -1), Esc("clarao", "Clarão", ["sim", "nao"], "sim"), Num("tremor", "Tremor (0 a 1)", "0.6"),
            Esc("vibrar", "Vibrar", ["sim", "nao"], "sim"), Int("marca", "Marca (uma vez no jogo; 0 = sempre)", 0, 32767, 0)),
        N("sustos_limpar", "Tirar os sustos", CategoriaNo.Acao, _ => "ps2.sustos_limpar()"),
        N("tensao", "Música de combate perto do inimigo", CategoriaNo.Acao, v => $"ps2.tensao({v["metros"]})", Num("metros", "Distância (m; 0 desliga)", "8")),
        N("folego", "Fôlego da corrida", CategoriaNo.Acao, v => $"ps2.folego({v["segundos"]})", Num("segundos", "Corrida cheia dura (s; 0 = sem fôlego)", "5")),
        N("envenenar", "Envenenar o jogador", CategoriaNo.Acao, v => $"ps2.envenenar({v["dano"]}, {v["segundos"]})", Num("dano", "Dano por segundo", "2"), Num("segundos", "Segundos", "10")),
        N("curar", "Curar o veneno", CategoriaNo.Acao, _ => "ps2.curar()"),
        N("nota", "Achar uma nota (caderno)", CategoriaNo.Acao, v => $"ps2.nota({v["n"]}, {Lua(v["titulo"])}, {Lua(v["texto"])})",
            Int("n", "Número da nota", 1, 32767, 1), Txt("titulo", "Título", "Bilhete"), Txt("texto", "Texto", "...")),
        N("visao_paredes", "Paredes tapam a visão dos inimigos", CategoriaNo.Acao, v => $"ps2.visao_paredes({Sim(v["estado"])})", Esc("estado", "Tapam", ["sim", "nao"], "sim")),
        N("ouvir", "Barulho que os inimigos ouvem", CategoriaNo.Acao, v => $"ps2.ouvir({v["x"]}, {v["z"]}, {v["raio"]})", Num("x", "X (m)", "0"), Num("z", "Z (m)", "0"), Num("raio", "Raio (m)", "10")),
        N("mirar", "Mira que trava o corpo", CategoriaNo.Acao, v => $"ps2.mirar({Sim(v["estado"])})", Esc("estado", "Ligar", ["sim", "nao"], "sim")),
        N("hitbox", "Ponto de acerto da entidade", CategoriaNo.Acao,
            v => $"ps2.hitbox({v["n"]}, {Lua(v["nome"])}, {v["dx"]}, {v["dy"]}, {v["dz"]}, {v["raio"]}, {v["mult"]})",
            Expr("n", "Entidade (número ou variável)", "1"), Txt("nome", "Nome", "corpo"), Num("dx", "X do centro (m)", "0"), Num("dy", "Y do centro (m)", "0.5"),
            Num("dz", "Z do centro (m)", "0"), Num("raio", "Raio (m)", "0.6"), Num("mult", "Dano vezes", "1")),
        N("dano", "Dano na entidade", CategoriaNo.Acao, v => $"ps2.dano({v["n"]}, {v["dano"]})", Expr("n", "Entidade (número ou variável)", "1"), Int("dano", "Dano", 1, 99999, 10)),
        N("acertar", "Golpe do jogador numa área", CategoriaNo.Acao, v => $"ps2.acertar({v["x"]}, {v["y"]}, {v["z"]}, {v["raio"]}, {v["dano"]})",
            Expr("x", "X (m ou expressão)", "0"), Expr("y", "Y (m ou expressão)", "0.8"), Expr("z", "Z (m ou expressão)", "0"), Num("raio", "Raio (m)", "1.5"), Int("dano", "Dano", 1, 99999, 10)),
        N("entidade_ik", "Pés no chão da entidade (IK)", CategoriaNo.Acao, v => $"ps2.entidade_ik({v["n"]}, {Sim(v["estado"])})",
            Expr("n", "Entidade (número ou variável)", "1"), Esc("estado", "Ligar", ["sim", "nao"], "sim")),
        Livre("-- texto livre"),
        LivreFora("-- texto livre", Esc("lugar", "Lugar no arquivo", [LugarAntes, LugarDepois], LugarAntes)),
    ];

    /// <summary>Os nós do alvo, na ordem da paleta.</summary>
    public static IReadOnlyList<TipoNo> Tipos(AlvoGrafo alvo) => alvo switch
    {
        AlvoGrafo.Ps1Eventos => Ps1Eventos,
        AlvoGrafo.Ps1Ia => Ps1Ia,
        _ => Ps2Lua,
    };

    public static TipoNo? Tipo(AlvoGrafo alvo, string id) => Tipos(alvo).FirstOrDefault(t => t.Id == id);

    /// <summary>A escolha "sim"/"nao" de um nó como o booleano do Lua (DS11 h).</summary>
    private static string Sim(string escolha) => escolha == "sim" ? "true" : "false";

    /// <summary>Um texto do Lua entre aspas (barra, aspas e quebras de linha escapadas).</summary>
    public static string Lua(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            sb.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        }
        return sb.Append('"').ToString();
    }
}

/// <summary>Transforma o grafo no texto da linguagem do alvo (a ordem é sempre a mesma: a da lista de nós).</summary>
internal static class GeradorNos
{
    private static readonly Regex NomeOk = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> PalavrasLua = new(StringComparer.Ordinal)
    {
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not",
        "or", "repeat", "return", "then", "true", "until", "while", "ps2", "n", "nome", "evento", "valor",
        // os argumentos das funções do online (DS11 k): uma variável com o mesmo nome taparia o argumento
        "semente", "meu_id", "lider", "quem", "tipo", "v1", "v2", "v3", "v4", "item", "qtd", "frase", "texto_frase",
    };

    /// <summary>As funções do Lua de cada grupo (a assinatura que a engine chama) e a ordem em que aparecem no texto.</summary>
    internal static readonly (string Grupo, string Assinatura)[] FuncoesLua =
    [
        ("iniciar", "function iniciar()"),
        ("quadro", "function quadro(n)"),
        ("entrar_sala", "function entrar_sala(nome)"),
        ("entidade_evento", "function entidade_evento(n, evento, valor)"),
        ("dialogo_fim", "function dialogo_fim(n)"),
        // DS11 k (20/11/2026): o que a engine chama no online (script.c: Script_OnlineComecar, Script_OnlineEvento,
        // Script_OnlineItem, Script_OnlineLider, Script_OnlineFrase), com os argumentos na mesma ordem
        ("online_comecar", "function online_comecar(semente, meu_id, lider)"),
        ("online_evento", "function online_evento(quem, tipo, v1, v2, v3, v4)"),
        ("online_item", "function online_item(quem, item, qtd)"),
        ("online_lider", "function online_lider(lider)"),
        ("online_frase", "function online_frase(quem, frase, texto_frase)"),
    ];

    public static TextoGerado Gerar(GrafoScript g)
    {
        var erros = new List<string>();
        var avisos = new List<string>();
        var tipos = new Dictionary<string, TipoNo>(StringComparer.Ordinal);
        var valores = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var sufixos = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (NoGrafo n in g.Nos)
        {
            if (!ids.Add(n.Id))
            {
                erros.Add($"o nó {n.Id} aparece duas vezes");
                continue;
            }
            TipoNo? t = CatalogoNos.Tipo(g.Alvo, n.Tipo);
            if (t == null)
            {
                erros.Add($"o nó {n.Id}: o tipo \"{n.Tipo}\" não existe para {Nome(g.Alvo)}");
                continue;
            }
            tipos[n.Id] = t;
            valores[n.Id] = Conferir(n, t, g.Alvo, erros);
            // o comentário no fim da linha que a leitura do texto (DT-210) guardou no nó
            if (n.Valores.TryGetValue(CatalogoNos.ChaveComentario, out string? cm) && cm.Length > 0)
            {
                if (!ComentarioOk(g.Alvo, cm)) erros.Add($"o nó {n.Id}: o comentário do fim da linha não é um comentário de uma linha (veio \"{cm}\")");
                else sufixos[n.Id] = cm;
            }
        }
        // as ligações: de um nó que existe, por uma saída que ele tem, para um nó que recebe; uma por saída e uma por entrada
        var saida = new Dictionary<(string, string), string>();
        var entradas = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (LigacaoGrafo l in g.Ligacoes)
        {
            if (!tipos.TryGetValue(l.De, out TipoNo? ta) || !tipos.TryGetValue(l.Para, out TipoNo? tb))
            {
                erros.Add($"uma ligação {l.De} → {l.Para} aponta para um nó que não existe");
                continue;
            }
            if (!GrafoScript.SaidasDe(ta.Categoria).Contains(l.Saida)) erros.Add($"o nó {l.De} ({ta.Rotulo}) não tem a saída \"{l.Saida}\"");
            else if (!GrafoScript.TemEntrada(tb.Categoria)) erros.Add($"o nó {l.Para} ({tb.Rotulo}) não recebe ligação");
            else if (!saida.TryAdd((l.De, l.Saida), l.Para)) erros.Add($"a saída \"{l.Saida}\" do nó {l.De} está ligada duas vezes");
            entradas[l.Para] = entradas.GetValueOrDefault(l.Para) + 1;
        }
        foreach (var (id, n) in entradas.Where(e => e.Value > 1)) erros.Add($"o nó {id} recebe {n} ligações (só uma)");
        if (erros.Count > 0) return new TextoGerado("", erros, avisos);

        var usados = new HashSet<string>(StringComparer.Ordinal);
        string Lin(string id) => tipos[id].Linha(valores[id]) + sufixos.GetValueOrDefault(id, "");
        string? Prox(string id, string s) => saida.TryGetValue((id, s), out string? p) ? p : null;

        // a corrente de nós a partir de um (até o fim), com o recuo; o laço é recusado pelo Ligar, mas um JSON à mão pode ter
        void Corrente(StringBuilder sb, string? id, int recuo, HashSet<string> caminho)
        {
            while (id != null)
            {
                if (!caminho.Add(id))
                {
                    erros.Add($"o nó {id} está num laço (a corrente volta para ele)");
                    return;
                }
                usados.Add(id);
                TipoNo t = tipos[id];
                string pad = new(' ', recuo * 2);
                // o texto livre vai como está (com o recuo que já tem): o mesmo texto lido volta igual
                if (t.Id == CatalogoNos.IdLivre) sb.Append(t.Linha(valores[id])).Append('\n');
                else sb.Append(pad).Append(Lin(id)).Append('\n');
                if (t.Categoria == CategoriaNo.Condicao)
                {
                    Corrente(sb, Prox(id, GrafoScript.Sim), recuo + 1, caminho);
                    if (Prox(id, GrafoScript.Nao) is { } nao)
                    {
                        sb.Append(pad).Append(g.Alvo == AlvoGrafo.Ps2Lua ? "else" : "senao").Append('\n');
                        Corrente(sb, nao, recuo + 1, caminho);
                    }
                    sb.Append(pad).Append(g.Alvo == AlvoGrafo.Ps2Lua ? "end" : "fim").Append('\n');
                }
                id = Prox(id, GrafoScript.Seguinte);
            }
        }

        var texto = new StringBuilder();
        texto.Append(Cabecalho(g.Alvo)).Append('\n');
        List<NoGrafo> eventos = g.Nos.Where(n => tipos.TryGetValue(n.Id, out TipoNo? t) && t.Categoria == CategoriaNo.Evento).ToList();
        List<NoGrafo> vars = g.Nos.Where(n => tipos.TryGetValue(n.Id, out TipoNo? t) && t.Categoria == CategoriaNo.Variavel && t.Id != CatalogoNos.IdLivreFora).ToList();
        // o texto livre de fora dos eventos (DT-210) e, nos do PS1, os eventos com ele na ordem da lista
        bool Fora(NoGrafo n) => tipos.TryGetValue(n.Id, out TipoNo? t) && t.Id == CatalogoNos.IdLivreFora;
        List<NoGrafo> topo = g.Nos.Where(n => Fora(n) || (tipos.TryGetValue(n.Id, out TipoNo? t) && t.Categoria == CategoriaNo.Evento)).ToList();
        void Bloco(NoGrafo e)
        {
            texto.Append('\n').Append(Lin(e.Id)).Append('\n');
            usados.Add(e.Id);
            if (!Fora(e)) Corrente(texto, Prox(e.Id, GrafoScript.Seguinte), 1, new HashSet<string>(StringComparer.Ordinal));
        }
        switch (g.Alvo)
        {
            case AlvoGrafo.Ps1Eventos:
                // FR3: as áreas (a declaração "area", fora dos "quando") vão no começo, na ordem da lista
                foreach (NoGrafo v in vars)
                {
                    texto.Append(Lin(v.Id)).Append('\n');
                    usados.Add(v.Id);
                }
                foreach (NoGrafo e in topo) Bloco(e);
                break;
            case AlvoGrafo.Ps1Ia:
            {
                string nome = g.Nome.Replace("\"", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
                if (nome.Length == 0) erros.Add("a IA precisa do nome do personagem");
                texto.Append("personagem \"").Append(nome).Append("\"\n");
                foreach (NoGrafo v in vars)
                {
                    texto.Append(Lin(v.Id)).Append('\n');
                    usados.Add(v.Id);
                }
                // um estado escrito à mão pode estar num texto livre (o compilador confere)
                if (eventos.Count == 0 && !topo.Any(Fora)) erros.Add("a IA precisa de pelo menos um estado");
                var estados = new HashSet<string>(StringComparer.Ordinal);
                foreach (NoGrafo e in topo)
                {
                    if (!Fora(e) && !estados.Add(valores[e.Id]["nome"])) erros.Add($"o estado \"{valores[e.Id]["nome"]}\" aparece duas vezes");
                    Bloco(e);
                }
                break;
            }
            default:
            {
                // as variáveis e o texto livre de "antes" na ordem da lista; o de "depois" vai depois das funções
                foreach (NoGrafo v in g.Nos.Where(n => vars.Contains(n) || (Fora(n) && valores[n.Id]["lugar"] != CatalogoNos.LugarDepois)))
                {
                    texto.Append(Lin(v.Id)).Append('\n');
                    usados.Add(v.Id);
                }
                foreach (var (grupo, assinatura) in FuncoesLua)
                {
                    List<NoGrafo> doGrupo = eventos.Where(e => tipos[e.Id].Grupo == grupo).ToList();
                    if (doGrupo.Count == 0) continue;
                    texto.Append('\n').Append(assinatura).Append('\n');
                    foreach (NoGrafo e in doGrupo)
                    {
                        usados.Add(e.Id);
                        string abre = tipos[e.Id].Linha(valores[e.Id]);
                        if (abre.Length == 0)
                        {
                            Corrente(texto, Prox(e.Id, GrafoScript.Seguinte), 1, new HashSet<string>(StringComparer.Ordinal));
                            continue;
                        }
                        texto.Append("  ").Append(Lin(e.Id)).Append('\n');
                        Corrente(texto, Prox(e.Id, GrafoScript.Seguinte), 2, new HashSet<string>(StringComparer.Ordinal));
                        texto.Append("  end\n");
                    }
                    texto.Append("end\n");
                }
                foreach (NoGrafo v in g.Nos.Where(n => Fora(n) && valores[n.Id]["lugar"] == CatalogoNos.LugarDepois))
                {
                    texto.Append('\n').Append(Lin(v.Id)).Append('\n');
                    usados.Add(v.Id);
                }
                break;
            }
        }
        foreach (NoGrafo n in g.Nos.Where(n => tipos.ContainsKey(n.Id) && !usados.Contains(n.Id)))
            avisos.Add($"o nó {n.Id} ({tipos[n.Id].Rotulo}) não está ligado a nenhum evento: fica de fora do texto");
        return erros.Count > 0 ? new TextoGerado("", erros, avisos) : new TextoGerado(texto.ToString(), erros, avisos);
    }

    /// <summary>Um comentário de uma linha só (o "# ..." do PS1 ou o "-- ..." do Lua, sem o --[[ de várias linhas).</summary>
    internal static bool ComentarioOk(AlvoGrafo a, string s)
    {
        if (s.Contains('\n', StringComparison.Ordinal) || s.Contains('\r', StringComparison.Ordinal)) return false;
        string t = s.TrimStart();
        return a == AlvoGrafo.Ps2Lua ? t.StartsWith("--", StringComparison.Ordinal) && !Regex.IsMatch(t, @"^--\[=*\[") : t.StartsWith('#');
    }

    /// <summary>A 1ª linha do texto gerado (um comentário; a leitura do texto, DT-210, pula ela).</summary>
    internal static string Cabecalho(AlvoGrafo a) =>
        (a == AlvoGrafo.Ps2Lua ? "--" : "#") + " Gerado pelo editor de nós do Studio (o grafo é o " + NomeDoGrafo(a) + "). Pode editar à mão: o editor avisa que o texto mudou.";

    private static string Nome(AlvoGrafo a) => a switch
    {
        AlvoGrafo.Ps1Eventos => "os eventos do PS1",
        AlvoGrafo.Ps1Ia => "a IA do PS1",
        _ => "o Lua do PS2",
    };

    private static string NomeDoGrafo(AlvoGrafo a) => a switch
    {
        AlvoGrafo.Ps1Eventos => "eventos.nos.json",
        AlvoGrafo.Ps1Ia => "ia/<nome>.nos.json",
        _ => "scripts/jogo.nos.json",
    };

    /// <summary>Os valores do nó conferidos e escritos sempre do mesmo jeito (o que falta vira o padrão).</summary>
    internal static Dictionary<string, string> Conferir(NoGrafo n, TipoNo t, AlvoGrafo alvo, List<string> erros)
    {
        var r = new Dictionary<string, string>(StringComparer.Ordinal);
        var ci = CultureInfo.InvariantCulture;
        foreach (ValorNo v in t.Valores)
        {
            string bruto = (n.Valores.TryGetValue(v.Chave, out string? s) ? s : v.Padrao) ?? "";
            string q = $"o nó {n.Id} ({t.Rotulo}), {v.Rotulo}";
            switch (v.Tipo)
            {
                case TipoValor.Inteiro:
                    if (v.Opcional && bruto.Trim().Length == 0)
                    {
                        r[v.Chave] = ""; // o número que pode faltar (a sala dos comandos de objeto e de luz: vazio = a atual)
                        break;
                    }
                    if (!int.TryParse(bruto.Trim(), NumberStyles.Integer, ci, out int i) || i < v.Min || i > v.Max)
                    {
                        erros.Add($"{q}: um número inteiro de {v.Min} a {v.Max} (veio \"{bruto}\")");
                        i = v.Min;
                    }
                    r[v.Chave] = i.ToString(ci);
                    break;
                case TipoValor.Numero:
                    if (!double.TryParse(bruto.Trim().Replace(',', '.'), NumberStyles.Float, ci, out double d) || !double.IsFinite(d) || Math.Abs(d) > 100000)
                    {
                        erros.Add($"{q}: um número (veio \"{bruto}\")");
                        d = 0;
                    }
                    r[v.Chave] = d.ToString("0.####", ci);
                    break;
                case TipoValor.Escolha:
                    if (v.Opcoes == null || !v.Opcoes.Contains(bruto))
                    {
                        erros.Add($"{q}: escolha uma de {string.Join(", ", v.Opcoes ?? [])} (veio \"{bruto}\")");
                        bruto = v.Padrao;
                    }
                    r[v.Chave] = bruto;
                    break;
                case TipoValor.Nome:
                {
                    string nome = bruto.Trim();
                    if (!NomeOk.IsMatch(nome)) erros.Add($"{q}: um nome com letras sem acento, números e _ (veio \"{bruto}\")");
                    else if (alvo == AlvoGrafo.Ps2Lua && PalavrasLua.Contains(nome)) erros.Add($"{q}: \"{nome}\" é uma palavra reservada do Lua ou da engine");
                    r[v.Chave] = alvo == AlvoGrafo.Ps1Eventos ? nome.ToUpperInvariant() : nome;
                    break;
                }
                case TipoValor.Expressao:
                {
                    string e = bruto.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
                    if (e.Length == 0) erros.Add($"{q}: a expressão está vazia");
                    if (alvo == AlvoGrafo.Ps2Lua && (e.Contains("--", StringComparison.Ordinal) || e.Contains("[[", StringComparison.Ordinal)))
                        erros.Add($"{q}: a expressão não pode ter comentário (--) nem texto longo ([[)");
                    if (alvo != AlvoGrafo.Ps2Lua && e.Contains('#', StringComparison.Ordinal)) erros.Add($"{q}: a expressão não pode ter # (começa comentário)");
                    r[v.Chave] = e;
                    break;
                }
                case TipoValor.Bruto:
                {
                    // vai como está; só as linhas em branco do começo e do fim saem (a leitura do texto não as guarda)
                    string[] ls = bruto.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
                    int a = 0, b = ls.Length;
                    while (a < b && ls[a].Trim().Length == 0) a++;
                    while (b > a && ls[b - 1].Trim().Length == 0) b--;
                    string tx = string.Join("\n", ls[a..b]);
                    if (tx.Length == 0 && !v.Opcional) erros.Add($"{q}: o texto está vazio");
                    r[v.Chave] = tx;
                    break;
                }
                default:
                {
                    string tx = bruto.Replace("\r", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
                    // no PS1 o texto vai entre aspas e o # começa comentário fora delas: as aspas saem
                    if (alvo != AlvoGrafo.Ps2Lua) tx = tx.Replace("\"", "'", StringComparison.Ordinal).Trim();
                    if (tx.Length == 0 && !v.Opcional) erros.Add($"{q}: o texto está vazio");
                    r[v.Chave] = tx;
                    break;
                }
            }
        }
        return r;
    }
}

/// <summary>O grafo e o texto no disco: gerar, conferir no compilador do PS1 e gravar os dois.</summary>
public static class ArquivoNos
{
    /// <summary>Os erros do compilador da engine para o texto (PS1: o ScriptCompiler ou o AiCompiler). O Lua do PS2 é
    /// conferido fora (o validar.lua no Lua do PC): aqui volta vazio.</summary>
    public static List<string> Compilar(AlvoGrafo alvo, string texto) => alvo switch
    {
        AlvoGrafo.Ps1Eventos => ScriptCompiler.Compile(texto).Errors,
        AlvoGrafo.Ps1Ia => AiCompiler.Compile(texto).Errors,
        _ => [],
    };

    /// <summary>
    /// Gera o texto do grafo, confere no compilador e, sem erro, grava o texto ao lado do grafo e o grafo (com o hash
    /// do texto novo). Com erro, nada é gravado.
    /// </summary>
    public static TextoGerado GerarEGravar(GrafoScript g, string caminhoGrafo)
    {
        TextoGerado r = g.Gerar();
        if (!r.Ok) return r;
        List<string> comp = Compilar(g.Alvo, r.Texto);
        if (comp.Count > 0) return new TextoGerado("", comp.Select(e => "compilador: " + e).ToList(), r.Avisos);
        string texto = GrafoScript.ArquivoDoTexto(caminhoGrafo, g.Alvo);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(texto))!);
        File.WriteAllText(texto, r.Texto, new UTF8Encoding(false));
        g.TextoHash = GrafoScript.Hash(r.Texto);
        g.Salvar(caminhoGrafo);
        return r;
    }

    /// <summary>
    /// Lê o texto de volta para os nós (DT-210, <see cref="LeitorNos"/>) e grava o grafo no lugar do antigo, com o hash
    /// desse texto (o editor deixa de avisar que foi mudado à mão). O arquivo de texto não muda. Com erro, nada é gravado.
    /// </summary>
    public static LeituraTexto LerEGravar(AlvoGrafo alvo, string texto, string caminhoGrafo, string personagem = "")
    {
        LeituraTexto r = LeitorNos.Ler(alvo, texto, personagem);
        if (!r.Ok) return r;
        r.Grafo.TextoHash = GrafoScript.Hash(texto);
        r.Grafo.Salvar(caminhoGrafo);
        return r;
    }
}
