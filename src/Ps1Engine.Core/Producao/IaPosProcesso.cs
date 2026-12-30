using System.Numerics;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Producao;

/// <summary>Uma imagem pequena já no limite do PS1: lado, as cores (paleta de até 16) e os pixels.</summary>
public sealed record PixelImage(int Width, int Height, RgbaColor[] Pixels, int Colors);

/// <summary>
/// Pós-processamento da Produção IA: o que garante que todo asset gerado cabe nas regras do PS1, venha a IA que vier.
/// <list type="bullet">
/// <item>imagem → textura pixelada de <see cref="TextureSide"/>×<see cref="TextureSide"/> (média de cada bloco, sem
/// suavizar) e paleta de até <see cref="PaletteColors"/> cores (TIM de 4 bits); o ícone é igual, em <see cref="IconSide"/>;</item>
/// <item>malha → no máximo <see cref="MaxFaces"/> triângulos (<see cref="MeshLod.Simplify"/> e, se a grade não chegar,
/// os menores triângulos saem), de pé no chão (Y = 0, Y para baixo) e com a altura pedida;</item>
/// <item>som → mono, na taxa retrô (<see cref="RetroRate"/>), e o VAG do PS1.</item>
/// </list>
/// </summary>
public static class IaPosProcesso
{
    public const int TextureSide = 64;
    public const int IconSide = 32;
    public const int PaletteColors = 16;
    public const int MaxFaces = 120;
    public const int RetroRate = 11025;

