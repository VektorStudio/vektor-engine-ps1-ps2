using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Ps1Engine.Studio;

/// <summary>Triângulo já na tela: pixels (X, Y) e a chave de profundidade de cada vértice (maior = mais perto).</summary>
internal struct RasterTri
{
    public float X0, Y0, Z0, X1, Y1, Z1, X2, Y2, Z2;
    public int Color; // 0xAARRGGBB
    public int Id;    // quem desenhou (para conferência nos testes); 0 = ninguém

    // ---- textura (Tex == null: cor lisa) ----
    public int[]? Tex;          // texels 0xAARRGGBB (alfa 0 = transparente, como a cor 0x0000 do PS1)
    public int TexW, TexH;
    /// <summary>
    /// Coordenadas por vértice. Perspective: em repetições (a textura se repete), já multiplicadas pela chave de
    /// profundidade (u·(1/z)) para interpolar certo. Afim (Prévia PS1): em texels (0..largura−1), em linha reta na tela.
    /// </summary>
    public float U0, V0, U1, V1, U2, V2;
    public bool Perspective;
    /// <summary>Afim que repete (vista ortográfica da edição): a UV em texels passa da largura e volta ao começo.</summary>
    public bool Wrap;

    // ---- degradê (Gouraud, como o POLY_G3 do PS1): cor = C0 + dC/dx·(x − GX) + dC/dy·(y − GY), por canal, na tela ----
    public bool Gouraud;
    public float GX, GY, R0, G0, B0, RdX, RdY, GdX, GdY, BdX, BdY;
}

/// <summary>Linha já na tela (mesma chave de profundidade dos triângulos).</summary>
internal struct RasterLine
{
    public float X0, Y0, Z0, X1, Y1, Z1;
    public int Color;
}

/// <summary>
/// Rasterizador do Viewport 3D: preenche os triângulos direto numa imagem (BGRA, 32 bits), em faixas da tela em
/// paralelo (todos os núcleos do processador). Dois modos:
/// <list type="bullet">
/// <item><b>z-buffer</b> (edição): cada pixel guarda a profundidade do mais perto; a ordem dos triângulos não importa
/// e polígonos grandes não precisam ser divididos;</item>
/// <item><b>pintor</b> (Prévia PS1): sem z-buffer, na ordem dada (do mais longe para o mais perto), como a Ordering
/// Table do PS1 — os mesmos erros de ordem que o console teria aparecem na prévia.</item>
/// </list>
/// A chave de profundidade cresce para perto (1/z em perspectiva, −z na ortográfica): as duas variam em linha reta na
/// tela, então a interpolação pelos pesos do triângulo é exata. Pixels sem nada ficam transparentes (0).
/// </summary>
/// <summary>30/10: o resultado do overdraw: a média de camadas nos pixels cobertos, o pior pixel, a parte da tela com 4
/// camadas ou mais e a parte da tela coberta (em %).</summary>
internal readonly record struct OverdrawStats(float Media, int Pior, float Pct4Mais, float PctCoberto);

internal sealed class SoftRaster
{
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Cor por pixel (0xAARRGGBB, linha a linha).</summary>
    public int[] Pixels { get; private set; } = [];

    private float[] _depth = [];

    /// <summary>Com <see cref="TrackIds"/>, o <see cref="RasterTri.Id"/> do triângulo que ficou em cada pixel (testes).</summary>
    public int[]? Ids { get; private set; }

    public bool TrackIds { get; set; }

    /// <summary>
    /// Pixel que o PS1 pontilha (dithering): o GPU só aplica nos polígonos com degradê (Gouraud) ou textura modulada,
    /// nunca nos lisos nem nas linhas. Preenchido no <see cref="Fill"/>.
    /// </summary>
    private byte[] _ditherMask = [];

    /// <summary>
    /// A tabela de dithering do GPU do PS1 (psx-spx, "GPU Dithering"): somada a cada canal de 8 bits antes de cortar
    /// para 5 bits, pela posição do pixel (x & 3, y & 3). Não é a matriz de Bayer 0..15: vai de −4 a +3.
    /// </summary>
    public static readonly int[,] DitherTable =
    {
        { -4, +0, -3, +1 },
        { +2, -2, +3, -1 },
        { -3, +1, -4, +0 },
        { +3, -1, +2, -2 },
    };

