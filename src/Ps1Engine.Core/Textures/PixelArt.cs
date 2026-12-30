using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// Uma textura do PS1 para desenhar pixel a pixel (o editor de pixel art do Studio, 22/10): a paleta de 16 ou 256 cores
/// em BGR555, como a VRAM guarda, e o índice de cada pixel. Grava a TIM com essa paleta exata
/// (<see cref="TimTextureCompiler.CompileIndexed"/>), sem recalcular as cores. A cor 0x0000 é transparente no PS1; o
/// preto opaco é 0x8000 (o bit STP), que <see cref="Bgr555"/> já põe.
/// </summary>
public sealed class PixelArt
{
    public const int MaxUndo = 64;

    public int Width { get; }
    public int Height { get; }
    public bool EightBit { get; }
    public ushort[] Palette { get; private set; }
    public byte[] Pixels { get; private set; }

    public int ColorCount => EightBit ? 256 : 16;

    private readonly Stack<(byte[] Pixels, ushort[] Palette)> _undo = new();
    private readonly Stack<(byte[] Pixels, ushort[] Palette)> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Um quadro de sprite (PNG), não uma textura: qualquer tamanho de 1 a 256 (o atlas junta os quadros).</summary>
    public bool Sprite { get; }

    private PixelArt(int w, int h, bool eightBit, ushort[] palette, byte[] pixels, bool sprite = false)
    {
        if (sprite ? w is < 1 or > TextureLibrary.MaxSize || h is < 1 or > TextureLibrary.MaxSize : TextureLibrary.CheckSize(w, h) is not null)
            throw new ArgumentException(sprite ? $"O quadro deve ter de 1 a {TextureLibrary.MaxSize} pixels de lado (tem {w}×{h})." : TextureLibrary.CheckSize(w, h), nameof(w));
        Sprite = sprite;
        Width = w;
        Height = h;
        EightBit = eightBit;
        Palette = palette;
        Pixels = pixels;
    }

    /// <summary>
    /// Uma textura nova, toda da cor 1. A paleta começa com a cor 0 transparente, 15 cores de uso comum (as do PICO-8,
    /// levadas a 5 bits) e, nas de 256 cores, rampas de cinza, pele, madeira, pedra, folha, água, fogo e sangue.
    /// </summary>
    public static PixelArt New(int w, int h, bool eightBit)
    {
        var pal = new ushort[eightBit ? 256 : 16];
        uint[] basic = [0x1D2B53, 0x7E2553, 0x008751, 0xAB5236, 0x5F574F, 0xC2C3C7, 0xFFF1E8, 0xFF004D, 0xFFA300, 0xFFEC27, 0x00E436, 0x29ADFF, 0x83769C, 0xFF77A8, 0x000000];
        for (int i = 0; i < basic.Length; i++) pal[i + 1] = Rgb(basic[i]);
        if (eightBit)
        {
            // 15 rampas de 16 tons, do escuro ao claro (as cores 16 a 255)
            uint[] ramps = [0xFFFFFF, 0xF2C29B, 0x8A5A2B, 0x8C8C80, 0x3E8E3A, 0x2E6BC9, 0xF07A1A, 0xA01020, 0x7A4FA0, 0xD8C060, 0x50B0A0, 0xC06080, 0x606A30, 0x404858, 0xE0E0F0];
            for (int r = 0; r < ramps.Length; r++)
            {
                for (int k = 0; k < 16; k++)
                {
                    float t = (k + 1) / 16f;
                    uint c = ramps[r];
                    pal[16 + r * 16 + k] = Bgr555((int)(((c >> 16) & 255) * t) >> 3, (int)(((c >> 8) & 255) * t) >> 3, (int)((c & 255) * t) >> 3);
                }
            }
        }
        var px = new byte[w * h];
        Array.Fill(px, (byte)1);
        return new PixelArt(w, h, eightBit, pal, px);
    }

    /// <summary>Abre uma TIM de 4 ou 8 bits (a paleta e os índices como estão).</summary>
    public static PixelArt FromTim(ReadOnlySpan<byte> tim)
    {
        var (w, h, bpp, clut, idx) = TextureLibrary.DecodeIndexed(tim);
        int n = bpp == 8 ? 256 : 16;
        var pal = new ushort[n];
        Array.Copy(clut, pal, Math.Min(n, clut.Length));
        for (int i = 0; i < idx.Length; i++) if (idx[i] >= n) idx[i] = 0;
        return new PixelArt(w, h, bpp == 8, pal, idx);
    }

