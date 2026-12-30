using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Core.Scene;

/// <summary>Uma face de uma peça do humanoide e o retângulo dela na textura (texels; X/Y = canto de cima à esquerda).</summary>
public sealed record UvFaceRect(string Part, string Face, int X, int Y, int W, int H)
{
    /// <summary>U e V (0..1) do centro dos texels dos cantos (meio texel de margem).</summary>
    public float U0 => (X + 0.5f) / UvChecker.Size;
    public float V0 => (Y + 0.5f) / UvChecker.Size;
    public float U1 => (X + W - 0.5f) / UvChecker.Size;
    public float V1 => (Y + H - 0.5f) / UvChecker.Size;

    /// <summary>Os bytes do PS1 (0..255) dos cantos.</summary>
    public (byte U0, byte V0, byte U1, byte V1) Bytes => ((byte)X, (byte)Y, (byte)(X + W - 1), (byte)(Y + H - 1));

    /// <summary>Setores da textura de teste que a face cobre ("A1" ou "A1–B2").</summary>
    public string Sectors
    {
        get
        {
            string a = UvChecker.SectorAt(X, Y), b = UvChecker.SectorAt(X + W - 1, Y + H - 1);
            return a == b ? a : $"{a}–{b}";
        }
    }
}

/// <summary>
/// Humanoide de teste de UV em pose T (cerca de 450 triângulos): cada peça é uma caixa (a cabeça arredondada) com a
/// própria ilha de UV num grupo de setores da textura de teste (<see cref="UvChecker"/>). 1,8 m de altura, pés no chão
/// (Y = 0; Y para baixo, como no PS1), de frente para −Z; o lado esquerdo do boneco fica em +X.
/// A tabela <see cref="Layout"/> lista cada face com o retângulo em texels, U/V (0..1) e os bytes do PS1.
/// </summary>
public static class UvHumanoid
{
    private const int Pad = 2; // texels entre as faces de uma ilha

    /// <summary>Peça: centro, tamanho (m), divisões (X, Y, Z), ilha (coluna, linha, colunas, linhas em setores) e se arredonda.</summary>
    private sealed record Part(string Name, Vector3 Center, Vector3 Size, (int X, int Y, int Z) Segs, (int C, int R, int W, int H) Island, bool Round = false);

    private static readonly Part[] Parts =
    [
        new("Cabeça", new(0, -1.68f, 0), new(0.22f, 0.24f, 0.24f), (3, 3, 3), (0, 0, 2, 2), Round: true),
        new("Tronco", new(0, -1.27f, 0), new(0.40f, 0.44f, 0.22f), (2, 3, 1), (2, 0, 3, 3)),
        new("Quadril", new(0, -0.98f, 0), new(0.34f, 0.14f, 0.20f), (2, 1, 1), (5, 0, 1, 2)),
        new("Pescoço", new(0, -1.53f, 0), new(0.10f, 0.08f, 0.10f), (1, 1, 1), (5, 2, 1, 1)),
        new("Coxa E", new(0.10f, -0.72f, 0), new(0.16f, 0.44f, 0.16f), (1, 3, 1), (6, 0, 1, 3)),
        new("Coxa D", new(-0.10f, -0.72f, 0), new(0.16f, 0.44f, 0.16f), (1, 3, 1), (7, 0, 1, 3)),
        new("Braço E", new(0.33f, -1.42f, 0), new(0.26f, 0.10f, 0.10f), (3, 1, 1), (0, 3, 4, 1)),
        new("Braço D", new(-0.33f, -1.42f, 0), new(0.26f, 0.10f, 0.10f), (3, 1, 1), (0, 4, 4, 1)),
        new("Antebraço E", new(0.59f, -1.42f, 0), new(0.26f, 0.09f, 0.09f), (3, 1, 1), (4, 3, 4, 1)),
        new("Antebraço D", new(-0.59f, -1.42f, 0), new(0.26f, 0.09f, 0.09f), (3, 1, 1), (4, 4, 4, 1)),
        new("Canela E", new(0.10f, -0.29f, 0), new(0.12f, 0.42f, 0.12f), (1, 3, 1), (0, 5, 2, 2)),
        new("Canela D", new(-0.10f, -0.29f, 0), new(0.12f, 0.42f, 0.12f), (1, 3, 1), (2, 5, 2, 2)),
        new("Mão E", new(0.79f, -1.42f, 0), new(0.14f, 0.05f, 0.09f), (1, 1, 1), (4, 5, 1, 1)),
        new("Mão D", new(-0.79f, -1.42f, 0), new(0.14f, 0.05f, 0.09f), (1, 1, 1), (5, 5, 1, 1)),
        new("Pé E", new(0.10f, -0.04f, -0.03f), new(0.10f, 0.08f, 0.24f), (1, 1, 1), (4, 6, 2, 1)),
        new("Pé D", new(-0.10f, -0.04f, -0.03f), new(0.10f, 0.08f, 0.24f), (1, 1, 1), (6, 6, 2, 1)),
    ];

