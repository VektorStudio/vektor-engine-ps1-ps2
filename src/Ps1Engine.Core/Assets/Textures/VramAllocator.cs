using System.Buffers.Binary;
using System.Globalization;

namespace Ps1Engine.Core.Assets.Textures;

/// <summary>Retângulo na VRAM em unidades de 16 bits (a VRAM tem 1024 x 512).</summary>
public readonly record struct VramRect(int X, int Y, int W, int H)
{
    public bool Overlaps(VramRect o) => X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;
}

/// <summary>Posição atribuída a uma textura: imagem e (se houver) paleta CLUT.</summary>
public sealed record VramPlacement(string Name, int Bpp, VramRect Image, VramRect? Clut);

/// <summary>Resultado da alocação de VRAM do projeto.</summary>
public sealed class VramLayout
{
    /// <summary>Os framebuffers da resolução usada na alocação (ver <see cref="World.ScreenMode"/>).</summary>
    public VramRect[] Framebuffers { get; init; } = World.ScreenMode.Framebuffers(320, 240);

    /// <summary>Página reservada para a fonte de depuração da BIOS (FntLoad(960, 256) no jogo de exemplo).</summary>
    public static readonly VramRect DebugFontPage = new(960, 256, 64, 256);
    public List<VramPlacement> Placements { get; } = [];
    public List<string> Errors { get; } = [];
    public bool Success => Errors.Count == 0;
}

/// <summary>
/// Distribui as TIM de um projeto pela VRAM (dívida DT-12: o compilador colocava toda TIM em (320,0) com a
/// paleta em (0,480), e duas texturas carregadas se sobrescreviam).
/// <para>
/// Regras: imagens nas páginas de textura à direita dos framebuffers (x = 320..1023 na tela de 320, páginas de 64x256 unidades;
/// numa tela mais larga começa depois dela, ver <see cref="World.ScreenMode.TextureAreaX"/>),
/// sem cruzar a borda de uma página (a GPU amostra dentro de uma página só); paletas nas linhas 480..511 abaixo
/// dos framebuffers, com X múltiplo de 16. Alocação determinística (ordem dos nomes).
/// </para>
/// <para>
/// B1 (26/10): a paleta igual (os mesmos bytes, como as texturas de uma paleta da sala) é carregada uma vez só e as
/// texturas apontam para ela; a paleta de várias linhas (as variantes do B3) ocupa linhas seguidas na mesma coluna; e,
/// quando a faixa de 32 linhas enche (só cabem 32 paletas de 8 bits), as paletas vão para o fundo das páginas de textura,
/// de baixo para cima, sem encostar nas imagens.
/// </para>
/// </summary>
public static class VramAllocator
{
    public const int PageW = 64;
    public const int PageH = 256;
    private const int ClutAreaY = 480;

    /// <summary>Lê bpp e dimensões (em unidades de 16 bits) de uma TIM válida.</summary>
    public static (int Bpp, int ImgW, int ImgH, int ClutW, int ClutH) ReadTimGeometry(ReadOnlySpan<byte> tim)
    {
        List<string> problems = AssetValidator.Tim(tim);
        if (problems.Count > 0)
        {
            throw new InvalidDataException("TIM inválida: " + string.Join("; ", problems));
        }
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(tim[4..]);
        int bpp = (flags & 7) switch { 0 => 4, 1 => 8, 2 => 16, _ => 24 };
        int off = 8;
        int clutW = 0, clutH = 0;
        if ((flags & 8) != 0)
        {
            clutW = BinaryPrimitives.ReadUInt16LittleEndian(tim[(off + 8)..]);
            clutH = BinaryPrimitives.ReadUInt16LittleEndian(tim[(off + 10)..]);
            off += (int)BinaryPrimitives.ReadUInt32LittleEndian(tim[off..]);
        }
        return (bpp, BinaryPrimitives.ReadUInt16LittleEndian(tim[(off + 8)..]), BinaryPrimitives.ReadUInt16LittleEndian(tim[(off + 10)..]), clutW, clutH);
    }

    /// <summary>Calcula as posições para as TIM informadas (nome → bytes).</summary>
    public static VramLayout Allocate(IEnumerable<(string Name, byte[] Tim)> textures) => Allocate(textures, []);

    /// <summary>
    /// Igual, e depois as TIM de <paramref name="after"/> (as fontes) no espaço que sobrou: as texturas ficam no mesmo
    /// lugar com ou sem fontes (os TMD das salas já saem com a página e a paleta delas).
    /// </summary>
    public static VramLayout Allocate(IEnumerable<(string Name, byte[] Tim)> textures, IEnumerable<(string Name, byte[] Tim)> after) =>
        Allocate(textures, after, World.ScreenMode.DefaultWidth, World.ScreenMode.DefaultHeight);

