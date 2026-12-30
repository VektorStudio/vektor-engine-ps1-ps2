using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um idioma do jogo do PS2: o nome que o jogador vê e os pares (o texto em português → o traduzido).</summary>
public sealed class Ps2Idioma
{
    public string Nome { get; set; } = "";
    public Dictionary<string, string> Textos { get; set; } = [];
}

/// <summary>O <c>idiomas.json</c> do projeto.</summary>
public sealed class Ps2ArquivoIdiomas
{
    public int Versao { get; set; } = 1;
    public List<Ps2Idioma> Idiomas { get; set; } = [];
}

/// <summary>
/// DS11 f (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): os idiomas do jogo de PS2 sem escrever a tabela no Lua. A engine
/// já tem os idiomas (idioma.c: o português é o texto do jogo; cada idioma a mais é uma tabela do hash do texto em
/// português para o traduzido; o ps2.texto, o ps2.dialogo, a ps2.legenda e o ps2.traduzir passam por ela; o jogador
/// escolhe nas Opções). Aqui o Studio guarda as traduções no <c>idiomas.json</c>, junta os textos do jogo.lua e, no
/// build, põe as chamadas <c>ps2.idioma_tabela</c> no começo do jogo (como a música do lobby): a engine não muda.
/// Os limites são os da engine (script.c): até <see cref="IdiomasMax"/> idiomas além do português, <see cref="ParesMax"/>
/// textos em cada um e <see cref="PoolMax"/> bytes de texto traduzido somando todos (o nome de cada idioma conta).
/// </summary>
public static partial class Ps2Idiomas
{
    public const string Arquivo = "idiomas.json";
    public const int IdiomasMax = 7;      // IDIOMA_MAX 8, o português e mais 7
    public const int ParesMax = 256;      // IDI_PARES
    public const int PoolMax = 16384;     // IDI_POOL

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Lê o idiomas.json (sem o arquivo: nenhum idioma além do português).</summary>
    public static Ps2ArquivoIdiomas Ler(string projectDir)
    {
        string f = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(f)) return new Ps2ArquivoIdiomas();
        return JsonSerializer.Deserialize<Ps2ArquivoIdiomas>(File.ReadAllText(f), Json) ?? new Ps2ArquivoIdiomas();
    }

    public static void Salvar(string projectDir, Ps2ArquivoIdiomas a) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(a, Json) + "\n");

    // as chamadas que a engine traduz: ps2.texto(x, y, cor, TEXTO), ps2.dialogo(QUEM, TEXTO), ps2.legenda(TEXTO), ps2.traduzir(TEXTO)
    [GeneratedRegex(@"ps2\.(texto|dialogo|legenda|traduzir)\s*\((?<args>[^()\n]*(?:\([^()\n]*\)[^()\n]*)*)\)")]
    private static partial Regex ReChamada();

    [GeneratedRegex(@"""((?:[^""\\\n]|\\.)*)""|'((?:[^'\\\n]|\\.)*)'")]
    private static partial Regex ReTexto();

    /// <summary>
    /// Os textos do jogo.lua (e dos outros scripts/*.lua) que a engine traduz: os textos entre aspas nas chamadas do
    /// ps2.texto, ps2.dialogo, ps2.legenda e ps2.traduzir. O texto montado na hora (com .. ou string.format) não aparece
    /// aqui: ele entra à mão ou pelo ps2.traduzir de cada pedaço.
    /// </summary>
    public static List<string> TextosDoJogo(string projectDir)
    {
        var r = new List<string>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        string pasta = Path.Combine(projectDir, "scripts");
        if (!Directory.Exists(pasta)) return r;
        foreach (string arq in Directory.EnumerateFiles(pasta, "*.lua").Order(StringComparer.Ordinal))
            foreach (Match m in ReChamada().Matches(File.ReadAllText(arq)))
                foreach (Match t in ReTexto().Matches(m.Groups["args"].Value))
                {
                    string s = Regex.Unescape(t.Groups[1].Success ? t.Groups[1].Value : t.Groups[2].Value);
                    if (s.Trim().Length > 0 && vistos.Add(s)) r.Add(s);
                }
        return r;
    }

    /// <summary>Junta no idioma os textos do jogo que ainda não estão nele (com a tradução vazia). Devolve quantos entraram.</summary>
    public static int Juntar(Ps2Idioma idioma, IEnumerable<string> textos)
    {
        int n = 0;
        foreach (string t in textos)
            if (idioma.Textos.TryAdd(t, "")) n++;
        return n;
    }

    /// <summary>Os problemas que a engine recusaria (vazio = certo). Só os pares traduzidos contam.</summary>
    public static List<string> Conferir(Ps2ArquivoIdiomas a)
    {
        var p = new List<string>();
        if (a.Idiomas.Count > IdiomasMax) p.Add($"no máximo {IdiomasMax} idiomas além do português (tem {a.Idiomas.Count})");
        int pool = 0;
        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Ps2Idioma i in a.Idiomas)
        {
            string nome = i.Nome.Trim();
            if (nome.Length == 0) p.Add("um idioma está sem o nome");
            else if (!nomes.Add(nome)) p.Add($"o idioma \"{nome}\" aparece duas vezes");
            int pares = i.Textos.Count(x => x.Value.Trim().Length > 0);
            if (pares > ParesMax) p.Add($"{nome}: {pares} textos traduzidos; a engine guarda até {ParesMax} por idioma");
            pool += Encoding.UTF8.GetByteCount(nome) + 1 + i.Textos.Where(x => x.Value.Trim().Length > 0).Sum(x => Encoding.UTF8.GetByteCount(x.Value) + 1);
        }
        if (pool > PoolMax) p.Add($"os textos traduzidos somam {pool} bytes; a engine guarda até {PoolMax} (todos os idiomas juntos)");
        return p;
    }

    private static string Lua(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
            sb.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        return sb.Append('"').ToString();
    }

    /// <summary>
    /// O pedaço de Lua que registra os idiomas no começo do jogo (vazio sem idioma traduzido): o iniciar() do jogo é
    /// embrulhado, como a música do lobby. Com problema, nada vai (o motivo fica em <paramref name="problemas"/>).
    /// </summary>
    public static string LuaDoBuild(string projectDir, List<string> problemas)
    {
        ArgumentNullException.ThrowIfNull(problemas);
        Ps2ArquivoIdiomas a;
        try
        {
            a = Ler(projectDir);
        }
        catch (JsonException e)
        {
            problemas.Add($"{Arquivo}: não abre como JSON ({e.Message}); o jogo vai só em português.");
            return "";
        }
        var usados = a.Idiomas.Where(i => i.Textos.Any(x => x.Value.Trim().Length > 0)).ToList();
        if (usados.Count == 0) return "";
        List<string> erro = Conferir(a);
        if (erro.Count > 0)
        {
            problemas.Add($"{Arquivo}: {erro[0]}; o jogo vai só em português.");
            return "";
        }
        var sb = new StringBuilder("\n-- os idiomas do idiomas.json (a aba 🌐 Idiomas do Studio): registrados antes do iniciar() do jogo\n");
        sb.Append("local _iniciar_idiomas = iniciar\nfunction iniciar(...)\n");
        foreach (Ps2Idioma i in usados)
        {
            sb.Append(CultureInfo.InvariantCulture, $"  ps2.idioma_tabela({Lua(i.Nome.Trim())}, {{\n");
            foreach (var (pt, tr) in i.Textos.Where(x => x.Value.Trim().Length > 0))
                sb.Append(CultureInfo.InvariantCulture, $"    [{Lua(pt)}] = {Lua(tr)},\n");
            sb.Append("  })\n");
        }
        sb.Append("  if _iniciar_idiomas then return _iniciar_idiomas(...) end\nend\n");
        return sb.ToString();
    }
}
