using System.Numerics;

namespace Ps1Engine.Core.Textures;

/// <summary>Triângulo com textura: posições, cor da face (luz no PS1: 128 = cor original) e UV em texels (0..largura−1).</summary>
public readonly record struct TexturedTriangle(Vector3 P0, Vector3 P1, Vector3 P2, Vector2 Uv0, Vector2 Uv1, Vector2 Uv2);

/// <summary>
/// Coordenadas de textura (UV) automáticas por projeção em caixa: cada face usa o plano do eixo mais próximo da sua
/// normal (parede ao longo de X: X e Y; parede ao longo de Z: Z e Y; chão: X e Z) e a textura se repete a cada
/// <see cref="ObjectTexture.TileMeters"/> metros.
/// <para>O PS1 não repete a textura dentro de um triângulo (o UV de cada vértice é um byte dentro da página). Então cada
/// triângulo é <b>cortado nas linhas de cada repetição</b> e cada pedaço usa a textura uma vez, com UV de 0 a
/// largura−1. Isso também deixa os pedaços pequenos, o que limita a deformação da textura afim do PS1.</para>
/// </summary>
public static class TextureMapping
{
    /// <summary>Limite de pedaços por triângulo (uma face enorme com repetição muito pequena).</summary>
    public const int MaxPiecesPerTriangle = 4096;

    private readonly record struct V(Vector3 P, Vector2 St);

    /// <summary>Coordenadas da projeção em caixa (em repetições) de um ponto, pelo eixo dominante da normal.</summary>
    public static Vector2 BoxSt(Vector3 p, Vector3 normal, float tile)
    {
        Vector3 a = Vector3.Abs(normal);
        // Y para baixo no PS1: t = y faz o alto da textura ficar em cima na parede
        Vector2 st = a.X >= a.Y && a.X >= a.Z ? new Vector2(normal.X > 0 ? -p.Z : p.Z, p.Y)
            : a.Z >= a.Y ? new Vector2(normal.Z > 0 ? p.X : -p.X, p.Y)
            : new Vector2(p.X, p.Z);
        return st / tile;
    }

    /// <summary>
    /// Corta o triângulo (posições em metros, no espaço onde a textura é medida) nas linhas de repetição e devolve os
    /// pedaços com UV em texels de uma textura <paramref name="w"/>×<paramref name="h"/>.
    /// </summary>
    public static List<TexturedTriangle> Map(Vector3 p0, Vector3 p1, Vector3 p2, float tileMeters, int w, int h) =>
        MapPolygon([p0, p1, p2], tileMeters, w, h);

    /// <summary>
    /// Igual a <see cref="Map(Vector3, Vector3, Vector3, float, int, int)"/> para um polígono convexo e plano (ex.: a face
    /// retangular de uma caixa, que são 2 triângulos): cortado inteiro, cada repetição vira só 2 triângulos.
    /// </summary>
    public static List<TexturedTriangle> MapPolygon(IReadOnlyList<Vector3> pts, float tileMeters, int w, int h) =>
        MapPolygon(pts, tileMeters, w, h, null);

