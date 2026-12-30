using System.Text.Json;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O que a janela do PS2 lembra desta máquina, fora do ps2projeto.json (08/11/2026, reescrito na DT-452): o IP do console
/// (ps2link), o IP do celular da captura, a porta e o UPnP da partida online. Fica em <c>studio_local.json</c> na pasta
/// do projeto: o build não lê (não vai para o disco). A leitura é tolerante: arquivo que falta, JSON quebrado ou um campo
/// com o tipo errado dão os valores vazios, sem erro, porque nada aqui impede de abrir o projeto.
/// </summary>
public sealed class Ps2StudioLocal
{
    public const string Arquivo = "studio_local.json";

    public string? ConsoleIp { get; set; }
    public string? CelularIp { get; set; }
    public decimal? Porta { get; set; }
    public bool? Upnp { get; set; }

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static Ps2StudioLocal Ler(string pasta)
    {
        string arq = Path.Combine(pasta, Arquivo);
        try
        {
            return File.Exists(arq) ? JsonSerializer.Deserialize<Ps2StudioLocal>(File.ReadAllText(arq), Opcoes) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new();
        }
    }

    /// <summary>Muda só os campos passados (null = fica como está). Devolve false se não conseguiu gravar (pasta só de leitura).</summary>
    public static bool Gravar(string pasta, string? consoleIp = null, string? celularIp = null, decimal? porta = null, bool? upnp = null)
    {
        Ps2StudioLocal l = Ler(pasta);
        l.ConsoleIp = consoleIp ?? l.ConsoleIp;
        l.CelularIp = celularIp ?? l.CelularIp;
        l.Porta = porta ?? l.Porta;
        l.Upnp = upnp ?? l.Upnp;
        try
        {
            File.WriteAllText(Path.Combine(pasta, Arquivo), JsonSerializer.Serialize(l, Opcoes));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
