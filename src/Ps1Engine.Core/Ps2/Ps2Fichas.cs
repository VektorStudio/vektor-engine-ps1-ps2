using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2;

/// <summary>A ficha de um inimigo (MJ9): o que o spawn usa quando o ponto não diz (0 ou vazio = o da ficha).</summary>
public sealed class FichaInimigo
{
    /// <summary>"npc", "mob" ou "chefe".</summary>
    public string Tipo { get; set; } = "mob";
    public int Hp { get; set; }
    public float Visao { get; set; }
    public float Alcance { get; set; }
    public float Velocidade { get; set; }
    /// <summary>Os quadros entre dois ataques.</summary>
    public int Ataque { get; set; }
    /// <summary>O ator animado do atores.json.</summary>
    public string Ator { get; set; } = "";
}

/// <summary>O controlador do jogador (MJ9): o que o iniciar() do jogo liga antes de tudo (0 = não mexe).</summary>
public sealed class FichaJogador
{
    /// <summary>m/s, de 0 a 6 (o ps2.velocidade).</summary>
    public float Velocidade { get; set; }
    /// <summary>A corrida cheia em segundos (o ps2.folego).</summary>
    public float Folego { get; set; }
    /// <summary>O degrau que sobe andando, de 0 a 0,5 m (o ps2.degrau).</summary>
    public float Degrau { get; set; }
}

/// <summary>O <c>fichas.json</c> do projeto.</summary>
public sealed class Fichas
{
    public Dictionary<string, FichaInimigo> Inimigos { get; set; } = [];
    /// <summary>As armas e os itens: os campos que o jogo quiser (números, textos, sim/não), lidos no Lua por FICHAS.armas.x.</summary>
    public Dictionary<string, Dictionary<string, JsonElement>> Armas { get; set; } = [];
    public Dictionary<string, Dictionary<string, JsonElement>> Itens { get; set; } = [];
    public FichaJogador? Jogador { get; set; }
}

