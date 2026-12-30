using System.Globalization;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Sprites;

/// <summary>Uma imagem RGBA na memória (linha a linha de cima para baixo); o transparente tem A = 0.</summary>
public sealed record ImagemRgba(int Largura, int Altura, RgbaColor[] Px)
{
    public RgbaColor this[int x, int y] => Px[y * Largura + x];

    /// <summary>Toda transparente (o RgbaColor é classe: cada pixel é um objeto novo).</summary>
    public static ImagemRgba Vazia(int w, int h)
    {
        var px = new RgbaColor[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor(0, 0, 0, 0);
        return new ImagemRgba(w, h, px);
    }

    /// <summary>Os pixels como valores (R, G, B, A), para comparar duas imagens.</summary>
    public (byte R, byte G, byte B, byte A)[] Valores() => [.. Px.Select(c => (c.R, c.G, c.B, c.A))];

    public static ImagemRgba Abrir(string arquivo)
    {
        using SkiaSharp.SKBitmap bmp = SkiaSharp.SKBitmap.Decode(arquivo) ?? throw new InvalidDataException($"{Path.GetFileName(arquivo)} não abre como imagem");
        return new ImagemRgba(bmp.Width, bmp.Height, [.. bmp.Pixels.Select(c => new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha))]);
    }

    /// <summary>Grava em PNG (sem perda; o alfa fica).</summary>
    public void GravarPng(string arquivo)
    {
        using var bmp = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(Largura, Altura, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul));
        bmp.Pixels = [.. Px.Select(c => new SkiaSharp.SKColor(c.R, c.G, c.B, c.A))];
        using SkiaSharp.SKData dados = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        string? dir = Path.GetDirectoryName(Path.GetFullPath(arquivo));
        if (dir != null) Directory.CreateDirectory(dir);
        File.WriteAllBytes(arquivo, dados.ToArray());
    }
}

/// <summary>
/// As ferramentas de sprite do item 56b (<c>ps1cli sprite</c>): da arte gerada ou desenhada até os quadros que a engine 2D
/// e os sprites 3D do PS1 e do PS2 leem de <c>assets/sprites/&lt;nome&gt;/</c> (<see cref="SpriteAtlas"/>, <see cref="Ps1Sprites"/>,
/// <see cref="Ps2Sprites"/>). Recortar o fundo, aparar, encaixar no quadro sem borrar, pixelar numa paleta, contorno, folha e
/// fatiamento, a animação simples de um quadro, a textura que emenda e a prévia ampliada.
/// Ideias e receitas adaptadas de <c>um/sprite.py</c> do universal-modder (MIT, © 2026 Rehan e colaboradores), reescritas em C#.
/// </summary>
public static class SpriteFerramentas
{
    private static RgbaColor Transparente => new(0, 0, 0, 0);

    /// <summary>A cor do fundo: a mediana, canal a canal, dos quatro cantos (k × k pixels cada).</summary>
    public static (byte R, byte G, byte B) CorDoFundo(ImagemRgba im, int k = 4)
    {
        k = Math.Max(1, Math.Min(k, Math.Min(im.Largura, im.Altura)));
        var amostras = new List<RgbaColor>();
        foreach (var (cx, cy) in new[] { (0, 0), (im.Largura - k, 0), (0, im.Altura - k), (im.Largura - k, im.Altura - k) })
            for (int y = cy; y < cy + k; y++)
                for (int x = cx; x < cx + k; x++) amostras.Add(im[x, y]);
        byte Med(Func<RgbaColor, byte> f) => amostras.Select(f).Order().ElementAt(amostras.Count / 2);
        return (Med(c => c.R), Med(c => c.G), Med(c => c.B));
    }

