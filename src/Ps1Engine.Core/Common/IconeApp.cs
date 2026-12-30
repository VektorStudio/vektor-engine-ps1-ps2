using SkiaSharp;

namespace Ps1Engine.Core.Common;

/// <summary>
/// O ícone do aplicativo (item 47): uma imagem vira o <c>.ico</c> do Windows com 16, 32, 48 e 256 px (cada tamanho é um
/// PNG dentro do .ico, o formato que o Windows aceita desde o Vista). A imagem é centralizada num quadrado transparente.
/// O Studio usa o <see cref="Destino"/> como o ícone das janelas e do .exe quando o arquivo existe.
/// </summary>
public static class IconeApp
{
    public static readonly int[] Tamanhos = [16, 32, 48, 256];

    /// <summary>Onde o Studio procura o ícone (no código; o build copia para a saída).</summary>
    public static string Destino(string root) => Path.Combine(root, "src", "Ps1Engine.Studio", "Assets", "app.ico");

    /// <summary>
    /// O .ico da imagem (PNG, JPG ou BMP). Com <paramref name="semFundo"/>, o fundo liso de fora (a cor dos cantos, com
    /// a tolerância do ruído do JPG) fica transparente, preenchido a partir das 4 pontas: o que está dentro do desenho não
    /// é tocado. Lança <see cref="InvalidDataException"/> se ela não abre.
    /// </summary>
    public static byte[] Gerar(byte[] imagem, bool semFundo = false)
    {
        // o Decode do Skia lança ArgumentNullException quando não reconhece o formato (sem codec)
        SKBitmap? lida;
        try
        {
            lida = SKBitmap.Decode(imagem);
        }
        catch (ArgumentNullException)
        {
            lida = null;
        }
        using SKBitmap lidaOk = lida ?? throw new InvalidDataException("a imagem não abre (use PNG, JPG ou BMP)");
        using SKBitmap fonte = Aparar(SemFundo(lidaOk, semFundo ? Tolerancia : -1));
        var pngs = new List<byte[]>();
        foreach (int t in Tamanhos)
        {
            using var b = new SKBitmap(new SKImageInfo(t, t, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(b))
            {
                c.Clear(SKColors.Transparent);
                float s = Math.Min((float)t / fonte.Width, (float)t / fonte.Height);
                float w = fonte.Width * s, h = fonte.Height * s;
                using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
                c.DrawBitmap(fonte, new SKRect((t - w) / 2, (t - h) / 2, (t + w) / 2, (t + h) / 2), p);
            }
            using SKData png = b.Encode(SKEncodedImageFormat.Png, 100);
            pngs.Add(png.ToArray());
        }
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write((ushort)0); // reservado
        bw.Write((ushort)1); // 1 = ícone
        bw.Write((ushort)pngs.Count);
        int offset = 6 + 16 * pngs.Count;
        for (int i = 0; i < pngs.Count; i++)
        {
            int t = Tamanhos[i];
            bw.Write((byte)(t >= 256 ? 0 : t)); // 0 = 256
            bw.Write((byte)(t >= 256 ? 0 : t));
            bw.Write((byte)0); // sem paleta
            bw.Write((byte)0);
            bw.Write((ushort)1); // planos
            bw.Write((ushort)32); // bits por pixel
            bw.Write(pngs[i].Length);
            bw.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (byte[] p in pngs) bw.Write(p);
        bw.Flush();
        return ms.ToArray();
    }

    /// <summary>A diferença máxima de um canal para a cor do canto ainda contar como o fundo.</summary>
    public const int Tolerancia = 40;

    /// <summary>Uma cópia RGBA da imagem; com a tolerância (>= 0), o fundo ligado às pontas fica transparente.</summary>
    public static SKBitmap SemFundo(SKBitmap img, int tolerancia)
    {
        var b = new SKBitmap(new SKImageInfo(img.Width, img.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var c = new SKCanvas(b))
        {
            c.Clear(SKColors.Transparent);
            c.DrawBitmap(img, 0, 0);
        }
        if (tolerancia < 0) return b;
        int w = b.Width, h = b.Height;
        var visto = new bool[w * h];
        var fila = new Queue<(int X, int Y, SKColor Ref)>();
        foreach (var (x, y) in new[] { (0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1) })
            fila.Enqueue((x, y, b.GetPixel(x, y)));
        while (fila.Count > 0)
        {
            var (x, y, r) = fila.Dequeue();
            if (x < 0 || y < 0 || x >= w || y >= h || visto[y * w + x]) continue;
            SKColor p = b.GetPixel(x, y);
            // o que já era transparente segue o fundo; o resto, só perto da cor do canto
            if (p.Alpha != 0 && (Math.Abs(p.Red - r.Red) > tolerancia || Math.Abs(p.Green - r.Green) > tolerancia || Math.Abs(p.Blue - r.Blue) > tolerancia)) continue;
            visto[y * w + x] = true;
            b.SetPixel(x, y, SKColors.Transparent);
            fila.Enqueue((x + 1, y, r));
            fila.Enqueue((x - 1, y, r));
            fila.Enqueue((x, y + 1, r));
            fila.Enqueue((x, y - 1, r));
        }
        return b;
    }

    /// <summary>Corta as bordas totalmente transparentes (o desenho ocupa o ícone todo); devolve a própria imagem se não há.</summary>
    private static SKBitmap Aparar(SKBitmap b)
    {
        int x0 = b.Width, y0 = b.Height, x1 = -1, y1 = -1;
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
                if (b.GetPixel(x, y).Alpha != 0)
                {
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                }
        if (x1 < 0 || (x0 == 0 && y0 == 0 && x1 == b.Width - 1 && y1 == b.Height - 1)) return b;
        var r = new SKBitmap(new SKImageInfo(x1 - x0 + 1, y1 - y0 + 1, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        b.ExtractSubset(r, new SKRectI(x0, y0, x1 + 1, y1 + 1));
        var copia = r.Copy();
        r.Dispose();
        b.Dispose();
        return copia;
    }
}
