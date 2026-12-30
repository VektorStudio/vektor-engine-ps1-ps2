using System.Numerics;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>O resultado do atlas: a malha com o UV de cada triângulo (a cor branca: a textura manda), a textura pintada e as ilhas.</summary>
public sealed record AtlasResultado(SceneMesh Malha, byte[] Png, int Lado, int Ilhas, float Aproveitamento);

/// <summary>
/// O UV e a textura dos modelos da IA (item 49g), com código próprio (sem pacote novo): a malha é aberta em ilhas planas
/// (os triângulos vizinhos virados para a mesma das 6 direções, projetados no plano dela, sem esticar), as ilhas são
/// arrumadas num atlas quadrado com a mesma densidade de pixels em todas (prateleiras, 2 pixels de folga) e a textura é
/// pintada com as cores do próprio modelo (as cores por vértice do TripoSR, interpoladas dentro de cada triângulo) e,
/// por cima, o detalhe do material (a <c>textura_original.png</c>, pela projeção em caixa de 1 m) na força escolhida.
/// Depois as bordas das ilhas são esticadas para fora (a costura não aparece no filtro nem no LOD).
/// </summary>
public static class AtlasUv
{
    public const int Folga = 2;

    private static int Direcao(Vector3 n)
    {
        Vector3 a = Vector3.Abs(n);
        return a.X >= a.Y && a.X >= a.Z ? (n.X >= 0 ? 0 : 1) : a.Y >= a.Z ? (n.Y >= 0 ? 2 : 3) : (n.Z >= 0 ? 4 : 5);
    }

    /// <summary>O ponto no plano da direção (os 2 eixos que não são o da normal).</summary>
    private static Vector2 Plano(Vector3 p, int dir) => dir switch
    {
        0 => new Vector2(-p.Z, p.Y),
        1 => new Vector2(p.Z, p.Y),
        2 => new Vector2(p.X, -p.Z),
        3 => new Vector2(p.X, p.Z),
        4 => new Vector2(p.X, p.Y),
        _ => new Vector2(-p.X, p.Y),
    };

