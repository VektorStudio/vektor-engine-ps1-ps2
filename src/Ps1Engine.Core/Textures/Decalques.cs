using System.Numerics;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// B5 (26/10): os decalques (manchas, sujeira, sangue, cartazes) assados no PC. O PS1 desenha sem z-buffer, pela ordem
/// de profundidade de cada triângulo: um plano de mancha colado na parede "pisca" (ora a parede, ora a mancha na frente).
/// Por isso o decalque não vira geometria própria: a parede embaixo dele é recortada e o pedaço de dentro ganha uma
/// textura pequena e nova, com a parede e a mancha já juntas (o console desenha como qualquer textura: sem custo de
/// mistura na GPU e sem risco de piscar). O custo é a VRAM da textura nova (0,5 a 4 KB).
/// <para>
/// O decalque é um objeto da cena (uma placa, <see cref="Scene.SceneObject.Decalque"/>) com a textura da mancha,
/// encostado (até <see cref="Encosto"/>) e paralelo à parede. Modos: recorte (a mancha por cima; o transparente mostra
/// a parede) e multiplicar (a parede vezes a cor da mancha / 255: o branco não muda, o escuro escurece).
/// </para>
/// </summary>
public static class Decalques
{
    /// <summary>Até quantos metros da parede o decalque pode ficar (ele fica 1 a 2 cm na frente, para o Studio mostrar).</summary>
    public const float Encosto = 0.06f;

    /// <summary>As texturas geradas: "z" e 3 números (z001...): o nome curto da biblioteca, no fim da ordem da VRAM.</summary>
    public const string Prefixo = "z";

    public static bool NomeGerado(string nome) => nome.Length == 4 && nome[0] == 'z' && nome[1..].All(char.IsAsciiDigit);

    /// <summary>O retângulo do decalque: o canto <see cref="O"/>, os eixos (unitários) e o tamanho, e a normal.</summary>
    public sealed record Retangulo(Vector3 O, Vector3 U, Vector3 V, Vector3 N, float Largura, float Altura)
    {
        public Vector2 Local(Vector3 p) => new(Vector3.Dot(p - O, U), Vector3.Dot(p - O, V));

        public Vector3 Ponto(float x, float y) => O + U * x + V * y;
    }

