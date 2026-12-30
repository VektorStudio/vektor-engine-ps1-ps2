using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma área de colisão deitada no chão (y = 0), com a altura em metros.</summary>
public sealed class Ps2FundoForma
{
    public const string Retangulo = "retangulo", Circulo = "circulo", Faixa = "faixa";

    /// <summary><c>retangulo</c> (2 cantos), <c>circulo</c> (o centro e o raio) ou <c>faixa</c> (a linha e a largura).</summary>
    public string Tipo { get; set; } = Retangulo;

    /// <summary>Os pontos no chão, cada um (x, z) em metros, no mundo da engine.</summary>
    public List<double[]> Pontos { get; set; } = [];

    public double Raio { get; set; }
    public double Largura { get; set; } = 1;
    public double Altura { get; set; } = 1;
}

/// <summary>Uma máscara à mão: um polígono na tela (pixels de 640 × 448) a <see cref="Distancia"/> metros da câmera.</summary>
public sealed class Ps2FundoMascara
{
    /// <summary>Os cantos, cada um (px, py) na tela da engine.</summary>
    public List<double[]> Pontos { get; set; } = [];

    /// <summary>A distância no eixo da vista (o w), em metros: o cartão fica de frente para a câmera.</summary>
    public double Distancia { get; set; } = 3;
}

/// <summary>Uma passagem entre salas pré-renderizadas (porta, estrada ou caminho) que gera <c>ps2.porta</c>.</summary>
public sealed class Ps2FundoPassagem
{
    public string Nome { get; set; } = "Porta";
    public string DestinoSala { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Raio { get; set; } = 1.2;
    public double ChegadaX { get; set; }
    public double ChegadaZ { get; set; }
    public string Tipo { get; set; } = "Porta";
}

/// <summary>Uma camada animada sobre o fundo pré-renderizado no PS2 (neon, brilho, névoa, fumaça, água).</summary>
public sealed class Ps2FundoCamadaAnimada
{
    public string Nome { get; set; } = "Neon";
    public float X { get; set; } = 160;
    public float Y { get; set; } = 80;
    public float W { get; set; } = 140;
    public float H { get; set; } = 48;
    public float ZMetros { get; set; } = 4.0f;
    public int R { get; set; } = 255;
    public int G { get; set; } = 120;
    public int B { get; set; } = 60;
    public int A { get; set; } = 72;
    /// <summary>0 = normal alpha, 1 = aditivo (brilho/neon), 2 = subtrativo (sombra/fumaça).</summary>
    public int Modo { get; set; } = 1;
    public float ScrollX { get; set; }
    public float ScrollY { get; set; }
    public float FlickerHz { get; set; } = 2.0f;
    public float PulseAmp { get; set; } = 0.4f;
    public bool ZTeste { get; set; } = true;
}

/// <summary>As fontes do Z que entram no fundo; o Z final é o maior das ligadas (o teste GEQUAL da engine).</summary>
public sealed class Ps2FundoFontesZ
{
    /// <summary>As formas da colisão como volumes (caixa, cilindro, faixa em prismas).</summary>
    public bool Formas { get; set; } = true;

    /// <summary>As máscaras à mão (os cartões a d metros).</summary>
    public bool Mascaras { get; set; } = true;

    /// <summary>A IA de profundidade (Depth-Anything V2 Small), calibrada pelo chão.</summary>
    public bool Ia { get; set; }

    /// <summary>Com a cena do Blender: o Z dos triângulos dela (como o <c>ps1cli ps2 fundo --cena</c>).</summary>
    public bool Render { get; set; } = true;
}

/// <summary>
/// O <c>&lt;projeto&gt;/fundos/&lt;NOME&gt;.fundo.json</c>: a fonte de um fundo pré-renderizado (a imagem ou a cena, a câmera,
/// as formas, as máscaras, as fontes do Z e a zona da câmera). O Studio e o <c>ps1cli ps2 fundo --de</c> refazem o .FND e o
/// Lua a partir dele.
/// </summary>
public sealed class Ps2FundoCenaDoc
{
    public int Versao { get; set; } = 1;

    /// <summary>O nome no disco (de 1 a 8 letras, números ou _): <c>disco/FUNDOS/&lt;NOME&gt;.FND</c>.</summary>
    public string Nome { get; set; } = "F01";

    /// <summary>A sala do jogo (o nome do <c>entrar_sala(nome)</c>): o Lua gerado põe o fundo na função dela.</summary>
    public string Sala { get; set; } = "";

    /// <summary>A imagem própria (PNG, JPG), relativa ao projeto ou absoluta; vazia quando a fonte é a cena.</summary>
    public string Imagem { get; set; } = "";

    /// <summary>A cena (.blend, .glb, .gltf) que o Blender renderiza; vazia quando a fonte é a imagem.</summary>
    public string Cena { get; set; } = "";

    /// <summary>A posição da câmera (x, y, z) em metros.</summary>
    public double[] Camera { get; set; } = [0, 1.7, 5];

    /// <summary>O ponto para onde a câmera olha (x, y, z).</summary>
    public double[] Alvo { get; set; } = [0, 1, 0];

    public bool TelaLarga { get; set; }
    public List<Ps2FundoForma> Formas { get; set; } = [];
    public List<Ps2FundoMascara> Mascaras { get; set; } = [];
    public List<Ps2FundoPassagem> Passagens { get; set; } = [];
    public List<Ps2FundoCamadaAnimada> CamadasAnimadas { get; set; } = [];
    public Ps2FundoFontesZ Fontes { get; set; } = new();

    /// <summary>A zona da câmera (x1, y1, z1, x2, y2, z2); null = a automática (<see cref="Ps2FundoCena.ZonaAutomatica"/>).</summary>
    public double[]? Zona { get; set; }

    /// <summary>Os lados do cilindro do círculo no Z.</summary>
    public int LadosCilindro { get; set; } = 16;

    [JsonIgnore] public Vector3 Pos => V(Camera);
    [JsonIgnore] public Vector3 AlvoV => V(Alvo);

    private static Vector3 V(double[] a) => a is { Length: 3 } ? new Vector3((float)a[0], (float)a[1], (float)a[2]) : Vector3.Zero;
}

/// <summary>O ajuste da IA pelo chão: <c>1/w = A · ia + B</c>; o erro médio em metros e relativo nas amostras usadas.</summary>
public sealed record Ps2FundoCalibracao(bool Ok, double A, double B, int Amostras, int Descartadas, double ErroMedioM, double ErroMedioRel, string Motivo);

/// <summary>O que o salvar gravou.</summary>
public sealed record Ps2FundoCenaResultado(string Fnd, string Previa, string Json, string Lua, long Bytes, double Cobertura, int Paredes, string Relatorio, TimeSpan Tempo);

/// <summary>As camadas desenhadas por cima da prévia.</summary>
public sealed record Ps2FundoCamadas(bool Grade = true, bool Formas = true, bool Mascaras = true, bool Zona = true, bool MostrarZ = false);

/// <summary>
/// A câmera da engine com a inversa: o mundo para a tela (<see cref="Ps2Fundo.Projetar(double[], Vector3)"/>) e a tela para
/// o mundo (o raio do pixel pela inversa da WorldView · ViewScreen).
/// </summary>
public sealed class Ps2FundoCamera
{
    public Vector3 Pos { get; }
    public Vector3 Alvo { get; }
    public bool TelaLarga { get; }
    public double[] MundoTela { get; }
    public double[] Inversa { get; }
    private readonly double[] _vs;

    public Ps2FundoCamera(Vector3 pos, Vector3 alvo, bool telaLarga)
    {
        Pos = pos;
        Alvo = alvo;
        TelaLarga = telaLarga;
        MundoTela = Ps2Fundo.MundoTela(pos, alvo, telaLarga);
        Inversa = Ps2FundoCena.Inverter(MundoTela);
        _vs = Ps2Fundo.ViewScreen(telaLarga);
    }

    public static Ps2FundoCamera De(Ps2FundoCenaDoc d) => new(d.Pos, d.AlvoV, d.TelaLarga);

    /// <summary>O eixo da vista (da câmera para o alvo), unitário.</summary>
    public Vector3 Frente => Vector3.Normalize(Alvo - Pos);

    public Ps2FundoPonto Projetar(Vector3 p) => Ps2Fundo.Projetar(MundoTela, p);

