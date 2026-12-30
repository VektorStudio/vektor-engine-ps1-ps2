using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Common;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O robô de QA do PS2 (item 52a, <c>engines/ps2/modelo3d/teste/robo.lua</c>): as linhas
/// <c>ROBO &lt;sala&gt; &lt;x&gt; &lt;y&gt; &lt;z&gt; &lt;pior quadro ms&gt; &lt;maior EE us&gt; &lt;falhas&gt; [motivos]</c> (o espaço do jogo:
/// metros, Y para cima). A cor: vermelho com falha ou um quadro acima de 20 ms (a regra do FPS), amarelo com o EE acima
/// de 80% do quadro de 60 Hz (13,3 ms: perto do orçamento), verde no resto.
/// </summary>
public static class Ps2Robo
{
    public const double QuadroMaximoMs = 20.0, QuadroUs = 1_000_000.0 / 60.0;

    public static CalorNivel Nivel(double piorMs, int eeUs, int falhas) =>
        falhas > 0 || piorMs > QuadroMaximoMs ? CalorNivel.Vermelho : eeUs > QuadroUs * 0.8 ? CalorNivel.Amarelo : CalorNivel.Verde;

    /// <summary>Os pontos, com o lugar no espaço do Studio (o Y do jogo virado: o Studio guarda Y para baixo).</summary>
    public static List<RoboPonto> Ler(IEnumerable<string> linhas)
    {
        var r = new List<RoboPonto>();
        foreach (string bruta in linhas)
        {
            string l = bruta.TrimEnd();
            int i = l.IndexOf("ROBO ", StringComparison.Ordinal);
            if (i < 0) continue;
            string[] p = l[i..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 8 || p[1] is "FIM" or "PULADO" or "SPAWN" or "PORTA") continue;
            static bool F(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            if (!F(p[2], out float x) || !F(p[3], out float y) || !F(p[4], out float z) || !F(p[5], out float pior) ||
                !int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ee) ||
                !int.TryParse(p[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int falhas))
                continue;
            r.Add(new RoboPonto(p[1], new Vector3(x, -y, z), pior, falhas, string.Join(' ', p.Skip(8)), Nivel(pior, ee, falhas)));
        }
        return r;
    }

    /// <summary>
    /// ES8 (29/11): a telemetria do jogo (PRDS, <c>engines/ps2/modelo3d/src/telemetria.h</c>) como pontos do mesmo mapa:
    /// cada <c>PRDS:POS</c> com o tempo do quadro (vermelho acima de 20 ms, amarelo acima de 80% do quadro de 60 Hz) e cada
    /// <c>PRDS:EVT</c> (a queda, o preso, o salto, o lento; a troca de sala fica de fora) como um ponto com falha, o tipo
    /// e o quadro nos motivos.
    /// </summary>
    public static List<RoboPonto> LerTelemetria(IEnumerable<string> linhas)
    {
        var r = new List<RoboPonto>();
        foreach (string bruta in linhas)
        {
            int i = bruta.IndexOf("PRDS:", StringComparison.Ordinal);
            if (i < 0 || bruta.Length < i + 9) continue;
            bool evt = string.CompareOrdinal(bruta, i + 5, "EVT ", 0, 4) == 0;
            if (!evt && string.CompareOrdinal(bruta, i + 5, "POS ", 0, 4) != 0) continue;
            var v = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string par in bruta[(i + 9)..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int e = par.IndexOf('=', StringComparison.Ordinal);
                if (e > 0) v[par[..e]] = par[(e + 1)..];
            }
            float F(string k) => v.TryGetValue(k, out string? s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : float.NaN;
            float x = F("x"), y = F("y"), z = F("z"), ms = F("ms");
            if (!v.TryGetValue("sala", out string? sala) || float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) continue;
            double medida = float.IsNaN(ms) ? 0 : ms;
            if (evt)
            {
                string tipo = v.GetValueOrDefault("tipo", "?");
                if (tipo == "sala") continue;
                r.Add(new RoboPonto(sala, new Vector3(x, -y, z), medida, 1, $"{tipo} q={v.GetValueOrDefault("q", "?")}", CalorNivel.Vermelho));
            }
            else
                r.Add(new RoboPonto(sala, new Vector3(x, -y, z), medida, 0, "", Nivel(medida, (int)(medida * 1000.0), 0)));
        }
        return r;
    }
}