    /// <summary>
    /// Abre a malha e pinta a textura. <paramref name="coresVertice"/>: a cor de cada vértice (0..1; null = a cor de
    /// cada triângulo); <paramref name="material"/>: a imagem do material (ou null); <paramref name="detalhe"/>: de 0
    /// (só as cores do modelo) a 1 (só o material).
    /// </summary>
    public static AtlasResultado Fazer(SceneMesh m, IReadOnlyList<Vector3>? coresVertice, byte[]? material, int lado = 128, float detalhe = 0.35f)
    {
        if (m.Triangles.Count == 0) throw new InvalidDataException("a malha está vazia");
        if (lado is < 16 or > 512 || (lado & (lado - 1)) != 0) throw new ArgumentException("o lado da textura é uma potência de 2 de 16 a 512");
        int nt = m.Triangles.Count;
        var dir = new int[nt];
        var normal = new Vector3[nt];
        for (int t = 0; t < nt; t++)
        {
            MeshTriangle tr = m.Triangles[t];
            Vector3 n = Vector3.Cross(m.Positions[tr.I1] - m.Positions[tr.I0], m.Positions[tr.I2] - m.Positions[tr.I0]);
            normal[t] = n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.UnitY;
            dir[t] = Direcao(normal[t]);
        }
        // as ilhas: os triângulos ligados por um vértice (na mesma posição) e virados para a mesma direção
        var porPonto = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) Chave(Vector3 p) => ((int)MathF.Round(p.X * 10000), (int)MathF.Round(p.Y * 10000), (int)MathF.Round(p.Z * 10000));
        for (int t = 0; t < nt; t++)
        {
            MeshTriangle tr = m.Triangles[t];
            foreach (int v in new[] { tr.I0, tr.I1, tr.I2 })
            {
                var k = Chave(m.Positions[v]);
                if (!porPonto.TryGetValue(k, out var l)) porPonto[k] = l = [];
                l.Add(t);
            }
        }
        var ilha = Enumerable.Repeat(-1, nt).ToArray();
        var ilhas = new List<List<int>>();
        for (int t = 0; t < nt; t++)
        {
            if (ilha[t] >= 0) continue;
            var lista = new List<int>();
            var pilha = new Stack<int>();
            pilha.Push(t);
            ilha[t] = ilhas.Count;
            while (pilha.Count > 0)
            {
                int a = pilha.Pop();
                lista.Add(a);
                MeshTriangle tr = m.Triangles[a];
                foreach (int v in new[] { tr.I0, tr.I1, tr.I2 })
                    foreach (int b in porPonto[Chave(m.Positions[v])])
                        if (ilha[b] < 0 && dir[b] == dir[a])
                        {
                            ilha[b] = ilhas.Count;
                            pilha.Push(b);
                        }
            }
            ilhas.Add(lista);
        }
        // o retângulo de cada ilha no plano dela (metros)
        int ni = ilhas.Count;
        var min = new Vector2[ni];
        var tam = new Vector2[ni];
        for (int i = 0; i < ni; i++)
        {
            Vector2 a = new(float.MaxValue), b = new(float.MinValue);
            int d = dir[ilhas[i][0]];
            foreach (int t in ilhas[i])
            {
                MeshTriangle tr = m.Triangles[t];
                foreach (int v in new[] { tr.I0, tr.I1, tr.I2 })
                {
                    Vector2 q = Plano(m.Positions[v], d);
                    a = Vector2.Min(a, q);
                    b = Vector2.Max(b, q);
                }
            }
            min[i] = a;
            tam[i] = Vector2.Max(b - a, new Vector2(1e-4f));
        }
        // a escala (pixels por metro) a maior que cabe: prateleiras das ilhas mais altas para as mais baixas
        var ordem = Enumerable.Range(0, ni).OrderByDescending(i => tam[i].Y).ThenByDescending(i => tam[i].X).ToArray();
        var pos = new Vector2[ni];
        bool Cabe(float s)
        {
            float x = Folga, y = Folga, alturaPrateleira = 0;
            foreach (int i in ordem)
            {
                float w = MathF.Ceiling(tam[i].X * s), h = MathF.Ceiling(tam[i].Y * s);
                if (w + 2 * Folga > lado || h + 2 * Folga > lado) return false;
                if (x + w + Folga > lado)
                {
                    x = Folga;
                    y += alturaPrateleira + 2 * Folga;
                    alturaPrateleira = 0;
                }
                if (y + h + Folga > lado) return false;
                pos[i] = new Vector2(x, y);
                x += w + 2 * Folga;
                alturaPrateleira = MathF.Max(alturaPrateleira, h);
            }
            return true;
        }
        float lo = 0.01f, hi = lado / MathF.Max(1e-4f, tam.Max(t => MathF.Max(t.X, t.Y)));
        for (int k = 0; k < 40; k++)
        {
            float meio = (lo + hi) / 2;
            if (Cabe(meio)) lo = meio;
            else hi = meio;
        }
        if (!Cabe(lo)) throw new InvalidDataException($"a malha tem ilhas demais ({ni}) para uma textura de {lado}x{lado}");
        float esc = lo;
        // o UV de cada triângulo e a malha nova (a cor branca: a textura leva a cor)
        var r = new SceneMesh { Name = m.Name };
        r.Positions.AddRange(m.Positions);
        var uvs = new Vector2[nt][];
        for (int t = 0; t < nt; t++)
        {
            MeshTriangle tr = m.Triangles[t];
            int i = ilha[t], d = dir[t];
            Vector2 U(int v) => (pos[i] + (Plano(m.Positions[v], d) - min[i]) * esc) / lado;
            uvs[t] = [U(tr.I0), U(tr.I1), U(tr.I2)];
            r.Triangles.Add(new MeshTriangle(tr.I0, tr.I1, tr.I2, 255, 255, 255) { Uv = new TriangleUv(uvs[t][0], uvs[t][1], uvs[t][2]) });
        }
        // a pintura: cada triângulo no espaço da textura, com a cor interpolada e o detalhe do material
        using SKBitmap? mat = material != null ? SKBitmap.Decode(material) : null;
        var px = new Vector3[lado * lado];
        var cheio = new bool[lado * lado];
        long usados = 0;
        for (int t = 0; t < nt; t++)
        {
            MeshTriangle tr = m.Triangles[t];
            int[] vi = [tr.I0, tr.I1, tr.I2];
            Vector3 corFace = new Vector3(tr.R, tr.G, tr.B) / 255f;
            Vector3[] cv = [.. vi.Select(v => coresVertice != null && v < coresVertice.Count ? coresVertice[v] : corFace)];
            Vector2[] p = [.. uvs[t].Select(u => u * lado)];
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(p[0].X, MathF.Min(p[1].X, p[2].X)))), x1 = Math.Min(lado - 1, (int)MathF.Ceiling(MathF.Max(p[0].X, MathF.Max(p[1].X, p[2].X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(p[0].Y, MathF.Min(p[1].Y, p[2].Y)))), y1 = Math.Min(lado - 1, (int)MathF.Ceiling(MathF.Max(p[0].Y, MathF.Max(p[1].Y, p[2].Y))));
            float area = (p[1].X - p[0].X) * (p[2].Y - p[0].Y) - (p[2].X - p[0].X) * (p[1].Y - p[0].Y);
            if (MathF.Abs(area) < 1e-9f) continue;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var c = new Vector2(x + 0.5f, y + 0.5f);
                    float w0 = ((p[1].X - c.X) * (p[2].Y - c.Y) - (p[2].X - c.X) * (p[1].Y - c.Y)) / area;
                    float w1 = ((p[2].X - c.X) * (p[0].Y - c.Y) - (p[0].X - c.X) * (p[2].Y - c.Y)) / area;
                    float w2 = 1 - w0 - w1;
                    if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue; // (um pouco além da aresta: sem buraco entre triângulos)
                    Vector3 cor = cv[0] * w0 + cv[1] * w1 + cv[2] * w2;
                    if (mat != null && detalhe > 0)
                    {
                        // o detalhe do material: a luminância da textura pela projeção em caixa de 1 m no ponto da superfície
                        Vector3 sp = m.Positions[vi[0]] * w0 + m.Positions[vi[1]] * w1 + m.Positions[vi[2]] * w2;
                        Vector2 st = Textures.TextureMapping.BoxSt(sp, normal[t], 1f);
                        int mx = (int)(((st.X % 1f) + 1f) % 1f * mat.Width) % mat.Width, my = (int)(((st.Y % 1f) + 1f) % 1f * mat.Height) % mat.Height;
                        SKColor mc = mat.GetPixel(mx, my);
                        float lum = (0.299f * mc.Red + 0.587f * mc.Green + 0.114f * mc.Blue) / 255f;
                        cor *= 1 - detalhe + detalhe * lum * 2f; // a média 0,5 não muda a cor
                    }
                    int k = y * lado + x;
                    if (!cheio[k]) usados++;
                    px[k] = Vector3.Clamp(cor, Vector3.Zero, Vector3.One);
                    cheio[k] = true;
                }
        }
        // as bordas esticadas para fora (a folga das ilhas): cada vazio vizinho de um cheio pega a cor dele
        for (int passo = 0; passo < Folga + 1; passo++)
        {
            var novo = (bool[])cheio.Clone();
            for (int y = 0; y < lado; y++)
                for (int x = 0; x < lado; x++)
                {
                    int k = y * lado + x;
                    if (cheio[k]) continue;
                    for (int d = 0; d < 4 && !novo[k]; d++)
                    {
                        int xx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), yy = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (xx < 0 || yy < 0 || xx >= lado || yy >= lado || !cheio[yy * lado + xx]) continue;
                        px[k] = px[yy * lado + xx];
                        novo[k] = true;
                    }
                }
            cheio = novo;
        }
        using var bmp = new SKBitmap(lado, lado, SKColorType.Rgba8888, SKAlphaType.Opaque);
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++)
            {
                Vector3 c = px[y * lado + x] * 255f;
                bmp.SetPixel(x, y, new SKColor((byte)c.X, (byte)c.Y, (byte)c.Z));
            }
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return new AtlasResultado(r, png.ToArray(), lado, ni, (float)usados / (lado * lado));
    }

    /// <summary>As cores por vértice de um OBJ (v x y z r g b; 0..1), na ordem dos vértices; null se não tem.</summary>
    public static List<Vector3>? CoresDoObj(string arquivo)
    {
        var r = new List<Vector3>();
        bool tem = false;
        foreach (string linha in File.ReadLines(arquivo))
        {
            string[] t = linha.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length < 4 || t[0] != "v") continue;
            if (t.Length >= 7)
            {
                r.Add(new Vector3(float.Parse(t[4], System.Globalization.CultureInfo.InvariantCulture), float.Parse(t[5], System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(t[6], System.Globalization.CultureInfo.InvariantCulture)));
                tem = true;
            }
            else r.Add(new Vector3(0.7f));
        }
        return tem ? r : null;
    }
}
