using System.Numerics;
using SkiaSharp;

namespace Ps1Engine.Core.Producao;

/// <summary>A aranha montada (DT-127): a malha nova, o S,T de cada triângulo, a cor de cada vértice e a caixa do rig.</summary>
public sealed record IaAranhaMalha(List<Vector3> Pos, List<(int, int, int)> Tris, Vector2[]?[] St, Vector3[] CorV, (Vector3 Min, Vector3 Max) Caixa,
    int TriangulosDoCorpo, int TriangulosDasPatas, string Resumo);

/// <summary>
/// As 8 patas da aranha feita pela IA (DT-127), com código próprio. A IA de modelagem vê a aranha de frente e não separa as
/// patas na profundidade: elas saem como uma lâmina só, e o esqueleto esticado pela caixa não cai em cima delas (as patas
/// mexem pouco). Aqui a malha da IA fica só com o corpo e as patas são refeitas pela modelagem procedural:
/// <list type="number">
/// <item>o esqueleto da "Aranha gigante" é esticado pela caixa da malha da IA (o mesmo ajuste do <see cref="IaRig"/>);</item>
/// <item>fica da malha da IA o que cai dentro das peças do corpo, do abdômen e das presas (com uma folga de
/// <see cref="Folga"/>); o resto (as patas fundidas) sai;</item>
/// <item>cada fêmur e cada tíbia vira um tubo de <see cref="Lados"/> lados em cima da peça do osso, afinando até a ponta
/// (o fêmur começa dentro do corpo, para não deixar o buraco de onde a pata saiu);</item>
/// <item>a cor das patas vem das próprias patas da IA: o texel do meio (pelo brilho) dos triângulos que saíram e, nas
/// juntas, o mais saturado deles (as listras vermelhas da imagem), quando ele é bem colorido.</item>
/// </list>
/// O rig depois usa a mesma caixa (<see cref="IaRig.Fazer"/> com a caixa), e cada tubo cai no osso dele: as patas
/// andam com as animações da aranha pronta.
/// </summary>
public static class IaAranha
{
    public const string Esqueleto = "Aranha gigante";
    /// <summary>Os lados de cada tubo e os anéis de cada osso (3 trechos).</summary>
    public const int Lados = 6, Trechos = 3;
    /// <summary>Quanto as peças do corpo crescem para guardar a malha da IA (25%).</summary>
    public const float Folga = 1.25f;
    /// <summary>
    /// Quanto as patas engrossam em relação às peças da aranha pronta (que são varetas de 5 cm): as patas da imagem da IA
    /// são grossas e peludas. É uma escolha de aparência, não uma medida.
    /// </summary>
    public const float Grossura = 1.8f;
    /// <summary>Os triângulos das 16 peças das patas: cada osso tem 3 trechos de tubo e uma tampa.</summary>
    public const int TriangulosDasPatas = 16 * (Trechos * Lados * 2 + Lados);

    private static readonly string[] PecasDoCorpo = ["Corpo", "Abdômen", "Presas"];

    private static bool Dentro(Vector3 p, (string Osso, Vector3 C, Vector3 Ex, Vector3 Ey, Vector3 Ez) q, float folga)
    {
        Vector3 d = p - q.C;
        foreach (Vector3 e in new[] { q.Ex, q.Ey, q.Ez })
        {
            float l2 = e.LengthSquared();
            if (l2 < 1e-12f) continue;
            if (MathF.Abs(Vector3.Dot(d, e)) / l2 > folga) return false;
        }
        return true;
    }

