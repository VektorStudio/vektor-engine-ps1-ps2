using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Textures;

/// <summary>Onde o raio bateu: a face, a UV no ponto (pela posição dentro do triângulo) e a distância.</summary>
public readonly record struct UvHit(int Face, Vector2 Uv, float Distance);

/// <summary>
/// A pintura de textura na malha (item 4 das ferramentas estilo Blender, 04/11/2026): o raio do mouse acha a face e a
/// UV no ponto, a UV vira o texel, e o pincel pinta um disco de texels com um índice da paleta (a textura continua de 4
/// ou 8 bits, como o PS1 leva). O balde e o conta-gotas são os do <see cref="PixelArt"/>.
/// </summary>
public static class PinturaNaMalha
{
    /// <summary>
    /// A face mais perto que o raio (no mundo) acerta e a UV no ponto. A face mais perto sem UV tapa as de trás (devolve
    /// null): não se pinta através da malha.
    /// </summary>
    public static UvHit? Hit(SceneMesh m, Matrix4x4 world, Vector3 origin, Vector3 direction)
    {
        float melhor = float.MaxValue;
        UvHit? r = null;
        for (int f = 0; f < m.Triangles.Count; f++)
        {
            MeshTriangle t = m.Triangles[f];
            Vector3 a = Vector3.Transform(m.Positions[t.I0], world), b = Vector3.Transform(m.Positions[t.I1], world), c = Vector3.Transform(m.Positions[t.I2], world);
            if (Raio(origin, direction, a, b, c) is not { } h || h.T >= melhor) continue;
            melhor = h.T;
            r = t.Uv is { } uv ? new UvHit(f, uv.A * (1 - h.U - h.V) + uv.B * h.U + uv.C * h.V, h.T) : null;
        }
        return r;
    }

    /// <summary>Möller–Trumbore com as coordenadas do ponto no triângulo (u para B, v para C), dos dois lados.</summary>
    public static (float T, float U, float V)? Raio(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-12f) return null;
        float inv = 1f / det;
        Vector3 tv = o - a;
        float u = Vector3.Dot(tv, p) * inv;
        if (u < 0 || u > 1) return null;
        Vector3 q = Vector3.Cross(tv, e1);
        float v = Vector3.Dot(d, q) * inv;
        if (v < 0 || u + v > 1) return null;
        float t = Vector3.Dot(e2, q) * inv;
        return t > 1e-6f ? (t, u, v) : null;
    }

    /// <summary>O texel da UV numa textura w×h (o mesmo arredondamento do byte do PS1, dentro da textura).</summary>
    public static (int X, int Y) Texel(Vector2 uv, int w, int h) =>
        (Math.Clamp((int)MathF.Floor(uv.X * w), 0, w - 1), Math.Clamp((int)MathF.Floor(uv.Y * h), 0, h - 1));

    /// <summary>Um disco de raio <paramref name="raio"/> texels (0 = um texel só) na cor da paleta. Devolve quantos mudaram.</summary>
    public static int Pincel(PixelArt arte, int x, int y, int raio, int cor)
    {
        int n = 0;
        for (int dy = -raio; dy <= raio; dy++)
        {
            for (int dx = -raio; dx <= raio; dx++)
            {
                if (dx * dx + dy * dy <= raio * raio + raio && arte.Set(x + dx, y + dy, cor)) n++;
            }
        }
        return n;
    }

    /// <summary>O traço de um texel a outro: o disco em cada texel da linha (Bresenham). Devolve quantos mudaram.</summary>
    public static int Traco(PixelArt arte, int x0, int y0, int x1, int y1, int raio, int cor)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy, n = 0;
        while (true)
        {
            n += Pincel(arte, x0, y0, raio, cor);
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

    /// <summary>
    /// A imagem para gravar sem perder cor: os pixels que a pintura mudou (o índice é outro que o de antes) saem com a cor
    /// da paleta; os outros ficam com a cor original (no PS2, a textura de 32 bits não cai para os 15 bits da paleta).
    /// </summary>
    public static RgbaColor[] Mesclar(PixelArt antes, PixelArt depois, IReadOnlyList<RgbaColor> original)
    {
        if (antes.Width != depois.Width || antes.Height != depois.Height || original.Count != depois.Pixels.Length)
            throw new ArgumentException("as imagens têm de ter o mesmo tamanho");
        RgbaColor[] novas = depois.ToRgba();
        var r = new RgbaColor[novas.Length];
        for (int i = 0; i < r.Length; i++)
        {
            bool mudou = antes.Pixels[i] != depois.Pixels[i] || antes.Palette[antes.Pixels[i]] != depois.Palette[depois.Pixels[i]];
            r[i] = mudou ? novas[i] : original[i];
        }
        return r;
    }
}
