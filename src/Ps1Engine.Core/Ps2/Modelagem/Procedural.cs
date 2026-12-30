using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>As formas da modelagem procedural.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FormaSdf
{
    Esfera, Caixa, Cilindro, Capsula, Toro, Cone,
}

/// <summary>Como a peça se junta ao que veio antes dela na receita.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OperacaoSdf
{
    Uniao, Subtracao, Intersecao,
}

/// <summary>
/// Uma peça da receita procedural, em metros, com o Y para cima (o chão em Y = 0):
/// <list type="bullet">
/// <item><c>tam</c>: a esfera usa o raio (X); a caixa, as meias medidas (X, Y, Z); o cilindro e a cápsula, o raio (X) e a
/// meia altura (Y), em pé no Y; o toro, o raio da volta (X) e o do tubo (Y), deitado no chão; o cone, o raio da base (X) e a
/// altura (Y), com a base em Y = 0 do lugar dele;</item>
/// <item><c>rot</c>: os giros em graus em X, Y e Z (nessa ordem); <c>arredondar</c>: quanto as quinas ficam redondas;</item>
/// <item><c>suave</c>: a junção macia com a peça anterior (0 = quina viva), em metros.</item>
/// </list>
/// </summary>
public sealed class PecaSdf
{
    public FormaSdf Forma { get; set; }
    public float[] Pos { get; set; } = [0, 0, 0];
    public float[] Rot { get; set; } = [0, 0, 0];
    public float[] Tam { get; set; } = [0.5f, 0.5f, 0.5f];
    public float Arredondar { get; set; }
    public OperacaoSdf Operacao { get; set; }
    public float Suave { get; set; }
    public int[] Cor { get; set; } = [180, 180, 180];
}

/// <summary>Uma receita procedural: as peças em ordem e o detalhe (as células no maior lado da caixa).</summary>
public sealed class ReceitaSdf
{
    public List<PecaSdf> Pecas { get; set; } = [];
    public int Celulas { get; set; } = 48;
}

/// <summary>
/// A modelagem procedural da aba 🧱 Modelagem 3D (item 38), com código próprio no lugar dos pacotes Python (build123d,
/// sdf, pyntcloud), que pediriam instalação nova:
/// <list type="number">
/// <item><b>As formas por distância (SDF).</b> Cada peça é uma função que dá a distância de um ponto até a superfície dela
/// (negativa dentro). A união é o mínimo, o corte é o máximo com o negativo da peça, a interseção é o máximo; a junção macia
/// (o "smooth min" polinomial) arredonda o encontro numa faixa de <see cref="PecaSdf.Suave"/> metros.</item>
/// <item><b>A malha (surface nets).</b> O campo é amostrado numa grade; cada célula cortada pela superfície (sinais
/// diferentes nos cantos) ganha um vértice na média dos pontos onde as arestas dela cruzam o zero, e cada aresta da grade
/// que cruza o zero vira um quadrado ligando os vértices das 4 células em volta dela. A malha sai fechada e soldada.</item>
/// <item><b>A nuvem de pontos.</b> Os pontos de um .ply (texto ou binário) ou .xyz viram um campo: a distância com sinal
/// até o plano do ponto mais perto (a normal do arquivo ou, sem ela, a do plano dos vizinhos, virada para fora do
/// centro da nuvem) e a mesma malha.</item>
/// </list>
/// A malha sai no espaço do Studio (Y para baixo, os pés em 0, centrada em X e Z) e passa pela redução de
/// <see cref="Ps2Modelagem.CriarAsset"/> até o limite do PS2.
/// </summary>
public static class Procedural
{
    /// <summary>As células no maior lado: o mínimo e o máximo aceitos.</summary>
    public const int MinCelulas = 8, MaxCelulas = 128;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static ReceitaSdf LerReceita(string json) =>
        JsonSerializer.Deserialize<ReceitaSdf>(json, Json) ?? throw new InvalidDataException("a receita está vazia");

    public static string Gravar(ReceitaSdf r) => JsonSerializer.Serialize(r, Json);

    // ------------------------------------------------------------------ as formas

    private sealed class Peca
    {
        public required PecaSdf D;
        public required Matrix4x4 ParaLocal; // do espaço da receita para o da peça
        public required Vector3 Cor;
    }

    private static float Comp2(float x, float y) => MathF.Sqrt(x * x + y * y);