    /// <summary>
    /// A parte dos triângulos de <paramref name="tris"/> que cai no corpo (os que ficam na <see cref="Montar"/>), para a
    /// redução mirar o corpo. Os pontos no espaço da câmera da vista de frente (o mesmo do jogo, sem o giro).
    /// </summary>
    public static float FracaoDoCorpo(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris)
    {
        if (tris.Count == 0) return 1;
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 p in pos)
        {
            mn = Vector3.Min(mn, p);
            mx = Vector3.Max(mx, p);
        }
        var corpo = IaRig.PecasPelaCaixa(Esqueleto, mn, mx).Where(p => PecasDoCorpo.Contains(p.Osso)).ToList();
        bool[] dentro = [.. pos.Select(p => corpo.Any(q => Dentro(p, q, Folga)))];
        return tris.Count(t => dentro[t.A] && dentro[t.B] && dentro[t.C]) / (float)tris.Count;
    }

    /// <summary>
    /// Monta a aranha: <paramref name="pos"/>/<paramref name="tris"/> no espaço do jogo de PS2 (Y para cima), o S,T e a cor
    /// de cada vértice como o <see cref="IaHumano.Preparar"/> calcula, e a textura PNG (pode faltar).
    /// </summary>
    public static IaAranhaMalha Montar(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, Vector2[]?[] st, Vector3[] corV, byte[]? texPng)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 p in pos)
        {
            mn = Vector3.Min(mn, p);
            mx = Vector3.Max(mx, p);
        }
        List<(string Osso, Vector3 C, Vector3 Ex, Vector3 Ey, Vector3 Ez)> pecas = IaRig.PecasPelaCaixa(Esqueleto, mn, mx);
        var corpo = pecas.Where(p => PecasDoCorpo.Contains(p.Osso)).ToList();
        bool[] noCorpo = [.. pos.Select(p => corpo.Any(q => Dentro(p, q, Folga)))];

        // 1. o corpo da IA (os triângulos com os 3 cantos dentro) e as amostras de cor das patas que saem
        var novo = new List<Vector3>();
        var cor = new List<Vector3>();
        var mapa = new Dictionary<int, int>();
        var tr = new List<(int, int, int)>();
        var stn = new List<Vector2[]?>();
        var amostras = new List<(Vector3 Cor, Vector2? Uv)>();
        using SKBitmap? tex = texPng != null ? SKBitmap.Decode(texPng) : null;
        int Indice(int v)
        {
            if (!mapa.TryGetValue(v, out int i))
            {
                mapa[v] = i = novo.Count;
                novo.Add(pos[v]);
                cor.Add(corV[v]);
            }
            return i;
        }
        for (int t = 0; t < tris.Count; t++)
        {
            var (a, b, c) = tris[t];
            if (noCorpo[a] && noCorpo[b] && noCorpo[c])
            {
                tr.Add((Indice(a), Indice(b), Indice(c)));
                stn.Add(st[t]);
                continue;
            }
            if (st[t] is { } uv && tex != null)
            {
                Vector2 m = (uv[0] + uv[1] + uv[2]) / 3;
                SKColor k = tex.GetPixel(Math.Clamp((int)(m.X * (tex.Width - 1)), 0, tex.Width - 1), Math.Clamp((int)(m.Y * (tex.Height - 1)), 0, tex.Height - 1));
                amostras.Add((new Vector3(k.Red, k.Green, k.Blue) / 255f, m));
            }
            else amostras.Add(((corV[a] + corV[b] + corV[c]) / 3, null));
        }
        int trisCorpo = tr.Count;
        if (trisCorpo == 0) throw new IaException("A aranha: nenhum triângulo da malha da IA caiu no corpo do esqueleto.");

        // 2. a cor das patas: a amostra do meio pelo brilho; a da junta, a mais saturada (se for bem colorida)
        static float Brilho(Vector3 c) => 0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z;
        static float Saturacao(Vector3 c)
        {
            float a = MathF.Max(c.X, MathF.Max(c.Y, c.Z)), b = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
            return a > 1e-3f ? (a - b) / a : 0;
        }
        (Vector3 Cor, Vector2? Uv) pata = (new Vector3(0.2f), null), junta;
        if (amostras.Count > 0)
        {
            var ordem = amostras.OrderBy(x => Brilho(x.Cor)).ToList();
            pata = ordem[ordem.Count / 2];
        }
        var colorida = amostras.Where(x => Brilho(x.Cor) > 0.12f).OrderByDescending(x => Saturacao(x.Cor)).FirstOrDefault();
        junta = colorida.Uv != null || colorida.Cor != default ? colorida : pata;
        bool listras = Saturacao(junta.Cor) >= 0.5f;
        if (!listras) junta = pata;

        // a volta da malha da IA (a frente para fora pela mão direita, ou o contrário): os tubos seguem a mesma
        double vol = 0;
        foreach (var (a, b, c) in tr) vol += Vector3.Dot(novo[a], Vector3.Cross(novo[b], novo[c]));
        bool foraDireita = vol >= 0;

        // 3. os tubos
        var centroCorpo = corpo.First(p => p.Osso == "Corpo").C;
        int pecasDePata = 0;
        foreach (var q in pecas)
        {
            bool femur = q.Osso.StartsWith("Fêmur", StringComparison.Ordinal), tibia = q.Osso.StartsWith("Tíbia", StringComparison.Ordinal);
            if (!femur && !tibia) continue;
            pecasDePata++;
            // o eixo comprido da peça e a grossura pelos outros dois
            Vector3[] eixos = [q.Ex, q.Ey, q.Ez];
            int k = Enumerable.Range(0, 3).OrderByDescending(i => eixos[i].LengthSquared()).First();
            float raio = Enumerable.Range(0, 3).Where(i => i != k).Average(i => eixos[i].Length()) * Grossura;
            Vector3 p0 = q.C - eixos[k], p1 = q.C + eixos[k];
            // a ponta: a do fêmur longe do corpo, a da tíbia mais baixa
            bool trocar = femur ? Vector3.DistanceSquared(p0, centroCorpo) > Vector3.DistanceSquared(p1, centroCorpo) : p0.Y < p1.Y;
            if (trocar) (p0, p1) = (p1, p0);
            if (femur) p0 += (centroCorpo - p0) * 0.35f; // começa dentro do corpo
            float r0 = femur ? raio * 1.25f : raio, r1 = femur ? raio : raio * 0.35f;
            Tubo(novo, cor, tr, stn, p0, p1, r0, r1, femur ? pata : junta, pata, foraDireita, tibia);
        }
        if (pecasDePata != 16) throw new IaException($"A aranha: o esqueleto tem {pecasDePata} peças de pata (eram esperadas 16).");
        static string Hex(Vector3 c) => $"#{(int)(c.X * 255):X2}{(int)(c.Y * 255):X2}{(int)(c.Z * 255):X2}";
        string resumo = $"corpo da IA com {trisCorpo} triângulos (as patas fundidas saíram: {tris.Count - trisCorpo}); 8 patas novas com {tr.Count - trisCorpo} triângulos " +
                        $"na cor {Hex(pata.Cor)} das patas da imagem" + (listras ? $", com as juntas na cor {Hex(junta.Cor)} das listras" : "");
        return new IaAranhaMalha(novo, tr, [.. stn], [.. cor], (mn, mx), trisCorpo, tr.Count - trisCorpo, resumo);
    }

    /// <summary>
    /// Um tubo de <paramref name="p0"/> a <paramref name="p1"/> (raio de <paramref name="r0"/> a <paramref name="r1"/>), com
    /// a tampa na ponta. O 1º trecho tem a cor da junta; o resto, a da pata. Com <paramref name="ponta"/>, a tampa fecha
    /// num ponto (a garra da tíbia).
    /// </summary>
    private static void Tubo(List<Vector3> pos, List<Vector3> cor, List<(int, int, int)> tris, List<Vector2[]?> st, Vector3 p0, Vector3 p1,
        float r0, float r1, (Vector3 Cor, Vector2? Uv) corJunta, (Vector3 Cor, Vector2? Uv) corPata, bool foraDireita, bool ponta)
    {
        Vector3 eixo = Vector3.Normalize(p1 - p0);
        Vector3 u = Vector3.Normalize(Vector3.Cross(eixo, MathF.Abs(eixo.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        Vector3 v = Vector3.Cross(eixo, u);
        int baseIdx = pos.Count;
        for (int a = 0; a <= Trechos; a++)
        {
            float f = a / (float)Trechos;
            Vector3 c = Vector3.Lerp(p0, p1, f);
            float r = r0 + (r1 - r0) * f;
            for (int l = 0; l < Lados; l++)
            {
                float ang = l * 2 * MathF.PI / Lados;
                pos.Add(c + (u * MathF.Cos(ang) + v * MathF.Sin(ang)) * r);
                cor.Add(a == 0 ? corJunta.Cor : corPata.Cor);
            }
        }
        void Tri(int a, int b, int c, (Vector3 Cor, Vector2? Uv) k)
        {
            // a frente para fora: (a, b, c) gira em volta do eixo; troca se a malha da IA usa a outra volta
            tris.Add(foraDireita ? (a, b, c) : (a, c, b));
            st.Add(k.Uv is { } uv ? [uv, uv, uv] : null);
        }
        for (int a = 0; a < Trechos; a++)
        {
            var k = a == 0 ? corJunta : corPata;
            for (int l = 0; l < Lados; l++)
            {
                int i0 = baseIdx + a * Lados + l, i1 = baseIdx + a * Lados + (l + 1) % Lados;
                int j0 = i0 + Lados, j1 = i1 + Lados;
                Tri(i0, i1, j1, k);
                Tri(i0, j1, j0, k);
            }
        }
        // a tampa da ponta (um ponto um pouco além do último anel)
        int fim = pos.Count;
        pos.Add(p1 + eixo * (ponta ? r0 * 1.2f : r1 * 0.5f));
        cor.Add(corPata.Cor);
        int ult = baseIdx + Trechos * Lados;
        for (int l = 0; l < Lados; l++) Tri(ult + l, ult + (l + 1) % Lados, fim, corPata);
    }
}
