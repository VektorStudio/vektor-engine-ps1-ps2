using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.Filme3d;

/// <summary>Um quadro da análise: os ângulos das juntas (graus), os pés (no espaço da cena) e o contato de cada pé com o chão.</summary>
/// <param name="T">O tempo do quadro desde o começo do corte (s).</param>
/// <param name="Joelho">A dobra do joelho esquerdo e do direito (0 = a perna esticada).</param>
/// <param name="Quadril">A dobra do quadril (a coxa para a frente do tronco: +; para trás: −), esquerdo e direito.</param>
/// <param name="Cotovelo">A dobra do cotovelo esquerdo e do direito (0 = o braço esticado).</param>
/// <param name="Pe">O tornozelo esquerdo e o direito (metros, no espaço da cena, com o chão em Y = 0).</param>
/// <param name="Apoio">O pé esquerdo e o direito estão no chão?</param>
public sealed record QuadroAnalise(double T, float[] Joelho, float[] Quadril, float[] Cotovelo, Vector3[] Pe, bool[] Apoio);

/// <summary>O resumo da análise (o que a aba e o <c>ps1cli filme3d analise</c> mostram).</summary>
public sealed record ResumoAnalise(
    int Quadros, double Segundos, int Passos, double PassosPorMinuto,
    float[] JoelhoMax, float[] QuadrilAmplitude, float[] CotoveloMax,
    double[] ApoioPct, double[] DeslizeMax, double Tremor, double SemCorpoPct, bool NoLugar = true)
{
    /// <summary>A diferença entre a dobra máxima do joelho esquerdo e a do direito (graus): o mancar.</summary>
    public float AssimetriaJoelho => MathF.Abs(JoelhoMax[0] - JoelhoMax[1]);

    public string Texto()
    {
        var ci = CultureInfo.InvariantCulture;
        string Par(float[] v) => string.Create(ci, $"E {v[0]:0} / D {v[1]:0}");
        string ParD(double[] v, string f) => string.Create(ci, $"E {v[0].ToString(f, ci)} / D {v[1].ToString(f, ci)}");
        string arrasta = NoLugar
            ? "o pé de apoio arrastando: só com o ator andando de verdade (sem a translação do quadril, ele parece ir para trás como numa esteira). "
            : string.Create(ci, $"o pé de apoio arrastando, no máximo: {ParD(DeslizeMax, "0.00")} m/s. ");
        return string.Create(ci, $"{Quadros} quadros ({Segundos:0.00} s); {Passos} passos ({PassosPorMinuto:0} por minuto). ")
            + string.Create(ci, $"Joelho, dobra máxima: {Par(JoelhoMax)} graus (diferença {AssimetriaJoelho:0}). Quadril, ida e volta: {Par(QuadrilAmplitude)} graus. ")
            + string.Create(ci, $"Cotovelo, dobra máxima: {Par(CotoveloMax)} graus. Pé no chão: {ParD(ApoioPct, "0")} % do tempo; ")
            + arrasta
            + string.Create(ci, $"Tremor: {Tremor * 100:0.0} cm/s² (a mudança de velocidade que sobra nos pontos parados); sem o corpo em {SemCorpoPct:0} % dos quadros.");
    }
}

/// <summary>
/// 31/10 (item A da captura): a análise do movimento capturado, como os programas de captura de laboratório mostram (o
/// esqueleto de frente e de lado, a trajetória dos pés, os ângulos das juntas, o pé no chão): para ver se a tomada presta
/// antes de gastar a RAM do console com ela. Lê o filme já assado (<see cref="Filme3dAssado"/>: o corte, o filtro 1€ e a
/// grade do console), no espaço da cena (metros, o Y para cima, o ator olhando +Z, a esquerda dele em +X).
/// <para>
/// O que é medida e o que é escolha: os ângulos são a geometria dos pontos (o ângulo entre os dois segmentos da junta). O
/// chão é o tornozelo mais baixo do corte inteiro; o pé está "no chão" quando o tornozelo fica a até
/// <see cref="AlturaApoio"/> dele e anda a menos de <see cref="VelocidadeApoio"/> (os mesmos 6 cm e 0,15 m/s do
/// <see cref="Ps2.Captura.PeTravado"/>, que trava o pé no build). Sem a translação do quadril (o ator no lugar, DT-334)
/// o pé de apoio parece andar para trás junto com a esteira: o "arrastando" só vale com o ator andando de verdade.
/// </para>
/// </summary>
public static class AnaliseMovimento
{
    public const float AlturaApoio = 0.06f;
    public const float VelocidadeApoio = 0.15f;

