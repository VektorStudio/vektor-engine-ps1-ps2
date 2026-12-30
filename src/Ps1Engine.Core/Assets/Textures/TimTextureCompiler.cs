using System.Runtime.InteropServices;

namespace Ps1Engine.Core.Assets.Textures;

public enum TimBppMode
{
    Bpp4 = 0,
    Bpp8 = 1
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct TimHeader
{
    public uint Magic; // 0x00000010
    public uint Flags; // 0x08 para 4-bit com CLUT, 0x09 para 8-bit com CLUT
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct TimBlockHeader
{
    public uint BSize;
    public ushort Dx;
    public ushort Dy;
    public ushort Width;
    public ushort Height;
}

/// <summary>
/// Como as cores que não estão na paleta viram cores dela (B2, 26/10): a mais próxima (o de antes), a difusão do erro de
/// Floyd–Steinberg (o degradê de foto: o erro de cada pixel passa para os vizinhos) ou a matriz de Bayer 4x4 (o padrão
/// fixo, que não "anda" quando a textura repete e fica estável em tela pequena).
/// </summary>
public enum TimDither
{
    Nenhum = 0,
    FloydSteinberg = 1,
    Ordenado = 2
}

public sealed class RgbaColor
{
    public byte R { get; set; }
    public byte G { get; set; }
    public byte B { get; set; }
    public byte A { get; set; }

    public RgbaColor(byte r, byte g, byte b, byte a = 255)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }
}

public static class TimTextureCompiler
{
    public const uint TimMagic = 0x00000010;

    public static byte[] Compile(int width, int height, ReadOnlySpan<RgbaColor> pixels, TimBppMode bppMode,
                                 TimDither dither = TimDither.Nenhum)
    {
        int maxColors = bppMode == TimBppMode.Bpp4 ? 16 : 256;
        List<ushort> palette = BuildPalette(pixels, maxColors);
        byte[] indices = QuantizeAndDither(width, height, pixels, palette, dither);

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);

        WriteTimHeader(w, bppMode);
        WriteClutBlock(w, palette);
        WritePixelBlock(w, width, height, indices, bppMode);

        return ms.ToArray();
    }

    /// <summary>
    /// TIM com a paleta e os índices dados, sem recalcular nada (o editor de pixel art: a cor que a pessoa escolheu é a
    /// que vai para a VRAM). A paleta tem 16 (4 bits) ou 256 (8 bits) cores BGR555; 0x0000 é transparente no PS1.
    /// </summary>
    public static byte[] CompileIndexed(int width, int height, ReadOnlySpan<byte> indices, IReadOnlyList<ushort> palette, TimBppMode bppMode)
    {
        int maxColors = bppMode == TimBppMode.Bpp4 ? 16 : 256;
        if (palette.Count != maxColors) throw new ArgumentException($"A paleta precisa de {maxColors} cores (tem {palette.Count}).", nameof(palette));
        if (indices.Length != width * height) throw new ArgumentException("Um índice por pixel.", nameof(indices));
        byte[] idx = indices.ToArray();
        if (idx.Any(i => i >= maxColors)) throw new ArgumentException($"Índice de cor fora da paleta de {maxColors}.", nameof(indices));
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        WriteTimHeader(w, bppMode);
        WriteClutBlock(w, [.. palette]);
        WritePixelBlock(w, width, height, idx, bppMode);
        return ms.ToArray();
    }

    /// <summary>
    /// Uma paleta só para várias imagens (B1, a paleta da sala): o median cut sobre os pixels de todas juntas. As texturas
    /// compiladas com ela (<see cref="CompileWithPalette"/>) saem com a mesma CLUT e o alocador da VRAM carrega uma vez.
    /// </summary>
    public static List<ushort> BuildSharedPalette(IEnumerable<RgbaColor[]> images, int maxColors)
    {
        ArgumentNullException.ThrowIfNull(images);
        RgbaColor[] todos = images.SelectMany(i => i).ToArray();
        return BuildPalette(todos, maxColors);
    }

    /// <summary>A TIM com a paleta dada (16 ou 256 cores), as cores dos pixels levadas para ela com o dithering escolhido.</summary>
    public static byte[] CompileWithPalette(int width, int height, ReadOnlySpan<RgbaColor> pixels, IReadOnlyList<ushort> palette,
                                            TimBppMode bppMode, TimDither dither)
    {
        int maxColors = bppMode == TimBppMode.Bpp4 ? 16 : 256;
        if (palette.Count != maxColors) throw new ArgumentException($"A paleta precisa de {maxColors} cores (tem {palette.Count}).", nameof(palette));
        List<ushort> pal = [.. palette];
        byte[] indices = QuantizeAndDither(width, height, pixels, pal, dither);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        WriteTimHeader(w, bppMode);
        WriteClutBlock(w, pal);
        WritePixelBlock(w, width, height, indices, bppMode);
        return ms.ToArray();
    }