    /// <summary>
    /// O ponto do mundo no pixel (px, py) a w metros no eixo da vista: o ponto de recorte
    /// <c>(x/w · w, y/w · w, z, w)</c>, com <c>x/w = (px - 320) / 2048</c>, <c>y/w = (224 - py) / 2048</c> e o z da view_screen
    /// para a profundidade w, vezes a inversa da WorldView · ViewScreen.
    /// </summary>
    public Vector3 Desprojetar(double px, double py, double w)
    {
        double nx = (px - 320) / 2048.0, ny = (224 - py) / 2048.0;
        // a view_screen: z = vz · vs[10] + vs[14], w = vz · vs[11] (vs[11] = -1): na profundidade w, vz = -w
        double cx = nx * w, cy = ny * w, cz = -w * _vs[10] + _vs[14], cw = w;
        double[] m = Inversa;
        double x = cx * m[0] + cy * m[4] + cz * m[8] + cw * m[12];
        double y = cx * m[1] + cy * m[5] + cz * m[9] + cw * m[13];
        double z = cx * m[2] + cy * m[6] + cz * m[10] + cw * m[14];
        double h = cx * m[3] + cy * m[7] + cz * m[11] + cw * m[15];
        return new Vector3((float)(x / h), (float)(y / h), (float)(z / h));
    }

    /// <summary>
    /// O pixel (px, py) no plano horizontal y = <paramref name="altura"/>: o raio do pixel (do ponto em w = 1 ao de w = 2)
    /// cortando o plano. null quando o raio não corta o plano na frente do plano perto (o céu, ou o plano atrás).
    /// </summary>
    public Vector3? NoPlano(double px, double py, double altura, out double w)
    {
        w = 0;
        Vector3 p1 = Desprojetar(px, py, 1), p2 = Desprojetar(px, py, 2);
        double dy = p2.Y - p1.Y;
        if (Math.Abs(dy) < 1e-12) return null;
        double t = (altura - p1.Y) / dy;
        if (!(t >= 0) || t > Ps2Fundo.Longe - Ps2Fundo.Perto) return null;
        w = 1 + t;
        return new Vector3((float)(p1.X + (p2.X - p1.X) * t), (float)altura, (float)(p1.Z + (p2.Z - p1.Z) * t));
    }

    /// <summary>O pixel no chão (y = 0), ou null.</summary>
    public Vector3? NoChao(double px, double py) => NoPlano(px, py, 0, out _);
}

/// <summary>
/// HE17 (22/11/2026): a tela do fundo pré-renderizado (a aba 🗺 Mundo → 🏠 Cena → 🖼 Fundo pré-renderizado do Studio) e o
/// <c>ps1cli ps2 fundo --de</c>. Sobre a conta da câmera de <see cref="Ps2Fundo"/>:
/// <list type="bullet">
/// <item>a inversa (o clique na tela vira o ponto no chão), <see cref="Ps2FundoCamera"/>;</item>
/// <item>as formas da colisão como volumes no Z e como caixas do <c>ps2.parede</c>;</item>
/// <item>as máscaras à mão (o Z constante a d metros);</item>
/// <item>a IA de profundidade (Depth-Anything V2 Small) calibrada pelo chão, por mínimos quadrados na profundidade inversa;</item>
/// <item>a prévia (a imagem em 256 cores, a grade, as formas, as máscaras e o boneco de 1,7 m escondido pelo mesmo Z);</item>
/// <item>o json da fonte, o .FND e o <c>scripts/fundos_gerado.lua</c>.</item>
/// </list>
/// </summary>
public static class Ps2FundoCena
{
    public const string PastaFundos = "fundos";
    public const string ExtensaoJson = ".fundo.json";
    public const string ModuloLua = "fundos_gerado";
    public const string ArquivoLua = ModuloLua + ".lua";

    /// <summary>As caixas de colisão de uma sala na engine (<c>MUNDO_PAREDES</c> do engines/ps2/modelo3d/src/mundo.h).</summary>
    public const int ParedesMax = 48;

    /// <summary>As zonas de câmera de uma sala na engine (<c>CAMERA_ZONAS</c> do camera.h).</summary>
    public const int ZonasMax = 16;

    /// <summary>A IA fica um pouco mais longe que a calibração (3%): o pé do boneco no chão não some no chão da IA.</summary>
    public const double MargemIa = 0.03;

    /// <summary>O boneco da prévia: 1,7 m de altura, 0,25 m de raio.</summary>
    public const double BonecoAltura = 1.7, BonecoRaio = 0.25;

    private const double DoisA30 = 1073741824.0;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // ------------------------------------------------------------------ a matriz inversa