    /// <summary>
    /// O retângulo de uma placa (a malha do decalque, no mundo): o plano do maior triângulo, os eixos pela 1ª aresta e o
    /// retângulo que envolve todos os vértices nesse plano. null se a malha não tem área.
    /// </summary>
    public static Retangulo? DaPlaca(Scene.SceneMesh m)
    {
        Vector3 n = Vector3.Zero;
        int maior = -1;
        float area = 0;
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            var t = m.Triangles[i];
            Vector3 c = Vector3.Cross(m.Positions[t.I1] - m.Positions[t.I0], m.Positions[t.I2] - m.Positions[t.I0]);
            if (c.Length() > area) { area = c.Length(); n = c; maior = i; }
        }
        if (maior < 0 || area < 1e-8f) return null;
        n = Vector3.Normalize(n);
        var t0 = m.Triangles[maior];
        Vector3 p0 = m.Positions[t0.I0];
        // os eixos pela aresta do maior triângulo que dá o menor retângulo (a diagonal de um quadrado daria um maior)
        Retangulo? melhor = null;
        foreach (var (ia, ib) in new[] { (t0.I0, t0.I1), (t0.I1, t0.I2), (t0.I2, t0.I0) })
        {
            Vector3 u = m.Positions[ib] - m.Positions[ia];
            u -= n * Vector3.Dot(u, n);
            if (u.LengthSquared() < 1e-12f) continue;
            u = Vector3.Normalize(u);
            Vector3 v = Vector3.Cross(n, u);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (Vector3 p in m.Positions)
            {
                float x = Vector3.Dot(p - p0, u), y = Vector3.Dot(p - p0, v);
                x0 = MathF.Min(x0, x); y0 = MathF.Min(y0, y); x1 = MathF.Max(x1, x); y1 = MathF.Max(y1, y);
            }
            if (x1 - x0 < 0.01f || y1 - y0 < 0.01f) continue;
            var r = new Retangulo(p0 + u * x0 + v * y0, u, v, n, x1 - x0, y1 - y0);
            if (melhor == null || r.Largura * r.Altura < melhor.Largura * melhor.Altura - 1e-6f) melhor = r;
        }
        return melhor;
    }

    /// <summary>O triângulo (a, b, c) está na mesma parede do decalque: paralelo e a até <see cref="Encosto"/> do plano dele.</summary>
    public static bool NaParede(Retangulo r, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) return false;
        if (MathF.Abs(Vector3.Dot(Vector3.Normalize(n), r.N)) < 0.97f) return false;
        foreach (Vector3 p in (Vector3[])[a, b, c])
            if (MathF.Abs(Vector3.Dot(p - r.O, r.N)) > Encosto) return false;
        // e o triângulo encosta no retângulo (as caixas no plano se cruzam)
        Vector2 la = r.Local(a), lb = r.Local(b), lc = r.Local(c);
        Vector2 mn = Vector2.Min(la, Vector2.Min(lb, lc)), mx = Vector2.Max(la, Vector2.Max(lb, lc));
        return mx.X > 0 && mx.Y > 0 && mn.X < r.Largura && mn.Y < r.Altura;
    }

    /// <summary>Um ponto do recorte: a posição no mundo e o lugar no plano do decalque.</summary>
    private readonly record struct Pt(Vector3 P, Vector2 L);

    /// <summary>
    /// Recorta o triângulo pelo retângulo (os dois no mesmo plano): os polígonos convexos de fora (a parede continua) e o
    /// de dentro (a textura do decalque), em ordem de vértice igual à do triângulo (a mesma face para fora).
    /// </summary>
    public static (List<Vector3[]> Fora, Vector3[]? Dentro) Recortar(Retangulo r, Vector3 a, Vector3 b, Vector3 c)
    {
        var poly = new List<Pt> { new(a, r.Local(a)), new(b, r.Local(b)), new(c, r.Local(c)) };
        var fora = new List<Vector3[]>();
        // os 4 lados do retângulo: (eixo, valor, o lado de dentro é >= ou <=)
        (int Eixo, float Valor, bool Maior)[] lados = [(0, 0f, true), (0, r.Largura, false), (1, 0f, true), (1, r.Altura, false)];
        foreach (var (eixo, valor, maior) in lados)
        {
            var dentro = new List<Pt>();
            var lf = new List<Pt>();
            for (int i = 0; i < poly.Count; i++)
            {
                Pt p = poly[i], q = poly[(i + 1) % poly.Count];
                float dp = (eixo == 0 ? p.L.X : p.L.Y) - valor, dq = (eixo == 0 ? q.L.X : q.L.Y) - valor;
                if (!maior) { dp = -dp; dq = -dq; }
                if (dp >= 0) dentro.Add(p); else lf.Add(p);
                if ((dp >= 0) != (dq >= 0))
                {
                    float t = dp / (dp - dq);
                    var x = new Pt(Vector3.Lerp(p.P, q.P, t), Vector2.Lerp(p.L, q.L, t));
                    dentro.Add(x);
                    lf.Add(x);
                }
            }
            if (lf.Count >= 3 && Area(lf) > 1e-6f) fora.Add([.. lf.Select(x => x.P)]);
            poly = dentro;
            if (poly.Count < 3) break;
        }
        Vector3[]? d = poly.Count >= 3 && Area(poly) > 1e-6f ? [.. poly.Select(x => x.P)] : null;
        return (fora, d);
    }

    private static float Area(List<Pt> p)
    {
        float s = 0;
        for (int i = 0; i < p.Count; i++) s += p[i].L.X * p[(i + 1) % p.Count].L.Y - p[(i + 1) % p.Count].L.X * p[i].L.Y;
        return MathF.Abs(s) / 2;
    }

    /// <summary>Um pedaço de parede com textura (as posições no mundo, a UV em texels e os pixels da textura) ou liso (a cor).</summary>
    public sealed record Parede(Vector3 P0, Vector3 P1, Vector3 P2, Vector2 Uv0, Vector2 Uv1, Vector2 Uv2, int[] Argb, int W, int H);

    /// <summary>Quantos texels por metro: a densidade da parede (W / repetição), para a mancha não ficar mais nítida nem mais borrada.</summary>
    public static (int W, int H) Tamanho(Retangulo r, float texelsPorMetro)
    {
        static int Lado(float m, float d, int multiplo) => Math.Clamp((int)MathF.Ceiling(m * d / multiplo) * multiplo, 8, 64);
        return (Lado(r.Largura, texelsPorMetro, 4), Lado(r.Altura, texelsPorMetro, 1));
    }

    /// <summary>
    /// A textura do decalque: para cada texel, o ponto do retângulo, a parede embaixo dele (o pedaço que contém o ponto,
    /// a cor do texel da parede pela UV) e a mancha (o texel da imagem do decalque no mesmo lugar), juntos pelo modo.
    /// O texel sem parede embaixo fica transparente (não aparece: só o recorte de dentro da parede usa a textura).
    /// </summary>
    public static RgbaColor[] Compor(Retangulo r, IReadOnlyList<Parede> paredes, int[] mancha, int mw, int mh, byte modo, int w, int h)
    {
        var px = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float lx = (x + 0.5f) / w * r.Largura, ly = (y + 0.5f) / h * r.Altura;
                Vector3 q = r.Ponto(lx, ly);
                int? parede = null;
                foreach (Parede p in paredes)
                {
                    if (Baricentrica(q, p.P0, p.P1, p.P2, r.N) is not { } bc) continue;
                    Vector2 uv = p.Uv0 * bc.X + p.Uv1 * bc.Y + p.Uv2 * bc.Z;
                    int ux = Math.Clamp((int)MathF.Floor(uv.X + 0.5f), 0, p.W - 1), uy = Math.Clamp((int)MathF.Floor(uv.Y + 0.5f), 0, p.H - 1);
                    parede = p.Argb[uy * p.W + ux];
                    break;
                }
                if (parede is not { } pc || (uint)pc >> 24 == 0)
                {
                    px[y * w + x] = new RgbaColor(0, 0, 0, 0);
                    continue;
                }
                int m = mancha[Math.Clamp(y * mh / h, 0, mh - 1) * mw + Math.Clamp(x * mw / w, 0, mw - 1)];
                int pr = (pc >> 16) & 255, pg = (pc >> 8) & 255, pb = pc & 255;
                bool opaca = (uint)m >> 24 != 0;
                int mr = (m >> 16) & 255, mg = (m >> 8) & 255, mb = m & 255;
                px[y * w + x] = modo switch
                {
                    1 => opaca ? new RgbaColor((byte)mr, (byte)mg, (byte)mb) : new RgbaColor((byte)pr, (byte)pg, (byte)pb),
                    _ => opaca ? new RgbaColor((byte)(pr * mr / 255), (byte)(pg * mg / 255), (byte)(pb * mb / 255)) : new RgbaColor((byte)pr, (byte)pg, (byte)pb),
                };
            }
        }
        return px;
    }

    /// <summary>As coordenadas baricêntricas de q no triângulo (pelo plano de normal n), ou null se q está fora.</summary>
    public static Vector3? Baricentrica(Vector3 q, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
    {
        // projeta no plano do triângulo e mede as áreas
        Vector3 tn = Vector3.Cross(b - a, c - a);
        float d = Vector3.Dot(tn, tn);
        if (d < 1e-14f) return null;
        q -= tn * (Vector3.Dot(q - a, tn) / d);
        float u = Vector3.Dot(Vector3.Cross(c - b, q - b), tn) / d, v = Vector3.Dot(Vector3.Cross(a - c, q - c), tn) / d;
        float wv = 1 - u - v;
        const float eps = -1e-4f;
        return u >= eps && v >= eps && wv >= eps ? new Vector3(u, v, wv) : null;
    }

    /// <summary>A UV (texels) de um ponto p dentro do triângulo (a, b, c) de UV (ua, ub, uc).</summary>
    public static Vector2 UvEm(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
    {
        Vector3 tn = Vector3.Cross(b - a, c - a);
        float d = Vector3.Dot(tn, tn);
        if (d < 1e-14f) return ua;
        float u = Vector3.Dot(Vector3.Cross(c - b, p - b), tn) / d, v = Vector3.Dot(Vector3.Cross(a - c, p - c), tn) / d;
        return ua * u + ub * v + uc * (1 - u - v);
    }
}