    /// <summary>
    /// A mesma TIM com várias linhas de paleta (B3, as variantes: a linha 0 é a original, as outras a mesma imagem com
    /// outras cores). Cada linha tem o tamanho da paleta da TIM (16 ou 256 cores).
    /// </summary>
    public static byte[] WithPaletteRows(ReadOnlySpan<byte> tim, IReadOnlyList<ushort[]> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        uint flags = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tim[4..]);
        if ((flags & 8) == 0) throw new ArgumentException("A TIM não tem paleta.");
        int clutLen = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tim[8..]);
        int cw = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tim[16..]);
        if (linhas.Count == 0 || linhas.Any(l => l.Length != cw)) throw new ArgumentException($"Cada linha de paleta precisa de {cw} cores.");
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(tim[..8]);
        w.Write((uint)(12 + cw * 2 * linhas.Count));
        w.Write(tim.Slice(12, 4));             // dx, dy
        w.Write((ushort)cw);
        w.Write((ushort)linhas.Count);
        foreach (ushort[] l in linhas)
            foreach (ushort c in l) w.Write(c);
        w.Write(tim[(8 + clutLen)..]);          // a imagem, igual
        return ms.ToArray();
    }

    /// <summary>
    /// TIM de cor direta, sem paleta: 16 bits (BGR555 com o bit STP, flags 2) ou 24 bits (RGB888, flags 3, só para MDEC
    /// ou cópia de VRAM; a GPU não desenha textura de 24 bits). Na de 24 bits a largura tem de ser par.
    /// </summary>
    public static byte[] CompileDirect(int width, int height, ReadOnlySpan<RgbaColor> pixels, bool bits24)
    {
        if (pixels.Length != width * height) throw new ArgumentException("Um pixel por posição.", nameof(pixels));
        if (bits24 && (width & 1) != 0) throw new ArgumentException("TIM de 24 bits precisa de largura par.", nameof(width));
        int wordWidth = bits24 ? width * 3 / 2 : width;
        byte[] data = new byte[wordWidth * 2 * height];
        for (int i = 0, o = 0; i < pixels.Length; i++)
        {
            RgbaColor c = pixels[i];
            if (bits24) { data[o++] = c.R; data[o++] = c.G; data[o++] = c.B; }
            else { ushort v = ConvertToBgr555(c); data[o++] = (byte)v; data[o++] = (byte)(v >> 8); }
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(TimMagic);
        w.Write(bits24 ? 3u : 2u);
        w.Write((uint)(12 + data.Length));
        w.Write((ushort)320); // dx
        w.Write((ushort)0);   // dy
        w.Write((ushort)wordWidth);
        w.Write((ushort)height);
        w.Write(data);
        return ms.ToArray();
    }

    private static void WriteTimHeader(BinaryWriter w, TimBppMode bppMode)
    {
        uint flags = bppMode == TimBppMode.Bpp4 ? 0x08u : 0x09u;
        w.Write(TimMagic);
        w.Write(flags);
    }

    private static void WriteClutBlock(BinaryWriter w, List<ushort> palette)
    {
        ushort count = (ushort)palette.Count;
        uint bsize = (uint)(12 + count * sizeof(ushort));

        w.Write(bsize);
        w.Write((ushort)0);   // dx
        w.Write((ushort)480); // dy
        w.Write(count);       // w
        w.Write((ushort)1);   // h

        foreach (ushort c in palette)
        {
            w.Write(c);
        }
    }

    private static void WritePixelBlock(BinaryWriter w, int width, int height, byte[] indices, TimBppMode bppMode)
    {
        ushort wordWidth = (ushort)(bppMode == TimBppMode.Bpp4 ? (width + 3) / 4 : (width + 1) / 2);
        byte[] packedData = PackIndices(width, height, indices, bppMode, wordWidth);
        uint bsize = (uint)(12 + packedData.Length);

        w.Write(bsize);
        w.Write((ushort)320); // dx
        w.Write((ushort)0);   // dy
        w.Write(wordWidth);
        w.Write((ushort)height);
        w.Write(packedData);
    }

    private static byte[] PackIndices(int width, int height, byte[] indices, TimBppMode bppMode, ushort wordWidth)
    {
        byte[] packed = new byte[wordWidth * 2 * height];
        if (bppMode == TimBppMode.Bpp4)
        {
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    int src = y * width + x;
                    int dst = y * (wordWidth * 2) + (x / 2);
                    byte nibble = (byte)(indices[src] & 0x0F);
                    if ((x & 1) == 0)
                        packed[dst] |= nibble;
                    else
                        packed[dst] |= (byte)(nibble << 4);
                }
            }
        }
        else
        {
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    packed[y * (wordWidth * 2) + x] = indices[y * width + x];
                }
            }
        }
        return packed;
    }

    public static ushort ConvertToBgr555(RgbaColor color)
    {
        if (color.A < 128)
        {
            return 0x0000; // Transparente total
        }

        int r = color.R >> 3;
        int g = color.G >> 3;
        int b = color.B >> 3;
        int stp = (r == 0 && g == 0 && b == 0) ? 1 : 0; // Previne recorte de preto puro

        return (ushort)((stp << 15) | (b << 10) | (g << 5) | r);
    }

    /// <summary>
    /// Paleta por median cut ponderado (bug R-41: antes eram as primeiras N cores na ordem de leitura).
    /// As cores são agrupadas em caixas no espaço BGR555; a caixa com a maior extensão é dividida na
    /// mediana ponderada (pela contagem de pixels) do canal mais largo até atingir o limite de cores.
    /// Cada entrada da paleta é a média ponderada da sua caixa. Pixels transparentes reservam 0x0000.
    /// </summary>
    private static List<ushort> BuildPalette(ReadOnlySpan<RgbaColor> pixels, int maxColors)
    {
        var histogram = new Dictionary<ushort, int>();
        bool hasTransparent = false;
        foreach (var p in pixels)
        {
            ushort c = ConvertToBgr555(p);
            if (c == 0x0000)
            {
                hasTransparent = true;
                continue;
            }
            histogram[c] = histogram.TryGetValue(c, out int n) ? n + 1 : 1;
        }

        int budget = maxColors - (hasTransparent ? 1 : 0);
        var palette = new List<ushort>(maxColors);
        if (hasTransparent)
        {
            palette.Add(0x0000);
        }

        if (histogram.Count <= budget)
        {
            palette.AddRange(histogram.Keys.OrderBy(k => k));
        }
        else
        {
            var boxes = new List<List<KeyValuePair<ushort, int>>> { histogram.ToList() };
            while (boxes.Count < budget)
            {
                int bestBox = -1;
                int bestRange = 0;
                int bestChannel = 0;
                for (int i = 0; i < boxes.Count; i++)
                {
                    if (boxes[i].Count < 2)
                    {
                        continue;
                    }
                    for (int ch = 0; ch < 3; ch++)
                    {
                        int min = int.MaxValue, max = int.MinValue;
                        foreach (var kv in boxes[i])
                        {
                            int v = Channel(kv.Key, ch);
                            min = Math.Min(min, v);
                            max = Math.Max(max, v);
                        }
                        if (max - min > bestRange)
                        {
                            bestRange = max - min;
                            bestBox = i;
                            bestChannel = ch;
                        }
                    }
                }
                if (bestBox < 0)
                {
                    break; // nenhuma caixa divisível
                }

                int channel = bestChannel;
                List<KeyValuePair<ushort, int>> sorted = boxes[bestBox].OrderBy(kv => Channel(kv.Key, channel)).ToList();
                long total = sorted.Sum(kv => (long)kv.Value);
                long acc = 0;
                int cut = 1;
                for (int i = 0; i < sorted.Count - 1; i++)
                {
                    acc += sorted[i].Value;
                    cut = i + 1;
                    if (acc * 2 >= total)
                    {
                        break;
                    }
                }
                boxes[bestBox] = sorted.GetRange(0, cut);
                boxes.Add(sorted.GetRange(cut, sorted.Count - cut));
            }

            foreach (var box in boxes)
            {
                long w = 0, r = 0, g = 0, b = 0;
                foreach (var kv in box)
                {
                    w += kv.Value;
                    r += (long)Channel(kv.Key, 0) * kv.Value;
                    g += (long)Channel(kv.Key, 1) * kv.Value;
                    b += (long)Channel(kv.Key, 2) * kv.Value;
                }
                int ar = (int)((r + w / 2) / w), ag = (int)((g + w / 2) / w), ab = (int)((b + w / 2) / w);
                int stp = (ar | ag | ab) == 0 ? 1 : 0; // preto opaco precisa do bit STP (0x0000 é transparente)
                palette.Add((ushort)((stp << 15) | (ab << 10) | (ag << 5) | ar));
            }
        }

        while (palette.Count < maxColors)
        {
            palette.Add(0x0000);
        }
        return palette;
    }

    private static int Channel(ushort c, int ch) => (c >> (ch * 5)) & 0x1F;

    private static byte[] QuantizeAndDither(int width, int height, ReadOnlySpan<RgbaColor> pixels, List<ushort> palette,
                                            TimDither dither = TimDither.Nenhum)
    {
        byte[] result = new byte[width * height];
        // todas as cores (em 15 bits) já estão na paleta: nada a espalhar, o mapa é exato
        var naPaleta = new HashSet<ushort>(palette.Select(c => (ushort)(c & 0x7FFF)));
        bool exato = true;
        foreach (RgbaColor p in pixels)
        {
            ushort c = ConvertToBgr555(p);
            if (c != 0 && !naPaleta.Contains((ushort)(c & 0x7FFF))) { exato = false; break; }
        }
        if (dither == TimDither.Nenhum || exato || pixels.Length != width * height)
        {
            for (int i = 0; i < pixels.Length; ++i)
            {
                ushort target = ConvertToBgr555(pixels[i]);
                result[i] = target == 0x0000 && palette[0] == 0x0000 ? (byte)0 : (byte)FindClosestPaletteIndex(target, palette);
            }
            return result;
        }

        // as contas em 8 bits por canal (a cor da paleta expandida de 5 para 8 bits como a GPU mostra)
        var pal8 = palette.Select(c => (R: Expand(c & 31), G: Expand((c >> 5) & 31), B: Expand((c >> 10) & 31))).ToArray();
        // a distância típica entre cores: a média da distância de cada cor da paleta até a vizinha mais perto (o tamanho do
        // degrau que o padrão de Bayer precisa cobrir)
        float step = 0;
        int usadas = 0;
        for (int i = 0; i < pal8.Length; i++)
        {
            if (palette[i] == 0x0000) continue;
            float min = float.MaxValue;
            for (int j = 0; j < pal8.Length; j++)
            {
                if (j == i || palette[j] == 0x0000) continue;
                float dr = pal8[i].R - pal8[j].R, dg = pal8[i].G - pal8[j].G, db = pal8[i].B - pal8[j].B;
                min = Math.Min(min, MathF.Sqrt(dr * dr + dg * dg + db * db));
            }
            if (min < float.MaxValue) { step += min; usadas++; }
        }
        step = usadas > 0 ? step / usadas : 32f;
        float[] er = new float[width * height], eg = new float[width * height], eb = new float[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                RgbaColor p = pixels[i];
                if (ConvertToBgr555(p) == 0x0000 && p.A < 128)
                {
                    result[i] = 0; // transparente: não recebe nem passa erro
                    continue;
                }
                float r = p.R + er[i], g = p.G + eg[i], b = p.B + eb[i];
                if (dither == TimDither.Ordenado)
                {
                    float t = (Bayer4[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f - 0.5f; // -0,5..0,5
                    r += t * step; g += t * step; b += t * step;
                }
                int k = Closest8(r, g, b, pal8, palette);
                result[i] = (byte)k;
                if (dither != TimDither.FloydSteinberg) continue;
                float dr = r - pal8[k].R, dg = g - pal8[k].G, db = b - pal8[k].B;
                Spread(x + 1, y, 7f / 16f);
                Spread(x - 1, y + 1, 3f / 16f);
                Spread(x, y + 1, 5f / 16f);
                Spread(x + 1, y + 1, 1f / 16f);

                void Spread(int sx, int sy, float f)
                {
                    if (sx < 0 || sx >= width || sy >= height) return;
                    int j = sy * width + sx;
                    er[j] += dr * f; eg[j] += dg * f; eb[j] += db * f;
                }
            }
        }
        return result;
    }

    private static readonly int[] Bayer4 = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    private static int Expand(int c5) => (c5 << 3) | (c5 >> 2);

    private static int Closest8(float r, float g, float b, (int R, int G, int B)[] pal8, List<ushort> palette)
    {
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < pal8.Length; i++)
        {
            if (palette[i] == 0x0000) continue; // 0x0000 é transparente: nunca para um pixel opaco
            float dr = r - pal8[i].R, dg = g - pal8[i].G, db = b - pal8[i].B;
            float d = dr * dr * 0.30f + dg * dg * 0.59f + db * db * 0.11f; // pesos da luminância: o olho vê mais o verde
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private static int FindClosestPaletteIndex(ushort target, List<ushort> palette)
    {
        int bestIdx = 0;
        int bestDiff = int.MaxValue;

        int tr = target & 0x1F;
        int tg = (target >> 5) & 0x1F;
        int tb = (target >> 10) & 0x1F;

        for (int i = 0; i < palette.Count; ++i)
        {
            ushort c = palette[i];
            if (c == 0x0000 && target != 0x0000)
            {
                continue; // 0x0000 é transparente (ou preenchimento): nunca usar para um pixel opaco
            }
            int r = c & 0x1F;
            int g = (c >> 5) & 0x1F;
            int b = (c >> 10) & 0x1F;

            int diff = (tr - r) * (tr - r) + (tg - g) * (tg - g) + (tb - b) * (tb - b);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }
        return bestIdx;
    }
}
