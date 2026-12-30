using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Kit de blocos orgânicos e bases articuladas (humanos, monstros e animais) nos eixos do PS1 (+Y para baixo, -Y para
/// cima, metros), pensados para agrupar, modelar e animar sem aspecto quadradão e respeitando o orçamento do TMD.
/// </summary>
public static class BlocosOrganicos
{
    public static readonly string[] Nomes =
    [
        "Cápsula",
        "Torso orgânico",
        "Cabeça orgânica",
        "Membro afunilado",
        "Mão / pata",
        "Cauda curva",
        "Garra / chifre",
        "Toro",
    ];

    public static SceneMesh Criar(string nome) => nome switch
    {
        "Cápsula" => Capsula(),
        "Torso orgânico" => TorsoOrganico(),
        "Cabeça orgânica" => CabecaOrganica(),
        "Membro afunilado" => MembroAfunilado(),
        "Mão / pata" => PataMao(),
        "Cauda curva" => CaudaCurva(),
        "Garra / chifre" => GarraChifre(),
        "Toro" => Toro(),
        _ => throw new ArgumentException($"Bloco orgânico desconhecido: {nome}", nameof(nome)),
    };

    private static void AddTri(SceneMesh m, int a, int b, int c, Vector3 centerRef, byte r = 195, byte g = 185, byte bl = 175)
    {
        Vector3 pa = m.Positions[a], pb = m.Positions[b], pc = m.Positions[c];
        Vector3 n = Vector3.Cross(pb - pa, pc - pa);
        if (n.LengthSquared() < 1e-14f) return;
        Vector3 mid = (pa + pb + pc) / 3f;
        if (Vector3.Dot(n, mid - centerRef) < 0) (b, c) = (c, b);
        m.Triangles.Add(new MeshTriangle(a, b, c, r, g, bl));
    }

    private static void AddQuad(SceneMesh m, int a, int b, int c, int d, Vector3 centerRef, byte r = 195, byte g = 185, byte bl = 175)
    {
        AddTri(m, a, b, c, centerRef, r, g, bl);
        AddTri(m, a, c, d, centerRef, r, g, bl);
    }

    /// <summary>Constrói um tubo fechado por anéis ao longo de centros arbitrários, garantindo normais para fora.</summary>
    private static SceneMesh BuildLoft(string name, IReadOnlyList<(Vector3 Center, float Rx, float Rz, Vector3 ForwardTilt)> rings, int seg, byte r = 195, byte g = 185, byte bl = 175)
    {
        var m = new SceneMesh { Name = name };
        var centers = new List<Vector3>();
        int n = rings.Count;
        // polo inicial (tampa)
        Vector3 c0 = rings[0].Center;
        m.Positions.Add(c0);
        for (int i = 0; i < n; i++)
        {
            var (c, rx, rz, tilt) = rings[i];
            centers.Add(c);
            Vector3 upDir = tilt.LengthSquared() > 1e-6f ? Vector3.Normalize(tilt) : Vector3.UnitY;
            Vector3 right = Vector3.Cross(upDir, Vector3.UnitZ);
            if (right.LengthSquared() < 1e-6f) right = Vector3.UnitX;
            right = Vector3.Normalize(right);
            Vector3 fwd = Vector3.Normalize(Vector3.Cross(right, upDir));
            for (int s = 0; s < seg; s++)
            {
                float a = s * 2f * MathF.PI / seg;
                m.Positions.Add(c + right * (rx * MathF.Cos(a)) + fwd * (rz * MathF.Sin(a)));
            }
        }
        int endPole = m.Positions.Count;
        m.Positions.Add(rings[^1].Center);

        int RingIdx(int ring, int s) => 1 + ring * seg + (s % seg);
        for (int s = 0; s < seg; s++)
            AddTri(m, 0, RingIdx(0, s), RingIdx(0, s + 1), c0 + (rings[1].Center - c0) * 0.25f, r, g, bl);
        for (int i = 0; i + 1 < n; i++)
        {
            Vector3 refC = (centers[i] + centers[i + 1]) * 0.5f;
            for (int s = 0; s < seg; s++)
                AddQuad(m, RingIdx(i, s), RingIdx(i + 1, s), RingIdx(i + 1, s + 1), RingIdx(i, s + 1), refC, r, g, bl);
        }
        Vector3 refEnd = rings[^1].Center + (rings[^2].Center - rings[^1].Center) * 0.25f;
        for (int s = 0; s < seg; s++)
            AddTri(m, endPole, RingIdx(n - 1, s + 1), RingIdx(n - 1, s), refEnd, r, g, bl);
        return m;
    }

    /// <summary>Cápsula arredondada centrada na origem, eixo vertical Y.</summary>
    public static SceneMesh Capsula(float raio = 0.16f, float altura = 0.7f, int seg = 8)
    {
        float halfCyl = MathF.Max(0.02f, (altura - 2f * raio) * 0.5f);
        var m = new SceneMesh { Name = "Cápsula" };
        m.Positions.Add(new Vector3(0, -(halfCyl + raio), 0));
        var ringY = new List<(float Y, float R)>
        {
            (-(halfCyl + raio * 0.65f), raio * 0.76f),
            (-halfCyl, raio),
            (halfCyl, raio),
            (halfCyl + raio * 0.65f, raio * 0.76f),
        };
        foreach (var (y, rad) in ringY)
        {
            for (int s = 0; s < seg; s++)
            {
                float a = s * 2f * MathF.PI / seg;
                m.Positions.Add(new Vector3(rad * MathF.Cos(a), y, rad * MathF.Sin(a)));
            }
        }
        int south = m.Positions.Count;
        m.Positions.Add(new Vector3(0, halfCyl + raio, 0));
        int R(int r, int s) => 1 + r * seg + (s % seg);
        for (int s = 0; s < seg; s++)
        {
            AddTri(m, 0, R(0, s), R(0, s + 1), Vector3.Zero);
            AddTri(m, south, R(ringY.Count - 1, s + 1), R(ringY.Count - 1, s), Vector3.Zero);
        }
        for (int r = 0; r + 1 < ringY.Count; r++)
            for (int s = 0; s < seg; s++)
                AddQuad(m, R(r, s), R(r + 1, s), R(r + 1, s + 1), R(r, s + 1), Vector3.Zero);
        return m;
    }

    /// <summary>Torso anatômico suavizado (quadril → cintura → peito → ombros), origem na base (Y = 0) subindo em -Y.</summary>
    public static SceneMesh TorsoOrganico(float escala = 1f, byte r = 160, byte g = 175, byte bl = 200)
    {
        var rings = new (Vector3 Center, float Rx, float Rz, Vector3 Tilt)[]
        {
            (new(0, 0f, 0), 0.14f * escala, 0.10f * escala, Vector3.UnitY),
            (new(0, -0.13f * escala, 0), 0.13f * escala, 0.095f * escala, Vector3.UnitY),
            (new(0, -0.28f * escala, 0), 0.18f * escala, 0.12f * escala, Vector3.UnitY),
            (new(0, -0.41f * escala, 0), 0.21f * escala, 0.12f * escala, Vector3.UnitY),
            (new(0, -0.49f * escala, 0), 0.15f * escala, 0.10f * escala, Vector3.UnitY),
        };
        SceneMesh m = BuildLoft("Torso orgânico", rings, 8, r, g, bl);
        m.Positions[0] = new Vector3(0, 0.03f * escala, 0);
        m.Positions[^1] = new Vector3(0, -0.52f * escala, 0);
        return m;
    }

    /// <summary>Cabeça ovalada com queixo levemente marcado em +Z e +Y.</summary>
    public static SceneMesh CabecaOrganica(float escala = 1f, byte r = 220, byte g = 180, byte bl = 150)
    {
        SceneMesh m = Primitives.Sphere(0.14f * escala, 8, 5);
        m.Name = "Cabeça orgânica";
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            float stretchY = p.Y > 0 ? 1.18f : 1.05f;
            float taperJaw = p.Y > 0.03f * escala ? 0.78f : 1f;
            float zShift = p.Z > 0 && p.Y > 0 ? 0.03f * escala : 0f;
            m.Positions[i] = new Vector3(p.X * 0.88f * taperJaw, p.Y * stretchY - 0.14f * escala, p.Z * 1.02f + zShift);
        }
        for (int i = 0; i < m.Triangles.Count; i++)
            m.Triangles[i] = m.Triangles[i] with { R = r, G = g, B = bl };
        m.Touch();
        return m;
    }

    /// <summary>Membro afunilado (braço/coxa/canela) com volume muscular no meio-termo e juntas suaves; pivô no topo (Y = 0) estendendo para +Y.</summary>
    public static SceneMesh MembroAfunilado(float raioBase = 0.075f, float raioMeio = 0.09f, float raioPonta = 0.055f, float comprimento = 0.34f, byte r = 200, byte g = 175, byte bl = 155)
    {
        var rings = new (Vector3 Center, float Rx, float Rz, Vector3 Tilt)[]
        {
            (new(0, 0.02f, 0), raioBase * 0.85f, raioBase * 0.85f, Vector3.UnitY),
            (new(0, comprimento * 0.35f, 0), raioMeio, raioMeio * 0.96f, Vector3.UnitY),
            (new(0, comprimento * 0.72f, 0), (raioMeio + raioPonta) * 0.48f, (raioMeio + raioPonta) * 0.48f, Vector3.UnitY),
            (new(0, comprimento - 0.015f, 0), raioPonta * 0.85f, raioPonta * 0.85f, Vector3.UnitY),
        };
        SceneMesh m = BuildLoft("Membro afunilado", rings, 8, r, g, bl);
        m.Positions[0] = new Vector3(0, -0.02f, 0);
        m.Positions[^1] = new Vector3(0, comprimento + 0.01f, 0);
        return m;
    }

    /// <summary>Mão ou pata arredondada e achatada, pivô no punho/tornozelo (Y = 0).</summary>
    public static SceneMesh PataMao(float escala = 1f, byte r = 220, byte g = 180, byte bl = 150)
    {
        SceneMesh m = Primitives.Sphere(0.06f * escala, 8, 4);
        m.Name = "Mão / pata";
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            m.Positions[i] = new Vector3(p.X * 0.9f, (p.Y + 0.06f * escala) * 1.15f, p.Z * 1.25f + 0.02f * escala);
        }
        for (int i = 0; i < m.Triangles.Count; i++)
            m.Triangles[i] = m.Triangles[i] with { R = r, G = g, B = bl };
        m.Touch();
        return m;
    }

    /// <summary>Cauda curva orgânica estendendo para -Z (trás) e levemente curvada.</summary>
    public static SceneMesh CaudaCurva(float comprimento = 0.8f, float raioBase = 0.09f)
    {
        var rings = new List<(Vector3, float, float, Vector3)>();
        const int steps = 5;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector3 c = new(0, -MathF.Sin(t * MathF.PI * 0.85f) * 0.14f, -t * comprimento);
            float rad = raioBase * (1f - 0.82f * t);
            rings.Add((c, rad, rad, Vector3.Normalize(new Vector3(0, -0.25f, -1f))));
        }
        SceneMesh m = BuildLoft("Cauda curva", rings, 6, 140, 115, 95);
        m.Positions[0] = new Vector3(0, 0, 0.03f);
        m.Positions[^1] = rings[^1].Item1 + new Vector3(0, -0.02f, -0.06f);
        return m;
    }

    /// <summary>Garra / chifre orgânico curvo apontando para -Y / +Z.</summary>
    public static SceneMesh GarraChifre(float comprimento = 0.28f, float raioBase = 0.06f)
    {
        var rings = new (Vector3, float, float, Vector3)[]
        {
            (new(0, 0, 0), raioBase, raioBase, Vector3.UnitY),
            (new(0, -comprimento * 0.35f, 0.02f), raioBase * 0.72f, raioBase * 0.72f, Vector3.Normalize(new(0, 1, -0.15f))),
            (new(0, -comprimento * 0.72f, 0.06f), raioBase * 0.36f, raioBase * 0.36f, Vector3.Normalize(new(0, 1, -0.35f))),
            (new(0, -comprimento * 0.92f, 0.11f), raioBase * 0.14f, raioBase * 0.14f, Vector3.Normalize(new(0, 1, -0.5f))),
        };
        SceneMesh m = BuildLoft("Garra / chifre", rings, 6, 220, 210, 185);
        m.Positions[0] = new Vector3(0, 0.02f, 0);
        m.Positions[^1] = new Vector3(0, -comprimento, 0.14f);
        return m;
    }

    /// <summary>Toro (anel orgânico fechado).</summary>
    public static SceneMesh Toro(float raioMaior = 0.3f, float raioMenor = 0.09f, int segU = 10, int segV = 6)
    {
        var m = new SceneMesh { Name = "Toro" };
        for (int u = 0; u < segU; u++)
        {
            float tu = u * 2f * MathF.PI / segU;
            Vector3 c = new(MathF.Cos(tu) * raioMaior, 0, MathF.Sin(tu) * raioMaior);
            Vector3 outDir = new(MathF.Cos(tu), 0, MathF.Sin(tu));
            for (int v = 0; v < segV; v++)
            {
                float tv = v * 2f * MathF.PI / segV;
                m.Positions.Add(c + outDir * (MathF.Cos(tv) * raioMenor) + Vector3.UnitY * (MathF.Sin(tv) * raioMenor));
            }
        }
        for (int u = 0; u < segU; u++)
        {
            int un = (u + 1) % segU;
            float tu = (u + 0.5f) * 2f * MathF.PI / segU;
            Vector3 refC = new(MathF.Cos(tu) * raioMaior, 0, MathF.Sin(tu) * raioMaior);
            for (int v = 0; v < segV; v++)
            {
                int vn = (v + 1) % segV;
                AddQuad(m, u * segV + v, un * segV + v, un * segV + vn, u * segV + vn, refC);
            }
        }
        return m;
    }

    /// <summary>Base humana anatômica articulada (16 peças orgânicas com mãos e pés separados), pronta para animar.</summary>
    public static List<SceneObject> BaseHumanaOrganica(Vector3 posicao)
    {
        var objs = new List<SceneObject>();
        SceneObject Make(string nome, SceneMesh mesh, Vector3 pos, Guid? parent = null)
        {
            var o = new SceneObject { Name = nome, Mesh = mesh, Position = pos, ParentId = parent, Kind = ObjectKind.Entity };
            objs.Add(o);
            return o;
        }
        SceneObject quadril = Make("Quadril", Capsula(0.11f, 0.28f), posicao + new Vector3(0, -0.88f, 0));
        // gira o quadril em forma horizontal na pelve usando vértices já achatados
        for (int i = 0; i < quadril.Mesh.Positions.Count; i++)
        {
            Vector3 p = quadril.Mesh.Positions[i];
            quadril.Mesh.Positions[i] = new Vector3(p.X * 1.45f, p.Y * 0.45f, p.Z * 0.9f);
        }
        SceneObject tronco = Make("Tronco", TorsoOrganico(1f, 70, 120, 170), new Vector3(0, -0.05f, 0), quadril.Id);
        SceneObject pescoco = Make("Pescoço", Capsula(0.055f, 0.14f), new Vector3(0, -0.52f, 0), tronco.Id);
        for (int i = 0; i < pescoco.Mesh.Positions.Count; i++) pescoco.Mesh.Positions[i] += new Vector3(0, -0.05f, 0);
        Make("Cabeça", CabecaOrganica(1f), new Vector3(0, -0.08f, 0), pescoco.Id);

        foreach (bool esq in new[] { true, false })
        {
            float sx = esq ? -1f : 1f;
            string s = esq ? "E" : "D";
            SceneObject braco = Make("Braço" + s, MembroAfunilado(0.068f, 0.078f, 0.055f, 0.28f, 70, 120, 170), new Vector3(sx * 0.23f, -0.44f, 0), tronco.Id);
            SceneObject ante = Make("Antebraço" + s, MembroAfunilado(0.054f, 0.062f, 0.042f, 0.25f, 220, 180, 150), new Vector3(0, 0.28f, 0), braco.Id);
            Make("Mão" + s, PataMao(0.85f), new Vector3(0, 0.25f, 0), ante.Id);

            SceneObject coxa = Make("Coxa" + s, MembroAfunilado(0.095f, 0.105f, 0.072f, 0.40f, 55, 65, 90), new Vector3(sx * 0.10f, 0.04f, 0), quadril.Id);
            SceneObject canela = Make("Canela" + s, MembroAfunilado(0.070f, 0.078f, 0.050f, 0.39f, 55, 65, 90), new Vector3(0, 0.40f, 0), coxa.Id);
            Make("Pé" + s, PataMao(1.1f, 45, 45, 50), new Vector3(0, 0.39f, 0.04f), canela.Id);
        }

        var tracks = new Dictionary<string, IReadOnlyList<Keyframe>>(StringComparer.Ordinal);
        foreach (SceneObject o in objs) tracks[o.Name] = [new Keyframe(0, o.Position, o.RotationDegrees)];
        quadril.Clips = [new AnimationClip("parado", 30, true, tracks)];
        quadril.Profile = new CharacterProfile();
        return objs;
    }

    /// <summary>Base de criatura/monstro quadrúpede orgânica com cauda e mandíbula, pronta para animar e editar.</summary>
    public static List<SceneObject> BaseCriaturaOrganica(Vector3 posicao)
    {
        var objs = new List<SceneObject>();
        SceneObject Make(string nome, SceneMesh mesh, Vector3 pos, Guid? parent = null)
        {
            var o = new SceneObject { Name = nome, Mesh = mesh, Position = pos, ParentId = parent, Kind = ObjectKind.Entity };
            objs.Add(o);
            return o;
        }
        SceneMesh body = Capsula(0.22f, 0.95f);
        body.Name = "Tronco";
        for (int i = 0; i < body.Positions.Count; i++)
        {
            Vector3 p = body.Positions[i];
            body.Positions[i] = new Vector3(p.X * 1.05f, p.Z * 0.95f, -p.Y); // deita ao longo de Z
        }
        for (int i = 0; i < body.Triangles.Count; i++) body.Triangles[i] = body.Triangles[i] with { R = 115, G = 90, B = 80 };
        SceneObject tronco = Make("Tronco", body, posicao + new Vector3(0, -0.58f, 0));

        SceneObject pescoco = Make("Pescoço", MembroAfunilado(0.11f, 0.12f, 0.09f, 0.28f, 115, 90, 80), new Vector3(0, -0.05f, 0.38f), tronco.Id);
        for (int i = 0; i < pescoco.Mesh.Positions.Count; i++)
        {
            Vector3 p = pescoco.Mesh.Positions[i];
            pescoco.Mesh.Positions[i] = new Vector3(p.X, -p.Y * 0.85f, p.Z + p.Y * 0.4f);
        }
        SceneObject cabeca = Make("Cabeça", CabecaOrganica(1.1f, 125, 95, 85), new Vector3(0, -0.22f, 0.12f), pescoco.Id);
        for (int i = 0; i < cabeca.Mesh.Positions.Count; i++)
        {
            Vector3 p = cabeca.Mesh.Positions[i];
            cabeca.Mesh.Positions[i] = new Vector3(p.X * 0.9f, p.Y * 0.8f, p.Z * 1.45f + 0.08f);
        }
        Make("Mandíbula", PataMao(1.0f, 100, 75, 70), new Vector3(0, 0.03f, 0.12f), cabeca.Id);
        Make("Cauda", CaudaCurva(0.75f, 0.09f), new Vector3(0, -0.04f, -0.44f), tronco.Id);

        foreach (bool esq in new[] { true, false })
        {
            float sx = esq ? -1f : 1f;
            string s = esq ? "E" : "D";
            SceneObject pf = Make("PataFrente" + s, MembroAfunilado(0.075f, 0.082f, 0.055f, 0.29f, 110, 85, 75), new Vector3(sx * 0.18f, 0.06f, 0.25f), tronco.Id);
            Make("CanelaFrente" + s, MembroAfunilado(0.052f, 0.056f, 0.045f, 0.24f, 95, 75, 65), new Vector3(0, 0.29f, 0), pf.Id);
            SceneObject pt = Make("PataTras" + s, MembroAfunilado(0.085f, 0.095f, 0.058f, 0.30f, 110, 85, 75), new Vector3(sx * 0.18f, 0.06f, -0.28f), tronco.Id);
            Make("CanelaTras" + s, MembroAfunilado(0.055f, 0.058f, 0.045f, 0.24f, 95, 75, 65), new Vector3(0, 0.30f, 0), pt.Id);
        }

        var tracks = new Dictionary<string, IReadOnlyList<Keyframe>>(StringComparer.Ordinal);
        foreach (SceneObject o in objs) tracks[o.Name] = [new Keyframe(0, o.Position, o.RotationDegrees)];
        tronco.Clips = [new AnimationClip("parado", 30, true, tracks)];
        tronco.Profile = new CharacterProfile();
        return objs;
    }
}
