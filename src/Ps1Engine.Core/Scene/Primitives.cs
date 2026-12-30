using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Primitivas de baixa contagem de polígonos para o PS1 (Shift+A no Blender). Medidas em metros, centradas na
/// origem, eixos do PS1 (Y para baixo: o "topo" fica em Y negativo). Faces voltadas para fora.
/// </summary>
public static class Primitives
{
    public static readonly string[] Names = ["Cubo", "Plano", "Cilindro", "Esfera", "Cone"];

    public static SceneMesh Create(string name, int segments = 8) => name switch
    {
        "Câmera" => CameraGlyph(),
        "Cubo" => Cube(2f),
        "Plano" => Plane(2f),
        "Cilindro" => Cylinder(1f, 2f, segments),
        "Esfera" => Sphere(1f, segments, Math.Max(3, segments / 2 + 1)),
        "Cone" => Cone(1f, 2f, segments),
        _ => throw new ArgumentException($"Primitiva desconhecida: {name}", nameof(name)),
    };

    private const byte Gray = 200;

    private static void Quad(SceneMesh m, int a, int b, int c, int d)
    {
        m.Triangles.Add(new MeshTriangle(a, b, c, Gray, Gray, Gray));
        m.Triangles.Add(new MeshTriangle(a, c, d, Gray, Gray, Gray));
    }

