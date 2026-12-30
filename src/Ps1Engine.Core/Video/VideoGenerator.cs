using System.Text;

namespace Ps1Engine.Core.Video;

/// <summary>Um quadro RGB de 24 bits (de cima para baixo, da esquerda para a direita).</summary>
public sealed class RgbFrame(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Pixels { get; } = new byte[width * height * 3];

    public void Fill(int x0, int y0, int x1, int y1, byte r, byte g, byte b)
    {
        for (int y = Math.Max(0, y0); y < Math.Min(Height, y1); y++)
        {
            for (int x = Math.Max(0, x0); x < Math.Min(Width, x1); x++)
            {
                int i = (y * Width + x) * 3;
                Pixels[i] = r;
                Pixels[i + 1] = g;
                Pixels[i + 2] = b;
            }
        }
    }

    /// <summary>Média da cor de um quadrado (x, y = centro; lado = size).</summary>
    public (byte R, byte G, byte B) Average(int cx, int cy, int size = 8)
    {
        long r = 0, g = 0, b = 0, n = 0;
        for (int y = cy - size / 2; y < cy + size / 2; y++)
        {
            for (int x = cx - size / 2; x < cx + size / 2; x++)
            {
                int i = (y * Width + x) * 3;
                r += Pixels[i];
                g += Pixels[i + 1];
                b += Pixels[i + 2];
                n++;
            }
        }
        return ((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }
}

/// <summary>
/// Vídeos gerados pelo próprio Studio (sem direitos de terceiros), para o exemplo e para o autoteste: a "cartela" é a
/// abertura do motor (fundo azul-escuro, faixas coloridas que entram, o nome "VEKTOR ENGINE" em letras de blocos e um
/// acorde), com quatro blocos de cor fixos nos cantos, que o STRTEST compara no PS1. Grava AVI sem compressão (RGB 24
/// bits + PCM 16 bits), que o psxavenc lê.
/// </summary>
public static class VideoGenerator
{
    public const string Prefix = "gerado:";
    public const int Fps = 15;

    /// <summary>Os vídeos que o Studio sabe gerar (id, nome).</summary>
    public static readonly (string Id, string Name)[] Presets = [("cartela", "Abertura da Vektor Engine (cartela, 4 s)")];

    public static bool IsGenerated(string? source) => source != null && source.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Os 4 pontos que o autoteste confere (centros dos blocos dos cantos, na tela de 320x240).</summary>
    public static readonly (int X, int Y)[] CheckPoints = [(40, 40), (280, 40), (40, 200), (280, 200)];

    private static readonly (byte R, byte G, byte B)[] CornerColors = [(220, 40, 40), (40, 200, 60), (40, 70, 220), (230, 220, 210)];

    // letras de 5x7 (só as do nome)
    private static readonly Dictionary<char, string[]> Font = new()
    {
        ['R'] = ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
        ['U'] = ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
        ['M'] = ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
        ['B'] = ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
        ['L'] = ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
        ['D'] = ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
        ['X'] = ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
        ['P'] = ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
        ['S'] = ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
        ['1'] = ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
        ['E'] = ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
        ['N'] = ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
        ['G'] = ["01111", "10000", "10000", "10111", "10001", "10001", "01111"],
        ['I'] = ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
        [' '] = ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
        // as letras do nome Vektor (22/11/2026)
        ['V'] = ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
        ['K'] = ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
        ['T'] = ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
        ['O'] = ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    };

    /// <summary>Quantos quadros o vídeo gerado tem.</summary>
    public static int FrameCount(string preset) => preset switch
    {
        "cartela" => 4 * Fps,
        _ => throw new ArgumentException($"vídeo gerado desconhecido: {preset}", nameof(preset)),
    };

    /// <summary>Quadro i (0 = o primeiro) do vídeo gerado.</summary>
    public static RgbFrame Frame(string preset, int i)
    {
        int n = FrameCount(preset);
        var f = new RgbFrame(320, 240);
        f.Fill(0, 0, 320, 240, 12, 16, 40);
        float t = (float)i / (n - 1);
        // faixas que entram da esquerda (uma por cor)
        (byte, byte, byte)[] bars = [(200, 60, 60), (220, 160, 40), (60, 180, 90), (60, 120, 220)];
        for (int k = 0; k < bars.Length; k++)
        {
            float start = k * 0.12f;
            float u = Math.Clamp((t - start) / 0.35f, 0, 1);
            int len = (int)(u * 240);
            var (r, g, b) = bars[k];
            f.Fill(40, 150 + k * 8, 40 + len, 156 + k * 8, r, g, b);
        }
        // nome em blocos, aparecendo letra a letra
        const string name = "VEKTOR";
        int shown = Math.Clamp((int)(t * 1.6f * name.Length) + 1, 0, name.Length);
        const int px = 5; // tamanho do bloco: 6 letras x 6 colunas x 5 px = 175 px (cabe nos 320)
        int x0 = (320 - (name.Length * 6 - 1) * px) / 2;
        for (int c = 0; c < shown; c++)
        {
            string[] glyph = Font[name[c]];
            for (int gy = 0; gy < 7; gy++)
            {
                for (int gx = 0; gx < 5; gx++)
                {
                    if (glyph[gy][gx] == '1') f.Fill(x0 + (c * 6 + gx) * px, 75 + gy * px, x0 + (c * 6 + gx) * px + px - 1, 75 + gy * px + px - 1, 240, 235, 220);
                }
            }
        }
        // "ENGINE" menor, embaixo do nome, depois que a última letra apareceu (6 letras x 6 colunas x 3 px = 105 px)
        if (shown == name.Length)
        {
            const string sub = "ENGINE";
            const int spx = 3;
            int sx0 = (320 - (sub.Length * 6 - 1) * spx) / 2;
            for (int c = 0; c < sub.Length; c++)
            {
                string[] glyph = Font[sub[c]];
                for (int gy = 0; gy < 7; gy++)
                {
                    for (int gx = 0; gx < 5; gx++)
                    {
                        if (glyph[gy][gx] == '1') f.Fill(sx0 + (c * 6 + gx) * spx, 118 + gy * spx, sx0 + (c * 6 + gx) * spx + spx - 1, 118 + gy * spx + spx - 1, 240, 235, 220);
                    }
                }
            }
        }
        // blocos fixos dos cantos (32x32), para o autoteste conferir a cor no PS1
        for (int k = 0; k < 4; k++)
        {
            var (cx, cy) = CheckPoints[k];
            var (r, g, b) = CornerColors[k];
            f.Fill(cx - 16, cy - 16, cx + 16, cy + 16, r, g, b);
        }
        return f;
    }

    /// <summary>Som do vídeo gerado: mono, 44100 Hz (um acorde de lá maior que some devagar).</summary>
    public static short[] Audio(string preset)
    {
        int n = FrameCount(preset) * 44100 / Fps;
        var pcm = new short[n];
        double[] notes = [220, 277.18, 329.63, 440];
        for (int i = 0; i < n; i++)
        {
            double tt = i / 44100.0, env = Math.Min(1, tt * 8) * Math.Exp(-tt * 0.9);
            double v = notes.Sum(fr => Math.Sin(2 * Math.PI * fr * tt)) / notes.Length;
            pcm[i] = (short)Math.Round(v * env * 9000);
        }
        return pcm;
    }

    /// <summary>Grava o vídeo gerado como AVI sem compressão (RGB 24 bits, de baixo para cima; PCM 16 bits mono).</summary>
    public static void WriteAvi(string preset, string path)
    {
        int n = FrameCount(preset), w = 320, h = 240, rate = 44100, spf = rate / Fps;
        short[] audio = Audio(preset);
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);
        byte[] Chunk(string tag, byte[] body)
        {
            var ms = new MemoryStream();
            var b = new BinaryWriter(ms);
            b.Write(Encoding.ASCII.GetBytes(tag));
            b.Write(body.Length);
            b.Write(body);
            if (body.Length % 2 == 1) b.Write((byte)0);
            return ms.ToArray();
        }
        byte[] List(string kind, params byte[][] parts)
        {
            byte[] inner = [.. Encoding.ASCII.GetBytes(kind), .. parts.SelectMany(x => x)];
            return [.. Encoding.ASCII.GetBytes("LIST"), .. BitConverter.GetBytes(inner.Length), .. inner];
        }
        byte[] Ints(params int[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
        byte[] avih = Ints(1000000 / Fps, 0, 0, 0x10, n, 0, 2, 0, w, h, 0, 0, 0, 0);
        byte[] strhV = [.. Encoding.ASCII.GetBytes("vidsDIB "), .. Ints(0, 0, 0, 1, Fps, 0, n, w * h * 3, -1, 0), .. new byte[8]];
        byte[] strfV = Ints(40, w, h, 1 | (24 << 16), 0, w * h * 3, 0, 0, 0, 0);
        byte[] strhA = [.. Encoding.ASCII.GetBytes("auds"), .. new byte[4], .. Ints(0, 0, 0, 1, rate, 0, spf * n, 0, -1, 2), .. new byte[8]];
        byte[] strfA = [.. BitConverter.GetBytes((short)1), .. BitConverter.GetBytes((short)1), .. Ints(rate, rate * 2), .. BitConverter.GetBytes((short)2), .. BitConverter.GetBytes((short)16)];
        byte[] hdrl = List("hdrl", Chunk("avih", avih), List("strl", Chunk("strh", strhV), Chunk("strf", strfV)), List("strl", Chunk("strh", strhA), Chunk("strf", strfA)));
        var movi = new List<byte[]>();
        for (int i = 0; i < n; i++)
        {
            RgbFrame f = Frame(preset, i);
            var px = new byte[w * h * 3];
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
            movi.Add(Chunk("00db", px));
            byte[] snd = new byte[spf * 2];
            Buffer.BlockCopy(audio, i * spf * 2, snd, 0, snd.Length);
            movi.Add(Chunk("01wb", snd));
        }
        byte[] moviList = List("movi", [.. movi]);
        byte[] riff = [.. Encoding.ASCII.GetBytes("AVI "), .. hdrl, .. moviList];
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(riff.Length);
        bw.Write(riff);
    }
}
