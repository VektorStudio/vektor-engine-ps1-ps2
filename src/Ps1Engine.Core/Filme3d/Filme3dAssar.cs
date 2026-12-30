using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>Um quadro do filme já na grade do console e no espaço da cena (metros, Y para cima, o ator olhando +Z).</summary>
/// <param name="T">O tempo do quadro desde o começo do corte (s).</param>
/// <param name="Corpo">Os 32 pontos com a origem no quadril (nulo = sem corpo em toda a tomada).</param>
/// <param name="Vis">A visibilidade de cada ponto (0 = não vale).</param>
/// <param name="MaoE">Os 21 pontos da mão esquerda (a origem no meio da mão; nulo = sem a mão nesse trecho).</param>
/// <param name="Feicoes">As feições na ordem de <see cref="Filme3dAssado.Nomes"/> (NaN = sem medida).</param>
/// <param name="CamPos">A câmera virtual: a posição e o alvo no espaço da âncora (os pés do ator na origem), já na escala do personagem.</param>
/// <param name="Desloca">31/10 (DT-334): quanto o quadril andou desde o começo do corte (no espaço da cena, na escala do personagem); zero com o ator no lugar.</param>
public sealed record QuadroAssado(double T, Vector3[]? Corpo, float[] Vis, Vector3[]? MaoE, Vector3[]? MaoD, float[]? Feicoes, Vector3 CamPos, Vector3 CamAlvo,
    Vector3 Desloca = default);

/// <summary>A tomada cortada e reamostrada para a grade do console (<see cref="Filme3dAssar.Assar"/>).</summary>
public sealed class Filme3dAssado
{
    public required GradeDeTempo Grade { get; init; }

    /// <summary>Quantos quadros do console cada quadro do filme dura (2: 29,97 por segundo no NTSC, a metade da TV, o mesmo
    /// passo dos clipes dos dois consoles, que avançam pelos quadros de vídeo passados).</summary>
    public required int Passo { get; init; }

    public required IReadOnlyList<string> Nomes { get; init; }
    public required List<QuadroAssado> Quadros { get; init; }
    public required int TaxaAudio { get; init; }

    /// <summary>A primeira amostra do áudio do corte (no relógio da tomada, a contar do primeiro quadro).</summary>
    public required long AmostraInicio { get; init; }

    /// <summary>As amostras do áudio do corte (o mesmo tempo dos quadros).</summary>
    public required long Amostras { get; init; }

    /// <summary>A escala da câmera: a altura do personagem ÷ a do ator (a câmera fica no mesmo enquadramento).</summary>
    public required float Escala { get; init; }

    public required bool TemCamera { get; init; }

    /// <summary>O campo de visão vertical do celular na tomada (radianos, a imagem em pé), pela lente que o ARCore deu
    /// (fx, fy e o tamanho da imagem do sensor); nulo sem a lente. O MP4 usa ele (o enquadramento de quem filmou).</summary>
    public float? CampoDaLente { get; init; }

    /// <summary>31/10 (DT-334): o quadril anda (os quadros têm o <see cref="QuadroAssado.Desloca"/> medido pela imagem).</summary>
    public bool TemTranslacao { get; init; }

    /// <summary>A distância do celular ao quadril no começo do corte medida pela imagem (m); nula sem a medida.</summary>
    public float? DistanciaMedida { get; init; }

    public List<string> Avisos { get; init; } = [];

    public double QuadrosPorSegundo => Grade.QuadrosPorSegundo / Passo;

    /// <summary>O tempo exato do quadro k do filme (pela grade do console, em inteiros).</summary>
    public double TempoDoQuadro(int k) => Grade.TempoDoQuadro((long)k * Passo);

    public double Segundos => Quadros.Count == 0 ? 0 : TempoDoQuadro(Quadros.Count);
}