    /// <summary>Uma imagem qualquer (RGBA) reduzida às cores do PS1, com a mesma paleta do "Importar imagem".</summary>
    public static PixelArt FromImage(int w, int h, RgbaColor[] pixels, bool eightBit) =>
        FromTim(TimTextureCompiler.Compile(w, h, pixels, eightBit ? TimBppMode.Bpp8 : TimBppMode.Bpp4));

    /// <summary>
    /// Um quadro de sprite (o PNG de <c>assets/sprites/&lt;nome&gt;/</c>) para desenhar: 256 cores (o atlas do PS1 reduz no
    /// build), o alfa abaixo de 128 vira a cor 0 (transparente), como o atlas faz.
    /// </summary>
    public static PixelArt FromSpriteImage(int w, int h, RgbaColor[] pixels)
    {
        // a mesma redução de cores da TIM; a TIM arredonda a largura para cima (palavras de 16 bits): corta de volta
        var (tw, _, _, clut, idx) = TextureLibrary.DecodeIndexed(TimTextureCompiler.Compile(w, h, pixels, TimBppMode.Bpp8));
        var pal = new ushort[256];
        Array.Copy(clut, pal, Math.Min(256, clut.Length));
        var px = new byte[w * h];
        for (int y = 0; y < h; y++) Array.Copy(idx, y * tw, px, y * w, w);
        // as cores que a imagem não usa (a redução enche de 0x0000) viram as da paleta padrão: dá para pintar com elas
        var usadas = new bool[256];
        foreach (byte b in px) usadas[b] = true;
        ushort[] padrao = New(8, 8, true).Palette;
        for (int i = 1; i < 256; i++) if (!usadas[i] && pal[i] == 0) pal[i] = padrao[i];
        return new PixelArt(w, h, true, pal, px, sprite: true);
    }

    /// <summary>Um quadro de sprite vazio (todo transparente), com a paleta de 256 cores do <see cref="New"/>.</summary>
    public static PixelArt NewSprite(int w, int h)
    {
        PixelArt baseArt = New(8, 8, true);
        return new PixelArt(w, h, true, baseArt.Palette, new byte[w * h], sprite: true);
    }

    /// <summary>Os pixels em RGBA (a cor 0x0000 com A = 0), para gravar o PNG do quadro.</summary>
    public RgbaColor[] ToRgba()
    {
        var o = new RgbaColor[Pixels.Length];
        for (int i = 0; i < o.Length; i++)
        {
            ushort c = Palette[Pixels[i]];
            var (r, g, b) = Channels(c);
            o[i] = c == 0 ? new RgbaColor(0, 0, 0, 0) : new RgbaColor((byte)(r * 255 / 31), (byte)(g * 255 / 31), (byte)(b * 255 / 31), 255);
        }
        return o;
    }

    public byte[] ToTim() => TimTextureCompiler.CompileIndexed(Width, Height, Pixels, Palette, EightBit ? TimBppMode.Bpp8 : TimBppMode.Bpp4);

    /// <summary>Cada pixel em 0xAARRGGBB, como o PS1 mostra (para a tela do editor).</summary>
    public int[] ToArgb()
    {
        var a = new int[Pixels.Length];
        for (int i = 0; i < a.Length; i++) a[i] = TextureLibrary.Argb(Palette[Pixels[i]]);
        return a;
    }

    // ---------------------------------------------------------------- cores

    /// <summary>A cor BGR555 de canais de 0 a 31; o preto opaco ganha o bit STP (0x0000 seria transparente).</summary>
    public static ushort Bgr555(int r5, int g5, int b5)
    {
        int r = Math.Clamp(r5, 0, 31), g = Math.Clamp(g5, 0, 31), b = Math.Clamp(b5, 0, 31);
        int stp = (r | g | b) == 0 ? 1 : 0;
        return (ushort)((stp << 15) | (b << 10) | (g << 5) | r);
    }

    public static ushort Rgb(uint rgb) => Bgr555((int)((rgb >> 16) & 255) >> 3, (int)((rgb >> 8) & 255) >> 3, (int)(rgb & 255) >> 3);

    public static (int R, int G, int B) Channels(ushort c) => (c & 31, (c >> 5) & 31, (c >> 10) & 31);

    /// <summary>Troca uma cor da paleta (todos os pixels dela mudam junto). Uma edição: guarda para o desfazer.</summary>
    public void SetPaletteColor(int index, ushort color)
    {
        if (index < 0 || index >= ColorCount || Palette[index] == color) return;
        BeginEdit();
        Palette[index] = color;
    }

