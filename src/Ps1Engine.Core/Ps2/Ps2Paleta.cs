using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// A paleta das texturas do PS2 pela percepção (item 36a do Anexo C): as k-médias no espaço CIELAB (a distância entre
/// duas cores ali é perto da diferença que o olho vê) e o pontilhado de Floyd–Steinberg (o erro de cada pixel espalhado
/// nos vizinhos: 7/16 à direita, 3/16, 5/16 e 1/16 embaixo), que tira as faixas do degradê com 16 ou 256 cores. É uma
/// opção do projeto ("paleta": "lab", "pontilhado": "floyd"); sem ela, a de sempre (IaPosProcesso: corte na mediana e
/// k-médias em RGB, Bayer 4×4).
/// </summary>
public static class Ps2Paleta
{
    /// <summary>sRGB (0..255) → CIELAB (L de 0 a 100), com o branco D65.</summary>
    public static (double L, double A, double B) Lab(RgbaColor c) => Lab(c.R, c.G, c.B);

    public static (double L, double A, double B) Lab(double r8, double g8, double b8)
    {
        static double Lin(double v)
        {
            v /= 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        double r = Lin(r8), g = Lin(g8), b = Lin(b8);
        double x = (r * 0.4124564 + g * 0.3575761 + b * 0.1804375) / 0.95047;
        double y = r * 0.2126729 + g * 0.7151522 + b * 0.0721750;
        double z = (r * 0.0193339 + g * 0.1191920 + b * 0.9503041) / 1.08883;
        static double F(double t) => t > 216.0 / 24389.0 ? Math.Cbrt(t) : (24389.0 / 27.0 * t + 16.0) / 116.0;
        double fx = F(x), fy = F(y), fz = F(z);
        return (116.0 * fy - 16.0, 500.0 * (fx - fy), 200.0 * (fy - fz));
    }

    private static double Dist((double L, double A, double B) p, (double L, double A, double B) q)
    {
        double dl = p.L - q.L, da = p.A - q.A, db = p.B - q.B;
        return dl * dl + da * da + db * db;
    }

    /// <summary>
    /// A paleta de até <paramref name="cores"/> cores dos pixels opacos, pelas k-médias no CIELAB. O começo é o k-médias++
    /// com uma semente fixa (o mesmo resultado a cada build); 10 passadas.
    /// </summary>
    public static RgbaColor[] PaletaLab(RgbaColor[] px, int cores)
    {
        var opacos = px.Where(p => p.A != 0).ToArray();
        if (opacos.Length == 0) return [new RgbaColor(0, 0, 0, 255)];
        // as cores diferentes com o número de pixels de cada uma (a conta fica no tamanho da paleta, não da imagem)
        var grupos = opacos.GroupBy(p => (p.R, p.G, p.B)).Select(g => (C: g.Key, N: g.Count(), L: Lab(g.Key.R, g.Key.G, g.Key.B))).ToArray();
        int k = Math.Min(cores, grupos.Length);
        var centros = new (double L, double A, double B)[k];
        var rng = new Random(1234);
        centros[0] = grupos.OrderByDescending(g => g.N).First().L;
        var d2 = grupos.Select(g => Dist(g.L, centros[0]) * g.N).ToArray();
        for (int c = 1; c < k; c++)
        {
            double soma = d2.Sum(), alvo = rng.NextDouble() * soma, acc = 0;
            int escolhido = grupos.Length - 1;
            for (int i = 0; i < grupos.Length; i++)
            {
                acc += d2[i];
                if (acc >= alvo && d2[i] > 0)
                {
                    escolhido = i;
                    break;
                }
            }
            centros[c] = grupos[escolhido].L;
            for (int i = 0; i < grupos.Length; i++) d2[i] = Math.Min(d2[i], Dist(grupos[i].L, centros[c]) * grupos[i].N);
        }
        var dono = new int[grupos.Length];
        for (int it = 0; it < 10; it++)
        {
            for (int i = 0; i < grupos.Length; i++) dono[i] = Mais(centros, grupos[i].L);
            var soma = new (double L, double A, double B, double N)[k];
            for (int i = 0; i < grupos.Length; i++)
            {
                var s = soma[dono[i]];
                soma[dono[i]] = (s.L + grupos[i].L.L * grupos[i].N, s.A + grupos[i].L.A * grupos[i].N, s.B + grupos[i].L.B * grupos[i].N, s.N + grupos[i].N);
            }
            for (int c = 0; c < k; c++)
                if (soma[c].N > 0) centros[c] = (soma[c].L / soma[c].N, soma[c].A / soma[c].N, soma[c].B / soma[c].N);
        }
        // a cor de cada centro: a média em RGB das cores que ficaram com ele (a volta do CIELAB para o sRGB sem conta inversa)
        var rgb = new (long R, long G, long B, long N)[k];
        for (int i = 0; i < grupos.Length; i++) dono[i] = Mais(centros, grupos[i].L);
        for (int i = 0; i < grupos.Length; i++)
        {
            var s = rgb[dono[i]];
            rgb[dono[i]] = (s.R + grupos[i].C.R * (long)grupos[i].N, s.G + grupos[i].C.G * (long)grupos[i].N, s.B + grupos[i].C.B * (long)grupos[i].N, s.N + grupos[i].N);
        }
        return [.. rgb.Where(s => s.N > 0).Select(s => new RgbaColor((byte)(s.R / s.N), (byte)(s.G / s.N), (byte)(s.B / s.N), 255))];
    }

    private static int Mais((double L, double A, double B)[] centros, (double L, double A, double B) p)
    {
        int m = 0;
        double md = double.MaxValue;
        for (int c = 0; c < centros.Length; c++)
        {
            double d = Dist(centros[c], p);
            if (d < md)
            {
                md = d;
                m = c;
            }
        }
        return m;
    }

    /// <summary>
    /// Os pixels (lado × lado, como os do IaPosProcesso) na paleta: com <paramref name="floyd"/>, o erro de cada um vai
    /// para os vizinhos ainda não feitos (os transparentes não recebem nem passam erro); a cor mais perto é pela distância
    /// no CIELAB.
    /// </summary>
    public static RgbaColor[] Aplicar(RgbaColor[] px, int largura, int altura, RgbaColor[] paleta, bool floyd)
    {
        var lab = paleta.Select(Lab).ToArray();
        var er = new double[px.Length * 3];
        var o = new RgbaColor[px.Length];
        for (int y = 0; y < altura; y++)
        {
            for (int x = 0; x < largura; x++)
            {
                int i = y * largura + x;
                RgbaColor c = px[i];
                if (c.A == 0)
                {
                    o[i] = c;
                    continue;
                }
                double r = Math.Clamp(c.R + er[3 * i], 0, 255), g = Math.Clamp(c.G + er[3 * i + 1], 0, 255), b = Math.Clamp(c.B + er[3 * i + 2], 0, 255);
                int k = Mais(lab, Lab(r, g, b));
                o[i] = paleta[k];
                if (!floyd) continue;
                double dr = r - paleta[k].R, dg = g - paleta[k].G, db = b - paleta[k].B;
                void Passa(int xx, int yy, double f)
                {
                    if (xx < 0 || xx >= largura || yy >= altura || px[yy * largura + xx].A == 0) return;
                    int j = 3 * (yy * largura + xx);
                    er[j] += dr * f;
                    er[j + 1] += dg * f;
                    er[j + 2] += db * f;
                }
                Passa(x + 1, y, 7.0 / 16.0);
                Passa(x - 1, y + 1, 3.0 / 16.0);
                Passa(x, y + 1, 5.0 / 16.0);
                Passa(x + 1, y + 1, 1.0 / 16.0);
            }
        }
        return o;
    }

    /// <summary>A imagem (PNG, JPG...) reduzida para lado × lado e posta numa paleta de até <paramref name="cores"/> cores pelo CIELAB.</summary>
    public static PixelImage Pixelar(byte[] imagem, int lado, int cores, bool floyd)
    {
        RgbaColor[] px = IaPosProcesso.Amostrar(imagem, lado);
        RgbaColor[] pal = PaletaLab(px, cores);
        RgbaColor[] o = Aplicar(px, lado, lado, pal, floyd);
        return new PixelImage(lado, lado, o, o.Where(p => p.A != 0).Select(p => p.R << 16 | p.G << 8 | p.B).Distinct().Count());
    }
}
