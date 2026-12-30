using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Hud;

/// <summary>Estilos da barra de vida (mesma ordem de <c>HealthHudStyle</c> no C).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<HudStyle>))]
public enum HudStyle
{
    Ecg,
    Barra,
    Rosto,
    Orbe,
}

/// <summary><c>hud.json</c> do projeto: o estilo da barra de vida do jogo (um só; escolhido na 🗺️ Estrutura do jogo).</summary>
public sealed class HudFile
{
    public const string FileName = "hud.json";

    public int Version { get; set; } = 1;

    public HudStyle Style { get; set; } = HudStyle.Ecg;

    public int HpX { get; set; } = 20;
    public int HpY { get; set; } = 198;
    public int AmmoX { get; set; } = 296;
    public int AmmoY { get; set; } = 10;
    public bool MinimapEnabled { get; set; }
    public int MinimapX { get; set; } = 250;
    public int MinimapY { get; set; } = 18;
    public int MinimapSize { get; set; } = 52;
    public bool ShowRpgBar { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static HudFile LoadOrDefaults(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return new HudFile();
        HudFile f = JsonSerializer.Deserialize<HudFile>(File.ReadAllText(p), Options) ?? throw new InvalidDataException("hud.json vazio.");
        if (!Enum.IsDefined(f.Style)) throw new InvalidDataException("hud.json: estilo desconhecido.");
        return f;
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }
}

public sealed record HudBuildResult(List<string> Problems, List<string> Log)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Barra de vida do jogo: o estilo escolhido (<c>src/hud_data.c</c>) e o retrato do estilo "Rosto"
/// (<c>assets/textures/hud_rosto.tim</c>, 4 quadros de 32×32 lado a lado: normal, ferido, crítico, morto; 4 bits).
/// Sem retrato no projeto, a engine gera um provisório em pixel art (troque pela sua arte com o mesmo tamanho).
/// </summary>
public static class GameHud
{
    public const string GeneratorMarker = "AUTO-GERADO PELO PS1 ENGINE (GameHud)";
    public const string PortraitAsset = "assets/textures/hud_rosto.tim";
    public const int FaceSize = 32;
    public const int FaceFrames = 4;

    public static readonly string[] StyleNames = ["ECG (monitor cardíaco)", "Barra segmentada (tática)", "Retrato reativo (ação)", "Orbe arcano (fantasia)"];

    public static readonly string[] StyleHelp =
    [
        "Terror: linha de batimento; ritmo normal, acelerado com pouca vida, lento e com ruído envenenado.",
        "Tático: 12 blocos metálicos com degradê; o rastro branco/vermelho mostra o dano e drena devagar.",
        "Ação: rosto 32×32 que muda com a vida (normal, ferido, crítico, morto) e treme quando apanha.",
        "Fantasia: esfera de vidro com o líquido na altura exata da vida; roxo envenenado, pulsa com pouca vida.",
    ];

    public static string Generate(HudFile f) =>
        "/* " + GeneratorMarker + " a partir de hud.json: não edite à mão (Studio → 🗺️ Estrutura do jogo). */\n" +
        "#include \"health_hud.h\"\n\n" +
        $"const uint8_t g_HudDefaultStyle = HUD_STYLE_{f.Style.ToString().ToUpperInvariant()};\n" +
        $"const HudLayoutConfig g_HudLayout = {{ {Math.Clamp(f.HpX, 0, 300)}, {Math.Clamp(f.HpY, 0, 220)}, {Math.Clamp(f.AmmoX, 0, 310)}, {Math.Clamp(f.AmmoY, 0, 220)}, {(f.MinimapEnabled ? 1 : 0)}, {Math.Clamp(f.MinimapX, 0, 290)}, {Math.Clamp(f.MinimapY, 0, 210)}, {(byte)Math.Clamp(f.MinimapSize, 24, 96)}, {(f.ShowRpgBar ? 1 : 0)}, 0 }};\n";