    /// <summary>Quantos pixels usam cada cor da paleta.</summary>
    public int[] Usage()
    {
        var n = new int[ColorCount];
        foreach (byte p in Pixels) n[p]++;
        return n;
    }

    // ---------------------------------------------------------------- desfazer

    /// <summary>Guarda o estado antes de uma edição (um traço inteiro do lápis é uma edição só).</summary>
    public void BeginEdit()
    {
        _undo.Push(((byte[])Pixels.Clone(), (ushort[])Palette.Clone()));
        if (_undo.Count > MaxUndo)
        {
            var keep = _undo.Reverse().Skip(1).ToList();
            _undo.Clear();
            foreach (var s in keep) _undo.Push(s);
        }
        _redo.Clear();
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _redo.Push((Pixels, Palette));
        (Pixels, Palette) = _undo.Pop();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        _undo.Push((Pixels, Palette));
        (Pixels, Palette) = _redo.Pop();
        return true;
    }

    // ---------------------------------------------------------------- ferramentas (sem BeginEdit: quem chama abre a edição)

    public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public int Get(int x, int y) => Inside(x, y) ? Pixels[y * Width + x] : -1;

    public bool Set(int x, int y, int color)
    {
        if (!Inside(x, y) || color < 0 || color >= ColorCount || Pixels[y * Width + x] == color) return false;
        Pixels[y * Width + x] = (byte)color;
        return true;
    }

    /// <summary>Linha de Bresenham (os dois pontos inclusive). Devolve quantos pixels mudaram.</summary>
    public int Line(int x0, int y0, int x1, int y1, int color)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy, n = 0;
        while (true)
        {
            if (Set(x0, y0, color)) n++;
            if (x0 == x1 && y0 == y1) return n;
            int e2 = 2 * err;
            if (e2 >= dy)
            {
                err += dy;
                x0 += sx;
            }
            if (e2 <= dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }

    /// <summary>Retângulo entre dois cantos (inclusive): só a borda, ou cheio.</summary>
    public int Rect(int x0, int y0, int x1, int y1, int color, bool filled)
    {
        int n = 0;
        for (int y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++)
        {
            for (int x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++)
            {
                bool edge = y == y0 || y == y1 || x == x0 || x == x1;
                if ((filled || edge) && Set(x, y, color)) n++;
            }
        }
        return n;
    }

    /// <summary>O balde: pinta a área da mesma cor ligada ao ponto (vizinhos nos 4 lados). Devolve quantos mudaram.</summary>
    public int Fill(int x, int y, int color)
    {
        int from = Get(x, y);
        if (from < 0 || from == color || color < 0 || color >= ColorCount) return 0;
        var todo = new Stack<(int, int)>();
        todo.Push((x, y));
        int n = 0;
        while (todo.Count > 0)
        {
            var (cx, cy) = todo.Pop();
            if (Get(cx, cy) != from) continue;
            Pixels[cy * Width + cx] = (byte)color;
            n++;
            todo.Push((cx + 1, cy));
            todo.Push((cx - 1, cy));
            todo.Push((cx, cy + 1));
            todo.Push((cx, cy - 1));
        }
        return n;
    }

    /// <summary>Troca uma cor por outra na imagem inteira.</summary>
    public int Replace(int from, int to)
    {
        if (from == to || to < 0 || to >= ColorCount) return 0;
        int n = 0;
        for (int i = 0; i < Pixels.Length; i++)
        {
            if (Pixels[i] != from) continue;
            Pixels[i] = (byte)to;
            n++;
        }
        return n;
    }

    /// <summary>Espelha a imagem: na horizontal (esquerda ↔ direita) ou na vertical.</summary>
    public void Mirror(bool horizontal)
    {
        var src = (byte[])Pixels.Clone();
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int sx = horizontal ? Width - 1 - x : x, sy = horizontal ? y : Height - 1 - y;
                Pixels[y * Width + x] = src[sy * Width + sx];
            }
        }
    }

    /// <summary>
    /// Desloca a imagem dando a volta (o que sai de um lado entra do outro): com a prévia repetida, mostra a emenda da
    /// textura que repete no meio, para corrigir.
    /// </summary>
    public void Wrap(int dx, int dy)
    {
        var src = (byte[])Pixels.Clone();
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int sx = ((x - dx) % Width + Width) % Width, sy = ((y - dy) % Height + Height) % Height;
                Pixels[y * Width + x] = src[sy * Width + sx];
            }
        }
    }
}
