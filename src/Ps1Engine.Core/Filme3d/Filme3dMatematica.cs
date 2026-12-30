using System.Numerics;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>
/// A lente da câmera do celular pelo modelo de Brown-Conrady (o mesmo do OpenCV): fx, fy, cx, cy em pixels; k1, k2, k3
/// radiais e p1, p2 tangenciais, nas coordenadas normalizadas (x = (u − cx)/fx, y = (v − cy)/fy).
/// <para>
/// A fórmula leva o ponto <b>sem</b> distorção para o ponto <b>com</b> distorção (<see cref="Distorcer"/>). O pixel que a
/// câmera mede já vem distorcido: para corrigir é preciso o caminho inverso (<see cref="Corrigir"/>), que não tem fórmula
/// fechada e é resolvido por iteração (Newton, com a derivada exata). Aplicar a fórmula direta no pixel medido distorce de
/// novo em vez de corrigir (o erro 1 do código colado no item 54).
/// </para>
/// </summary>
public sealed record Lente(double Fx, double Fy, double Cx, double Cy, double K1 = 0, double K2 = 0, double K3 = 0, double P1 = 0, double P2 = 0)
{
    /// <summary>O modelo direto: o ponto normalizado sem distorção → o ponto normalizado com distorção.</summary>
    public (double X, double Y) Distorcer(double x, double y)
    {
        double r2 = x * x + y * y;
        double radial = 1 + r2 * (K1 + r2 * (K2 + r2 * K3));
        return (x * radial + 2 * P1 * x * y + P2 * (r2 + 2 * x * x), y * radial + P1 * (r2 + 2 * y * y) + 2 * P2 * x * y);
    }

    /// <summary>
    /// O inverso: o ponto normalizado medido (com distorção) → o ponto sem distorção, pelo método de Newton a partir do
    /// próprio ponto medido. <c>Convergiu</c> fica falso se o resíduo não caiu abaixo da tolerância (lente fora do
    /// modelo, ponto fora da imagem): quem chama decide o que fazer com esse ponto.
    /// </summary>
    public (double X, double Y, bool Convergiu) Corrigir(double xd, double yd, int iteracoes = 20, double tolerancia = 1e-12)
    {
        double x = xd, y = yd;
        for (int i = 0; i < iteracoes; i++)
        {
            var (fx, fy) = Distorcer(x, y);
            double ex = fx - xd, ey = fy - yd;
            if (ex * ex + ey * ey < tolerancia * tolerancia) return (x, y, true);
            // a derivada exata do modelo direto (a matriz 2x2)
            double r2 = x * x + y * y;
            double radial = 1 + r2 * (K1 + r2 * (K2 + r2 * K3));
            double g = K1 + r2 * (2 * K2 + 3 * K3 * r2); // d(radial)/d(r2)
            double a = radial + 2 * g * x * x + 2 * P1 * y + 6 * P2 * x;
            double b = 2 * g * x * y + 2 * P1 * x + 2 * P2 * y;
            double d = radial + 2 * g * y * y + 6 * P1 * y + 2 * P2 * x;
            double det = a * d - b * b;
            if (Math.Abs(det) < 1e-15) break;
            x -= (d * ex - b * ey) / det;
            y -= (a * ey - b * ex) / det;
        }
        var (rx, ry) = Distorcer(x, y);
        return (x, y, (rx - xd) * (rx - xd) + (ry - yd) * (ry - yd) < tolerancia * tolerancia * 100);
    }

    /// <summary>O pixel medido → o ponto normalizado sem distorção.</summary>
    public (double X, double Y, bool Convergiu) CorrigirPixel(double u, double v) => Corrigir((u - Cx) / Fx, (v - Cy) / Fy);

    /// <summary>O ponto normalizado sem distorção → o pixel como a câmera o veria (com a distorção).</summary>
    public (double U, double V) PixelDistorcido(double x, double y)
    {
        var (xd, yd) = Distorcer(x, y);
        return (xd * Fx + Cx, yd * Fy + Cy);
    }

    /// <summary>
    /// A volta ao 3D (o espaço da câmera, em metros): X = x·Z, Y = y·Z, com (x, y) o pixel já corrigido. O celular não
    /// mede Z: ele vem de <see cref="Escala.ProfundidadePelaAltura"/> (a altura real do ator e a altura dele em pixels).
    /// </summary>
    public (Vector3 P, bool Convergiu) VoltarAo3D(double u, double v, double z)
    {
        var (x, y, ok) = CorrigirPixel(u, v);
        return (new Vector3((float)(x * z), (float)(y * z), (float)z), ok);
    }
}

