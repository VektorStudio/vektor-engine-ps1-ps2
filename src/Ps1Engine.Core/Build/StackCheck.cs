using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>Resultado da <see cref="StackCheck"/>: o pior caminho de chamadas a partir de uma função e a RAM livre.</summary>
public sealed record StackReport(
    int WorstBytes,
    IReadOnlyList<(string Function, int Bytes)> Path,
    long FreeBytes,
    int IndirectCalls,
    IReadOnlyList<string> Recursion,
    IReadOnlyList<string> Unknown,
    int Functions,
    IReadOnlyList<string> BoundedRecursion)
{
    /// <summary>Folga pedida além do pior caminho: chamadas indiretas, interrupções e o que o grafo não vê.</summary>
    public const int Margin = 16 * 1024;

    public bool Ok => FreeBytes > 0 && WorstBytes + Margin <= FreeBytes && Recursion.Count == 0;
}

/// <summary>
/// Checagem estática da pilha (ideia da checagem pós-link do PSoXide; código próprio). O GCC do projeto compila com
/// <c>-fstack-usage -fcallgraph-info=su</c> (Makefile): cada <c>build/*.ci</c> traz o grafo de chamadas do arquivo e a
/// pilha de cada função. Daqui sai o pior caminho a partir de <c>main</c>, que precisa caber, com folga, entre o fim
/// das variáveis do jogo (<c>_bss_end</c> no <c>build/output.map</c>) e o topo da pilha (0x801FFFF0, crt0.s). Chamadas
/// por ponteiro de função, interrupções e funções em assembly não entram no grafo: por isso a folga de
/// <see cref="StackReport.Margin"/>, e a medição de verdade é a marca d'água no jogo (STACKTEST, stack_guard.c).
/// </summary>
public static class StackCheck
{
    public const long StackTop = 0x801FFFF0;

    private static readonly Regex Node = new("node: \\{ title: \"([^\"]+)\" label: \"([^\"]*)\"", RegexOptions.CultureInvariant);
    private static readonly Regex Edge = new("edge: \\{ sourcename: \"([^\"]+)\" targetname: \"([^\"]+)\"", RegexOptions.CultureInvariant);
    private static readonly Regex Bytes = new(@"\\n(\d+) bytes \((static|dynamic|dynamic,bounded)\)", RegexOptions.CultureInvariant);

