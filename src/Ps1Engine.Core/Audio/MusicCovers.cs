using System.Globalization;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;
using SkiaSharp;

namespace Ps1Engine.Core.Audio;

/// <summary>
/// Capas da sala de som (96x96, TIM de 16 bits em \ASSETS\COVERS\CAPA&lt;NN&gt;.TIM, NN = faixa do CD). A capa vem de
/// uma imagem do projeto (MusicTrackDef.Cover, cortada para encher o quadrado) ou é gerada: degradê na cor do modo
/// da música, linhas de TV, o número da faixa grande e o título com as fontes do pacote. O jogo lê a capa do CD
/// quando a música é escolhida e copia direto para a tela (não ocupa a VRAM das texturas).
/// </summary>
public static class MusicCovers
{
    public const int Size = 96;
    public const string Folder = "assets/covers";

    public static string FileName(int cdTrack) => string.Create(CultureInfo.InvariantCulture, $"capa{cdTrack:00}.tim");

    public static string CdPath(int cdTrack) => string.Create(CultureInfo.InvariantCulture, $"\\ASSETS\\COVERS\\CAPA{cdTrack:00}.TIM;1");

    /// <summary>A cor do modo (em cima e embaixo do degradê).</summary>
    public static ((byte, byte, byte) Top, (byte, byte, byte) Bottom) ModeColors(MusicMode m) => m switch
    {
        MusicMode.Perseguicao => ((200, 30, 30), (40, 0, 0)),
        MusicMode.Tensao => ((210, 110, 20), (50, 15, 0)),
        MusicMode.Menu => ((120, 60, 200), (20, 5, 50)),
        MusicMode.Abertura => ((220, 180, 60), (60, 30, 0)),
        MusicMode.Final => ((60, 110, 220), (5, 10, 50)),
        MusicMode.Ambiente => ((40, 160, 150), (0, 30, 35)),
        MusicMode.Susto => ((170, 20, 70), (30, 0, 15)),
        _ => ((50, 140, 70), (5, 30, 10)), // exploração
    };

    /// <summary>A capa gerada: degradê, linhas de TV, a faixa grande e o título em até 3 linhas.</summary>
    public static RgbFrame Generate(string projectDir, int cdTrack, string title, MusicMode mode, string genre)
    {
        var f = new RgbFrame(Size, Size);
        var (top, bottom) = ModeColors(mode);
        for (int y = 0; y < Size; y++)
        {
            float t = y / (float)(Size - 1);
            int shade = y % 3 == 2 ? 70 : 100; // linhas de TV
            byte C(byte a, byte b) => (byte)((a + (b - a) * t) * shade / 100);
            for (int x = 0; x < Size; x++)
            {
                int i = (y * Size + x) * 3;
                f.Pixels[i] = C(top.Item1, bottom.Item1);
                f.Pixels[i + 1] = C(top.Item2, bottom.Item2);
                f.Pixels[i + 2] = C(top.Item3, bottom.Item3);
            }
        }
        // moldura escura
        for (int k = 0; k < Size; k++)
        {
            foreach (int i in new[] { k, (Size - 1) * Size + k, k * Size, k * Size + Size - 1 })
            {
                f.Pixels[i * 3] = f.Pixels[i * 3 + 1] = f.Pixels[i * 3 + 2] = 10;
            }
        }
        FontAtlas? big = TextScreens.Atlas(projectDir, new GameFontDef { Id = "CAPA1", Source = "pacote:pressstart2p/PressStart2P-Regular.ttf", Size = 16, Outline = 1 });
        FontAtlas? small = TextScreens.Atlas(projectDir, new GameFontDef { Id = "CAPA2", Source = "pacote:silkscreen/Silkscreen-Regular.ttf", Size = 8, Outline = 1 });
        big?.Draw(f, cdTrack.ToString("00", CultureInfo.InvariantCulture), new TextStyleDef { Font = "CAPA1", Color = [255, 255, 255], Shadow = true, ShadowColor = [0, 0, 0], Align = TextAlign.Centro, Scale = 2 }, Size / 2, 17);
        if (small != null)
        {
            var st = new TextStyleDef { Font = "CAPA2", Color = [255, 240, 200], Align = TextAlign.Centro };
            small.Draw(f, GameFlowDef.ForBiosFont(genre).ToUpperInvariant(), new TextStyleDef { Font = "CAPA2", Color = [230, 230, 230], Align = TextAlign.Centro }, Size / 2, 3);
            // título em linhas de até 12 letras (a Silkscreen de 8 px com contorno tem ~7 px por letra)
            var lines = new List<string>();
            string cur = string.Empty;
            foreach (string w in GameFlowDef.ForBiosFont(title).ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (cur.Length > 0 && cur.Length + 1 + w.Length > 12)
                {
                    lines.Add(cur);
                    cur = w;
                }
                else
                {
                    cur = cur.Length == 0 ? w : cur + " " + w;
                }
            }
            if (cur.Length > 0) lines.Add(cur);
            for (int k = 0; k < Math.Min(3, lines.Count); k++) small.Draw(f, lines[k].Length > 12 ? lines[k][..12] : lines[k], st, Size / 2, 54 + k * 12);
        }
        return f;
    }

