using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Video;

/// <summary>Um vídeo do jogo (FMV): de onde vem e como é convertido.</summary>
public sealed class VideoDef
{
    /// <summary>Nome curto (A-Z, 0-9, _; até 8): vira assets/video/&lt;id&gt;.str e \ASSETS\VIDEO\&lt;ID&gt;.STR no CD.</summary>
    public string Id { get; set; } = "VIDEO1";

    public string Name { get; set; } = "Novo vídeo";

    /// <summary>Arquivo de origem relativo ao projeto (MP4, AVI, MKV, MOV... qualquer um que o psxavenc leia), ou
    /// "gerado:cartela" (feito pelo Studio).</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Tamanho da imagem: até 320x240, múltiplos de 16 (o MDEC trabalha em blocos de 16x16).</summary>
    public int Width { get; set; } = 320;

    public int Height { get; set; } = 240;

    /// <summary>Quadros por segundo (15 é o padrão dos jogos em velocidade dupla; 10 deixa mais bytes por quadro).</summary>
    public int Fps { get; set; } = 15;

    /// <summary>Som XA: 37800 Hz (qualidade de CD) ou 18900 Hz (metade dos setores de som), estéreo ou mono.</summary>
    public int AudioRate { get; set; } = 37800;

    public bool Stereo { get; set; } = true;

    /// <summary>START (ou X) pula o vídeo.</summary>
    public bool Skippable { get; set; } = true;

    public VideoDef Clone() => (VideoDef)MemberwiseClone();

    public List<string> Validate()
    {
        var p = new List<string>();
        string who = $"vídeo '{Id}'";
        if (string.IsNullOrEmpty(Id) || Id.Length > 8 || !Id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) p.Add($"{who}: o nome curto usa A-Z, 0-9 e _, até 8 (nome de arquivo do CD)");
        if (string.IsNullOrWhiteSpace(Source)) p.Add($"{who}: escolha o arquivo de vídeo");
        else if (VideoGenerator.IsGenerated(Source) && VideoGenerator.Presets.All(x => VideoGenerator.Prefix + x.Id != Source)) p.Add($"{who}: vídeo gerado desconhecido '{Source}'");
        else if (Editing.VideoEdit.IsEdit(Source) && Source.Length == Editing.VideoEdit.Prefix.Length) p.Add($"{who}: edição sem nome");
        if (Width is < 16 or > 320 || Height is < 16 or > 240 || Width % 16 != 0 || Height % 16 != 0) p.Add($"{who}: tamanho de 16x16 a 320x240, em múltiplos de 16");
        if (Fps is < 5 or > 30) p.Add($"{who}: de 5 a 30 quadros por segundo");
        if (AudioRate is not (37800 or 18900)) p.Add($"{who}: som XA de 37800 ou 18900 Hz");
        return p;
    }
}

/// <summary>Os vídeos do projeto (<c>videos.json</c>).</summary>
public sealed class VideosFile
{
    public const string FileName = "videos.json";
    public const int MaxVideos = 16;
    public int Version { get; set; } = 1;
    public List<VideoDef> Videos { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static VideosFile Load(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return new VideosFile();
        return JsonSerializer.Deserialize<VideosFile>(File.ReadAllText(p), Options) ?? new VideosFile();
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Videos.Count > MaxVideos) p.Add($"no máximo {MaxVideos} vídeos");
        foreach (var g in Videos.GroupBy(v => v.Id).Where(g => g.Count() > 1)) p.Add($"dois vídeos com o nome '{g.Key}'");
        foreach (VideoDef v in Videos) p.AddRange(v.Validate());
        return p;
    }

    /// <summary>O .str convertido de um vídeo (dentro do projeto).</summary>
    public static string StrPath(string projectDir, string id) => Path.Combine(projectDir, "assets", "video", id.ToLowerInvariant() + ".str");
}