    /// <summary>Igual, para a resolução da tela do jogo (os framebuffers mais largos empurram as texturas para a direita).</summary>
    public static VramLayout Allocate(IEnumerable<(string Name, byte[] Tim)> textures, IEnumerable<(string Name, byte[] Tim)> after, int screenWidth, int screenHeight)
    {
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(after);
        var layout = new VramLayout { Framebuffers = World.ScreenMode.Framebuffers(screenWidth, screenHeight) };
        int texAreaX = World.ScreenMode.TextureAreaX(screenWidth), clutAreaW = texAreaX;
        // páginas: colunas de 64 (x = texAreaX..1023) x 2 linhas; cada página usa "prateleiras" (shelf packing)
        var shelves = new Dictionary<(int Col, int Row), List<(int Y, int H, int UsedW)>>();
        var cluts = new ClutArea(clutAreaW, texAreaX);
        var compartilhadas = new Dictionary<string, VramRect>(StringComparer.Ordinal);

        // as texturas e depois as fontes: cada grupo põe as imagens e, em seguida, as paletas (as das texturas ficam no
        // mesmo lugar com ou sem fontes)
        foreach (var grupo in new[] { textures.OrderBy(t => t.Name, StringComparer.Ordinal).ToList(), after.OrderBy(t => t.Name, StringComparer.Ordinal).ToList() })
        {
            var postas = new List<(string Name, int Bpp, VramRect Img, int Cw, int Ch, string ClutKey)>();
            foreach (var (name, tim) in grupo)
            {
                (int bpp, int w, int h, int cw, int ch) geo;
                try
                {
                    geo = ReadTimGeometry(tim);
                }
                catch (InvalidDataException ex)
                {
                    layout.Errors.Add($"{name}: {ex.Message}");
                    continue;
                }
                if (geo.w > PageW || geo.h > PageH)
                {
                    layout.Errors.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{name}: {geo.w}x{geo.h} unidades não cabe numa página de textura ({PageW}x{PageH}); reduza a imagem (máx. {PageW * 16 / geo.bpp} px de largura em {geo.bpp} bpp)."));
                    continue;
                }
                VramRect? img = PlaceImage(shelves, geo.w, geo.h, texAreaX, cluts.Fundo);
                if (img == null)
                {
                    layout.Errors.Add($"{name}: VRAM de texturas cheia.");
                    continue;
                }
                postas.Add((name, geo.bpp, img.Value, geo.cw, geo.ch, geo.cw > 0 ? ClutKey(tim) : ""));
            }
            foreach (var t in postas)
            {
                VramRect? clut = null;
                if (t.Cw > 0)
                {
                    if (compartilhadas.TryGetValue(t.ClutKey, out VramRect igual))
                    {
                        clut = igual;
                    }
                    else
                    {
                        clut = cluts.Place(t.Cw, t.Ch, shelves);
                        if (clut == null)
                        {
                            layout.Errors.Add($"{t.Name}: área de paletas (CLUT) cheia (a faixa abaixo da tela e o fundo das páginas de textura).");
                            continue;
                        }
                        compartilhadas[t.ClutKey] = clut.Value;
                    }
                }
                layout.Placements.Add(new VramPlacement(t.Name, t.Bpp, t.Img, clut));
            }
        }
        return layout;
    }

