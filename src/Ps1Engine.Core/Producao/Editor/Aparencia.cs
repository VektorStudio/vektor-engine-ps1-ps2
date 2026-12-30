using System.Numerics;
using SkiaSharp;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>
/// A aparência do personagem (item 53f): o cabelo e a barba como peças próprias presas à cabeça (cascas de poucos
/// polígonos com as mechas na cor de cada triângulo), as sobrancelhas, a barba por fazer e as rugas pintadas na textura, o
/// formato do rosto, das orelhas e dos olhos pelas operações das regiões (53d), e as cores da pele, dos olhos, do cabelo e
/// das roupas pelas faixas da paleta (<see cref="PaletaFaixas"/>).
/// </summary>
public static class Aparencia
{
    public static readonly string[] EstilosCabelo = ["careca", "raspado", "curto", "longo", "rabo", "coque", "trança", "moicano", "cacheado"];

    public static readonly string[] EstilosBarba = ["nenhuma", "por fazer", "cheia", "cavanhaque", "bigode", "costeletas"];

    public static readonly string[] Sobrancelhas = ["nenhuma", "fina", "normal", "grossa"];

    /// <summary>Os controles do rosto: o nome e as operações (o valor do controle, de -1 a 1, escala o efeito).</summary>
    public static readonly IReadOnlyDictionary<string, Func<float, OperacaoMalha[]>> ControlesRosto = new Dictionary<string, Func<float, OperacaoMalha[]>>(StringComparer.Ordinal)
    {
        ["rosto redondo"] = v => [new("engrossar", "Rosto", 1 + 0.1f * MathF.Max(0, v)), new("afinar", "Rosto", 1 - 0.1f * MathF.Max(0, -v))],
        ["mandíbula quadrada"] = v => [v >= 0 ? new("engrossar", "Maxilar", 1 + 0.15f * v) : new("afinar", "Maxilar", 1 + 0.15f * v)],
        ["testa alta"] = v => [new("alongar", "Testa", 1 + 0.15f * v)],
        ["maçãs"] = v => [new("escalar", "MaçãE", 1 + 0.12f * v), new("espelhar")],
        ["nariz grande"] = v => [new("escalar", "Nariz", 1 + 0.25f * v)],
        ["nariz comprido"] = v => [new("alongar", "Nariz", 1 + 0.25f * v)],
        ["boca larga"] = v => [new("escalar", "Boca", 1 + 0.15f * v)],
        ["queixo"] = v => [new("escalar", "Queixo", 1 + 0.2f * v)],
        ["olhos grandes"] = v => [new("escalar", "OlhoE", 1 + 0.2f * v), new("espelhar")],
        ["orelhas grandes"] = v => [new("escalar", "OrelhaE", 1 + 0.3f * v), new("espelhar")],
        ["orelhas pontudas"] = v => [new("alongar", "OrelhaE", 1 + 0.45f * MathF.Max(0, v)), new("inclinar", "OrelhaE", -12 * MathF.Max(0, v), "lado"), new("espelhar")],
    };

    /// <summary>Aplica um controle do rosto (valor de -1 a 1).</summary>
    public static void Rosto(PersonagemEditavel p, string controle, float valor)
    {
        if (!ControlesRosto.TryGetValue(controle, out var ops)) throw new IaException($"\"{controle}\" não é um controle do rosto ({string.Join(", ", ControlesRosto.Keys)}).");
        valor = Math.Clamp(valor, -1, 1);
        MalhaOps.Aplicar(p, [.. ops(valor).Where(o => o.Op == "espelhar" || MathF.Abs(o.Valor - (o.Op == "inclinar" ? 0 : 1)) > 1e-4f)]);
    }

    // ------------------------------------------------------------------ a cabeça

    /// <summary>A cabeça como um elipsoide: o centro, os raios (X, Y, Z) e a altura do queixo.</summary>
    public sealed record Cabeca(Vector3 Centro, Vector3 Raio, float Queixo);

    public static Cabeca MedirCabeca(PersonagemEditavel p)
    {
        if (p.Edicao.Cabeca is not { } k) throw new IaException("Este personagem não tem cabeça de gente no esqueleto de edição.");
        return new Cabeca(new Vector3(k.X, (k.Queixo + k.Alto) / 2, k.Z), new Vector3(k.MeiaLargura, k.Altura / 2, k.MeiaFundura), k.Queixo);
    }

