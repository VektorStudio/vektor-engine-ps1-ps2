using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Objetos prontos de cenário, leves para o PS1 (poucos triângulos), sem textura: paredes (inteira, com porta, com
/// janela), porta, escada, caixa, barril, mesa, cadeira, cama, poste, árvore, cerca e uma casa pequena. Cada um é
/// montado de peças fechadas (caixas, cilindros, cones, prisma) com as faces para fora; eixos do PS1 (Y para baixo),
/// pés em Y = 0, frente para +Z. Cores neutras por peça; a textura entra pelo painel do Viewport (projeção em caixa).
/// </summary>
public static class Props
{
    /// <summary>(nome, grupo, medida em texto) na ordem do menu.</summary>
    public static readonly (string Name, string Group, string Size)[] All =
    [
        ("Parede", "Construção", "4 × 3 m"),
        ("Parede com porta", "Construção", "4 × 3 m, vão 1 × 2,1 m"),
        ("Parede com janela", "Construção", "4 × 3 m, janela 1,2 × 1 m"),
        ("Porta", "Construção", "1 × 2,1 m"),
        ("Escada", "Construção", "4 degraus, 1,2 m de largura"),
        ("Casa pequena", "Construção", "4 × 4 m, com porta e telhado"),
        ("Caixa", "Objetos", "1 m"),
        ("Barril", "Objetos", "0,7 × 1 m"),
        ("Mesa", "Móveis", "1,2 × 0,7 m"),
        ("Cadeira", "Móveis", "0,45 m"),
        ("Cama", "Móveis", "1 × 2 m"),
        ("Poste", "Rua", "3 m"),
        ("Árvore", "Natureza", "4 m"),
        ("Cerca", "Rua", "2 m"),
        ("Bloco", "Peças (pisos)", "1 × 1 m, 30 cm de altura: um degrau"),
        ("Plataforma", "Peças (pisos)", "2 × 2 m, 1 m de altura"),
        ("Laje de andar", "Peças (pisos)", "4 × 4 m, piso a 3 m do chão"),
        ("Rampa", "Peças (pisos)", "1,2 × 3 m, sobe 1 m"),
        ("Escada até o andar", "Peças (pisos)", "12 degraus, sobe 3 m"),
    ];

    /// <summary>As peças que nascem com a colisão "Piso" (o jogador sobe nelas).</summary>
    public static bool IsFloor(string name) => name is "Escada" or "Bloco" or "Plataforma" or "Laje de andar" or "Rampa" or "Escada até o andar";

    private static readonly (byte, byte, byte) Concrete = (170, 165, 155), Wood = (130, 88, 50), DarkWood = (95, 62, 35),
        Metal = (110, 115, 120), Fabric = (200, 200, 210), Leaves = (60, 120, 50), Light = (240, 220, 140),
        Roof = (120, 55, 45);

    public static SceneMesh Create(string name)
    {
        var m = new SceneMesh { Name = name };
        switch (name)
        {
            case "Parede":
                Box(m, new(-2, -3, -0.1f), new(2, 0, 0.1f), Concrete);
                break;
            case "Parede com porta":
                Box(m, new(-2, -3, -0.1f), new(-0.5f, 0, 0.1f), Concrete);
                Box(m, new(0.5f, -3, -0.1f), new(2, 0, 0.1f), Concrete);
                Box(m, new(-0.5f, -3, -0.1f), new(0.5f, -2.1f, 0.1f), Concrete);
                break;
            case "Parede com janela":
                Box(m, new(-2, -3, -0.1f), new(-0.6f, 0, 0.1f), Concrete);
                Box(m, new(0.6f, -3, -0.1f), new(2, 0, 0.1f), Concrete);
                Box(m, new(-0.6f, -1, -0.1f), new(0.6f, 0, 0.1f), Concrete);
                Box(m, new(-0.6f, -3, -0.1f), new(0.6f, -2, 0.1f), Concrete);
                break;
            case "Porta":
                Box(m, new(-0.5f, -2.1f, -0.04f), new(0.5f, 0, 0.04f), Wood);
                Box(m, new(0.3f, -1.05f, 0.04f), new(0.4f, -0.95f, 0.1f), Metal); // maçaneta
                break;
            case "Escada":
                for (int i = 0; i < 4; i++) Box(m, new(-0.6f, -(i + 1) * 0.25f, i * 0.3f), new(0.6f, 0, (i + 1) * 0.3f), Concrete);
                break;
            case "Casa pequena":
                // paredes de 0,2 m, 2,6 m de altura, porta de 1 x 2,1 m na frente (+Z); telhado de duas águas
                Box(m, new(-2, -2.6f, -2), new(2, 0, -1.8f), Concrete);         // fundo
                Box(m, new(-2, -2.6f, -1.8f), new(-1.8f, 0, 1.8f), Concrete);   // esquerda
                Box(m, new(1.8f, -2.6f, -1.8f), new(2, 0, 1.8f), Concrete);     // direita
                Box(m, new(-2, -2.6f, 1.8f), new(-0.5f, 0, 2), Concrete);       // frente, à esquerda da porta
                Box(m, new(0.5f, -2.6f, 1.8f), new(2, 0, 2), Concrete);         // frente, à direita
                Box(m, new(-0.5f, -2.6f, 1.8f), new(0.5f, -2.1f, 2), Concrete); // em cima da porta
                Prism(m, new(-2.2f, -2.6f, -2.2f), new(2.2f, -2.6f, 2.2f), 1.4f, Roof);
                break;
            case "Caixa":
                Box(m, new(-0.5f, -1, -0.5f), new(0.5f, 0, 0.5f), Wood);
                break;
            case "Bloco":
                Box(m, new(-0.5f, -0.3f, -0.5f), new(0.5f, 0, 0.5f), Concrete);
                break;
            case "Plataforma":
                Box(m, new(-1, -1, -1), new(1, 0, 1), Concrete);
                break;
            case "Laje de andar":
                Box(m, new(-2, -3, -2), new(2, -2.8f, 2), Concrete);
                break;
            case "Rampa":
                Wedge(m, new(-0.6f, -1, 0), new(0.6f, 0, 3), Concrete);
                break;
            case "Escada até o andar":
                for (int i = 0; i < 12; i++) Box(m, new(-0.6f, -(i + 1) * 0.25f, i * 0.3f), new(0.6f, 0, (i + 1) * 0.3f), Concrete);
                break;
            case "Barril":
                Part(m, Primitives.Cylinder(0.35f, 1, 8), new(0, -0.5f, 0), DarkWood);
                break;
            case "Mesa":
                Box(m, new(-0.6f, -0.75f, -0.35f), new(0.6f, -0.7f, 0.35f), Wood);
                foreach (var (x, z) in new[] { (-0.55f, -0.3f), (0.55f, -0.3f), (-0.55f, 0.3f), (0.55f, 0.3f) })
                {
                    Box(m, new(x - 0.03f, -0.7f, z - 0.03f), new(x + 0.03f, 0, z + 0.03f), DarkWood);
                }
                break;
            case "Cadeira":
                Box(m, new(-0.225f, -0.45f, -0.225f), new(0.225f, -0.4f, 0.225f), Wood);
                foreach (var (x, z) in new[] { (-0.2f, -0.2f), (0.2f, -0.2f), (-0.2f, 0.2f), (0.2f, 0.2f) })
                {
                    Box(m, new(x - 0.02f, -0.4f, z - 0.02f), new(x + 0.02f, 0, z + 0.02f), DarkWood);
                }
                Box(m, new(-0.225f, -0.95f, -0.225f), new(0.225f, -0.45f, -0.185f), Wood); // encosto atrás (−Z)
                break;
            case "Cama":
                Box(m, new(-0.5f, -0.3f, -1), new(0.5f, 0, 1), DarkWood);
                Box(m, new(-0.45f, -0.45f, -0.95f), new(0.45f, -0.3f, 0.95f), Fabric);
                Box(m, new(-0.35f, -0.55f, -0.9f), new(0.35f, -0.45f, -0.6f), Fabric); // travesseiro
                Box(m, new(-0.5f, -0.8f, -1.05f), new(0.5f, 0, -0.95f), DarkWood);    // cabeceira
                break;
            case "Poste":
                Part(m, Primitives.Cylinder(0.06f, 3, 6), new(0, -1.5f, 0), Metal);
                Box(m, new(-0.15f, -3.25f, -0.15f), new(0.15f, -3, 0.15f), Light);
                break;
            case "Árvore":
                Part(m, Primitives.Cylinder(0.15f, 1.5f, 6), new(0, -0.75f, 0), DarkWood);
                Part(m, Primitives.Cone(1.1f, 1.6f, 8), new(0, -2.1f, 0), Leaves);
                Part(m, Primitives.Cone(0.8f, 1.4f, 8), new(0, -3.1f, 0), Leaves);
                break;
            case "Cerca":
                foreach (float x in new[] { -1f, 0f, 1f }) Box(m, new(x - 0.05f, -1, -0.05f), new(x + 0.05f, 0, 0.05f), Wood);
                Box(m, new(-1, -0.85f, -0.03f), new(1, -0.75f, 0.03f), Wood);
                Box(m, new(-1, -0.45f, -0.03f), new(1, -0.35f, 0.03f), Wood);
                break;
            default:
                throw new ArgumentException($"Objeto pronto desconhecido: {name}", nameof(name));
        }
        return m;
    }

    /// <summary>Caixa entre dois cantos (12 triângulos, faces para fora).</summary>
    private static void Box(SceneMesh m, Vector3 min, Vector3 max, (byte R, byte G, byte B) c)
    {
        SceneMesh cube = Primitives.Cube(2); // de −1 a 1
        Vector3 center = (min + max) / 2, half = (max - min) / 2;
        Add(m, cube.Positions.Select(p => center + p * half).ToList(), cube.Triangles, c);
    }

    /// <summary>Rampa: base no chão (max.Y) de min.xz a max.xz, subindo em +Z até min.Y no fim.</summary>
    private static void Wedge(SceneMesh m, Vector3 min, Vector3 max, (byte R, byte G, byte B) c)
    {
        float y = max.Y, top = min.Y;
        List<Vector3> p =
        [
            new(min.X, y, min.Z), new(max.X, y, min.Z), new(max.X, y, max.Z), new(min.X, y, max.Z), // base
            new(max.X, top, max.Z), new(min.X, top, max.Z),                                          // borda de cima
        ];
        var tris = new List<MeshTriangle>
        {
            new(0, 1, 2, 0, 0, 0), new(0, 2, 3, 0, 0, 0), // base
            new(3, 2, 4, 0, 0, 0), new(3, 4, 5, 0, 0, 0), // fundo
            new(0, 5, 4, 0, 0, 0), new(0, 4, 1, 0, 0, 0), // rampa
            new(0, 3, 5, 0, 0, 0), new(1, 4, 2, 0, 0, 0), // lados
        };
        Add(m, p, tris, c);
    }

    /// <summary>Peça pronta (cilindro, cone) deslocada para <paramref name="at"/>.</summary>
    private static void Part(SceneMesh m, SceneMesh part, Vector3 at, (byte R, byte G, byte B) c) =>
        Add(m, part.Positions.Select(p => p + at).ToList(), part.Triangles, c);

    /// <summary>Telhado de duas águas: prisma sobre o retângulo (min.xz..max.xz, na altura min.Y) com a cumeeira em X, <paramref name="height"/> acima.</summary>
    private static void Prism(SceneMesh m, Vector3 min, Vector3 max, float height, (byte R, byte G, byte B) c)
    {
        float y = min.Y, top = y - height, cx = (min.X + max.X) / 2;
        List<Vector3> p =
        [
            new(min.X, y, min.Z), new(max.X, y, min.Z), new(max.X, y, max.Z), new(min.X, y, max.Z), // base
            new(cx, top, min.Z), new(cx, top, max.Z),                                                // cumeeira
        ];
        var tris = new List<MeshTriangle>
        {
            new(0, 1, 2, 0, 0, 0), new(0, 2, 3, 0, 0, 0), // base
            new(0, 3, 5, 0, 0, 0), new(0, 5, 4, 0, 0, 0), // água esquerda
            new(1, 4, 5, 0, 0, 0), new(1, 5, 2, 0, 0, 0), // água direita
            new(0, 4, 1, 0, 0, 0), new(3, 2, 5, 0, 0, 0), // empenas
        };
        Add(m, p, tris, c);
    }

    /// <summary>Junta a peça na malha com a cor dada, virando para fora (a peça é convexa: normal longe do centro).</summary>
    private static void Add(SceneMesh m, List<Vector3> pts, IEnumerable<MeshTriangle> tris, (byte R, byte G, byte B) c)
    {
        Vector3 center = Vector3.Zero;
        foreach (Vector3 p in pts) center += p;
        center /= pts.Count;
        int b = m.Positions.Count;
        m.Positions.AddRange(pts);
        foreach (MeshTriangle t in tris)
        {
            Vector3 a = pts[t.I0], b1 = pts[t.I1], c1 = pts[t.I2];
            Vector3 n = Vector3.Cross(b1 - a, c1 - a);
            bool inward = Vector3.Dot(n, (a + b1 + c1) / 3 - center) < 0;
            m.Triangles.Add(inward
                ? new MeshTriangle(b + t.I0, b + t.I2, b + t.I1, c.R, c.G, c.B)
                : new MeshTriangle(b + t.I0, b + t.I1, b + t.I2, c.R, c.G, c.B));
        }
    }
}
