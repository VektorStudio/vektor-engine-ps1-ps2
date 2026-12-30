using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.World;

/// <summary>Um texto do jogo: o português (como está nos dados) e o inglês ("" = ainda não traduzido).</summary>
public sealed class TextoTraduzido
{
    public string Pt { get; set; } = "";
    public string En { get; set; } = "";
}

/// <summary>O arquivo de tradução do projeto (<c>traducao_en.json</c>): os textos na ordem em que aparecem nos dados.</summary>
public sealed class ArquivoTraducao
{
    public int Versao { get; set; } = 1;
    public List<TextoTraduzido> Textos { get; set; } = [];
}

/// <summary>
/// E3 (27/10): os idiomas do PS1. O jogo é escrito em português; com o <c>traducao_en.json</c> no projeto, o build
/// junta os textos que o jogo mostra (dos dados gerados: o roteiro, as salas, os scripts, as cenas, o menu, os créditos
/// e as músicas), acrescenta no arquivo os que faltam (com o inglês vazio) e gera <c>src/lang_data.c</c>: a tabela do
/// hash de cada texto em português (FNV-1a de 32 bits, o mesmo do lang.c) para o inglês. Os textos da própria engine
/// (as Opções, a troca de botões) já vêm traduzidos. Sem o arquivo, a tabela fica vazia e o jogo nem mostra o item
/// IDIOMA. A tradução que falta, o <c>ps1cli idioma traduzir</c> pede à IA de texto local.
/// </summary>
public static class Idiomas
{
    public const string Arquivo = "traducao_en.json";

    /// <summary>Os dados gerados que têm o que o jogo mostra (na ordem: o contexto da tradução segue a do jogo).</summary>
    public static readonly string[] Fontes =
        ["game_flow_data.c", "title_menu_data.c", "world_rooms_data.c", "scripts_data.c", "cutscene_data.c", "credits_data.c", "music_data.c"];