    /// <summary>
    /// Põe (ou troca) o cabelo: uma casca em volta da cabeça no estilo pedido, com o <paramref name="comprimento"/> (m) das
    /// partes que caem, o <paramref name="volume"/> (1 = rente) e a cor; com mechas, os triângulos alternam o tom. A peça
    /// fica no encaixe "Cabeça", na faixa do cabelo. "careca" tira o cabelo.
    /// </summary>
    public static PecaPresa? PorCabelo(PersonagemEditavel p, string estilo, float comprimento, float volume, Vector3 cor, bool mechas = true)
    {
        if (!EstilosCabelo.Contains(estilo)) throw new IaException($"\"{estilo}\" não é um estilo de cabelo ({string.Join(", ", EstilosCabelo)}).");
        p.Pecas.RemoveAll(x => x.Tipo == "cabelo");
        if (estilo == "careca") return null;
        comprimento = Math.Clamp(comprimento, 0.02f, 0.8f);
        volume = Math.Clamp(volume, 0.5f, 2.5f);
        Cabeca cab = MedirCabeca(p);
        var m = new Malha();
        float folga = estilo switch { "raspado" => 0.004f, "cacheado" => 0.022f, _ => 0.01f } * volume;
        Vector3 R = cab.Raio + new Vector3(folga);
        // a casca: o elipsoide de cima até a linha do cabelo (mais baixa atrás e nos lados do que na testa)
        const int nf = 16, nt = 7;
        float Limite(float fi) => estilo == "moicano" ? 0 : (MathF.PI * 0.36f) + (MathF.PI * 0.22f) * (1 - MathF.Cos(fi)) / 2; // fi = 0 é a frente
        if (estilo == "moicano")
        {
            // a crista: uma faixa no meio da cabeça, da testa à nuca, levantada pelo volume
            const int n = 10;
            int[] a = new int[n + 1], b = new int[n + 1], c = new int[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float ang = -MathF.PI * 0.3f + MathF.PI * 1.1f * i / n; // 0 = o alto da cabeça; negativo = a testa
                Vector3 s0 = cab.Centro + new Vector3(0, MathF.Cos(ang) * R.Y, -MathF.Sin(ang) * R.Z);
                Vector3 fora = Vector3.Normalize((s0 - cab.Centro) / (R * R));
                a[i] = m.V(s0 + new Vector3(0.012f, 0, 0));
                b[i] = m.V(s0 + fora * 0.06f * volume);
                c[i] = m.V(s0 - new Vector3(0.012f, 0, 0));
                if (i == 0) continue;
                m.Quad(a[i - 1], a[i], b[i], b[i - 1], cor, mechas && i % 2 == 0);
                m.Quad(b[i - 1], b[i], c[i], c[i - 1], cor, mechas && i % 2 == 0);
            }
        }
        else
        {
            var grade = new int[nt + 1, nf];
            for (int i = 0; i <= nt; i++)
                for (int j = 0; j < nf; j++)
                {
                    float fi = 2 * MathF.PI * j / nf;
                    float th = Limite(fi) * i / nt;
                    var dir = new Vector3(MathF.Sin(th) * MathF.Sin(fi), MathF.Cos(th), MathF.Sin(th) * MathF.Cos(fi));
                    Vector3 q = cab.Centro + dir * R;
                    if (estilo == "cacheado") q += dir * (0.008f * volume * (((i * 7 + j * 3) % 3) - 1));
                    grade[i, j] = m.V(q);
                }
            // a última volta da casca leva as mechas (as pontas recortadas pelo alfa no PS2, DT-230), menos atrás no
            // "longo" (lá a cortina continua o cabelo)
            for (int i = 0; i < nt; i++)
                for (int j = 0; j < nf; j++)
                {
                    int j2 = (j + 1) % nf;
                    bool ponta = i == nt - 1 && !(estilo == "longo" && j >= nf / 4 && j < nf * 3 / 4);
                    m.Quad(grade[i, j], grade[i, j2], grade[i + 1, j2], grade[i + 1, j], cor, mechas && j % 2 == 0, ponta ? j : -1);
                }
            // o que cai: a cortina de trás (longo), o rabo, o coque e a trança
            switch (estilo)
            {
                case "longo":
                    {
                        // as colunas de trás (fi de 90° a 270°) descem até o comprimento abaixo da linha do cabelo
                        for (int j = nf / 4; j < nf * 3 / 4; j++)
                        {
                            int j2 = j + 1;
                            int a0 = grade[nt, j], a1 = grade[nt, j2];
                            Vector3 p0 = m.P[a0], p1 = m.P[a1];
                            int b0 = m.V(p0 with { Y = p0.Y - comprimento } + Vector3.Normalize(p0 - cab.Centro) * 0.02f * volume);
                            int b1 = m.V(p1 with { Y = p1.Y - comprimento } + Vector3.Normalize(p1 - cab.Centro) * 0.02f * volume);
                            m.Quad(a0, a1, b1, b0, cor * 0.95f, mechas && j % 2 == 0, j);
                        }
                        break;
                    }
                case "rabo":
                    Tubo(m, cab.Centro + new Vector3(0, R.Y * 0.35f, -R.Z * 0.95f), new Vector3(0, -0.6f, -0.4f), comprimento, 0.03f * volume, 0.012f, cor, mechas);
                    break;
                case "trança":
                    Tubo(m, cab.Centro + new Vector3(0, -R.Y * 0.1f, -R.Z * 0.95f), new Vector3(0, -1, -0.15f), comprimento, 0.025f * volume, 0.018f, cor, mechas, gomos: true);
                    break;
                case "coque":
                    Bola(m, cab.Centro + new Vector3(0, R.Y * 0.75f, -R.Z * 0.7f), 0.045f * volume, cor, mechas);
                    break;
            }
        }
        return Prender(p, m, "Cabelo", "cabelo", FaixaCor.Cabelo);
    }