/// <summary>
/// Assar uma tomada (item 54c): o corte pelo relógio do áudio, o filtro 1€ (o mesmo da captura), a reamostragem para a
/// grade do console (59,94 Hz no NTSC, 50 Hz no PAL, pela taxa real do áudio, <see cref="GradeDeTempo"/>) e a passagem do
/// espaço da câmera do celular para o espaço da cena.
/// <para>
/// Os eixos: o app grava o corpo e as mãos como o MediaPipe dá, em metros com a origem no quadril, na imagem já girada
/// para ficar em pé (<c>rotacao_graus</c> da tomada), com Y para cima e +Z saindo da tela. O ARCore dá a pose da câmera
/// física (a imagem do sensor, deitada), olhando para −Z. No mundo do ARCore: p = Q_cam · Rz(rotação) · p_imagem. A cena
/// tem a origem nos pés do ator no começo, o Y para cima (o do ARCore, pela gravidade) e o celular do primeiro quadro no
/// eixo +Z (o ator, de frente para a câmera, olha +Z, como os personagens do jogo). Sem o ARCore, o celular é suposto
/// parado e reto (a imagem em pé já é o mundo).
/// </para>
/// <para>
/// O que o celular não mede (as correções do item 54): a distância até o ator (<see cref="Filme3dDef.DistanciaM"/>,
/// medida na hora de filmar) e o andar do ator pela sala. Desde 31/10 (DT-334), a tomada com os pontos na imagem e a
/// lente do ARCore mede os dois (<see cref="QuadrilPelaImagem"/>): o quadril de cada quadro vai para o
/// <see cref="QuadroAssado.Desloca"/> e a distância do começo, para a câmera. Sem eles, o ator anda no lugar.
/// </para>
/// </summary>
public static class Filme3dAssar
{
    /// <summary>As 52 feições do Face Landmarker na ordem do app (<c>Feicoes52.NOMES</c> do <c>Filme3d.kt</c>).</summary>
    public static readonly string[] Feicoes52 =
    [
        "_neutral", "browDownLeft", "browDownRight", "browInnerUp", "browOuterUpLeft", "browOuterUpRight", "cheekPuff",
        "cheekSquintLeft", "cheekSquintRight", "eyeBlinkLeft", "eyeBlinkRight", "eyeLookDownLeft", "eyeLookDownRight",
        "eyeLookInLeft", "eyeLookInRight", "eyeLookOutLeft", "eyeLookOutRight", "eyeLookUpLeft", "eyeLookUpRight", "eyeSquintLeft",
        "eyeSquintRight", "eyeWideLeft", "eyeWideRight", "jawForward", "jawLeft", "jawOpen", "jawRight", "mouthClose",
        "mouthDimpleLeft", "mouthDimpleRight", "mouthFrownLeft", "mouthFrownRight", "mouthFunnel", "mouthLeft",
        "mouthLowerDownLeft", "mouthLowerDownRight", "mouthPressLeft", "mouthPressRight", "mouthPucker", "mouthRight",
        "mouthRollLower", "mouthRollUpper", "mouthShrugLower", "mouthShrugUpper", "mouthSmileLeft", "mouthSmileRight",
        "mouthStretchLeft", "mouthStretchRight", "mouthUpperUpLeft", "mouthUpperUpRight", "noseSneerLeft", "noseSneerRight",
    ];

    /// <summary>Os pontos dos pés na árvore de 32 (calcanhar e ponta dos dois pés): o chão é o mais baixo deles.</summary>
    public static readonly int[] PontosDosPes = [20, 21, 24, 25];

    /// <summary>31/10 (DT-334): a tomada tem o que mede o quadril (a lente e quadros com o corpo e os pontos na imagem)?</summary>
    public static bool MedeOQuadril(Psmov3d t) =>
        QuadrilPelaImagem.Lente(t) != null && t.Quadros.Count(q => q.Corpo != null && q.Imagem != null) >= 2;