    /// <summary>A distância de <paramref name="p"/> (no espaço da peça) até a forma, sem o arredondamento.</summary>
    private static float Forma(PecaSdf d, Vector3 p)
    {
        float tx = d.Tam.Length > 0 ? d.Tam[0] : 0.5f, ty = d.Tam.Length > 1 ? d.Tam[1] : tx, tz = d.Tam.Length > 2 ? d.Tam[2] : tx;
        switch (d.Forma)
        {
            case FormaSdf.Esfera:
                return p.Length() - tx;
            case FormaSdf.Caixa:
            {
                Vector3 q = Vector3.Abs(p) - new Vector3(tx, ty, tz);
                return Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0);
            }
            case FormaSdf.Cilindro:
            {
                float dx = Comp2(p.X, p.Z) - tx, dy = MathF.Abs(p.Y) - ty;
                return MathF.Min(MathF.Max(dx, dy), 0) + Comp2(MathF.Max(dx, 0), MathF.Max(dy, 0));
            }
            case FormaSdf.Capsula:
            {
                Vector3 q = p with { Y = p.Y - Math.Clamp(p.Y, -ty, ty) };
                return q.Length() - tx;
            }
            case FormaSdf.Toro:
                return Comp2(Comp2(p.X, p.Z) - tx, p.Y) - ty;
            case FormaSdf.Cone:
                // o triângulo (0,0), (r,0), (0,h) girado em volta do Y
                return Triangulo2D(new Vector2(Comp2(p.X, p.Z), p.Y), new Vector2(0, 0), new Vector2(tx, 0), new Vector2(0, ty));
            default:
                throw new InvalidDataException($"forma desconhecida: {d.Forma}");
        }
    }

    /// <summary>A distância com sinal de um ponto até um triângulo no plano (negativa dentro).</summary>
    private static float Triangulo2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float Seg(Vector2 x, Vector2 y)
        {
            Vector2 e = y - x, w = p - x;
            float t = Math.Clamp(Vector2.Dot(w, e) / Vector2.Dot(e, e), 0, 1);
            return (w - e * t).Length();
        }
        float d = MathF.Min(Seg(a, b), MathF.Min(Seg(b, c), Seg(c, a)));
        static float Lado(Vector2 p, Vector2 x, Vector2 y) => (y.X - x.X) * (p.Y - x.Y) - (y.Y - x.Y) * (p.X - x.X);
        float s1 = Lado(p, a, b), s2 = Lado(p, b, c), s3 = Lado(p, c, a);
        bool dentro = (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
        return dentro ? -d : d;
    }

    /// <summary>Um raio que cobre a peça inteira a partir do lugar dela (para a caixa da grade).</summary>
    private static float Raio(PecaSdf d)
    {
        float tx = d.Tam.Length > 0 ? MathF.Abs(d.Tam[0]) : 0.5f, ty = d.Tam.Length > 1 ? MathF.Abs(d.Tam[1]) : tx, tz = d.Tam.Length > 2 ? MathF.Abs(d.Tam[2]) : tx;
        float r = d.Forma switch
        {
            FormaSdf.Esfera => tx,
            FormaSdf.Caixa => new Vector3(tx, ty, tz).Length(),
            FormaSdf.Cilindro => Comp2(tx, ty),
            FormaSdf.Capsula => tx + ty,
            FormaSdf.Toro => tx + ty,
            _ => Comp2(tx, ty),
        };
        return r + MathF.Abs(d.Arredondar);
    }

    private static List<Peca> Montar(ReceitaSdf r)
    {
        if (r.Pecas.Count == 0) throw new InvalidDataException("a receita não tem peças");
        if (r.Pecas[0].Operacao == OperacaoSdf.Subtracao) throw new InvalidDataException("a 1ª peça não pode ser um corte (não há nada antes dela para cortar)");
        var l = new List<Peca>();
        foreach (PecaSdf d in r.Pecas)
        {
            if (d.Pos.Length != 3 || d.Rot.Length != 3 || d.Tam.Length is < 1 or > 3) throw new InvalidDataException("cada peça tem pos [x,y,z], rot [x,y,z] e tam com 1 a 3 números");
            if (d.Tam.Any(t => !(t > 0) || t > 1000)) throw new InvalidDataException($"a peça {d.Forma} tem uma medida fora de 0 a 1000 m");
            if (d.Cor.Length != 3) throw new InvalidDataException("a cor de cada peça é [r,g,b] de 0 a 255");
            const float g = MathF.PI / 180;
            Matrix4x4 m = Matrix4x4.CreateRotationX(d.Rot[0] * g) * Matrix4x4.CreateRotationY(d.Rot[1] * g) * Matrix4x4.CreateRotationZ(d.Rot[2] * g)
                * Matrix4x4.CreateTranslation(d.Pos[0], d.Pos[1], d.Pos[2]);
            Matrix4x4.Invert(m, out Matrix4x4 inv);
            l.Add(new Peca { D = d, ParaLocal = inv, Cor = new Vector3(Math.Clamp(d.Cor[0], 0, 255), Math.Clamp(d.Cor[1], 0, 255), Math.Clamp(d.Cor[2], 0, 255)) });
        }
        return l;
    }

    private static float Distancia(Peca p, Vector3 x) => Forma(p.D, Vector3.Transform(x, p.ParaLocal)) - p.D.Arredondar;

    /// <summary>O campo da receita num ponto: a distância e a cor (a da peça que manda ali).</summary>
    private static (float D, Vector3 Cor) Campo(List<Peca> pecas, Vector3 x)
    {
        float d = Distancia(pecas[0], x);
        Vector3 cor = pecas[0].Cor;
        for (int i = 1; i < pecas.Count; i++)
        {
            Peca p = pecas[i];
            float b = Distancia(p, x), k = MathF.Max(0, p.D.Suave);
            switch (p.D.Operacao)
            {
                case OperacaoSdf.Uniao:
                    if (k > 0)
                    {
                        float h = Math.Clamp(0.5f + 0.5f * (b - d) / k, 0, 1); // h = 1: fica o que veio antes
                        cor = Vector3.Lerp(p.Cor, cor, h);
                        d = b + (d - b) * h - k * h * (1 - h);
                    }
                    else if (b < d)
                    {
                        d = b;
                        cor = p.Cor;
                    }
                    break;
                case OperacaoSdf.Subtracao:
                    // o corte fica com a cor do que foi cortado
                    if (k > 0)
                    {
                        float h = Math.Clamp(0.5f - 0.5f * (d + b) / k, 0, 1);
                        d = d + (-b - d) * h + k * h * (1 - h);
                    }
                    else d = MathF.Max(d, -b);
                    break;
                case OperacaoSdf.Intersecao:
                    if (k > 0)
                    {
                        float h = Math.Clamp(0.5f - 0.5f * (b - d) / k, 0, 1);
                        cor = Vector3.Lerp(cor, p.Cor, 1 - h);
                        d = b + (d - b) * h + k * h * (1 - h);
                    }
                    else if (b > d)
                    {
                        d = b;
                        cor = p.Cor;
                    }
                    break;
            }
        }
        return (d, cor);
    }

    /// <summary>A malha de uma receita (o espaço do Studio: Y para baixo, os pés em 0, centrada em X e Z).</summary>
    public static SceneMesh Malha(ReceitaSdf r, string nome = "procedural")
    {
        List<Peca> pecas = Montar(r);
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Peca p in pecas.Where(p => p.D.Operacao != OperacaoSdf.Subtracao))
        {
            float raio = Raio(p.D) + MathF.Max(0, p.D.Suave);
            var c = new Vector3(p.D.Pos[0], p.D.Pos[1], p.D.Pos[2]);
            mn = Vector3.Min(mn, c - new Vector3(raio));
            mx = Vector3.Max(mx, c + new Vector3(raio));
        }
        return Rede(x => Campo(pecas, x), mn, mx, Math.Clamp(r.Celulas, MinCelulas, MaxCelulas), nome);
    }

    // ------------------------------------------------------------------ a malha (surface nets)

    /// <summary>
    /// A superfície de nível zero do campo <paramref name="f"/> dentro da caixa (<paramref name="mn"/>, <paramref name="mx"/>),
    /// com <paramref name="celulas"/> células no maior lado (mais uma de folga em cada lado).
    /// </summary>
    public static SceneMesh Rede(Func<Vector3, (float D, Vector3 Cor)> f, Vector3 mn, Vector3 mx, int celulas, string nome)
    {
        Vector3 tam = mx - mn;
        float lado = MathF.Max(tam.X, MathF.Max(tam.Y, tam.Z));
        if (!(lado > 0) || float.IsInfinity(lado)) throw new InvalidDataException("a forma não tem tamanho");
        float h = lado / celulas;
        mn -= new Vector3(h);
        int nx = (int)MathF.Ceiling(tam.X / h) + 2, ny = (int)MathF.Ceiling(tam.Y / h) + 2, nz = (int)MathF.Ceiling(tam.Z / h) + 2;
        int px = nx + 1, py = ny + 1, pz = nz + 1;
        var v = new float[px * py * pz];
        int P(int i, int j, int k) => (k * py + j) * px + i;
        Parallel.For(0, pz, k =>
        {
            for (int j = 0; j < py; j++)
                for (int i = 0; i < px; i++)
                    v[P(i, j, k)] = f(mn + new Vector3(i, j, k) * h).D;
        });
        // os cantos sempre fora: a superfície fecha dentro da grade
        for (int k = 0; k < pz; k++)
            for (int j = 0; j < py; j++)
                for (int i = 0; i < px; i++)
                    if (i == 0 || j == 0 || k == 0 || i == nx || j == ny || k == nz) v[P(i, j, k)] = MathF.Max(v[P(i, j, k)], h * 1e-3f);

        // 1. um vértice por célula cortada
        var idx = new int[nx * ny * nz];
        Array.Fill(idx, -1);
        int C(int i, int j, int k) => (k * ny + j) * nx + i;
        var pos = new List<Vector3>();
        (int, int)[] arestas = [(0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7)];
        var canto = new float[8];
        var cp = new Vector3[8];
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int dentro = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        int di = c & 1, dj = (c >> 1) & 1, dk = (c >> 2) & 1;
                        canto[c] = v[P(i + di, j + dj, k + dk)];
                        cp[c] = new Vector3(i + di, j + dj, k + dk);
                        if (canto[c] < 0) dentro++;
                    }
                    if (dentro == 0 || dentro == 8) continue;
                    Vector3 soma = Vector3.Zero;
                    int n = 0;
                    foreach (var (a, b) in arestas)
                    {
                        if ((canto[a] < 0) == (canto[b] < 0)) continue;
                        float t = canto[a] / (canto[a] - canto[b]);
                        soma += Vector3.Lerp(cp[a], cp[b], t);
                        n++;
                    }
                    idx[C(i, j, k)] = pos.Count;
                    pos.Add(mn + soma / n * h);
                }
            }
        }
        // 2. um quadrado por aresta da grade que cruza o zero (as 4 células em volta dela)
        var quads = new List<(int, int, int, int)>();
        for (int k = 1; k < nz; k++)
            for (int j = 1; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    // a aresta em X de (i,j,k) a (i+1,j,k)
                    float a = v[P(i, j, k)], b = v[P(i + 1, j, k)];
                    if ((a < 0) == (b < 0)) continue;
                    Quad(quads, a < 0, idx[C(i, j - 1, k - 1)], idx[C(i, j, k - 1)], idx[C(i, j, k)], idx[C(i, j - 1, k)]);
                }
        for (int k = 1; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 1; i < nx; i++)
                {
                    float a = v[P(i, j, k)], b = v[P(i, j + 1, k)];
                    if ((a < 0) == (b < 0)) continue;
                    Quad(quads, a < 0, idx[C(i - 1, j, k - 1)], idx[C(i - 1, j, k)], idx[C(i, j, k)], idx[C(i, j, k - 1)]);
                }
        for (int k = 0; k < nz; k++)
            for (int j = 1; j < ny; j++)
                for (int i = 1; i < nx; i++)
                {
                    float a = v[P(i, j, k)], b = v[P(i, j, k + 1)];
                    if ((a < 0) == (b < 0)) continue;
                    Quad(quads, a < 0, idx[C(i - 1, j - 1, k)], idx[C(i, j - 1, k)], idx[C(i, j, k)], idx[C(i - 1, j, k)]);
                }

        // 3. o espaço do Studio: os pés em 0, o meio em X = Z = 0, o Y para baixo
        var m = new SceneMesh { Name = nome };
        if (pos.Count == 0) return m;
        float y0 = pos.Min(p => p.Y), cx = (pos.Min(p => p.X) + pos.Max(p => p.X)) / 2, cz = (pos.Min(p => p.Z) + pos.Max(p => p.Z)) / 2;
        var cores = pos.Select(p => f(p).Cor).ToArray();
        m.Positions.AddRange(pos.Select(p => new Vector3(p.X - cx, -(p.Y - y0), p.Z - cz)));
        foreach (var (a, b, c, d) in quads)
        {
            // a diagonal mais curta divide o quadrado
            bool ac = Vector3.DistanceSquared(pos[a], pos[c]) <= Vector3.DistanceSquared(pos[b], pos[d]);
            (int, int, int)[] tris = ac ? [(a, b, c), (a, c, d)] : [(a, b, d), (b, c, d)];
            foreach (var (x, y, z) in tris)
            {
                Vector3 cm = (cores[x] + cores[y] + cores[z]) / 3;
                // a frente do Studio é a volta horária (a do PS1, como as paredes do Planta): o espelho do Y já a dá
                m.Triangles.Add(new MeshTriangle(x, y, z, (byte)Math.Clamp(cm.X, 0, 255), (byte)Math.Clamp(cm.Y, 0, 255), (byte)Math.Clamp(cm.Z, 0, 255)));
            }
        }
        return m;
    }

    /// <summary>Um quadrado com a frente para fora (o lado positivo do campo).</summary>
    private static void Quad(List<(int, int, int, int)> q, bool primeiroDentro, int a, int b, int c, int d)
    {
        if (a < 0 || b < 0 || c < 0 || d < 0) return;
        q.Add(primeiroDentro ? (a, b, c, d) : (d, c, b, a));
    }

    // ------------------------------------------------------------------ a nuvem de pontos

    /// <summary>Uma nuvem de pontos: as posições (Y para cima), as normais (opcionais) e as cores (opcionais, 0 a 255).</summary>
    public sealed record Nuvem(Vector3[] Pos, Vector3[]? Normais, Vector3[]? Cores);

    /// <summary>Lê um .ply (texto ou binário little-endian; x, y, z e, se houver, nx, ny, nz e red, green, blue) ou um .xyz (x y z [nx ny nz] por linha).</summary>
    public static Nuvem LerNuvem(string arquivo)
    {
        byte[] d = File.ReadAllBytes(arquivo);
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        Nuvem n = ext == ".ply" ? LerPly(d) : LerXyz(Encoding.UTF8.GetString(d));
        if (n.Pos.Length < 8) throw new InvalidDataException($"a nuvem tem {n.Pos.Length} pontos; são precisos pelo menos 8");
        if (n.Pos.Any(p => !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))) throw new InvalidDataException("a nuvem tem um ponto que não é número");
        return n;
    }

    private static Nuvem LerXyz(string texto)
    {
        var pos = new List<Vector3>();
        var nor = new List<Vector3>();
        foreach (string linha in texto.Split('\n'))
        {
            string[] c = linha.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
            if (c.Length < 3 || c[0].StartsWith('#')) continue;
            if (!float.TryParse(c[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) continue;
            pos.Add(new Vector3(x, F(c[1]), F(c[2])));
            if (c.Length >= 6) nor.Add(new Vector3(F(c[3]), F(c[4]), F(c[5])));
        }
        return new Nuvem([.. pos], nor.Count == pos.Count ? [.. nor] : null, null);
        static float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : float.NaN;
    }

    private static Nuvem LerPly(byte[] d)
    {
        // o cabeçalho em texto até "end_header"
        int fim = IndiceDe(d, "end_header");
        if (fim < 0 || !Encoding.ASCII.GetString(d, 0, Math.Min(3, d.Length)).Equals("ply", StringComparison.Ordinal))
            throw new InvalidDataException("não é um .ply (falta o \"ply\" ou o \"end_header\")");
        int dados = fim + "end_header".Length;
        while (dados < d.Length && d[dados] != '\n') dados++;
        dados++;
        string[] linhas = Encoding.ASCII.GetString(d, 0, fim).Split('\n', StringSplitOptions.TrimEntries);
        string formato = "";
        int nv = -1;
        var props = new List<(string Tipo, string Nome)>();
        bool noVertice = false;
        foreach (string l in linhas)
        {
            string[] c = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (c.Length == 0) continue;
            if (c[0] == "format") formato = c[1];
            else if (c[0] == "element")
            {
                noVertice = c[1] == "vertex";
                if (noVertice) nv = int.Parse(c[2], CultureInfo.InvariantCulture);
                else if (nv < 0) throw new InvalidDataException("o .ply tem outro elemento antes dos vértices");
            }
            else if (c[0] == "property" && noVertice)
            {
                if (c[1] == "list") throw new InvalidDataException("o vértice do .ply tem uma lista: não é lido");
                props.Add((c[1], c[2]));
            }
        }
        if (nv <= 0) throw new InvalidDataException("o .ply não tem vértices");
        int ix = props.FindIndex(p => p.Nome == "x"), iy = props.FindIndex(p => p.Nome == "y"), iz = props.FindIndex(p => p.Nome == "z");
        if (ix < 0 || iy < 0 || iz < 0) throw new InvalidDataException("o .ply não tem x, y e z");
        int inx = props.FindIndex(p => p.Nome == "nx"), iny = props.FindIndex(p => p.Nome == "ny"), inz = props.FindIndex(p => p.Nome == "nz");
        int ir = props.FindIndex(p => p.Nome is "red" or "r"), ig = props.FindIndex(p => p.Nome is "green" or "g"), ib = props.FindIndex(p => p.Nome is "blue" or "b");
        var valores = new double[nv][];
        if (formato == "ascii")
        {
            string[] ls = Encoding.ASCII.GetString(d, dados, d.Length - dados).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (ls.Length < nv) throw new InvalidDataException($"o .ply diz {nv} vértices e tem {ls.Length} linhas");
            for (int i = 0; i < nv; i++)
            {
                string[] c = ls[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (c.Length < props.Count) throw new InvalidDataException($"a linha {i + 1} dos vértices do .ply está curta");
                valores[i] = [.. c.Take(props.Count).Select(s => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture))];
            }
        }
        else if (formato == "binary_little_endian")
        {
            int o = dados;
            for (int i = 0; i < nv; i++)
            {
                valores[i] = new double[props.Count];
                for (int k = 0; k < props.Count; k++)
                {
                    int t = Tamanho(props[k].Tipo);
                    if (o + t > d.Length) throw new InvalidDataException("o .ply acaba antes dos vértices");
                    valores[i][k] = props[k].Tipo switch
                    {
                        "char" or "int8" => (sbyte)d[o],
                        "uchar" or "uint8" => d[o],
                        "short" or "int16" => BitConverter.ToInt16(d, o),
                        "ushort" or "uint16" => BitConverter.ToUInt16(d, o),
                        "int" or "int32" => BitConverter.ToInt32(d, o),
                        "uint" or "uint32" => BitConverter.ToUInt32(d, o),
                        "float" or "float32" => BitConverter.ToSingle(d, o),
                        _ => BitConverter.ToDouble(d, o),
                    };
                    o += t;
                }
            }
        }
        else throw new InvalidDataException($"o formato \"{formato}\" do .ply não é lido (só ascii e binary_little_endian)");
        Vector3 V(double[] x, int a, int b, int c) => new((float)x[a], (float)x[b], (float)x[c]);
        bool corBytes = ir >= 0 && props[ir].Tipo is "uchar" or "uint8";
        return new Nuvem([.. valores.Select(x => V(x, ix, iy, iz))],
            inx >= 0 && iny >= 0 && inz >= 0 ? [.. valores.Select(x => V(x, inx, iny, inz))] : null,
            ir >= 0 && ig >= 0 && ib >= 0 ? [.. valores.Select(x => V(x, ir, ig, ib) * (corBytes ? 1 : 255))] : null);
    }

    private static int Tamanho(string tipo) => tipo switch
    {
        "char" or "int8" or "uchar" or "uint8" => 1,
        "short" or "int16" or "ushort" or "uint16" => 2,
        "int" or "int32" or "uint" or "uint32" or "float" or "float32" => 4,
        "double" or "float64" => 8,
        _ => throw new InvalidDataException($"o tipo \"{tipo}\" do .ply não é lido"),
    };

    private static int IndiceDe(byte[] d, string s)
    {
        byte[] b = Encoding.ASCII.GetBytes(s);
        for (int i = 0; i + b.Length <= Math.Min(d.Length, 1 << 16); i++)
            if (d.AsSpan(i, b.Length).SequenceEqual(b)) return i;
        return -1;
    }

    /// <summary>A grade de busca dos vizinhos (células do tamanho <paramref name="h"/>).</summary>
    private sealed class Grade
    {
        private readonly Dictionary<(int, int, int), List<int>> _c = [];
        private readonly Vector3[] _p;
        private readonly float _h;

        public Grade(Vector3[] p, float h)
        {
            _p = p;
            _h = h;
            for (int i = 0; i < p.Length; i++)
            {
                var k = Celula(p[i]);
                if (!_c.TryGetValue(k, out List<int>? l)) _c[k] = l = [];
                l.Add(i);
            }
        }

        private (int, int, int) Celula(Vector3 p) => ((int)MathF.Floor(p.X / _h), (int)MathF.Floor(p.Y / _h), (int)MathF.Floor(p.Z / _h));

        /// <summary>Os <paramref name="k"/> mais perto (procura em anéis de células até achar e confirmar).</summary>
        public List<int> Perto(Vector3 x, int k, int maxAnel = 64)
        {
            var (ci, cj, ck) = Celula(x);
            var achados = new List<(float D, int I)>();
            for (int anel = 0; anel <= maxAnel; anel++)
            {
                for (int a = -anel; a <= anel; a++)
                    for (int b = -anel; b <= anel; b++)
                        for (int c = -anel; c <= anel; c++)
                        {
                            if (Math.Max(Math.Abs(a), Math.Max(Math.Abs(b), Math.Abs(c))) != anel) continue;
                            if (_c.TryGetValue((ci + a, cj + b, ck + c), out List<int>? l))
                                foreach (int i in l) achados.Add((Vector3.DistanceSquared(x, _p[i]), i));
                        }
                // tudo o que está a menos de anel·h já foi visto
                if (achados.Count >= k)
                {
                    achados.Sort((p, q) => p.D.CompareTo(q.D));
                    if (achados[k - 1].D <= anel * _h * (anel * _h)) break;
                }
            }
            achados.Sort((p, q) => p.D.CompareTo(q.D));
            return [.. achados.Take(k).Select(t => t.I)];
        }
    }

    /// <summary>A distância média de cada ponto ao vizinho mais perto (uma amostra de até 2.000 pontos).</summary>
    public static float Espacamento(Vector3[] p)
    {
        Vector3 mn = p.Aggregate(new Vector3(float.MaxValue), Vector3.Min), mx = p.Aggregate(new Vector3(float.MinValue), Vector3.Max);
        float lado = MathF.Max(1e-6f, MathF.Max(mx.X - mn.X, MathF.Max(mx.Y - mn.Y, mx.Z - mn.Z)));
        var g = new Grade(p, lado / MathF.Max(4, MathF.Cbrt(p.Length)));
        int passo = Math.Max(1, p.Length / 2000);
        double soma = 0;
        int n = 0;
        for (int i = 0; i < p.Length; i += passo)
        {
            List<int> v = g.Perto(p[i], 2);
            if (v.Count < 2) continue;
            soma += Vector3.Distance(p[i], p[v[1]]);
            n++;
        }
        return n > 0 ? (float)(soma / n) : lado / 32;
    }

    /// <summary>
    /// As normais de uma nuvem sem elas: a do plano dos <paramref name="k"/> vizinhos (o menor eixo da covariância), virada
    /// para fora do centro da nuvem (vale para formas em volta de um centro; buracos fundos podem virar ao contrário).
    /// </summary>
    public static Vector3[] Normais(Vector3[] p, int k = 12)
    {
        Vector3 centro = p.Aggregate(Vector3.Zero, (a, b) => a + b) / p.Length;
        float h = Espacamento(p) * 2;
        var g = new Grade(p, h);
        var n = new Vector3[p.Length];
        Parallel.For(0, p.Length, i =>
        {
            List<int> viz = g.Perto(p[i], Math.Min(k, p.Length));
            Vector3 m = viz.Aggregate(Vector3.Zero, (a, j) => a + p[j]) / viz.Count;
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (int j in viz)
            {
                Vector3 d = p[j] - m;
                xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z;
                yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z;
            }
            Vector3 v = MenorEixo(xx, xy, xz, yy, yz, zz);
            if (Vector3.Dot(v, p[i] - centro) < 0) v = -v;
            n[i] = v;
        });
        return n;
    }

    /// <summary>O autovetor do menor autovalor de uma matriz simétrica 3x3 (pela iteração da inversa deslocada).</summary>
    private static Vector3 MenorEixo(double xx, double xy, double xz, double yy, double yz, double zz)
    {
        // a potência na matriz (traço·I - A) acha o maior autovetor dela, que é o menor de A
        double t = xx + yy + zz + 1e-12;
        double a = t - xx, b = -xy, c = -xz, d = t - yy, e = -yz, f = t - zz;
        var v = new Vector3(0.577f, 0.577f, 0.577f);
        for (int it = 0; it < 48; it++)
        {
            var w = new Vector3((float)(a * v.X + b * v.Y + c * v.Z), (float)(b * v.X + d * v.Y + e * v.Z), (float)(c * v.X + e * v.Y + f * v.Z));
            float l = w.Length();
            if (l < 1e-20f) return Vector3.UnitY;
            v = w / l;
        }
        return v;
    }

    /// <summary>
    /// A malha de uma nuvem de pontos (no espaço do Studio, como <see cref="Malha"/>): o campo é a distância com sinal até o
    /// plano do ponto mais perto; a cor é a do ponto mais perto (ou cinza). <paramref name="celulas"/> no maior lado.
    /// </summary>
    public static SceneMesh MalhaDaNuvem(Nuvem n, int celulas = 64, string nome = "nuvem")
    {
        Vector3[] nor = n.Normais is { } nn && nn.All(x => x.LengthSquared() > 1e-12f) ? [.. nn.Select(Vector3.Normalize)] : Normais(n.Pos);
        float esp = Espacamento(n.Pos);
        var g = new Grade(n.Pos, esp * 2);
        Vector3 mn = n.Pos.Aggregate(new Vector3(float.MaxValue), Vector3.Min), mx = n.Pos.Aggregate(new Vector3(float.MinValue), Vector3.Max);
        Vector3 folga = new(esp * 2);
        Vector3 cinza = new(170);
        return Rede(x =>
        {
            // a média dos planos dos 4 mais perto (menos degraus que o plano de um ponto só)
            List<int> viz = g.Perto(x, Math.Min(4, n.Pos.Length));
            float d = 0;
            foreach (int i in viz) d += Vector3.Dot(x - n.Pos[i], nor[i]);
            d /= viz.Count;
            float longe = Vector3.Distance(x, n.Pos[viz[0]]);
            // longe da nuvem o plano não vale: fica a distância até ela, com o sinal do plano
            if (longe > esp * 3) d = MathF.CopySign(longe, d);
            return (d, n.Cores != null ? n.Cores[viz[0]] : cinza);
        }, mn - folga, mx + folga, Math.Clamp(celulas, MinCelulas, MaxCelulas), nome);
    }

    /// <summary>As receitas de exemplo da aba (cada uma mostra uma operação).</summary>
    public static readonly IReadOnlyDictionary<string, ReceitaSdf> Exemplos = new Dictionary<string, ReceitaSdf>
    {
        ["Coluna com base"] = new()
        {
            Pecas =
            [
                new() { Forma = FormaSdf.Caixa, Pos = [0, 0.1f, 0], Tam = [0.35f, 0.1f, 0.35f], Arredondar = 0.02f, Cor = [150, 145, 140] },
                new() { Forma = FormaSdf.Cilindro, Pos = [0, 1.2f, 0], Tam = [0.2f, 1.05f], Suave = 0.08f, Cor = [190, 185, 175] },
                new() { Forma = FormaSdf.Caixa, Pos = [0, 2.3f, 0], Tam = [0.3f, 0.08f, 0.3f], Arredondar = 0.02f, Suave = 0.05f, Cor = [150, 145, 140] },
            ],
        },
        ["Arco de pedra"] = new()
        {
            Pecas =
            [
                new() { Forma = FormaSdf.Caixa, Pos = [0, 1.2f, 0], Tam = [1.2f, 1.2f, 0.3f], Cor = [120, 115, 105] },
                new() { Forma = FormaSdf.Cilindro, Pos = [0, 1.0f, 0], Rot = [90, 0, 0], Tam = [0.7f, 0.5f], Operacao = OperacaoSdf.Subtracao },
                new() { Forma = FormaSdf.Caixa, Pos = [0, 0.5f, 0], Tam = [0.7f, 0.5f, 0.5f], Operacao = OperacaoSdf.Subtracao },
            ],
        },
        ["Cogumelo"] = new()
        {
            Pecas =
            [
                new() { Forma = FormaSdf.Capsula, Pos = [0, 0.35f, 0], Tam = [0.08f, 0.25f], Cor = [230, 225, 210] },
                new() { Forma = FormaSdf.Esfera, Pos = [0, 0.6f, 0], Tam = [0.32f], Suave = 0.06f, Cor = [200, 40, 40] },
                new() { Forma = FormaSdf.Caixa, Pos = [0, 0.38f, 0], Tam = [0.5f, 0.2f, 0.5f], Operacao = OperacaoSdf.Subtracao },
            ],
        },
        ["Barril"] = new()
        {
            Pecas =
            [
                new() { Forma = FormaSdf.Cilindro, Pos = [0, 0.45f, 0], Tam = [0.3f, 0.45f], Arredondar = 0.03f, Cor = [130, 85, 45] },
                new() { Forma = FormaSdf.Toro, Pos = [0, 0.15f, 0], Tam = [0.32f, 0.025f], Cor = [70, 70, 75] },
                new() { Forma = FormaSdf.Toro, Pos = [0, 0.75f, 0], Tam = [0.32f, 0.025f], Cor = [70, 70, 75] },
            ],
        },
    };
}
