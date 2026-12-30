using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Uma marca da linha do tempo de uma cena cinematográfica (item 49h; o <c>CinMarca</c> da engine, cinematica.h). O tipo
/// diz quais campos valem: <c>camera</c> (a posição e o alvo), <c>fala</c> (quem, o texto, os segundos e a voz),
/// <c>andar</c> (a entidade, o ponto x/z e os segundos), <c>estado</c> (a entidade e o estado), <c>escuro</c> (o alfa e
/// os segundos), <c>musica</c> (o volume), <c>filme</c> (o nome do filme da aba 🎬 Filme 3D no texto e a âncora: x, z e os
/// graus; item 54d), <c>flash</c> (o alfa do branco no começo e os segundos até sumir; item 57, a pista do flash do
/// Filme 3D) e <c>fim</c>.
/// </summary>
public sealed class MarcaCinematica
{
    /// <summary>O tempo da marca, em segundos desde o começo da cena.</summary>
    public float T { get; set; }
    public string Tipo { get; set; } = "camera";
    /// <summary>A câmera: x, y, z da posição e x, y, z do ponto para onde ela olha (metros do jogo, Y para cima).</summary>
    public float[] Camera { get; set; } = [0, 2, -5, 0, 1, 0];
    public string Quem { get; set; } = "";
    public string Texto { get; set; } = "";
    /// <summary>O caminho do .VAG da voz no disco (ex.: VOZ/F1.VAG); vazio = só a legenda.</summary>
    public string Voz { get; set; } = "";
    /// <summary>Quanto dura: a fala na tela, o andar até o ponto, o escurecer.</summary>
    public float Segundos { get; set; } = 2;
    /// <summary>A entidade do andar e do estado: o número (1, 2, ...) ou o nome da variável do Lua que guarda o número.</summary>
    public string Entidade { get; set; } = "";
    public float X { get; set; }
    public float Z { get; set; }
    public string Estado { get; set; } = "parado";
    /// <summary>O escuro: 0 = a tela normal, 128 = preta. O flash: o branco no começo (0 a 128).</summary>
    public float Alfa { get; set; } = 128;
    /// <summary>O volume da música na cena (0 a 100, vezes o das opções; volta a 100 no fim da cena).</summary>
    public int Volume { get; set; } = 100;
    /// <summary>A música: a faixa para trocar (o nome do .mid de assets/musica, item 49i), com 1 s de fade; vazio = só o volume.</summary>
    public string Faixa { get; set; } = "";
    /// <summary>O filme (item 54d): para onde o jogador olha na âncora (graus; 0 = +Z).</summary>
    public float Graus { get; set; }
}

/// <summary>Uma cena cinematográfica: o nome (o que o <c>cinematica_tocar</c> e o <c>cinematica_fim</c> recebem) e as marcas.</summary>
public sealed class Cinematica
{
    public string Nome { get; set; } = "";
    public List<MarcaCinematica> Marcas { get; set; } = [];
}

/// <summary>
/// As cenas cinematográficas do jogo de PS2 (item 49h): montadas na aba 🎬 Cinemáticas do Studio e gravadas no
/// <c>cinematicas.json</c>. Na compilação viram, no fim do script, a tabela <c>CINEMATICAS</c> (uma função por cena, para
/// as entidades serem lidas na hora de tocar) e a <c>function cinematica_tocar(nome)</c>, que chama o
/// <c>ps2.cinematica</c> da engine (cinematica.c). No fim de cada uma, a engine chama o <c>cinematica_fim(nome)</c> do jogo.
/// </summary>
public static partial class Ps2Cinematicas
{
    public const string Arquivo = "cinematicas.json";
    /// <summary>Os limites da engine (cinematica.h): CIN_MARCAS, o texto da fala (CIN_TEXTO - 1 bytes) e a voz (39 bytes).</summary>
    public const int MarcasMax = 64, TextoMax = 95, VozMax = 39, NomeMax = 31;
    public const float TempoMax = 600;

    public static IReadOnlyList<string> Tipos { get; } = ["camera", "fala", "andar", "estado", "escuro", "musica", "filme", "flash", "fim"];
    /// <summary>Os estados que o ps2.cinematica entende (o clipe do ator vem do estado).</summary>
    public static IReadOnlyList<string> Estados { get; } = ["parado", "olhar", "andar", "perseguir", "atacar", "dano", "morto"];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [GeneratedRegex(@"^([0-9]+|[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*)$")]
    private static partial Regex EntidadeValida();