    /// <summary>Corrige a ordem de cada triângulo para a normal apontar para longe do centro (formas convexas).</summary>
    private static SceneMesh Outward(SceneMesh m)
    {
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            MeshTriangle t = m.Triangles[i];
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, (a + b + c) / 3) < 0) m.Triangles[i] = t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() };
        }
        return m;
    }

    /// <summary>Desenho da câmera no viewport: pirâmide apontando para +Z (a direção em que ela olha), com uma
    /// "aba" em -Y mostrando o lado de cima. Não vai para o jogo.</summary>
    public static SceneMesh CameraGlyph()
    {
        var m = new SceneMesh { Name = "Câmera" };
        m.Positions.AddRange([new(0, 0, 0), new(-0.4f, -0.3f, 0.8f), new(0.4f, -0.3f, 0.8f), new(0.4f, 0.3f, 0.8f), new(-0.4f, 0.3f, 0.8f),
            new(-0.15f, -0.38f, 0.8f), new(0.15f, -0.38f, 0.8f), new(0, -0.55f, 0.8f)]);
        const byte c = 90;
        void T(int a, int b, int d) => m.Triangles.Add(new MeshTriangle(a, b, d, c, c, 230));
        T(0, 2, 1);
        T(0, 3, 2);
        T(0, 4, 3);
        T(0, 1, 4);
        T(1, 2, 3);
        T(1, 3, 4);
        m.Triangles.Add(new MeshTriangle(5, 6, 7, 240, 200, 60));
        m.Triangles.Add(new MeshTriangle(5, 7, 6, 240, 200, 60));
        return m;
    }

    public static SceneMesh Cube(float size)
    {
        float h = size / 2;
        var m = new SceneMesh { Name = "Cubo" };
        for (int i = 0; i < 8; i++) m.Positions.Add(new Vector3((i & 1) != 0 ? h : -h, (i & 2) != 0 ? h : -h, (i & 4) != 0 ? h : -h));
        Quad(m, 0, 1, 3, 2);
        Quad(m, 4, 6, 7, 5);
        Quad(m, 0, 4, 5, 1);
        Quad(m, 2, 3, 7, 6);
        Quad(m, 0, 2, 6, 4);
        Quad(m, 1, 5, 7, 3);
        return Outward(m);
    }

    /// <summary>Plano no chão (Y = 0), com a face de cima voltada para -Y (para cima no PS1).</summary>
    public static SceneMesh Plane(float size)
    {
        float h = size / 2;
        var m = new SceneMesh { Name = "Plano" };
        m.Positions.AddRange([new(-h, 0, -h), new(h, 0, -h), new(h, 0, h), new(-h, 0, h)]);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, Gray, Gray, Gray));
        m.Triangles.Add(new MeshTriangle(0, 2, 3, Gray, Gray, Gray));
        // normal (b-a)x(c-a) de (0,1,2) = (2h,0,0)x(2h,0,2h) = (0,-4h²,0): para cima no PS1
        return m;
    }

    public static SceneMesh Cylinder(float radius, float height, int segments)
    {
        segments = Math.Clamp(segments, 3, 64);
        var m = new SceneMesh { Name = "Cilindro" };
        float h = height / 2;
        for (int i = 0; i < segments; i++)
        {
            float a = i * 2 * MathF.PI / segments;
            m.Positions.Add(new Vector3(radius * MathF.Cos(a), -h, radius * MathF.Sin(a)));
            m.Positions.Add(new Vector3(radius * MathF.Cos(a), h, radius * MathF.Sin(a)));
        }
        int top = m.Positions.Count, bottom = top + 1;
        m.Positions.Add(new Vector3(0, -h, 0));
        m.Positions.Add(new Vector3(0, h, 0));
        for (int i = 0; i < segments; i++)
        {
            int j = (i + 1) % segments;
            Quad(m, 2 * i, 2 * j, 2 * j + 1, 2 * i + 1);
            m.Triangles.Add(new MeshTriangle(top, 2 * i, 2 * j, Gray, Gray, Gray));
            m.Triangles.Add(new MeshTriangle(bottom, 2 * j + 1, 2 * i + 1, Gray, Gray, Gray));
        }
        return Outward(m);
    }

    public static SceneMesh Cone(float radius, float height, int segments)
    {
        segments = Math.Clamp(segments, 3, 64);
        var m = new SceneMesh { Name = "Cone" };
        float h = height / 2;
        for (int i = 0; i < segments; i++)
        {
            float a = i * 2 * MathF.PI / segments;
            m.Positions.Add(new Vector3(radius * MathF.Cos(a), h, radius * MathF.Sin(a)));
        }
        int tip = m.Positions.Count, baseC = tip + 1;
        m.Positions.Add(new Vector3(0, -h, 0));
        m.Positions.Add(new Vector3(0, h, 0));
        for (int i = 0; i < segments; i++)
        {
            int j = (i + 1) % segments;
            m.Triangles.Add(new MeshTriangle(tip, i, j, Gray, Gray, Gray));
            m.Triangles.Add(new MeshTriangle(baseC, j, i, Gray, Gray, Gray));
        }
        return Outward(m);
    }

    public static SceneMesh Sphere(float radius, int segments, int rings)
    {
        segments = Math.Clamp(segments, 3, 64);
        rings = Math.Clamp(rings, 3, 64);
        var m = new SceneMesh { Name = "Esfera" };
        m.Positions.Add(new Vector3(0, -radius, 0));
        for (int r = 1; r < rings; r++)
        {
            float phi = r * MathF.PI / rings;
            for (int s = 0; s < segments; s++)
            {
                float th = s * 2 * MathF.PI / segments;
                m.Positions.Add(new Vector3(radius * MathF.Sin(phi) * MathF.Cos(th), -radius * MathF.Cos(phi), radius * MathF.Sin(phi) * MathF.Sin(th)));
            }
        }
        int south = m.Positions.Count;
        m.Positions.Add(new Vector3(0, radius, 0));
        int Ring(int r, int s) => 1 + (r - 1) * segments + (s % segments);
        for (int s = 0; s < segments; s++)
        {
            m.Triangles.Add(new MeshTriangle(0, Ring(1, s), Ring(1, s + 1), Gray, Gray, Gray));
            m.Triangles.Add(new MeshTriangle(south, Ring(rings - 1, s + 1), Ring(rings - 1, s), Gray, Gray, Gray));
        }
        for (int r = 1; r < rings - 1; r++)
        {
            for (int s = 0; s < segments; s++) Quad(m, Ring(r, s), Ring(r + 1, s), Ring(r + 1, s + 1), Ring(r, s + 1));
        }
        return Outward(m);
    }
}
