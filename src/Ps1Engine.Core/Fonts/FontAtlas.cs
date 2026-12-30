using System.Text;
using SkiaSharp;
using Ps1Engine.Core.Video;

namespace Ps1Engine.Core.Fonts;

/// <summary>Uma letra no atlas: posição (u, v) e tamanho no atlas, deslocamento até a linha de base e o avanço.</summary>
public readonly record struct FontGlyph(int Code, int U, int V, int W, int H, int XOff, int YOff, int Advance);

/// <summary>
/// O atlas de uma fonte para o PS1: as letras desenhadas pela SkiaSharp num tamanho, em 4 bits com paleta (0 =
/// transparente, 1 = contorno, 2..15 = preenchimento do escuro ao claro: borda suave), no máximo 256 x 256 pixels
/// (uma página de textura). A cor e o degradê vêm das cores dos cantos do polígono (a GPU multiplica a textura pela
/// cor: 128 = cor da textura), então a paleta é branca e serve para qualquer cor.
/// </summary>
public sealed class FontAtlas
{
    /// <summary>Os caracteres do jogo: ASCII visível e os acentos do português.</summary>
    public const string Charset =
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
        "ÀÁÂÃÇÉÊÍÓÔÕÚÜàáâãçéêíóôõúü°ºª«»";

    public const int MaxSize = 256;

    public int Width { get; init; }
    public int Height { get; init; }
    public int LineHeight { get; init; }
    public int Ascent { get; init; }

    /// <summary>Índices 4 bits (0..15), Width x Height, de cima para baixo.</summary>
    public byte[] Pixels { get; init; } = [];

    /// <summary>Paleta BGR555 (16 cores, bit 15 = STP: o texto inteiro some junto num fade semitransparente).</summary>
    public ushort[] Clut { get; init; } = [];

    public List<FontGlyph> Glyphs { get; init; } = [];

