using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>Um achado do linter: a linha e a coluna (contadas de 1), o que foi achado e o porquê.</summary>
public sealed record LintAchado(int Linha, int Coluna, string Achado, string Mensagem);

/// <summary>
/// O linter de silício do C do jogo (bloco 4 das ferramentas, 23/10), rodado antes do <c>make</c> no F5:
/// <list type="bullet">
/// <item>ponto flutuante: <c>float</c>, <c>double</c>, as funções da libc que só existem com ele (<c>atof</c>, <c>strtod</c>,
/// <c>strtof</c>) e o <c>%f</c>/<c>%e</c>/<c>%g</c> num texto de <c>printf</c> (o R3000A não tem FPU; o PSn00bSDK não tem
/// essas funções);</item>
/// <item>alinhamento: um buffer de bytes (<c>uint8_t</c>, <c>char</c>, <c>int16_t</c>...) entregue a uma rotina de DMA (a GPU,
/// o CD, a SPU: <c>LoadImage</c>, <c>StoreImage</c>, <c>CdRead</c>, <c>CdReadFile</c>, <c>SpuWrite</c>...) tem de estar
/// alinhado a 4 bytes (<c>PS1_ALIGNED4</c> ou <c>__attribute__((aligned(4)))</c>): o DMA move palavras de 32 bits.</item>
/// </list>
/// Os comentários e os textos não contam (só o <c>%f</c> dentro de um texto). Linhas e colunas iguais às do arquivo.
/// </summary>
public static partial class SilicioLinter
{
    /// <summary>As rotinas que mandam um buffer ao DMA e qual argumento é o buffer (começando de 0).</summary>
    private static readonly Dictionary<string, int> RotinasDma = new(StringComparer.Ordinal)
    {
        ["LoadImage"] = 1, ["StoreImage"] = 1, ["CdRead"] = 1, ["CdReadFile"] = 1, ["SpuWrite"] = 0, ["SpuRead"] = 0,
        ["Assets_ReadCdFile"] = 1, ["CdStream_StartRead"] = 1, ["SpuWritePartly"] = 0,
    };

    [GeneratedRegex(@"\b(float|double)\b")]
    private static partial Regex Flutuante();

    [GeneratedRegex(@"\b(atof|strtod|strtof)\s*\(")]
    private static partial Regex FuncoesFlutuantes();

    [GeneratedRegex(@"\bprintf\s*\(|\bsprintf\s*\(|\bsnprintf\s*\(|\bFntPrint\s*\(")]
    private static partial Regex Printf();

    [GeneratedRegex(@"%[-+ #0]*\d*(\.\d+)?[feEgG]")]
    private static partial Regex FormatoFlutuante();

    [GeneratedRegex(@"^\s*(static\s+)?(const\s+)?(volatile\s+)?(u?int8_t|u?int16_t|unsigned\s+char|signed\s+char|char|u_char|u_short|short)\s+(\w+)\s*\[([^\]]*)\]")]
    private static partial Regex BufferDeBytes();

    /// <summary>
    /// O código com os comentários e o conteúdo dos textos trocados por espaços (as linhas e colunas continuam as mesmas);
    /// os textos ficam em <paramref name="textos"/> (a linha, a coluna e o conteúdo), para o <c>%f</c>.
    /// </summary>
    private static string Limpar(string codigo, List<(int Pos, string Texto)> textos)
    {
        var c = codigo.ToCharArray();
        int i = 0;
        while (i < c.Length)
        {
            if (c[i] == '/' && i + 1 < c.Length && c[i + 1] == '/')
            {
                while (i < c.Length && c[i] != '\n') c[i++] = ' ';
            }
            else if (c[i] == '/' && i + 1 < c.Length && c[i + 1] == '*')
            {
                c[i] = c[i + 1] = ' ';
                i += 2;
                while (i < c.Length && !(c[i] == '*' && i + 1 < c.Length && c[i + 1] == '/'))
                {
                    if (c[i] != '\n') c[i] = ' ';
                    i++;
                }
                if (i < c.Length) c[i] = c[i + 1] = ' ';
                i += 2;
            }
            else if (c[i] is '"' or '\'')
            {
                char q = c[i];
                int ini = ++i;
                while (i < c.Length && c[i] != q && c[i] != '\n')
                {
                    if (c[i] == '\\' && i + 1 < c.Length) i++;
                    i++;
                }
                if (q == '"') textos.Add((ini, codigo[ini..Math.Min(i, codigo.Length)]));
                for (int k = ini; k < i && k < c.Length; k++) c[k] = ' ';
                i++;
            }
            else
            {
                i++;
            }
        }
        return new string(c);
    }

    private static (int Linha, int Coluna) Posicao(string codigo, int pos)
    {
        int linha = 1, inicio = 0;
        for (int k = 0; k < pos && k < codigo.Length; k++)
        {
            if (codigo[k] == '\n')
            {
                linha++;
                inicio = k + 1;
            }
        }
        return (linha, pos - inicio + 1);
    }