    public static List<Cinematica> Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return [];
        return JsonSerializer.Deserialize<List<Cinematica>>(File.ReadAllText(p), Json) ?? [];
    }

    public static void Salvar(string projectDir, IEnumerable<Cinematica> cenas) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(cenas.ToList(), Json));

    /// <summary>O texto que a legenda mostra ("quem: texto"), numa linha.</summary>
    public static string Legenda(MarcaCinematica m)
    {
        string t = m.Texto.Replace("\r", "", StringComparison.Ordinal).Replace('\n', ' ').Trim();
        return m.Quem.Trim().Length > 0 ? m.Quem.Trim() + ": " + t : t;
    }

    /// <summary>Quanto a cena dura, como a engine conta: a marca de fim ou o fim da última coisa que dura.</summary>
    public static float Duracao(Cinematica c)
    {
        MarcaCinematica? fim = c.Marcas.Where(m => m.Tipo == "fim").OrderBy(m => m.T).FirstOrDefault();
        if (fim != null) return fim.T;
        return c.Marcas.Count == 0 ? 0 : c.Marcas.Max(m => m.T + (m.Tipo is "fala" or "andar" or "escuro" or "flash" ? Math.Max(0, m.Segundos) : 0));
    }

    /// <summary>Os erros (a cena não entraria no jogo) e os avisos.</summary>
    public static (List<string> Erros, List<string> Avisos) Validar(IReadOnlyList<Cinematica> cenas)
    {
        var erros = new List<string>();
        var avisos = new List<string>();
        var nomes = new HashSet<string>(StringComparer.Ordinal);
        foreach (Cinematica c in cenas)
        {
            string q = $"a cena \"{c.Nome}\"";
            if (string.IsNullOrWhiteSpace(c.Nome)) erros.Add("uma cena está sem nome.");
            else if (Encoding.UTF8.GetByteCount(c.Nome) > NomeMax) erros.Add($"{q}: o nome passa de {NomeMax} letras.");
            else if (!nomes.Add(c.Nome)) erros.Add($"{q} aparece duas vezes.");
            if (c.Marcas.Count == 0) erros.Add($"{q} não tem marcas.");
            if (c.Marcas.Count > MarcasMax) erros.Add($"{q} tem {c.Marcas.Count} marcas; o máximo é {MarcasMax}.");
            if (c.Marcas.Count > 0 && !c.Marcas.Any(m => m.Tipo == "camera")) avisos.Add($"{q} não tem câmera: fica a câmera do jogo (só as faixas pretas).");
            for (int i = 0; i < c.Marcas.Count; i++)
            {
                MarcaCinematica m = c.Marcas[i];
                string qm = $"{q}, marca {i + 1} ({m.Tipo} em {m.T.ToString("0.##", CultureInfo.InvariantCulture)} s)";
                if (!Tipos.Contains(m.Tipo)) erros.Add($"{qm}: o tipo não existe (vale {string.Join(", ", Tipos)}).");
                if (!(m.T >= 0) || m.T > TempoMax) erros.Add($"{qm}: o tempo vai de 0 a {TempoMax} s.");
                switch (m.Tipo)
                {
                    case "camera":
                        if (m.Camera.Length != 6) erros.Add($"{qm}: a câmera precisa de 6 números (a posição e o alvo).");
                        else if (Math.Abs(m.Camera[0] - m.Camera[3]) + Math.Abs(m.Camera[1] - m.Camera[4]) + Math.Abs(m.Camera[2] - m.Camera[5]) < 1e-3f)
                            erros.Add($"{qm}: a câmera está no mesmo ponto do alvo (não dá para saber para onde olha).");
                        break;
                    case "fala":
                        if (Legenda(m).Length == 0) erros.Add($"{qm}: a fala está sem texto.");
                        else if (Encoding.UTF8.GetByteCount(Legenda(m)) > TextoMax) erros.Add($"{qm}: \"quem: texto\" passa de {TextoMax} bytes (a legenda da engine).");
                        if (!(m.Segundos > 0)) erros.Add($"{qm}: a fala precisa durar mais de 0 s.");
                        if (Encoding.UTF8.GetByteCount(m.Voz) > VozMax) erros.Add($"{qm}: o caminho da voz passa de {VozMax} letras.");
                        else if (m.Voz.Length > 0 && !m.Voz.EndsWith(".VAG", StringComparison.OrdinalIgnoreCase)) avisos.Add($"{qm}: a voz \"{m.Voz}\" não é um .VAG (o voz.c só toca VAG).");
                        break;
                    case "andar":
                    case "estado":
                        if (!EntidadeValida().IsMatch(m.Entidade.Trim())) erros.Add($"{qm}: a entidade tem de ser o número (1, 2, ...) ou o nome da variável do Lua que guarda o número.");
                        if (m.Tipo == "andar" && !(m.Segundos > 0)) erros.Add($"{qm}: o andar precisa durar mais de 0 s.");
                        if (m.Tipo == "estado" && !Estados.Contains(m.Estado)) erros.Add($"{qm}: o estado \"{m.Estado}\" não existe (vale {string.Join(", ", Estados)}).");
                        break;
                    case "escuro":
                        if (m.Alfa is < 0 or > 128) erros.Add($"{qm}: o alfa do escuro vai de 0 (normal) a 128 (preto).");
                        if (m.Segundos < 0) erros.Add($"{qm}: o escurecer não tem tempo negativo.");
                        break;
                    case "flash":
                        if (!(m.Alfa > 0) || m.Alfa > 128) erros.Add($"{qm}: o branco do flash vai de mais de 0 até 128 (a tela toda branca).");
                        if (!(m.Segundos > 0)) erros.Add($"{qm}: o flash precisa de mais de 0 s para sumir.");
                        break;
                    case "filme":
                        if (!Filme3d.Filme3dArquivo.NomeValidoPublico(m.Texto.Trim())) erros.Add($"{qm}: o filme tem de ser o nome de um filme da aba Filme 3D (minúsculas, números e _).");
                        if (!float.IsFinite(m.X) || !float.IsFinite(m.Z) || !float.IsFinite(m.Graus)) erros.Add($"{qm}: a âncora do filme precisa de x, z e graus.");
                        break;
                    case "musica":
                        if (m.Volume is < 0 or > 100) erros.Add($"{qm}: o volume vai de 0 a 100.");
                        if (m.Faixa.Trim().Length > 0 && !Ps2Compositor.NomeDeFaixaValido(m.Faixa.Trim()))
                            erros.Add($"{qm}: a faixa \"{m.Faixa}\" tem de ser o nome de um .mid de assets/musica (minúsculas, números e _).");
                        break;
                }
            }
            MarcaCinematica? fim = c.Marcas.Where(m => m.Tipo == "fim").OrderBy(m => m.T).FirstOrDefault();
            if (fim != null && c.Marcas.Any(m => m.Tipo != "fim" && m.T > fim.T))
                avisos.Add($"{q}: há marcas depois do fim ({fim.T.ToString("0.##", CultureInfo.InvariantCulture)} s); elas só valem se o jogador apertar Start (pular).");
        }
        return (erros, avisos);
    }

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Str(string s) =>
        "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal) + "\"";

    private static string Marca(MarcaCinematica m)
    {
        string t = "t = " + F(m.T) + ", ";
        string ent = m.Entidade.Trim();
        return "{" + t + m.Tipo switch
        {
            // P37: a marca de câmera com o texto "curva" vai até a próxima pela curva (cinematica.c, Cin_Curva)
            "camera" => "camera = {" + string.Join(", ", m.Camera.Select(F)) + (m.Texto.Trim() == "curva" ? ", \"curva\"" : "") + "}",
            "fala" => "fala = {" + Str(m.Quem.Trim()) + ", " + Str(m.Texto.Trim()) + ", " + F(m.Segundos) + (m.Voz.Length > 0 ? ", " + Str(m.Voz) : "") + "}",
            "andar" => "andar = {" + ent + ", " + F(m.X) + ", " + F(m.Z) + ", " + F(m.Segundos) + "}",
            "filme" => "filme = {" + Str(m.Texto.Trim()) + ", " + F(m.X) + ", " + F(m.Z) + ", " + F(m.Graus) + "}",
            "estado" => "estado = {" + ent + ", " + Str(m.Estado) + "}",
            "escuro" => "escuro = {" + F(m.Alfa) + ", " + F(m.Segundos) + "}",
            "flash" => "flash = {" + F(m.Alfa) + ", " + F(m.Segundos) + "}",
            "musica" => m.Faixa.Trim().Length > 0
                ? "musica = {" + Str(m.Faixa.Trim()) + ", " + m.Volume.ToString(CultureInfo.InvariantCulture) + "}"
                : "musica = " + m.Volume.ToString(CultureInfo.InvariantCulture),
            _ => "fim = true",
        } + "}";
    }

    /// <summary>
    /// O Lua das cenas (vazio sem cenas): a tabela <c>CINEMATICAS</c> e a <c>function cinematica_tocar(nome)</c>. Com erro
    /// de validação nada entra (os problemas vão para a lista).
    /// </summary>
    public static string Lua(IReadOnlyList<Cinematica> cenas, List<string>? problemas = null)
    {
        if (cenas.Count == 0) return "";
        var (erros, _) = Validar(cenas);
        if (erros.Count > 0)
        {
            problemas?.AddRange(erros.Select(e => $"{Arquivo}: {e} As cenas não entram no jogo."));
            return "";
        }
        var sb = new StringBuilder();
        sb.Append("\n-- AUTO-GERADO pelo PS1 Engine Studio (Ps2Cinematicas.Lua): as cenas do cinematicas.json; toque com cinematica_tocar(nome).\n");
        sb.Append("CINEMATICAS = CINEMATICAS or {}\n");
        foreach (Cinematica c in cenas)
        {
            sb.Append("CINEMATICAS[").Append(Str(c.Nome)).Append("] = function() return {\n");
            foreach (MarcaCinematica m in c.Marcas) sb.Append("  ").Append(Marca(m)).Append(",\n");
            sb.Append("} end\n");
        }
        sb.Append("function cinematica_tocar(nome)\n");
        sb.Append("  local f = CINEMATICAS[nome]\n");
        sb.Append("  if not f then ps2.log(\"cinematica: a cena \" .. tostring(nome) .. \" nao existe\") return 0 end\n");
        sb.Append("  return ps2.cinematica(nome, f())\n");
        sb.Append("end\n");
        return sb.ToString();
    }
}
