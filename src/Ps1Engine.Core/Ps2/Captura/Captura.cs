using System.Numerics;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// A árvore de 32 pontos do ecossistema de captura (ECOSSISTEMA_CAPTURA.md, seção 2.7a), calculada dos 33 pontos do
/// MediaPipe Pose. Os pontos que o MediaPipe não dá saem por conta (o meio dos quadris, a coluna em 1/3 e 2/3 do
/// caminho, o pescoço no meio dos ombros); cada ponto calculado fica com a menor visibilidade dos que entraram nele.
/// </summary>
public static class Esqueleto32
{
    public const int Pontos = 32;

    public static readonly string[] Nomes =
    [
        "PELVIS", "SPINE_NAVAL", "SPINE_CHEST", "NECK", "CLAVICLE_LEFT", "SHOULDER_LEFT", "ELBOW_LEFT", "WRIST_LEFT", "HAND_LEFT",
        "HANDTIP_LEFT", "THUMB_LEFT", "CLAVICLE_RIGHT", "SHOULDER_RIGHT", "ELBOW_RIGHT", "WRIST_RIGHT", "HAND_RIGHT", "HANDTIP_RIGHT",
        "THUMB_RIGHT", "HIP_LEFT", "KNEE_LEFT", "ANKLE_LEFT", "FOOT_LEFT", "HIP_RIGHT", "KNEE_RIGHT", "ANKLE_RIGHT", "FOOT_RIGHT",
        "HEAD", "NOSE", "EYE_LEFT", "EAR_LEFT", "EYE_RIGHT", "EAR_RIGHT",
    ];

    /// <summary>O pai de cada ponto na árvore (-1 = a raiz, a pelvis).</summary>
    public static readonly int[] Pai =
    [
        -1, 0, 1, 2, 2, 4, 5, 6, 7, 8, 7, 2, 11, 12, 13, 14, 15, 14, 0, 18, 19, 20, 0, 22, 23, 24, 3, 26, 26, 26, 26, 26,
    ];

    /// <summary>
    /// Os 33 pontos do MediaPipe (posição e visibilidade, na ordem dele) → os 32. Os índices do MediaPipe Pose: 0 nariz,
    /// 2/5 olhos, 7/8 orelhas, 11/12 ombros, 13/14 cotovelos, 15/16 pulsos, 19/20 indicadores, 21/22 polegares, 23/24
    /// quadris, 25/26 joelhos, 27/28 tornozelos, 31/32 pontas dos pés (o "esquerdo" é o da pessoa).
    /// </summary>
    public static (Vector3 P, float Vis)[] DeMediaPipe(IReadOnlyList<(Vector3 P, float Vis)> mp)
    {
        if (mp.Count != 33) throw new ArgumentException("o MediaPipe Pose dá 33 pontos", nameof(mp));
        var o = new (Vector3 P, float Vis)[Pontos];
        (Vector3 P, float Vis) Meio(int a, int b) => ((mp[a].P + mp[b].P) * 0.5f, MathF.Min(mp[a].Vis, mp[b].Vis));
        (Vector3 P, float Vis) Entre((Vector3 P, float Vis) a, (Vector3 P, float Vis) b, float t) => (Vector3.Lerp(a.P, b.P, t), MathF.Min(a.Vis, b.Vis));
        o[0] = Meio(23, 24);
        o[3] = Meio(11, 12);
        o[1] = Entre(o[0], o[3], 1f / 3f);
        o[2] = Entre(o[0], o[3], 2f / 3f);
        o[4] = Entre(o[3], mp[11], 0.5f);
        o[5] = mp[11];
        o[6] = mp[13];
        o[7] = mp[15];
        o[8] = Meio(15, 19);
        o[9] = mp[19];
        o[10] = mp[21];
        o[11] = Entre(o[3], mp[12], 0.5f);
        o[12] = mp[12];
        o[13] = mp[14];
        o[14] = mp[16];
        o[15] = Meio(16, 20);
        o[16] = mp[20];
        o[17] = mp[22];
        o[18] = mp[23];
        o[19] = mp[25];
        o[20] = mp[27];
        o[21] = mp[31];
        o[22] = mp[24];
        o[23] = mp[26];
        o[24] = mp[28];
        o[25] = mp[32];
        o[26] = Meio(7, 8);
        o[27] = mp[0];
        o[28] = mp[2];
        o[29] = mp[7];
        o[30] = mp[5];
        o[31] = mp[8];
        return o;
    }
}

