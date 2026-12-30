using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;

namespace Ps1Engine.Core.World;

/// <summary>Um ponto de controle do traçado da pista (metros) e a largura da pista nele.</summary>
public sealed record PistaControle(float X, float Z, float Largura);

/// <summary>
/// KC2 (28/11/2026): o traçado da pista de corrida do PS1 e a malha gerada da curva. O Studio guarda os pontos de
/// controle no <c>pista.json</c> do projeto; a curva fechada passa por eles (Catmull-Rom) e é amostrada a cada
/// <see cref="Passo"/> metros. Daí saem os pontos da linha do meio para o C (<c>src/pista_data.c</c>, o <c>PistaPonto</c>
/// do <c>pista.h</c> em unidades do mundo) e a malha do asfalto (as duas bordas pela largura, a chegada em branco) para o
/// TMD, em pedaços de até 56 m (o vértice do TMD é int16: <c>assets/models/pista_NN.tmd</c>, a origem de cada um no C).
/// O jogo liga os dois no KC7.
/// </summary>
public sealed class PistaCurva
{
    public const string Arquivo = "pista.json";
    public const int MaxPontos = 256; /* o C anda poucos trechos por quadro; mais que isso, aumente o passo */
    public List<PistaControle> Controles { get; set; } = [];
    public float Passo { get; set; } = 4f;

    /// <summary>Os erros que impedem gerar: menos de 4 pontos, largura fora de 3 a 30 m, passo fora de 1 a 20 m, pontos demais.</summary>
    public List<string> Validar()
    {
        var e = new List<string>();
        if (Controles.Count < 4) e.Add("o traçado precisa de pelo menos 4 pontos (a pista fecha no primeiro)");
        foreach (var (c, i) in Controles.Select((c, i) => (c, i)))
            if (c.Largura is < 3f or > 30f) e.Add($"ponto {i + 1}: a largura {c.Largura.ToString(CultureInfo.InvariantCulture)} m fora de 3 a 30 m");
        if (Passo is < 1f or > 20f) e.Add("o passo vai de 1 a 20 m");
        if (e.Count == 0 && Amostrar().Count > MaxPontos) e.Add($"mais de {MaxPontos} pontos na pista: aumente o passo");
        return e;
    }

    /// <summary>A linha do meio amostrada (metros): a curva fechada pelos pontos, cada trecho dividido pelo passo.</summary>
    public List<PistaControle> Amostrar()
    {
        var r = new List<PistaControle>();
        int n = Controles.Count;
        if (n < 2) return r;
        for (int i = 0; i < n; i++)
        {
            PistaControle p0 = Controles[(i - 1 + n) % n], p1 = Controles[i], p2 = Controles[(i + 1) % n], p3 = Controles[(i + 2) % n];
            float comp = Vector2.Distance(new(p1.X, p1.Z), new(p2.X, p2.Z));
            int partes = Math.Max(1, (int)MathF.Ceiling(comp / Passo));
            for (int k = 0; k < partes; k++)
            {
                float t = k / (float)partes;
                r.Add(new(Catmull(p0.X, p1.X, p2.X, p3.X, t), Catmull(p0.Z, p1.Z, p2.Z, p3.Z, t), p1.Largura + (p2.Largura - p1.Largura) * t));
            }
        }
        return r;
    }