    /// <summary>
    /// A barba: "por fazer" pinta a parte de baixo do rosto na textura (e marca os texels na faixa do cabelo); as outras
    /// são peças (a casca do rosto em volta da boca, do queixo e do maxilar, empurrada para fora). "nenhuma" tira.
    /// </summary>
    public static void PorBarba(PersonagemEditavel p, string estilo, Vector3 cor, float comprimento = 0.04f)
    {
        if (!EstilosBarba.Contains(estilo)) throw new IaException($"\"{estilo}\" não é um estilo de barba ({string.Join(", ", EstilosBarba)}).");
        p.Pecas.RemoveAll(x => x.Tipo == "barba");
        if (estilo == "nenhuma") return;
        EsqueletoEditado e = p.Edicao;
        if (estilo == "por fazer")
        {
            Pintar(p, ["Queixo", "Maxilar", "Boca"], cor, 0.45f, FaixaCor.Cabelo, poupar: ["Boca"]);
            return;
        }
        string[] regioes = estilo switch
        {
            "cheia" => ["Queixo", "Maxilar", "Boca"],
            "cavanhaque" => ["Queixo", "Boca"],
            "bigode" => ["Boca"],
            _ => ["OrelhaE", "OrelhaD", "Maxilar"], // costeletas: nos lados do rosto, da orelha para baixo
        };
        var w = new float[p.Pos.Count];
        foreach (string r in regioes)
        {
            int i = e.Regiao(r);
            if (i < 0) continue;
            float[] x = e.PesoRegiao(i, p.Pos);
            for (int v = 0; v < w.Length; v++) w[v] = MathF.Max(w[v], x[v]);
        }
        Cabeca cab = MedirCabeca(p);
        var m = new Malha();
        var mapa = new Dictionary<int, int>();
        float corte = estilo == "bigode" ? 0.3f : 0.2f;
        for (int t = 0; t < p.Tris.Count; t++)
        {
            var (a, b, c) = p.Tris[t];
            if ((w[a] + w[b] + w[c]) / 3 < corte) continue;
            // o bigode: só a parte de cima da boca; as costeletas: só os lados
            Vector3 meio = (p.Pos[a] + p.Pos[b] + p.Pos[c]) / 3;
            if (estilo == "bigode" && meio.Y < p.Edicao.Regioes[e.Regiao("Boca")].Centro.Y) continue;
            if (estilo == "costeletas" && (MathF.Abs(meio.X - cab.Centro.X) < cab.Raio.X * 0.5f || meio.Y > cab.Centro.Y + cab.Raio.Y * 0.2f)) continue;
            int V(int v)
            {
                if (mapa.TryGetValue(v, out int i)) return i;
                Vector3 fora = Vector3.Normalize(p.Pos[v] - cab.Centro);
                float desce = estilo == "cheia" ? comprimento * MathF.Max(0, (cab.Centro.Y - p.Pos[v].Y) / cab.Raio.Y) : 0;
                return mapa[v] = m.V(p.Pos[v] + fora * (0.006f + 0.25f * comprimento) - new Vector3(0, desce, 0));
            }
            m.T.Add((V(a), V(b), V(c)));
            m.Cor.Add(cor * (t % 3 == 0 ? 0.9f : 1f));
        }
        if (m.T.Count == 0 && estilo is "bigode" or "costeletas")
        {
            // o rosto tem poucos triângulos ali (a cabeça de caixa dos prontos): a peça sai da caixa da cabeça
            Vector3 c = cab.Centro, r = cab.Raio;
            float frente = c.Z + r.Z + 0.006f;
            if (estilo == "bigode")
            {
                float y = e.Regiao("Boca") is int ib and >= 0 ? e.Regioes[ib].Centro.Y + 0.25f * e.Regioes[ib].Raio : c.Y - 0.45f * r.Y;
                float l = 0.45f * r.X, alt = 0.06f * r.Y;
                int a0 = m.V(new Vector3(c.X - l, y - alt * 2, frente - 0.01f)), a1 = m.V(new Vector3(c.X, y, frente)), a2 = m.V(new Vector3(c.X + l, y - alt * 2, frente - 0.01f));
                int b0 = m.V(new Vector3(c.X - l, y - alt * 3, frente - 0.01f)), b1 = m.V(new Vector3(c.X, y - alt * 1.5f, frente)), b2 = m.V(new Vector3(c.X + l, y - alt * 3, frente - 0.01f));
                m.Quad(a0, a1, b1, b0, cor, false);
                m.Quad(a1, a2, b2, b1, cor, true);
            }
            else
            {
                foreach (float lado in new[] { -1f, 1f })
                {
                    float x = c.X + lado * (r.X + 0.004f), z0 = c.Z + 0.05f * r.Z, z1 = c.Z + 0.35f * r.Z;
                    int a = m.V(new Vector3(x, c.Y + 0.1f * r.Y, z0)), b = m.V(new Vector3(x, c.Y + 0.1f * r.Y, z1));
                    int d = m.V(new Vector3(x, c.Y - 0.55f * r.Y, z1)), f = m.V(new Vector3(x, c.Y - 0.55f * r.Y, z0));
                    if (lado > 0) m.Quad(a, b, d, f, cor, false);
                    else m.Quad(a, f, d, b, cor, false);
                }
            }
        }
        if (m.T.Count == 0) throw new IaException("O rosto não tem triângulos onde pôr a barba.");
        Prender(p, m, "Barba", "barba", FaixaCor.Cabelo);
    }

