using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Producao;

/// <summary>Onde está uma etapa: a fração feita (0..1) e o que a IA está fazendo.</summary>
public sealed record IaProgresso(IaEtapa Etapa, double Fracao, string Mensagem);

/// <summary>
/// Quanto cada etapa leva <b>neste computador</b>, aprendido de cada vez que ela roda (média que dá mais peso às últimas
/// vezes), guardado em <c>tools/ia/tempos.json</c>. Antes da primeira vez, um valor inicial medido no PC de
/// desenvolvimento. A voz guarda o tempo por fala; a modelagem do esqueleto (sem IA) não conta.
/// </summary>
public sealed class IaTempos
{
    private static readonly Dictionary<IaEtapa, double> Inicial = new()
    {
        [IaEtapa.Ideacao] = 9, [IaEtapa.Imagens] = 60, [IaEtapa.Modelagem] = 25, [IaEtapa.Audio] = 3,
    };

    private readonly string _path;
    private readonly Dictionary<string, double> _s;

    public IaTempos(string path)
    {
        _path = path;
        _s = new(StringComparer.Ordinal);
        try
        {
            if (File.Exists(path)) _s = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(path)) ?? _s;
        }
        catch (JsonException)
        {
            // arquivo quebrado: começa de novo com os valores iniciais
        }
    }

    /// <summary>Segundos esperados para a etapa (a voz: por fala).</summary>
    public double Esperado(IaEtapa e) => _s.TryGetValue(e.ToString(), out double v) ? v : Inicial[e];

    /// <summary>Registra quanto a etapa levou agora (a voz: dividido pelo número de falas) e grava.</summary>
    public void Registrar(IaEtapa e, double segundos, int unidades = 1)
    {
        double v = segundos / Math.Max(1, unidades);
        string k = e.ToString();
        _s[k] = _s.TryGetValue(k, out double old) ? old * 0.4 + v * 0.6 : v;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_s));
        }
        catch (IOException)
        {
            // sem gravar: na próxima vez usa o que tinha
        }
    }

    /// <summary>
    /// O tempo que falta: na etapa atual, a mistura de duas contas, pesada pela fração feita: o esperado desta máquina
    /// menos o que já passou (vale mais no começo) e o que o progresso real indica (tempo ÷ fração, vale mais no fim);
    /// assim o número não pula quando a IA demora para carregar e depois anda rápido. Mais o esperado das etapas que
    /// ainda vêm. Nunca negativo.
    /// </summary>
    public static double Restante(double esperadoAtual, double decorrido, double fracao, double esperadoDepois)
    {
        double pelaMedia = Math.Max(esperadoAtual - decorrido, esperadoAtual * 0.1);
        double w = Math.Clamp(fracao, 0, 1);
        double peloProgresso = w > 0.01 ? decorrido / w - decorrido : pelaMedia;
        return Math.Max(0, (1 - w) * pelaMedia + w * peloProgresso) + esperadoDepois;
    }

    /// <summary>"1 min 05 s", "12 s".</summary>
    public static string Texto(double segundos)
    {
        int s = (int)Math.Ceiling(Math.Max(0, segundos));
        return s >= 60 ? string.Create(CultureInfo.InvariantCulture, $"{s / 60} min {s % 60:00} s") : string.Create(CultureInfo.InvariantCulture, $"{s} s");
    }

    private static readonly Regex Passo = new(@"\|\s*(\d+)/(\d+)\s*-\s*[0-9.]+\s*(s/it|it/s)", RegexOptions.Compiled);
    private static readonly Regex Carga = new(@"\|\s*\d+/\d+\s*-\s*[0-9.]+\s*[KMG]?B/s", RegexOptions.Compiled);
    private static readonly Regex Marca = new(@"^PROGRESSO\s+([0-9.]+)\s*(.*)$", RegexOptions.Compiled);

    /// <summary>
    /// Lê uma linha de progresso da IA. No stable-diffusion.cpp, só a barra dos passos ("|=====> | 2/4 - 3.1s/it") mexe
    /// na fração (25% → 90%: antes vem a carga do modelo, depois a decodificação); as barras de carga ("| 180/219 -
    /// 400MB/s") só trocam o texto (fração null). Nos nossos trabalhadores, a marca "PROGRESSO 0.6 malha". Devolve a
    /// fração (ou null = só o texto) e o texto; null = a linha não diz nada.
    /// </summary>
    public static (double? Fracao, string Texto)? LerLinha(string linha)
    {
        Match m = Marca.Match(linha.Trim());
        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double f)) return (Math.Clamp(f, 0, 1), m.Groups[2].Value.Trim());
        m = Passo.Match(linha);
        if (m.Success)
        {
            int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (b > 0 && a <= b) return (0.25 + 0.65 * a / b, $"passo {a}/{b}");
        }
        if (Carga.IsMatch(linha)) return (null, "carregando o modelo");
        return null;
    }
}