    /// <summary>A inversa de uma 4x4 (índices <c>[linha * 4 + coluna]</c>), por Gauss–Jordan com pivô parcial.</summary>
    public static double[] Inverter(double[] m)
    {
        var a = new double[4, 8];
        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 4; j++) a[i, j] = m[i * 4 + j];
            a[i, 4 + i] = 1;
        }
        for (int c = 0; c < 4; c++)
        {
            int p = c;
            for (int i = c + 1; i < 4; i++)
                if (Math.Abs(a[i, c]) > Math.Abs(a[p, c])) p = i;
            if (Math.Abs(a[p, c]) < 1e-15) throw new ArgumentException("a matriz não tem inversa");
            if (p != c)
                for (int j = 0; j < 8; j++) (a[p, j], a[c, j]) = (a[c, j], a[p, j]);
            double d = a[c, c];
            for (int j = 0; j < 8; j++) a[c, j] /= d;
            for (int i = 0; i < 4; i++)
            {
                if (i == c) continue;
                double f = a[i, c];
                if (f == 0) continue;
                for (int j = 0; j < 8; j++) a[i, j] -= f * a[c, j];
            }
        }
        var o = new double[16];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++) o[i * 4 + j] = a[i, 4 + j];
        return o;
    }

    // ------------------------------------------------------------------ a câmera por giro e inclinação

    /// <summary>O giro (yaw) e a inclinação (pitch) da câmera em graus, os do <c>Camera_Olhar</c> da engine.</summary>
    public static (double GiroGraus, double InclinacaoGraus) Giro(Vector3 pos, Vector3 alvo)
    {
        (double pitch, double yaw) = Ps2Fundo.Olhar(pos, alvo);
        return (yaw * 180 / Math.PI, pitch * 180 / Math.PI);
    }

    /// <summary>O alvo a <paramref name="distancia"/> metros da câmera no giro e na inclinação dados (a volta do <see cref="Giro"/>).</summary>
    public static Vector3 AlvoDeGiro(Vector3 pos, double giroGraus, double inclinacaoGraus, double distancia = 5)
    {
        double y = giroGraus * Math.PI / 180, p = Math.Clamp(inclinacaoGraus, -89.5, 89.5) * Math.PI / 180;
        // o Olhar faz yaw = atan2(-dx, -dz) e pitch = atan2(dy, √(dx² + dz²))
        var d = new Vector3((float)(-Math.Sin(y) * Math.Cos(p)), (float)Math.Sin(p), (float)(-Math.Cos(y) * Math.Cos(p)));
        return pos + d * (float)distancia;
    }

    // ------------------------------------------------------------------ o Z

    /// <summary>O Z do GS de um ponto a <paramref name="w"/> metros no eixo da vista: <c>(z/w + 1) · 2^30</c>.</summary>
    public static double ZDaDistancia(double w)
    {
        double l = Ps2Fundo.Longe, p = Ps2Fundo.Perto;
        return (-(l + p) / (l - p) + 2 * l * p / ((l - p) * w) + 1) * DoisA30;
    }

    /// <summary>A volta: a distância no eixo da vista do Z do GS (0 = céu: infinito).</summary>
    public static double DistanciaDoZ(double z)
    {
        double l = Ps2Fundo.Longe, p = Ps2Fundo.Perto;
        double inv = (z / DoisA30 - 1 + (l + p) / (l - p)) * (l - p) / (2 * l * p);
        return inv <= 0 ? double.PositiveInfinity : 1 / inv;
    }

    private static uint U32(double z) => !(z > 0) ? 0u : z >= Ps2Fundo.ZMaximo ? 2147483648u : (uint)z;

    /// <summary>O maior Z pixel a pixel das fontes que existem (o teste GEQUAL); todas nulas = céu.</summary>
    public static uint[] Maximo(params uint[]?[] fontes)
    {
        var o = new uint[Ps2Fundo.Largura * Ps2Fundo.Altura];
        foreach (uint[]? f in fontes)
        {
            if (f == null) continue;
            for (int i = 0; i < o.Length; i++)
                if (f[i] > o[i]) o[i] = f[i];
        }
        return o;
    }

    // ------------------------------------------------------------------ os volumes das formas

    /// <summary>Um prisma de pé: o polígono convexo (x, z) no chão, de y0 a y1 (os lados, a tampa e o fundo).</summary>
    public static List<Ps2FundoTriangulo> Prisma(IReadOnlyList<Vector2> poli, double y0, double y1)
    {
        var o = new List<Ps2FundoTriangulo>();
        int n = poli.Count;
        if (n < 3) return o;
        Vector3 B(int i) => new(poli[i % n].X, (float)y0, poli[i % n].Y);
        Vector3 T(int i) => new(poli[i % n].X, (float)y1, poli[i % n].Y);
        for (int i = 0; i < n; i++)
        {
            o.Add(new Ps2FundoTriangulo(B(i), B(i + 1), T(i + 1)));
            o.Add(new Ps2FundoTriangulo(B(i), T(i + 1), T(i)));
        }
        for (int i = 1; i + 1 < n; i++)
        {
            o.Add(new Ps2FundoTriangulo(B(0), B(i), B(i + 1)));
            o.Add(new Ps2FundoTriangulo(T(0), T(i + 1), T(i)));
        }
        return o;
    }

    /// <summary>A caixa de min a max (12 triângulos).</summary>
    public static List<Ps2FundoTriangulo> Caixa(Vector3 min, Vector3 max) =>
        Prisma([new(min.X, min.Z), new(max.X, min.Z), new(max.X, max.Z), new(min.X, max.Z)], min.Y, max.Y);

    /// <summary>O cilindro de pé, de N lados, com a base em y = 0.</summary>
    public static List<Ps2FundoTriangulo> Cilindro(double cx, double cz, double raio, double altura, int lados)
    {
        lados = Math.Clamp(lados, 3, 128);
        var poli = new List<Vector2>(lados);
        for (int i = 0; i < lados; i++)
        {
            double a = 2 * Math.PI * i / lados;
            poli.Add(new Vector2((float)(cx + raio * Math.Cos(a)), (float)(cz + raio * Math.Sin(a))));
        }
        return Prisma(poli, 0, altura);
    }

    private static List<(double X, double Z)> Pts(Ps2FundoForma f) =>
        [.. f.Pontos.Where(p => p is { Length: >= 2 }).Select(p => (p[0], p[1]))];

    /// <summary>Os 4 cantos (x, z) do pedaço da faixa de a até b, com a largura dada.</summary>
    private static Vector2[] Retangulo(Vector2 a, Vector2 b, double largura)
    {
        Vector2 d = b - a;
        float l = d.Length();
        Vector2 u = l > 1e-6f ? d / l : new Vector2(1, 0);
        Vector2 n = new Vector2(-u.Y, u.X) * (float)(largura / 2);
        return [a + n, a - n, b - n, b + n];
    }

    /// <summary>Os triângulos do volume de uma forma (o Z das formas).</summary>
    public static List<Ps2FundoTriangulo> Volume(Ps2FundoForma f, int lados = 16)
    {
        var p = Pts(f);
        double h = Math.Max(0.01, f.Altura);
        switch (f.Tipo)
        {
            case Ps2FundoForma.Retangulo when p.Count >= 2:
                return Caixa(new Vector3((float)Math.Min(p[0].X, p[1].X), 0, (float)Math.Min(p[0].Z, p[1].Z)),
                             new Vector3((float)Math.Max(p[0].X, p[1].X), (float)h, (float)Math.Max(p[0].Z, p[1].Z)));
            case Ps2FundoForma.Circulo when p.Count >= 1 && f.Raio > 0:
                return Cilindro(p[0].X, p[0].Z, f.Raio, h, lados);
            case Ps2FundoForma.Faixa when p.Count >= 2 && f.Largura > 0:
                var o = new List<Ps2FundoTriangulo>();
                for (int i = 0; i + 1 < p.Count; i++)
                    o.AddRange(Prisma(Retangulo(new((float)p[i].X, (float)p[i].Z), new((float)p[i + 1].X, (float)p[i + 1].Z), f.Largura), 0, h));
                // as juntas: um cilindro do diâmetro da faixa em cada canto do meio (a quina de fora não abre)
                for (int i = 1; i + 1 < p.Count; i++) o.AddRange(Cilindro(p[i].X, p[i].Z, f.Largura / 2, h, 12));
                return o;
            default:
                return [];
        }
    }

    /// <summary>Os triângulos de todas as formas.</summary>
    public static List<Ps2FundoTriangulo> TriangulosDasFormas(Ps2FundoCenaDoc d) => [.. d.Formas.SelectMany(f => Volume(f, d.LadosCilindro))];

    /// <summary>
    /// As caixas do <c>ps2.parede</c> que cobrem a forma (de y = 0 à altura). O retângulo e o círculo viram uma caixa; a faixa,
    /// uma por trecho quando o trecho está no eixo, ou pedaços do tamanho da largura (a caixa de cada pedaço cobre o
    /// retângulo dele) quando o trecho é na diagonal. Cada lado fica com pelo menos 2 cm (a engine recusa caixa sem volume).
    /// </summary>
    public static List<(Vector3 Min, Vector3 Max)> Paredes(Ps2FundoForma f)
    {
        var p = Pts(f);
        double h = Math.Max(0.01, f.Altura);
        var o = new List<(Vector3, Vector3)>();
        void Por(double x0, double z0, double x1, double z1)
        {
            double ax = Math.Min(x0, x1), bx = Math.Max(x0, x1), az = Math.Min(z0, z1), bz = Math.Max(z0, z1);
            if (bx - ax < 0.02) { double m = (ax + bx) / 2; ax = m - 0.01; bx = m + 0.01; }
            if (bz - az < 0.02) { double m = (az + bz) / 2; az = m - 0.01; bz = m + 0.01; }
            o.Add((new Vector3((float)ax, 0, (float)az), new Vector3((float)bx, (float)h, (float)bz)));
        }
        switch (f.Tipo)
        {
            case Ps2FundoForma.Retangulo when p.Count >= 2:
                Por(p[0].X, p[0].Z, p[1].X, p[1].Z);
                break;
            case Ps2FundoForma.Circulo when p.Count >= 1 && f.Raio > 0:
                Por(p[0].X - f.Raio, p[0].Z - f.Raio, p[0].X + f.Raio, p[0].Z + f.Raio);
                break;
            case Ps2FundoForma.Faixa when p.Count >= 2 && f.Largura > 0:
                for (int i = 0; i + 1 < p.Count; i++)
                {
                    var a = new Vector2((float)p[i].X, (float)p[i].Z);
                    var b = new Vector2((float)p[i + 1].X, (float)p[i + 1].Z);
                    float len = Vector2.Distance(a, b);
                    if (len < 1e-4f) continue;
                    Vector2 u = (b - a) / len;
                    bool noEixo = Math.Min(Math.Abs(u.X), Math.Abs(u.Y)) < 0.05;
                    int n = noEixo ? 1 : Math.Max(1, (int)Math.Ceiling(len / Math.Max(0.25, f.Largura)));
                    for (int k = 0; k < n; k++)
                    {
                        Vector2[] r = Retangulo(a + (b - a) * (k / (float)n), a + (b - a) * ((k + 1) / (float)n), f.Largura);
                        Por(r.Min(q => q.X), r.Min(q => q.Y), r.Max(q => q.X), r.Max(q => q.Y));
                    }
                }
                break;
        }
        return o;
    }

    /// <summary>Todas as caixas de colisão do fundo.</summary>
    public static List<(Vector3 Min, Vector3 Max)> ParedesDe(Ps2FundoCenaDoc d) => [.. d.Formas.SelectMany(Paredes)];

    /// <summary>O Z das formas (os volumes no rasterizador da engine).</summary>
    public static uint[] ZFormas(Ps2FundoCenaDoc d, Ps2FundoCamera cam) => Ps2Fundo.RasterizarZ(TriangulosDasFormas(d), cam.Pos, cam.Alvo, cam.TelaLarga);

    // ------------------------------------------------------------------ as máscaras à mão

    /// <summary>
    /// O Z das máscaras: cada polígono (na tela) é um cartão de frente para a câmera a d metros (o Z constante
    /// <see cref="ZDaDistancia"/>); o pixel (i, j) entra quando o ponto (i, j) está dentro (par ou ímpar, como o RasterizarZ amostra).
    /// </summary>
    public static uint[] ZMascaras(IEnumerable<Ps2FundoMascara> mascaras)
    {
        int lw = Ps2Fundo.Largura, lh = Ps2Fundo.Altura;
        var o = new uint[lw * lh];
        var xs = new List<double>();
        foreach (Ps2FundoMascara m in mascaras)
        {
            var p = m.Pontos.Where(q => q is { Length: >= 2 }).ToList();
            if (p.Count < 3 || !(m.Distancia >= Ps2Fundo.Perto)) continue;
            uint z = U32(ZDaDistancia(m.Distancia));
            int y0 = Math.Max(0, (int)Math.Ceiling(p.Min(q => q[1]))), y1 = Math.Min(lh - 1, (int)Math.Floor(p.Max(q => q[1])));
            for (int j = y0; j <= y1; j++)
            {
                xs.Clear();
                for (int k = 0; k < p.Count; k++)
                {
                    double[] a = p[k], b = p[(k + 1) % p.Count];
                    // a regra meio aberta: a aresta conta de y mínimo (incluído) a y máximo (fora)
                    if ((a[1] <= j && b[1] > j) || (b[1] <= j && a[1] > j))
                        xs.Add(a[0] + (j - a[1]) * (b[0] - a[0]) / (b[1] - a[1]));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int i0 = Math.Max(0, (int)Math.Ceiling(xs[k])), i1 = Math.Min(lw - 1, (int)Math.Ceiling(xs[k + 1]) - 1);
                    for (int i = i0; i <= i1; i++)
                        if (z > o[j * lw + i]) o[j * lw + i] = z;
                }
            }
        }
        return o;
    }

    // ------------------------------------------------------------------ a IA calibrada pelo chão

    /// <summary>
    /// Ajusta a saída da IA (a profundidade inversa relativa, uma por pixel de 640 × 448) ao chão: nos pixels em que o raio
    /// corta y = 0 a até <paramref name="longeMax"/> metros e que não estão em <paramref name="fora"/> (as formas e as
    /// máscaras), a verdade é o 1/w do chão; os mínimos quadrados dão <c>1/w = A · ia + B</c>. Uma segunda passada tira as
    /// amostras com o resíduo acima de 3 desvios robustos (o que está no chão da imagem sem ser chão: um móvel sem forma).
    /// Com a <paramref name="zona"/>, só o chão dentro dela entra (o <see cref="ZFinal"/> passa a zona da câmera).
    /// </summary>
    public static Ps2FundoCalibracao Calibrar(float[] ia, Ps2FundoCamera cam, bool[]? fora, int passo = 2, double longeMax = 60, double[]? zona = null)
    {
        // com a zona (x1, y1, z1, x2, y2, z2): só o chão dentro dela (o chão onde se anda, não o que o plano y = 0 teria
        // atrás de uma parede pintada)
        bool Dentro(Vector3 p) => zona is not { Length: 6 } z
            || (p.X >= Math.Min(z[0], z[3]) && p.X <= Math.Max(z[0], z[3]) && p.Z >= Math.Min(z[2], z[5]) && p.Z <= Math.Max(z[2], z[5]));
        int lw = Ps2Fundo.Largura, lh = Ps2Fundo.Altura;
        if (ia.Length != lw * lh) return new(false, 0, 0, 0, 0, 0, 0, $"a IA tem {ia.Length} valores (eram {lw * lh})");
        var xs = new List<double>();
        var ys = new List<double>();
        for (int j = 0; j < lh; j += passo)
            for (int i = 0; i < lw; i += passo)
            {
                int k = j * lw + i;
                if (fora != null && fora[k]) continue;
                if (cam.NoPlano(i, j, 0, out double w) is not { } chao || w > longeMax || !Dentro(chao)) continue;
                float v = ia[k];
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                xs.Add(v);
                ys.Add(1 / w);
            }
        if (xs.Count < 50) return new(false, 0, 0, xs.Count, 0, 0, 0, $"o chão aparece em só {xs.Count} amostras (mínimo 50): a câmera vê o chão?");
        var usar = Enumerable.Repeat(true, xs.Count).ToArray();
        (double a, double b) = Ajustar(xs, ys, usar);
        var res = new double[xs.Count];
        int descartadas = 0;
        // as passadas de novo: o resíduo de todas contra o ajuste de agora, o desvio robusto (a mediana · 1,4826, que aguenta
        // até metade de amostras erradas) e o ajuste só com as que ficam a até 3 desvios; para quando o grupo não muda
        for (int passada = 0; passada < 8; passada++)
        {
            for (int i = 0; i < xs.Count; i++) res[i] = Math.Abs(ys[i] - (a * xs[i] + b));
            double mad = res.Order().ElementAt(res.Length / 2) * 1.4826;
            double limite = Math.Max(3 * mad, 1e-6);
            int fora2 = 0;
            bool mudou = false;
            for (int i = 0; i < xs.Count; i++)
            {
                bool u = res[i] <= limite;
                if (u != usar[i]) mudou = true;
                usar[i] = u;
                if (!u) fora2++;
            }
            if (xs.Count - fora2 < 50)
            {
                Array.Fill(usar, true);
                (a, b) = Ajustar(xs, ys, usar);
                descartadas = 0;
                break;
            }
            descartadas = fora2;
            (a, b) = Ajustar(xs, ys, usar);
            if (!mudou) break;
        }
        if (!(a > 0)) return new(false, a, b, xs.Count, descartadas, 0, 0, "a IA não acompanha o chão (o perto não fica maior que o longe)");
        double soma = 0, somaRel = 0;
        int n = 0;
        for (int i = 0; i < xs.Count; i++)
        {
            if (!usar[i]) continue;
            double inv = a * xs[i] + b, wv = 1 / ys[i];
            double wp = inv > 0 ? 1 / inv : longeMax * 10;
            soma += Math.Abs(wp - wv);
            somaRel += Math.Abs(wp - wv) / wv;
            n++;
        }
        return new(true, a, b, n, descartadas, soma / n, somaRel / n, "");
    }

    private static (double A, double B) Ajustar(List<double> xs, List<double> ys, bool[] usar)
    {
        double sx = 0, sy = 0, n = 0;
        for (int i = 0; i < xs.Count; i++)
            if (usar[i])
            {
                sx += xs[i];
                sy += ys[i];
                n++;
            }
        double mx = sx / n, my = sy / n, cxy = 0, cxx = 0;
        for (int i = 0; i < xs.Count; i++)
            if (usar[i])
            {
                cxy += (xs[i] - mx) * (ys[i] - my);
                cxx += (xs[i] - mx) * (xs[i] - mx);
            }
        double a = cxx > 0 ? cxy / cxx : 0;
        return (a, my - a * mx);
    }

    /// <summary>O Z da IA calibrada: <c>w = 1 / (A · ia + B)</c>, mais longe pela <paramref name="margem"/>; além do plano longe = céu.</summary>
    public static uint[] ZDaIa(float[] ia, Ps2FundoCalibracao c, double margem = MargemIa)
    {
        var o = new uint[ia.Length];
        if (!c.Ok) return o;
        for (int k = 0; k < ia.Length; k++)
        {
            double inv = c.A * ia[k] + c.B;
            if (!(inv > 1 / Ps2Fundo.Longe)) continue;
            double w = Math.Max(Ps2Fundo.Perto, 1 / inv * (1 + margem));
            if (w >= Ps2Fundo.Longe) continue;
            o[k] = U32(ZDaDistancia(w));
        }
        return o;
    }

    // ------------------------------------------------------------------ o Z final

    /// <summary>
    /// O Z final do fundo: o maior das fontes ligadas (as formas, as máscaras, a IA calibrada sem os pixels das formas e das
    /// máscaras, e o Z da cena do Blender). <paramref name="calibracao"/> sai preenchida quando a IA entra.
    /// </summary>
    public static uint[] ZFinal(Ps2FundoCenaDoc d, Ps2FundoCamera cam, uint[]? zRender, float[]? ia, out Ps2FundoCalibracao? calibracao)
    {
        calibracao = null;
        uint[]? zf = d.Fontes.Formas && d.Formas.Count > 0 ? ZFormas(d, cam) : null;
        uint[]? zm = d.Fontes.Mascaras && d.Mascaras.Count > 0 ? ZMascaras(d.Mascaras) : null;
        uint[]? zi = null;
        if (d.Fontes.Ia && ia != null)
        {
            // o chão da calibração não pode estar debaixo de uma forma ou de uma máscara (lá a imagem não é chão)
            uint[] fz = zf ?? (d.Formas.Count > 0 ? ZFormas(d, cam) : new uint[ia.Length]);
            uint[] mz = zm ?? (d.Mascaras.Count > 0 ? ZMascaras(d.Mascaras) : new uint[ia.Length]);
            var fora = new bool[ia.Length];
            for (int k = 0; k < fora.Length; k++) fora[k] = fz[k] != 0 || mz[k] != 0;
            calibracao = Calibrar(ia, cam, fora, zona: Zona(d));
            if (calibracao.Ok) zi = ZDaIa(ia, calibracao);
        }
        return Maximo(zf, zm, zi, d.Fontes.Render ? zRender : null);
    }

    // ------------------------------------------------------------------ a imagem

    /// <summary>
    /// A imagem do usuário no tamanho da tela da engine: cortada no meio para o formato da tela (4:3 ou 16:9; a de 640 × 448
    /// já está) e esticada para 640 × 448 (os pixels da engine não são quadrados), com o filtro alto do Skia.
    /// </summary>
    public static ImagemRgba AjustarImagem(string arquivo, bool telaLarga)
    {
        using SkiaSharp.SKBitmap src = SkiaSharp.SKBitmap.Decode(arquivo) ?? throw new InvalidDataException($"{Path.GetFileName(arquivo)} não abre como imagem");
        int lw = Ps2Fundo.Largura, lh = Ps2Fundo.Altura;
        var corte = new SkiaSharp.SKRect(0, 0, src.Width, src.Height);
        if (src.Width != lw || src.Height != lh)
        {
            double alvo = telaLarga ? 16.0 / 9.0 : 4.0 / 3.0, asp = (double)src.Width / src.Height;
            if (asp > alvo * 1.001)
            {
                float nw = (float)(src.Height * alvo);
                corte = new SkiaSharp.SKRect((src.Width - nw) / 2, 0, (src.Width + nw) / 2, src.Height);
            }
            else if (asp < alvo / 1.001)
            {
                float nh = (float)(src.Width / alvo);
                corte = new SkiaSharp.SKRect(0, (src.Height - nh) / 2, src.Width, (src.Height + nh) / 2);
            }
        }
        using var dst = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(lw, lh, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
        using (var tela = new SkiaSharp.SKCanvas(dst))
        using (var tinta = new SkiaSharp.SKPaint { FilterQuality = SkiaSharp.SKFilterQuality.High, IsAntialias = true })
        {
            tela.Clear(SkiaSharp.SKColors.Black);
            tela.DrawBitmap(src, corte, new SkiaSharp.SKRect(0, 0, lw, lh), tinta);
        }
        return new ImagemRgba(lw, lh, [.. dst.Pixels.Select(c => new RgbaColor(c.Red, c.Green, c.Blue, 255))]);
    }

    // ------------------------------------------------------------------ a zona da câmera

    /// <summary>
    /// A zona padrão: o chão que a câmera vê a até 12 m (amostrado a cada 16 pixels) junto com as caixas das formas, de
    /// y = 0 a 3 m (ou à forma mais alta). Sem chão à vista e sem formas: 6 × 6 m em volta do alvo.
    /// </summary>
    public static double[] ZonaAutomatica(Ps2FundoCenaDoc d)
    {
        var cam = Ps2FundoCamera.De(d);
        double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue, y1 = 3;
        for (int j = 0; j <= Ps2Fundo.Altura; j += 16)
            for (int i = 0; i <= Ps2Fundo.Largura; i += 16)
                if (cam.NoPlano(i, j, 0, out double w) is { } p && w <= 12)
                {
                    x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z);
                }
        foreach (var (mn, mx) in ParedesDe(d))
        {
            x0 = Math.Min(x0, mn.X); x1 = Math.Max(x1, mx.X); z0 = Math.Min(z0, mn.Z); z1 = Math.Max(z1, mx.Z); y1 = Math.Max(y1, mx.Y);
        }
        if (x0 > x1)
        {
            Vector3 a = d.AlvoV;
            (x0, x1, z0, z1) = (a.X - 3, a.X + 3, a.Z - 3, a.Z + 3);
        }
        static double R(double v) => Math.Round(v, 2);
        return [R(x0), 0, R(z0), R(x1), R(y1), R(z1)];
    }

    /// <summary>A zona do fundo: a do json ou a automática.</summary>
    public static double[] Zona(Ps2FundoCenaDoc d) => d.Zona is { Length: 6 } z ? z : ZonaAutomatica(d);

    // ------------------------------------------------------------------ a prévia

    /// <summary>A cápsula do boneco (de pé em <paramref name="pes"/>), em triângulos.</summary>
    public static List<Ps2FundoTriangulo> Capsula(Vector3 pes, double altura = BonecoAltura, double raio = BonecoRaio, int lados = 12, int aneis = 4)
    {
        var rings = new List<(double Y, double R)>();
        for (int k = 0; k <= aneis; k++)
        {
            double a = -Math.PI / 2 + k * (Math.PI / 2) / aneis;
            rings.Add((raio + raio * Math.Sin(a), raio * Math.Cos(a)));
        }
        for (int k = 0; k <= aneis; k++)
        {
            double a = k * (Math.PI / 2) / aneis;
            rings.Add((altura - raio + raio * Math.Sin(a), raio * Math.Cos(a)));
        }
        Vector3 P(int r, int s)
        {
            double a = 2 * Math.PI * s / lados;
            return pes + new Vector3((float)(rings[r].R * Math.Cos(a)), (float)rings[r].Y, (float)(rings[r].R * Math.Sin(a)));
        }
        var o = new List<Ps2FundoTriangulo>();
        for (int r = 0; r + 1 < rings.Count; r++)
            for (int s = 0; s < lados; s++)
            {
                o.Add(new Ps2FundoTriangulo(P(r, s), P(r, s + 1), P(r + 1, s + 1)));
                o.Add(new Ps2FundoTriangulo(P(r, s), P(r + 1, s + 1), P(r + 1, s)));
            }
        return o;
    }

    /// <summary>A cor do boneco na prévia.</summary>
    public static readonly (byte R, byte G, byte B) CorBoneco = (255, 140, 30);

    /// <summary>O Z do arquivo em tons de cinza: perto = branco, 1/√w (1 m = 255, 4 m = 128, 25 m = 51); o céu, preto.</summary>
    public static ImagemRgba ZEmCinza(ushort[] z16)
    {
        var px = new RgbaColor[z16.Length];
        for (int k = 0; k < px.Length; k++)
        {
            byte g = 0;
            if (z16[k] != 0)
            {
                double w = DistanciaDoZ((double)((uint)z16[k] << 15));
                g = (byte)Math.Clamp(255.0 / Math.Sqrt(Math.Max(1, w)), 8, 255);
            }
            px[k] = new RgbaColor(g, g, g, 255);
        }
        return new ImagemRgba(Ps2Fundo.Largura, Ps2Fundo.Altura, px);
    }

    /// <summary>
    /// A prévia: a imagem (já em 256 cores) ou o Z em cinza, o boneco (a cápsula de 1,7 m, desenhada só onde o Z dela é maior
    /// ou igual ao do fundo como vai ao console, <c>u16 &lt;&lt; 15</c>: o teste GEQUAL da engine), a grade do chão (1 m; mais
    /// fraca onde o fundo está na frente), as formas (arame amarelo), as máscaras (magenta) e a zona da câmera (verde).
    /// </summary>
    public static ImagemRgba Compor(ImagemRgba fundo, ushort[] z16, Ps2FundoCenaDoc d, Vector3? boneco, Ps2FundoCamadas camadas)
    {
        int lw = Ps2Fundo.Largura, lh = Ps2Fundo.Altura;
        if (fundo.Largura != lw || fundo.Altura != lh) throw new ArgumentException($"a prévia é de {lw}x{lh} (veio {fundo.Largura}x{fundo.Altura})");
        var cam = Ps2FundoCamera.De(d);
        ImagemRgba baseIm = camadas.MostrarZ ? ZEmCinza(z16) : fundo;
        var o = new RgbaColor[lw * lh];
        for (int k = 0; k < o.Length; k++)
        {
            RgbaColor c = baseIm.Px[k];
            o[k] = new RgbaColor(c.R, c.G, c.B, 255);
        }
        var im = new ImagemRgba(lw, lh, o);
        if (camadas.Grade)
        {
            // em volta do chão que a câmera mira: 30 m de lado, a linha a cada metro; x = 0 vermelha, z = 0 azul (antes do
            // boneco: a grade é o chão, e ele fica na frente dela)
            Vector3 c0 = cam.NoChao(320, 224) is { } m && Vector3.Distance(m, cam.Pos) < 40 ? m : new Vector3(cam.Alvo.X, 0, cam.Alvo.Z);
            int cx = (int)Math.Round(c0.X), cz = (int)Math.Round(c0.Z);
            (byte R, byte G, byte B) linha = (140, 220, 255), eixoX = (240, 90, 90), eixoZ = (110, 140, 255);
            for (int k = -15; k <= 15; k++)
            {
                int x = cx + k, z = cz + k;
                Linha3D(im, cam, z16, new Vector3(x, 0, cz - 15), new Vector3(x, 0, cz + 15), x == 0 ? eixoX : linha, 0.55);
                Linha3D(im, cam, z16, new Vector3(cx - 15, 0, z), new Vector3(cx + 15, 0, z), z == 0 ? eixoZ : linha, 0.55);
            }
        }
        if (boneco is { } b)
        {
            uint[] zb = Ps2Fundo.RasterizarZ(Capsula(b), cam.Pos, cam.Alvo, cam.TelaLarga);
            var vis = new bool[zb.Length];
            for (int k = 0; k < zb.Length; k++) vis[k] = zb[k] != 0 && zb[k] >= (uint)z16[k] << 15;
            for (int j = 0; j < lh; j++)
                for (int i = 0; i < lw; i++)
                {
                    int k = j * lw + i;
                    if (!vis[k]) continue;
                    bool borda = i == 0 || j == 0 || i == lw - 1 || j == lh - 1 || !vis[k - 1] || !vis[k + 1] || !vis[k - lw] || !vis[k + lw];
                    // a cor chapada com o contorno escuro (a silhueta se lê sobre qualquer fundo)
                    o[k] = borda ? new RgbaColor(60, 30, 10, 255) : new RgbaColor(CorBoneco.R, CorBoneco.G, CorBoneco.B, 255);
                }
        }
        if (camadas.Formas)
            foreach (Ps2FundoForma f in d.Formas) Arame(im, cam, z16, f, d.LadosCilindro);
        if (camadas.Mascaras)
            foreach (Ps2FundoMascara mk in d.Mascaras)
            {
                var p = mk.Pontos.Where(q => q is { Length: >= 2 }).ToList();
                for (int k = 0; k < p.Count; k++)
                {
                    double[] a = p[k], bb = p[(k + 1) % p.Count];
                    if (p.Count < 3 && k == p.Count - 1) break;
                    Linha2D(im, a[0], a[1], bb[0], bb[1], (245, 110, 230), 0.9);
                }
            }
        if (camadas.Zona)
        {
            double[] zn = Zona(d);
            var c = new[] { new Vector3((float)zn[0], 0.02f, (float)zn[2]), new Vector3((float)zn[3], 0.02f, (float)zn[2]), new Vector3((float)zn[3], 0.02f, (float)zn[5]), new Vector3((float)zn[0], 0.02f, (float)zn[5]) };
            for (int k = 0; k < 4; k++) Linha3D(im, cam, null, c[k], c[(k + 1) % 4], (120, 230, 120), 0.8);
        }
        return im;
    }

    private static void Arame(ImagemRgba im, Ps2FundoCamera cam, ushort[] z16, Ps2FundoForma f, int lados)
    {
        var p = Pts(f);
        double h = Math.Max(0.01, f.Altura);
        var cor = ((byte)250, (byte)225, (byte)90);
        void Poli(IReadOnlyList<Vector2> poli)
        {
            for (int i = 0; i < poli.Count; i++)
            {
                Vector2 a = poli[i], b = poli[(i + 1) % poli.Count];
                Linha3D(im, cam, z16, new Vector3(a.X, 0, a.Y), new Vector3(b.X, 0, b.Y), cor, 0.9);
                Linha3D(im, cam, z16, new Vector3(a.X, (float)h, a.Y), new Vector3(b.X, (float)h, b.Y), cor, 0.9);
                if (poli.Count <= 8 || i % Math.Max(1, poli.Count / 8) == 0)
                    Linha3D(im, cam, z16, new Vector3(a.X, 0, a.Y), new Vector3(a.X, (float)h, a.Y), cor, 0.9);
            }
        }
        switch (f.Tipo)
        {
            case Ps2FundoForma.Retangulo when p.Count >= 2:
                Poli([new((float)p[0].X, (float)p[0].Z), new((float)p[1].X, (float)p[0].Z), new((float)p[1].X, (float)p[1].Z), new((float)p[0].X, (float)p[1].Z)]);
                break;
            case Ps2FundoForma.Circulo when p.Count >= 1 && f.Raio > 0:
                var c = new List<Vector2>();
                int n = Math.Clamp(lados, 3, 128);
                for (int i = 0; i < n; i++) c.Add(new((float)(p[0].X + f.Raio * Math.Cos(2 * Math.PI * i / n)), (float)(p[0].Z + f.Raio * Math.Sin(2 * Math.PI * i / n))));
                Poli(c);
                break;
            case Ps2FundoForma.Faixa when p.Count >= 2:
                for (int i = 0; i + 1 < p.Count; i++) Poli(Retangulo(new((float)p[i].X, (float)p[i].Z), new((float)p[i + 1].X, (float)p[i + 1].Z), f.Largura));
                break;
            case Ps2FundoForma.Faixa when p.Count == 1:
            case Ps2FundoForma.Retangulo when p.Count == 1:
                Linha3D(im, cam, z16, new Vector3((float)p[0].X - 0.1f, 0, (float)p[0].Z), new Vector3((float)p[0].X + 0.1f, 0, (float)p[0].Z), cor, 1);
                Linha3D(im, cam, z16, new Vector3((float)p[0].X, 0, (float)p[0].Z - 0.1f), new Vector3((float)p[0].X, 0, (float)p[0].Z + 0.1f), cor, 1);
                break;
        }
    }

    /// <summary>
    /// Uma linha do mundo na prévia: em pedaços de até 25 cm, cada pedaço recortado no plano perto e projetado pela conta da
    /// engine. Com <paramref name="z16"/>, o pedaço atrás do fundo sai mais fraco (um terço).
    /// </summary>
    public static void Linha3D(ImagemRgba im, Ps2FundoCamera cam, ushort[]? z16, Vector3 a, Vector3 b, (byte R, byte G, byte B) cor, double alfa)
    {
        int n = Math.Clamp((int)Math.Ceiling(Vector3.Distance(a, b) / 0.25f), 1, 400);
        for (int k = 0; k < n; k++)
        {
            Vector3 p = Vector3.Lerp(a, b, k / (float)n), q = Vector3.Lerp(a, b, (k + 1) / (float)n);
            Ps2FundoPonto pp = cam.Projetar(p), pq = cam.Projetar(q);
            if (pp.W < 1.01 && pq.W < 1.01) continue;
            if (pp.W < 1.01 || pq.W < 1.01)
            {
                double t = (1.01 - pp.W) / (pq.W - pp.W);
                Vector3 m = Vector3.Lerp(p, q, (float)t);
                if (pp.W < 1.01) pp = cam.Projetar(m);
                else pq = cam.Projetar(m);
            }
            double al = alfa;
            if (z16 != null)
            {
                double zm = (pp.Z + pq.Z) / 2;
                int mx = (int)Math.Round((pp.Px + pq.Px) / 2), my = (int)Math.Round((pp.Py + pq.Py) / 2);
                if (mx >= 0 && my >= 0 && mx < im.Largura && my < im.Altura && ((uint)z16[my * im.Largura + mx] << 15) > zm * 1.0005) al = alfa / 3;
            }
            Linha2D(im, pp.Px, pp.Py, pq.Px, pq.Py, cor, al);
        }
    }

    /// <summary>Uma linha na tela (pixels), misturada com o alfa.</summary>
    public static void Linha2D(ImagemRgba im, double x0, double y0, double x1, double y1, (byte R, byte G, byte B) cor, double alfa)
    {
        if (double.IsNaN(x0 + y0 + x1 + y1)) return;
        double dx = x1 - x0, dy = y1 - y0;
        int n = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)));
        if (n > 4000) return;
        for (int s = 0; s <= n; s++)
        {
            double t = n == 0 ? 0 : s / (double)n;
            int x = (int)Math.Round(x0 + dx * t), y = (int)Math.Round(y0 + dy * t);
            if (x < 0 || y < 0 || x >= im.Largura || y >= im.Altura) continue;
            RgbaColor c = im.Px[y * im.Largura + x];
            c.R = (byte)(c.R + (cor.R - c.R) * alfa);
            c.G = (byte)(c.G + (cor.G - c.G) * alfa);
            c.B = (byte)(c.B + (cor.B - c.B) * alfa);
        }
    }

    // ------------------------------------------------------------------ o json

    public static string CaminhoJson(string projeto, string nome) => Path.Combine(projeto, PastaFundos, nome.ToUpperInvariant() + ExtensaoJson);

    public static string Serializar(Ps2FundoCenaDoc d) => JsonSerializer.Serialize(d, Json);

    public static Ps2FundoCenaDoc Desserializar(string texto) =>
        JsonSerializer.Deserialize<Ps2FundoCenaDoc>(texto, Json) ?? throw new InvalidDataException("o .fundo.json está vazio");

    public static Ps2FundoCenaDoc Ler(string arquivo) => Desserializar(File.ReadAllText(arquivo));

    public static void Gravar(string arquivo, Ps2FundoCenaDoc d)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        File.WriteAllText(arquivo, Serializar(d), new UTF8Encoding(false));
    }

    /// <summary>Os fundos do projeto (os <c>fundos/*.fundo.json</c>), em ordem de nome; o que não abre fica de fora.</summary>
    public static List<Ps2FundoCenaDoc> Todos(string projeto)
    {
        string pasta = Path.Combine(projeto, PastaFundos);
        var o = new List<Ps2FundoCenaDoc>();
        if (!Directory.Exists(pasta)) return o;
        foreach (string a in Directory.EnumerateFiles(pasta, "*" + ExtensaoJson).Order(StringComparer.Ordinal))
        {
            try
            {
                o.Add(Ler(a));
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidDataException)
            {
                // um json quebrado não derruba os outros
                System.Diagnostics.Trace.TraceWarning($"[Ps2FundoCena] Fundo ignorado ({a}): {e.Message}");
            }
        }
        return o;
    }

    /// <summary>O caminho do arquivo da fonte (relativo ao projeto ou absoluto).</summary>
    public static string Resolver(string projeto, string caminho) =>
        string.IsNullOrWhiteSpace(caminho) ? "" : Path.IsPathRooted(caminho) ? caminho : Path.GetFullPath(Path.Combine(projeto, caminho));

    /// <summary>O caminho para o json: relativo ao projeto (com /) quando fica dentro dele.</summary>
    public static string Relativo(string projeto, string arquivo)
    {
        string r = Path.GetRelativePath(projeto, arquivo);
        return r.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(r) ? arquivo : r.Replace('\\', '/');
    }

    /// <summary>O nome vale no disco: de 1 a 8 letras maiúsculas, números ou _.</summary>
    public static bool NomeValido(string nome) =>
        nome.Length is >= 1 and <= 8 && nome.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');

    // ------------------------------------------------------------------ o Lua

    private static string N(double v)
    {
        string s = Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    private static string Texto(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal) + "\"";

    /// <summary>
    /// O <c>scripts/fundos_gerado.lua</c>: um módulo (o Studio junta os <c>scripts/*.lua</c> como módulos do
    /// <c>require</c>, <see cref="Ps2Projeto.ModulosLua"/>) com uma função por sala; cada uma chama o <c>ps2.fundo</c> de
    /// cada fundo da sala (a zona da câmera) e o <c>ps2.parede</c> de cada caixa das formas. No jogo.lua:
    /// <c>local fundos = require("fundos_gerado")</c> e, no <c>entrar_sala(nome)</c>, <c>fundos.montar(nome)</c>.
    /// </summary>
    public static string GerarLua(IEnumerable<Ps2FundoCenaDoc> docs)
    {
        var sb = new StringBuilder();
        sb.Append("-- AUTO-GERADO pelo Studio (🗺 Mundo → 🏠 Cena → 🖼 Fundo pré-renderizado, HE17) a partir de fundos/*.fundo.json.\n");
        sb.Append("-- Não edite: é refeito a cada Salvar (e pelo ps1cli ps2 fundo --de).\n");
        sb.Append("-- No jogo.lua:\n--   local fundos = require(\"fundos_gerado\")\n--   function entrar_sala(nome)\n--     fundos.montar(nome)  -- as zonas de câmera e as paredes dos fundos da sala\n--   end\n");
        sb.Append("local M = { salas = {} }\n");
        var porSala = docs.Where(d => NomeValido(d.Nome)).GroupBy(d => d.Sala.Trim()).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var g in porSala)
        {
            sb.Append(CultureInfo.InvariantCulture, $"\nM.salas[{Texto(g.Key)}] = function()\n");
            foreach (Ps2FundoCenaDoc d in g.OrderBy(x => x.Nome, StringComparer.Ordinal))
            {
                double[] z = Zona(d);
                var par = ParedesDe(d);
                sb.Append(CultureInfo.InvariantCulture, $"  -- {d.Nome}: a câmera em {N(d.Camera[0])}, {N(d.Camera[1])}, {N(d.Camera[2])}; {d.Formas.Count} forma(s), {par.Count} caixa(s) de colisão\n");
                sb.Append(CultureInfo.InvariantCulture, $"  ps2.fundo(\"FUNDOS/{d.Nome}.FND\", {N(z[0])}, {N(z[1])}, {N(z[2])}, {N(z[3])}, {N(z[4])}, {N(z[5])})\n");
                foreach (var (mn, mx) in par)
                    sb.Append(CultureInfo.InvariantCulture, $"  ps2.parede({N(mn.X)}, {N(mn.Y)}, {N(mn.Z)}, {N(mx.X)}, {N(mx.Y)}, {N(mx.Z)})\n");
                foreach (Ps2FundoCamadaAnimada ca in d.CamadasAnimadas ?? [])
                    sb.Append(CultureInfo.InvariantCulture,
                        $"  ps2.fundo_camada({N(ca.X)}, {N(ca.Y)}, {N(ca.W)}, {N(ca.H)}, {N(ca.ZMetros)}, {ca.R}, {ca.G}, {ca.B}, {ca.A}, {ca.Modo}, {N(ca.ScrollX)}, {N(ca.ScrollY)}, {N(ca.FlickerHz)}, {N(ca.PulseAmp)}, {(ca.ZTeste ? 1 : 0)})\n");
                foreach (Ps2FundoPassagem p in d.Passagens ?? [])
                {
                    if (string.IsNullOrWhiteSpace(p.DestinoSala)) continue;
                    double r = Math.Max(0.3, p.Raio);
                    sb.Append(CultureInfo.InvariantCulture,
                        $"  ps2.porta({N(p.X - r)}, 0, {N(p.Z - r)}, {N(p.X + r)}, 2.5, {N(p.Z + r)}, {Texto(p.DestinoSala.Trim())}, {N(p.ChegadaX)}, 0, {N(p.ChegadaZ)}) -- {p.Tipo}: {p.Nome}\n");
                }
            }
            sb.Append("end\n");
        }
        sb.Append("\n-- põe os fundos da sala; devolve true quando a sala tem fundo\nfunction M.montar(nome)\n  local f = M.salas[nome]\n  if f then\n    f()\n    return true\n  end\n  return false\nend\n\nreturn M\n");
        return sb.ToString();
    }

    /// <summary>Refaz o <c>scripts/fundos_gerado.lua</c> com todos os fundos do projeto; devolve o caminho.</summary>
    public static string GravarLua(string projeto)
    {
        string arq = Path.Combine(projeto, "scripts", ArquivoLua);
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        File.WriteAllText(arq, GerarLua(Todos(projeto)), new UTF8Encoding(false));
        return arq;
    }

    /// <summary>Os avisos do fundo contra os limites da engine (paredes e zonas por sala).</summary>
    public static List<string> Avisos(string projeto, Ps2FundoCenaDoc d)
    {
        var o = new List<string>();
        var daSala = Todos(projeto).Where(x => x.Sala.Trim() == d.Sala.Trim() && x.Nome != d.Nome).Append(d).ToList();
        int paredes = daSala.Sum(x => ParedesDe(x).Count);
        if (paredes > ParedesMax) o.Add($"a sala \"{d.Sala}\" fica com {paredes} caixas de colisão dos fundos; a engine aceita {ParedesMax} por sala (as de sobra o ps2.parede recusa)");
        if (daSala.Count > ZonasMax) o.Add($"a sala \"{d.Sala}\" tem {daSala.Count} fundos; a engine aceita {ZonasMax} zonas de câmera por sala");
        if (d.Sala.Trim().Length == 0) o.Add("o fundo não tem sala: o Lua gerado põe na sala \"\" (escreva o nome da sala do entrar_sala)");
        return o;
    }

    // ------------------------------------------------------------------ salvar (o Studio e o ps1cli ps2 fundo --de)

    /// <summary>
    /// Refaz tudo a partir do json: a imagem (a própria, ajustada, ou o render do Blender), o Z das fontes ligadas, a
    /// imagem em 256 cores, o <c>disco/FUNDOS/&lt;NOME&gt;.FND</c>, a imagem reduzida em <c>fundos/&lt;NOME&gt;_256.png</c>,
    /// a prévia com a grade e as formas em <c>fundos/&lt;NOME&gt;_previa.png</c>, o json e o
    /// <c>scripts/fundos_gerado.lua</c>. A IA (quando ligada) precisa do <paramref name="repoRoot"/> e do executor.
    /// </summary>
    public static async Task<Ps2FundoCenaResultado> GerarAsync(string projeto, Ps2FundoCenaDoc d, string? repoRoot, IIaExecutor? executor,
        Action<string>? log = null, CancellationToken ct = default)
    {
        var relogio = Stopwatch.StartNew();
        if (!Directory.Exists(projeto)) throw new ArgumentException($"o projeto não existe: {projeto}");
        d.Nome = d.Nome.Trim().ToUpperInvariant();
        if (!NomeValido(d.Nome)) throw new ArgumentException($"o nome \"{d.Nome}\" não vale no disco (de 1 a 8 letras, números ou _)");
        Ps2Fundo.Olhar(d.Pos, d.AlvoV);
        var cam = Ps2FundoCamera.De(d);
        var rel = new StringBuilder();
        string pasta = Ps2Fundo.PastaTemporaria();
        try
        {
            ImagemRgba im;
            uint[]? zRender = null;
            if (d.Cena.Trim().Length > 0)
            {
                string cena = Resolver(projeto, d.Cena);
                log?.Invoke($"o Blender renderiza {Path.GetFileName(cena)}...");
                (string png, List<Ps2FundoTriangulo> tris, string motor) = await Task.Run(() => Ps2Fundo.RenderizarNoBlender(cena, d.Pos, d.AlvoV, d.TelaLarga, pasta, log: log), ct).ConfigureAwait(false);
                im = ImagemRgba.Abrir(png);
                if (im.Largura != Ps2Fundo.Largura || im.Altura != Ps2Fundo.Altura) throw new InvalidDataException($"o Blender gravou {im.Largura}x{im.Altura}");
                zRender = Ps2Fundo.RasterizarZ(tris, d.Pos, d.AlvoV, d.TelaLarga);
                rel.Append(CultureInfo.InvariantCulture, $"Render: {tris.Count} triângulos, motor {motor}.\n");
            }
            else if (d.Imagem.Trim().Length > 0)
            {
                string arq = Resolver(projeto, d.Imagem);
                if (!File.Exists(arq)) throw new ArgumentException($"a imagem não existe: {arq}");
                im = AjustarImagem(arq, d.TelaLarga);
            }
            else throw new ArgumentException("o fundo não tem imagem nem cena");
            float[]? ia = null;
            if (d.Fontes.Ia)
            {
                if (repoRoot == null || executor == null) throw new InvalidOperationException("a IA de profundidade precisa do repositório e do executor");
                var x = new Ps2FundoIa(repoRoot, executor);
                List<string> falta = x.Falta();
                if (falta.Count > 0) throw new InvalidOperationException("a IA de profundidade está ligada, mas falta: " + string.Join("; ", falta));
                log?.Invoke("a IA de profundidade (Depth-Anything V2 Small)...");
                ia = await x.ProfundidadeAsync(im, pasta, ct).ConfigureAwait(false);
            }
            uint[] z = ZFinal(d, cam, zRender, ia, out Ps2FundoCalibracao? cal);
            if (cal != null) rel.Append(Relatorio(cal)).Append('\n');
            ushort[] z16 = Ps2Fundo.ZParaU16(z);
            log?.Invoke("a imagem em 256 cores...");
            (uint[] paleta, byte[] idx, ImagemRgba reduzida) = await Task.Run(() => Ps2Fundo.Reduzir256(im), ct).ConfigureAwait(false);
            string dir = Path.Combine(projeto, "disco", "FUNDOS");
            string fnd = Path.Combine(dir, d.Nome + ".FND");
            int zBytes = Ps2Fundo.Escrever(fnd, new Ps2FundoArquivo(Ps2Fundo.Largura, Ps2Fundo.Altura, d.Pos, d.AlvoV, d.TelaLarga, paleta, idx, z16));
            // a imagem reduzida e a prévia ficam em fundos/, fora do disco/ (tudo o que está em disco/ vai para a ISO)
            Directory.CreateDirectory(Path.Combine(projeto, PastaFundos));
            reduzida.GravarPng(Path.Combine(projeto, PastaFundos, d.Nome + "_256.png"));
            string previa = Path.Combine(projeto, PastaFundos, d.Nome + "_previa.png");
            Compor(reduzida, z16, d, null, new Ps2FundoCamadas()).GravarPng(previa);
            string json = CaminhoJson(projeto, d.Nome);
            Gravar(json, d);
            string lua = GravarLua(projeto);
            int paredes = ParedesDe(d).Count;
            double cob = Ps2Fundo.Cobertura(z16);
            rel.Append(CultureInfo.InvariantCulture, $"{d.Nome}.FND: {new FileInfo(fnd).Length} bytes (o Z em LZ4: {zBytes}), cobertura do Z {100 * cob:0.0}%, {paredes} caixa(s) de colisão.\n");
            foreach (string a in Avisos(projeto, d)) rel.Append("⚠ ").Append(a).Append('\n');
            return new Ps2FundoCenaResultado(fnd, previa, json, lua, new FileInfo(fnd).Length, cob, paredes, rel.ToString().TrimEnd(), relogio.Elapsed);
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>A linha do relatório da calibração.</summary>
    public static string Relatorio(Ps2FundoCalibracao c) => c.Ok
        ? string.Create(CultureInfo.InvariantCulture, $"IA calibrada pelo chão: {c.Amostras} amostras ({c.Descartadas} descartadas), 1/w = {c.A:0.######} · ia + {c.B:0.######}; erro médio {c.ErroMedioM:0.###} m ({100 * c.ErroMedioRel:0.#}%).")
        : "IA não calibrada: " + c.Motivo + ".";
}

/// <summary>
/// A IA de profundidade do fundo: o Depth-Anything V2 Small do <see cref="Ps2Relevo"/> (o mesmo modelo ONNX e o mesmo Python),
/// pelo trabalhador <c>tools/ia_workers/fundo_profundidade.py</c>, que grava a saída crua da rede (a profundidade inversa
/// relativa, em float32) em 640 × 448, sem esticar de 0 a 255 (a calibração precisa da conta linear).
/// </summary>
public sealed class Ps2FundoIa
{
    private readonly IaFerramentas _ia;
    private readonly IIaExecutor _x;

    public Ps2FundoIa(string repoRoot, IIaExecutor executor)
        : this(IaFerramentas.DoAmbienteOuRepositorio(repoRoot), executor)
    {
    }

    public Ps2FundoIa(IaFerramentas ia, IIaExecutor executor)
    {
        _ia = ia;
        _x = executor;
    }

    public string ArquivoModelo => _ia.Modelo(Ps2Relevo.Modelo);
    public string Trabalhador => Path.Combine(_ia.Workers, "fundo_profundidade.py");

    /// <summary>O que falta (vazio = pronto).</summary>
    public List<string> Falta()
    {
        var r = new List<string>();
        if (!File.Exists(_ia.Python)) r.Add($"o Python da Produção IA ({_ia.Python})");
        if (!File.Exists(ArquivoModelo)) r.Add($"o modelo {Ps2Relevo.Modelo} (em {ArquivoModelo})");
        if (!File.Exists(Trabalhador)) r.Add($"o trabalhador {Trabalhador}");
        return r;
    }

    /// <summary>Roda a rede na imagem (640 × 448) e devolve 640 × 448 valores (maior = mais perto).</summary>
    public async Task<float[]> ProfundidadeAsync(ImagemRgba im, string pasta, CancellationToken ct = default)
    {
        List<string> falta = Falta();
        if (falta.Count > 0) throw new InvalidOperationException("falta: " + string.Join("; ", falta));
        Directory.CreateDirectory(pasta);
        string png = Path.Combine(pasta, "ia_entrada.png"), bin = Path.Combine(pasta, "ia_profundidade.bin");
        im.GravarPng(png);
        int lw = Ps2Fundo.Largura, lh = Ps2Fundo.Altura;
        var args = new List<string> { Trabalhador, "--foto", png, "--saida", bin, "--largura", lw.ToString(CultureInfo.InvariantCulture), "--altura", lh.ToString(CultureInfo.InvariantCulture) };
        var amb = new Dictionary<string, string> { ["PS1_IA_DIR"] = _ia.Root };
        IaExecucao r = await _x.RodarAsync(_ia.Python, args, amb, TimeSpan.FromMinutes(5), ct).ConfigureAwait(false);
        if (r.Saida != 0 || !File.Exists(bin))
        {
            string? json = r.Texto.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith('{'));
            throw new InvalidOperationException("a IA de profundidade falhou: " + (json ?? (r.Estourou ? "passou de 5 minutos" : r.Erros.Trim())));
        }
        byte[] b = await File.ReadAllBytesAsync(bin, ct).ConfigureAwait(false);
        if (b.Length != lw * lh * 4) throw new InvalidDataException($"a IA gravou {b.Length} bytes (eram {lw * lh * 4})");
        var o = new float[lw * lh];
        Buffer.BlockCopy(b, 0, o, 0, b.Length);
        return o;
    }
}
