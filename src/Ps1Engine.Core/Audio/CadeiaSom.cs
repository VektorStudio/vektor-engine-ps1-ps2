using System.Text.Json;

namespace Ps1Engine.Core.Audio;

/// <summary>Um passo da cadeia do editor de som: a ferramenta, o trecho (começo = fim: o som inteiro) e o valor dela.</summary>
public sealed record PassoSom(string Op, int Ini = 0, int Fim = 0, double Valor = 0, string? Extra = null);

/// <summary>
/// A cadeia não destrutiva do editor de som (VZ3, 28/11/2026): os passos feitos no som ficam numa lista, gravada em
/// <c>&lt;nome&gt;.cadeia.json</c> ao lado do WAV, e a gravação bruta fica intacta em <c>bruto/&lt;nome&gt;.wav</c>; abrir
/// de novo refaz o som pela bruta e pelos passos. A mesma cadeia vale para muitos sons (<see cref="Lote"/>), se ela só
/// tiver passos do som inteiro (um trecho em amostras não serve para outro som).
/// </summary>
public sealed class CadeiaSom
{
    public const string PastaBruto = "bruto";
    public static readonly string[] Ops = ["cortar", "apagar", "silenciar", "volume", "normalizar", "entrada", "saida", "inverter", "tom", "voz_limpar", "voz_preset"];
    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true };

    public List<PassoSom> Passos { get; init; } = [];

    /// <summary>Só passos do som inteiro: a cadeia serve para o lote.</summary>
    public bool SoSomInteiro => Passos.All(p => p.Ini == p.Fim);

    public static void Aplicar(SomEditavel s, PassoSom p)
    {
        switch (p.Op)
        {
            case "cortar": s.Cortar(p.Ini, p.Fim); break;
            case "apagar": s.Apagar(p.Ini, p.Fim); break;
            case "silenciar": s.Silenciar(p.Ini, p.Fim); break;
            case "volume": s.Volume(p.Ini, p.Fim, p.Valor); break;
            case "normalizar": s.Normalizar(p.Ini, p.Fim); break;
            case "entrada": s.Suave(p.Ini, p.Fim, true); break;
            case "saida": s.Suave(p.Ini, p.Fim, false); break;
            case "inverter": s.Inverter(p.Ini, p.Fim); break;
            case "tom": s.Tom((int)p.Valor); break;
            case "voz_limpar": s.LimparVoz(); break;
            case "voz_preset": s.AplicarEfeitoVoz(p.Extra ?? "limpo"); break;
            default: throw new ArgumentException($"passo desconhecido: {p.Op} (há {string.Join(", ", Ops)})");
        }
    }

    /// <summary>A cadeia inteira numa cópia da bruta (a bruta não muda).</summary>
    public SomEditavel AplicarEm(short[] bruta, int taxa)
    {
        var s = new SomEditavel((short[])bruta.Clone(), taxa);
        foreach (PassoSom p in Passos) Aplicar(s, p);
        return s;
    }

    public string Json() => JsonSerializer.Serialize(Passos, Opcoes);

    public static CadeiaSom Ler(string json) => new() { Passos = JsonSerializer.Deserialize<List<PassoSom>>(json) ?? [] };

    public static string ArquivoCadeia(string pasta, string nome) => Path.Combine(pasta, nome + ".cadeia.json");
    public static string ArquivoBruto(string pasta, string nome) => Path.Combine(pasta, PastaBruto, nome + ".wav");

    /// <summary>
    /// Grava o som pronto (<c>&lt;nome&gt;.wav</c>), a cadeia e a bruta (a de quem chama: a gravação ou o WAV aberto,
    /// nunca o som pronto).
    /// </summary>
    public void Gravar(string pasta, string nome, short[] bruta, int taxa, SomEditavel pronto)
    {
        Directory.CreateDirectory(Path.Combine(pasta, PastaBruto));
        File.WriteAllBytes(ArquivoBruto(pasta, nome), SomEditavel.Wav(bruta, taxa));
        File.WriteAllText(ArquivoCadeia(pasta, nome), Json());
        File.WriteAllBytes(Path.Combine(pasta, nome + ".wav"), pronto.Wav());
    }

    /// <summary>
    /// A cadeia em cada WAV, gravando o pronto em <paramref name="saida"/> com o mesmo nome (o original não muda).
    /// Recusa a cadeia com trecho. Devolve quantos saíram e os que não abriram.
    /// </summary>
    public (int Feitos, List<string> Erros) Lote(IEnumerable<string> wavs, string saida)
    {
        if (!SoSomInteiro) throw new InvalidOperationException("a cadeia tem passos num trecho: no lote só valem os passos do som inteiro");
        Directory.CreateDirectory(saida);
        int feitos = 0;
        var erros = new List<string>();
        foreach (string w in wavs)
        {
            try
            {
                SomEditavel s = SomEditavel.Abrir(w);
                File.WriteAllBytes(Path.Combine(saida, Path.GetFileName(w)), AplicarEm(s.Pcm, s.Taxa).Wav());
                feitos++;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
            {
                erros.Add($"{Path.GetFileName(w)}: {e.Message}");
            }
        }
        return (feitos, erros);
    }
}
