using System.Numerics;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Producao;

/// <summary>
/// Item 60b: a foto da pessoa vira o objeto sem IA de modelagem (o rascunho). A foto fica quadrada (512×512, a margem na
/// cor do fundo), o fundo sai (a transparência da foto ou, sem ela, a cor da borda), e a silhueta que sobra é
/// <b>inflada</b> pela distância à borda (o formato de travesseiro: alta no meio, fina na beira), com a frente e o verso
/// costurados na borda. A foto vai projetada de frente como textura (a mesma no verso). Não adivinha a profundidade de
/// verdade: um objeto redondo de frente sai bem, um objeto de lado ou com buracos sai achatado; para a forma real, a IA
/// de modelagem (TripoSR, Stable Fast 3D, Hunyuan3D) faz o mesmo a partir da mesma foto.
/// </summary>
public static class IaSilhueta
{
    /// <summary>O lado da foto normalizada (o mesmo das imagens geradas pela IA).</summary>
    public const int Lado = 512;

    /// <summary>A grade da silhueta: 48×48 células sobre a foto (até ~9 mil triângulos antes da redução).</summary>
    public const int Grade = 48;

    /// <summary>A espessura no meio, em fração da largura da silhueta (o travesseiro).</summary>
    public const float Espessura = 0.35f;

