using System.Numerics;

namespace Ps1Engine.Core.Luz;

/// <summary>
/// Os números da oclusão de ambiente (item 52a): até onde um raio procura o que tapa (<see cref="Raio"/>, metros), quantos
/// raios por ponto, a força do escurecimento (0 = nada, 1 = inteiro) e quanto da cor do que tapa volta como luz (o rebote
/// de cor: 0 = só escurece, 1 = a superfície ao lado devolve toda a cor dela).
/// </summary>
public sealed record OclusaoParametros(float Raio = 1.0f, int Raios = 64, float Forca = 1.0f, float Rebote = 0.6f)
{
    public static OclusaoParametros Padrao { get; } = new();

    public List<string> Validar()
    {
        var p = new List<string>();
        if (!(Raio is > 0.05f and <= 10f)) p.Add("o raio da oclusão vai de 0,05 a 10 m");
        if (Raios is < 8 or > 1024) p.Add("os raios por ponto vão de 8 a 1024");
        if (!(Forca is >= 0f and <= 1f)) p.Add("a força da oclusão vai de 0 a 1");
        if (!(Rebote is >= 0f and <= 1f)) p.Add("o rebote de cor vai de 0 a 1");
        return p;
    }
}

/// <summary>Um triângulo que pode tapar a luz, com a cor (0..1) que ele devolve no rebote.</summary>
public readonly record struct TrianguloOclusor(Vector3 A, Vector3 B, Vector3 C, Vector3 Cor);

/// <summary>
/// A oclusão de ambiente e o rebote de cor, calculados no PC (item 52a) e gravados nas cores dos vértices pelas duas
/// engines (o console só multiplica a cor uma vez, na entrada da sala: custo zero por quadro).
/// <para>
/// A conta, em cada ponto (com a normal n): <see cref="OclusaoParametros.Raios"/> raios na meia esfera de n, distribuídos
/// pelo cosseno (os pontos de Hammersley: sempre os mesmos, sem sorteio, então a conta é determinística). O raio que não
/// acha nada até o <see cref="OclusaoParametros.Raio"/> traz a luz do ambiente inteira (1). O raio que acha um triângulo à
/// distância t tapa com o peso w = 1 − t/raio (o que está colado tapa tudo; o que está longe, quase nada) e traz no lugar
/// a cor daquele triângulo vezes o rebote:
/// <code>valor do raio = (1 − w) · 1 + w · cor · rebote</code>
/// O fator (por canal) é a média dos raios; com a força f, fator = 1 − f · (1 − média). Fica entre 0 e 1.
/// </para>
/// Ex.: no chão branco, colado numa parede infinita cinza (cor a), metade dos raios bate nela logo na saída: fator ≈
/// 0,5 + 0,5 · a · rebote. Com a parede vermelha, o canal vermelho do chão fica mais alto que os outros: o rebote.
/// </summary>
public sealed class OclusaoAmbiente
{
    private readonly TrianguloOclusor[] _tri;
    private readonly No[] _nos;
    private readonly int[] _ordem;

    private struct No
    {
        public Vector3 Min, Max;
        public int Esq, Dir;    // filhos (-1 numa folha)
        public int Ini, Qtd;    // os triângulos da folha em _ordem
    }

    public int Triangulos => _tri.Length;

    public OclusaoAmbiente(IReadOnlyList<TrianguloOclusor> triangulos)
    {
        _tri = [.. triangulos];
        _ordem = new int[_tri.Length];
        for (int i = 0; i < _ordem.Length; i++) _ordem[i] = i;
        var nos = new List<No>(Math.Max(1, _tri.Length / 2));
        if (_tri.Length > 0) Montar(nos, 0, _tri.Length);
        _nos = [.. nos];
    }

    private static Vector3 Centro(in TrianguloOclusor t) => (t.A + t.B + t.C) / 3f;