/// <summary>
/// A escala em metros: o celular comum não tem sensor de profundidade (o MediaPipe dá os pontos numa escala própria e o
/// Depth-Anything dá a distância relativa). A escala vem do corpo de referência em metros: o corpo Anny ajustado à pessoa
/// pelo pipeline do PC (<c>tools/captura_pc/corpo_anny.py</c>, a altura informada do ator), comparado osso a osso com o
/// esqueleto capturado.
/// </summary>
public static class Escala
{
    /// <summary>Os ossos usados na comparação (os longos, que o MediaPipe acha bem): coxas, canelas, braços, antebraços e o tronco.</summary>
    public static readonly (int A, int B)[] OssosLongos = [(18, 19), (19, 20), (22, 23), (23, 24), (5, 6), (6, 7), (12, 13), (13, 14), (0, 3), (5, 12), (18, 22)];

    /// <summary>
    /// O fator que leva o esqueleto capturado (32 pontos, na escala do MediaPipe) para metros: a soma dos ossos longos do
    /// corpo de referência (o Anny, em metros) dividida pela soma dos mesmos ossos capturados. A soma (e não a média das
    /// razões) pesa mais os ossos longos, que têm o menor erro relativo.
    /// </summary>
    public static float PorReferencia(IReadOnlyList<Vector3> capturado, IReadOnlyList<Vector3> referenciaMetros)
    {
        if (capturado.Count != Esqueleto32.Pontos || referenciaMetros.Count != Esqueleto32.Pontos)
            throw new ArgumentException("os dois esqueletos têm de ter os 32 pontos");
        double c = 0, r = 0;
        foreach (var (a, b) in OssosLongos)
        {
            c += (capturado[a] - capturado[b]).Length();
            r += (referenciaMetros[a] - referenciaMetros[b]).Length();
        }
        if (c < 1e-9) throw new ArgumentException("o esqueleto capturado não tem tamanho (os pontos estão todos juntos)");
        return (float)(r / c);
    }

    /// <summary>
    /// O fator para metros pela altura informada do ator: os 32 pontos não têm o alto da cabeça nem a sola do pé, mas o
    /// corpo Anny ajustado à captura tem (o <c>altura_anny_m</c> do relatório do pipeline do PC, medido na escala da
    /// captura, do chão ao alto da cabeça). Escala = altura informada ÷ altura do Anny ajustado.
    /// </summary>
    public static float PelaAltura(double alturaInformadaMetros, double alturaDoAnnyNaCaptura)
    {
        if (alturaInformadaMetros <= 0 || alturaDoAnnyNaCaptura <= 0) throw new ArgumentOutOfRangeException(nameof(alturaInformadaMetros), "as alturas têm de ser positivas");
        return (float)(alturaInformadaMetros / alturaDoAnnyNaCaptura);
    }

    /// <summary>
    /// A distância da câmera ao ator (Z, em metros) por semelhança de triângulos: um comprimento real conhecido
    /// (<paramref name="comprimentoMetros"/>, ex.: do tornozelo à orelha no corpo Anny) que aparece com
    /// <paramref name="comprimentoPixels"/> na vertical da foto corrigida, com a distância focal fy em pixels. Vale para o
    /// ator de pé, de frente para a câmera (o comprimento paralelo à foto).
    /// </summary>
    public static double ProfundidadePelaAltura(double fy, double comprimentoMetros, double comprimentoPixels)
    {
        if (comprimentoPixels <= 0 || comprimentoMetros <= 0 || fy <= 0) throw new ArgumentOutOfRangeException(nameof(comprimentoPixels), "os comprimentos e o fy têm de ser positivos");
        return fy * comprimentoMetros / comprimentoPixels;
    }
}

/// <summary>O modo de vídeo do projeto: a grade dos quadros do console.</summary>
public enum ModoVideo
{
    /// <summary>NTSC: 60000/1001 quadros por segundo (59,94 Hz; 16,683 ms por quadro).</summary>
    Ntsc,

    /// <summary>PAL: 50 quadros por segundo (20 ms por quadro).</summary>
    Pal,
}

