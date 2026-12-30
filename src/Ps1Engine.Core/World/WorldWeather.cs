using System.Text.Json.Serialization;

namespace Ps1Engine.Core.World;

/// <summary>O tipo de clima da sala (item 61a): as partículas em volta da câmera.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeatherKind : byte
{
    Nenhum = 0,

    /// <summary>Gotas com rastro (linhas somadas) e o respingo no chão.</summary>
    Chuva = 1,

    /// <summary>Flocos brancos caindo devagar, balançando de lado.</summary>
    Neve = 2,

    /// <summary>Folhas secas girando no vento.</summary>
    Folhas = 3,
}

/// <summary>
/// O clima da sala no <c>rooms.json</c> (item 61a): o tipo, a intensidade (0 a 100: quantas partículas do pool de
/// <see cref="MaxParticles"/>) e o vento em metros por segundo (X e Z do mundo). null = sem clima.
/// </summary>
public sealed class WorldWeatherDef
{
    /// <summary>O pool fixo de partículas do jogo (o weather.c): o custo medido no gate é com ele cheio.</summary>
    public const int MaxParticles = 96;

    /// <summary>As poças por sala (item 61e).</summary>
    public const int MaxPocas = 4;

    public WeatherKind Tipo { get; set; } = WeatherKind.Chuva;
    public int Intensidade { get; set; } = 60;
    public float VentoX { get; set; }
    public float VentoZ { get; set; }

    public List<string> Validate()
    {
        var p = new List<string>();
        if (!Enum.IsDefined(Tipo)) p.Add("clima: tipo desconhecido (nenhum, chuva, neve ou folhas)");
        if (Intensidade is < 0 or > 100) p.Add("clima: intensidade de 0 a 100");
        if (!float.IsFinite(VentoX) || !float.IsFinite(VentoZ) || MathF.Abs(VentoX) > 20 || MathF.Abs(VentoZ) > 20)
            p.Add("clima: vento de -20 a 20 m/s");
        return p;
    }

    /// <summary>O texto do painel Sala do jogo (item 61f): "tipo intensidade ventoX ventoZ"; null = vazio.</summary>
    public static string Format(WorldWeatherDef? w) => w == null || w.Tipo == WeatherKind.Nenhum ? "" :
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Nome(w.Tipo)} {w.Intensidade} {w.VentoX:0.##} {w.VentoZ:0.##}");

    private static string Nome(WeatherKind k) => k switch { WeatherKind.Chuva => "chuva", WeatherKind.Neve => "neve", WeatherKind.Folhas => "folhas", _ => "nenhum" };

    /// <summary>Lê o texto do painel: vazio ou "nenhum" = sem clima; "chuva", "chuva 80", "chuva 80 2 0".</summary>
    public static WorldWeatherDef? Parse(string? text, out List<string> problems)
    {
        problems = [];
        string[] t = (text ?? "").Replace(',', '.').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (t.Length == 0 || t[0] == "nenhum") return null;
        var w = new WorldWeatherDef();
        WeatherKind? k = t[0] switch { "chuva" => WeatherKind.Chuva, "neve" => WeatherKind.Neve, "folhas" => WeatherKind.Folhas, _ => null };
        if (k == null || t.Length > 4)
        {
            problems.Add("clima: \"tipo intensidade ventoX ventoZ\" (tipo chuva, neve ou folhas; ex.: chuva 60 2 0)");
            return null;
        }
        w.Tipo = k.Value;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (t.Length >= 2 && !int.TryParse(t[1], System.Globalization.NumberStyles.Integer, ci, out int i)) problems.Add("clima: a intensidade é um número inteiro de 0 a 100");
        else if (t.Length >= 2) w.Intensidade = int.Parse(t[1], ci);
        if (t.Length >= 3 && float.TryParse(t[2], System.Globalization.NumberStyles.Float, ci, out float vx)) w.VentoX = vx;
        else if (t.Length >= 3) problems.Add("clima: o vento X é um número em m/s");
        if (t.Length >= 4 && float.TryParse(t[3], System.Globalization.NumberStyles.Float, ci, out float vz)) w.VentoZ = vz;
        else if (t.Length >= 4) problems.Add("clima: o vento Z é um número em m/s");
        problems.AddRange(w.Validate());
        return problems.Count == 0 ? w : null;
    }

    /// <summary>As poças no texto do painel: "x0 z0 x1 z1; ..." em metros (vazio = nenhuma).</summary>
    public static string FormatPocas(IReadOnlyList<float[]>? p) => p == null || p.Count == 0 ? "" :
        string.Join("; ", p.Select(q => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{q[0]:0.##} {q[1]:0.##} {q[2]:0.##} {q[3]:0.##}")));

    public static List<float[]>? ParsePocas(string? text, out List<string> problems)
    {
        problems = [];
        var r = new List<float[]>();
        foreach (string part in (text ?? "").Replace(',', '.').Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] t = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var q = new float[4];
            if (t.Length != 4 || !Enumerable.Range(0, 4).All(k => float.TryParse(t[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out q[k])))
            {
                problems.Add("poças: \"x0 z0 x1 z1; ...\" em metros (os cantos do retângulo no chão)");
                return null;
            }
            r.Add(q);
        }
        problems.AddRange(WorldRoomDef.ValidatePocas(r));
        return problems.Count > 0 ? null : r.Count == 0 ? null : r;
    }

    /// <summary>Quantas partículas do pool a sala usa.</summary>
    public int Particulas => Tipo == WeatherKind.Nenhum ? 0 : (Math.Clamp(Intensidade, 0, 100) * MaxParticles + 50) / 100;

    /// <summary>O vento em unidades por quadro (60/s) em Q4 (16 = 1 unidade por quadro): o que o jogo soma às partículas.</summary>
    public static short VentoQ4(float metrosPorSegundo) =>
        (short)Math.Clamp((int)MathF.Round(metrosPorSegundo * 1024 / 60 * 16), short.MinValue, short.MaxValue);
}
