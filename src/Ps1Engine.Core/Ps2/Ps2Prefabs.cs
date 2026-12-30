using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Os prefabs da 🏠 Cena do PS2 (08/11/2026, a reescrita da DT-452): um grupo de objetos de uma sala guardado em
/// <c>prefabs/&lt;nome&gt;.json</c> do projeto, para pôr de novo noutro lugar ou noutra sala. É só do Studio: o jogo não lê
/// esses arquivos (o grupo posto vira objetos comuns da sala, no cena.json).
/// <para>As posições ficam relativas ao ponto de apoio do grupo: o meio em X e Z e o mais baixo em Y (o pé do grupo).
/// Pôr o prefab num ponto põe esse apoio no ponto; o giro e o tamanho de cada objeto não mudam.</para>
/// </summary>
public static partial class Ps2Prefabs
{
    public const string Pasta = "prefabs";
    public const string Extensao = ".json";
    public const int VersaoArquivo = 1;

    /// <summary>O nome do arquivo: de 1 a 31 letras minúsculas, números, _ ou - (o mesmo tamanho dos nomes da cena).</summary>
    public static bool NomeValido(string nome) => NomeRegex().IsMatch(nome);

    [GeneratedRegex("^[a-z0-9_-]{1,31}$")]
    private static partial Regex NomeRegex();

    public static string Caminho(string projectDir, string nome) => Path.Combine(projectDir, Pasta, nome + Extensao);

    /// <summary>Os nomes dos prefabs do projeto, em ordem.</summary>
    public static List<string> Listar(string projectDir)
    {
        string dir = Path.Combine(projectDir, Pasta);
        if (!Directory.Exists(dir)) return [];
        return [.. Directory.EnumerateFiles(dir, "*" + Extensao)
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .Where(NomeValido)
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>O ponto de apoio do grupo: o meio da caixa em X e Z e o Y mais baixo.</summary>
    public static (float X, float Y, float Z) Apoio(IReadOnlyCollection<ObjetoCena> objetos)
    {
        if (objetos.Count == 0) return (0, 0, 0);
        float x0 = objetos.Min(o => o.X), x1 = objetos.Max(o => o.X);
        float z0 = objetos.Min(o => o.Z), z1 = objetos.Max(o => o.Z);
        return ((x0 + x1) / 2, objetos.Min(o => o.Y), (z0 + z1) / 2);
    }

    /// <summary>Grava o grupo (posições relativas ao apoio). ArgumentException: nome inválido ou grupo vazio.</summary>
    public static void Gravar(string projectDir, string nome, IReadOnlyCollection<ObjetoCena> objetos)
    {
        if (!NomeValido(nome)) throw new ArgumentException($"O nome do prefab \"{nome}\" não serve: de 1 a 31 letras minúsculas, números, _ ou -.");
        if (objetos.Count == 0) throw new ArgumentException("O prefab precisa de pelo menos um objeto.");
        if (objetos.Count > Ps2Cena.ObjetosPorSala) throw new ArgumentException($"O prefab tem {objetos.Count} objetos; uma sala aceita {Ps2Cena.ObjetosPorSala}.");
        var (ax, ay, az) = Apoio(objetos);
        var arquivo = new Arquivo
        {
            Versao = VersaoArquivo,
            Objetos = [.. objetos.Select(o => Copia(o, o.X - ax, o.Y - ay, o.Z - az))],
        };
        Directory.CreateDirectory(Path.Combine(projectDir, Pasta));
        File.WriteAllText(Caminho(projectDir, nome), JsonSerializer.Serialize(arquivo, Opcoes));
    }

    /// <summary>Lê o prefab (posições relativas). FileNotFoundException se não existe; InvalidDataException se o arquivo não é um prefab.</summary>
    public static List<ObjetoCena> Ler(string projectDir, string nome)
    {
        string p = Caminho(projectDir, nome);
        if (!File.Exists(p)) throw new FileNotFoundException($"O prefab \"{nome}\" não está em {Pasta}/.", p);
        Arquivo? a;
        try
        {
            a = JsonSerializer.Deserialize<Arquivo>(File.ReadAllText(p), Opcoes);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{Pasta}/{nome}{Extensao} não é um prefab: {e.Message}", e);
        }
        if (a == null || a.Versao != VersaoArquivo) throw new InvalidDataException($"{Pasta}/{nome}{Extensao}: versão {a?.Versao} desconhecida (esta é a {VersaoArquivo}).");
        if (a.Objetos.Any(o => string.IsNullOrWhiteSpace(o.Modelo))) throw new InvalidDataException($"{Pasta}/{nome}{Extensao}: um objeto está sem modelo.");
        return a.Objetos;
    }

    /// <summary>Cópias do grupo com o apoio no ponto dado (metros, Y para cima).</summary>
    public static List<ObjetoCena> Colocar(IEnumerable<ObjetoCena> prefab, float x, float y, float z) =>
        [.. prefab.Select(o => Copia(o, o.X + x, o.Y + y, o.Z + z))];

    private static ObjetoCena Copia(ObjetoCena o, float x, float y, float z) =>
        new() { Modelo = o.Modelo, X = x, Y = y, Z = z, Giro = o.Giro, Escala = o.Escala, Colide = o.Colide };

    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed class Arquivo
    {
        public int Versao { get; set; }
        public List<ObjetoCena> Objetos { get; set; } = [];
    }
}