    /// <summary>Os textos da engine (main.c, options.c, input_map.c) com o inglês pronto.</summary>
    public static readonly IReadOnlyDictionary<string, string> DaEngine = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["OPCOES"] = "OPTIONS", ["BOTOES"] = "BUTTONS", ["VOLTAR"] = "BACK", ["IDIOMA"] = "LANGUAGE",
        ["BRILHO"] = "BRIGHTNESS", ["MUSICA"] = "MUSIC", ["EFEITOS"] = "EFFECTS", ["SOM"] = "SOUND", ["DIFICULDADE"] = "DIFFICULTY",
        ["TEXTO"] = "TEXT SPEED", ["MIRA AUTOMATICA"] = "AUTO AIM", ["CARTAO DE MEMORIA"] = "MEMORY CARD", ["RESOLUCAO"] = "RESOLUTION",
        ["FACIL"] = "EASY", ["NORMAL"] = "NORMAL", ["DIFICIL"] = "HARD", ["LENTO"] = "SLOW", ["RAPIDO"] = "FAST", ["NA HORA"] = "INSTANT",
        ["MONO"] = "MONO", ["ESTEREO"] = "STEREO", ["LIGADA"] = "ON", ["DESLIGADA"] = "OFF",
        ["CORRER"] = "RUN", ["MIRAR"] = "AIM", ["ATIRAR"] = "SHOOT", ["EXAMINAR"] = "EXAMINE", ["LANTERNA"] = "FLASHLIGHT", ["PULAR"] = "JUMP",
        ["PADRAO DO JOGO"] = "GAME DEFAULT", ["APERTE O BOTAO NOVO"] = "PRESS THE NEW BUTTON",
        ["[X] trocar [TRIANGULO] voltar"] = "[X] change [TRIANGLE] back", ["[CIMA/BAIXO] item [ESQ/DIR] muda"] = "[UP/DOWN] item [LEFT/RIGHT] change",
        ["[X] ok [TRIANGULO] voltar"] = "[X] ok [TRIANGLE] back", ["sem save: valem ate desligar"] = "no save: kept until power off",
        ["VIBRACAO"] = "VIBRATION", ["CADERNO"] = "NOTEBOOK", ["SALAS"] = "ROOMS", ["NOTAS LIDAS"] = "NOTES READ", ["FOLHEAR"] = "PAGE",
        ["FECHAR"] = "CLOSE", ["ESCONDER"] = "HIDE", ["NAO DA TEMPO: ELE ESTA VENDO"] = "NO TIME: IT CAN SEE YOU",
        ["MAPA"] = "MAP", ["CONTROLE DESCONECTADO"] = "CONTROLLER DISCONNECTED", ["CONECTE O CONTROLE NA PORTA 1"] = "CONNECT THE CONTROLLER TO PORT 1",
        ["TAMPA DO CD ABERTA"] = "DISC COVER OPEN", ["FECHE A TAMPA DO CONSOLE"] = "CLOSE THE CONSOLE'S DISC COVER", // P33
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>O FNV-1a de 32 bits dos bytes UTF-8 (o Lang_Hash do lang.c).</summary>
    public static uint Hash(string s)
    {
        uint h = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(s)) h = (h ^ b) * 16777619;
        return h;
    }

    public static ArquivoTraducao? Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return null;
        return JsonSerializer.Deserialize<ArquivoTraducao>(File.ReadAllText(p), Json) ?? new ArquivoTraducao();
    }

    public static void Gravar(string projectDir, ArquivoTraducao a) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(a, Json) + "\n");

    private static readonly Regex Literal = new("\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
    private static readonly Regex SoId = new("^[A-Z0-9_]{1,12}$", RegexOptions.Compiled);

    /// <summary>Os textos que o jogo mostra, na ordem dos dados gerados (sem repetir; sem caminhos e sem os ids curtos).</summary>
    public static List<string> Coletar(string projectDir)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var lista = new List<string>();
        foreach (string nome in Fontes)
        {
            string p = Path.Combine(projectDir, "src", nome);
            if (!File.Exists(p)) continue;
            bool menu = nome == "title_menu_data.c";
            foreach (string linha in File.ReadAllLines(p))
            {
                string l = linha.TrimStart();
                if (l.StartsWith('#') ||l.StartsWith("//", StringComparison.Ordinal) || l.StartsWith("/*", StringComparison.Ordinal)) continue;
                foreach (Match m in Literal.Matches(linha))
                {
                    string s = Desescapar(m.Groups[1].Value);
                    if (s.Trim().Length < 2 || s.Contains('\\') || s.Contains(";1", StringComparison.Ordinal) || !s.Any(char.IsLetter) || Caminho.IsMatch(s)) continue;
                    if (!menu && SoId.IsMatch(s)) continue; /* os ids (sons, objetos): o jogo não mostra */
                    if (vistos.Add(s)) lista.Add(s);
                }
            }
        }
        return lista;
    }

    /// <summary>O literal do C de volta ao texto: as letras com acento vêm em octal (os bytes UTF-8, o CText.Literal).</summary>
    private static string Desescapar(string s)
    {
        var bytes = new List<byte>();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length)
            {
                bytes.AddRange(Encoding.UTF8.GetBytes(s[i].ToString()));
                continue;
            }
            char c = s[++i];
            if (c is >= '0' and <= '7')
            {
                int v = 0, n = 0;
                while (n < 3 && i < s.Length && s[i] is >= '0' and <= '7')
                {
                    v = v * 8 + (s[i] - '0');
                    i++;
                    n++;
                }
                i--;
                bytes.Add((byte)v);
                continue;
            }
            bytes.Add((byte)(c switch { 'n' => '\n', 't' => '\t', _ => c }));
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static readonly Regex Caminho = new(@"^[\w./-]+\.[A-Za-z0-9]{2,4}$", RegexOptions.Compiled);

    /// <summary>
    /// O passo do build: sem o <c>traducao_en.json</c>, a tabela vazia; com ele, os textos novos entram no arquivo (o
    /// inglês vazio) e a tabela sai com os traduzidos e os da engine. Devolve a linha do log.
    /// </summary>
    public static string Gerar(string projectDir, List<string> problemas)
    {
        ArquivoTraducao? a = Ler(projectDir);
        var tabela = new SortedDictionary<uint, (string Pt, string En)>();
        string resumo;
        if (a == null)
        {
            resumo = $"Idiomas: só português (sem o {Arquivo}).";
        }
        else
        {
            var tem = new HashSet<string>(a.Textos.Select(t => t.Pt), StringComparer.Ordinal);
            int novos = 0;
            foreach (string s in Coletar(projectDir).Where(s => !tem.Contains(s) && !DaEngine.ContainsKey(s)))
            {
                a.Textos.Add(new TextoTraduzido { Pt = s });
                novos++;
            }
            if (novos > 0) Gravar(projectDir, a);
            foreach (var (pt, en) in DaEngine) tabela[Hash(pt)] = (pt, en);
            foreach (TextoTraduzido t in a.Textos.Where(t => t.En.Trim().Length > 0))
            {
                uint h = Hash(t.Pt);
                if (tabela.TryGetValue(h, out var outro) && outro.Pt != t.Pt)
                {
                    problemas.Add($"Idiomas: os textos \"{outro.Pt}\" e \"{t.Pt}\" têm o mesmo hash (troque um deles).");
                    continue;
                }
                tabela[h] = (t.Pt, t.En);
            }
            int faltam = a.Textos.Count(t => t.En.Trim().Length == 0);
            resumo = string.Create(CultureInfo.InvariantCulture,
                $"Idiomas: inglês com {tabela.Count} textos ({DaEngine.Count} da engine); {faltam} do jogo sem tradução ({novos} novos no {Arquivo}; ps1cli idioma traduzir pede à IA).");
        }
        var sb = new StringBuilder();
        sb.Append("/* Gerado pelo build (Idiomas, E3) a partir do traducao_en.json. Não edite à mão. */\n#include \"lang.h\"\n\n");
        if (tabela.Count == 0)
        {
            sb.Append("const LangEntry g_LangEn[1] = { { 0, \"\" } };\nconst uint32_t g_LangEnCount = 0;\n");
        }
        else
        {
            sb.Append(CultureInfo.InvariantCulture, $"const LangEntry g_LangEn[{tabela.Count}] = {{\n");
            foreach (var (h, (_, en)) in tabela)
                sb.Append(CultureInfo.InvariantCulture, $"    {{ 0x{h:X8}u, \"{CText.Literal(GameFlowDef.ForBiosFont(en))}\" }},\n");
            sb.Append(CultureInfo.InvariantCulture, $"}};\nconst uint32_t g_LangEnCount = {tabela.Count};\n");
        }
        string saida = Path.Combine(projectDir, "src", "lang_data.c");
        string texto = sb.ToString();
        if (!File.Exists(saida) || File.ReadAllText(saida) != texto) File.WriteAllText(saida, texto);
        return resumo;
    }
}
