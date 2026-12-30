using System.Text.Json;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Silicon;

namespace Ps1Engine.Core.World;

/// <summary>
/// A ambientação de uma sala do PS1 num lugar só: a atmosfera, a neblina, o clima, a neblina em imagem, as poças, a luz, o eco
/// e os sons. Os campos são os do <c>rooms.json</c>, que o jogo já lê; este módulo não acrescenta nada ao console.
/// </summary>
public sealed class AmbienteSala
{
    public byte Atmosfera { get; set; }
    public float NeblinaPerto { get; set; }
    public float NeblinaLonge { get; set; }
    public int[]? NeblinaCor { get; set; }
    public WorldWeatherDef? Clima { get; set; }
    public bool NeblinaImagem { get; set; }
    public List<float[]>? Pocas { get; set; }
    public WorldLightDef Luz { get; set; } = new();
    public byte Eco { get; set; } = 1;
    /// <summary>false = o build escolhe o eco pelo tamanho da sala; true = vale o <see cref="Eco"/>.</summary>
    public bool EcoManual { get; set; }
    public uint SomAmbiente { get; set; }
    public byte FaixaCd { get; set; }

    public AmbienteSala Clone() => new()
    {
        Atmosfera = Atmosfera, NeblinaPerto = NeblinaPerto, NeblinaLonge = NeblinaLonge, NeblinaCor = NeblinaCor is { } c ? [.. c] : null,
        Clima = Clima is { } w ? new WorldWeatherDef { Tipo = w.Tipo, Intensidade = w.Intensidade, VentoX = w.VentoX, VentoZ = w.VentoZ } : null,
        NeblinaImagem = NeblinaImagem, Pocas = Pocas?.Select(p => (float[])p.Clone()).ToList(), Luz = Luz.Clone(),
        Eco = Eco, EcoManual = EcoManual, SomAmbiente = SomAmbiente, FaixaCd = FaixaCd,
    };

    /// <summary>Os problemas, pelas mesmas regras que o resto da engine usa. Vazio = pode ir para a sala.</summary>
    public List<string> Validar()
    {
        var p = new List<string>();
        if (Atmosfera >= Ps1AtmospherePresets.All.Length) p.Add($"atmosfera: de 0 a {Ps1AtmospherePresets.All.Length - 1}");
        p.AddRange(WorldRoomDef.ValidateFog(NeblinaPerto, NeblinaLonge));
        p.AddRange(WorldRoomDef.ValidateFogColor(NeblinaCor));
        if (Clima != null) p.AddRange(Clima.Validate());
        p.AddRange(WorldRoomDef.ValidatePocas(Pocas));
        p.AddRange(Luz.Validate());
        if (Eco >= SpuReverbPresets.Names.Length) p.Add($"eco: de 0 a {SpuReverbPresets.Names.Length - 1}");
        return p;
    }
}

/// <summary>Uma receita pronta: o nome, o que ela faz e o que ela muda (o que ela não muda continua como está na sala).</summary>
public sealed record ReceitaAmbiente(string Nome, string Descricao, Action<AmbienteSala> Aplicar);

/// <summary>
/// O módulo de ambientação de cena do PS1 (07/11/2026), o que o painel 🌄 da aba do Viewport usa: pôr e tirar cada coisa, as
/// receitas prontas, copiar de outra sala e guardar as receitas do projeto em <c>assets/ambientacao</c>. Os valores das
/// receitas são escolhas de estilo; os limites são os da engine (<see cref="AmbienteSala.Validar"/>).
/// </summary>
public static class Ambientacao
{
    public const string Pasta = "assets/ambientacao";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private static void SemNeblinaPropria(AmbienteSala a)
    {
        a.NeblinaPerto = a.NeblinaLonge = 0;
        a.NeblinaCor = null;
    }

    private static void Chover(AmbienteSala a, WeatherKind tipo, int intensidade, float ventoX, float ventoZ) =>
        a.Clima = new WorldWeatherDef { Tipo = tipo, Intensidade = intensidade, VentoX = ventoX, VentoZ = ventoZ };