/// <summary>
/// MJ9 (28/11/2026): os componentes por dado, sem C novo por jogo. O <c>fichas.json</c> do projeto tem as fichas dos
/// inimigos (o spawn com <c>"ficha": "zumbi"</c> pega a vida, a visão, o alcance, a velocidade, o ataque e o ator dela), as
/// armas e os itens (a tabela <c>FICHAS</c> no Lua do jogo) e o controlador do jogador (a velocidade, o fôlego e o degrau
/// postos no iniciar). O build junta no fim do script, como os spawns e a cena.
/// </summary>
public static class Ps2Fichas
{
    public const string Arquivo = "fichas.json";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, PropertyNameCaseInsensitive = true };

    /// <summary>As fichas do projeto (sem o arquivo: vazias). O JSON quebrado vai para os problemas.</summary>
    public static Fichas Ler(string projectDir, List<string>? problemas = null)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return new Fichas();
        try
        {
            return JsonSerializer.Deserialize<Fichas>(File.ReadAllText(p), Json) ?? new Fichas();
        }
        catch (JsonException e)
        {
            problemas?.Add($"{Arquivo}: não deu para ler ({e.Message}). As fichas não entram no jogo.");
            return new Fichas();
        }
    }

    public static void Salvar(string projectDir, Fichas f) => File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(f, Json));

    /// <summary>Completa cada ponto com a ficha dele (o que o ponto já diz fica). A ficha que não existe vira problema.</summary>
    public static void Aplicar(IReadOnlyList<PontoSpawn> pontos, Fichas f, List<string>? problemas = null)
    {
        foreach (PontoSpawn p in pontos)
        {
            if (string.IsNullOrWhiteSpace(p.Ficha)) continue;
            if (!f.Inimigos.TryGetValue(p.Ficha.Trim(), out FichaInimigo? fi))
            {
                problemas?.Add($"{Ps2Spawns.Arquivo}: o spawn \"{p.Nome}\" pede a ficha \"{p.Ficha}\", que não está no {Arquivo}.");
                continue;
            }
            if (p.Tipo == "mob") p.Tipo = fi.Tipo;
            if (p.Hp == 0) p.Hp = fi.Hp;
            if (p.Visao == 0) p.Visao = fi.Visao;
            if (p.Alcance == 0) p.Alcance = fi.Alcance;
            if (p.Velocidade == 0) p.Velocidade = fi.Velocidade;
            if (p.Ataque == 0) p.Ataque = fi.Ataque;
            if (p.Ator.Length == 0) p.Ator = fi.Ator;
        }
    }

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Texto(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "\"";

    /// <summary>Um nome que vira chave do Lua ("pistola" ou ["faca de caça"]).</summary>
    private static string Chave(string k) =>
        k.Length > 0 && (char.IsAsciiLetter(k[0]) || k[0] == '_') && k.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? k : "[" + Texto(k) + "]";

    private static string Valor(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble().ToString("0.######", CultureInfo.InvariantCulture),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.String => Texto(v.GetString()!),
        JsonValueKind.Array => "{ " + string.Join(", ", v.EnumerateArray().Select(Valor)) + " }",
        JsonValueKind.Object => "{ " + string.Join(", ", v.EnumerateObject().Select(c => $"{Chave(c.Name)} = {Valor(c.Value)}")) + " }",
        _ => "nil",
    };

    private static void Tabela(StringBuilder sb, string nome, Dictionary<string, Dictionary<string, JsonElement>> d)
    {
        sb.Append("  ").Append(nome).Append(" = {\n");
        foreach (var (k, campos) in d)
            sb.Append("    ").Append(Chave(k)).Append(" = { ").Append(string.Join(", ", campos.Select(c => $"{Chave(c.Key)} = {Valor(c.Value)}"))).Append(" },\n");
        sb.Append("  },\n");
    }

    /// <summary>O Lua das fichas: a tabela FICHAS e o controlador do jogador no iniciar (vazio sem fichas).</summary>
    public static string Lua(Fichas f)
    {
        if (f.Inimigos.Count == 0 && f.Armas.Count == 0 && f.Itens.Count == 0 && f.Jogador == null) return "";
        var sb = new StringBuilder("\n-- AUTO-GERADO pelo PS1 Engine Studio (Ps2Fichas.Lua): as fichas do fichas.json.\nFICHAS = {\n");
        Tabela(sb, "armas", f.Armas);
        Tabela(sb, "itens", f.Itens);
        sb.Append("  inimigos = {\n");
        foreach (var (k, i) in f.Inimigos)
            sb.Append(CultureInfo.InvariantCulture,
                $"    {Chave(k)} = {{ tipo = {Texto(i.Tipo)}, hp = {i.Hp}, visao = {F(i.Visao)}, alcance = {F(i.Alcance)}, velocidade = {F(i.Velocidade)}, ataque = {i.Ataque}, ator = {Texto(i.Ator)} }},\n");
        sb.Append("  },\n}\n");
        if (f.Jogador is { } j && (j.Velocidade > 0 || j.Folego > 0 || j.Degrau > 0))
        {
            sb.Append("local _iniciar_antes_das_fichas = iniciar\nfunction iniciar(...)\n");
            if (j.Velocidade > 0) sb.Append("  ps2.velocidade(").Append(F(Math.Min(6, j.Velocidade))).Append(")\n");
            if (j.Folego > 0) sb.Append("  ps2.folego(").Append(F(j.Folego)).Append(")\n");
            if (j.Degrau > 0) sb.Append("  ps2.degrau(").Append(F(Math.Min(0.5f, j.Degrau))).Append(")\n");
            sb.Append("  if _iniciar_antes_das_fichas then return _iniciar_antes_das_fichas(...) end\nend\n");
        }
        return sb.ToString();
    }
}
