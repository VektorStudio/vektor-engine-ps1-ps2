using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Fonts;

/// <summary>Uma fonte do jogo: um arquivo TTF/OTF desenhado num tamanho, virando um atlas de 4 bits para a GPU.</summary>
public sealed class GameFontDef
{
    /// <summary>Nome curto (A-Z, 0-9, _; até 8): vira \ASSETS\FONTS\&lt;ID&gt;.TIM.</summary>
    public string Id { get; set; } = "FONTE1";

    public string Name { get; set; } = "Nova fonte";

    /// <summary>"pacote:&lt;pasta&gt;/&lt;arquivo&gt;.ttf" (as fontes livres de tools/fonts) ou o caminho no projeto (fonts/x.ttf).</summary>
    public string Source { get; set; } = "pacote:pressstart2p/PressStart2P-Regular.ttf";

    /// <summary>Tamanho em pixels da tela do PS1 (6 a 40).</summary>
    public int Size { get; set; } = 8;

    /// <summary>Negrito sintético (engrossa o traço).</summary>
    public bool Bold { get; set; }

    /// <summary>Borda suave (tons intermediários na paleta); desligado = pixel puro (fontes de pixel).</summary>
    public bool Smooth { get; set; }

    /// <summary>Contorno em pixels (0 a 2) e a cor dele.</summary>
    public int Outline { get; set; }

    public byte[] OutlineColor { get; set; } = [0, 0, 0];

    public GameFontDef Clone() => new()
    {
        Id = Id, Name = Name, Source = Source, Size = Size, Bold = Bold, Smooth = Smooth, Outline = Outline, OutlineColor = [.. OutlineColor],
    };

    public List<string> Validate()
    {
        var p = new List<string>();
        string who = $"fonte '{Id}'";
        if (string.IsNullOrEmpty(Id) || Id.Length > 8 || !Id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) p.Add($"{who}: o nome curto usa A-Z, 0-9 e _, até 8");
        if (Size is < 6 or > 40) p.Add($"{who}: tamanho de 6 a 40 pixels");
        if (Outline is < 0 or > 2) p.Add($"{who}: contorno de 0 a 2 pixels");
        if (OutlineColor is not { Length: 3 }) p.Add($"{who}: cor do contorno com 3 números (R G B)");
        if (string.IsNullOrWhiteSpace(Source)) p.Add($"{who}: escolha o arquivo da fonte");
        return p;
    }
}

public enum TextAlign : byte
{
    Esquerda = 0,
    Centro = 1,
    Direita = 2,
}

/// <summary>Efeito do texto no tempo (o PS1 calcula a cada quadro).</summary>
public enum TextEffect : byte
{
    Nenhum = 0,

    /// <summary>Aparece do escuro (a cor sobe de 0 até a cheia).</summary>
    Aparecer = 1,

    /// <summary>Uma letra de cada vez.</summary>
    MaquinaDeEscrever = 2,

    /// <summary>Pisca (aceso e apagado).</summary>
    Piscar = 3,

    /// <summary>Entra deslizando: sobe 24 pixels até o lugar.</summary>
    Deslizar = 4,

    /// <summary>As letras tremem um pixel (terror).</summary>
    Tremer = 5,

    /// <summary>Onda: cada letra sobe e desce.</summary>
    Onda = 6,
}

/// <summary>Estilo de texto: fonte, cor (ou degradê), sombra, alinhamento, espaçamento, escala e efeito.</summary>
public sealed class TextStyleDef
{
    public string Id { get; set; } = "ESTILO1";

    public string Name { get; set; } = "Novo estilo";

    /// <summary>Id da fonte (fonts.json) ou "BIOS" (a fonte da BIOS, 8x8, sem acentos e sem cor).</summary>
    public string Font { get; set; } = "BIOS";

    public byte[] Color { get; set; } = [255, 255, 255];

    /// <summary>Degradê vertical: de Color (em cima) para Color2 (embaixo).</summary>
    public bool Gradient { get; set; }

    public byte[] Color2 { get; set; } = [160, 160, 160];

    public bool Shadow { get; set; }

    public byte[] ShadowColor { get; set; } = [0, 0, 0];

    public TextAlign Align { get; set; } = TextAlign.Centro;

    /// <summary>Espaço extra entre letras e entre linhas (pixels, −2 a 8).</summary>
    public int LetterSpacing { get; set; }

    public int LineSpacing { get; set; }

    /// <summary>Escala inteira (1 a 4): o PS1 estica cada letra (pixel grande, retrô).</summary>
    public int Scale { get; set; } = 1;

    public TextEffect Effect { get; set; }

    /// <summary>Velocidade do efeito: letras por segundo (máquina de escrever) ou milissegundos (aparecer, piscar, deslizar);
    /// 0 = o padrão do jogo (font.h: aparecer 600 ms, piscar 500 ms, deslizar 400 ms, 20 letras/s).</summary>
    public int Speed { get; set; } = 500;