/// <summary>O psxavenc (WonderfulToolchain, licença MIT), baixado em tools/psxavenc/bin/psxavenc.exe.</summary>
public static class VideoEncoder
{
    /// <summary>O psxavenc deste computador: PS1_PSXAVENC, Lite/AppContext (tools/psxavenc/bin) ou subindo a partir de onde estiver.</summary>
    public static string? FindTool(string? startDir = null)
    {
        string? env = Environment.GetEnvironmentVariable("PS1_PSXAVENC");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        string exe = OperatingSystem.IsWindows() ? "psxavenc.exe" : "psxavenc";
        string?[] diretos =
        [
            AtualizarEngine.LiteHomePs1() is { } l1 ? Path.Combine(l1, "tools", "psxavenc", "bin", exe) : null,
            AtualizarEngine.LiteHomePs1() is { } l1b ? Path.Combine(l1b, "tools", "psxavenc", exe) : null,
            Path.Combine(AppContext.BaseDirectory, "tools", "psxavenc", "bin", exe),
            Path.Combine(AppContext.BaseDirectory, "tools", "psxavenc", exe),
        ];
        if (diretos.FirstOrDefault(p => p != null && File.Exists(p)) is { } achado) return achado;
        foreach (string? start in new[] { startDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
            {
                string c = Path.Combine(d.FullName, "tools", "psxavenc", "bin", exe);
                if (File.Exists(c)) return c;
            }
        }
        return null;
    }

    /// <summary>Os argumentos do psxavenc para o vídeo (str = vídeo + som XA intercalados, velocidade dupla, BS v2).</summary>
    public static List<string> Arguments(VideoDef v, string input, string output) =>
    [
        "-q", "-t", "str", "-f", v.AudioRate.ToString(CultureInfo.InvariantCulture), "-c", v.Stereo ? "2" : "1", "-b", "4",
        "-v", "v2", "-s", $"{v.Width}x{v.Height}", "-r", v.Fps.ToString(CultureInfo.InvariantCulture), "-x", "2", input, output,
    ];

    /// <summary>Converte; devolve null se deu certo ou o motivo.</summary>
    public static string? Encode(string tool, VideoDef v, string input, string output, Action<string>? log = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        string tmp = output + ".tmp";
        ProcessResult r = ProcessRunner.Run(tool, Arguments(v, input, tmp), Path.GetDirectoryName(output), TimeSpan.FromMinutes(10), null, log);
        if (!r.Succeeded || !File.Exists(tmp))
        {
            if (File.Exists(tmp)) File.Delete(tmp);
            return r.StartError ?? (r.TimedOut ? "o psxavenc passou de 10 minutos" : $"o psxavenc saiu com código {r.ExitCode}: {r.CombinedOutput.Trim()}");
        }
        File.Move(tmp, output, overwrite: true);
        return null;
    }
}

public sealed record VideoBuildResult(List<string> Problems, List<string> Log, List<(VideoDef Video, StrInfo Info)> Videos)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Converte os vídeos do projeto (só os que mudaram) e gera <c>include/video_data.h</c> / <c>src/video_data.c</c>.
/// Sem o psxavenc no computador, usa o .str que já estiver em assets/video (o build não para por isso).
/// </summary>
public static class GameVideos
{
    public static VideoBuildResult Build(string projectDir, Action<string>? log = null)
    {
        var problems = new List<string>();
        var lines = new List<string>();
        var done = new List<(VideoDef, StrInfo)>();
        VideosFile file;
        try
        {
            file = VideosFile.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new VideoBuildResult([$"videos.json inválido: {ex.Message}"], lines, done);
        }
        problems.AddRange(file.Validate().Select(x => "Vídeos: " + x + "."));
        GameFlowDef flow = GameFlowDef.Load(projectDir);
        if (!string.IsNullOrEmpty(flow.IntroVideo) && file.Videos.All(v => v.Id != flow.IntroVideo)) problems.Add($"Roteiro: o vídeo de abertura '{flow.IntroVideo}' não existe no videos.json.");
        if (problems.Count > 0) return new VideoBuildResult(problems, lines, done);

        string? tool = VideoEncoder.FindTool(projectDir);
        foreach (VideoDef v in file.Videos)
        {
            string str = VideosFile.StrPath(projectDir, v.Id);
            string stamp = str + ".fonte";
            // edição: o tamanho, os quadros e o som vêm da edição
            string? why = ConvertOne(projectDir, Editing.EditBuild.Effective(projectDir, v), tool, str, stamp, lines, log);
            if (why != null)
            {
                problems.Add($"Vídeo '{v.Id}': {why}.");
                continue;
            }
            StrInfo info = StrFile.Read(File.ReadAllBytes(str));
            if (!info.Ok)
            {
                problems.Add($"Vídeo '{v.Id}': {string.Join("; ", info.Problems)}.");
                continue;
            }
            done.Add((v, info));
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"Vídeo {v.Id}: {info.Frames} quadros {info.Width}x{info.Height}, {info.Seconds:0.0} s, som {(info.AudioSectors > 0 ? $"{info.AudioRate} Hz {(info.Stereo ? "estéreo" : "mono")}" : "nenhum")}, {info.CdBytes / 1024} KB no CD"));
        }
        // o vídeo da Vektor Studios: em todo jogo, sem estar no videos.json. Sem o conversor no computador (e sem .str
        // pronto), o build continua sem ele e avisa: ele não é conteúdo do jogo.
        string? marca = null;
        if (problems.Count == 0 && file.Videos.All(v => v.Id != MarcaEngine.IdVideo) && MarcaEngine.VideoPs1(projectDir) is { } vm)
        {
            string str = VideosFile.StrPath(projectDir, vm.Id);
            string? why = ConvertOne(projectDir, vm, tool, str, str + ".fonte", lines, log);
            StrInfo? info = why == null ? StrFile.Read(File.ReadAllBytes(str)) : null;
            if (info is { Ok: true })
            {
                done.Add((vm, info));
                marca = vm.Id;
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"Vídeo da engine: {info.Frames} quadros {info.Width}x{info.Height}, {info.Seconds:0.0} s."));
            }
            else lines.Add($"AVISO: o vídeo da engine ficou de fora deste jogo: {why ?? string.Join("; ", info!.Problems)}.");
        }
        // .str que sobraram de vídeos apagados saem (senão iriam para o CD)
        string dir = Path.Combine(projectDir, "assets", "video");
        if (Directory.Exists(dir))
        {
            foreach (string f in Directory.GetFiles(dir, "*.str"))
            {
                string id = Path.GetFileNameWithoutExtension(f).ToUpperInvariant();
                if (file.Videos.All(v => v.Id != id) && id != marca)
                {
                    File.Delete(f);
                    if (File.Exists(f + ".fonte")) File.Delete(f + ".fonte");
                }
            }
        }
        if (problems.Count == 0) VideoCodegen.WriteToProject(projectDir, done, flow.IntroVideo, marca);
        return new VideoBuildResult(problems, lines, done);
    }

    /// <summary>A "impressão digital" da origem e das opções: muda quando o arquivo ou as opções mudam.</summary>
    private static string Fingerprint(string projectDir, VideoDef v)
    {
        var sb = new StringBuilder(string.Join(" ", VideoEncoder.Arguments(v, "in", "out")));
        if (VideoGenerator.IsGenerated(v.Source)) sb.Append("|gerador v3|").Append(v.Source);
        else if (Editing.VideoEdit.IsEdit(v.Source)) sb.Append("|edicao v1|").Append(Editing.EditBuild.Fingerprint(projectDir, v.Source));
        else
        {
            string src = Path.Combine(projectDir, v.Source);
            if (File.Exists(src)) sb.Append('|').Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(src))));
        }
        return sb.ToString();
    }

    private static string? ConvertOne(string projectDir, VideoDef v, string? tool, string str, string stamp, List<string> lines, Action<string>? log)
    {
        string want = Fingerprint(projectDir, v);
        bool fresh = File.Exists(str) && File.Exists(stamp) && File.ReadAllText(stamp) == want;
        if (fresh) return null;
        if (tool == null)
        {
            if (File.Exists(str))
            {
                lines.Add($"Vídeo {v.Id}: o psxavenc não está neste computador; usando o .str que já existe (pode estar desatualizado).");
                return null;
            }
            return "falta converter e o psxavenc não está neste computador (tools/psxavenc)";
        }
        string input;
        string? temp = null;
        if (VideoGenerator.IsGenerated(v.Source))
        {
            temp = Path.Combine(Path.GetTempPath(), $"ps1video_{Guid.NewGuid():N}.avi");
            VideoGenerator.WriteAvi(v.Source[VideoGenerator.Prefix.Length..], temp);
            input = temp;
        }
        else if (Editing.VideoEdit.IsEdit(v.Source))
        {
            // edição do editor de vídeo: os quadros montados pelo Studio (igual à prévia) num AVI para o psxavenc
            temp = Path.Combine(Path.GetTempPath(), $"ps1edit_{Guid.NewGuid():N}.avi");
            lines.Add($"Vídeo {v.Id}: montando a edição {v.Source}...");
            string? why = Editing.EditBuild.WriteAvi(projectDir, v.Source, temp, log);
            if (why != null)
            {
                if (File.Exists(temp)) File.Delete(temp);
                return why;
            }
            input = temp;
        }
        else
        {
            input = Path.Combine(projectDir, v.Source);
            if (!File.Exists(input)) return $"o arquivo de origem '{v.Source}' não existe";
        }
        try
        {
            lines.Add($"Vídeo {v.Id}: convertendo {v.Source} com o psxavenc...");
            string? why = VideoEncoder.Encode(tool, v, input, str, log);
            if (why != null) return why;
            File.WriteAllText(stamp, want);
            return null;
        }
        finally
        {
            if (temp != null && File.Exists(temp)) File.Delete(temp);
        }
    }
}