    // a árvore de caixas (BVH): divide pela mediana do maior eixo, até 4 triângulos por folha
    private int Montar(List<No> nos, int ini, int qtd)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        for (int i = ini; i < ini + qtd; i++)
        {
            ref readonly TrianguloOclusor t = ref _tri[_ordem[i]];
            mn = Vector3.Min(mn, Vector3.Min(t.A, Vector3.Min(t.B, t.C)));
            mx = Vector3.Max(mx, Vector3.Max(t.A, Vector3.Max(t.B, t.C)));
        }
        int k = nos.Count;
        nos.Add(new No { Min = mn, Max = mx, Esq = -1, Dir = -1, Ini = ini, Qtd = qtd });
        if (qtd <= 4) return k;
        Vector3 d = mx - mn;
        int eixo = d.X >= d.Y && d.X >= d.Z ? 0 : d.Y >= d.Z ? 1 : 2;
        Array.Sort(_ordem, ini, qtd, Comparer<int>.Create((a, b) =>
        {
            int c = Centro(_tri[a])[eixo].CompareTo(Centro(_tri[b])[eixo]);
            return c != 0 ? c : a.CompareTo(b); // a ordem não depende do sort instável: a árvore sai sempre igual
        }));
        int meio = qtd / 2;
        int esq = Montar(nos, ini, meio);
        int dir = Montar(nos, ini + meio, qtd - meio);
        No n = nos[k];
        n.Esq = esq;
        n.Dir = dir;
        n.Qtd = 0;
        nos[k] = n;
        return k;
    }

    /// <summary>As direções dos raios na meia esfera de +Z (cosseno), pelos pontos de Hammersley: sempre as mesmas.</summary>
    public static Vector3[] Direcoes(int n)
    {
        var r = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float u1 = (i + 0.5f) / n;
            uint b = (uint)i;
            b = (b << 16) | (b >> 16);
            b = ((b & 0x55555555u) << 1) | ((b & 0xAAAAAAAAu) >> 1);
            b = ((b & 0x33333333u) << 2) | ((b & 0xCCCCCCCCu) >> 2);
            b = ((b & 0x0F0F0F0Fu) << 4) | ((b & 0xF0F0F0F0u) >> 4);
            b = ((b & 0x00FF00FFu) << 8) | ((b & 0xFF00FF00u) >> 8);
            float u2 = b * 2.3283064e-10f;
            float rr = MathF.Sqrt(u1), fi = 2f * MathF.PI * u2;
            r[i] = new Vector3(rr * MathF.Cos(fi), rr * MathF.Sin(fi), MathF.Sqrt(MathF.Max(0f, 1f - u1)));
        }
        return r;
    }

    /// <summary>Os dois eixos da superfície em volta da normal unitária n (sempre os mesmos para a mesma n).</summary>
    public static (Vector3 T, Vector3 B) Base(Vector3 n)
    {
        Vector3 a = MathF.Abs(n.Y) < 0.999f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 t = Vector3.Normalize(Vector3.Cross(a, n));
        return (t, Vector3.Cross(n, t));
    }

    /// <summary>O fator (por canal, 0..1) no ponto p com a normal n. Sem normal (zero), devolve 1 (nada muda).</summary>
    public Vector3 Fator(Vector3 p, Vector3 n, OclusaoParametros par, Vector3[]? direcoes = null)
    {
        float len = n.Length();
        if (len < 1e-6f || _tri.Length == 0) return Vector3.One;
        n /= len;
        direcoes ??= Direcoes(par.Raios);
        var (t, b) = Base(n);
        Vector3 o = p + n * 0.005f; // 5 mm para fora: o raio não começa dentro da própria superfície
        Vector3 soma = Vector3.Zero;
        foreach (Vector3 dl in direcoes)
        {
            Vector3 d = t * dl.X + b * dl.Y + n * dl.Z;
            if (Acertar(o, d, par.Raio, out float dist, out int tri))
            {
                float w = 1f - dist / par.Raio;
                soma += new Vector3(1f - w) + w * par.Rebote * _tri[tri].Cor;
            }
            else
            {
                soma += Vector3.One;
            }
        }
        Vector3 media = soma / direcoes.Length;
        Vector3 f = Vector3.One - par.Forca * (Vector3.One - media);
        return Vector3.Clamp(f, Vector3.Zero, Vector3.One);
    }

    /// <summary>
    /// Os fatores de muitos pontos (os vértices de uma malha). Pontos iguais (a mesma posição e a mesma normal, como nas
    /// malhas de triângulos soltos) são calculados uma vez só.
    /// </summary>
    public Vector3[] Fatores(IReadOnlyList<(Vector3 P, Vector3 N)> pontos, OclusaoParametros par)
    {
        Vector3[] dirs = Direcoes(par.Raios);
        var r = new Vector3[pontos.Count];
        var feitos = new Dictionary<(Vector3, Vector3), Vector3>();
        for (int i = 0; i < pontos.Count; i++)
        {
            var chave = (pontos[i].P, pontos[i].N);
            if (!feitos.TryGetValue(chave, out Vector3 f))
            {
                f = Fator(pontos[i].P, pontos[i].N, par, dirs);
                feitos[chave] = f;
            }
            r[i] = f;
        }
        return r;
    }

    /// <summary>O triângulo mais perto que o raio (o, d unitário) acha antes de <paramref name="max"/>; as duas faces contam.</summary>
    public bool Acertar(Vector3 o, Vector3 d, float max, out float dist, out int tri) => Acertar(o, d, max, out dist, out tri, out _, out _);

    /// <summary>Igual, com o ponto do acerto no triângulo (u, v: o peso do 2º e do 3º vértice; o 1º leva 1 − u − v).</summary>
    public bool Acertar(Vector3 o, Vector3 d, float max, out float dist, out int tri, out float u, out float v)
    {
        dist = max;
        tri = -1;
        u = v = 0;
        if (_nos.Length == 0) return false;
        Vector3 inv = new(1f / (MathF.Abs(d.X) > 1e-12f ? d.X : 1e-12f), 1f / (MathF.Abs(d.Y) > 1e-12f ? d.Y : 1e-12f), 1f / (MathF.Abs(d.Z) > 1e-12f ? d.Z : 1e-12f));
        Span<int> pilha = stackalloc int[64];
        int sp = 0;
        pilha[sp++] = 0;
        while (sp > 0)
        {
            ref readonly No n = ref _nos[pilha[--sp]];
            if (!Caixa(o, inv, n.Min, n.Max, dist)) continue;
            if (n.Esq < 0)
            {
                for (int i = n.Ini; i < n.Ini + n.Qtd; i++)
                {
                    int k = _ordem[i];
                    // o acerto colado (t = 0) conta: o vértice do chão na linha da parede começa o raio em cima dela, e
                    // é exatamente o canto que tem de escurecer (a própria face fica para trás: o ponto saiu 5 mm dela)
                    if (Triangulo(o, d, _tri[k], out float t, out float tu, out float tv) && t >= -1e-6f && t < dist)
                    {
                        dist = MathF.Max(t, 0f);
                        tri = k;
                        u = tu;
                        v = tv;
                    }
                }
            }
            else if (sp + 2 <= pilha.Length)
            {
                pilha[sp++] = n.Esq;
                pilha[sp++] = n.Dir;
            }
        }
        return tri >= 0;
    }

    private static bool Caixa(Vector3 o, Vector3 inv, Vector3 mn, Vector3 mx, float max)
    {
        Vector3 t0 = (mn - o) * inv, t1 = (mx - o) * inv;
        Vector3 a = Vector3.Min(t0, t1), b = Vector3.Max(t0, t1);
        float ent = MathF.Max(MathF.Max(a.X, a.Y), MathF.Max(a.Z, 0f));
        float sai = MathF.Min(MathF.Min(b.X, b.Y), MathF.Min(b.Z, max));
        return ent <= sai;
    }

    // Möller–Trumbore, as duas faces
    private static bool Triangulo(Vector3 o, Vector3 d, in TrianguloOclusor tr, out float t, out float u, out float v)
    {
        t = u = v = 0;
        Vector3 e1 = tr.B - tr.A, e2 = tr.C - tr.A;
        Vector3 pv = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, pv);
        if (MathF.Abs(det) < 1e-12f) return false;
        float inv = 1f / det;
        Vector3 tv = o - tr.A;
        u = Vector3.Dot(tv, pv) * inv;
        if (u < 0f || u > 1f) return false;
        Vector3 qv = Vector3.Cross(tv, e1);
        v = Vector3.Dot(d, qv) * inv;
        if (v < 0f || u + v > 1f) return false;
        t = Vector3.Dot(e2, qv) * inv;
        return true;
    }

    /// <summary>O fator num byte por canal, como os consoles leem: 128 = 1 (nada muda), 0 = preto.</summary>
    public static byte Byte(float f) => (byte)Math.Clamp((int)MathF.Round(f * 128f), 0, 128);

    /// <summary>
    /// Os 3 bytes de um fator. Quase 1 em todos os canais (a partir de 124/128, 3% de escuro) vira 128 exato: a superfície
    /// longe de tudo continua com a mesma cor nos 3 vértices (no PS1 o triângulo continua liso, sem custo de degradê).
    /// </summary>
    public static (byte R, byte G, byte B) Bytes(Vector3 f)
    {
        byte r = Byte(f.X), g = Byte(f.Y), b = Byte(f.Z);
        return r >= 124 && g >= 124 && b >= 124 ? ((byte)128, (byte)128, (byte)128) : (r, g, b);
    }

    /// <summary>A cor (0..255) multiplicada pelo byte do fator como os consoles fazem: c · f / 128, até 255.</summary>
    public static byte Aplicar(byte c, byte f) => (byte)Math.Min(255, c * f >> 7);
}