    /// <summary>Lê os .ci da pasta build do projeto e o output.map. Null se o build não tem os .ci (projeto antigo).</summary>
    public static StackReport? Analyze(string projectDir, string root = "main")
    {
        string build = Path.Combine(projectDir, "build");
        if (!Directory.Exists(build)) return null;
        string[] files = Directory.GetFiles(build, "*.ci");
        if (files.Length == 0) return null;
        long bss = BssEnd(Path.Combine(build, "output.map"));
        Dictionary<string, int> limites = RecursionBounds(Path.Combine(projectDir, "src"));
        // P07: a engine única (engines/ps1) também declara as recursões dela
        if (AtualizarEngine.EngineUnicaPs1(projectDir) is { } engine)
        {
            foreach (var (f, n) in RecursionBounds(Path.Combine(engine, "src"))) limites.TryAdd(f, n);
        }
        return AnalyzeText(files.Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))), bss > 0 ? StackTop - ((bss + 15) & ~15L) : 0, root,
            limites);
    }

    private static readonly Regex BoundNote = new(@"pilha:\s*(\w+)\s+repete no m[aá]ximo\s+(\w+)\s+vezes", RegexOptions.CultureInvariant);

    /// <summary>
    /// Recursões declaradas no código: um comentário "pilha: FUNCAO repete no máximo N vezes" (N é um número ou um
    /// #define do mesmo arquivo). Sem a declaração, uma recursão reprova a checagem (o grafo não tem fim).
    /// </summary>
    public static Dictionary<string, int> RecursionBounds(string srcDir)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!Directory.Exists(srcDir)) return d;
        foreach (string f in Directory.GetFiles(srcDir, "*.c"))
        {
            string text = File.ReadAllText(f);
            foreach (Match m in BoundNote.Matches(text))
            {
                string n = m.Groups[2].Value;
                if (!int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                {
                    Match def = Regex.Match(text, @"#define\s+" + Regex.Escape(n) + @"\s+(\d+)");
                    if (!def.Success) continue;
                    v = int.Parse(def.Groups[1].Value, CultureInfo.InvariantCulture);
                }
                d[m.Groups[1].Value] = v;
            }
        }
        return d;
    }

    // P39: sem o arquivo ("src/x.c:") e sem o sufixo dos clones do GCC (".constprop.0", ".part.0", ".isra.0")
    private static string BaseName(string title)
    {
        string n = title.Contains(':', StringComparison.Ordinal) ? title[(title.LastIndexOf(':') + 1)..] : title;
        int p = n.IndexOf('.', StringComparison.Ordinal);
        return p > 0 ? n[..p] : n;
    }

    /// <summary>O <c>_bss_end</c> do mapa do linker, ou 0.</summary>
    public static long BssEnd(string mapPath)
    {
        if (!File.Exists(mapPath)) return 0;
        foreach (string l in File.ReadLines(mapPath))
        {
            if (!l.Contains("_bss_end = .", StringComparison.Ordinal)) continue;
            Match m = Regex.Match(l, "0x([0-9a-fA-F]+)");
            if (m.Success) return long.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
        return 0;
    }

    /// <summary>A conta, com os textos dos .ci (unidade, conteúdo) já lidos.</summary>
    public static StackReport AnalyzeText(IEnumerable<(string Unit, string Text)> units, long freeBytes, string root = "main",
        IReadOnlyDictionary<string, int>? bounds = null)
    {
        ArgumentNullException.ThrowIfNull(units);
        bounds ??= new Dictionary<string, int>();
        var bounded = new SortedSet<string>(StringComparer.Ordinal);
        // funções definidas: (nome, unidade) -> bytes; a mesma função static pode existir em duas unidades
        var defs = new Dictionary<(string, string), int>();
        var byName = new Dictionary<string, List<string>>();
        var calls = new Dictionary<(string, string), List<string>>();
        int indirect = 0;
        foreach ((string unit, string text) in units)
        {
            foreach (Match m in Node.Matches(text))
            {
                Match b = Bytes.Match(m.Groups[2].Value);
                if (!b.Success) continue; // só declarada aqui (definida em outra unidade, ou em assembly)
                string name = m.Groups[1].Value;
                defs[(name, unit)] = int.Parse(b.Groups[1].Value, CultureInfo.InvariantCulture);
                if (!byName.TryGetValue(name, out List<string>? l)) byName[name] = l = [];
                l.Add(unit);
            }
            foreach (Match m in Edge.Matches(text))
            {
                if (m.Groups[2].Value == "__indirect_call")
                {
                    indirect++;
                    continue;
                }
                (string, string) key = (m.Groups[1].Value, unit);
                if (!calls.TryGetValue(key, out List<string>? l)) calls[key] = l = [];
                l.Add(m.Groups[2].Value);
            }
        }

        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        var recursion = new SortedSet<string>(StringComparer.Ordinal);
        var memo = new Dictionary<(string, string), (int Bytes, List<(string, int)> Path)>();
        var onStack = new List<(string, string)>();

        // a definição chamada: a da mesma unidade (static), senão a única global
        (string, string)? Resolve(string name, string fromUnit)
        {
            if (defs.ContainsKey((name, fromUnit))) return (name, fromUnit);
            if (byName.TryGetValue(name, out List<string>? us) && us.Count > 0) return (name, us[0]);
            return null;
        }

        (int, List<(string, int)>) Walk((string Name, string Unit) f)
        {
            if (memo.TryGetValue(f, out var done)) return done;
            int at = onStack.IndexOf(f);
            if (at >= 0)
            {
                // voltou para quem já está no caminho: um ciclo. Declarado ("pilha: ... repete no máximo N vezes"):
                // o ciclo inteiro entra N vezes; sem declaração, reprova.
                if (bounds.TryGetValue(BaseName(f.Name), out int n))
                {
                    int cycle = onStack.Skip(at).Sum(x => defs[x]);
                    bounded.Add($"{BaseName(f.Name)} (até {n}x, {cycle} bytes por volta)");
                    return (cycle * n, [($"{BaseName(f.Name)} ×{n} (recursão declarada)", cycle * n)]);
                }
                recursion.Add(f.Name);
                return (0, []);
            }
            onStack.Add(f);
            int own = defs[f];
            int best = 0;
            List<(string, int)> bestPath = [];
            foreach (string callee in calls.GetValueOrDefault(f, []).Distinct())
            {
                (string, string)? c = Resolve(callee, f.Unit);
                if (c == null)
                {
                    unknown.Add(callee);
                    continue;
                }
                (int b, List<(string, int)> p) = Walk(c.Value);
                if (b > best)
                {
                    best = b;
                    bestPath = p;
                }
            }
            onStack.RemoveAt(onStack.Count - 1);
            var r = (own + best, new List<(string, int)> { (f.Name, own) }.Concat(bestPath).ToList());
            memo[f] = r;
            return r;
        }

        (string, string)? start = byName.TryGetValue(root, out List<string>? rs) && rs.Count > 0 ? (root, rs[0]) : null;
        (int worst, List<(string, int)> path) = start == null ? (0, []) : Walk(start.Value);
        return new StackReport(worst, path, freeBytes, indirect, [.. recursion], [.. unknown], defs.Count, [.. bounded]);
    }

    /// <summary>Uma linha para o log e a regra de peso.</summary>
    public static string Describe(StackReport r)
    {
        ArgumentNullException.ThrowIfNull(r);
        string chain = string.Join(" → ", r.Path.Take(6).Select(p => p.Function)) + (r.Path.Count > 6 ? " → …" : "");
        return string.Create(CultureInfo.InvariantCulture,
            $"pior caminho {r.WorstBytes} bytes ({chain}) de {r.FreeBytes / 1024} KB livres; {r.IndirectCalls} chamada(s) por ponteiro fora do grafo");
    }
}