    /// <summary>
    /// Tira o fundo liso: enche a partir da borda tudo que está a até <paramref name="tolerancia"/> (por canal, em média) da cor
    /// do fundo. O branco de dentro do desenho fica (não encosta na borda), a menos que <paramref name="buracos"/>. Se a imagem
    /// já tem transparência, só apara. O resultado vem aparado.
    /// </summary>
    public static ImagemRgba Recortar(ImagemRgba im, int tolerancia = 28, (byte R, byte G, byte B)? fundo = null, bool buracos = false)
    {
        if (fundo == null && im.Px.Any(p => p.A < 250)) return Aparar(im);
        var bg = fundo ?? CorDoFundo(im);
        int w = im.Largura, h = im.Altura;
        var px = (RgbaColor[])im.Px.Clone();
        bool EhFundo(RgbaColor c) => Math.Abs(c.R - bg.R) + Math.Abs(c.G - bg.G) + Math.Abs(c.B - bg.B) <= tolerancia * 3;
        var visto = new bool[w * h];
        var fila = new Queue<int>();
        for (int x = 0; x < w; x++)
        {
            fila.Enqueue(x);
            fila.Enqueue((h - 1) * w + x);
        }
        for (int y = 0; y < h; y++)
        {
            fila.Enqueue(y * w);
            fila.Enqueue(y * w + w - 1);
        }
        while (fila.Count > 0)
        {
            int i = fila.Dequeue();
            if (visto[i]) continue;
            visto[i] = true;
            if (!EhFundo(px[i])) continue;
            px[i] = new RgbaColor(px[i].R, px[i].G, px[i].B, 0);
            int x = i % w, y = i / w;
            if (x + 1 < w) fila.Enqueue(i + 1);
            if (x > 0) fila.Enqueue(i - 1);
            if (y + 1 < h) fila.Enqueue(i + w);
            if (y > 0) fila.Enqueue(i - w);
        }
        if (buracos)
        {
            for (int i = 0; i < px.Length; i++)
                if (px[i].A != 0 && EhFundo(px[i])) px[i] = new RgbaColor(px[i].R, px[i].G, px[i].B, 0);
        }
        return Aparar(new ImagemRgba(w, h, px));
    }

    /// <summary>O alfa em dois valores (o PS1 só tem o transparente da cor 0 e o PS2 corta pelo teste de alfa): ≥ limiar opaco.</summary>
    public static ImagemRgba AlfaDuro(ImagemRgba im, int limiar = 128) =>
        im with { Px = [.. im.Px.Select(c => c.A >= limiar ? new RgbaColor(c.R, c.G, c.B, 255) : Transparente)] };