    /// <summary>
    /// O campo de visão vertical da imagem em pé pela lente da tomada (o "lente" do JSON: fx, fy em pixels e a largura e a
    /// altura da imagem do sensor). Com a imagem girada 90° ou 270°, a vertical em pé é a largura do sensor: 2·atan(largura
    /// / 2fx); senão 2·atan(altura / 2fy). Nulo sem a lente.
    /// </summary>
    public static float? CampoDaLente(Psmov3d t)
    {
        try
        {
            using JsonDocument d = JsonDocument.Parse(t.TomadaJson.Length > 0 ? t.TomadaJson : "{}");
            if (!d.RootElement.TryGetProperty("lente", out JsonElement l)) return null;
            double fx = l.GetProperty("fx").GetDouble(), fy = l.GetProperty("fy").GetDouble(), w = l.GetProperty("largura").GetDouble(), h = l.GetProperty("altura").GetDouble();
            int rot = InfoDaTomada(t).RotacaoGraus;
            bool deitada = ((rot % 180) + 180) % 180 == 90;
            double f = deitada ? fx : fy, lado = deitada ? w : h;
            return f > 0 && lado > 0 ? (float)(2 * Math.Atan(lado / 2 / f)) : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>O que a tomada diz de si (o JSON do bloco "TOMA"): a altura do ator e o giro da imagem.</summary>
    public static (float AlturaAtorM, int RotacaoGraus) InfoDaTomada(Psmov3d t)
    {
        float altura = 0;
        int rot = 0;
        try
        {
            using JsonDocument d = JsonDocument.Parse(t.TomadaJson.Length > 0 ? t.TomadaJson : "{}");
            if (d.RootElement.TryGetProperty("altura_ator_m", out JsonElement a) && a.TryGetDouble(out double av)) altura = (float)av;
            if (d.RootElement.TryGetProperty("rotacao_graus", out JsonElement r) && r.TryGetInt32(out int rv)) rot = rv;
        }
        catch (JsonException)
        {
        }
        return (altura, rot);
    }

    /// <summary>
    /// Corta e reamostra a tomada para a grade do console. <paramref name="alturaPersonagem"/> é a do personagem que vai
    /// receber o filme (a câmera é levada para a escala dele). Lança se o corte ou a distância não valem.
    /// </summary>
    public static Filme3dAssado Assar(Psmov3d t, Filme3dDef f, ModoVideo modo, float alturaPersonagem = Ps2.Ps2Personagem.Altura, int passo = 2)
    {
        if (t.Quadros.Count < 2) throw new InvalidDataException("a tomada tem menos de 2 quadros");
        ArgumentOutOfRangeException.ThrowIfLessThan(passo, 1);
        var grade = new GradeDeTempo(modo);
        var avisos = new List<string>();
        long a0 = t.Quadros[0].Amostra;
        double[] tq = [.. t.Quadros.Select(q => (double)(q.Amostra - a0) / t.TaxaAudio)];
        double fimTomada = tq[^1];
        double ini = f.Inicio, fim = f.Fim > 0 ? f.Fim : fimTomada;
        if (ini < 0 || fim <= ini || fim > fimTomada + 1e-6) throw new ArgumentException($"o corte {ini:0.###}–{fim:0.###} s não cabe na tomada (0–{fimTomada:0.###} s)");
        // os quadros do filme: k·passo quadros do console depois do começo, enquanto couberem no corte
        int n = 0;
        while (ini + grade.TempoDoQuadro((long)n * passo) <= fim + 1e-9) n++;
        var (alturaAtor, rotacao) = InfoDaTomada(t);
        float escala = alturaAtor > 0 ? alturaPersonagem / alturaAtor : 1f;
        if (alturaAtor <= 0) avisos.Add("a tomada não diz a altura do ator: a câmera fica na escala da pessoa.");

        // as partes de cada quadro da tomada; o filtro 1€ no tempo da tomada, antes de reamostrar, para a frente e depois
        // para trás (o filme é gravado inteiro: as duas passadas cancelam o atraso do filtro, que de outro jeito deixaria o
        // corpo ~0,16 s atrás do áudio)
        int nf = t.Nomes.Count;
        var corpo = new Vector3[t.Quadros.Count][];
        var vis = new float[t.Quadros.Count][];
        var maoE = new Vector3[t.Quadros.Count][];
        var maoD = new Vector3[t.Quadros.Count][];
        var fe = new float[t.Quadros.Count][];
        for (int i = 0; i < t.Quadros.Count; i++)
        {
            QuadroFilme3d q = t.Quadros[i];
            if (q.Corpo != null)
            {
                corpo[i] = [.. q.Corpo.Select(x => x.P)];
                vis[i] = [.. q.Corpo.Select(x => x.Vis)];
            }
            if (q.MaoEsquerda != null) maoE[i] = [.. q.MaoEsquerda];
            if (q.MaoDireita != null) maoD[i] = [.. q.MaoDireita];
            if (q.Feicoes != null) fe[i] = [.. q.Feicoes];
        }
        // 31/10 (DT-334): o quadril no espaço da câmera do app em cada quadro (o mesmo eixo do corpo), pela imagem e a lente
        var quad = new Vector3[t.Quadros.Count][];
        LenteEmPe? lente = f.AtorAnda ? QuadrilPelaImagem.Lente(t) : null;
        if (lente is { } ln)
            for (int i = 0; i < t.Quadros.Count; i++)
                if (t.Quadros[i] is { Corpo: { } c, Imagem: { } im } && QuadrilPelaImagem.Medir(c, im, ln) is { } tq0)
                    quad[i] = [tq0];
        bool anda = quad.Count(x => x != null) >= 2;
        if (f.AtorAnda && !anda && t.Quadros.Any(q => q.Corpo != null))
            avisos.Add(lente == null ? "a tomada não tem a lente do ARCore: o ator anda no lugar (o quadril fica na âncora)."
                : "a tomada não tem os pontos na imagem (o app antigo) ou eles não fecham a conta: o ator anda no lugar.");
        if (f.Suavizar)
        {
            if (anda) SemAtraso(quad, tq, 1, t.Fps, f.SuavizarCorte, f.SuavizarBeta);
            SemAtraso(corpo, tq, 32, t.Fps, f.SuavizarCorte, f.SuavizarBeta);
            SemAtraso(maoE, tq, 21, t.Fps, f.SuavizarCorte, f.SuavizarBeta);
            SemAtraso(maoD, tq, 21, t.Fps, f.SuavizarCorte, f.SuavizarBeta);
            SemAtraso(fe, tq, nf, t.Fps, f.SuavizarCorte, f.SuavizarBeta);
        }

        // a câmera do celular (o ARCore), o giro da imagem e o espaço da cena
        bool arcore = t.ModoCamera == Psmov3d.CameraArCore && t.Quadros.Any(q => q.Camera != null);
        Quaternion rz = arcore ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rotacao * MathF.PI / 180f) : Quaternion.Identity;
        int primeiraCam = arcore ? t.Quadros.ToList().FindIndex(q => q.Camera != null) : -1;
        (Vector3 P, Quaternion Q) Cam(double tt)
        {
            if (!arcore) return (Vector3.Zero, Quaternion.Identity);
            int k0 = -1, k1 = -1;
            for (int i = 0; i < t.Quadros.Count; i++)
            {
                if (t.Quadros[i].Camera == null) continue;
                if (tq[i] <= tt) k0 = i;
                if (tq[i] >= tt && k1 < 0) k1 = i;
            }
            if (k0 < 0) k0 = k1;
            if (k1 < 0) k1 = k0;
            var (p0, q0) = t.Quadros[k0].Camera!.Value;
            var (p1, q1) = t.Quadros[k1].Camera!.Value;
            float a = tq[k1] > tq[k0] ? (float)((tt - tq[k0]) / (tq[k1] - tq[k0])) : 0f;
            return (Vector3.Lerp(p0, p1, a), Quaternions(q0, q1, a));
        }
        float dist = f.DistanciaM ?? 0;
        bool camCelular = f.Camera == CameraFilme.Celular;
        var (c0p, c0q) = Cam(ini);
        if (primeiraCam >= 0 && tq[primeiraCam] > ini + 1e-9) avisos.Add($"o ARCore começou a rastrear em {tq[primeiraCam]:0.##} s: antes disso a câmera fica na primeira pose.");
        // o quadril no mundo do ARCore (sem o ARCore, o da câmera parada): a câmera mais o quadril visto por ela
        Vector3 Quadril(double tt)
        {
            var (a, b, fr) = Vizinhos(quad, tq, tt);
            Vector3 v = Vector3.Lerp(quad[a][0], quad[b][0], fr);
            var (cp, cq) = Cam(tt);
            return cp + Vector3.Transform(v, Quaternion.Normalize(cq * rz));
        }
        Vector3 quadril0 = anda ? Quadril(ini) : c0p + Vector3.Transform(new Vector3(0, 0, -Math.Max(dist, 0)), c0q);
        float? medida = anda ? (c0p - quadril0).Length() : null;
        if (!(dist > 0) && medida is { } md0) dist = md0;
        if (camCelular && !(dist > 0)) throw new ArgumentException("a câmera pelo celular precisa da distância do celular ao ator (DistanciaM): esta tomada não tem os pontos na imagem com a lente");
        Vector3 rel0 = c0p - quadril0;
        float psi = (arcore || anda) && rel0.X * rel0.X + rel0.Z * rel0.Z > 1e-10f ? MathF.Atan2(rel0.X, rel0.Z) : 0f;
        Quaternion paraCena = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -psi);
        Quaternion Giro(double tt) => Quaternion.Normalize(paraCena * Cam(tt).Q * rz);

        // o chão: o pé mais baixo no começo do corte (o quadril fica a essa altura acima dos pés)
        Vector3[]? corpoIni = Amostrar(corpo, vis, tq, ini, out float[] visIni);
        float quadrilAltura = 0;
        if (corpoIni != null)
        {
            Quaternion g0 = Giro(ini);
            quadrilAltura = -PontosDosPes.Where(k => visIni[k] > 0).Select(k => Vector3.Transform(corpoIni[k], g0).Y).DefaultIfEmpty(0).Min();
        }
        if (quadrilAltura <= 0)
        {
            quadrilAltura = 0.53f * (alturaAtor > 0 ? alturaAtor : alturaPersonagem); // Winter (2009), Fig. 4.1: o trocânter a 0,530 H
            avisos.Add("os pés não aparecem no começo do corte: o quadril fica na altura do trocânter da tabela de Winter (0,530 da altura).");
        }

        var quadros = new List<QuadroAssado>(n);
        for (int k = 0; k < n; k++)
        {
            double tk = grade.TempoDoQuadro((long)k * passo);
            double tt = ini + tk;
            Quaternion g = Giro(tt);
            Vector3[]? cp = Amostrar(corpo, vis, tq, tt, out float[] vk);
            if (cp != null)
            {
                Vector3 resp = Respiracao.Deslocamento(tk, 0.25f, new Vector3(0, 0.012f, 0.008f), f.Respiracao);
                for (int i = 0; i < 32; i++)
                {
                    Vector3 p = cp[i];
                    // a respiração (camada aditiva): o peito, os ombros, o pescoço e a cabeça sobem e vêm para a frente
                    if (resp != Vector3.Zero && i is >= 2 and <= 17 or >= 26) p += resp;
                    cp[i] = Vector3.Transform(p, g);
                }
            }
            Vector3[]? me = AmostrarMao(maoE, tq, tt), md = AmostrarMao(maoD, tq, tt);
            if (me != null) for (int i = 0; i < me.Length; i++) me[i] = Vector3.Transform(me[i], g);
            if (md != null) for (int i = 0; i < md.Length; i++) md[i] = Vector3.Transform(md[i], g);
            float[]? fk = AmostrarFeicoes(fe, tq, tt, nf);
            Vector3 pos, alvo;
            if (f.Camera == CameraFilme.Fixa)
            {
                pos = new Vector3(f.CameraFixa[0], f.CameraFixa[1], f.CameraFixa[2]);
                alvo = new Vector3(f.CameraFixa[3], f.CameraFixa[4], f.CameraFixa[5]);
            }
            else
            {
                var (cpos, cq) = Cam(tt);
                Vector3 frente = Vector3.Transform(new Vector3(0, 0, -Math.Max(dist, 1e-3f)), paraCena * cq);
                Vector3 p0 = Vector3.Transform(cpos - quadril0, paraCena);
                // sem ARCore (e sem o quadril medido) o celular fica no eixo +Z, na altura do quadril, olhando para ele
                if (!arcore && !anda) p0 = new Vector3(0, 0, Math.Max(dist, 1e-3f));
                pos = (p0 + new Vector3(0, quadrilAltura, 0)) * escala;
                alvo = pos + frente * escala;
            }
            Vector3 desloca = anda ? Vector3.Transform(Quadril(tt) - quadril0, paraCena) * escala : Vector3.Zero;
            quadros.Add(new QuadroAssado(tk, cp, vk, me, md, fk, pos, alvo, desloca));
        }
        long amIni = (long)Math.Round(ini * t.TaxaAudio);
        long amostras = grade.AmostraDoQuadro((long)n * passo, t.TaxaAudio);
        return new Filme3dAssado
        {
            Grade = grade, Passo = passo, Nomes = t.Nomes, Quadros = quadros, TaxaAudio = t.TaxaAudio, AmostraInicio = amIni, Amostras = amostras,
            Escala = escala, TemCamera = f.Camera != CameraFilme.Jogo, Avisos = avisos, CampoDaLente = CampoDaLente(t),
            TemTranslacao = anda, DistanciaMedida = medida,
        };
    }

