using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Core.Audio;

/// <summary>
/// Copia os arquivos escolhidos da biblioteca para o projeto (<c>audio/musicas</c>, <c>audio/ambientes</c>,
/// <c>audio/sustos</c>), que é o que vai para o git (o usuário tem licença). Músicas e ambientes vão inteiros (o
/// ambiente repete); sustos vão cortados (só o trecho usado, WAV mono 44,1 kHz, pelo FFmpeg), para não versionar
/// minutos de áudio por causa de 4 segundos.
/// </summary>
public static partial class MusicAssets
{
    public const string MusicDir = "audio/musicas", AmbienceDir = "audio/ambientes", ScareDir = "audio/sustos";

    [GeneratedRegex("[^a-z0-9_.-]+")]
    private static partial Regex Unsafe();

    /// <summary>Nome de arquivo sem acento nem espaço (o FFmpeg e o git ficam felizes).</summary>
    public static string SafeName(string name)
    {
        string n = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (char c in n)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        }
        string s = Unsafe().Replace(sb.ToString().Replace(' ', '_'), string.Empty).Trim('_', '.');
        s = Regex.Replace(s, "[_-]*_[_-]*", "_"); // "05 - nome" -> "05_nome"
        return s.Length > 0 ? s : "som";
    }

    /// <summary>Copia (ou corta, se <paramref name="clipSeconds"/>) para a pasta do tipo; devolve o caminho no projeto ("audio/...").</summary>
    public static string Import(string projectDir, string file, string folder, double clipSeconds = 0)
    {
        if (!File.Exists(file)) throw new FileNotFoundException("arquivo não existe", file);
        string dir = Path.Combine(projectDir, folder.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(dir);
        string baseName = SafeName(Path.GetFileNameWithoutExtension(file));
        if (clipSeconds > 0)
        {
            string target = Path.Combine(dir, baseName + ".wav");
            string? ff = Ffmpeg.Find(projectDir) ?? throw new InvalidOperationException("o FFmpeg (tools/ffmpeg) é preciso para cortar o susto");
            string? why = Ffmpeg.Run(ff, ["-v", "error", "-y", "-t", (clipSeconds + 1).ToString("0.###", CultureInfo.InvariantCulture), "-i", file, "-ac", "1", "-ar", "44100", "-c:a", "pcm_s16le", target]);
            if (why != null) throw new InvalidDataException(why);
            return folder + "/" + Path.GetFileName(target);
        }
        string dest = Path.Combine(dir, baseName + Path.GetExtension(file).ToLowerInvariant());
        if (!File.Exists(dest) || new FileInfo(dest).Length != new FileInfo(file).Length) File.Copy(file, dest, overwrite: true);
        return folder + "/" + Path.GetFileName(dest);
    }

    /// <summary>Um nome curto livre (A-Z, 0-9; até <paramref name="max"/>) a partir do título.</summary>
    public static string FreeId(IEnumerable<string> used, string title, int max)
    {
        var set = used.ToHashSet(StringComparer.Ordinal);
        string b = new([.. SafeName(title).ToUpperInvariant().Where(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9')]);
        if (b.Length == 0) b = "SOM";
        if (b.Length > max) b = b[..max];
        if (!set.Contains(b)) return b;
        for (int n = 2; ; n++)
        {
            string s = n.ToString(CultureInfo.InvariantCulture);
            string id = b[..Math.Min(b.Length, max - s.Length)] + s;
            if (!set.Contains(id)) return id;
        }
    }

    /// <summary>Uma música do catálogo pronta para o music.json (copiada para o projeto).</summary>
    public static MusicTrackDef AddTrack(string projectDir, string libraryRoot, MusicEntry e, IEnumerable<string> usedIds) => new()
    {
        Id = FreeId(usedIds, e.Title, 8), Title = e.Title, Source = Import(projectDir, Path.Combine(libraryRoot, e.RelPath), MusicDir), Order = e.Order,
        Genre = e.Genre, Style = e.Style, Mode = e.Mode, Loop = e.Loop,
    };

    /// <summary>Um susto do catálogo (cortado) pronto para o music.json.</summary>
    public static ScareDef AddScare(string projectDir, string libraryRoot, MusicEntry e, IEnumerable<string> usedIds, int room, double clip = 4)
    {
        clip = Math.Min(clip, Math.Max(0.2, e.Seconds));
        return new ScareDef
        {
            Id = FreeId(usedIds, e.Title, 6), Name = e.Title, Source = Import(projectDir, Path.Combine(libraryRoot, e.RelPath), ScareDir, clip), Room = room,
            Kind = ScareKind.Aleatorio, MinSeconds = 20, MaxSeconds = 60, Chance = 70, Clip = clip, Rate = clip > 2.5 ? 11025 : 22050,
            Flash = e.Style.Contains("Trovão", StringComparison.Ordinal),
        };
    }
}