    /// <summary>O menor retângulo com algum pixel visível (null se a imagem é toda transparente).</summary>
    public static (int X, int Y, int W, int H)? Caixa(ImagemRgba im)
    {
        int x0 = im.Largura, y0 = im.Altura, x1 = -1, y1 = -1;
        for (int y = 0; y < im.Altura; y++)
            for (int x = 0; x < im.Largura; x++)
            {
                if (im[x, y].A == 0) continue;
                x0 = Math.Min(x0, x);
                y0 = Math.Min(y0, y);
                x1 = Math.Max(x1, x);
                y1 = Math.Max(y1, y);
            }
        return x1 < 0 ? null : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    public static ImagemRgba Cortar(ImagemRgba im, int x, int y, int w, int h)
    {
        var o = ImagemRgba.Vazia(w, h);
        for (int yy = 0; yy < h; yy++)
            for (int xx = 0; xx < w; xx++)
            {
                int sx = x + xx, sy = y + yy;
                o.Px[yy * w + xx] = sx >= 0 && sy >= 0 && sx < im.Largura && sy < im.Altura ? im[sx, sy] : Transparente;
            }
        return o;
    }

    /// <summary>Corta a borda transparente (com <paramref name="margem"/> pixels transparentes em volta).</summary>
    public static ImagemRgba Aparar(ImagemRgba im, int margem = 0)
    {
        var c = Caixa(im);
        if (c == null) return im;
        var (x, y, w, h) = c.Value;
        return Cortar(im, x - margem, y - margem, w + 2 * margem, h + 2 * margem);
    }

    /// <summary>Muda o tamanho pelo vizinho mais perto (o pixel não borra).</summary>
    public static ImagemRgba EscalarVizinho(ImagemRgba im, int w, int h)
    {
        var o = ImagemRgba.Vazia(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                o.Px[y * w + x] = im[Math.Min(im.Largura - 1, x * im.Largura / w), Math.Min(im.Altura - 1, y * im.Altura / h)];
        return o;
    }

    /// <summary>Muda o tamanho pela média da área (para reduzir arte pintada sem serrilhar); a cor pesa pelo alfa.</summary>
    public static ImagemRgba EscalarMedia(ImagemRgba im, int w, int h)
    {
        var o = ImagemRgba.Vazia(w, h);
        double sx = (double)im.Largura / w, sy = (double)im.Altura / h;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int x0 = (int)(x * sx), x1 = Math.Max(x0 + 1, (int)Math.Ceiling((x + 1) * sx));
                int y0 = (int)(y * sy), y1 = Math.Max(y0 + 1, (int)Math.Ceiling((y + 1) * sy));
                double r = 0, g = 0, b = 0, a = 0;
                int n = 0;
                for (int yy = y0; yy < Math.Min(y1, im.Altura); yy++)
                    for (int xx = x0; xx < Math.Min(x1, im.Largura); xx++)
                    {
                        RgbaColor c = im[xx, yy];
                        r += c.R * c.A;
                        g += c.G * c.A;
                        b += c.B * c.A;
                        a += c.A;
                        n++;
                    }
                o.Px[y * w + x] = a <= 0 ? Transparente
                    : new RgbaColor((byte)Math.Round(r / a), (byte)Math.Round(g / a), (byte)Math.Round(b / a), (byte)Math.Round(a / n));
            }
        return o;
    }

    /// <summary>
    /// Apara, escala UMA vez para caber em w × h (vizinho mais perto, ou a média com <paramref name="suave"/>) e põe num quadro
    /// transparente: no centro, em baixo (o pé no chão do quadro) ou em cima.
    /// </summary>
    public static ImagemRgba Encaixar(ImagemRgba im, int w, int h, string ancora = "centro", bool suave = false, bool aumentar = true)
    {
        im = Aparar(im);
        double s = Math.Min((double)w / im.Largura, (double)h / im.Altura);
        if (!aumentar) s = Math.Min(s, 1.0);
        int tw = Math.Max(1, (int)Math.Round(im.Largura * s)), th = Math.Max(1, (int)Math.Round(im.Altura * s));
        ImagemRgba p = suave ? EscalarMedia(im, tw, th) : EscalarVizinho(im, tw, th);
        int y = ancora switch
        {
            "centro" => (h - th) / 2,
            "baixo" => h - th,
            "cima" => 0,
            _ => throw new ArgumentException($"âncora \"{ancora}\" não existe (centro, baixo ou cima)"),
        };
        return Colar(ImagemRgba.Vazia(w, h), p, (w - tw) / 2, y);
    }

    /// <summary>Copia <paramref name="p"/> por cima de <paramref name="fundo"/> na posição (só os pixels visíveis).</summary>
    public static ImagemRgba Colar(ImagemRgba fundo, ImagemRgba p, int x, int y)
    {
        var o = (RgbaColor[])fundo.Px.Clone();
        for (int yy = 0; yy < p.Altura; yy++)
            for (int xx = 0; xx < p.Largura; xx++)
            {
                int dx = x + xx, dy = y + yy;
                if (dx < 0 || dy < 0 || dx >= fundo.Largura || dy >= fundo.Altura || p[xx, yy].A == 0) continue;
                o[dy * fundo.Largura + dx] = p[xx, yy];
            }
        return fundo with { Px = o };
    }

    /// <summary>1 pixel de contorno em volta do que é opaco (dentro do quadro).</summary>
    public static ImagemRgba Contorno(ImagemRgba im, RgbaColor? cor = null)
    {
        RgbaColor c = cor ?? new RgbaColor(20, 16, 24, 255);
        var o = (RgbaColor[])im.Px.Clone();
        for (int y = 0; y < im.Altura; y++)
            for (int x = 0; x < im.Largura; x++)
            {
                if (im[x, y].A != 0) continue;
                bool vizinho = (x + 1 < im.Largura && im[x + 1, y].A != 0) || (x > 0 && im[x - 1, y].A != 0)
                    || (y + 1 < im.Altura && im[x, y + 1].A != 0) || (y > 0 && im[x, y - 1].A != 0);
                if (vizinho) o[y * im.Largura + x] = c;
            }
        return im with { Px = o };
    }

    /// <summary>As cores opacas diferentes da imagem, da mais usada para a menos usada (até <paramref name="max"/>).</summary>
    public static RgbaColor[] PaletaDe(ImagemRgba im, int max = 256) =>
        [.. im.Px.Where(p => p.A != 0).GroupBy(p => (p.R, p.G, p.B)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Take(max).Select(g => new RgbaColor(g.Key.R, g.Key.G, g.Key.B, 255))];

    /// <summary>Cada pixel opaco vira a cor mais perto da paleta (no CIELAB, como o resto da engine); com pontilhado, opcional.</summary>
    public static ImagemRgba AjustarPaleta(ImagemRgba im, RgbaColor[] paleta, bool pontilhado = false)
    {
        if (paleta.Length == 0) throw new ArgumentException("a paleta está vazia");
        return im with { Px = Ps2Paleta.Aplicar(im.Px, im.Largura, im.Altura, paleta, pontilhado) };
    }

    /// <summary>
    /// Pixel art de verdade a partir de arte pintada: apara, reduz pela média para caber em w × h, alfa duro, paleta de até
    /// <paramref name="cores"/> cores opacas (as k-médias no CIELAB da engine; null deixa as cores) e o contorno opcional.
    /// Com 15 cores o sprite cabe numa CLUT de 4 bits do PS1 (a cor 0 é o transparente).
    /// </summary>
    public static ImagemRgba Pixelar(ImagemRgba im, int w, int h, int? cores = 15, bool contorno = false, int limiarAlfa = 110)
    {
        if (cores is < 1 or > 255) throw new ArgumentException($"{cores} cores não vale (de 1 a 255; a cor 0 é a transparente)");
        im = Aparar(im);
        double s = Math.Min((double)w / im.Largura, (double)h / im.Altura);
        int tw = Math.Max(1, (int)Math.Round(im.Largura * s)), th = Math.Max(1, (int)Math.Round(im.Altura * s));
        ImagemRgba p = AlfaDuro(EscalarMedia(im, tw, th), limiarAlfa);
        if (cores != null) p = AjustarPaleta(p, Ps2Paleta.PaletaLab(p.Px, contorno ? Math.Max(1, cores.Value - 1) : cores.Value));
        ImagemRgba quadro = Colar(ImagemRgba.Vazia(w, h), p, (w - tw) / 2, (h - th) / 2);
        return contorno ? Contorno(quadro) : quadro;
    }

    /// <summary>Uma folha com os quadros lado a lado (<paramref name="colunas"/> por linha; 1 = tira vertical), do tamanho do maior.</summary>
    public static ImagemRgba Folha(IReadOnlyList<ImagemRgba> quadros, int? colunas = null, int espaco = 0)
    {
        if (quadros.Count == 0) throw new ArgumentException("nenhum quadro");
        int fw = quadros.Max(q => q.Largura), fh = quadros.Max(q => q.Altura);
        int cols = Math.Max(1, colunas ?? quadros.Count), linhas = (quadros.Count + cols - 1) / cols;
        var o = ImagemRgba.Vazia(cols * (fw + espaco) - espaco, linhas * (fh + espaco) - espaco);
        for (int i = 0; i < quadros.Count; i++) o = Colar(o, quadros[i], (i % cols) * (fw + espaco), (i / cols) * (fh + espaco));
        return o;
    }

    /// <summary>O contrário da folha: os quadros de fw × fh (os vazios ficam de fora), da esquerda para a direita e de cima para baixo.</summary>
    public static List<ImagemRgba> Fatiar(ImagemRgba folha, int fw, int fh, int espaco = 0)
    {
        if (fw <= 0 || fh <= 0) throw new ArgumentException("o quadro precisa de largura e altura");
        var o = new List<ImagemRgba>();
        for (int y = 0; y + fh <= folha.Altura; y += fh + espaco)
            for (int x = 0; x + fw <= folha.Largura; x += fw + espaco)
            {
                ImagemRgba q = Cortar(folha, x, y, fw, fh);
                if (Caixa(q) != null) o.Add(q);
            }
        return o;
    }

    /// <summary>
    /// Uma animação barata a partir de um quadro: "sobe" (1 pixel para cima e para baixo), "amassa" (estica e amassa no chão),
    /// "pisca" (clareia um quadro sim, outro não).
    /// </summary>
    public static List<ImagemRgba> QuadrosSimples(ImagemRgba im, int n = 4, string tipo = "sobe")
    {
        var o = new List<ImagemRgba>();
        for (int k = 0; k < n; k++)
        {
            switch (tipo)
            {
                case "sobe":
                    o.Add(Colar(ImagemRgba.Vazia(im.Largura, im.Altura), im, 0, new[] { 0, -1, 0, 1 }[k % 4]));
                    break;
                case "amassa":
                    double s = k == 0 ? 1.0 : 1.0 + 0.08 * (k % 2 == 1 ? 1 : -1);
                    int w = Math.Max(1, (int)Math.Round(im.Largura * s)), h = Math.Max(1, (int)Math.Round(im.Altura / s));
                    o.Add(Colar(ImagemRgba.Vazia(im.Largura, im.Altura), EscalarVizinho(im, w, h), (im.Largura - w) / 2, im.Altura - h));
                    break;
                case "pisca":
                    double f = k % 2 == 1 ? 1.35 : 1.0;
                    o.Add(im with { Px = [.. im.Px.Select(c => new RgbaColor((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f), c.A))] });
                    break;
                default:
                    throw new ArgumentException($"tipo \"{tipo}\" não existe (sobe, amassa ou pisca)");
            }
        }
        return o;
    }

    /// <summary>
    /// Textura que emenda nas bordas: a cópia deslocada de meia imagem por baixo e a original por cima, que some perto da
    /// borda (a faixa de mistura é <paramref name="mistura"/> do lado). Bom para texturas com ruído (chão, pedra, grama).
    /// </summary>
    public static ImagemRgba Emendar(ImagemRgba im, double mistura = 0.25)
    {
        int w = im.Largura, h = im.Altura;
        var o = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                RgbaColor a = im[x, y], d = im[(x + w / 2) % w, (y + h / 2) % h];
                double dx = Math.Min(x, w - 1 - x) / (w * mistura), dy = Math.Min(y, h - 1 - y) / (h * mistura);
                double p = Math.Clamp(Math.Min(dx, dy), 0, 1);
                byte M(byte u, byte v) => (byte)Math.Round(u * p + v * (1 - p));
                o[y * w + x] = new RgbaColor(M(a.R, d.R), M(a.G, d.G), M(a.B, d.B), M(a.A, d.A));
            }
        return im with { Px = o };
    }

    /// <summary>A imagem repetida n × n (para ver se a textura emenda).</summary>
    public static ImagemRgba Repetir(ImagemRgba im, int n = 3)
    {
        var o = ImagemRgba.Vazia(im.Largura * n, im.Altura * n);
        for (int y = 0; y < o.Altura; y++)
            for (int x = 0; x < o.Largura; x++) o.Px[y * o.Largura + x] = im[x % im.Largura, y % im.Altura];
        return o;
    }

    /// <summary>A prévia: ampliada pelo vizinho mais perto sobre um xadrez cinza, para ver o transparente e os pixels.</summary>
    public static ImagemRgba Previa(ImagemRgba im, int escala = 4, int xadrez = 8)
    {
        escala = Math.Max(1, escala);
        ImagemRgba g = EscalarVizinho(im, im.Largura * escala, im.Altura * escala);
        int c = Math.Max(1, xadrez * Math.Max(1, escala / 2));
        var o = new RgbaColor[g.Px.Length];
        for (int y = 0; y < g.Altura; y++)
            for (int x = 0; x < g.Largura; x++)
            {
                byte f = ((x / c) + (y / c)) % 2 == 1 ? (byte)150 : (byte)200;
                RgbaColor p = g[x, y];
                double a = p.A / 255.0;
                byte M(byte v) => (byte)Math.Round(v * a + f * (1 - a));
                o[y * g.Largura + x] = new RgbaColor(M(p.R), M(p.G), M(p.B), 255);
            }
        return g with { Px = o };
    }

    /// <summary>O resumo: tamanho, a caixa visível, quanto é opaco/transparente/meio, as cores e a cor dos cantos.</summary>
    public static string Info(ImagemRgba im)
    {
        int total = im.Px.Length;
        int opaco = im.Px.Count(p => p.A >= 250), vazio = im.Px.Count(p => p.A == 0);
        var caixa = Caixa(im);
        var bg = CorDoFundo(im);
        int cores = im.Px.Where(p => p.A != 0).Select(p => (p.R, p.G, p.B)).Distinct().Count();
        var ci = CultureInfo.InvariantCulture;
        return string.Create(ci, $"{im.Largura}x{im.Altura}; visível {(caixa is { } c ? $"{c.W}x{c.H} em ({c.X},{c.Y})" : "nada")}; ")
            + string.Create(ci, $"opaco {100.0 * opaco / total:0.0}%, transparente {100.0 * vazio / total:0.0}%, meio {100.0 * (total - opaco - vazio) / total:0.0}%; ")
            + string.Create(ci, $"{cores} cores opacas; cantos #{bg.R:X2}{bg.G:X2}{bg.B:X2}");
    }

    /// <summary>
    /// Grava os quadros prontos na pasta do sprite do projeto (<c>assets/sprites/&lt;nome&gt;/quadro_NN.png</c>, a pasta que o
    /// PS1 e o PS2 leem no build) e, se pedido, o <c>sprite.json</c>. Os PNG antigos da pasta saem (o atlas lê todos os PNG).
    /// Confere antes se o atlas monta (lança <see cref="InvalidDataException"/> com o motivo, sem gravar nada).
    /// </summary>
    public static string GravarNoProjeto(string projectDir, string nome, IReadOnlyList<ImagemRgba> quadros, SpriteInfo? info = null)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nome.Contains('.', StringComparison.Ordinal))
            throw new ArgumentException($"nome de sprite inválido: \"{nome}\"");
        SpriteAtlas.Montar([.. quadros.Select(q => (q.Largura, q.Altura, q.Px))]);
        string pasta = Path.Combine(projectDir, "assets", "sprites", nome);
        Directory.CreateDirectory(pasta);
        foreach (string f in Directory.GetFiles(pasta, "*.png")) File.Delete(f);
        // com mais de 100 quadros (as 8 direções de uma animação longa), 3 dígitos: a ordem do nome é a ordem dos quadros
        string fmt = quadros.Count > 100 ? "000" : "00";
        for (int i = 0; i < quadros.Count; i++) quadros[i].GravarPng(Path.Combine(pasta, $"quadro_{i.ToString(fmt, CultureInfo.InvariantCulture)}.png"));
        info?.Gravar(pasta);
        return pasta;
    }
}