/// <summary>
/// O filtro 1€ (Casiez, Roussel e Vogel, CHI 2012): um passa-baixa cujo corte sobe com a velocidade do sinal. Parado,
/// corta muito (tira o tremor); rápido, corta pouco (sem atraso). corte = minCorte + beta · |derivada filtrada|, e
/// alfa = 1 / (1 + τ/Te), com τ = 1 / (2π · corte) e Te o intervalo entre as amostras.
/// </summary>
public sealed class FiltroUmEuro
{
    private readonly float _minCorte, _beta, _corteDerivada;
    private float _x, _dx;
    private bool _primeiro = true;

    public FiltroUmEuro(float minCorte = 1.0f, float beta = 0.007f, float corteDerivada = 1.0f)
    {
        _minCorte = minCorte;
        _beta = beta;
        _corteDerivada = corteDerivada;
    }

    public static float Alfa(float corte, float te)
    {
        float tau = 1.0f / (2.0f * MathF.PI * corte);
        return 1.0f / (1.0f + tau / te);
    }

    /// <summary>A próxima amostra (te = segundos desde a anterior).</summary>
    public float Filtrar(float x, float te)
    {
        if (_primeiro)
        {
            _primeiro = false;
            _x = x;
            _dx = 0;
            return x;
        }
        float dx = (x - _x) / te;
        _dx += Alfa(_corteDerivada, te) * (dx - _dx);
        float corte = _minCorte + _beta * MathF.Abs(_dx);
        _x += Alfa(corte, te) * (x - _x);
        return _x;
    }

    public void Reiniciar() => _primeiro = true;
}

/// <summary>O filtro 1€ em cada eixo de um ponto e em cada componente de um quatérnio (no mesmo hemisfério do anterior, normalizado na saída).</summary>
public sealed class FiltroUmEuroPonto
{
    private readonly FiltroUmEuro[] _f;
    private Quaternion _ultimo = Quaternion.Identity;

    public FiltroUmEuroPonto(float minCorte = 1.0f, float beta = 0.007f, int canais = 3)
    {
        _f = new FiltroUmEuro[canais];
        for (int i = 0; i < canais; i++) _f[i] = new FiltroUmEuro(minCorte, beta);
    }

    public Vector3 Filtrar(Vector3 p, float te) => new(_f[0].Filtrar(p.X, te), _f[1].Filtrar(p.Y, te), _f[2].Filtrar(p.Z, te));

    public Quaternion Filtrar(Quaternion q, float te)
    {
        if (_f.Length < 4) throw new InvalidOperationException("o filtro do quatérnio tem 4 canais");
        // q e -q são a mesma rotação: fica no lado do anterior, senão a média passaria pelo zero
        if (Quaternion.Dot(q, _ultimo) < 0) q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
        var r = Quaternion.Normalize(new Quaternion(_f[0].Filtrar(q.X, te), _f[1].Filtrar(q.Y, te), _f[2].Filtrar(q.Z, te), _f[3].Filtrar(q.W, te)));
        _ultimo = r;
        return r;
    }
}

/// <summary>
/// O pé travado no chão (item 36c): nos quadros em que o tornozelo está parado e perto do chão (o apoio), a posição do
/// pé fica a do começo do apoio, e o joelho é refeito pelo IK analítico de 2 ossos (quadril → joelho → tornozelo, com
/// os comprimentos de cada osso guardados e o joelho do lado em que ele estava: ele não dobra para trás). A ponta do pé
/// anda junto com o tornozelo.
/// </summary>
public static class PeTravado
{
    public sealed record Opcoes(float VelocidadeMax = 0.15f, float AlturaMax = 0.06f, float Chao = 0.0f, float Te = 1.0f / 30.0f);

    /// <summary>As pernas: (quadril, joelho, tornozelo, pé) da esquerda e da direita na árvore de 32.</summary>
    public static readonly (int Quadril, int Joelho, int Tornozelo, int Pe)[] Pernas = [(18, 19, 20, 21), (22, 23, 24, 25)];