/// <summary>
/// A grade de tempo do filme: o relógio mestre é a contagem de amostras do áudio gravado (t = amostra / taxa, com a taxa
/// <b>real</b> do arquivo: o Galaxy A52s grava a 48.000 Hz, não 44.100) e os quadros caem na grade do modo de vídeo do
/// projeto (59,94 Hz no NTSC, 50 Hz no PAL). As contas são em inteiros (frações exatas): usar 60 Hz no lugar de 59,94
/// escorrega 216 quadros (3,6 s) por hora de filme.
/// </summary>
public readonly record struct GradeDeTempo(ModoVideo Modo)
{
    /// <summary>Quadros por segundo como fração: NTSC 60000/1001, PAL 50/1.</summary>
    public long Numerador => Modo == ModoVideo.Ntsc ? 60000 : 50;

    public long Denominador => Modo == ModoVideo.Ntsc ? 1001 : 1;

    public double QuadrosPorSegundo => (double)Numerador / Denominador;

    /// <summary>O tempo exato (s) do começo do quadro q.</summary>
    public double TempoDoQuadro(long q) => (double)(q * Denominador) / Numerador;

    /// <summary>O quadro em que cai a amostra (arredondado para baixo), pela taxa real do áudio.</summary>
    public long QuadroDaAmostra(long amostra, int taxa)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(taxa);
        return (long)(((Int128)amostra * Numerador) / ((Int128)taxa * Denominador));
    }

    /// <summary>A primeira amostra do quadro q (arredondada para cima: a amostra que já está dentro do quadro).</summary>
    public long AmostraDoQuadro(long q, int taxa)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(taxa);
        Int128 n = (Int128)q * taxa * Denominador;
        return (long)((n + Numerador - 1) / Numerador);
    }

    /// <summary>Quantos quadros inteiros cabem em <paramref name="amostras"/> amostras.</summary>
    public long Quadros(long amostras, int taxa) => QuadroDaAmostra(amostras, taxa);

    /// <summary>
    /// Reamostra rotações gravadas em tempos quaisquer (o celular grava a 30 quadros/s, às vezes com quadros perdidos)
    /// para a grade do console: para cada quadro, o tempo exato dele, as duas chaves em volta e o SLERP pelo caminho curto
    /// na fração certa. Antes da primeira chave fica a primeira; depois da última, a última.
    /// </summary>
    public Quaternion[] Reamostrar(IReadOnlyList<(double T, Quaternion Q)> chaves, long quadros)
    {
        if (chaves.Count == 0) throw new ArgumentException("sem chaves para reamostrar", nameof(chaves));
        var o = new Quaternion[quadros];
        int k = 0;
        for (long q = 0; q < quadros; q++)
        {
            double t = TempoDoQuadro(q);
            while (k + 1 < chaves.Count && chaves[k + 1].T <= t) k++;
            if (t <= chaves[0].T) o[q] = chaves[0].Q;
            else if (k + 1 >= chaves.Count) o[q] = chaves[^1].Q;
            else
            {
                double t0 = chaves[k].T, t1 = chaves[k + 1].T;
                o[q] = Quaternios.Slerp(chaves[k].Q, chaves[k + 1].Q, (float)((t - t0) / (t1 - t0)));
            }
        }
        return o;
    }
}

/// <summary>
/// A interpolação de rotações, igual à do pipeline do PC (<c>tools/captura_pc/esqueleto.q_slerp</c>): o SLERP pelo
/// caminho curto (q e −q são a mesma rotação: com q0·q1 &lt; 0 troca q1 por −q1) e, com o ângulo perto de zero, a
/// interpolação linear normalizada (o SLERP dividiria por um seno quase zero).
/// </summary>
public static class Quaternios
{
    /// <summary>Acima deste cosseno entre os dois, a interpolação linear normalizada (o mesmo limite do esqueleto.py).</summary>
    public const float LimiteLinear = 0.9995f;

    public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
    {
        float d = Quaternion.Dot(a, b);
        if (d < 0)
        {
            b = Quaternion.Negate(b);
            d = -d;
        }
        if (d > LimiteLinear) return Nlerp(a, b, t);
        float th = MathF.Acos(MathF.Min(d, 1f));
        float s = MathF.Sin(th);
        float wa = MathF.Sin((1 - t) * th) / s, wb = MathF.Sin(t * th) / s;
        return new Quaternion(wa * a.X + wb * b.X, wa * a.Y + wb * b.Y, wa * a.Z + wb * b.Z, wa * a.W + wb * b.W);
    }

