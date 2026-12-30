using System.Numerics;
using SkiaSharp;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>A textura do personagem em índices com a paleta separada por faixas (53f). <paramref name="Transparente"/>: o
/// índice dos texels transparentes (as pontas das mechas do cabelo, DT-230; -1 = nenhum).</summary>
public sealed record TexturaIndexada(int Lado, byte[] Indices, Vector3[] Paleta, int Bits, int Transparente = -1);

/// <summary>
/// A paleta por faixas do personagem (item 53f): as cores da pele, dos olhos, do cabelo e pelos, da roupa 1, da roupa 2 e
/// do resto ficam em trechos fixos da paleta (<see cref="Faixa"/>). Trocar o tom de uma faixa é trocar só as entradas
/// dela: a textura (os índices) não muda e não gasta VRAM a mais. As <b>variações de NPC</b> (53e) usam isso: o mesmo
/// modelo e a mesma textura com várias paletas viram moradores diferentes.
/// <para>A troca preserva a luz e a sombra: a cor nova de cada entrada é a cor pedida vezes o brilho da entrada dividido
/// pelo brilho médio da faixa.</para>
/// </summary>
public static class PaletaFaixas
{
    /// <summary>O trecho de cada faixa numa paleta de 256 (8 bits) ou de 16 (4 bits) cores.</summary>
    public static (int Inicio, int Tamanho) Faixa(FaixaCor f, int bits) => (bits, f) switch
    {
        (8, FaixaCor.Pele) => (0, 48),
        (8, FaixaCor.Olhos) => (48, 16),
        (8, FaixaCor.Cabelo) => (64, 48),
        (8, FaixaCor.Roupa1) => (112, 48),
        (8, FaixaCor.Roupa2) => (160, 48),
        (8, _) => (208, 48),
        (4, FaixaCor.Pele) => (0, 3),
        (4, FaixaCor.Olhos) => (3, 1),
        (4, FaixaCor.Cabelo) => (4, 3),
        (4, FaixaCor.Roupa1) => (7, 3),
        (4, FaixaCor.Roupa2) => (10, 3),
        (4, _) => (13, 3),
        _ => throw new ArgumentOutOfRangeException(nameof(bits), "A paleta é de 4 ou 8 bits."),
    };

    public static readonly FaixaCor[] Todas = [FaixaCor.Pele, FaixaCor.Olhos, FaixaCor.Cabelo, FaixaCor.Roupa1, FaixaCor.Roupa2, FaixaCor.Outro];

    /// <summary>O brilho (luma) de uma cor de 0..1.</summary>
    public static float Brilho(Vector3 c) => 0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z;

    /// <summary>Uma cor trocada pelo tom pedido, guardando o brilho dela em relação à média da faixa.</summary>
    public static Vector3 Trocar(Vector3 velha, Vector3 mediaFaixa, Vector3 nova)
    {
        float k = Brilho(velha) / MathF.Max(1e-3f, Brilho(mediaFaixa));
        return Vector3.Clamp(nova * k, Vector3.Zero, Vector3.One);
    }

