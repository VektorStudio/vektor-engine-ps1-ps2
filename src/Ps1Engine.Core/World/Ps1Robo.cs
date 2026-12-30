using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Common;

namespace Ps1Engine.Core.World;

/// <summary>
/// O robô de QA do PS1 (item 52a, ROBOTEST do main.c): as linhas
/// <c>PS1ENGINE:ROBO sala=&lt;id&gt; x=&lt;u&gt; z=&lt;u&gt; linhas=&lt;n&gt; falhas=&lt;n&gt; [motivos]</c>, em unidades da GTE (1 m = 1024).
/// A cor: vermelho com falha ou acima do orçamento do quadro (263 linhas num jogo de 60 quadros por segundo, 526 num de
/// 30: <see cref="GameFlowDef.LinesBudget"/>), amarelo acima de 80% dele.
/// </summary>
public static partial class Ps1Robo
{
    public const int LinhasPorQuadro = 263;

    [GeneratedRegex(@"PS1ENGINE:ROBO sala=(\d+) x=(-?\d+) z=(-?\d+) linhas=(\d+) falhas=(\d+)(.*)$")]
    private static partial Regex Linha();

    public static CalorNivel Nivel(int linhas, int falhas, int orcamento = LinhasPorQuadro) =>
        falhas > 0 || linhas > orcamento ? CalorNivel.Vermelho : linhas > orcamento * 8 / 10 ? CalorNivel.Amarelo : CalorNivel.Verde;

    /// <summary>Os pontos (o lugar em metros, no espaço do Studio do PS1: o chão em Y = 0).</summary>
    public static List<RoboPonto> Ler(IEnumerable<string> linhas, int orcamento = LinhasPorQuadro)
    {
        var r = new List<RoboPonto>();
        foreach (string l in linhas)
        {
            Match m = Linha().Match(l.TrimEnd());
            if (!m.Success) continue;
            int I(int g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
            int lin = I(4), fal = I(5);
            r.Add(new RoboPonto(m.Groups[1].Value, new Vector3(I(2) / 1024f, 0, I(3) / 1024f), lin, fal, m.Groups[6].Value.Trim(), Nivel(lin, fal, orcamento)));
        }
        return r;
    }
}