/// <summary>Gera o C dos vídeos: a lista (id, caminho no CD, quadros, tamanho, pular), a abertura e a conferência.</summary>
public static class VideoCodegen
{
    public const string Header = """
/* Gerado pelo PS1 Engine Studio (VideoCodegen) a partir do videos.json. Não edite à mão. */
#ifndef VIDEO_DATA_H
#define VIDEO_DATA_H

#include <stdint.h>

typedef struct {
    const char *id;
    const char *cd_path;   /* \ASSETS\VIDEO\<ID>.STR;1 */
    uint16_t frames;       /* quadros do .STR */
    uint16_t width, height;
    uint8_t skippable;     /* START/X pula */
    uint8_t pad;
} FmvVideo;

extern const FmvVideo g_Videos[];
extern const uint32_t g_VideoCount;

/* Vídeo de abertura (depois do logo da BIOS, antes da tela de início): índice em g_Videos, ou -1. */
extern const int32_t g_IntroVideo;

/* 07/11/2026: o vídeo da Vektor Studios, o último da abertura (índice em g_Videos, ou -1), e se a abertura do jogo é a
 * cartela gerada pelo Studio (ela só toca nos autotestes). */
extern const int32_t g_EngineVideo;
extern const uint8_t g_IntroDaEngine;

/* Conferência do autoteste: a cor média (8x8) de 4 pontos do último quadro do vídeo original (calculada pelo Studio),
 * para comparar com a VRAM depois do MDEC. video = -1: sem conferência (vídeo de fora, que o Studio não decodifica). */
typedef struct {
    int32_t video;
    uint16_t x[4], y[4];
    uint8_t rgb[4][3];
} FmvCheck;
extern const FmvCheck g_VideoCheck;

#endif

""";