    /// <summary>
    /// O IK de 2 ossos: o joelho para que o tornozelo chegue em alvo, com os comprimentos l1 (quadril-joelho) e l2
    /// (joelho-tornozelo), no plano do quadril, do alvo e do joelho de antes (o polo). O alvo longe demais fica na perna
    /// esticada, na direção dele.
    /// </summary>
    public static (Vector3 Joelho, Vector3 Tornozelo) Ik2(Vector3 quadril, Vector3 polo, Vector3 alvo, float l1, float l2)
    {
        Vector3 d = alvo - quadril;
        float dist = d.Length();
        if (dist < 1e-6f) return (polo, alvo);
        Vector3 eixo = d / dist;
        float alcance = MathF.Max(l1 + l2 - 1e-5f, 1e-5f);
        if (dist > alcance)
        {
            dist = alcance;
            alvo = quadril + eixo * dist;
        }
        float minimo = MathF.Abs(l1 - l2) + 1e-5f;
        if (dist < minimo)
        {
            dist = minimo;
            alvo = quadril + eixo * dist;
        }
        // a lei dos cossenos: a distância do quadril ao pé da perpendicular do joelho e a altura do joelho sobre o eixo
        float a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist);
        float h = MathF.Sqrt(MathF.Max(l1 * l1 - a * a, 0));
        // a direção do joelho: a parte do polo perpendicular ao eixo (o joelho fica do lado em que estava)
        Vector3 p = polo - quadril;
        Vector3 perp = p - Vector3.Dot(p, eixo) * eixo;
        if (perp.LengthSquared() < 1e-10f)
        {
            perp = Vector3.Cross(eixo, Vector3.UnitX);
            if (perp.LengthSquared() < 1e-10f) perp = Vector3.Cross(eixo, Vector3.UnitZ);
        }
        perp = Vector3.Normalize(perp);
        return (quadril + eixo * a + perp * h, alvo);
    }

    /// <summary>
    /// Os quadros (cada um com os 32 pontos, em metros, y para cima) com os pés travados nos apoios. Devolve os quadros
    /// novos e quantos quadros ficaram travados (das duas pernas).
    /// </summary>
    public static (Vector3[][] Quadros, int Travados) Aplicar(IReadOnlyList<Vector3[]> quadros, Opcoes? op = null)
    {
        op ??= new Opcoes();
        var o = quadros.Select(q => (Vector3[])q.Clone()).ToArray();
        int travados = 0;
        foreach (var (qd, jo, to, pe) in Pernas)
        {
            Vector3? trava = null;
            for (int f = 0; f < o.Length; f++)
            {
                Vector3 t = quadros[f][to];
                float v = f == 0 ? float.MaxValue : (t - quadros[f - 1][to]).Length() / op.Te;
                bool apoio = v < op.VelocidadeMax && t.Y - op.Chao < op.AlturaMax;
                if (!apoio)
                {
                    trava = null;
                    continue;
                }
                trava ??= o[f][to];
                float l1 = (quadros[f][jo] - quadros[f][qd]).Length(), l2 = (quadros[f][to] - quadros[f][jo]).Length();
                var (novoJoelho, novoTornozelo) = Ik2(o[f][qd], o[f][jo], trava.Value, l1, l2);
                Vector3 desloca = novoTornozelo - o[f][to];
                o[f][jo] = novoJoelho;
                o[f][to] = novoTornozelo;
                o[f][pe] += desloca;
                travados++;
            }
        }
        return (o, travados);
    }

    /// <summary>
    /// O limite da junta (item 36c): o joelho e o cotovelo não dobram para trás. Se o ponto do meio (joelho ou cotovelo)
    /// passou para o lado de trás do eixo do osso (pela direção "para a frente" dada), ele é espelhado de volta.
    /// </summary>
    public static Vector3 SemDobrarParaTras(Vector3 inicio, Vector3 meio, Vector3 fim, Vector3 frente)
    {
        Vector3 eixo = fim - inicio;
        if (eixo.LengthSquared() < 1e-10f) return meio;
        eixo = Vector3.Normalize(eixo);
        Vector3 p = meio - inicio;
        Vector3 perp = p - Vector3.Dot(p, eixo) * eixo;
        Vector3 f = frente - Vector3.Dot(frente, eixo) * eixo;
        if (Vector3.Dot(perp, f) >= 0) return meio;
        return meio - 2 * perp; // o espelho no eixo: o mesmo comprimento dos dois ossos, do lado certo
    }
}