    /// <summary>
    /// O filtro 1€ sem atraso (a passada para a frente e depois a para trás, nos quadros que têm a parte), ponto a ponto.
    /// O Te de cada passo é o tempo real entre os dois quadros (o celular perde quadros).
    /// </summary>
    public static void SemAtraso(Vector3[][] dados, double[] tq, int pontos, int fps, float corte, float beta)
    {
        int[] idx = [.. Enumerable.Range(0, dados.Length).Where(i => dados[i] != null)];
        if (idx.Length < 2) return;
        foreach (bool volta in (ReadOnlySpan<bool>)[false, true])
            for (int k = 0; k < pontos; k++)
            {
                var filtro = new FiltroUmEuroPonto(corte, beta);
                for (int n = 0; n < idx.Length; n++)
                {
                    int j = volta ? idx[idx.Length - 1 - n] : idx[n];
                    int antes = n == 0 ? -1 : volta ? idx[idx.Length - n] : idx[n - 1];
                    float te = antes < 0 ? 1f / Math.Max(1, fps) : (float)Math.Max(1e-4, Math.Abs(tq[j] - tq[antes]));
                    dados[j][k] = filtro.Filtrar(dados[j][k], te);
                }
            }
    }

    /// <summary>O mesmo para os valores (as feições), pulando as que vieram sem medida (NaN).</summary>
    public static void SemAtraso(float[][] dados, double[] tq, int canais, int fps, float corte, float beta)
    {
        int[] idx = [.. Enumerable.Range(0, dados.Length).Where(i => dados[i] != null)];
        if (idx.Length < 2) return;
        foreach (bool volta in (ReadOnlySpan<bool>)[false, true])
            for (int k = 0; k < canais; k++)
            {
                var filtro = new FiltroUmEuro(corte, beta);
                int antes = -1;
                for (int n = 0; n < idx.Length; n++)
                {
                    int j = volta ? idx[idx.Length - 1 - n] : idx[n];
                    if (k >= dados[j].Length || float.IsNaN(dados[j][k])) continue;
                    float te = antes < 0 ? 1f / Math.Max(1, fps) : (float)Math.Max(1e-4, Math.Abs(tq[j] - tq[antes]));
                    dados[j][k] = filtro.Filtrar(dados[j][k], te);
                    antes = j;
                }
            }
    }