    public static HudBuildResult Build(string projectDir)
    {
        var problems = new List<string>();
        var log = new List<string>();
        HudFile f;
        try
        {
            f = HudFile.LoadOrDefaults(projectDir);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            problems.Add(ex.Message);
            return new HudBuildResult(problems, log);
        }
        string data = Path.Combine(projectDir, "src", "hud_data.c");
        string code = Generate(f);
        if (!File.Exists(data) || File.ReadAllText(data) != code)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(data)!);
            File.WriteAllText(data, code);
            log.Add("Barra de vida: src/hud_data.c gerado (estilo " + f.Style + ").");
        }
        string tim = Path.Combine(projectDir, PortraitAsset.Replace('/', Path.DirectorySeparatorChar));
        if (f.Style == HudStyle.Rosto && !File.Exists(tim))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(tim)!);
            File.WriteAllBytes(tim, TimTextureCompiler.Compile(FaceSize * FaceFrames, FaceSize, DefaultPortraits(), TimBppMode.Bpp4));
            log.Add("Barra de vida: retrato provisório gerado em " + PortraitAsset + ".");
        }
        return new HudBuildResult(problems, log);
    }

    /// <summary>
    /// O retrato (<see cref="PortraitAsset"/>) fica fora do disco quando o estilo escolhido não é o Rosto: o arquivo
    /// continua na pasta do projeto (a arte do usuário não se perde), só não vai para o CD nem ocupa a VRAM. Um
    /// <c>hud.json</c> com erro leva o retrato (o build já reprova pelo erro).
    /// </summary>
    public static bool PortraitLeftOut(string projectDir, string file)
    {
        if (!string.Equals(Path.GetFileName(file), Path.GetFileName(PortraitAsset), StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            return HudFile.LoadOrDefaults(projectDir).Style != HudStyle.Rosto;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- retrato provisório (pixel art simples)

    private static readonly RgbaColor Clear = new(0, 0, 0, 0);

    /// <summary>Quatro rostos 32×32 lado a lado (128×32): normal, ferido, crítico, morto. No máximo 16 cores.</summary>
    public static RgbaColor[] DefaultPortraits()
    {
        const int w = FaceSize * FaceFrames;
        var px = new RgbaColor[w * FaceSize];
        Array.Fill(px, Clear);
        for (int f = 0; f < FaceFrames; f++) DrawFace(px, w, f * FaceSize, f);
        return px;
    }

    private static void DrawFace(RgbaColor[] px, int stride, int ox, int frame)
    {
        bool dead = frame == 3;
        var outline = new RgbaColor(25, 20, 20);
        var skin = dead ? new RgbaColor(150, 150, 140) : new RgbaColor(220, 170, 130);
        var shade = dead ? new RgbaColor(100, 100, 95) : new RgbaColor(170, 120, 90);
        var hair = new RgbaColor(60, 40, 30);
        var shirt = new RgbaColor(60, 90, 60);
        var white = new RgbaColor(235, 235, 235);
        var pupil = new RgbaColor(30, 30, 40);
        var mouth = new RgbaColor(120, 40, 40);
        var blood = new RgbaColor(190, 20, 20);
        var bruise = new RgbaColor(120, 80, 140);

        void Set(int x, int y, RgbaColor c)
        {
            if (x >= 0 && x < FaceSize && y >= 0 && y < FaceSize) px[y * stride + ox + x] = c;
        }

        // ombros e pescoço
        for (int y = 26; y < 32; y++) for (int x = 4; x < 28; x++) Set(x, y, shirt);
        for (int y = 24; y < 28; y++) for (int x = 13; x < 19; x++) Set(x, y, shade);
        // cabeça (elipse 10 × 12) com contorno e sombra do lado direito
        for (int y = 0; y < 28; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                double dx = (x - 15.5) / 10.0, dy = (y - 14.0) / 12.0;
                double d = dx * dx + dy * dy;
                if (d <= 1.0) Set(x, y, d > 0.8 ? outline : x > 20 ? shade : skin);
            }
        }
        // cabelo
        for (int y = 2; y < 9; y++)
        {
            for (int x = 6; x < 26; x++)
            {
                double dx = (x - 15.5) / 10.0, dy = (y - 14.0) / 12.0;
                if (dx * dx + dy * dy <= 0.85 && (y < 7 || x < 9 || x > 22)) Set(x, y, hair);
            }
        }
        // olhos
        foreach (int ex in new[] { 10, 18 })
        {
            switch (frame)
            {
                case 0:
                    Set(ex, 14, white); Set(ex + 1, 14, white); Set(ex + 2, 14, white);
                    Set(ex + 1, 14, pupil); Set(ex, 13, outline); Set(ex + 1, 13, outline); Set(ex + 2, 13, outline);
                    break;
                case 1:
                    Set(ex, 14, white); Set(ex + 1, 14, pupil); Set(ex + 2, 14, white);
                    Set(ex, 12, outline); Set(ex + 1, 13, outline); Set(ex + 2, 13, outline); // sobrancelha franzida
                    break;
                case 2:
                    Set(ex, 14, outline); Set(ex + 1, 14, outline); Set(ex + 2, 14, outline); // apertados
                    break;
                default:
                    Set(ex, 13, outline); Set(ex + 2, 13, outline); Set(ex + 1, 14, outline); Set(ex, 15, outline); Set(ex + 2, 15, outline); // X
                    break;
            }
        }
        // nariz
        Set(15, 17, shade);
        Set(15, 18, shade);
        // boca
        switch (frame)
        {
            case 0:
                for (int x = 13; x < 19; x++) Set(x, 21, mouth);
                break;
            case 1:
                for (int x = 13; x < 19; x++) Set(x, 21, mouth);
                Set(12, 22, mouth); Set(19, 22, mouth);
                for (int y = 15; y < 19; y++) for (int x = 20; x < 23; x++) Set(x, y, bruise); // roxo na bochecha
                break;
            case 2:
                for (int y = 20; y < 23; y++) for (int x = 13; x < 19; x++) Set(x, y, y == 20 ? outline : mouth);
                for (int y = 3; y < 18; y++) Set(11 + (y & 1), y, blood); // sangue escorrendo da testa
                for (int y = 15; y < 19; y++) for (int x = 20; x < 23; x++) Set(x, y, bruise);
                break;
            default:
                for (int x = 13; x < 19; x++) Set(x, 21, outline);
                for (int y = 18; y < 25; y++) Set(19, y, blood);
                break;
        }
    }
}