    /// <summary>A interpolação linear normalizada, também pelo caminho curto.</summary>
    public static Quaternion Nlerp(Quaternion a, Quaternion b, float t)
    {
        if (Quaternion.Dot(a, b) < 0) b = Quaternion.Negate(b);
        var q = new Quaternion(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z), a.W + t * (b.W - a.W));
        float n = q.Length();
        return n < 1e-12f ? Quaternion.Identity : new Quaternion(q.X / n, q.Y / n, q.Z / n, q.W / n);
    }

    /// <summary>O ângulo (radianos, 0 a π) da rotação que leva a até b, pelo caminho curto.</summary>
    public static float Angulo(Quaternion a, Quaternion b) => 2 * MathF.Acos(MathF.Min(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))), 1f));
}

/// <summary>
/// Uma corrente de pontos pelo método de Verlet (cabelo, ponta de roupa, rabo de cavalo), com massa 1 por ponto: o
/// ponto 0 fica preso à âncora (o osso que carrega a corrente) e os outros seguem a inércia, a gravidade, o
/// amortecimento e uma mola até a forma de repouso presa à âncora; depois, o comprimento de cada elo é restaurado.
/// <para>
/// Os dois cuidados que faltavam no pedido: o <b>passo fixo</b> (o tempo do quadro vai para um acumulador e a conta anda
/// sempre <see cref="Passo"/>; o resultado não muda com o FPS) e o <b>limite</b> (no máximo
/// <see cref="MaxPassosPorQuadro"/> passos por quadro: num quadro lento o tempo que sobra é descartado em vez de virar um
/// passo grande, que faz a mola explodir).
/// </para>
/// </summary>
public sealed class CorrenteVerlet
{
    private readonly Vector3[] _repouso; // a forma de repouso, relativa à âncora
    private readonly float[] _elo;
    private readonly Vector3[] _x, _antes;
    private double _acumulado;

    public double Passo { get; }

    public int MaxPassosPorQuadro { get; }

    public float Amortecimento { get; }

    public float Rigidez { get; }

    public Vector3 Gravidade { get; }

    public int IteracoesElo { get; }

    /// <summary>Quantos passos foram descartados pelo limite (para o Studio avisar dos quadros lentos).</summary>
    public long PassosDescartados { get; private set; }

    public CorrenteVerlet(IReadOnlyList<Vector3> repouso, Vector3 ancora, double passo = 1.0 / 60, int maxPassosPorQuadro = 4,
        float amortecimento = 0.02f, float rigidez = 20f, Vector3? gravidade = null, int iteracoesElo = 4)
    {
        if (repouso.Count < 2) throw new ArgumentException("a corrente tem pelo menos 2 pontos", nameof(repouso));
        if (passo <= 0 || maxPassosPorQuadro < 1) throw new ArgumentOutOfRangeException(nameof(passo));
        Passo = passo;
        MaxPassosPorQuadro = maxPassosPorQuadro;
        Amortecimento = amortecimento;
        Rigidez = rigidez;
        Gravidade = gravidade ?? new Vector3(0, -9.81f, 0);
        IteracoesElo = iteracoesElo;
        _repouso = [.. repouso.Select(p => p - repouso[0])];
        _elo = [.. Enumerable.Range(1, repouso.Count - 1).Select(i => (repouso[i] - repouso[i - 1]).Length())];
        _x = [.. _repouso.Select(p => p + ancora)];
        _antes = (Vector3[])_x.Clone();
    }

    public IReadOnlyList<Vector3> Pontos => _x;

    /// <summary>Põe a corrente numa forma qualquer (parada), ex.: para um teste ou para começar uma tomada.</summary>
    public void Posicionar(IReadOnlyList<Vector3> pontos)
    {
        for (int i = 0; i < _x.Length; i++) _x[i] = _antes[i] = pontos[i];
        _acumulado = 0;
    }