    /// <summary>Uma imagem (PNG, JPG, BMP...) cortada para encher o quadrado de 96x96.</summary>
    public static RgbFrame FromImage(string file)
    {
        using SKBitmap src = SKBitmap.Decode(file) ?? throw new InvalidDataException($"'{Path.GetFileName(file)}' não é uma imagem que dá para ler");
        int side = Math.Min(src.Width, src.Height);
        using var square = new SKBitmap(side, side);
        using (var c = new SKCanvas(square))
        {
            c.DrawBitmap(src, new SKRect((src.Width - side) / 2f, (src.Height - side) / 2f, (src.Width + side) / 2f, (src.Height + side) / 2f), new SKRect(0, 0, side, side));
        }
        using SKBitmap small = square.Resize(new SKImageInfo(Size, Size), SKFilterQuality.High);
        var f = new RgbFrame(Size, Size);
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                SKColor p = small.GetPixel(x, y);
                int i = (y * Size + x) * 3;
                f.Pixels[i] = p.Red;
                f.Pixels[i + 1] = p.Green;
                f.Pixels[i + 2] = p.Blue;
            }
        }
        return f;
    }

    /// <summary>Grava as capas das faixas (as que mudaram) e apaga as que sobraram. Devolve (faixa, TIM) na ordem.</summary>
    public static List<(int CdTrack, byte[] Tim)> Build(string projectDir, MusicFile f, IEnumerable<(CdMusicItem Item, int CdTrack)> tracks, List<string> problems)
    {
        string dir = Path.Combine(projectDir, Folder.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(dir);
        var result = new List<(int, byte[])>();
        foreach (var (it, track) in tracks)
        {
            MusicTrackDef? t = it.TrackId == null ? null : f.Tracks.Find(x => x.Id == it.TrackId);
            RgbFrame frame;
            try
            {
                frame = t != null && t.Cover.Length > 0
                    ? FromImage(Path.Combine(projectDir, t.Cover))
                    : Generate(projectDir, track, t?.Title ?? "Ambiente " + Path.GetFileNameWithoutExtension(it.Ambience ?? string.Empty), t?.Mode ?? MusicMode.Ambiente, t?.Genre ?? "Ambiente");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                problems.Add($"Músicas: capa de '{it.Key}': {ex.Message}");
                continue;
            }
            byte[] tim = SplashImage.Tim16(Size, Size, frame.Pixels);
            string p = Path.Combine(dir, FileName(track));
            if (!File.Exists(p) || !File.ReadAllBytes(p).AsSpan().SequenceEqual(tim)) File.WriteAllBytes(p, tim);
            result.Add((track, tim));
        }
        var keep = result.Select(r => FileName(r.Item1)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string old in Directory.GetFiles(dir, "capa*.tim"))
        {
            if (!keep.Contains(Path.GetFileName(old))) File.Delete(old);
        }
        return result;
    }
}