    public FontGlyph? Find(int code)
    {
        int lo = 0, hi = Glyphs.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (Glyphs[mid].Code == code) return Glyphs[mid];
            if (Glyphs[mid].Code < code) lo = mid + 1;
            else hi = mid - 1;
        }
        return null;
    }

    /// <summary>O arquivo de uma fonte do pacote (tools/fonts) ou do projeto; null se não achar.</summary>
    public static string? ResolveSource(string projectDir, string source)
    {
        if (source.StartsWith("pacote:", StringComparison.Ordinal))
        {
            string rel = source["pacote:".Length..].Replace('/', Path.DirectorySeparatorChar);
            foreach (string? start in new[] { projectDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
                {
                    string c = Path.Combine(d.FullName, "tools", "fonts", rel);
                    if (File.Exists(c)) return c;
                }
            }
            return null;
        }
        string p = Path.IsPathRooted(source) ? source : Path.Combine(projectDir, source);
        return File.Exists(p) ? p : null;
    }

    /// <summary>As fontes do pacote (tools/fonts): (fonte "pacote:...", nome).</summary>
    public static List<(string Source, string Name)> Bundled(string? startDir = null)
    {
        var list = new List<(string, string)>();
        foreach (string? start in new[] { startDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
            {
                string root = Path.Combine(d.FullName, "tools", "fonts");
                if (!Directory.Exists(root)) continue;
                foreach (string f in Directory.GetFiles(root, "*.ttf", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                {
                    string rel = Path.GetRelativePath(root, f).Replace('\\', '/');
                    list.Add(("pacote:" + rel, Path.GetFileNameWithoutExtension(f).Replace("[wght]", string.Empty, StringComparison.Ordinal).Replace('-', ' ').Replace('_', ' ')));
                }
                return list;
            }
        }
        return list;
    }

    /// <summary>Desenha a fonte (arquivo TTF/OTF) e monta o atlas. Erro (InvalidDataException) se não couber em 256 x 256.</summary>
    public static FontAtlas Build(string fontFile, GameFontDef def)
    {
        using SKTypeface typeface = SKTypeface.FromFile(fontFile) ?? throw new InvalidDataException($"'{Path.GetFileName(fontFile)}' não é uma fonte que dá para ler");
        using var font = new SKFont(typeface, def.Size) { Edging = def.Smooth ? SKFontEdging.Antialias : SKFontEdging.Alias, Embolden = def.Bold, Subpixel = false, Hinting = SKFontHinting.Full };
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = def.Smooth };
        SKFontMetrics metrics = font.Metrics;
        int ascent = (int)MathF.Ceiling(-metrics.Ascent), descent = (int)MathF.Ceiling(metrics.Descent);
        int o = def.Outline, pad = o + 1;
        var rendered = new List<(int Code, int W, int H, int XOff, int YOff, int Adv, byte[] Idx)>();
        foreach (char ch in Charset.Distinct())
        {
            string s = ch.ToString();
            ushort[] gid = [typeface.GetGlyph(ch)];
            var widths = new float[1];
            var boxes = new SKRect[1];
            font.GetGlyphWidths(gid, widths, boxes, paint);
            float adv = widths[0];
            SKRect bounds = boxes[0];
            int advance = (int)MathF.Round(adv) + o;
            if (ch == ' ' || bounds.Width <= 0 || bounds.Height <= 0 || typeface.GetGlyph(ch) == 0)
            {
                if (ch != ' ' && typeface.GetGlyph(ch) == 0) continue; // a fonte não tem a letra: o jogo usa '?'
                rendered.Add((ch, 0, 0, 0, 0, Math.Max(1, advance), []));
                continue;
            }
            int bx = (int)MathF.Floor(bounds.Left), by = (int)MathF.Floor(bounds.Top);
            int w = (int)MathF.Ceiling(bounds.Right) - bx + pad * 2, h = (int)MathF.Ceiling(bounds.Bottom) - by + pad * 2;
            using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Gray8, SKAlphaType.Opaque));
            using (var canvas = new SKCanvas(bmp))
            {
                canvas.Clear(SKColors.Black);
                canvas.DrawText(s, pad - bx, pad - by, font, paint);
            }
            var cov = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) cov[y * w + x] = bmp.GetPixel(x, y).Red / 255f;
            }
            var idx = new byte[w * h];
            float cut = def.Smooth ? 0.12f : 0.5f;
            for (int i = 0; i < idx.Length; i++)
            {
                if (cov[i] >= cut) idx[i] = (byte)(def.Smooth ? Math.Clamp(2 + (int)MathF.Round(cov[i] * 13), 2, 15) : 15);
            }
            if (o > 0)
            {
                // contorno: os vizinhos (até o raio) do preenchimento que ainda estão vazios
                var outline = new List<int>();
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        if (idx[y * w + x] != 0) continue;
                        bool near = false;
                        for (int dy = -o; dy <= o && !near; dy++)
                        {
                            for (int dx = -o; dx <= o && !near; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx >= 0 && ny >= 0 && nx < w && ny < h && idx[ny * w + nx] >= 2 && dx * dx + dy * dy <= o * o + 1) near = true;
                            }
                        }
                        if (near) outline.Add(y * w + x);
                    }
                }
                foreach (int i in outline) idx[i] = 1;
            }
            rendered.Add((ch, w, h, bx - pad, by - pad, advance, idx));
        }
        // empacota em prateleiras (as mais altas primeiro), largura múltipla de 4 (4 pixels = 1 unidade da VRAM)
        var order = rendered.Where(r => r.W > 0).OrderByDescending(r => r.H).ThenBy(r => r.Code).ToList();
        var place = new Dictionary<int, (int U, int V)>();
        int sx = 0, sy = 0, shelfH = 0, usedW = 0;
        foreach (var r in order)
        {
            if (sx + r.W > MaxSize)
            {
                sx = 0;
                sy += shelfH;
                shelfH = 0;
            }
            if (sy + r.H > MaxSize || r.W > MaxSize) throw new InvalidDataException($"a fonte em {def.Size} px não cabe em 256 x 256 (diminua o tamanho ou o contorno)");
            place[r.Code] = (sx, sy);
            sx += r.W;
            usedW = Math.Max(usedW, sx);
            shelfH = Math.Max(shelfH, r.H);
        }
        int width = Math.Max(4, (usedW + 3) / 4 * 4), height = Math.Max(1, sy + shelfH);
        var pixels = new byte[width * height];
        var glyphs = new List<FontGlyph>();
        foreach (var r in rendered.OrderBy(r => r.Code))
        {
            if (r.W == 0)
            {
                glyphs.Add(new FontGlyph(r.Code, 0, 0, 0, 0, 0, 0, r.Adv));
                continue;
            }
            var (u, v) = place[r.Code];
            for (int y = 0; y < r.H; y++)
            {
                for (int x = 0; x < r.W; x++) pixels[(v + y) * width + u + x] = r.Idx[y * r.W + x];
            }
            glyphs.Add(new FontGlyph(r.Code, u, v, r.W, r.H, r.XOff, r.YOff, r.Adv));
        }
        // paleta: 0 transparente; 1 contorno; 2..15 do contorno (ou preto) ao branco; STP em todas as visíveis
        byte[] oc = def.OutlineColor is { Length: 3 } c ? c : [0, 0, 0];
        var clut = new ushort[16];
        for (int k = 1; k < 16; k++)
        {
            float t = k == 1 ? 0 : (k - 1) / 14f;
            int r5 = (int)MathF.Round((oc[0] + (255 - oc[0]) * t) / 255f * 31), g5 = (int)MathF.Round((oc[1] + (255 - oc[1]) * t) / 255f * 31), b5 = (int)MathF.Round((oc[2] + (255 - oc[2]) * t) / 255f * 31);
            clut[k] = (ushort)(0x8000 | r5 | (g5 << 5) | (b5 << 10));
        }
        return new FontAtlas
        {
            Width = width, Height = height, LineHeight = ascent + descent + o * 2, Ascent = ascent + o, Pixels = pixels, Clut = clut, Glyphs = glyphs,
        };
    }

    /// <summary>A TIM de 4 bits com a paleta (a posição na VRAM é escrita depois pelo AssetCdStager).</summary>
    public byte[] ToTim()
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(0x10);
        w.Write(0x08);                 // 4 bits com paleta
        w.Write(12 + 16 * 2);
        w.Write((short)0);
        w.Write((short)480);
        w.Write((short)16);
        w.Write((short)1);
        foreach (ushort c in Clut) w.Write(c);
        w.Write(12 + Width * Height / 2);
        w.Write((short)320);
        w.Write((short)0);
        w.Write((short)(Width / 4));   // unidades de 16 bits
        w.Write((short)Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x += 2) w.Write((byte)(Pixels[y * Width + x] | (Pixels[y * Width + x + 1] << 4)));
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ texto (as mesmas contas do font.c do jogo)

    /// <summary>Os códigos do texto (UTF-8 → letras), como o jogo lê.</summary>
    public static List<int> Codes(string text) => [.. text.EnumerateRunes().Select(r => r.Value)];

    /// <summary>Largura (pixels da tela) de uma linha no estilo.</summary>
    public int LineWidth(IEnumerable<int> line, TextStyleDef st)
    {
        int w = 0;
        foreach (int c in line) w += ((Find(c) ?? Find('?'))?.Advance ?? 0) + st.LetterSpacing;
        return w * st.Scale;
    }

    /// <summary>Cor do vértice que o PS1 recebe (128 = a cor da textura): cor 0..255 → 0..128.</summary>
    public static int VertexColor(int c) => c * 128 / 255;

    /// <summary>
    /// Desenha o texto como o PS1 desenha (para a prévia do Studio e para conferir o autoteste): cada letra é um
    /// polígono com a textura do atlas multiplicada pela cor dos cantos (degradê vertical por linha), com sombra. x, y =
    /// o ponto de referência (alinhamento em x, topo da 1ª linha em y).
    /// </summary>
    public void Draw(RgbFrame frame, string text, TextStyleDef st, int x, int y) => Draw(frame, text, st, x, y, null);

    // os mesmos padrões e tabelas do font.h / font.c do jogo
    public const int FadeMs = 600, BlinkMs = 500, SlideMs = 400, TypeCps = 20, SlidePx = 24;
    private static readonly int[] Wave = [0, 1, 2, 2, 3, 2, 2, 1, 0, -1, -2, -2, -3, -2, -2, -1];

    /// <summary>
    /// Com o efeito do estilo no instante <paramref name="tMs"/> (null = sem efeito, o texto parado e inteiro), como o
    /// Text_DrawStyle do jogo. Devolve quantas letras desenhou.
    /// </summary>
    public int Draw(RgbFrame frame, string text, TextStyleDef st, int x, int y, int? tMs)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(st);
        int fade = 256, maxGlyphs = int.MaxValue;
        TextEffect fx = tMs.HasValue ? st.Effect : TextEffect.Nenhum;
        uint t = (uint)Math.Max(0, tMs ?? 0), dur = (uint)st.Speed;
        switch (fx)
        {
            case TextEffect.Aparecer:
                if (dur == 0) dur = FadeMs;
                if (t < dur) fade = (int)(t * 256u / dur);
                break;
            case TextEffect.MaquinaDeEscrever:
                maxGlyphs = (int)(t * (dur != 0 ? dur : TypeCps) / 1000u);
                break;
            case TextEffect.Piscar:
                if (dur == 0) dur = BlinkMs;
                if (((t / dur) & 1u) != 0) return 0;
                break;
            case TextEffect.Deslizar:
                if (dur == 0) dur = SlideMs;
                if (t < dur) y += (int)((dur - t) * SlidePx / dur);
                break;
        }
        int scale = Math.Max(1, st.Scale);
        int lineStep = Math.Max(1, (LineHeight + st.LineSpacing) * scale), top = y, drawn = 0, index = 0;
        foreach (string line in text.Split('\n'))
        {
            List<int> codes = Codes(line);
            int w = LineWidth(codes, st), pen = st.Align switch { TextAlign.Centro => x - w / 2, TextAlign.Direita => x - w, _ => x };
            int baseY = top + Ascent * scale;
            foreach (int c in codes)
            {
                FontGlyph? found = Find(c) ?? Find('?');
                if (found is not { } g) continue;
                if (index >= maxGlyphs) return drawn;
                if (g.W > 0)
                {
                    int gx = pen + g.XOff * scale, gy = baseY + g.YOff * scale;
                    if (fx == TextEffect.Tremer)
                    {
                        uint h = (uint)index * 37u + t / 60u * 101u;
                        gx += ((int)(h % 3u) - 1) * scale;
                        gy += ((int)(h / 3u % 3u) - 1) * scale;
                    }
                    else if (fx == TextEffect.Onda)
                    {
                        gy += Wave[(int)((t / 40u + (uint)index * 2u) & 15u)] * scale;
                    }
                    if (st.Shadow) Quad(frame, g, gx + scale, gy + scale, scale, st.ShadowColor, st.ShadowColor, top, lineStep, fade);
                    Quad(frame, g, gx, gy, scale, st.Color, st.Gradient ? st.Color2 : st.Color, top, lineStep, fade);
                    drawn++;
                }
                index++;
                pen += (g.Advance + st.LetterSpacing) * scale;
            }
            top += lineStep;
        }
        return drawn;
    }

    private void Quad(RgbFrame f, FontGlyph g, int x0, int y0, int scale, byte[] c1, byte[] c2, int lineTop, int lineH, int fade = 256)
    {
        int qh = g.H * scale;
        for (int py = 0; py < qh; py++)
        {
            int sy = y0 + py;
            if (sy < 0 || sy >= f.Height) continue;
            // a cor de cima e de baixo do polígono vem da posição dele na linha (degradê igual em todas as letras)
            float tTop = Math.Clamp((y0 - lineTop) / (float)lineH, 0, 1), tBot = Math.Clamp((y0 + qh - lineTop) / (float)lineH, 0, 1);
            float t = tTop + (tBot - tTop) * (py + 0.5f) / qh;
            int vr = VertexColor((int)(c1[0] + (c2[0] - c1[0]) * t) * fade / 256), vg = VertexColor((int)(c1[1] + (c2[1] - c1[1]) * t) * fade / 256),
                vb = VertexColor((int)(c1[2] + (c2[2] - c1[2]) * t) * fade / 256);
            for (int px = 0; px < g.W * scale; px++)
            {
                int sx = x0 + px;
                if (sx < 0 || sx >= f.Width) continue;
                byte idx = Pixels[(g.V + py / scale) * Width + g.U + px / scale];
                if (idx == 0) continue;
                ushort c = Clut[idx];
                int r5 = Math.Min(31, (c & 31) * vr >> 7), g5 = Math.Min(31, ((c >> 5) & 31) * vg >> 7), b5 = Math.Min(31, ((c >> 10) & 31) * vb >> 7);
                int i = (sy * f.Width + sx) * 3;
                f.Pixels[i] = (byte)(r5 * 255 / 31);
                f.Pixels[i + 1] = (byte)(g5 * 255 / 31);
                f.Pixels[i + 2] = (byte)(b5 * 255 / 31);
            }
        }
    }

    /// <summary>O texto para a fonte da BIOS (sem acentos), quando o estilo é "BIOS".</summary>
    public static string ForBios(string s) => World.GameFlowDef.ForBiosFont(s);

    /// <summary>Texto em C (UTF-8 com escapes octais para os acentos: o GCC lê o fonte em UTF-8 de qualquer jeito).</summary>
    public static string CString(string s)
    {
        var sb = new StringBuilder();
        foreach (byte b in Encoding.UTF8.GetBytes(s))
        {
            if (b == '\\' || b == '"') sb.Append('\\').Append((char)b);
            else if (b is >= 32 and < 127) sb.Append((char)b);
            else sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
        }
        return sb.ToString();
    }
}
