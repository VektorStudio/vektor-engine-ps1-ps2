using System.Numerics;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>Uma parede da planta: o retângulo no chão em metros (x, z, largura, profundidade).</summary>
public sealed record Parede(float X, float Z, float L, float P);

/// <summary>
/// A planta baixa → 3D (item 38, a seção 2 da aba Modelagem 3D), com um algoritmo próprio e sem IA: a imagem da planta
/// (as paredes escuras num fundo claro) é binarizada pelo brilho, os pixels de parede são juntados em retângulos (o maior
/// retângulo a partir de cada pixel livre, de cima para baixo e da esquerda para a direita) e cada retângulo vira uma
/// caixa na altura pedida. As portas e as janelas são os vãos que a planta já deixa nas paredes; o piso é opcional. A
/// saída é uma malha do Studio (Y para baixo, os pés em 0) que o Ps2Importar aceita.
/// </summary>
public static class Planta
{
    /// <summary>As paredes de uma imagem (os pixels mais escuros que <paramref name="limiar"/> de 0 a 255), em metros.</summary>
    public static List<Parede> Paredes(SKBitmap img, float metrosPorPixel, int limiar = 128)
    {
        int w = img.Width, h = img.Height;
        var parede = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SKColor c = img.GetPixel(x, y);
                int lum = (c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000;
                parede[y * w + x] = c.Alpha > 127 && lum < limiar;
            }
        var usado = new bool[w * h];
        var r = new List<Parede>();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!parede[y * w + x] || usado[y * w + x]) continue;
                // a largura: até o fim da linha de parede; a altura: enquanto a linha inteira de baixo também for parede
                int x1 = x;
                while (x1 + 1 < w && parede[y * w + x1 + 1] && !usado[y * w + x1 + 1]) x1++;
                int y1 = y;
                while (y1 + 1 < h)
                {
                    bool cheia = true;
                    for (int k = x; k <= x1 && cheia; k++) cheia = parede[(y1 + 1) * w + k] && !usado[(y1 + 1) * w + k];
                    if (!cheia) break;
                    y1++;
                }
                for (int yy = y; yy <= y1; yy++)
                    for (int xx = x; xx <= x1; xx++) usado[yy * w + xx] = true;
                r.Add(new Parede(x * metrosPorPixel, y * metrosPorPixel, (x1 - x + 1) * metrosPorPixel, (y1 - y + 1) * metrosPorPixel));
            }
        return r;
    }

    /// <summary>Uma caixa de (x0, z0) a (x1, z1), da altura 0 até <paramref name="altura"/> (Y para baixo: de 0 a -altura).</summary>
    public static void Caixa(SceneMesh m, float x0, float z0, float x1, float z1, float altura, byte r, byte g, byte b)
    {
        int i = m.Positions.Count;
        float y0 = 0, y1 = -altura;
        Vector3[] v =
        [
            new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1),
            new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1),
        ];
        m.Positions.AddRange(v);
        // as 5 faces que aparecem (os lados e o topo; o fundo fica no chão), viradas para fora no sistema do Studio
        int[][] f = [[0, 4, 5, 1], [1, 5, 6, 2], [2, 6, 7, 3], [3, 7, 4, 0], [4, 7, 6, 5]];
        foreach (int[] q in f)
        {
            m.Triangles.Add(new MeshTriangle(i + q[0], i + q[1], i + q[2], r, g, b));
            m.Triangles.Add(new MeshTriangle(i + q[0], i + q[2], i + q[3], r, g, b));
        }
    }

    /// <summary>
    /// As caixas de colisão das paredes (DT-112), no espaço do modelo do PS2: centradas como a <see cref="Malha"/>, com o Y
    /// para cima de 0 até a altura (x0, y0, z0, x1, y1, z1). Vão para o colisao.json (<see cref="Ps2Colisao"/>).
    /// </summary>
    public static List<float[]> Caixas(IReadOnlyList<Parede> paredes, float altura)
    {
        if (paredes.Count == 0) return [];
        float minX = paredes.Min(p => p.X), minZ = paredes.Min(p => p.Z), maxX = paredes.Max(p => p.X + p.L), maxZ = paredes.Max(p => p.Z + p.P);
        float cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2;
        return [.. paredes.Select(p => new[] { p.X - cx, 0f, p.Z - cz, p.X + p.L - cx, altura, p.Z + p.P - cz })];
    }

    /// <summary>A malha das paredes (centrada na origem), com o piso se pedido.</summary>
    public static SceneMesh Malha(IReadOnlyList<Parede> paredes, float altura, bool piso, string nome = "planta")
    {
        var m = new SceneMesh { Name = nome };
        if (paredes.Count == 0) return m;
        float minX = paredes.Min(p => p.X), minZ = paredes.Min(p => p.Z), maxX = paredes.Max(p => p.X + p.L), maxZ = paredes.Max(p => p.Z + p.P);
        float cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2;
        foreach (Parede p in paredes) Caixa(m, p.X - cx, p.Z - cz, p.X + p.L - cx, p.Z + p.P - cz, altura, 200, 196, 186);
        if (piso)
        {
            int i = m.Positions.Count;
            m.Positions.AddRange([new(minX - cx, 0, minZ - cz), new(maxX - cx, 0, minZ - cz), new(maxX - cx, 0, maxZ - cz), new(minX - cx, 0, maxZ - cz)]);
            m.Triangles.Add(new MeshTriangle(i, i + 1, i + 2, 110, 100, 90));
            m.Triangles.Add(new MeshTriangle(i, i + 2, i + 3, 110, 100, 90));
        }
        return m;
    }
}