    /// <summary>As sobrancelhas pintadas na textura (ou na cor dos vértices, sem textura), na faixa do cabelo.</summary>
    public static void PorSobrancelhas(PersonagemEditavel p, string estilo, Vector3 cor)
    {
        if (!Sobrancelhas.Contains(estilo)) throw new IaException($"\"{estilo}\" não é um estilo de sobrancelha ({string.Join(", ", Sobrancelhas)}).");
        if (estilo == "nenhuma") return;
        float forca = estilo switch { "fina" => 0.5f, "grossa" => 0.95f, _ => 0.75f };
        Pintar(p, ["SobrancelhaE", "SobrancelhaD"], cor, forca, FaixaCor.Cabelo, raio: estilo == "grossa" ? 1.3f : estilo == "fina" ? 0.7f : 1f);
    }

    /// <summary>As rugas da idade (0 a 1): linhas mais escuras na testa e em volta dos olhos.</summary>
    public static void Idade(PersonagemEditavel p, float idade)
    {
        idade = Math.Clamp(idade, 0, 1);
        if (idade <= 0) return;
        Pintar(p, ["Testa", "OlhoE", "OlhoD"], new Vector3(0.25f, 0.18f, 0.14f), 0.25f * idade, null, linhas: true);
    }

    /// <summary>
    /// Pinta as regiões na textura: os texels dos triângulos com peso na região se misturam com a cor pela força (vezes o
    /// peso). <paramref name="faixa"/>: os texels pintados com força passam para essa faixa da paleta (a barba e as
    /// sobrancelhas mudam junto com o cabelo). Sem textura, muda a cor dos vértices.
    /// </summary>
    public static void Pintar(PersonagemEditavel p, string[] regioes, Vector3 cor, float forca, FaixaCor? faixa, float raio = 1, bool linhas = false, string[]? poupar = null)
    {
        EsqueletoEditado e = p.Edicao;
        var w = new float[p.Pos.Count];
        foreach (string r in regioes)
        {
            int i = e.Regiao(r);
            if (i < 0) continue;
            RegiaoEditada rg = e.Regioes[i];
            HashSet<int> sub = e.Descendentes(rg.Osso);
            for (int v = 0; v < w.Length; v++)
            {
                float dd = Vector3.Distance(p.Pos[v], rg.Centro) / (rg.Raio * raio);
                if (dd >= 1) continue;
                float s = 0;
                var (os, ps) = e.Pesos[v];
                for (int k = 0; k < os.Length; k++)
                    if (sub.Contains(os[k])) s += ps[k];
                float x = 1 - dd;
                w[v] = MathF.Max(w[v], s * x * x * (3 - 2 * x));
            }
        }
        if (poupar != null)
            foreach (string r in poupar)
                if (e.Regiao(r) is int i and >= 0)
                {
                    RegiaoEditada rg = e.Regioes[i];
                    for (int v = 0; v < w.Length; v++)
                        if (Vector3.Distance(p.Pos[v], rg.Centro) < rg.Raio * 0.45f) w[v] = 0;
                }
        if (p.Textura == null)
        {
            for (int v = 0; v < w.Length; v++) p.Cor[v] = Vector3.Lerp(p.Cor[v], cor, forca * w[v]);
            return;
        }
        using SKBitmap bmp = SKBitmap.Decode(p.Textura);
        int lado = bmp.Width;
        p.FaixaTexel ??= new byte[lado * lado];
        if (p.FaixaTexel.Length != lado * lado) p.FaixaTexel = new byte[lado * lado];
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] is not { } s) continue;
            var (a, b, c) = p.Tris[t];
            float wa = w[a], wb = w[b], wc = w[c];
            if (wa + wb + wc <= 0) continue;
            Vector2 A = s[0] * lado, B = s[1] * lado, C = s[2] * lado;
            float area = (B.X - A.X) * (C.Y - A.Y) - (C.X - A.X) * (B.Y - A.Y);
            PaletaFaixas.Rasterizar(A, B, C, lado, (x, y) =>
            {
                // o peso no texel: a mistura dos pesos dos 3 cantos (as coordenadas do triângulo)
                float qx = x + 0.5f, qy = y + 0.5f, l0 = 1f / 3, l1 = 1f / 3;
                if (MathF.Abs(area) > 1e-6f)
                {
                    l0 = ((B.X - qx) * (C.Y - qy) - (C.X - qx) * (B.Y - qy)) / area;
                    l1 = ((C.X - qx) * (A.Y - qy) - (A.X - qx) * (C.Y - qy)) / area;
                }
                float wt = Math.Clamp(l0 * wa + l1 * wb + (1 - l0 - l1) * wc, 0, 1);
                if (linhas && ((y / 2) % 3) != 0) wt = 0; // as rugas: faixas finas
                float k = forca * wt;
                if (k <= 0.01f) return;
                SKColor o = bmp.GetPixel(x, y);
                Vector3 v = Vector3.Lerp(new Vector3(o.Red, o.Green, o.Blue) / 255f, cor, k) * 255;
                bmp.SetPixel(x, y, new SKColor((byte)v.X, (byte)v.Y, (byte)v.Z, o.Alpha));
                if (faixa is { } f && k > 0.3f) p.FaixaTexel[y * lado + x] = (byte)(f + 1);
            });
        }
        using SKImage im = SKImage.FromBitmap(bmp);
        using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
        p.Textura = d.ToArray();
        p.TexturaMudou();
    }

    // ------------------------------------------------------------------ a malha das peças

    /// <summary>Uma malha de peça em construção (no espaço do personagem).</summary>
    private sealed class Malha
    {
        public readonly List<Vector3> P = [];
        public readonly List<(int, int, int)> T = [];
        public readonly List<Vector3> Cor = [];
        public readonly List<Vector2[]?> Uv = []; // as mechas (DT-230), por triângulo

        public int V(Vector3 q)
        {
            P.Add(q);
            return P.Count - 1;
        }

        /// <summary>O quadrado a-b-c-d (a-b em cima, d-c embaixo). Com <paramref name="coluna"/> ≥ 0 ele leva as mechas: a
        /// coluna (de 4) do desenho delas em U e de cima (V = 0) até a ponta (V = 1).</summary>
        public void Quad(int a, int b, int c, int d, Vector3 cor, bool escura, int coluna = -1)
        {
            Vector3 k = escura ? cor * 0.82f : cor;
            T.Add((a, b, c));
            Cor.Add(k);
            T.Add((a, c, d));
            Cor.Add(k);
            if (coluna < 0)
            {
                Uv.Add(null);
                Uv.Add(null);
                return;
            }
            float u0 = (coluna % 4) * 0.25f, u1 = u0 + 0.25f;
            Vector2 ua = new(u0, 0), ub = new(u1, 0), uc = new(u1, 1), ud = new(u0, 1);
            Uv.Add([ua, ub, uc]);
            Uv.Add([ua, uc, ud]);
        }
    }

    /// <summary>Um tubo de 6 lados (o rabo de cavalo, a trança em gomos), afinando até a ponta.</summary>
    private static void Tubo(Malha m, Vector3 inicio, Vector3 dir, float comprimento, float raio, float ponta, Vector3 cor, bool mechas, bool gomos = false)
    {
        dir = Vector3.Normalize(dir);
        Vector3 x = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitX).LengthSquared() > 1e-4f ? Vector3.Cross(dir, Vector3.UnitX) : Vector3.Cross(dir, Vector3.UnitZ));
        Vector3 y = Vector3.Cross(dir, x);
        const int lados = 6;
        int partes = gomos ? 8 : 4;
        int[]? antes = null;
        for (int i = 0; i <= partes; i++)
        {
            float t = (float)i / partes;
            float r = raio + (ponta - raio) * t;
            if (gomos && i % 2 == 1) r *= 0.7f;
            var anel = new int[lados];
            for (int k = 0; k < lados; k++)
            {
                float a = 2 * MathF.PI * k / lados;
                anel[k] = m.V(inicio + dir * (comprimento * t) + (x * MathF.Cos(a) + y * MathF.Sin(a)) * r);
            }
            if (antes != null)
                for (int k = 0; k < lados; k++) m.Quad(antes[k], antes[(k + 1) % lados], anel[(k + 1) % lados], anel[k], cor, mechas && (k + i) % 2 == 0);
            antes = anel;
        }
    }

    /// <summary>Uma bola de 8 × 5 (o coque).</summary>
    private static void Bola(Malha m, Vector3 centro, float raio, Vector3 cor, bool mechas)
    {
        const int nf = 8, nt = 5;
        var g = new int[nt + 1, nf];
        for (int i = 0; i <= nt; i++)
            for (int j = 0; j < nf; j++)
            {
                float th = MathF.PI * i / nt, fi = 2 * MathF.PI * j / nf;
                g[i, j] = m.V(centro + new Vector3(MathF.Sin(th) * MathF.Sin(fi), MathF.Cos(th), MathF.Sin(th) * MathF.Cos(fi)) * raio);
            }
        for (int i = 0; i < nt; i++)
            for (int j = 0; j < nf; j++) m.Quad(g[i, j], g[i, (j + 1) % nf], g[i + 1, (j + 1) % nf], g[i + 1, j], cor, mechas && j % 2 == 0);
    }

    /// <summary>Leva a malha (no espaço do personagem) para o encaixe "Cabeça" e prende.</summary>
    private static PecaPresa Prender(PersonagemEditavel p, Malha m, string nome, string tipo, FaixaCor faixa)
    {
        EncaixeEditado enc = Encaixes.Ajustar(p.Edicao).FirstOrDefault(x => x.Nome == "Cabeça") ?? throw new IaException("Este personagem não tem o encaixe da cabeça.");
        Matrix4x4.Invert(enc.Espaco, out Matrix4x4 inv);
        var peca = new PecaPresa
        {
            Nome = nome, Encaixe = "Cabeça", Tipo = tipo, Faixa = faixa,
            Pos = [.. m.P.Select(q => Vector3.Transform(q, inv))], Tris = [.. m.T], CorTri = [.. m.Cor],
            Mechas = m.Uv.Count == m.T.Count && m.Uv.Any(u => u != null) ? [.. m.Uv] : null,
        };
        p.Pecas.RemoveAll(x => x.Tipo == tipo);
        p.Pecas.Add(peca);
        return peca;
    }
}