    /// <summary>Anda o tempo de um quadro (dt, em segundos) com a âncora na posição (e no giro) deste quadro.</summary>
    public int Avancar(double dt, Vector3 ancora, Quaternion giroAncora)
    {
        _acumulado += Math.Max(dt, 0);
        int passos = 0;
        while (_acumulado >= Passo - 1e-9 && passos < MaxPassosPorQuadro)
        {
            Um(ancora, giroAncora);
            _acumulado -= Passo;
            passos++;
        }
        if (_acumulado >= Passo)
        {
            long sobra = (long)(_acumulado / Passo);
            PassosDescartados += sobra;
            _acumulado -= sobra * Passo;
        }
        return passos;
    }

    private void Um(Vector3 ancora, Quaternion giro)
    {
        float h2 = (float)(Passo * Passo), manter = 1 - Amortecimento;
        _x[0] = _antes[0] = ancora;
        for (int i = 1; i < _x.Length; i++)
        {
            Vector3 alvo = ancora + Vector3.Transform(_repouso[i], giro);
            Vector3 a = Gravidade + Rigidez * (alvo - _x[i]);
            Vector3 novo = _x[i] + (_x[i] - _antes[i]) * manter + a * h2;
            _antes[i] = _x[i];
            _x[i] = novo;
        }
        // os elos voltam ao comprimento (o ponto 0 é fixo: só o de baixo anda no primeiro elo)
        for (int it = 0; it < IteracoesElo; it++)
            for (int i = 1; i < _x.Length; i++)
            {
                Vector3 d = _x[i] - _x[i - 1];
                float l = d.Length();
                if (l < 1e-9f) continue;
                Vector3 c = d * ((l - _elo[i - 1]) / l);
                if (i == 1) _x[i] -= c;
                else
                {
                    _x[i - 1] += c * 0.5f;
                    _x[i] -= c * 0.5f;
                }
            }
    }

    /// <summary>O maior erro relativo de comprimento entre os elos (0 = todos no comprimento de repouso).</summary>
    public float ErroDosElos()
    {
        float pior = 0;
        for (int i = 1; i < _x.Length; i++) pior = MathF.Max(pior, MathF.Abs((_x[i] - _x[i - 1]).Length() - _elo[i - 1]) / _elo[i - 1]);
        return pior;
    }
}

/// <summary>
/// A respiração como camada aditiva: o deslocamento do peito no tempo t. Ela não entra sempre (o erro 3 do código
/// colado): o peso vem de quem chama (a pista da camada aditiva no 54c), e a captura que já tem o peito se mexendo usa
/// peso 0.
/// </summary>
public static class Respiracao
{
    public static Vector3 Deslocamento(double t, float frequenciaHz, Vector3 amplitude, float peso)
    {
        if (peso <= 0 || frequenciaHz <= 0) return Vector3.Zero;
        // de 0 (o peito vazio) a 1 (cheio): 0,5 − 0,5·cos, que começa parado no vazio
        float f = 0.5f - 0.5f * MathF.Cos((float)(2 * Math.PI * frequenciaHz * t));
        return amplitude * (f * MathF.Min(peso, 1f));
    }
}

/// <summary>
/// O centro de massa do corpo a partir dos 32 pontos: P = Σ mᵢ·pᵢ / M, com as massas e os centros de cada segmento da
/// tabela antropométrica de Dempster (1955, WADC Technical Report 55-159), como publicada por D. A. Winter,
/// <i>Biomechanics and Motor Control of Human Movement</i>, 4ª edição (Wiley, 2009), Tabela 4.1: a fração da massa do
/// corpo em cada segmento e a posição do centro dele a partir da ponta de cima (proximal). A captura não dá as massas: elas
/// vêm daí.
/// <para>
/// Os pontos da árvore de 32 são os mais próximos das marcas da tabela: o tronco vai do meio dos quadris (os trocânteres)
/// ao meio dos ombros; a cabeça com o pescoço, do meio dos ombros (perto de C7–T1) ao meio das orelhas (o canal do ouvido,
/// onde a tabela põe o centro); a mão, do pulso à ponta do indicador do MediaPipe; o pé, do tornozelo à ponta do pé.
/// </para>
/// </summary>
public static class CentroDeMassa
{
    /// <summary>Um segmento: o nome, os pontos de cima e de baixo na árvore de 32, a fração da massa e o centro (fração a partir do de cima).</summary>
    public sealed record Segmento(string Nome, int De, int Ate, double Massa, double Centro);