    /// <summary>A faixa de cada texel (os triângulos com textura pintados pela faixa deles; os texels que nenhum cobre ficam com a do vizinho).</summary>
    public static FaixaCor[] MapaDeFaixas(PersonagemEditavel p, int lado)
    {
        var m = new FaixaCor[lado * lado];
        var tem = new bool[lado * lado];
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] is not { } s) continue;
            Rasterizar(s[0] * lado, s[1] * lado, s[2] * lado, lado, (x, y) =>
            {
                m[y * lado + x] = p.FaixaTri[t];
                tem[y * lado + x] = true;
            });
        }
        // a faixa forçada (a barba e as sobrancelhas pintadas)
        if (p.FaixaTexel is { } ft && ft.Length == m.Length)
            for (int i = 0; i < m.Length; i++)
                if (ft[i] != 0)
                {
                    m[i] = (FaixaCor)(ft[i] - 1);
                    tem[i] = true;
                }
        // os buracos: a faixa do texel coberto mais perto na mesma linha ou coluna (umas passadas de dilatação)
        for (int passo = 0; passo < lado; passo++)
        {
            bool mudou = false;
            var novo = (bool[])tem.Clone();
            for (int y = 0; y < lado; y++)
                for (int x = 0; x < lado; x++)
                {
                    int i = y * lado + x;
                    if (tem[i]) continue;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= lado || yy >= lado || !tem[yy * lado + xx]) continue;
                        m[i] = m[yy * lado + xx];
                        novo[i] = true;
                        mudou = true;
                        break;
                    }
                }
            tem = novo;
            if (!mudou) break;
        }
        return m;
    }

    /// <summary>Pinta os pixels (centros) dentro do triângulo de cantos em pixels.</summary>
    public static void Rasterizar(Vector2 a, Vector2 b, Vector2 c, int lado, Action<int, int> px)
    {
        int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), x1 = Math.Min(lado - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
        int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), y1 = Math.Min(lado - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
        float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
        if (MathF.Abs(area) < 1e-6f)
        {
            // degenerado: só os cantos
            foreach (Vector2 q in new[] { a, b, c })
            {
                int x = Math.Clamp((int)q.X, 0, lado - 1), y = Math.Clamp((int)q.Y, 0, lado - 1);
                px(x, y);
            }
            return;
        }
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float qx = x + 0.5f, qy = y + 0.5f;
                float w0 = ((b.X - qx) * (c.Y - qy) - (c.X - qx) * (b.Y - qy)) / area;
                float w1 = ((c.X - qx) * (a.Y - qy) - (a.X - qx) * (c.Y - qy)) / area;
                float w2 = 1 - w0 - w1;
                const float e = -1e-4f;
                if (w0 >= e && w1 >= e && w2 >= e) px(x, y);
            }
    }

    /// <summary>A cor média de cada faixa no personagem (os triângulos do corpo e as peças).</summary>
    public static Dictionary<FaixaCor, Vector3> Medias(PersonagemEditavel p)
    {
        var soma = new Dictionary<FaixaCor, (Vector3 S, int N)>();
        for (int t = 0; t < p.Tris.Count; t++)
        {
            var (s, n) = soma.GetValueOrDefault(p.FaixaTri[t]);
            soma[p.FaixaTri[t]] = (s + p.CorDoTri(t), n + 1);
        }
        foreach (PecaPresa pc in p.Pecas)
            foreach (Vector3 c in pc.CorTri)
            {
                var (s, n) = soma.GetValueOrDefault(pc.Faixa);
                soma[pc.Faixa] = (s + c, n + 1);
            }
        return soma.ToDictionary(kv => kv.Key, kv => kv.Value.S / kv.Value.N);
    }

    /// <summary>
    /// Uma cópia do personagem com as cores das faixas trocadas (<see cref="PersonagemEditavel.CoresFaixa"/>): os texels
    /// de cada faixa, a cor dos vértices dos triângulos dela e as peças dela. Sem troca, devolve o mesmo personagem.
    /// </summary>
    public static PersonagemEditavel Aplicar(PersonagemEditavel p)
    {
        if (p.CoresFaixa.Count == 0) return p;
        Dictionary<FaixaCor, Vector3> media = Medias(p);
        PersonagemEditavel r = p.Clone();
        r.CoresFaixa = [];
        if (p.Textura != null)
        {
            using SKBitmap bmp = SKBitmap.Decode(p.Textura);
            int lado = bmp.Width;
            if (bmp.Height == lado)
            {
                FaixaCor[] mapa = MapaDeFaixas(p, lado);
                // a média de cada faixa nos texels dela (as sobrancelhas pintadas não têm triângulo próprio)
                var somaTex = new Dictionary<FaixaCor, (Vector3 S, int N)>();
                for (int i = 0; i < mapa.Length; i++)
                {
                    SKColor c = bmp.GetPixel(i % lado, i / lado);
                    var (sm, n) = somaTex.GetValueOrDefault(mapa[i]);
                    somaTex[mapa[i]] = (sm + new Vector3(c.Red, c.Green, c.Blue) / 255f, n + 1);
                }
                var mediaTex = somaTex.ToDictionary(kv => kv.Key, kv => kv.Value.S / kv.Value.N);
                for (int y = 0; y < lado; y++)
                    for (int x = 0; x < lado; x++)
                    {
                        if (!p.CoresFaixa.TryGetValue(mapa[y * lado + x], out Vector3 nova) || !mediaTex.TryGetValue(mapa[y * lado + x], out Vector3 med)) continue;
                        SKColor c = bmp.GetPixel(x, y);
                        Vector3 v = Trocar(new Vector3(c.Red, c.Green, c.Blue) / 255f, med, nova) * 255;
                        bmp.SetPixel(x, y, new SKColor((byte)v.X, (byte)v.Y, (byte)v.Z, c.Alpha));
                    }
                using SKImage im = SKImage.FromBitmap(bmp);
                using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
                r.Textura = d.ToArray();
                r.TexturaMudou();
            }
        }
        var feito = new bool[p.Pos.Count];
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (!p.CoresFaixa.TryGetValue(p.FaixaTri[t], out Vector3 nova) || !media.TryGetValue(p.FaixaTri[t], out Vector3 med)) continue;
            var (a, b, c) = p.Tris[t];
            foreach (int v in new[] { a, b, c })
            {
                if (feito[v]) continue;
                feito[v] = true;
                r.Cor[v] = Trocar(p.Cor[v], med, nova);
            }
        }
        foreach (PecaPresa pc in r.Pecas)
            if (p.CoresFaixa.TryGetValue(pc.Faixa, out Vector3 nova) && media.TryGetValue(pc.Faixa, out Vector3 med))
                pc.CorTri = [.. pc.CorTri.Select(c => Trocar(c, med, nova))];
        return r;
    }

    // ------------------------------------------------------------------ a textura em índices

    /// <summary>
    /// A textura do personagem em índices de <paramref name="bits"/> (4 ou 8) com a paleta por faixas: os texels de cada
    /// faixa são quantizados só com as entradas da faixa (o corte pela mediana dentro dela).
    /// </summary>
    public static TexturaIndexada Indexar(PersonagemEditavel p, int bits = 8)
    {
        if (p.Textura == null) throw new IaException("O personagem não tem textura para indexar.");
        using SKBitmap bmp = SKBitmap.Decode(p.Textura) ?? throw new IaException("A textura não abre.");
        int lado = bmp.Width;
        if (bmp.Height != lado) throw new IaException("A textura do personagem precisa ser quadrada.");
        FaixaCor[] mapa = MapaDeFaixas(p, lado);
        var paleta = new Vector3[bits == 8 ? 256 : 16];
        var idx = new byte[lado * lado];
        // os texels transparentes (DT-230, as pontas das mechas): na de 8 bits vão para a entrada 254, que o PS2 leva com o
        // alfa 0 na CLUT (o recorte pelo teste de alfa); na de 4 bits ficam com a cor da faixa
        var transp = new bool[lado * lado];
        bool algum = false;
        if (bits == 8)
            for (int i = 0; i < transp.Length; i++)
                if (bmp.GetPixel(i % lado, i / lado).Alpha < 128)
                {
                    transp[i] = algum = true;
                    idx[i] = IndiceTransparente;
                }
        foreach (FaixaCor f in Todas)
        {
            var (ini, tam) = Faixa(f, bits);
            // na de 8 bits a última entrada (255) é o branco das partes sem textura (o canto da textura no PS2) e a 254, o
            // transparente (quando há)
            if (bits == 8 && f == FaixaCor.Outro)
            {
                tam--;
                paleta[255] = Vector3.One;
                if (algum) tam--;
            }
            var px = new List<int>();
            for (int i = 0; i < mapa.Length; i++)
                if (mapa[i] == f && !transp[i]) px.Add(i);
            if (px.Count == 0)
            {
                for (int k = 0; k < tam; k++) paleta[ini + k] = new Vector3(0.5f);
                continue;
            }
            var cores = px.Select(i => { SKColor c = bmp.GetPixel(i % lado, i / lado); return new Vector3(c.Red, c.Green, c.Blue) / 255f; }).ToArray();
            List<Vector3> caixa = Mediana(cores, tam);
            for (int k = 0; k < tam; k++) paleta[ini + k] = k < caixa.Count ? caixa[k] : caixa[^1];
            for (int j = 0; j < px.Count; j++)
            {
                int melhor = 0;
                float dm = float.MaxValue;
                for (int k = 0; k < caixa.Count; k++)
                {
                    float d = Vector3.DistanceSquared(cores[j], caixa[k]);
                    if (d < dm)
                    {
                        dm = d;
                        melhor = k;
                    }
                }
                idx[px[j]] = (byte)(ini + melhor);
            }
        }
        return new TexturaIndexada(lado, idx, paleta, bits, algum ? IndiceTransparente : -1);
    }

    /// <summary>A entrada da paleta de 8 bits dos texels transparentes (DT-230): a penúltima, tirada da faixa do resto.</summary>
    public const byte IndiceTransparente = 254;

    /// <summary>O desenho das mechas (DT-230) num bloco de <see cref="LadoMechas"/>² texels: as colunas alternam o tom (os
    /// fios) e cada fio acaba numa linha (<see cref="PontaMecha"/>); abaixo dela o texel é transparente.</summary>
    public const int LadoMechas = 16;

    /// <summary>A linha em que o fio da coluna <paramref name="x"/> acaba (de 9 a 15): daí para baixo, transparente.</summary>
    public static int PontaMecha(int x) => 9 + (x * 5 + 3) % 7;

    /// <summary>A cor de 0..1 em 0xRRGGBB.</summary>
    public static uint Rgb(Vector3 c)
    {
        Vector3 v = Vector3.Clamp(c, Vector3.Zero, Vector3.One) * 255;
        return ((uint)MathF.Round(v.X) << 16) | ((uint)MathF.Round(v.Y) << 8) | (uint)MathF.Round(v.Z);
    }

    /// <summary>
    /// Separa um pedaço livre da textura (os texels que nenhum triângulo usa) para as peças presas (53f): cada cor de cada
    /// peça ganha um bloco de 4×4 texels na faixa da peça, e o triângulo da peça aponta para o meio do bloco. Assim o
    /// cabelo, a barba e as roupas presas também trocam de cor pela paleta. Devolve a textura nova, a faixa forçada dos
    /// texels e o S,T de cada triângulo de cada peça (null = não coube: a peça fica com a cor dos vértices).
    /// </summary>
    public static (byte[] Textura, byte[] FaixaTexel, Vector2[]?[][] St) AmostrasDasPecas(PersonagemEditavel p)
    {
        using SKBitmap lida = SKBitmap.Decode(p.Textura) ?? throw new IaException("A textura não abre.");
        int lado = lida.Width;
        // RGBA sem pré-multiplicar: as pontas das mechas (DT-230) ficam com o alfa 0 no PNG
        using var bmp = new SKBitmap(lado, lida.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < lida.Height; y++)
            for (int x = 0; x < lado; x++) bmp.SetPixel(x, y, lida.GetPixel(x, y));
        var usado = new bool[lado * lado];
        for (int t = 0; t < p.Tris.Count; t++)
            if (p.St[t] is { } s) Rasterizar(s[0] * lado, s[1] * lado, s[2] * lado, lado, (x, y) => usado[y * lado + x] = true);
        // o canto de baixo à direita é o branco das partes sem textura
        usado[^1] = true;
        byte[] faixaTexel = p.FaixaTexel is { } ft && ft.Length == lado * lado ? (byte[])ft.Clone() : new byte[lado * lado];
        // os blocos livres de 4×4 (a cor no bloco inteiro, com folga para as costuras)
        var livres = new List<(int X, int Y)>();
        for (int by = 0; by + 4 <= lado; by += 4)
            for (int bx = 0; bx + 4 <= lado; bx += 4)
            {
                bool livre = true;
                for (int y = by; y < by + 4 && livre; y++)
                    for (int x = bx; x < bx + 4 && livre; x++) livre = !usado[y * lado + x];
                if (livre) livres.Add((bx, by));
            }
        var st = new Vector2[]?[p.Pecas.Count][];
        var bloco = new Dictionary<(uint, FaixaCor), Vector2>();
        var blocoMechas = new Dictionary<(uint, FaixaCor), (int X, int Y)>();
        var tomados = new HashSet<(int, int)>();
        var livresSet = new HashSet<(int, int)>(livres);
        int prox = 0;
        for (int k = 0; k < p.Pecas.Count; k++)
        {
            PecaPresa pc = p.Pecas[k];
            st[k] = new Vector2[]?[pc.Tris.Count];
            bool temMechas = pc.Mechas is { } mc && mc.Count == pc.Tris.Count;
            for (int t = 0; t < pc.Tris.Count; t++)
            {
                if (temMechas && pc.Mechas![t] is { } uv)
                {
                    // as mechas (DT-230): um bloco de 16×16 (4×4 blocos livres de 4 texels) por cor, com as pontas transparentes
                    var chaveM = (Rgb(pc.CorTri[t]), pc.Faixa);
                    if (!blocoMechas.TryGetValue(chaveM, out var org))
                    {
                        org = (-1, -1);
                        foreach (var (bx, by) in livres)
                        {
                            bool cabe = true;
                            for (int j = 0; j < LadoMechas / 4 && cabe; j++)
                                for (int i = 0; i < LadoMechas / 4 && cabe; i++)
                                    cabe = livresSet.Contains((bx + 4 * i, by + 4 * j)) && !tomados.Contains((bx + 4 * i, by + 4 * j));
                            if (!cabe) continue;
                            org = (bx, by);
                            break;
                        }
                        if (org.X >= 0)
                        {
                            for (int j = 0; j < LadoMechas / 4; j++)
                                for (int i = 0; i < LadoMechas / 4; i++) tomados.Add((org.X + 4 * i, org.Y + 4 * j));
                            Vector3 c0 = Vector3.Clamp(pc.CorTri[t], Vector3.Zero, Vector3.One) * 255;
                            for (int y = 0; y < LadoMechas; y++)
                                for (int x = 0; x < LadoMechas; x++)
                                {
                                    float tom = x % 2 == 0 ? 1f : 0.82f;
                                    bmp.SetPixel(org.X + x, org.Y + y, y >= PontaMecha(x) ? new SKColor(0, 0, 0, 0)
                                        : new SKColor((byte)(c0.X * tom), (byte)(c0.Y * tom), (byte)(c0.Z * tom)));
                                    faixaTexel[(org.Y + y) * lado + org.X + x] = (byte)(pc.Faixa + 1);
                                }
                        }
                        blocoMechas[chaveM] = org;
                    }
                    if (org.X >= 0)
                    {
                        // o meio de cada texel: de 0,5 a 15,5 dentro do bloco
                        st[k][t] = [.. uv.Select(u => new Vector2((org.X + 0.5f + u.X * (LadoMechas - 1)) / lado, (org.Y + 0.5f + u.Y * (LadoMechas - 1)) / lado))];
                        continue;
                    }
                }
                var chave = (Rgb(pc.CorTri[t]), pc.Faixa);
                if (!bloco.TryGetValue(chave, out Vector2 meio))
                {
                    while (prox < livres.Count && tomados.Contains(livres[prox])) prox++;
                    if (prox >= livres.Count) continue;
                    var (bx, by) = livres[prox++];
                    tomados.Add((bx, by));
                    Vector3 c = Vector3.Clamp(pc.CorTri[t], Vector3.Zero, Vector3.One) * 255;
                    var cor = new SKColor((byte)c.X, (byte)c.Y, (byte)c.Z);
                    for (int y = by; y < by + 4; y++)
                        for (int x = bx; x < bx + 4; x++)
                        {
                            bmp.SetPixel(x, y, cor);
                            faixaTexel[y * lado + x] = (byte)(pc.Faixa + 1);
                        }
                    meio = new Vector2((bx + 2f) / lado, (by + 2f) / lado);
                    bloco[chave] = meio;
                }
                st[k][t] = [meio, meio, meio];
            }
        }
        using SKImage im = SKImage.FromBitmap(bmp);
        using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
        return (d.ToArray(), faixaTexel, st);
    }

    /// <summary>A textura em índices pintada com uma paleta (PNG; para o Blender ver a cor da base; o transparente com alfa 0).</summary>
    public static byte[] Png(TexturaIndexada t, Vector3[] paleta)
    {
        using var bmp = new SKBitmap(t.Lado, t.Lado, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int i = 0; i < t.Indices.Length; i++)
        {
            Vector3 c = Vector3.Clamp(paleta[t.Indices[i]], Vector3.Zero, Vector3.One) * 255;
            bmp.SetPixel(i % t.Lado, i / t.Lado, t.Indices[i] == t.Transparente ? new SKColor(0, 0, 0, 0) : new SKColor((byte)c.X, (byte)c.Y, (byte)c.Z));
        }
        using SKImage im = SKImage.FromBitmap(bmp);
        using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    /// <summary>O corte pela mediana: até <paramref name="n"/> cores que representam a lista.</summary>
    public static List<Vector3> Mediana(Vector3[] cores, int n)
    {
        var caixas = new List<Vector3[]> { cores };
        while (caixas.Count < n)
        {
            int melhor = -1;
            float maior = 0;
            int eixo = 0;
            for (int i = 0; i < caixas.Count; i++)
            {
                if (caixas[i].Length < 2) continue;
                Vector3 mn = caixas[i].Aggregate(Vector3.Min), mx = caixas[i].Aggregate(Vector3.Max), s = mx - mn;
                float l = MathF.Max(s.X, MathF.Max(s.Y, s.Z));
                if (l > maior)
                {
                    maior = l;
                    melhor = i;
                    eixo = s.X >= s.Y && s.X >= s.Z ? 0 : s.Y >= s.Z ? 1 : 2;
                }
            }
            if (melhor < 0 || maior < 1e-4f) break;
            int e = eixo;
            Vector3[] ord = [.. caixas[melhor].OrderBy(c => e == 0 ? c.X : e == 1 ? c.Y : c.Z)];
            caixas[melhor] = ord[..(ord.Length / 2)];
            caixas.Add(ord[(ord.Length / 2)..]);
        }
        return [.. caixas.Select(c => c.Aggregate(Vector3.Zero, (a, b) => a + b) / c.Length)];
    }

    /// <summary>
    /// Uma paleta nova trocando só as faixas pedidas (a variação): a cor média da faixa vira a pedida, o brilho de cada
    /// entrada em relação à média fica. As outras entradas não mudam.
    /// </summary>
    public static Vector3[] Variacao(TexturaIndexada t, IReadOnlyDictionary<FaixaCor, Vector3> cores)
    {
        var r = (Vector3[])t.Paleta.Clone();
        var uso = new int[r.Length];
        foreach (byte i in t.Indices) uso[i]++;
        foreach (var (f, nova) in cores)
        {
            var (ini, tam) = Faixa(f, t.Bits);
            Vector3 soma = Vector3.Zero;
            int n = 0;
            for (int k = ini; k < ini + tam; k++)
            {
                soma += t.Paleta[k] * uso[k];
                n += uso[k];
            }
            if (n == 0) continue;
            Vector3 media = soma / n;
            for (int k = ini; k < ini + tam; k++) r[k] = Trocar(t.Paleta[k], media, nova);
        }
        return r;
    }
}
