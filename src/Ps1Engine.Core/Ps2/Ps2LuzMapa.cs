using System.Numerics;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// F54: o lightmap de um objeto posto, assado no PC. Cada triângulo ganha um quadrado próprio na textura (o tamanho pela
/// área, ~<see cref="TexelMetros"/> m por texel), arrumado em prateleiras numa textura de 16 a <see cref="LadoMax"/>
/// texels; o triângulo ocupa a metade de baixo do quadrado e os texels de fora ficam com a cor da borda mais perto (para o
/// filtro bilinear não puxar o vizinho). Cada texel guarda a luz (a mesma conta do <see cref="Ps2LuzAssada.Luz"/>, em
/// luminância) em 128 = 1,0, até 255: no console ela vai no alfa e o 2º passe faz (Cd - 0) * As sobre o objeto já
/// desenhado, sem gravar o Z.
/// </summary>
public static class Ps2LuzMapa
{
    public const int LadoMin = 16, LadoMax = 128, CelMin = 4, CelMax = 32;
    public const float TexelMetros = 0.25f;

    /// <summary>O lightmap: o lado, os texels (lado x lado, linha a linha de cima para baixo) e o S/T de cada vértice (0..1).</summary>
    public sealed record Mapa(int Lado, byte[] Texels, float[] St);

    private static int Pot2(int v)
    {
        int p = 1;
        while (p < v) p <<= 1;
        return p;
    }

    /// <summary>
    /// As células de cada triângulo arrumadas em prateleiras (a maior primeiro) no menor lado que cabe. Null = não coube
    /// em <see cref="LadoMax"/>.
    /// </summary>
    private static (int Lado, (int X, int Y, int S)[] Cel)? Arrumar(int[] tam)
    {
        int[] ordem = [.. Enumerable.Range(0, tam.Length).OrderByDescending(i => tam[i]).ThenBy(i => i)];
        for (int lado = LadoMin; lado <= LadoMax; lado <<= 1)
        {
            var cel = new (int, int, int)[tam.Length];
            int x = 0, y = 0, alt = 0;
            bool coube = true;
            foreach (int i in ordem)
            {
                int s = tam[i];
                if (x + s > lado)
                {
                    x = 0;
                    y += alt;
                    alt = 0;
                }
                if (y + s > lado)
                {
                    coube = false;
                    break;
                }
                cel[i] = (x, y, s);
                x += s;
                alt = Math.Max(alt, s);
            }
            if (coube) return (lado, cel);
        }
        return null;
    }

    /// <summary>A luminância (a luz no alfa: o lightmap não tem cor).</summary>
    public static byte Valor(Vector3 luz)
    {
        float l = luz.X * 0.299f + luz.Y * 0.587f + luz.Z * 0.114f;
        return (byte)Math.Clamp((int)MathF.Round(MathF.Min(l, Ps2LuzAssada.Teto) * 128f), 0, 255);
    }

    /// <summary>O ponto do triângulo (a, b, c no mundo) no S/T local (u, v) da metade de baixo da célula, preso ao triângulo.</summary>
    private static Vector3 NoTriangulo(Vector3 a, Vector3 b, Vector3 c, float u, float v)
    {
        u = Math.Clamp(u, 0f, 1f);
        v = Math.Clamp(v, 0f, 1f);
        if (u + v > 1f)
        {
            float k = u + v;
            u /= k;
            v /= k;
        }
        return a + (b - a) * u + (c - a) * v;
    }

    /// <summary>
    /// O lightmap do objeto com os vértices no mundo <paramref name="w"/> (3 por triângulo), as lâmpadas, a ambiente e as
    /// caixas (sem a <paramref name="propria"/>). Null = sem triângulos ou não coube nem com as células mínimas.
    /// </summary>
    public static Mapa? Assar(IReadOnlyList<Vector3> w, IReadOnlyList<LampadaPs2> lampadas, Vector3 ambiente,
                              IReadOnlyList<(Vector3 Min, Vector3 Max)> caixas, int propria, float texelMetros = TexelMetros)
    {
        int tris = w.Count / 3;
        if (tris == 0) return null;
        var tam = new int[tris];
        (int Lado, (int X, int Y, int S)[] Cel)? arr = null;
        for (float texel = texelMetros; arr == null && texel < 64f; texel *= 2f)
        {
            for (int t = 0; t < tris; t++)
            {
                Vector3 a = w[t * 3], b = w[t * 3 + 1], c = w[t * 3 + 2];
                float lado = MathF.Sqrt(2f * Vector3.Cross(b - a, c - a).Length() * 0.5f) / texel;
                tam[t] = Math.Clamp(Pot2((int)MathF.Ceiling(lado) + 2), CelMin, CelMax);
            }
            arr = Arrumar(tam);
            if (arr == null && tam.All(s => s == CelMin)) break;
        }
        if (arr == null) return null;
        int L = arr.Value.Lado;
        var texels = new byte[L * L];
        var st = new float[tris * 3 * 2];
        for (int t = 0; t < tris; t++)
        {
            Vector3 a = w[t * 3], b = w[t * 3 + 1], c = w[t * 3 + 2];
            Vector3 n = Vector3.Cross(b - a, c - a);
            n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
            var (x0, y0, s) = arr.Value.Cel[t];
            // os cantos com 1 texel de folga dentro da célula: a em (1, 1), b em (s-1, 1), c em (1, s-1)
            float d = s - 2;
            float[] cu = [x0 + 1, x0 + s - 1, x0 + 1], cv = [y0 + 1, y0 + 1, y0 + s - 1];
            for (int k = 0; k < 3; k++)
            {
                st[(t * 3 + k) * 2] = cu[k] / L;
                st[(t * 3 + k) * 2 + 1] = cv[k] / L;
            }
            for (int y = y0; y < y0 + s; y++)
                for (int x = x0; x < x0 + s; x++)
                {
                    float u = (x + 0.5f - (x0 + 1)) / d, v = (y + 0.5f - (y0 + 1)) / d;
                    Vector3 p = NoTriangulo(a, b, c, u, v);
                    texels[y * L + x] = Valor(Ps2LuzAssada.Luz(p, n, lampadas, ambiente, caixas, propria));
                }
        }
        return new Mapa(L, texels, st);
    }
}
