using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ps1Engine.Core.Fonts;

namespace Ps1Engine.Core.Video.Editing;

/// <summary>O FFmpeg do projeto (tools/ffmpeg/*/bin/ffmpeg.exe, LGPL): só lê os arquivos de origem (vídeo, imagem, GIF, som).</summary>
public static class Ffmpeg
{
    public static string? Find(string? startDir = null)
    {
        string exeName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        string? env = Environment.GetEnvironmentVariable("PS1ENGINE_FFMPEG");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;

        string?[] diretos =
        [
            Ps1Engine.Core.Build.AtualizarEngine.LiteHomePs1() is { } l1 ? Path.Combine(l1, "tools", "ffmpeg", "bin", exeName) : null,
            Ps1Engine.Core.Build.AtualizarEngine.LiteHomePs2() is { } l2 ? Path.Combine(l2, "tools", "ffmpeg", "bin", exeName) : null,
            Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg", "bin", exeName),
            startDir != null ? Path.Combine(startDir, "tools", "ffmpeg", "bin", exeName) : null,
        ];
        if (diretos.FirstOrDefault(p => p != null && File.Exists(p)) is { } achado) return achado;

        foreach (string? start in new[] { startDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
            {
                string root = Path.Combine(d.FullName, "tools", "ffmpeg");
                if (!Directory.Exists(root)) continue;
                string flat = Path.Combine(root, "bin", exeName);
                if (File.Exists(flat)) return flat;
                foreach (string bin in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
                {
                    string exe = Path.Combine(bin, "bin", exeName);
                    if (File.Exists(exe)) return exe;
                }
            }
        }
        return null;
    }

    /// <summary>Duração (s) de um arquivo de vídeo ou som pelo ffprobe (ao lado do ffmpeg); null se não souber.</summary>
    public static double? Duration(string ffmpegExe, string file)
    {
        string probe = Path.Combine(Path.GetDirectoryName(ffmpegExe)!, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
        if (!File.Exists(probe) || !File.Exists(file)) return null;
        var psi = new ProcessStartInfo(probe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in new[] { "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", file }) psi.ArgumentList.Add(a);
        using Process? p = Process.Start(psi);
        if (p == null) return null;
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit(30_000);
        return double.TryParse(o.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d > 0 ? d : null;
    }

    /// <summary>Roda o FFmpeg; devolve null se deu certo, senão a última linha de erro.</summary>
    public static string? Run(string exe, IEnumerable<string> args, int timeoutMs = 600_000)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException("não abriu o FFmpeg");
        Task<string> err = p.StandardError.ReadToEndAsync();
        Task<string> outp = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            p.Kill(true);
            return "o FFmpeg demorou demais";
        }
        string e = err.Result;
        _ = outp.Result;
        if (p.ExitCode == 0) return null;
        string last = e.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? $"saída {p.ExitCode}";
        return last;
    }
}

/// <summary>
/// Os quadros e o som de cada pedaço, já no tamanho e na velocidade da edição, lidos pelo FFmpeg uma vez e guardados
/// numa pasta de cache (a chave muda quando o arquivo ou o corte mudam). Quadros em RGBA (imagens com transparência
/// e o GIF ficam por cima); som em 16 bits estéreo na taxa da edição.
/// </summary>
public sealed class MediaCache(string projectDir, string? ffmpeg, string cacheDir)
{
    private readonly Dictionary<string, (int Frames, string Path)> _video = new(StringComparer.Ordinal);
    private readonly Dictionary<string, short[]> _audio = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public string ProjectDir => projectDir;

    public bool HasFfmpeg => ffmpeg != null;

    public string FullPath(EditClip c) => Path.IsPathRooted(c.Source) ? c.Source : Path.Combine(projectDir, c.Source);

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..24];

    private static string Stamp(string path) => File.Exists(path) ? $"{Path.GetFullPath(path)}|{new FileInfo(path).Length}|{File.GetLastWriteTimeUtc(path).Ticks}" : path;

    private static string FitFilter(EditFit fit, int w, int h) => fit switch
    {
        EditFit.Preencher => $"scale={w}:{h}:force_original_aspect_ratio=increase:flags=bicubic,crop={w}:{h}",
        EditFit.Esticar => $"scale={w}:{h}:flags=bicubic",
        _ => $"scale={w}:{h}:force_original_aspect_ratio=decrease:flags=bicubic,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:color=black@0",
    };

    private static bool IsStill(string path) => Path.GetExtension(path).ToLowerInvariant() is not ".gif" and not ".webp" && VideoEdit.KindOf(path) == EditTrackKind.Imagem;

    private static List<string> VideoArgs(EditClip c, VideoEdit e, string src, string outFile)
    {
        var ci = CultureInfo.InvariantCulture;
        string vf = $"fps={e.Fps},{FitFilter(c.Fit, e.Width, e.Height)},format=rgba";
        var a = new List<string> { "-v", "error", "-y" };
        if (IsStill(src))
        {
            a.AddRange(["-i", src, "-frames:v", "1", "-vf", $"{FitFilter(c.Fit, e.Width, e.Height)},format=rgba"]);
        }
        else
        {
            if (Path.GetExtension(src).Equals(".gif", StringComparison.OrdinalIgnoreCase)) a.AddRange(["-ignore_loop", "0"]); // GIF repete até o fim do pedaço
            a.AddRange(["-ss", c.In.ToString("0.###", ci), "-t", (c.Duration + 1.0 / e.Fps).ToString("0.###", ci), "-i", src, "-an", "-vf", vf]);
        }
        a.AddRange(["-f", "rawvideo", "-pix_fmt", "rgba", outFile]);
        return a;
    }

    private static string VideoKey(EditClip c, VideoEdit e, string src) => Hash(string.Join('|', Stamp(src), string.Join(' ', VideoArgs(c, e, src, "x"))));

    /// <summary>Lê os quadros do pedaço (se ainda não leu). Devolve o erro ou null.</summary>
    public string? PrepareVideo(EditClip c, VideoEdit e)
    {
        string src = FullPath(c);
        string key = VideoKey(c, e, src);
        lock (_lock)
        {
            if (_video.ContainsKey(key)) return null;
            if (_errors.TryGetValue(key, out string? old)) return old;
        }
        string? why = null;
        int frames = 0;
        string file = Path.Combine(cacheDir, key + ".rgba");
        int bytes = e.Width * e.Height * 4;
        if (!File.Exists(src)) why = $"o arquivo '{c.Source}' não existe";
        else if (File.Exists(file) && new FileInfo(file).Length >= bytes) frames = (int)(new FileInfo(file).Length / bytes);
        else if (ffmpeg == null) why = "o FFmpeg não está neste computador (tools/ffmpeg)";
        else
        {
            Directory.CreateDirectory(cacheDir);
            string tmp = file + ".tmp";
            why = Ffmpeg.Run(ffmpeg, VideoArgs(c, e, src, tmp));
            if (why == null && File.Exists(tmp) && new FileInfo(tmp).Length >= bytes)
            {
                File.Move(tmp, file, overwrite: true);
                frames = (int)(new FileInfo(file).Length / bytes);
            }
            else
            {
                why ??= "o FFmpeg não tirou nenhum quadro";
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
        lock (_lock)
        {
            if (why != null) _errors[key] = why;
            else _video[key] = (frames, file);
        }
        return why;
    }

    /// <summary>O quadro k do pedaço (RGBA), ou null se ainda não foi lido. Imagem parada: sempre o mesmo; vídeo curto: o último.</summary>
    public byte[]? VideoFrame(EditClip c, VideoEdit e, int k)
    {
        string src = FullPath(c);
        (int Frames, string Path) v;
        lock (_lock)
        {
            if (!_video.TryGetValue(VideoKey(c, e, src), out v)) return null;
        }
        int bytes = e.Width * e.Height * 4;
        k = Math.Clamp(k, 0, v.Frames - 1);
        var buf = new byte[bytes];
        using var fs = new FileStream(v.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        fs.Seek((long)k * bytes, SeekOrigin.Begin);
        fs.ReadExactly(buf);
        return buf;
    }

    public string? Error(EditClip c, VideoEdit e)
    {
        lock (_lock)
        {
            return _errors.GetValueOrDefault(VideoKey(c, e, FullPath(c)));
        }
    }

    private static List<string> AudioArgs(EditClip c, VideoEdit e, string src, string outFile)
    {
        var ci = CultureInfo.InvariantCulture;
        return ["-v", "error", "-y", "-ss", c.In.ToString("0.###", ci), "-t", c.Duration.ToString("0.###", ci), "-i", src, "-vn",
            "-ac", "2", "-ar", e.AudioRate.ToString(ci), "-f", "s16le", outFile];
    }

    /// <summary>O som do pedaço (16 bits, estéreo intercalado, na taxa da edição); vazio se a origem não tem som.</summary>
    public short[] Audio(EditClip c, VideoEdit e)
    {
        string src = FullPath(c);
        string key = Hash(string.Join('|', Stamp(src), string.Join(' ', AudioArgs(c, e, src, "x"))));
        lock (_lock)
        {
            if (_audio.TryGetValue(key, out short[]? have)) return have;
        }
        short[] pcm = [];
        string file = Path.Combine(cacheDir, key + ".pcm");
        if (File.Exists(src) && (File.Exists(file) || ffmpeg != null))
        {
            if (!File.Exists(file))
            {
                Directory.CreateDirectory(cacheDir);
                string tmp = file + ".tmp";
                // sem som na origem o FFmpeg reclama: aí o pedaço é mudo (arquivo vazio)
                if (Ffmpeg.Run(ffmpeg!, AudioArgs(c, e, src, tmp)) == null && File.Exists(tmp)) File.Move(tmp, file, overwrite: true);
                else
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                    File.WriteAllBytes(file, []);
                }
            }
            byte[] raw = File.ReadAllBytes(file);
            pcm = new short[raw.Length / 2];
            Buffer.BlockCopy(raw, 0, pcm, 0, pcm.Length * 2);
        }
        lock (_lock)
        {
            _audio[key] = pcm;
        }
        return pcm;
    }
}

/// <summary>
/// Monta a edição quadro a quadro, na mesma conta da prévia e do vídeo exportado: fundo, as faixas de vídeo e imagem
/// na ordem (a de baixo primeiro), com entrada e saída suaves por transparência, e por cima as legendas e títulos
/// desenhados com as fontes do jogo (FontAtlas, o mesmo do font.c), com o efeito do estilo. O som é a soma das faixas
/// de som e do som dos vídeos, com volume e entrada/saída suaves.
/// </summary>
public sealed class EditRenderer(VideoEdit edit, FontsFile fonts, MediaCache media)
{
    public VideoEdit Edit => edit;

    /// <summary>Margem de baixo da legenda (pixels).</summary>
    public const int SubtitleMargin = 16;

    private static double Opacity(EditClip c, double t)
    {
        double a = 1;
        if (c.FadeIn > 0) a = Math.Min(a, (t - c.Start) / c.FadeIn);
        if (c.FadeOut > 0) a = Math.Min(a, (c.End - t) / c.FadeOut);
        return Math.Clamp(a, 0, 1);
    }

    /// <summary>Os pedaços visuais que ainda faltam ler (para a prévia preparar antes).</summary>
    public IEnumerable<EditClip> VisualClips() =>
        edit.Tracks.Where(t => !t.Muted && t.Kind is EditTrackKind.Video or EditTrackKind.Imagem).SelectMany(t => t.Clips);

    /// <summary>O estilo de texto do pedaço (o escolhido, ou o 1º com fonte própria).</summary>
    public (TextStyleDef Style, FontAtlas Atlas)? TextStyle(EditClip c)
    {
        string? id = c.Style.Length > 0 ? c.Style : fonts.Styles.FirstOrDefault(s => s.Font != "BIOS")?.Id;
        return TextScreens.StyleById(media.ProjectDir, fonts, id);
    }

    public RgbFrame Frame(int index, bool missingAsPlaceholder = true)
    {
        double t = index / (double)edit.Fps;
        var f = new RgbFrame(edit.Width, edit.Height);
        byte[] bg = edit.Background is { Length: 3 } b ? b : [0, 0, 0];
        f.Fill(0, 0, edit.Width, edit.Height, bg[0], bg[1], bg[2]);
        foreach (EditTrack track in edit.Tracks)
        {
            if (track.Muted) continue;
            foreach (EditClip c in track.Clips)
            {
                if (t < c.Start - 1e-9 || t >= c.End - 1e-9) continue;
                double alpha = Opacity(c, t);
                switch (track.Kind)
                {
                    case EditTrackKind.Video:
                    case EditTrackKind.Imagem:
                    {
                        int k = (int)Math.Floor((t - c.Start) * edit.Fps + 1e-6);
                        byte[]? px = media.VideoFrame(c, edit, k);
                        if (px == null)
                        {
                            if (missingAsPlaceholder) Placeholder(f);
                            continue;
                        }
                        Blend(f, px, alpha);
                        break;
                    }
                    case EditTrackKind.Legenda:
                    case EditTrackKind.Titulo:
                        DrawText(f, track.Kind, c, t, alpha);
                        break;
                }
            }
        }
        return f;
    }

    private void DrawText(RgbFrame f, EditTrackKind kind, EditClip c, double t, double alpha)
    {
        if (c.Text.Length == 0 || TextStyle(c) is not var (st, a)) return;
        int tMs = (int)Math.Round((t - c.Start) * 1000);
        int lines = c.Text.Split('\n').Length, step = Math.Max(1, (a.LineHeight + st.LineSpacing) * st.Scale);
        int x, y;
        if (kind == EditTrackKind.Legenda)
        {
            x = st.Align switch { TextAlign.Esquerda => 16, TextAlign.Direita => f.Width - 16, _ => f.Width / 2 };
            y = f.Height - SubtitleMargin - lines * step;
        }
        else
        {
            (x, y) = (c.X, c.Y);
        }
        if (alpha >= 1)
        {
            a.Draw(f, c.Text, st, x, y, tMs);
            return;
        }
        // entrada/saída suaves: desenha numa cópia e mistura
        var layer = new RgbFrame(f.Width, f.Height);
        Buffer.BlockCopy(f.Pixels, 0, layer.Pixels, 0, f.Pixels.Length);
        a.Draw(layer, c.Text, st, x, y, tMs);
        int k = (int)Math.Round(alpha * 256);
        for (int i = 0; i < f.Pixels.Length; i++) f.Pixels[i] = (byte)((f.Pixels[i] * (256 - k) + layer.Pixels[i] * k) >> 8);
    }

    private static void Blend(RgbFrame f, byte[] rgba, double alpha)
    {
        int ka = (int)Math.Round(alpha * 256);
        for (int i = 0, n = f.Width * f.Height; i < n; i++)
        {
            int a = rgba[i * 4 + 3] * ka / 255;
            if (a == 0) continue;
            for (int ch = 0; ch < 3; ch++)
            {
                int d = i * 3 + ch;
                f.Pixels[d] = (byte)((f.Pixels[d] * (256 - a) + rgba[i * 4 + ch] * a) >> 8);
            }
        }
    }

    /// <summary>Quadro ainda não lido: xadrez cinza (só na prévia).</summary>
    private static void Placeholder(RgbFrame f)
    {
        for (int y = 0; y < f.Height; y++)
        {
            for (int x = 0; x < f.Width; x++)
            {
                byte v = (byte)(((x >> 4) + (y >> 4)) % 2 == 0 ? 60 : 80);
                int i = (y * f.Width + x) * 3;
                f.Pixels[i] = f.Pixels[i + 1] = f.Pixels[i + 2] = v;
            }
        }
    }

    /// <summary>Amostras de som por quadro (a taxa sempre divide os quadros por segundo permitidos).</summary>
    public int SamplesPerFrame => edit.AudioRate / edit.Fps;

    /// <summary>O som da edição inteira: 16 bits, estéreo intercalado (ou mono), na taxa da edição.</summary>
    public short[] MixAudio(int fromFrame = 0)
    {
        int frames = edit.FrameCount, spf = SamplesPerFrame, n = Math.Max(0, (frames - fromFrame) * spf);
        var mix = new int[n * 2];
        double t0 = fromFrame / (double)edit.Fps;
        foreach (EditTrack track in edit.Tracks)
        {
            if (track.Muted || track.Kind is not (EditTrackKind.Audio or EditTrackKind.Video)) continue;
            foreach (EditClip c in track.Clips)
            {
                if (c.Volume == 0 || c.End <= t0) continue;
                short[] pcm = media.Audio(c, edit);
                int start = (int)Math.Round((c.Start - t0) * edit.AudioRate);
                int len = Math.Min(pcm.Length / 2, (int)Math.Round(c.Duration * edit.AudioRate));
                for (int s = 0; s < len; s++)
                {
                    int at = start + s;
                    if (at < 0) continue;
                    if (at >= n) break;
                    double tt = c.Start + s / (double)edit.AudioRate;
                    double g = c.Volume / 100.0 * Opacity(c, tt);
                    mix[at * 2] += (int)(pcm[s * 2] * g);
                    mix[at * 2 + 1] += (int)(pcm[s * 2 + 1] * g);
                }
            }
        }
        var outp = new short[edit.Stereo ? n * 2 : n];
        for (int s = 0; s < n; s++)
        {
            if (edit.Stereo)
            {
                outp[s * 2] = (short)Math.Clamp(mix[s * 2], short.MinValue, short.MaxValue);
                outp[s * 2 + 1] = (short)Math.Clamp(mix[s * 2 + 1], short.MinValue, short.MaxValue);
            }
            else
            {
                outp[s] = (short)Math.Clamp((mix[s * 2] + mix[s * 2 + 1]) / 2, short.MinValue, short.MaxValue);
            }
        }
        return outp;
    }

    /// <summary>Lê tudo que falta (FFmpeg). Devolve os problemas (arquivo que não existe, FFmpeg ausente...).</summary>
    public List<string> PrepareAll()
    {
        var p = new List<string>();
        foreach (EditClip c in VisualClips())
        {
            if (media.PrepareVideo(c, edit) is { } why) p.Add($"'{c.Source}': {why}");
        }
        return p;
    }

    /// <summary>Maior AVI sem compressão que o RIFF de 32 bits aceita (com folga).</summary>
    public const long MaxAviBytes = 1_900_000_000;

    public long AviBytes => (long)edit.FrameCount * (edit.Width * edit.Height * 3 + 8 + SamplesPerFrame * (edit.Stereo ? 4 : 2) + 8) + 4096;

    /// <summary>
    /// Grava a edição como AVI sem compressão (RGB 24 bits de baixo para cima e PCM de 16 bits na taxa da edição),
    /// quadro a quadro (não guarda o vídeo inteiro na memória), para o psxavenc converter.
    /// </summary>
    public void WriteAvi(string path, Action<int, int>? progress = null)
    {
        int n = edit.FrameCount, w = edit.Width, h = edit.Height, fps = edit.Fps, rate = edit.AudioRate, ch = edit.Stereo ? 2 : 1, spf = SamplesPerFrame;
        if (AviBytes > MaxAviBytes) throw new InvalidDataException("a edição passa de 1,9 GB sem compressão (diminua a duração ou o tamanho)");
        short[] audio = MixAudio();
        int vBytes = w * h * 3, aBytes = spf * ch * 2;
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);
        void Tag(string s) => bw.Write(Encoding.ASCII.GetBytes(s));
        void Ints(params int[] v)
        {
            foreach (int x in v) bw.Write(x);
        }
        int strhLen = 56, strfVLen = 40, strfALen = 16;
        int strlV = 4 + 8 + strhLen + 8 + strfVLen, strlA = 4 + 8 + strhLen + 8 + strfALen;
        int hdrl = 4 + 8 + 56 + 8 + strlV + 8 + strlA;
        int movi = 4 + n * (8 + vBytes + 8 + aBytes);
        Tag("RIFF");
        bw.Write(4 + 8 + hdrl + 8 + movi);
        Tag("AVI ");
        Tag("LIST");
        bw.Write(hdrl);
        Tag("hdrl");
        Tag("avih");
        bw.Write(56);
        Ints(1000000 / fps, (vBytes + aBytes) * fps, 0, 0x10, n, 0, 2, vBytes, w, h, 0, 0, 0, 0);
        Tag("LIST");
        bw.Write(strlV);
        Tag("strl");
        Tag("strh");
        bw.Write(strhLen);
        Tag("vids");
        Tag("DIB ");
        Ints(0, 0, 0, 1, fps, 0, n, vBytes, -1, 0);
        bw.Write(new byte[8]);
        Tag("strf");
        bw.Write(strfVLen);
        Ints(40, w, h, 1 | (24 << 16), 0, vBytes, 0, 0, 0, 0);
        Tag("LIST");
        bw.Write(strlA);
        Tag("strl");
        Tag("strh");
        bw.Write(strhLen);
        Tag("auds");
        bw.Write(new byte[4]);
        Ints(0, 0, 0, 1, rate, 0, spf * n, aBytes, -1, ch * 2);
        bw.Write(new byte[8]);
        Tag("strf");
        bw.Write(strfALen);
        bw.Write((short)1);
        bw.Write((short)ch);
        Ints(rate, rate * ch * 2);
        bw.Write((short)(ch * 2));
        bw.Write((short)16);
        Tag("LIST");
        bw.Write(movi);
        Tag("movi");
        var px = new byte[vBytes];
        var snd = new byte[aBytes];
        for (int i = 0; i < n; i++)
        {
            RgbFrame f = Frame(i, missingAsPlaceholder: false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int s = (y * w + x) * 3, d = ((h - 1 - y) * w + x) * 3; // AVI: de baixo para cima, BGR
                    px[d] = f.Pixels[s + 2];
                    px[d + 1] = f.Pixels[s + 1];
                    px[d + 2] = f.Pixels[s];
                }
            }
            Tag("00db");
            bw.Write(vBytes);
            bw.Write(px);
            Array.Clear(snd);
            int from = i * spf * ch;
            Buffer.BlockCopy(audio, from * 2, snd, 0, Math.Min(aBytes, Math.Max(0, (audio.Length - from) * 2)));
            Tag("01wb");
            bw.Write(aBytes);
            bw.Write(snd);
            progress?.Invoke(i + 1, n);
        }
    }
}

/// <summary>A ponte entre a edição e o build dos vídeos (GameVideos): impressão digital, AVI para o psxavenc e os campos do vídeo.</summary>
public static class EditBuild
{
    public static string IdOf(string source) => source[VideoEdit.Prefix.Length..].Trim().ToUpperInvariant();