    public TextStyleDef Clone() => new()
    {
        Id = Id, Name = Name, Font = Font, Color = [.. Color], Gradient = Gradient, Color2 = [.. Color2], Shadow = Shadow, ShadowColor = [.. ShadowColor],
        Align = Align, LetterSpacing = LetterSpacing, LineSpacing = LineSpacing, Scale = Scale, Effect = Effect, Speed = Speed,
    };

    public List<string> Validate(IReadOnlyCollection<string> fontIds)
    {
        var p = new List<string>();
        string who = $"estilo '{Id}'";
        if (string.IsNullOrEmpty(Id) || Id.Length > 12 || !Id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) p.Add($"{who}: o nome curto usa A-Z, 0-9 e _, até 12");
        if (Font != "BIOS" && !fontIds.Contains(Font)) p.Add($"{who}: a fonte '{Font}' não existe");
        if (Color is not { Length: 3 } || Color2 is not { Length: 3 } || ShadowColor is not { Length: 3 }) p.Add($"{who}: cores com 3 números (R G B)");
        if (LetterSpacing is < -2 or > 8 || LineSpacing is < -4 or > 16) p.Add($"{who}: espaçamento entre letras de −2 a 8 e entre linhas de −4 a 16");
        if (Scale is < 1 or > 4) p.Add($"{who}: escala de 1 a 4");
        if (Speed is < 0 or > 10000) p.Add($"{who}: velocidade de 0 (padrão) a 10000");
        return p;
    }
}

/// <summary>Onde cada estilo é usado no jogo.</summary>
public enum TextUse
{
    Titulo = 0,
    AperteStart = 1,
    Rodape = 2,
    Mensagem = 3,
    Dica = 4,
    Legenda = 5,
    Final = 6,
    Abertura = 7,
}

/// <summary>As fontes e os estilos do projeto (<c>fonts.json</c>).</summary>
public sealed class FontsFile
{
    public const string FileName = "fonts.json";
    public const int MaxFonts = 8, MaxStyles = 24;

    public static readonly string[] UseNames =
        ["Título (tela de início)", "\"Aperte START\"", "Rodapé (tela de início)", "Mensagens (Interagir)", "Dica do botão", "Legendas das cenas", "Tela do final", "Abertura do estúdio"];

    public int Version { get; set; } = 1;
    public List<GameFontDef> Fonts { get; set; } = [];
    public List<TextStyleDef> Styles { get; set; } = [];

    /// <summary>Estilo de cada uso (TextUse → id do estilo); sem entrada = a fonte da BIOS, como antes.</summary>
    public Dictionary<TextUse, string> Uses { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter(), new ColorJsonConverter() },
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static FontsFile Load(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return new FontsFile();
        return JsonSerializer.Deserialize<FontsFile>(File.ReadAllText(p), Options) ?? new FontsFile();
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }

    public FontsFile Clone() => new()
    {
        Version = Version, Fonts = [.. Fonts.Select(f => f.Clone())], Styles = [.. Styles.Select(s => s.Clone())], Uses = new Dictionary<TextUse, string>(Uses),
    };

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Fonts.Count > MaxFonts) p.Add($"no máximo {MaxFonts} fontes (cada uma ocupa uma parte da VRAM)");
        if (Styles.Count > MaxStyles) p.Add($"no máximo {MaxStyles} estilos");
        foreach (var g in Fonts.GroupBy(f => f.Id).Where(g => g.Count() > 1)) p.Add($"duas fontes com o nome '{g.Key}'");
        foreach (var g in Styles.GroupBy(f => f.Id).Where(g => g.Count() > 1)) p.Add($"dois estilos com o nome '{g.Key}'");
        foreach (GameFontDef f in Fonts) p.AddRange(f.Validate());
        var ids = Fonts.Select(f => f.Id).ToHashSet();
        foreach (TextStyleDef s in Styles) p.AddRange(s.Validate(ids));
        foreach (var (use, style) in Uses)
        {
            if (Styles.All(s => s.Id != style)) p.Add($"o uso '{UseNames[(int)use]}' aponta para o estilo '{style}', que não existe");
        }
        return p;
    }
}

/// <summary>Cores no fonts.json como [r, g, b] (o padrão do .NET grava byte[] em base64, ilegível à mão).</summary>
internal sealed class ColorJsonConverter : JsonConverter<byte[]>
{
    public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("cor: esperava [r, g, b]");
        var list = new List<byte>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out int v) || v is < 0 or > 255) throw new JsonException("cor: números de 0 a 255");
            list.Add((byte)v);
        }
        return [.. list];
    }

    public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (byte b in value) writer.WriteNumberValue(b);
        writer.WriteEndArray();
    }
}
