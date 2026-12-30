using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// P39 (13/11/2026): a checagem estática da pilha da engine do PS2, a mesma conta do PS1 (<see cref="StackCheck"/>). O
/// Makefile da <c>modelo3d</c> compila com <c>-fstack-usage -fcallgraph-info=su</c>: cada <c>build/*.ci</c> traz o grafo
/// de chamadas e a pilha de cada função. O pior caminho a partir do <c>main</c> tem de caber, com a folga de
/// <see cref="StackReport.Margin"/>, nos <c>_stack_size</c> do <c>linkfile</c> (128 KB; a pilha tem a faixa dela no mapa
/// dos 32 MB, mapa.h, conferida pelo linkfile e pelo MAPATEST). Recursão só com a declaração "pilha: FUNCAO repete no
/// máximo N vezes" no código. O Lua, o ps2sdk e o gsKit vêm em bibliotecas prontas: ficam fora do grafo (na folga).
/// </summary>
public static class Ps2Pilha
{
    private static readonly Regex StackSize = new(@"_stack_size\s*=\s*(\d+)\s*(?:\*\s*(\d+))?", RegexOptions.CultureInvariant);

    /// <summary>Os bytes do <c>_stack_size</c> do linkfile, ou 0 se não achou.</summary>
    public static long TamanhoDaPilha(string linkfile)
    {
        if (!File.Exists(linkfile)) return 0;
        Match m = StackSize.Match(File.ReadAllText(linkfile));
        if (!m.Success) return 0;
        long a = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return m.Groups[2].Success ? a * long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : a;
    }

    /// <summary>Lê os .ci da pasta build e o linkfile da engine (ou do projeto). Null sem os .ci ou sem o linkfile.</summary>
    public static StackReport? Analisar(string pasta)
    {
        string build = Path.Combine(pasta, "build");
        if (!Directory.Exists(build)) return null;
        string[] files = Directory.GetFiles(build, "*.ci");
        long pilha = TamanhoDaPilha(Path.Combine(pasta, "linkfile"));
        if (files.Length == 0 || pilha <= 0) return null;
        return StackCheck.AnalyzeText(files.Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))), pilha, "main",
            StackCheck.RecursionBounds(Path.Combine(pasta, "src")));
    }
}