    // a árvore de 32 pontos do app (Esqueleto32.deMediaPipe)
    private const int Pelve = 0, Pescoco = 3;
    private static readonly int[] Ombro = [5, 12], Cotovelo = [6, 13], Pulso = [7, 14];
    private static readonly int[] Quadril = [18, 22], Joelho = [19, 23], Tornozelo = [20, 24];

    /// <summary>O ângulo (graus) entre os segmentos a→b e b→c: 0 = em linha reta (a junta esticada).</summary>
    public static float Dobra(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 u = b - a, v = c - b;
        if (u.LengthSquared() < 1e-12f || v.LengthSquared() < 1e-12f) return 0;
        float cos = Math.Clamp(Vector3.Dot(Vector3.Normalize(u), Vector3.Normalize(v)), -1f, 1f);
        return MathF.Acos(cos) * 180f / MathF.PI;
    }

    /// <summary>
    /// A dobra do quadril no plano do lado (o de Y e Z): o ângulo da coxa com o tronco, + com a coxa para a frente (+Z)
    /// do tronco. O tronco é o pescoço → a pelve (para baixo).
    /// </summary>
    public static float DobraQuadril(Vector3 pelve, Vector3 pescoco, Vector3 quadril, Vector3 joelho)
    {
        Vector2 tronco = new(pelve.Z - pescoco.Z, pelve.Y - pescoco.Y), coxa = new(joelho.Z - quadril.Z, joelho.Y - quadril.Y);
        if (tronco.LengthSquared() < 1e-12f || coxa.LengthSquared() < 1e-12f) return 0;
        // o giro do tronco até a coxa no plano (Z, Y): com o tronco para baixo (0, −1), a coxa para a frente (sen a, −cos a)
        // dá o produto vetorial sen a > 0
        float a = MathF.Atan2(tronco.X * coxa.Y - tronco.Y * coxa.X, Vector2.Dot(tronco, coxa));
        return a * 180f / MathF.PI;
    }