    /// <summary>Os usos de ponto flutuante no código C.</summary>
    public static List<LintAchado> Flutuantes(string codigo)
    {
        var r = new List<LintAchado>();
        var textos = new List<(int, string)>();
        string limpo = Limpar(codigo, textos);
        // as linhas do pré-processador com as opções do compilador (-msoft-float) não contam
        foreach (Match m in Flutuante().Matches(limpo))
        {
            if (LinhaDoPreProcessador(limpo, m.Index)) continue;
            var (l, col) = Posicao(codigo, m.Index);
            r.Add(new LintAchado(l, col, m.Value, $"'{m.Value}': o R3000A não tem FPU (use ponto fixo: fix16_t Q16.16, ou Q12 da GTE)"));
        }
        foreach (Match m in FuncoesFlutuantes().Matches(limpo))
        {
            var (l, col) = Posicao(codigo, m.Index);
            string f = m.Groups[1].Value;
            r.Add(new LintAchado(l, col, f, $"'{f}' devolve ponto flutuante (não existe no PSn00bSDK; leia inteiros com strtol)"));
        }
        foreach (Match p in Printf().Matches(limpo))
        {
            // o 1º texto depois do printf( é o formato
            foreach (var (pos, texto) in textos)
            {
                if (pos <= p.Index) continue;
                // "%%" é o sinal de porcentagem escrito, não um formato ("30%% em" não é um "% e")
                Match f = FormatoFlutuante().Match(texto.Replace("%%", "  ", StringComparison.Ordinal));
                if (f.Success)
                {
                    var (l, col) = Posicao(codigo, pos + f.Index);
                    r.Add(new LintAchado(l, col, f.Value, $"'{f.Value}' no formato: o printf do PSn00bSDK não imprime ponto flutuante"));
                }
                break;
            }
        }
        r.Sort((a, b) => a.Linha != b.Linha ? a.Linha.CompareTo(b.Linha) : a.Coluna.CompareTo(b.Coluna));
        return r;
    }

    private static bool LinhaDoPreProcessador(string limpo, int pos)
    {
        int ini = limpo.LastIndexOf('\n', Math.Max(0, pos - 1)) + 1;
        return limpo.AsSpan(ini, pos - ini).TrimStart().StartsWith("#");
    }

    /// <summary>Os buffers de bytes entregues ao DMA sem o alinhamento de 4 bytes declarado.</summary>
    public static List<LintAchado> Alinhamentos(string codigo)
    {
        var r = new List<LintAchado>();
        string limpo = Limpar(codigo, []);
        string[] linhas = limpo.Split('\n');
        // os buffers de bytes declarados no arquivo (o lugar no texto) e se têm o alinhamento; um nome pode se repetir em
        // funções diferentes: a chamada usa a declaração com o nome mais perto antes dela
        var buffers = new List<(string Nome, int Pos, int Linha, int Coluna, bool Alinhado)>();
        int pos = 0;
        for (int i = 0; i < linhas.Length; i++)
        {
            Match m = BufferDeBytes().Match(linhas[i]);
            if (m.Success)
            {
                bool alinhado = linhas[i].Contains("aligned", StringComparison.Ordinal) || linhas[i].Contains("PS1_ALIGNED4", StringComparison.Ordinal) ||
                                linhas[i].Contains("ALIGN4", StringComparison.Ordinal) ||
                                (i > 0 && (linhas[i - 1].Contains("aligned", StringComparison.Ordinal) || linhas[i - 1].TrimEnd().EndsWith("PS1_ALIGNED4", StringComparison.Ordinal)));
                buffers.Add((m.Groups[5].Value, pos, i + 1, m.Groups[5].Index + 1, alinhado));
            }
            pos += linhas[i].Length + 1;
        }
        if (buffers.Count == 0) return r;
        var vistos = new HashSet<int>();
        foreach (var (rotina, arg) in RotinasDma)
        {
            foreach (Match m in Regex.Matches(limpo, @"\b" + rotina + @"\s*\("))
            {
                string? nome = Argumento(limpo, m.Index + m.Length, arg);
                if (nome == null) continue;
                int k = buffers.FindLastIndex(x => x.Nome == nome && x.Pos < m.Index);
                if (k < 0 || buffers[k].Alinhado || !vistos.Add(k)) continue;
                var b = buffers[k];
                r.Add(new LintAchado(b.Linha, b.Coluna, nome,
                    $"'{nome}' vai para o DMA ({rotina}) e não tem o alinhamento de 4 bytes: declare com PS1_ALIGNED4"));
            }
        }
        r.Sort((x, y) => x.Linha.CompareTo(y.Linha));
        return r;
    }

    /// <summary>O nome no argumento <paramref name="n"/> de uma chamada (sem &amp;, sem cast, sem índice); null se não é um nome.</summary>
    private static string? Argumento(string codigo, int abre, int n)
    {
        int nivel = 0, atual = 0, ini = abre;
        for (int i = abre; i < codigo.Length; i++)
        {
            char ch = codigo[i];
            if (ch is '(' or '[' or '{') nivel++;
            else if (ch is ')' or ']' or '}')
            {
                if (nivel == 0)
                {
                    return atual == n ? Nome(codigo[ini..i]) : null;
                }
                nivel--;
            }
            else if (ch == ',' && nivel == 0)
            {
                if (atual == n) return Nome(codigo[ini..i]);
                atual++;
                ini = i + 1;
            }
        }
        return null;
    }

    private static string? Nome(string arg)
    {
        string a = Regex.Replace(arg, @"\([^()]*\)", " ").Replace("&", " ", StringComparison.Ordinal).Trim();
        Match m = Regex.Match(a, @"^(\w+)");
        return m.Success ? m.Groups[1].Value : null;
    }
}