    // faces da caixa: nome, normal para fora, eixo U (direita na imagem) e eixo V (para baixo na imagem), vistos de fora
    private static readonly (string Name, Vector3 N, Vector3 U, Vector3 V)[] Faces =
    [
        ("frente", -Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY),
        ("direita", Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
        ("costas", Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY),
        ("esquerda", -Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY),
        ("topo", -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ),
        ("base", Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ),
    ];

    private static float Along(Vector3 size, Vector3 axis) => MathF.Abs(Vector3.Dot(size, axis));

    private static int SegsAlong(Part p, Vector3 axis) =>
        MathF.Abs(axis.X) > 0.5f ? p.Segs.X : MathF.Abs(axis.Y) > 0.5f ? p.Segs.Y : p.Segs.Z;

    /// <summary>Os retângulos das 6 faces de uma peça dentro da ilha (o arranjo que deixa os texels maiores).</summary>
    private static List<UvFaceRect> LayoutPart(Part p)
    {
        int ix = p.Island.C * UvChecker.SectorSize, iy = p.Island.R * UvChecker.SectorSize;
        int iw = p.Island.W * UvChecker.SectorSize, ih = p.Island.H * UvChecker.SectorSize;
        var sizes = new (float W, float H)[6];
        for (int f = 0; f < 6; f++) sizes[f] = (Along(p.Size, Faces[f].U), Along(p.Size, Faces[f].V));
        // A: [frente][direita][costas][esquerda] / [topo][base]   B: [frente][direita] / [costas][esquerda] / [topo][base]
        (int Cols, int Rows, (int Col, int Row)[] Cells)[] options =
        [
            (4, 2, [(0, 0), (1, 0), (2, 0), (3, 0), (0, 1), (1, 1)]),
            (2, 3, [(0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (1, 2)]),
        ];
        float best = 0;
        float[] colW = [], rowH = [];
        (int Col, int Row)[] cells = [];
        foreach (var o in options)
        {
            // a largura de cada coluna e a altura de cada linha (em metros) é a da maior face nela
            float[] cw = new float[o.Cols], rh = new float[o.Rows];
            for (int f = 0; f < 6; f++)
            {
                var (c, r) = o.Cells[f];
                cw[c] = MathF.Max(cw[c], sizes[f].W);
                rh[r] = MathF.Max(rh[r], sizes[f].H);
            }
            float k = MathF.Min((iw - Pad * (o.Cols + 1)) / cw.Sum(), (ih - Pad * (o.Rows + 1)) / rh.Sum());
            if (k > best)
            {
                best = k;
                colW = cw;
                rowH = rh;
                cells = o.Cells;
            }
        }
        var rects = new List<UvFaceRect>();
        for (int f = 0; f < 6; f++)
        {
            var (c, r) = cells[f];
            int x = ix + Pad + Enumerable.Range(0, c).Sum(k => (int)MathF.Floor(colW[k] * best) + Pad);
            int y = iy + Pad + Enumerable.Range(0, r).Sum(k => (int)MathF.Floor(rowH[k] * best) + Pad);
            int w = Math.Max(2, (int)MathF.Floor(sizes[f].W * best)), h = Math.Max(2, (int)MathF.Floor(sizes[f].H * best));
            rects.Add(new UvFaceRect(p.Name, Faces[f].Name, x, y, w, h));
        }
        return rects;
    }

    /// <summary>A tabela de coordenadas: cada face de cada peça com o retângulo na textura.</summary>
    public static IReadOnlyList<UvFaceRect> Layout { get; } = Parts.SelectMany(LayoutPart).ToList();

    /// <summary>A ilha de cada peça (nome, setores).</summary>
    public static IReadOnlyList<(string Part, string Sectors)> Islands { get; } =
        Parts.Select(p => (p.Name, p.Island.W == 1 && p.Island.H == 1 ? UvChecker.SectorName(p.Island.C, p.Island.R)
            : $"{UvChecker.SectorName(p.Island.C, p.Island.R)}–{UvChecker.SectorName(p.Island.C + p.Island.W - 1, p.Island.R + p.Island.H - 1)}")).ToList();

    /// <summary>A malha (cor 128 = a textura sem mudar, como a modulação do PS1) com a UV de cada triângulo.</summary>
    public static SceneMesh Create()
    {
        var m = new SceneMesh { Name = "Humanoide UV" };
        IReadOnlyList<UvFaceRect> layout = Layout;
        int li = 0;
        foreach (Part p in Parts)
        {
            Vector3 h = p.Size * 0.5f;
            foreach (var face in Faces)
            {
                UvFaceRect rect = layout[li++];
                int nu = SegsAlong(p, face.U), nv = SegsAlong(p, face.V);
                Vector3 du = face.U * Along(p.Size, face.U), dv = face.V * Along(p.Size, face.V);
                Vector3 origin = p.Center + face.N * Along(h, face.N) - du * 0.5f - dv * 0.5f;
                int first = m.Positions.Count;
                for (int j = 0; j <= nv; j++)
                {
                    for (int i = 0; i <= nu; i++)
                    {
                        Vector3 q = origin + du * (i / (float)nu) + dv * (j / (float)nv);
                        if (p.Round)
                        {
                            // cabeça: empurra a caixa para um elipsoide (mesmo tamanho)
                            Vector3 l = (q - p.Center) / h;
                            q = p.Center + Vector3.Normalize(l) * h;
                        }
                        m.Positions.Add(q);
                    }
                }
                Vector2 Uv(int i, int j) => new(rect.U0 + (rect.U1 - rect.U0) * i / nu, rect.V0 + (rect.V1 - rect.V0) * j / nv);
                // a normal do PS1 é (b−a)×(c−a): se U×V não aponta para fora, inverte a ordem
                bool flip = Vector3.Dot(Vector3.Cross(face.U, face.V), face.N) < 0;
                for (int j = 0; j < nv; j++)
                {
                    for (int i = 0; i < nu; i++)
                    {
                        int a = first + j * (nu + 1) + i, b = a + 1, c = a + nu + 2, d = a + nu + 1;
                        (int, int) ka = (i, j), kb = (i + 1, j), kc = (i + 1, j + 1), kd = (i, j + 1);
                        void Tri(int x, (int, int) ux, int y, (int, int) uy, int z, (int, int) uz) =>
                            m.Triangles.Add(new MeshTriangle(x, y, z, 128, 128, 128)
                            {
                                Uv = new TriangleUv(Uv(ux.Item1, ux.Item2), Uv(uy.Item1, uy.Item2), Uv(uz.Item1, uz.Item2)),
                            });
                        if (flip)
                        {
                            Tri(a, ka, c, kc, b, kb);
                            Tri(a, ka, d, kd, c, kc);
                        }
                        else
                        {
                            Tri(a, ka, b, kb, c, kc);
                            Tri(a, ka, c, kc, d, kd);
                        }
                    }
                }
            }
        }
        return m;
    }

    /// <summary>A tabela de coordenadas em Markdown (peça, face, setores, retângulo, U/V e bytes).</summary>
    public static string ToMarkdown()
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("| Peça | Face | Setores | X, Y (texel) | L × A | U0 | V0 | U1 | V1 | bytes U0,V0 → U1,V1 |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (UvFaceRect r in Layout)
        {
            var b = r.Bytes;
            sb.AppendLine(string.Create(ci, $"| {r.Part} | {r.Face} | {r.Sectors} | {r.X}, {r.Y} | {r.W} × {r.H} | {r.U0:0.0000} | {r.V0:0.0000} | {r.U1:0.0000} | {r.V1:0.0000} | {b.U0},{b.V0} → {b.U1},{b.V1} |"));
        }
        return sb.ToString();
    }
}