    public static string CacheDir(string projectDir) =>
        Path.Combine(Path.GetTempPath(), "ps1engine_midia", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(projectDir).ToUpperInvariant())))[..16]);

    public static VideoEdit? TryLoad(string projectDir, string source)
    {
        string p = VideoEdit.PathIn(projectDir, IdOf(source));
        try
        {
            return File.Exists(p) ? VideoEdit.Load(p) : null;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>O vídeo com o tamanho, os quadros por segundo e o som da edição (os do videos.json não valem para ela).</summary>
    public static VideoDef Effective(string projectDir, VideoDef v)
    {
        if (!VideoEdit.IsEdit(v.Source) || TryLoad(projectDir, v.Source) is not { } e) return v;
        VideoDef c = v.Clone();
        (c.Width, c.Height, c.Fps, c.AudioRate, c.Stereo) = (e.Width, e.Height, e.Fps, e.AudioRate, e.Stereo);
        return c;
    }

    /// <summary>Muda quando a edição, um arquivo usado por ela ou as fontes/estilos mudam.</summary>
    public static string Fingerprint(string projectDir, string source)
    {
        string p = VideoEdit.PathIn(projectDir, IdOf(source));
        var sb = new StringBuilder(File.Exists(p) ? File.ReadAllText(p) : "(sem edição)");
        if (TryLoad(projectDir, source) is { } e)
        {
            foreach (EditClip c in e.Tracks.SelectMany(t => t.Clips).Where(c => c.Source.Length > 0).DistinctBy(c => c.Source))
            {
                string f = Path.IsPathRooted(c.Source) ? c.Source : Path.Combine(projectDir, c.Source);
                sb.Append('|').Append(c.Source).Append(':').Append(File.Exists(f) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))) : "falta");
            }
            if (e.Tracks.Any(t => t.Kind is EditTrackKind.Legenda or EditTrackKind.Titulo && t.Clips.Count > 0))
            {
                string fj = FontsFile.PathIn(projectDir);
                sb.Append("|fontes:").Append(File.Exists(fj) ? File.ReadAllText(fj) : string.Empty);
                FontsFile fonts = File.Exists(fj) ? FontsFile.Load(projectDir) : new FontsFile();
                foreach (GameFontDef g in fonts.Fonts)
                {
                    string? ff = FontAtlas.ResolveSource(projectDir, g.Source);
                    sb.Append('|').Append(g.Source).Append(':').Append(ff != null ? new FileInfo(ff).Length : 0);
                }
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>Monta a edição num AVI (FFmpeg lê as origens). Devolve null se deu certo ou o motivo.</summary>
    public static string? WriteAvi(string projectDir, string source, string avi, Action<string>? log = null)
    {
        if (TryLoad(projectDir, source) is not { } e) return $"a edição '{IdOf(source)}' não existe ou não abre (edits/{IdOf(source).ToLowerInvariant()}.edit.json)";
        List<string> p = e.Validate();
        if (p.Count > 0) return "edição: " + string.Join("; ", p);
        var media = new MediaCache(projectDir, Ffmpeg.Find(projectDir), CacheDir(projectDir));
        var r = new EditRenderer(e, FontsFile.Load(projectDir), media);
        List<string> missing = r.PrepareAll();
        if (missing.Count > 0) return string.Join("; ", missing);
        if (r.AviBytes > EditRenderer.MaxAviBytes) return "a edição passa de 1,9 GB sem compressão (diminua a duração ou o tamanho)";
        r.WriteAvi(avi, (i, n) =>
        {
            if (i == n || i % (e.Fps * 10) == 0) log?.Invoke($"   edição {e.Id}: quadro {i} de {n}");
        });
        return null;
    }
}