    /// <summary>A chave da paleta: o tamanho e as cores (duas TIM com a mesma paleta dividem o mesmo lugar na VRAM).</summary>
    private static string ClutKey(byte[] tim)
    {
        int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(8));
        return Convert.ToHexString(tim.AsSpan(8 + 8, len - 8)); // w, h e as cores (sem o tamanho e a posição)
    }

    /// <summary>
    /// As paletas: primeiro a faixa abaixo dos framebuffers (linhas 480..511, X de 0 até a área de textura), numa grade de
    /// células de 16 unidades (a paleta começa em X múltiplo de 16); depois o fundo das páginas de textura da linha de baixo
    /// (Fundo: o Y local onde começam as paletas em cada página; as imagens param antes dele).
    /// </summary>
    private sealed class ClutArea(int largura, int texAreaX)
    {
        private readonly bool[,] _usada = new bool[512 - ClutAreaY, Math.Max(1, largura / 16)];

        /// <summary>(coluna de página, linha de página) → o Y local (0..256) onde começam as paletas no fundo dela.</summary>
        public Dictionary<(int Col, int Row), int> Fundo { get; } = [];

        public VramRect? Place(int cw, int ch, Dictionary<(int, int), List<(int Y, int H, int UsedW)>> shelves)
        {
            int celulas = (cw + 15) / 16;
            for (int y = 0; y + ch <= _usada.GetLength(0); y++)
            {
                for (int c = 0; c + celulas <= _usada.GetLength(1); c++)
                {
                    if (Livre(y, c, ch, celulas))
                    {
                        for (int yy = y; yy < y + ch; yy++)
                            for (int cc = c; cc < c + celulas; cc++)
                                _usada[yy, cc] = true;
                        return new VramRect(c * 16, ClutAreaY + y, cw, ch);
                    }
                }
            }
            // o fundo das páginas de textura: colunas de página seguidas (a paleta de 8 bits tem 256 de largura = 4
            // páginas), na linha de baixo (y 256..511), de baixo para cima, sem a página da fonte da BIOS
            const int row = 1;
            int paginas = (cw + PageW - 1) / PageW, colunas = (1024 - texAreaX) / PageW;
            for (int col = 0; col + paginas <= colunas; col++)
            {
                int topo = PageH;
                bool ok = true;
                for (int k = col; k < col + paginas; k++)
                {
                    if (new VramRect(texAreaX + k * PageW, row * PageH, PageW, PageH).Overlaps(VramLayout.DebugFontPage)) { ok = false; break; }
                    topo = Math.Min(topo, Fundo.TryGetValue((k, row), out int f) ? f : PageH);
                }
                if (!ok) continue;
                for (int k = col; k < col + paginas && ok; k++)
                {
                    int imagens = shelves.TryGetValue((k, row), out var list) && list.Count > 0 ? list[^1].Y + list[^1].H : 0;
                    if (topo - ch < imagens) ok = false;
                }
                if (!ok) continue;
                int yLocal = topo - ch;
                for (int k = col; k < col + paginas; k++) Fundo[(k, row)] = yLocal;
                return new VramRect(texAreaX + col * PageW, row * PageH + yLocal, cw, ch);
            }
            return null;
        }

        private bool Livre(int y, int c, int ch, int celulas)
        {
            for (int yy = y; yy < y + ch; yy++)
                for (int cc = c; cc < c + celulas; cc++)
                    if (_usada[yy, cc]) return false;
            return true;
        }
    }

    private static VramRect? PlaceImage(Dictionary<(int, int), List<(int Y, int H, int UsedW)>> shelves, int w, int h, int texAreaX,
                                        Dictionary<(int Col, int Row), int>? fundo = null)
    {
        for (int row = 0; row < 2; row++)
        {
            for (int col = 0; col < (1024 - texAreaX) / PageW; col++)
            {
                if (new VramRect(texAreaX + col * PageW, row * PageH, PageW, PageH).Overlaps(VramLayout.DebugFontPage))
                {
                    continue; // não sobrescrever a fonte da BIOS
                }
                if (!shelves.TryGetValue((col, row), out var list))
                {
                    list = [];
                    shelves[(col, row)] = list;
                }
                int px = texAreaX + col * PageW, py = row * PageH;
                for (int i = 0; i < list.Count; i++)
                {
                    var sh = list[i];
                    if (h <= sh.H && sh.UsedW + w <= PageW)
                    {
                        list[i] = (sh.Y, sh.H, sh.UsedW + w);
                        return new VramRect(px + sh.UsedW, py + sh.Y, w, h);
                    }
                }
                int nextY = list.Count == 0 ? 0 : list[^1].Y + list[^1].H;
                int limite = fundo != null && fundo.TryGetValue((col, row), out int f) ? f : PageH; // as paletas no fundo
                if (nextY + h <= limite)
                {
                    list.Add((nextY, h, w));
                    return new VramRect(px, py + nextY, w, h);
                }
            }
        }
        return null;
    }

    /// <summary>Devolve uma cópia da TIM com as posições de imagem e CLUT reescritas no cabeçalho.</summary>
    public static byte[] Relocate(byte[] tim, VramPlacement p)
    {
        ArgumentNullException.ThrowIfNull(tim);
        ArgumentNullException.ThrowIfNull(p);
        byte[] copy = (byte[])tim.Clone();
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(4));
        int off = 8;
        if ((flags & 8) != 0)
        {
            if (p.Clut is VramRect c)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(off + 4), (ushort)c.X);
                BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(off + 6), (ushort)c.Y);
            }
            off += (int)BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(off));
        }
        BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(off + 4), (ushort)p.Image.X);
        BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(off + 6), (ushort)p.Image.Y);
        return copy;
    }

    /// <summary>Confere sobreposições entre imagens, paletas e framebuffers.</summary>
    public static List<string> FindOverlaps(VramLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var rects = new List<(string, VramRect)>();
        for (int i = 0; i < layout.Framebuffers.Length; i++)
        {
            rects.Add(($"framebuffer {i}", layout.Framebuffers[i]));
        }
        rects.Add(("fonte da BIOS", VramLayout.DebugFontPage));
        var paletas = new HashSet<VramRect>();
        foreach (VramPlacement p in layout.Placements)
        {
            rects.Add(($"{p.Name} (imagem)", p.Image));
            if (p.Clut is VramRect c && paletas.Add(c)) // a paleta compartilhada (B1) entra uma vez
            {
                rects.Add(($"{p.Name} (CLUT)", c));
            }
        }
        var problems = new List<string>();
        for (int i = 0; i < rects.Count; i++)
        {
            for (int j = i + 1; j < rects.Count; j++)
            {
                if (rects[i].Item2.Overlaps(rects[j].Item2))
                {
                    problems.Add($"{rects[i].Item1} sobrepõe {rects[j].Item1}");
                }
            }
        }
        return problems;
    }
}