    /// <summary>
    /// Lê uma imagem (PNG, JPG, BMP...) e a reduz para lado×lado pixelada, com no máximo <paramref name="colors"/> cores.
    /// Para a imagem pequena ter mais qualidade: a média de cada bloco, um realce leve de contorno (o que a redução
    /// borra), a paleta por corte na mediana ajustada por k-médias e, se pedido, pontilhado ordenado (Bayer 4×4), que
    /// imita mais cores com as 16 da paleta.
    /// </summary>
    public static PixelImage Pixelate(byte[] image, int side = TextureSide, int colors = PaletteColors, bool dither = false)
    {
        RgbaColor[] px = Amostrar(image, side);
        RgbaColor[] pal = Refine(Palette(px, colors), px);
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int i = y * side + x;
                if (px[i].A == 0) continue;
                RgbaColor c = px[i];
                if (dither)
                {
                    int d = (Bayer[(y & 3) * 4 + (x & 3)] * 2 - 15) * 2; // −30..+30
                    c = new RgbaColor(Clamp8(c.R + d), Clamp8(c.G + d), Clamp8(c.B + d), c.A);
                }
                px[i] = Nearest(pal, c);
            }
        }
        return new PixelImage(side, side, px, px.Where(p => p.A != 0).Select(Key).Distinct().Count());
    }

    /// <summary>
    /// A imagem reduzida para lado×lado antes da paleta: o recorte quadrado do meio, a média de cada bloco e o realce
    /// leve de contorno (o PS2 usa também, para a paleta pelo CIELAB do Ps2Paleta).
    /// </summary>
    public static RgbaColor[] Amostrar(byte[] image, int side)
    {
        using SKCodec? codec = SKCodec.Create(new SKMemoryStream(image));
        using SKBitmap src = (codec == null ? null : SKBitmap.Decode(codec)) ?? throw new InvalidDataException("A imagem não abre (formato desconhecido ou arquivo quebrado).");
        // recorte quadrado no centro, depois a média de cada bloco (o "pixel" grande): sem suavizar entre blocos
        int sq = Math.Min(src.Width, src.Height), ox = (src.Width - sq) / 2, oy = (src.Height - sq) / 2;
        var px = new RgbaColor[side * side];
        for (int by = 0; by < side; by++)
        {
            for (int bx = 0; bx < side; bx++)
            {
                int x0 = ox + bx * sq / side, x1 = Math.Max(x0 + 1, ox + (bx + 1) * sq / side);
                int y0 = oy + by * sq / side, y1 = Math.Max(y0 + 1, oy + (by + 1) * sq / side);
                long r = 0, g = 0, b = 0, a = 0, n = 0;
                for (int y = y0; y < y1; y++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        SKColor c = src.GetPixel(x, y);
                        r += c.Red;
                        g += c.Green;
                        b += c.Blue;
                        a += c.Alpha;
                        n++;
                    }
                }
                px[by * side + bx] = new RgbaColor((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n >= 128 ? 255 : 0));
            }
        }
        return Sharpen(px, side);
    }

    private static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    private static byte Clamp8(int v) => (byte)Math.Clamp(v, 0, 255);

    /// <summary>Realce leve: cada pixel se afasta da média dos vizinhos (metade da diferença). Os transparentes ficam.</summary>
    private static RgbaColor[] Sharpen(RgbaColor[] px, int side)
    {
        var o = new RgbaColor[px.Length];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                RgbaColor c = px[y * side + x];
                if (c.A == 0)
                {
                    o[y * side + x] = c;
                    continue;
                }
                int r = 0, g = 0, b = 0, n = 0;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if ((dx == 0 && dy == 0) || xx < 0 || yy < 0 || xx >= side || yy >= side || px[yy * side + xx].A == 0) continue;
                        RgbaColor q = px[yy * side + xx];
                        r += q.R;
                        g += q.G;
                        b += q.B;
                        n++;
                    }
                }
                o[y * side + x] = n == 0 ? c : new RgbaColor(Clamp8(c.R + (c.R - r / n) / 2), Clamp8(c.G + (c.G - g / n) / 2), Clamp8(c.B + (c.B - b / n) / 2), c.A);
            }
        }
        return o;
    }

    /// <summary>k-médias (4 passadas): cada cor da paleta vai para a média dos pixels que ficaram mais perto dela.</summary>
    private static RgbaColor[] Refine(RgbaColor[] pal, RgbaColor[] px)
    {
        for (int it = 0; it < 4; it++)
        {
            var sum = new (long R, long G, long B, long N)[pal.Length];
            foreach (RgbaColor c in px)
            {
                if (c.A == 0) continue;
                int k = NearestIndex(pal, c);
                sum[k] = (sum[k].R + c.R, sum[k].G + c.G, sum[k].B + c.B, sum[k].N + 1);
            }
            for (int k = 0; k < pal.Length; k++)
            {
                if (sum[k].N > 0) pal[k] = new RgbaColor((byte)(sum[k].R / sum[k].N), (byte)(sum[k].G / sum[k].N), (byte)(sum[k].B / sum[k].N), 255);
            }
        }
        return pal;
    }

    private static int NearestIndex(RgbaColor[] pal, RgbaColor c)
    {
        int best = 0, bd = int.MaxValue;
        for (int i = 0; i < pal.Length; i++)
        {
            int dr = pal[i].R - c.R, dg = pal[i].G - c.G, db = pal[i].B - c.B, d = dr * dr * 3 + dg * dg * 4 + db * db * 2;
            if (d < bd)
            {
                bd = d;
                best = i;
            }
        }
        return best;
    }

    private static int Key(RgbaColor c) => c.R << 16 | c.G << 8 | c.B;

    /// <summary>Paleta por corte na mediana (median cut): divide sempre a caixa de cores com o maior lado.</summary>
    private static RgbaColor[] Palette(RgbaColor[] px, int colors)
    {
        var all = px.Where(p => p.A != 0).ToList();
        if (all.Count == 0) return [new RgbaColor(0, 0, 0, 255)];
        var boxes = new List<List<RgbaColor>> { all };
        while (boxes.Count < colors)
        {
            int bi = -1, best = 0, axis = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Select(Key).Distinct().Count() < 2) continue;
                int[] range =
                [
                    boxes[i].Max(c => c.R) - boxes[i].Min(c => c.R),
                    boxes[i].Max(c => c.G) - boxes[i].Min(c => c.G),
                    boxes[i].Max(c => c.B) - boxes[i].Min(c => c.B),
                ];
                int ax = Array.IndexOf(range, range.Max());
                if (range[ax] > best)
                {
                    best = range[ax];
                    bi = i;
                    axis = ax;
                }
            }
            if (bi < 0) break; // todas as caixas têm uma cor só
            var sorted = boxes[bi].OrderBy(c => axis == 0 ? c.R : axis == 1 ? c.G : c.B).ToList();
            int half = sorted.Count / 2;
            boxes[bi] = sorted[..half];
            boxes.Add(sorted[half..]);
        }
        return [.. boxes.Where(b => b.Count > 0).Select(b => new RgbaColor((byte)b.Average(c => c.R), (byte)b.Average(c => c.G), (byte)b.Average(c => c.B), 255))];
    }

    private static RgbaColor Nearest(RgbaColor[] pal, RgbaColor c) => pal[NearestIndex(pal, c)];

    /// <summary>Grava a imagem pixelada como PNG (para ver no Studio e na pasta de assets).</summary>
    public static byte[] ToPng(PixelImage img)
    {
        using var bmp = new SKBitmap(img.Width, img.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < img.Height; y++)
        {
            for (int x = 0; x < img.Width; x++)
            {
                RgbaColor c = img.Pixels[y * img.Width + x];
                bmp.SetPixel(x, y, new SKColor(c.R, c.G, c.B, c.A));
            }
        }
        using SKData data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>
    /// A malha da IA (eixos dela: Y para cima) vira a malha do objeto: Y para baixo, de pé no chão (o ponto mais baixo em
    /// Y = 0), centrada em X/Z, com <paramref name="heightMeters"/> de altura (ou de maior lado, com
    /// <paramref name="byLongestSide"/>: chave, item, arma) e no máximo <paramref name="maxFaces"/> triângulos, cada um com
    /// a cor média dos seus vértices. <paramref name="faceUvs"/> (uma por face, V para baixo; o Stable Fast 3D) vai junto
    /// com cada triângulo, virada com ele.
    /// </summary>
    public static SceneMesh LowPoly(IReadOnlyList<Vector3> positions, IReadOnlyList<(int A, int B, int C)> faces,
        IReadOnlyList<(byte R, byte G, byte B)>? vertexColors, string name, float heightMeters = 1f, int maxFaces = MaxFaces, bool byLongestSide = false,
        IReadOnlyList<TriangleUv>? faceUvs = null)
    {
        if (faceUvs != null && faceUvs.Count != faces.Count) throw new InvalidDataException("A malha da IA tem UV de um número de faces diferente.");
        if (positions.Count == 0 || faces.Count == 0) throw new InvalidDataException("A malha da IA veio vazia.");
        var m = new SceneMesh { Name = name };
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Vector3 p in positions)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        Vector3 ext = max - min;
        float h = byLongestSide ? MathF.Max(ext.X, MathF.Max(ext.Y, ext.Z)) : ext.Y, scale = h > 1e-6f ? heightMeters / h : 1f;
        Vector3 center = new((min.X + max.X) / 2, min.Y, (min.Z + max.Z) / 2);
        foreach (Vector3 p in positions)
        {
            Vector3 q = (p - center) * scale;
            m.Positions.Add(new Vector3(q.X, -q.Y, q.Z)); // Y para cima → Y para baixo
        }
        for (int fi = 0; fi < faces.Count; fi++)
        {
            var (a, b, c) = faces[fi];
            if ((uint)a >= positions.Count || (uint)b >= positions.Count || (uint)c >= positions.Count) throw new InvalidDataException("A malha da IA tem uma face com vértice que não existe.");
            (byte R, byte G, byte B) col = (180, 180, 180);
            if (vertexColors is { } vc && vc.Count == positions.Count)
            {
                col = ((byte)((vc[a].R + vc[b].R + vc[c].R) / 3), (byte)((vc[a].G + vc[b].G + vc[c].G) / 3), (byte)((vc[a].B + vc[b].B + vc[c].B) / 3));
            }
            var tri = new MeshTriangle(a, c, b, col.R, col.G, col.B); // Y invertido: a volta do triângulo também
            if (faceUvs != null) tri = tri with { Uv = new TriangleUv(faceUvs[fi].A, faceUvs[fi].C, faceUvs[fi].B) };
            m.Triangles.Add(tri);
        }
        SceneMesh low = MeshLod.Simplify(m, maxFaces);
        if (low.Triangles.Count > maxFaces)
        {
            // a grade não chegou ao alvo: saem os menores triângulos (os que menos aparecem)
            float Area(MeshTriangle t) => Vector3.Cross(low.Positions[t.I1] - low.Positions[t.I0], low.Positions[t.I2] - low.Positions[t.I0]).Length();
            var keep = low.Triangles.OrderByDescending(Area).Take(maxFaces).ToList();
            low.Triangles.Clear();
            low.Triangles.AddRange(keep);
        }
        // só os vértices que algum triângulo usa (o resto seria memória à toa no PS1)
        var map = new Dictionary<int, int>();
        var used = new List<Vector3>();
        var tris = new List<MeshTriangle>();
        int Idx(int i)
        {
            if (!map.TryGetValue(i, out int n))
            {
                n = used.Count;
                map[i] = n;
                used.Add(low.Positions[i]);
            }
            return n;
        }
        foreach (MeshTriangle t in low.Triangles) tris.Add(t with { I0 = Idx(t.I0), I1 = Idx(t.I1), I2 = Idx(t.I2) }); // a UV vai junto
        low.Positions.Clear();
        low.Positions.AddRange(used);
        low.Triangles.Clear();
        low.Triangles.AddRange(tris);
        // a média dos vértices encolhe um pouco: de novo de pé no chão, centrada e com a altura pedida
        Vector3 lmin = new(float.MaxValue), lmax = new(float.MinValue);
        foreach (int i in low.Triangles.SelectMany(t => new[] { t.I0, t.I1, t.I2 }))
        {
            lmin = Vector3.Min(lmin, low.Positions[i]);
            lmax = Vector3.Max(lmax, low.Positions[i]);
        }
        Vector3 lext = lmax - lmin;
        float lh = byLongestSide ? MathF.Max(lext.X, MathF.Max(lext.Y, lext.Z)) : lext.Y, k = lh > 1e-6f ? heightMeters / lh : 1f;
        Vector3 foot = new((lmin.X + lmax.X) / 2, lmax.Y, (lmin.Z + lmax.Z) / 2);
        for (int i = 0; i < low.Positions.Count; i++) low.Positions[i] = (low.Positions[i] - foot) * k;
        low.Name = name;
        return low;
    }

    /// <summary>Som da IA (WAV PCM 16 bits, mono ou estéreo) → mono na taxa retrô → VAG do PS1. Devolve o PCM e o VAG.</summary>
    public static (short[] Pcm, byte[] Vag) RetroAudio(byte[] wav, string name, int rate = RetroRate)
    {
        var (pcm, from) = WavReader.Decode(wav); // o leitor já mistura estéreo em mono
        short[] low = from == rate ? pcm : GameSounds.Resample(pcm, from, rate);
        return (low, VagAdpcmEncoder.Encode(low, (uint)rate, name));
    }

    /// <summary>WAV PCM 16 bits mono (para ouvir no Studio o que vai para o PS1).</summary>
    public static byte[] ToWav(short[] pcm, int rate)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + pcm.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(pcm.Length * 2);
        foreach (short s in pcm) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }
}
