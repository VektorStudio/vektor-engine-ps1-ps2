using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Os créditos do jogo de PS2 como o 🎬 Diretor do Studio os guarda (<see cref="Ps2Diretor.Arquivo"/> na pasta do projeto).
/// </summary>
public sealed class Ps2Creditos
{
    /// <summary>As linhas, de cima para baixo. A que começa com "#" é um título (amarelo); a vazia é um espaço.</summary>
    public List<string> Linhas { get; set; } = [];

    /// <summary>Quantos pixels as linhas sobem por quadro (o runtime aceita de 1 a 8; fora disso ele prende na borda).</summary>
    public int Velocidade { get; set; } = 1;

    /// <summary>A faixa de assets/musica que começa junto com os créditos (o nome sem a extensão); vazio = a música segue.</summary>
    public string Musica { get; set; } = "";

    /// <summary>Pôr no fim os avisos de terceiros e as atribuições dos assets (o <c>ps2.creditos_avisos()</c>).</summary>
    public bool Avisos { get; set; }
}

/// <summary>
/// O Diretor do jogo de PS2 (o par do Game Director do PS1): os créditos e o trecho Lua que os chama. O runtime
/// (<c>engines/ps2/modelo3d/src/creditos.c</c> e o <c>ps2.creditos</c> do <c>script.c</c>) recebe as linhas pelo script, e
/// o build não lê os créditos de nenhum arquivo: por isso o <see cref="Arquivo"/> é só o que o Studio edita, e o jogo leva
/// as linhas que estão na function <see cref="Funcao"/> do <c>scripts/jogo.lua</c> (<see cref="Acrescentar"/>).
/// </summary>
public static class Ps2Diretor
{
    /// <summary>O arquivo dos créditos na pasta do projeto.</summary>
    public const string Arquivo = "creditos.json";

    /// <summary>O script do jogo, onde a function entra.</summary>
    public const string Script = "scripts/jogo.lua";

    /// <summary>O nome da function que o trecho Lua cria.</summary>
    public const string Funcao = "mostrar_creditos";

    /// <summary>O máximo de linhas que o runtime aceita (o CREDITOS_LINHAS do creditos.h; passar disso é erro no Lua).</summary>
    public const int LinhasMax = 96;

    /// <summary>As letras de uma linha que o runtime guarda (CREDITOS_CHARS 64 menos o fim do texto; o resto é cortado).</summary>
    public const int LetrasMax = 63;

    /// <summary>A velocidade em pixels por quadro que o runtime aceita (o Creditos_Iniciar prende em 1 a 8).</summary>
    public const int VelocidadeMin = 1, VelocidadeMax = 8;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Os créditos gravados, ou os vazios se o arquivo ainda não existe.</summary>
    public static Ps2Creditos Ler(string pasta)
    {
        string f = Path.Combine(pasta, Arquivo);
        if (!File.Exists(f)) return new Ps2Creditos();
        Ps2Creditos c = JsonSerializer.Deserialize<Ps2Creditos>(File.ReadAllText(f), Json) ?? new Ps2Creditos();
        c.Linhas ??= [];
        c.Musica ??= "";
        return c;
    }

    /// <summary>Grava os créditos (as linhas com o fim de linha tirado).</summary>
    public static void Gravar(string pasta, Ps2Creditos c)
    {
        var limpo = new Ps2Creditos
        {
            Linhas = [.. c.Linhas.Select(l => (l ?? "").TrimEnd('\r', '\n'))],
            Velocidade = c.Velocidade,
            Musica = (c.Musica ?? "").Trim(),
            Avisos = c.Avisos,
        };
        File.WriteAllText(Path.Combine(pasta, Arquivo), JsonSerializer.Serialize(limpo, Json) + "\n");
    }

    /// <summary>As faixas de música do projeto, pelo nome que o <c>ps2.musica</c> procura (o arquivo sem a extensão).</summary>
    public static List<string> Faixas(string pasta) => [.. Ps2Musica.Faixas(pasta).Select(Path.GetFileNameWithoutExtension).OfType<string>()];

    /// <summary>Quantas linhas o <c>ps2.creditos_avisos()</c> devolve neste projeto (as fixas e as atribuições dos assets).</summary>
    public static int LinhasDosAvisos(string pasta) => Ps2Avisos.Linhas.Length + Modelagem.Ps2Modelagem.Atribuicoes(pasta).Count;