    private static Quaternion Quaternions(Quaternion a, Quaternion b, float t) => Quaternios.Slerp(Quaternion.Normalize(a), Quaternion.Normalize(b), t);

    /// <summary>Os dois quadros com a parte em volta do tempo tt (ou o mais perto, nas pontas) e a fração entre eles.</summary>
    private static (int A, int B, float F) Vizinhos(Array partes, double[] tq, double tt)
    {
        int a = -1, b = -1;
        for (int i = 0; i < tq.Length; i++)
        {
            if (partes.GetValue(i) == null) continue;
            if (tq[i] <= tt + 1e-12) a = i;
            if (tq[i] >= tt - 1e-12 && b < 0) b = i;
        }
        if (a < 0) a = b;
        if (b < 0) b = a;
        float f = a >= 0 && tq[b] > tq[a] ? (float)((tt - tq[a]) / (tq[b] - tq[a])) : 0f;
        return (a, b, f);
    }

    private static Vector3[]? Amostrar(Vector3[][] corpo, float[][] vis, double[] tq, double tt, out float[] v)
    {
        var (a, b, f) = Vizinhos(corpo, tq, tt);
        v = new float[32];
        if (a < 0) return null;
        var r = new Vector3[32];
        for (int k = 0; k < 32; k++)
        {
            r[k] = Vector3.Lerp(corpo[a][k], corpo[b][k], f);
            v[k] = vis[a][k] + (vis[b][k] - vis[a][k]) * f;
        }
        return r;
    }

    /// <summary>A mão: só entre dois quadros que a têm e a menos de 0,2 s de distância (a mão que sumiu da imagem não é inventada).</summary>
    private static Vector3[]? AmostrarMao(Vector3[][] mao, double[] tq, double tt)
    {
        var (a, b, f) = Vizinhos(mao, tq, tt);
        if (a < 0 || Math.Abs(tq[a] - tt) > 0.2 && Math.Abs(tq[b] - tt) > 0.2) return null;
        var r = new Vector3[21];
        for (int k = 0; k < 21; k++) r[k] = Vector3.Lerp(mao[a][k], mao[b][k], f);
        return r;
    }

    private static float[]? AmostrarFeicoes(float[][] fe, double[] tq, double tt, int nf)
    {
        var (a, b, f) = Vizinhos(fe, tq, tt);
        if (a < 0) return null;
        var r = new float[nf];
        for (int k = 0; k < nf; k++)
        {
            float x = fe[a][k], y = fe[b][k];
            r[k] = float.IsNaN(x) ? y : float.IsNaN(y) ? x : x + (y - x) * f;
        }
        return r;
    }
}