    /// <summary>Altura de cada faixa preenchida por uma tarefa.</summary>
    private const int BandRows = 32;

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == Width && height == Height) return;
        Width = width;
        Height = height;
        Pixels = new int[width * height];
        _depth = new float[width * height];
        _ditherMask = new byte[width * height];
        Ids = null;
    }

    public void Clear()
    {
        Array.Clear(Pixels);
        Array.Clear(_ditherMask);
        Array.Fill(_depth, float.NegativeInfinity);
        if (TrackIds)
        {
            if (Ids == null || Ids.Length != Pixels.Length) Ids = new int[Pixels.Length];
            else Array.Clear(Ids);
        }
        else
        {
            Ids = null;
        }
    }

    /// <summary>Preenche os triângulos (com z-buffer ou na ordem dada).</summary>
    public void Fill(IReadOnlyList<RasterTri> tris, bool depthTest)
    {
        if (tris.Count == 0) return;
        RasterTri[] arr = tris is RasterTri[] a ? a : [.. tris];
        int bands = (Height + BandRows - 1) / BandRows;
        Parallel.For(0, bands, b =>
        {
            int y0 = b * BandRows, y1 = Math.Min(Height, y0 + BandRows);
            for (int i = 0; i < arr.Length; i++) FillOne(in arr[i], y0, y1, depthTest);
        });
    }

    private void FillOne(in RasterTri t, int bandY0, int bandY1, bool depthTest)
    {
        float minY = MathF.Min(t.Y0, MathF.Min(t.Y1, t.Y2)), maxY = MathF.Max(t.Y0, MathF.Max(t.Y1, t.Y2));
        int ys = Math.Max(bandY0, (int)MathF.Ceiling(minY - 0.5f)), ye = Math.Min(bandY1 - 1, (int)MathF.Floor(maxY - 0.5f));
        if (ys > ye) return;
        float minX = MathF.Min(t.X0, MathF.Min(t.X1, t.X2)), maxX = MathF.Max(t.X0, MathF.Max(t.X1, t.X2));
        int xs = Math.Max(0, (int)MathF.Ceiling(minX - 0.5f)), xe = Math.Min(Width - 1, (int)MathF.Floor(maxX - 0.5f));
        if (xs > xe) return;
        // preparação em precisão dupla e relativa ao canto do retângulo (números pequenos: sem perder precisão)
        double ox = xs + 0.5, oy = ys + 0.5;
        double x0 = t.X0 - ox, y0 = t.Y0 - oy, x1 = t.X1 - ox, y1 = t.Y1 - oy, x2 = t.X2 - ox, y2 = t.Y2 - oy;
        double area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
        if (Math.Abs(area) < 1e-9) return;
        double sign = area > 0 ? 1 : -1;
        // funções de aresta: w = A*x + B*y + C, com (x, y) relativos a (xs + 0,5, ys + 0,5); positivas dentro
        float a0 = (float)((y1 - y2) * sign), b0 = (float)((x2 - x1) * sign), c0 = (float)((x1 * y2 - x2 * y1) * sign);
        float a1 = (float)((y2 - y0) * sign), b1 = (float)((x0 - x2) * sign), c1 = (float)((x2 * y0 - x0 * y2) * sign);
        float a2 = (float)((y0 - y1) * sign), b2 = (float)((x1 - x0) * sign), c2 = (float)((x0 * y1 - x1 * y0) * sign);
        float k = (float)(1.0 / Math.Abs(area)); // pesos -> baricêntricos
        int[] px = Pixels;
        float[] dz = _depth;
        int color = t.Color;
        int[]? ids = Ids;
        byte[] mask = _ditherMask;
        byte dither = (byte)(t.Gouraud || t.Tex != null ? 1 : 0);
        int[]? tex = t.Tex;
        // modulação da textura pela cor do triângulo (como o PS1: texel × cor / 128)
        int mr = (color >> 16) & 255, mg = (color >> 8) & 255, mb = color & 255;
        for (int y = ys; y <= ye; y++)
        {
            float py = y - ys;
            float w0 = b0 * py + c0, w1 = b1 * py + c1, w2 = b2 * py + c2;
            int row = y * Width;
            for (int x = xs; x <= xe; x++, w0 += a0, w1 += a1, w2 += a2)
            {
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                int i = row + x;
                float z = (w0 * t.Z0 + w1 * t.Z1 + w2 * t.Z2) * k;
                if (depthTest && z <= dz[i]) continue;
                int c = color;
                if (t.Gouraud)
                {
                    // cor no centro do pixel, em linha reta na tela (a GPU do PS1 interpola assim)
                    float gx = x + 0.5f - t.GX, gy = y + 0.5f - t.GY;
                    mr = Math.Clamp((int)(t.R0 + t.RdX * gx + t.RdY * gy), 0, 255);
                    mg = Math.Clamp((int)(t.G0 + t.GdX * gx + t.GdY * gy), 0, 255);
                    mb = Math.Clamp((int)(t.B0 + t.BdX * gx + t.BdY * gy), 0, 255);
                    c = unchecked((int)0xFF000000) | (mr << 16) | (mg << 8) | mb;
                }
                if (tex != null)
                {
                    float u, v;
                    if (t.Perspective)
                    {
                        float iz = 1f / z; // u·(1/z) interpolado / (1/z) interpolado = u com perspectiva
                        u = (w0 * t.U0 + w1 * t.U1 + w2 * t.U2) * k * iz;
                        v = (w0 * t.V0 + w1 * t.V1 + w2 * t.V2) * k * iz;
                        u = (u - MathF.Floor(u)) * t.TexW; // repete
                        v = (v - MathF.Floor(v)) * t.TexH;
                    }
                    else
                    {
                        u = (w0 * t.U0 + w1 * t.U1 + w2 * t.U2) * k;
                        v = (w0 * t.V0 + w1 * t.V1 + w2 * t.V2) * k;
                        if (t.Wrap)
                        {
                            u -= MathF.Floor(u / t.TexW) * t.TexW;
                            v -= MathF.Floor(v / t.TexH) * t.TexH;
                        }
                    }
                    int tx = Math.Clamp((int)u, 0, t.TexW - 1), ty = Math.Clamp((int)v, 0, t.TexH - 1);
                    int texel = tex[ty * t.TexW + tx];
                    if (texel == 0) continue; // transparente
                    int r = Math.Min(255, ((texel >> 16) & 255) * mr / 128), g = Math.Min(255, ((texel >> 8) & 255) * mg / 128), b = Math.Min(255, (texel & 255) * mb / 128);
                    c = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                }
                if (depthTest) dz[i] = z;
                px[i] = c;
                mask[i] = dither;
                if (ids != null) ids[i] = t.Id;
            }
        }
    }

    /// <summary>
    /// 30/10: o overdraw (a GPU do PS1 não tem z-buffer: pinta todo triângulo de frente, e o que fica atrás é pintado de
    /// novo por cima). Conta quantos triângulos cobrem cada pixel (sem teste de profundidade nem textura) e pinta a
    /// contagem: preto 0, azul 1, verde 2, amarelo 3, laranja 4, vermelho 5 a 7, branco 8 ou mais. Devolve a média nos
    /// pixels cobertos, o pior pixel e a parte da tela com 4 camadas ou mais.
    /// </summary>
    public OverdrawStats Overdraw(IReadOnlyList<RasterTri> tris)
    {
        int[] count = new int[Pixels.Length];
        RasterTri[] arr = tris is RasterTri[] a ? a : [.. tris];
        int bands = (Height + BandRows - 1) / BandRows;
        Parallel.For(0, bands, b =>
        {
            int y0 = b * BandRows, y1 = Math.Min(Height, y0 + BandRows);
            for (int i = 0; i < arr.Length; i++) CountOne(in arr[i], y0, y1, count);
        });
        long soma = 0;
        int cobertos = 0, pior = 0, quatro = 0;
        for (int i = 0; i < count.Length; i++)
        {
            int n = count[i];
            Pixels[i] = HeatColor(n);
            if (n == 0) continue;
            cobertos++;
            soma += n;
            if (n > pior) pior = n;
            if (n >= 4) quatro++;
        }
        return new OverdrawStats(cobertos > 0 ? (float)soma / cobertos : 0f, pior, count.Length > 0 ? 100f * quatro / count.Length : 0f,
            count.Length > 0 ? 100f * cobertos / count.Length : 0f);
    }

    /// <summary>A cor de N camadas (0xAARRGGBB).</summary>
    public static int HeatColor(int n) => n switch
    {
        0 => unchecked((int)0xFF000000),
        1 => unchecked((int)0xFF1E3A8A),
        2 => unchecked((int)0xFF15803D),
        3 => unchecked((int)0xFFCA8A04),
        4 => unchecked((int)0xFFEA580C),
        < 8 => unchecked((int)0xFFDC2626),
        _ => unchecked((int)0xFFFFFFFF),
    };

    private void CountOne(in RasterTri t, int bandY0, int bandY1, int[] count)
    {
        float minY = MathF.Min(t.Y0, MathF.Min(t.Y1, t.Y2)), maxY = MathF.Max(t.Y0, MathF.Max(t.Y1, t.Y2));
        int ys = Math.Max(bandY0, (int)MathF.Ceiling(minY - 0.5f)), ye = Math.Min(bandY1 - 1, (int)MathF.Floor(maxY - 0.5f));
        if (ys > ye) return;
        float minX = MathF.Min(t.X0, MathF.Min(t.X1, t.X2)), maxX = MathF.Max(t.X0, MathF.Max(t.X1, t.X2));
        int xs = Math.Max(0, (int)MathF.Ceiling(minX - 0.5f)), xe = Math.Min(Width - 1, (int)MathF.Floor(maxX - 0.5f));
        if (xs > xe) return;
        double ox = xs + 0.5, oy = ys + 0.5;
        double x0 = t.X0 - ox, y0 = t.Y0 - oy, x1 = t.X1 - ox, y1 = t.Y1 - oy, x2 = t.X2 - ox, y2 = t.Y2 - oy;
        double area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
        if (Math.Abs(area) < 1e-9) return;
        double sign = area > 0 ? 1 : -1;
        float a0 = (float)((y1 - y2) * sign), b0 = (float)((x2 - x1) * sign), c0 = (float)((x1 * y2 - x2 * y1) * sign);
        float a1 = (float)((y2 - y0) * sign), b1 = (float)((x0 - x2) * sign), c1 = (float)((x2 * y0 - x0 * y2) * sign);
        float a2 = (float)((y0 - y1) * sign), b2 = (float)((x1 - x0) * sign), c2 = (float)((x0 * y1 - x1 * y0) * sign);
        // a regra de cima e da esquerda: o pixel com o centro em cima de uma aresta é de um triângulo só (a aresta comum
        // tem (a, b) com o sinal trocado nos dois); sem ela, a diagonal de um quadrado contaria duas camadas
        bool i0 = a0 > 0 || (a0 == 0 && b0 > 0), i1 = a1 > 0 || (a1 == 0 && b1 > 0), i2 = a2 > 0 || (a2 == 0 && b2 > 0);
        for (int y = ys; y <= ye; y++)
        {
            float py = y - ys;
            float w0 = b0 * py + c0, w1 = b1 * py + c1, w2 = b2 * py + c2;
            int row = y * Width;
            for (int x = xs; x <= xe; x++, w0 += a0, w1 += a1, w2 += a2)
            {
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                if ((w0 == 0 && !i0) || (w1 == 0 && !i1) || (w2 == 0 && !i2)) continue;
                count[row + x]++; // cada faixa de linhas é de uma tarefa só: sem corrida
            }
        }
    }

    /// <summary>Linhas de 1 pixel (arame). Com depthTest, só aparecem onde nada mais perto as cobre.</summary>
    public void Lines(IReadOnlyList<RasterLine> lines, bool depthTest)
    {
        if (lines.Count == 0) return;
        RasterLine[] arr = lines is RasterLine[] a ? a : [.. lines];
        int bands = (Height + BandRows - 1) / BandRows;
        Parallel.For(0, bands, b =>
        {
            int y0 = b * BandRows, y1 = Math.Min(Height, y0 + BandRows);
            for (int i = 0; i < arr.Length; i++) LineOne(in arr[i], y0, y1, depthTest);
        });
    }

    private void LineOne(in RasterLine l, int bandY0, int bandY1, bool depthTest)
    {
        if (MathF.Max(l.Y0, l.Y1) < bandY0 - 1 || MathF.Min(l.Y0, l.Y1) > bandY1 + 1) return;
        float dx = l.X1 - l.X0, dy = l.Y1 - l.Y0;
        int steps = (int)MathF.Ceiling(MathF.Max(MathF.Abs(dx), MathF.Abs(dy)));
        if (steps > 16384) return; // fora de qualquer tela razoável
        if (steps == 0) steps = 1;
        float sx = dx / steps, sy = dy / steps, sz = (l.Z1 - l.Z0) / steps;
        float x = l.X0, y = l.Y0, z = l.Z0;
        for (int s = 0; s <= steps; s++, x += sx, y += sy, z += sz)
        {
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            if (iy < bandY0 || iy >= bandY1 || ix < 0 || ix >= Width) continue;
            int i = iy * Width + ix;
            // folga para a linha vencer a própria face (1/z cresce para perto)
            if (depthTest && z * 1.002f + 1e-6f < _depth[i]) continue;
            Pixels[i] = Blend(Pixels[i], l.Color);
            _ditherMask[i] = 0; // linha: sem dithering
        }
    }

    /// <summary>Cor com transparência (arame por cima da face) misturada com o que já está no pixel.</summary>
    private static int Blend(int under, int over)
    {
        uint a = (uint)over >> 24;
        if (a >= 255 || under == 0) return over | unchecked((int)0xFF000000);
        uint u = (uint)under, o = (uint)over;
        uint r = (((o >> 16) & 255) * a + ((u >> 16) & 255) * (255 - a)) / 255;
        uint g = (((o >> 8) & 255) * a + ((u >> 8) & 255) * (255 - a)) / 255;
        uint b = ((o & 255) * a + (u & 255) * (255 - a)) / 255;
        return unchecked((int)(0xFF000000u | (r << 16) | (g << 8) | b));
    }

    /// <summary>
    /// Reduz a cor para 15 bits (5 por canal), como o framebuffer do PS1. Com <paramref name="dither"/>, os pixels de
    /// polígonos com degradê ou textura recebem antes o valor da <see cref="DitherTable"/> (como o GPU com dtd = 1).
    /// </summary>
    public void QuantizeTo15Bit(bool dither = false)
    {
        int[] px = Pixels;
        byte[] mask = _ditherMask;
        Parallel.For(0, Height, y =>
        {
            int row = y * Width;
            for (int x = 0; x < Width; x++)
            {
                int c = px[row + x];
                if (c == 0) continue;
                if (dither && mask[row + x] != 0)
                {
                    int d = DitherTable[y & 3, x & 3];
                    int r = Math.Clamp(((c >> 16) & 255) + d, 0, 255), g = Math.Clamp(((c >> 8) & 255) + d, 0, 255), b = Math.Clamp((c & 255) + d, 0, 255);
                    c = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                }
                px[row + x] = (int)((uint)c & 0xFFF8F8F8u);
            }
        });
    }

    /// <summary>Filtro leve de TV CRT (linhas pares/ímpares + leve sangria horizontal de vídeo composto + tríade RGB).</summary>
    public void ApplyCrtFilter()
    {
        if (Width <= 1 || Height <= 1) return;
        int[] px = Pixels;
        int w = Width;
        Parallel.For(0, Height, y =>
        {
            int row = y * w;
            bool oddLine = (y & 1) == 1;
            int prevR = 0, prevG = 0, prevB = 0;
            for (int x = 0; x < w; x++)
            {
                int c = px[row + x];
                if (c == 0)
                {
                    prevR = prevG = prevB = 0;
                    continue;
                }
                int r = (c >> 16) & 255;
                int g = (c >> 8) & 255;
                int b = c & 255;

                // leve mistura horizontal de sinal composto
                if (x > 0)
                {
                    r = (r * 4 + prevR) / 5;
                    g = (g * 4 + prevG) / 5;
                    b = (b * 4 + prevB) / 5;
                }
                prevR = r; prevG = g; prevB = b;

                // scanlines ímpares ~24% mais escuras
                if (oddLine)
                {
                    r = (r * 3) >> 2;
                    g = (g * 3) >> 2;
                    b = (b * 3) >> 2;
                }

                // grade suave de fósforo RGB (94%..102%)
                switch (x % 3)
                {
                    case 0: r = Math.Min(255, (r * 102) / 100); g = (g * 95) / 100; b = (b * 95) / 100; break;
                    case 1: r = (r * 95) / 100; g = Math.Min(255, (g * 102) / 100); b = (b * 95) / 100; break;
                    default: r = (r * 95) / 100; g = (g * 95) / 100; b = Math.Min(255, (b * 102) / 100); break;
                }

                px[row + x] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
            }
        });
    }
}