    /// <summary>
    /// A foto da pessoa em PNG quadrado de <see cref="Lado"/>: a foto inteira, centrada, com a margem na cor do fundo (ou
    /// transparente, se a foto tem transparência). Assim o recorte quadrado das Imagens (<see cref="IaPosProcesso.Amostrar"/>)
    /// pega a foto toda, e a UV da silhueta casa com a textura.
    /// </summary>
    public static byte[] FotoQuadrada(byte[] foto)
    {
        using SKBitmap src = SKBitmap.Decode(foto) ?? throw new IaException("A foto não abre (use PNG, JPG ou BMP).");
        if (src.Width < 16 || src.Height < 16) throw new IaException("A foto é pequena demais (menos de 16 pixels de lado).");
        bool alfa = TemTransparencia(src);
        SKColor fundo = alfa ? SKColors.Transparent : CorDaBorda(src);
        using var dst = new SKBitmap(new SKImageInfo(Lado, Lado, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var cv = new SKCanvas(dst))
        {
            cv.Clear(fundo);
            float k = (float)Lado / Math.Max(src.Width, src.Height);
            float w = src.Width * k, h = src.Height * k;
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
            cv.DrawBitmap(src, SKRect.Create((Lado - w) / 2, (Lado - h) / 2, w, h), paint);
        }
        using SKData png = dst.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static bool TemTransparencia(SKBitmap b)
    {
        for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 64))
            for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 64))
                if (b.GetPixel(x, y).Alpha < 128) return true;
        return false;
    }

    /// <summary>A cor do fundo: a mediana de cada canal nos pixels da borda da foto.</summary>
    private static SKColor CorDaBorda(SKBitmap b)
    {
        var r = new List<byte>();
        var g = new List<byte>();
        var bl = new List<byte>();
        void Add(int x, int y)
        {
            SKColor c = b.GetPixel(x, y);
            r.Add(c.Red);
            g.Add(c.Green);
            bl.Add(c.Blue);
        }
        for (int x = 0; x < b.Width; x++)
        {
            Add(x, 0);
            Add(x, b.Height - 1);
        }
        for (int y = 0; y < b.Height; y++)
        {
            Add(0, y);
            Add(b.Width - 1, y);
        }
        static byte Med(List<byte> l)
        {
            l.Sort();
            return l[l.Count / 2];
        }
        return new SKColor(Med(r), Med(g), Med(bl));
    }

    /// <summary>
    /// A máscara do objeto na grade (<paramref name="n"/>×<paramref name="n"/>, linha a linha de cima para baixo): a
    /// célula é do objeto se a maioria dos pixels dela não é fundo. Fica só o maior pedaço ligado, sem os furos
    /// fechados (uma mancha solta no fundo não vira objeto; um reflexo branco no meio do objeto não vira buraco).
    /// </summary>
    public static bool[] Mascara(byte[] fotoQuadrada, int n = Grade)
    {
        using SKBitmap b = SKBitmap.Decode(fotoQuadrada) ?? throw new IaException("A foto não abre.");
        bool alfa = TemTransparencia(b);
        SKColor fundo = CorDaBorda(b);
        var m = new bool[n * n];
        for (int cy = 0; cy < n; cy++)
        {
            for (int cx = 0; cx < n; cx++)
            {
                int x0 = cx * b.Width / n, x1 = Math.Max(x0 + 1, (cx + 1) * b.Width / n);
                int y0 = cy * b.Height / n, y1 = Math.Max(y0 + 1, (cy + 1) * b.Height / n);
                int dentro = 0, total = 0;
                for (int y = y0; y < y1; y++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        SKColor c = b.GetPixel(x, y);
                        bool obj = alfa
                            ? c.Alpha >= 128
                            : Math.Abs(c.Red - fundo.Red) + Math.Abs(c.Green - fundo.Green) + Math.Abs(c.Blue - fundo.Blue) > 60;
                        if (obj) dentro++;
                        total++;
                    }
                }
                m[cy * n + cx] = dentro * 2 > total;
            }
        }
        return Limpar(m, n);
    }

    /// <summary>O maior pedaço ligado (4 vizinhos) e os furos dele fechados.</summary>
    private static bool[] Limpar(bool[] m, int n)
    {
        var rot = new int[n * n];
        int melhor = 0, melhorN = 0, prox = 0;
        var fila = new Queue<int>();
        for (int i = 0; i < m.Length; i++)
        {
            if (!m[i] || rot[i] != 0) continue;
            int id = ++prox, cont = 0;
            rot[i] = id;
            fila.Enqueue(i);
            while (fila.Count > 0)
            {
                int k = fila.Dequeue();
                cont++;
                foreach (int v in Vizinhos(k, n))
                {
                    if (!m[v] || rot[v] != 0) continue;
                    rot[v] = id;
                    fila.Enqueue(v);
                }
            }
            if (cont > melhorN)
            {
                melhorN = cont;
                melhor = id;
            }
        }
        // o fundo de verdade é o que liga na borda da grade; o resto do "fora" é furo e vira objeto
        var fora = new bool[n * n];
        for (int i = 0; i < n * n; i++)
        {
            int x = i % n, y = i / n;
            if ((x == 0 || y == 0 || x == n - 1 || y == n - 1) && rot[i] != melhor && !fora[i])
            {
                fora[i] = true;
                fila.Enqueue(i);
            }
        }
        while (fila.Count > 0)
        {
            int k = fila.Dequeue();
            foreach (int v in Vizinhos(k, n))
            {
                if (fora[v] || rot[v] == melhor) continue;
                fora[v] = true;
                fila.Enqueue(v);
            }
        }
        var r = new bool[n * n];
        for (int i = 0; i < n * n; i++) r[i] = melhor != 0 && !fora[i];
        return r;
    }

    private static IEnumerable<int> Vizinhos(int k, int n)
    {
        int x = k % n, y = k / n;
        if (x > 0) yield return k - 1;
        if (x < n - 1) yield return k + 1;
        if (y > 0) yield return k - n;
        if (y < n - 1) yield return k + n;
    }

    /// <summary>
    /// A silhueta inflada, em Y para cima (como sai das IAs de modelagem; o <see cref="IaPosProcesso.LowPoly"/> vira para
    /// o PS1): os cantos da grade que tocam o objeto viram vértices; a altura de cada um é
    /// <see cref="Espessura"/> × a maior largura × √(d / d máx) (d = a distância do canto ao fundo), com o sinal + na frente
    /// e − no verso; os cantos da borda (d = 0) são os mesmos nos dois lados, o que fecha a malha. Cada célula do objeto dá
    /// dois triângulos na frente e dois no verso, com a UV do lugar dela na foto.
    /// </summary>
    public static (List<Vector3> Pos, List<(int A, int B, int C)> Faces, List<TriangleUv> Uvs) Inflar(bool[] m, int n = Grade)
    {
        if (m.Length != n * n || !m.Any(x => x)) throw new IaException("Não achei o objeto na foto: use uma foto com o objeto inteiro sobre um fundo liso (ou um PNG com o fundo transparente).");
        bool Cel(int x, int y) => x >= 0 && y >= 0 && x < n && y < n && m[y * n + x];
        // o canto (x, y) da grade está na borda se alguma das 4 células em volta é fundo
        int c1 = n + 1;
        var toca = new bool[c1 * c1];
        var borda = new bool[c1 * c1];
        for (int y = 0; y <= n; y++)
        {
            for (int x = 0; x <= n; x++)
            {
                bool a = Cel(x - 1, y - 1), b = Cel(x, y - 1), c = Cel(x - 1, y), d = Cel(x, y);
                toca[y * c1 + x] = a || b || c || d;
                borda[y * c1 + x] = toca[y * c1 + x] && !(a && b && c && d);
            }
        }
        // a distância de cada canto à borda (a busca em largura em 8 vizinhos, em passos da grade)
        var dist = new float[c1 * c1];
        Array.Fill(dist, float.MaxValue);
        var fila = new Queue<int>();
        for (int i = 0; i < dist.Length; i++)
        {
            if (!borda[i]) continue;
            dist[i] = 0;
            fila.Enqueue(i);
        }
        while (fila.Count > 0)
        {
            int k = fila.Dequeue();
            int kx = k % c1, ky = k / c1;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = kx + dx, y = ky + dy;
                    if ((dx == 0 && dy == 0) || x < 0 || y < 0 || x > n || y > n) continue;
                    int v = y * c1 + x;
                    if (!toca[v]) continue;
                    float nd = dist[k] + (dx != 0 && dy != 0 ? 1.41421356f : 1f);
                    if (nd >= dist[v]) continue;
                    dist[v] = nd;
                    fila.Enqueue(v);
                }
            }
        }
        float dmax = 0;
        int xmin = n, xmax = 0;
        for (int i = 0; i < dist.Length; i++)
        {
            if (!toca[i]) continue;
            dmax = Math.Max(dmax, dist[i]);
            xmin = Math.Min(xmin, i % c1);
            xmax = Math.Max(xmax, i % c1);
        }
        float largura = Math.Max(1, xmax - xmin), meio = Espessura * largura / 2;
        var pos = new List<Vector3>();
        var frente = new int[c1 * c1];
        var verso = new int[c1 * c1];
        for (int i = 0; i < c1 * c1; i++)
        {
            if (!toca[i]) continue;
            int x = i % c1, y = i / c1;
            float z = dmax > 0 ? meio * MathF.Sqrt(dist[i] / dmax) : 0;
            // Y para cima: a linha 0 da foto é o alto
            var p = new Vector3(x, n - y, 0);
            frente[i] = pos.Count;
            pos.Add(p with { Z = z });
            if (borda[i]) verso[i] = frente[i];
            else
            {
                verso[i] = pos.Count;
                pos.Add(p with { Z = -z });
            }
        }
        var faces = new List<(int, int, int)>();
        var uvs = new List<TriangleUv>();
        Vector2 Uv(int x, int y) => new((float)x / n, (float)y / n);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                if (!m[y * n + x]) continue;
                int a = y * c1 + x, b = a + 1, c = a + c1, d = c + 1; // a=cima-esq, b=cima-dir, c=baixo-esq, d=baixo-dir
                TriangleUv u1 = new(Uv(x, y), Uv(x, y + 1), Uv(x + 1, y)), u2 = new(Uv(x + 1, y), Uv(x, y + 1), Uv(x + 1, y + 1));
                // a frente olha para +Z (Y para cima, X para a direita: a volta anti-horária vista de +Z)
                faces.Add((frente[a], frente[c], frente[b]));
                uvs.Add(u1);
                faces.Add((frente[b], frente[c], frente[d]));
                uvs.Add(u2);
                // o verso olha para −Z: a volta ao contrário, a mesma foto
                faces.Add((verso[a], verso[b], verso[c]));
                uvs.Add(new TriangleUv(u1.A, u1.C, u1.B));
                faces.Add((verso[b], verso[d], verso[c]));
                uvs.Add(new TriangleUv(u2.A, u2.C, u2.B));
            }
        }
        // tira os triângulos que viraram linha (os quatro cantos da célula na borda, frente e verso iguais)
        var f2 = new List<(int, int, int)>();
        var u3 = new List<TriangleUv>();
        for (int i = 0; i < faces.Count; i++)
        {
            var (a, b, c) = faces[i];
            if (a == b || b == c || a == c) continue;
            if (Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).LengthSquared() < 1e-12f) continue;
            f2.Add(faces[i]);
            u3.Add(uvs[i]);
        }
        return (pos, f2, u3);
    }

    /// <summary>
    /// A malha do objeto pela foto, sem IA: a máscara, a silhueta inflada e a redução de sempre (o QEM do
    /// <see cref="IaPosProcesso.LowPoly"/>) na medida e no limite de faces do tipo, com a UV da foto em cada triângulo.
    /// </summary>
    public static SceneMesh Malha(byte[] fotoQuadrada, string nome, float alturaMetros, int maxFaces, bool porMaiorLado)
    {
        bool[] m = Mascara(fotoQuadrada);
        var (pos, faces, uvs) = Inflar(m);
        return IaPosProcesso.LowPoly(pos, faces, null, nome, alturaMetros, maxFaces, porMaiorLado, uvs);
    }
}