    /// <summary>A tabela (Winter 2009, Tabela 4.1; Dempster 1955). A soma das massas é 1,000.</summary>
    public static readonly Segmento[] Tabela =
    [
        new("mão esquerda", 7, 9, 0.006, 0.506),
        new("antebraço esquerdo", 6, 7, 0.016, 0.430),
        new("braço esquerdo", 5, 6, 0.028, 0.436),
        new("mão direita", 14, 16, 0.006, 0.506),
        new("antebraço direito", 13, 14, 0.016, 0.430),
        new("braço direito", 12, 13, 0.028, 0.436),
        new("pé esquerdo", 20, 21, 0.0145, 0.50),
        new("perna esquerda", 19, 20, 0.0465, 0.433),
        new("coxa esquerda", 18, 19, 0.100, 0.433),
        new("pé direito", 24, 25, 0.0145, 0.50),
        new("perna direita", 23, 24, 0.0465, 0.433),
        new("coxa direita", 22, 23, 0.100, 0.433),
        new("cabeça e pescoço", 3, 26, 0.081, 1.000),
        new("tronco", 0, 3, 0.497, 0.50),
    ];

    /// <summary>O centro de massa (no mesmo espaço e unidade dos pontos).</summary>
    public static Vector3 Calcular(IReadOnlyList<Vector3> p)
    {
        if (p.Count != Esqueleto32.Pontos) throw new ArgumentException("o centro de massa usa os 32 pontos", nameof(p));
        double x = 0, y = 0, z = 0, m = 0;
        foreach (Segmento s in Tabela)
        {
            Vector3 c = Vector3.Lerp(p[s.De], p[s.Ate], (float)s.Centro);
            x += s.Massa * c.X;
            y += s.Massa * c.Y;
            z += s.Massa * c.Z;
            m += s.Massa;
        }
        return new Vector3((float)(x / m), (float)(y / m), (float)(z / m));
    }
}

/// <summary>
/// O olhar e a mão presos a um ponto da cena (o ator olha para a câmera ou para outro ator; a mão segura a maçaneta).
/// </summary>
public static class Mira
{
    /// <summary>
    /// O giro do olhar para o alvo, no espaço da cabeça (a cabeça olha para +Z, o Y para cima): o giro para os lados
    /// (yaw, positivo para +X) e para cima/baixo (pitch, positivo para cima), cada um limitado ao máximo dado (o mesmo
    /// jeito do <c>Ik_Olhar</c> do PS2). Os limites são escolha de quem anima (não medidas do olho).
    /// </summary>
    public static (float Yaw, float Pitch, bool Limitado) Olhar(Vector3 olho, Quaternion cabeca, Vector3 alvo, float maxYaw, float maxPitch)
    {
        Vector3 d = Vector3.Transform(alvo - olho, Quaternion.Inverse(Quaternion.Normalize(cabeca)));
        if (d.LengthSquared() < 1e-12f) return (0, 0, false);
        float yaw = MathF.Atan2(d.X, d.Z);
        float pitch = MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z));
        float cy = Math.Clamp(yaw, -maxYaw, maxYaw), cp = Math.Clamp(pitch, -maxPitch, maxPitch);
        return (cy, cp, cy != yaw || cp != pitch);
    }

    /// <summary>A direção do olhar (no espaço da cena) de um giro yaw/pitch da cabeça.</summary>
    public static Vector3 Direcao(Quaternion cabeca, float yaw, float pitch) =>
        Vector3.Transform(new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch)), Quaternion.Normalize(cabeca));

    /// <summary>
    /// A mão presa a um ponto: o IK de 2 ossos da captura (<see cref="PeTravado.Ik2"/>, o mesmo do pé travado) com os
    /// comprimentos do braço e do antebraço <b>da pessoa</b> (medidos nos pontos dela) e o cotovelo do lado em que estava.
    /// Devolve o cotovelo e o pulso novos; a mão e os dedos andam junto com o pulso (quem chama desloca os filhos).
    /// </summary>
    public static (Vector3 Cotovelo, Vector3 Pulso) MaoNoPonto(Vector3 ombro, Vector3 cotovelo, Vector3 pulso, Vector3 alvo) =>
        PeTravado.Ik2(ombro, cotovelo, alvo, (cotovelo - ombro).Length(), (pulso - cotovelo).Length());
}