    /// <summary>As receitas prontas. A neblina vem das atmosferas da engine (<see cref="Ps1AtmospherePresets.All"/>).</summary>
    public static readonly IReadOnlyList<ReceitaAmbiente> Receitas =
    [
        new("Limpo", "Sem neblina, sem clima e sem neblina em imagem.", a =>
        {
            a.Atmosfera = 0;
            SemNeblinaPropria(a);
            a.Clima = null;
            a.NeblinaImagem = false;
        }),
        new("Neblina densa", "A atmosfera de neblina, sem clima.", a =>
        {
            a.Atmosfera = 1;
            SemNeblinaPropria(a);
            a.Clima = null;
        }),
        new("Escuro", "A atmosfera escura, sem clima.", a =>
        {
            a.Atmosfera = 2;
            SemNeblinaPropria(a);
            a.Clima = null;
        }),
        new("Galpão", "A atmosfera de galpão, sem clima.", a =>
        {
            a.Atmosfera = 3;
            SemNeblinaPropria(a);
            a.Clima = null;
        }),
        new("Chuva", "Chuva média com vento leve; mantém a atmosfera da sala.", a => Chover(a, WeatherKind.Chuva, 60, 2, 0)),
        new("Neve", "Neve fraca, sem vento; mantém a atmosfera da sala.", a => Chover(a, WeatherKind.Neve, 40, 0, 0)),
        new("Folhas no vento", "Poucas folhas com vento; mantém a atmosfera da sala.", a => Chover(a, WeatherKind.Folhas, 25, 3, 1)),
    ];

    /// <summary>A receita pelo nome (sem diferença de maiúsculas); null se não existe.</summary>
    public static ReceitaAmbiente? Receita(string nome) =>
        Receitas.FirstOrDefault(r => string.Equals(r.Nome, nome, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Copia a ambientação de outra sala. A luz vai sem as luzes pontuais (elas têm posição na sala de origem) e as poças não vão
    /// (também são lugares daquela sala).
    /// </summary>
    public static AmbienteSala CopiarDe(AmbienteSala origem, AmbienteSala destino)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(destino);
        AmbienteSala c = origem.Clone();
        c.Pocas = destino.Pocas?.Select(p => (float[])p.Clone()).ToList();
        c.Luz.Points = [.. destino.Luz.Clone().Points];
        return c;
    }

    private static string CaminhoDa(string projectDir, string nome) => Path.Combine(projectDir, Pasta.Replace('/', Path.DirectorySeparatorChar), nome + ".json");

    /// <summary>Nome de receita do projeto: letras, números, espaço, _ e -, de 1 a 40 caracteres.</summary>
    public static bool NomeValido(string nome) =>
        nome.Trim() == nome && nome.Length is > 0 and <= 40 && nome.All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-');

    /// <summary>Guarda a ambientação no projeto para usar em outras salas. As poças e as luzes pontuais não vão: são lugares de uma sala.</summary>
    public static string GravarReceita(string projectDir, string nome, AmbienteSala a)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (!NomeValido(nome)) throw new ArgumentException("Nome de receita: letras, números, espaço, _ e -, até 40 caracteres.", nameof(nome));
        List<string> p = a.Validar();
        if (p.Count > 0) throw new ArgumentException(string.Join("; ", p), nameof(a));
        AmbienteSala c = a.Clone();
        c.Pocas = null;
        c.Luz.Points = [];
        string arq = CaminhoDa(projectDir, nome);
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        File.WriteAllText(arq, JsonSerializer.Serialize(c, Json));
        return arq;
    }

    /// <summary>Os nomes das receitas guardadas no projeto.</summary>
    public static List<string> ReceitasDoProjeto(string projectDir)
    {
        string d = Path.Combine(projectDir, Pasta.Replace('/', Path.DirectorySeparatorChar));
        return Directory.Exists(d) ? [.. Directory.EnumerateFiles(d, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(x => x, StringComparer.Ordinal)] : [];
    }

    /// <summary>Lê uma receita do projeto e confere. Arquivo errado: <see cref="InvalidDataException"/>.</summary>
    public static AmbienteSala LerReceita(string projectDir, string nome)
    {
        AmbienteSala a;
        try
        {
            a = JsonSerializer.Deserialize<AmbienteSala>(File.ReadAllText(CaminhoDa(projectDir, nome)), Json) ?? throw new InvalidDataException("receita vazia");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"A receita {nome} não abre: {e.Message}", e);
        }
        List<string> p = a.Validar();
        if (p.Count > 0) throw new InvalidDataException($"A receita {nome}: {string.Join("; ", p)}");
        return a;
    }

    /// <summary>Aplica uma receita do projeto: as poças e as luzes pontuais da sala ficam.</summary>
    public static AmbienteSala AplicarGravada(AmbienteSala receita, AmbienteSala sala) => CopiarDe(receita, sala);
}