    /// <summary>
    /// Analisa o filme: os quadros (com o corpo) e o resumo. <paramref name="quadril"/> é a posição do quadril de cada
    /// quadro na cena (o ator andando, DT-334); nulo = o ator no lugar (o quadril parado na origem).
    /// </summary>
    public static (List<QuadroAnalise> Quadros, ResumoAnalise Resumo) Analisar(Filme3dAssado a, IReadOnlyList<Vector3>? quadril = null)
    {
        var r = new List<QuadroAnalise>(a.Quadros.Count);
        int semCorpo = 0;
        // 31/10 (DT-334): o quadril medido pela imagem (na escala do ator: o Desloca vem na do personagem)
        if (quadril == null && a.TemTranslacao)
            quadril = [.. a.Quadros.Select(q => a.Escala > 0 ? q.Desloca / a.Escala : q.Desloca)];
        Vector3 Q(int k) => quadril != null && k < quadril.Count ? quadril[k] : Vector3.Zero;
        // o chão: o tornozelo mais baixo do corte (com o quadril de cada quadro)
        float chao = float.MaxValue;
        for (int k = 0; k < a.Quadros.Count; k++)
            if (a.Quadros[k].Corpo is { } c)
                foreach (int t in Tornozelo) chao = MathF.Min(chao, c[t].Y + Q(k).Y);
        if (chao == float.MaxValue) chao = 0;
        var idx = new List<int>();
        for (int k = 0; k < a.Quadros.Count; k++)
        {
            QuadroAssado q = a.Quadros[k];
            if (q.Corpo is not { } c)
            {
                semCorpo++;
                continue;
            }
            float[] joelho = new float[2], quad = new float[2], cot = new float[2];
            var pe = new Vector3[2];
            for (int l = 0; l < 2; l++)
            {
                joelho[l] = Dobra(c[Quadril[l]], c[Joelho[l]], c[Tornozelo[l]]);
                quad[l] = DobraQuadril(c[Pelve], c[Pescoco], c[Quadril[l]], c[Joelho[l]]);
                cot[l] = Dobra(c[Ombro[l]], c[Cotovelo[l]], c[Pulso[l]]);
                pe[l] = c[Tornozelo[l]] + Q(k) - new Vector3(0, chao, 0);
            }
            r.Add(new QuadroAnalise(q.T, joelho, quad, cot, pe, new bool[2]));
            idx.Add(k);
        }
        // o apoio pela altura e pela velocidade (a diferença centrada; nas pontas, a de um lado)
        var desliza = new double[2];
        var apoioN = new int[2];
        for (int i = 0; i < r.Count; i++)
        {
            for (int l = 0; l < 2; l++)
            {
                int i0 = Math.Max(0, i - 1), i1 = Math.Min(r.Count - 1, i + 1);
                double dt = r[i1].T - r[i0].T;
                Vector3 d = r[i1].Pe[l] - r[i0].Pe[l];
                double vel = dt > 1e-9 ? new Vector2(d.X, d.Z).Length() / dt : 0;
                double velY = dt > 1e-9 ? MathF.Abs(d.Y) / dt : 0;
                bool baixo = r[i].Pe[l].Y <= AlturaApoio;
                r[i].Apoio[l] = baixo && velY < VelocidadeApoio;
                if (!r[i].Apoio[l]) continue;
                apoioN[l]++;
                desliza[l] = Math.Max(desliza[l], vel);
            }
        }
        // o tremor: a aceleração média que sobra no pescoço e na pelve (os pontos que mexem devagar)
        double tremor = 0;
        int nt = 0;
        for (int i = 1; i + 1 < r.Count; i++)
        {
            double h0 = r[i].T - r[i - 1].T, h1 = r[i + 1].T - r[i].T;
            if (h0 <= 1e-9 || h1 <= 1e-9) continue;
            Vector3[] c0 = a.Quadros[idx[i - 1]].Corpo!, c1 = a.Quadros[idx[i]].Corpo!, c2 = a.Quadros[idx[i + 1]].Corpo!;
            foreach (int p in (int[])[Pescoco, 1, 2])
            {
                Vector3 acc = ((c2[p] - c1[p]) / (float)h1 - (c1[p] - c0[p]) / (float)h0) / (float)((h0 + h1) / 2);
                tremor += acc.Length();
                nt++;
            }
        }
        List<double> passos = Filme3dExportar.Passos(a);
        double seg = a.Segundos;
        float Max(Func<QuadroAnalise, float> f) => r.Count == 0 ? 0 : r.Max(f);
        float Amp(Func<QuadroAnalise, float> f) => r.Count == 0 ? 0 : r.Max(f) - r.Min(f);
        var resumo = new ResumoAnalise(
            a.Quadros.Count, seg, passos.Count, seg > 0 ? passos.Count * 60.0 / seg : 0,
            [Max(x => x.Joelho[0]), Max(x => x.Joelho[1])], [Amp(x => x.Quadril[0]), Amp(x => x.Quadril[1])], [Max(x => x.Cotovelo[0]), Max(x => x.Cotovelo[1])],
            [r.Count == 0 ? 0 : 100.0 * apoioN[0] / r.Count, r.Count == 0 ? 0 : 100.0 * apoioN[1] / r.Count], desliza,
            nt == 0 ? 0 : tremor / nt, a.Quadros.Count == 0 ? 0 : 100.0 * semCorpo / a.Quadros.Count, quadril == null);
        return (r, resumo);
    }
}