    /// <summary>
    /// Igual; com <paramref name="faixa"/> (B4, a faixa de acabamento: as linhas Y0..Y1 da textura), a textura repete só
    /// ao longo da face (a cada <paramref name="tileMeters"/>) e, na altura, a faixa estica pela face inteira (o rodapé,
    /// o batente e a moldura têm a altura do objeto, não da repetição).
    /// </summary>
    public static List<TexturedTriangle> MapPolygon(IReadOnlyList<Vector3> pts, float tileMeters, int w, int h, (int Y0, int Y1)? faixa)
    {
        var result = new List<TexturedTriangle>();
        if (pts.Count < 3) return result;
        Vector3 n = Vector3.Zero;
        for (int i = 1; i + 1 < pts.Count; i++) n += Vector3.Cross(pts[i] - pts[0], pts[i + 1] - pts[0]);
        if (n.LengthSquared() < 1e-14f) return result;
        n = Vector3.Normalize(n);
        float tile = Math.Clamp(tileMeters, ObjectTexture.MinTile, ObjectTexture.MaxTile);
        var polys = new List<List<V>> { pts.Select(p => new V(p, BoxSt(p, n, tile))).ToList() };
        if (faixa != null)
        {
            // a faixa corre ao longo do lado mais comprido da face: o batente em pé (o montante) corre na vertical, o
            // rodapé e a verga na horizontal
            float ex = polys[0].Max(v => v.St.X) - polys[0].Min(v => v.St.X), ey = polys[0].Max(v => v.St.Y) - polys[0].Min(v => v.St.Y);
            if (ey > ex) polys[0] = polys[0].Select(v => v with { St = new Vector2(v.St.Y, v.St.X) }).ToList();
            // na altura (o 2º eixo), a face inteira vira uma repetição só: de 0 a quase 1, sem corte
            float lo = polys[0].Min(v => v.St.Y), hi = polys[0].Max(v => v.St.Y), alto = MathF.Max(1e-6f, hi - lo);
            polys[0] = polys[0].Select(v => v with { St = new Vector2(v.St.X, (v.St.Y - lo) / alto * 0.9999f) }).ToList();
        }
        for (int axis = 0; axis < 2; axis++)
        {
            var next = new List<List<V>>();
            foreach (List<V> poly in polys)
            {
                float lo = poly.Min(v => axis == 0 ? v.St.X : v.St.Y), hi = poly.Max(v => axis == 0 ? v.St.X : v.St.Y);
                List<V> rest = poly;
                for (float k = MathF.Floor(lo) + 1; k < hi - 1e-5f; k++)
                {
                    var (below, above) = Split(rest, axis, k);
                    if (below.Count >= 3) next.Add(below);
                    rest = above;
                    if (next.Count > MaxPiecesPerTriangle) throw new ArgumentException("Repetição pequena demais para o tamanho da face: aumente 'repetir a cada'.");
                }
                if (rest.Count >= 3) next.Add(rest);
            }
            polys = next;
        }
        foreach (List<V> poly in polys)
        {
            // a repetição do pedaço (o centro): UV local de 0 a 1 dentro dela
            Vector2 c = Vector2.Zero;
            foreach (V v in poly) c += v.St;
            c /= poly.Count;
            var cell = new Vector2(MathF.Floor(c.X), MathF.Floor(c.Y));
            Vector2 Uv(V v)
            {
                Vector2 l = Vector2.Clamp(v.St - cell, Vector2.Zero, Vector2.One);
                return faixa is { } fx
                    ? new Vector2(l.X * (w - 1), fx.Y0 + l.Y * (fx.Y1 - fx.Y0 - 1))
                    : new Vector2(l.X * (w - 1), l.Y * (h - 1));
            }
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                result.Add(new TexturedTriangle(poly[0].P, poly[i].P, poly[i + 1].P, Uv(poly[0]), Uv(poly[i]), Uv(poly[i + 1])));
            }
        }
        return result;
    }

    /// <summary>Divide o polígono convexo na reta st[axis] = k: (o lado de baixo, o lado de cima). Mantém a ordem dos vértices.</summary>
    private static (List<V> Below, List<V> Above) Split(List<V> poly, int axis, float k)
    {
        var below = new List<V>();
        var above = new List<V>();
        for (int i = 0; i < poly.Count; i++)
        {
            V a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = (axis == 0 ? a.St.X : a.St.Y) - k, db = (axis == 0 ? b.St.X : b.St.Y) - k;
            if (da <= 0) below.Add(a);
            if (da >= 0) above.Add(a);
            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                float t = da / (da - db);
                var m = new V(Vector3.Lerp(a.P, b.P, t), Vector2.Lerp(a.St, b.St, t));
                below.Add(m);
                above.Add(m);
            }
        }
        return (below, above);
    }
}