    private static float Catmull(float a, float b, float c, float d, float t) =>
        0.5f * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (-a + 3 * b - 3 * c + d) * t * t * t);

    /// <summary>O C da pista: os pontos em unidades do mundo (1024 = 1 m) e o <c>g_Pista</c> que o jogo passa ao <c>Pista_Passo</c>.</summary>
    public string CodigoC()
    {
        var pts = Amostrar();
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo Studio (PistaCurva, KC2) a partir do pista.json. Não edite. */\n#include \"pista.h\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"static const PistaPonto s_pista_pontos[{pts.Count}] = {{\n");
        foreach (PistaControle p in pts)
            sb.Append(CultureInfo.InvariantCulture, $"    {{ {Unid(p.X)}, {Unid(p.Z)}, {Unid(p.Largura)} }},\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst Pista g_Pista = {{ s_pista_pontos, {pts.Count} }};\n");
        return sb.ToString();
    }

    private static int Unid(float m) => (int)MathF.Round(m * 1024f);

    /// <summary>A malha do asfalto: um quadrado (2 triângulos virados para cima) por trecho entre as duas bordas; o 1º trecho é a chegada, em branco.</summary>
    public MeshData Malha()
    {
        var pts = Amostrar();
        var m = new MeshData();
        int n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            PistaControle a = pts[(i - 1 + n) % n], b = pts[(i + 1) % n], p = pts[i];
            Vector2 dir = Vector2.Normalize(new Vector2(b.X - a.X, b.Z - a.Z));
            Vector2 lado = new(dir.Y, -dir.X); /* a direita de quem anda no sentido da pista */
            float meia = p.Largura / 2f;
            m.Positions.Add(new(p.X - lado.X * meia, 0f, p.Z - lado.Y * meia)); /* 2i: a borda esquerda */
            m.Positions.Add(new(p.X + lado.X * meia, 0f, p.Z + lado.Y * meia)); /* 2i+1: a direita */
        }
        var cima = new Vector3(0f, 1f, 0f);
        for (int i = 0; i < n; i++)
        {
            int e0 = 2 * i, d0 = 2 * i + 1, e1 = 2 * ((i + 1) % n), d1 = e1 + 1;
            Vector4 cor = i == 0 ? new(0.95f, 0.95f, 0.95f, 1f) : new(0.32f, 0.32f, 0.34f, 1f);
            foreach (var (x, y, z) in new[] { (e0, e1, d0), (d0, e1, d1) })
            {
                Vector3 nrm = Vector3.Cross(m.Positions[y] - m.Positions[x], m.Positions[z] - m.Positions[x]);
                /* virado para cima: troca a ordem se a normal apontar para baixo */
                bool baixo = Vector3.Dot(nrm, cima) < 0;
                m.Triangles.Add(baixo ? new TriangleFace(x, z, y, 0, cima) : new TriangleFace(x, y, z, 0, cima));
                m.FaceColors.Add(cor);
            }
        }
        return m;
    }

    /// <summary>O maior lado de um pedaço (m): o vértice do TMD é int16 a 1024 por metro (±32 m em volta da origem dele).</summary>
    public const float LadoPedaco = 56f;

    /// <summary>
    /// A malha em pedaços: os trechos em sequência até a caixa do pedaço passar de <see cref="LadoPedaco"/>; cada pedaço
    /// com os vértices em volta da origem dele (o centro da caixa, em metros inteiros), para caber no TMD.
    /// </summary>
    public List<(Vector3 Origem, MeshData Malha)> Pedacos()
    {
        MeshData tudo = Malha();
        var r = new List<(Vector3, MeshData)>();
        var tris = new List<int>();
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
        void Fechar()
        {
            if (tris.Count == 0) return;
            var o = new Vector3(MathF.Round((x0 + x1) / 2), 0f, MathF.Round((z0 + z1) / 2));
            var m = new MeshData();
            var mapa = new Dictionary<int, int>();
            int V(int i)
            {
                if (!mapa.TryGetValue(i, out int j))
                {
                    j = m.Positions.Count;
                    mapa[i] = j;
                    m.Positions.Add(tudo.Positions[i] - o);
                }
                return j;
            }
            foreach (int t in tris)
            {
                TriangleFace f = tudo.Triangles[t];
                m.Triangles.Add(new TriangleFace(V(f.I0), V(f.I1), V(f.I2), f.MaterialId, f.Normal));
                m.FaceColors.Add(tudo.FaceColors[t]);
            }
            r.Add((o, m));
            tris.Clear();
            x0 = z0 = float.MaxValue;
            x1 = z1 = float.MinValue;
        }
        for (int q = 0; q < tudo.Triangles.Count; q += 2) /* um trecho = 2 triângulos */
        {
            TriangleFace a = tudo.Triangles[q], b = tudo.Triangles[q + 1];
            var vs = new[] { a.I0, a.I1, a.I2, b.I0, b.I1, b.I2 }.Select(i => tudo.Positions[i]).ToList();
            float nx0 = Math.Min(x0, vs.Min(v => v.X)), nx1 = Math.Max(x1, vs.Max(v => v.X)), nz0 = Math.Min(z0, vs.Min(v => v.Z)), nz1 = Math.Max(z1, vs.Max(v => v.Z));
            if (tris.Count > 0 && (nx1 - nx0 > LadoPedaco || nz1 - nz0 > LadoPedaco))
            {
                Fechar();
                nx0 = vs.Min(v => v.X); nx1 = vs.Max(v => v.X); nz0 = vs.Min(v => v.Z); nz1 = vs.Max(v => v.Z);
            }
            (x0, x1, z0, z1) = (nx0, nx1, nz0, nz1);
            tris.Add(q);
            tris.Add(q + 1);
        }
        Fechar();
        return r;
    }

    /// <summary>O TMD de cada pedaço (na ordem de <see cref="Pedacos"/>).</summary>
    public List<byte[]> Tmds() => Pedacos().Select((p, i) => TmdWriter.Compile(new IntermediateModel { ModelId = $"pista{i:D2}", VisualMesh = p.Malha })).ToList();

    /// <summary>
    /// Grava o <c>src/pista_data.c</c> (os pontos e a origem de cada pedaço) e os <c>assets/models/pista_NN.tmd</c> do
    /// projeto (recusa o traçado inválido; apaga os pedaços de uma pista maior de antes).
    /// </summary>
    public List<string> Gerar(string projeto)
    {
        var e = Validar();
        if (e.Count > 0) throw new InvalidDataException("pista.json recusado: " + string.Join("; ", e));
        string c = Path.Combine(projeto, "src", "pista_data.c"), modelos = Path.Combine(projeto, "assets", "models");
        Directory.CreateDirectory(Path.GetDirectoryName(c)!);
        Directory.CreateDirectory(modelos);
        foreach (string velho in Directory.GetFiles(modelos, "pista_??.tmd")) File.Delete(velho);
        var pedacos = Pedacos();
        var tmds = Tmds();
        var feitos = new List<string> { "src/pista_data.c" };
        for (int i = 0; i < tmds.Count; i++)
        {
            File.WriteAllBytes(Path.Combine(modelos, $"pista_{i:D2}.tmd"), tmds[i]);
            feitos.Add($"assets/models/pista_{i:D2}.tmd");
        }
        var sb = new StringBuilder(CodigoC());
        sb.Append(CultureInfo.InvariantCulture, $"\n/* a origem (unidades) de cada pedaço da malha: assets/models/pista_NN.tmd */\nconst int32_t g_PistaPedacos[{pedacos.Count}][2] = {{\n");
        foreach (var (o, _) in pedacos) sb.Append(CultureInfo.InvariantCulture, $"    {{ {Unid(o.X)}, {Unid(o.Z)} }},\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int32_t g_PistaPedacosN = {pedacos.Count};\n");
        File.WriteAllText(c, sb.ToString());
        return feitos;
    }

    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static PistaCurva Carregar(string projeto)
    {
        string arq = Path.Combine(projeto, Arquivo);
        return File.Exists(arq) ? JsonSerializer.Deserialize<PistaCurva>(File.ReadAllText(arq), Opcoes) ?? new() : new();
    }

    public void Gravar(string projeto) => File.WriteAllText(Path.Combine(projeto, Arquivo), JsonSerializer.Serialize(this, Opcoes) + "\n");

    /// <summary>A pista oval de partida (60 x 30 m, 12 m de largura) para o projeto começar.</summary>
    public static PistaCurva Oval() => new()
    {
        Controles = [new(0, -30, 12), new(30, -15, 12), new(30, 15, 12), new(0, 30, 12), new(-30, 15, 12), new(-30, -15, 12)],
    };
}