    public static string Source(IReadOnlyList<(VideoDef Video, StrInfo Info)> videos, string? introId, string? marcaId = null)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/* Gerado pelo PS1 Engine Studio (VideoCodegen) a partir do videos.json. Não edite à mão. */\n#include \"video_data.h\"\n\n");
        sb.Append(ci, $"const FmvVideo g_Videos[{Math.Max(1, videos.Count)}] = {{\n");
        foreach (var (v, info) in videos)
        {
            sb.Append(ci, $"    {{ \"{v.Id}\", \"\\\\ASSETS\\\\VIDEO\\\\{v.Id}.STR;1\", {info.Frames}, {info.Width}, {info.Height}, {(v.Skippable ? 1 : 0)}, 0 }},\n");
        }
        if (videos.Count == 0) sb.Append("    { \"\", \"\", 0, 0, 0, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_VideoCount = {videos.Count};\n");
        int intro = string.IsNullOrEmpty(introId) ? -1 : videos.Select(x => x.Video.Id).ToList().IndexOf(introId);
        sb.Append(ci, $"const int32_t g_IntroVideo = {intro};\n");
        int marca = string.IsNullOrEmpty(marcaId) ? -1 : videos.Select(x => x.Video.Id).ToList().IndexOf(marcaId);
        bool introGerada = intro >= 0 && VideoGenerator.IsGenerated(videos[intro].Video.Source);
        sb.Append(ci, $"const int32_t g_EngineVideo = {marca};\nconst uint8_t g_IntroDaEngine = {(introGerada ? 1 : 0)};\n\n");
        // conferência: o primeiro vídeo gerado pelo Studio (sabemos cada quadro dele)
        int check = -1;
        for (int i = 0; i < videos.Count && check < 0; i++)
        {
            if (VideoGenerator.IsGenerated(videos[i].Video.Source) && videos[i].Info.Width == 320 && videos[i].Info.Height == 240) check = i;
        }
        if (check >= 0)
        {
            string preset = videos[check].Video.Source[VideoGenerator.Prefix.Length..];
            RgbFrame last = VideoGenerator.Frame(preset, VideoGenerator.FrameCount(preset) - 1);
            var pts = VideoGenerator.CheckPoints;
            sb.Append(ci, $"const FmvCheck g_VideoCheck = {{ {check}, {{ {string.Join(", ", pts.Select(p => p.X))} }}, {{ {string.Join(", ", pts.Select(p => p.Y))} }}, {{ ");
            sb.Append(string.Join(", ", pts.Select(p =>
            {
                var (r, g, b) = last.Average(p.X, p.Y);
                return $"{{ {r}, {g}, {b} }}";
            })));
            sb.Append(" } };\n");
        }
        else
        {
            sb.Append("const FmvCheck g_VideoCheck = { -1, { 0, 0, 0, 0 }, { 0, 0, 0, 0 }, { { 0, 0, 0 }, { 0, 0, 0 }, { 0, 0, 0 }, { 0, 0, 0 } } };\n");
        }
        return sb.ToString();
    }

    public static void WriteToProject(string projectDir, IReadOnlyList<(VideoDef Video, StrInfo Info)> videos, string? introId, string? marcaId = null)
    {
        void Write(string rel, string text)
        {
            string p = Path.Combine(projectDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            if (!File.Exists(p) || File.ReadAllText(p) != text) File.WriteAllText(p, text);
        }
        Write(Path.Combine("include", "video_data.h"), Header.Replace("\r\n", "\n", StringComparison.Ordinal));
        Write(Path.Combine("src", "video_data.c"), Source(videos, introId, marcaId));
    }
}