    /// <summary>O que o runtime não aceitaria ou cortaria; vazio = tudo cabe.</summary>
    public static List<string> Problemas(string pasta, Ps2Creditos c)
    {
        var p = new List<string>();
        int total = c.Linhas.Count + (c.Avisos ? LinhasDosAvisos(pasta) : 0);
        if (total > LinhasMax)
            p.Add($"São {total} linhas{(c.Avisos ? " com os avisos" : "")}; o PS2 aceita até {LinhasMax} (o ps2.creditos dá erro).");
        for (int i = 0; i < c.Linhas.Count; i++)
        {
            int bytes = Encoding.UTF8.GetByteCount(c.Linhas[i] ?? "");
            if (bytes > LetrasMax) p.Add($"A linha {i + 1} tem {bytes} bytes; o PS2 guarda {LetrasMax} e corta o resto.");
        }
        if (c.Velocidade is < VelocidadeMin or > VelocidadeMax)
            p.Add($"A velocidade vai de {VelocidadeMin} a {VelocidadeMax} pixels por quadro.");
        if (!string.IsNullOrWhiteSpace(c.Musica) && !Faixas(pasta).Contains(c.Musica.Trim(), StringComparer.Ordinal))
            p.Add($"A música \"{c.Musica}\" não está em {Ps2Musica.PastaMusica}.");
        return p;
    }

    /// <summary>A function Lua que mostra estes créditos (com as linhas dentro, porque o runtime as recebe pelo script).</summary>
    public static string Lua(Ps2Creditos c)
    {
        var sb = new StringBuilder();
        sb.Append("-- Os créditos do Diretor do Studio (creditos.json). Chame ").Append(Funcao).Append("() no fim do jogo;\n");
        sb.Append("-- quando a última linha some, a engine chama creditos_fim(), se o script tiver essa function.\n");
        sb.Append("function ").Append(Funcao).Append("()\n");
        sb.Append("  local linhas = {\n");
        foreach (string l in c.Linhas) sb.Append("    ").Append(TextoLua(l ?? "")).Append(",\n");
        sb.Append("  }\n");
        if (c.Avisos) sb.Append("  for _, l in ipairs(ps2.creditos_avisos()) do linhas[#linhas + 1] = l end\n");
        if (!string.IsNullOrWhiteSpace(c.Musica)) sb.Append("  ps2.musica(").Append(TextoLua(c.Musica.Trim())).Append(")\n");
        int vel = Math.Clamp(c.Velocidade, VelocidadeMin, VelocidadeMax);
        sb.Append("  ps2.creditos(linhas, ").Append(vel.ToString(CultureInfo.InvariantCulture)).Append(")\n");
        sb.Append("end\n");
        return sb.ToString();
    }

    private static readonly Regex JaTem = new($@"^\s*(local\s+)?function\s+{Funcao}\s*\(", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    /// <summary>Se o <c>scripts/jogo.lua</c> já tem a function <see cref="Funcao"/>.</summary>
    public static bool TemFuncao(string pasta)
    {
        string f = Path.Combine(pasta, Script);
        return File.Exists(f) && JaTem.IsMatch(File.ReadAllText(f));
    }

    /// <summary>
    /// Acrescenta a function no fim do <c>scripts/jogo.lua</c>. False se ela já existe (nada muda). Sem o script, lança
    /// <see cref="FileNotFoundException"/>.
    /// </summary>
    public static bool Acrescentar(string pasta, Ps2Creditos c)
    {
        string f = Path.Combine(pasta, Script);
        if (!File.Exists(f)) throw new FileNotFoundException("O projeto não tem " + Script + ".", f);
        string texto = File.ReadAllText(f);
        if (JaTem.IsMatch(texto)) return false;
        string fim = texto.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string novo = Lua(c).Replace("\n", fim, StringComparison.Ordinal);
        string antes = texto.Length == 0 || texto.EndsWith('\n') ? "" : fim;
        File.AppendAllText(f, antes + fim + novo);
        return true;
    }

    /// <summary>O texto entre aspas, com as barras, as aspas e os controles escapados para o Lua.</summary>
    public static string TextoLua(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < ' ') sb.Append('\\').Append(((int)ch).ToString("D3", CultureInfo.InvariantCulture));
                    else sb.Append(ch);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
