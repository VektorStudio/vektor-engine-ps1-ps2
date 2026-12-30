using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>
/// A receita do terreno por regra de uma sala de fora do PS1 (GP11, 20/11/2026). Os controles são os do lugar, como os do
/// gerador do PS2 (<see cref="Ps2.Ps2TerrenoReceita"/>), na medida do PS1 (alturas em metros, positivas para cima aqui;
/// a sala grava negativas, como a cena).
/// </summary>
public sealed record WorldTerrenoReceita
{
    /// <summary>A semente: a mesma dá o mesmo terreno.</summary>
    public int Semente { get; init; } = 1;
    /// <summary>A altura dos morros, em metros (regra 19: o desnível da sala tem de passar de 1,5 m).</summary>
    public float Morros { get; init; } = 1.4f;
    /// <summary>A largura de um morro em metros (morros longos: 14 m ou mais, como os do Hollow).</summary>
    public float EscalaMorros { get; init; } = 18f;
    /// <summary>O quanto o chão sobe junto do limite da sala (a mata, o morro), em metros.</summary>
    public float Barranco { get; init; } = 1.0f;
    /// <summary>A faixa do barranco a partir do limite, em metros.</summary>
    public float LarguraBarranco { get; init; } = 6f;
    /// <summary>Os pontos da estrada [x, z] em metros, na ordem (vazio = sem estrada).</summary>
    public List<float[]> Estrada { get; init; } = [];
    /// <summary>A largura da pista, em metros.</summary>
    public float LarguraEstrada { get; init; } = 6f;
    /// <summary>A fundura da valeta dos lados da pista, em metros.</summary>
    public float Valeta { get; init; } = 0.35f;
    /// <summary>O lado de cada placa, em metros (a textura do chão repete junto). Salas grandes usam placas maiores para
    /// caber nas 32 placas por lado.</summary>
    public float Placa { get; init; } = 3f;
    /// <summary>Perto de cada porta o chão volta ao nível da sala vizinha (o zero) até esta distância, em metros.</summary>
    public float RaioPorta { get; init; } = 8f;
}

/// <summary>O que o gerador fez: o terreno da sala, a malha do chão (o mesmo corte das placas) e os avisos.</summary>
public sealed record WorldTerrenoGerado(WorldTerrainDef Terreno, SceneMesh Chao, float Desnivel, float Inclinacao, IReadOnlyList<string> Avisos);

/// <summary>
/// GP11 (20/11/2026, aval "Tudo dentro"): o terreno por regra numa sala de fora do PS1, no Studio e no Core (a engine não
/// muda). Gera as duas coisas juntas, como o gerador do Hollow Creek (<c>projects/ValeDoEspinho/ferramentas/gerar_mundo.py</c>):
/// o <see cref="WorldTerrainDef"/> que o jogo usa para os pés e a malha do chão que é desenhada, com os mesmos pontos e o
/// mesmo corte de cada placa (pela diagonal mais baixa): o chão que se vê é o chão em que se pisa.
/// A conta (positiva para cima; a sala grava o contrário): os morros pelo ruído com semente (o mesmo hash do PS2), o
/// barranco subindo junto do limite, a estrada (o leito que sobe e desce devagar, o abaulado e as valetas), o chão voltando
/// ao zero perto das portas (a chegada fica no nível da sala vizinha) e a inclinação limitada a
/// <see cref="WorldTerrainDef.InclinacaoMaxima"/> com uma folga. A regra 19 é conferida no fim
/// (<see cref="WorldTerrainDef.ValidarRelevo"/>): o que não passa vira aviso.
/// </summary>
public static class WorldTerrenoGerador
{
    /// <summary>O nome do objeto do chão gerado na cena da sala (gerar de novo troca só ele).</summary>
    public const string NomeChao = "Chao (gerado)";

    /// <summary>A estrada em texto, "x,z; x,z; ..." em metros com o ponto como separador decimal (vazio = sem estrada).</summary>
    public static List<float[]> EstradaDeTexto(string texto) =>
        [.. texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p =>
        {
            float[] v = [.. p.Split(',', StringSplitOptions.TrimEntries).Select(s =>
                float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f
                    : throw new FormatException($"\"{s}\" não é um número (use o ponto: 2.5)"))];
            return v.Length == 2 ? v : throw new FormatException($"cada ponto da estrada é \"x,z\" ({p})");
        })];

    public static WorldTerrenoGerado Gerar(WorldTerrenoReceita r, float x0, float z0, float x1, float z1, IReadOnlyList<Vector2> portas)
    {
        var avisos = new List<string>();
        if (x1 - x0 < 1 || z1 - z0 < 1) throw new ArgumentException("a sala precisa de pelo menos 1 m de cada lado");
        float limite = 31f;
        if (x0 < -limite || x1 > limite || z0 < -limite || z1 > limite)
        {
            avisos.Add($"A sala passa de {limite:0} m do centro: o terreno fica dentro de ±{limite:0} m (o limite da grade do console).");
            x0 = Math.Max(x0, -limite); x1 = Math.Min(x1, limite); z0 = Math.Max(z0, -limite); z1 = Math.Min(z1, limite);
        }
        float placa = Math.Max(Math.Max(1f, r.Placa), Math.Max(x1 - x0, z1 - z0) / WorldTerrainDef.MaxPlacas);
        if (placa > r.Placa + 0.01f) avisos.Add($"A sala é grande: as placas ficaram de {placa:0.0} m (o console guarda até {WorldTerrainDef.MaxPlacas} por lado).");
        float[] gx = Grade(x0, x1, placa), gz = Grade(z0, z1, placa);
        int nx = gx.Length - 1, nz = gz.Length - 1;

        // 1. a altura de cada ponto (para cima)
        var h = new float[(nx + 1) * (nz + 1)];
        var estrada = Pontos(r.Estrada);
        for (int i = 0; i <= nx; i++)
            for (int k = 0; k <= nz; k++)
                h[i * (nz + 1) + k] = Altura(r, gx[i], gz[k], x0, z0, x1, z1, estrada, portas);

        // 2. a inclinação: os vizinhos que passam do permitido se aproximam (os cantos da placa da porta ficam presos no zero:
        // a chegada fica plana, no nível da sala vizinha)
        var preso = new bool[h.Length];
        for (int i = 0; i <= nx; i++)
            for (int k = 0; k <= nz; k++)
                if (portas.Any(p => Vector2.Distance(p, new Vector2(gx[i], gz[k])) < Math.Max(1.5f, placa * 1.2f))) { preso[i * (nz + 1) + k] = true; h[i * (nz + 1) + k] = 0; }
        float tan = MathF.Tan((WorldTerrainDef.InclinacaoMaxima - 2f) * MathF.PI / 180f);
        for (int rodada = 0; rodada < 400; rodada++)
        {
            bool mudou = false;
            for (int i = 0; i <= nx; i++)
                for (int k = 0; k <= nz; k++)
                {
                    int a = i * (nz + 1) + k;
                    if (i < nx) mudou |= Par(h, preso, a, (i + 1) * (nz + 1) + k, tan * (gx[i + 1] - gx[i]));
                    if (k < nz) mudou |= Par(h, preso, a, a + 1, tan * (gz[k + 1] - gz[k]));
                    if (i < nx && k < nz)
                    {
                        float diag = MathF.Sqrt((gx[i + 1] - gx[i]) * (gx[i + 1] - gx[i]) + (gz[k + 1] - gz[k]) * (gz[k + 1] - gz[k]));
                        mudou |= Par(h, preso, a, (i + 1) * (nz + 1) + k + 1, tan * diag);
                        mudou |= Par(h, preso, a + 1, (i + 1) * (nz + 1) + k, tan * diag);
                    }
                }
            if (!mudou) break;
        }
        for (int q = 0; q < h.Length; q++) h[q] = Math.Clamp(MathF.Round(h[q], 3), -7.5f, 7.5f);

        // 3. o terreno (negativo para cima) e a malha do chão com o mesmo corte
        var t = new WorldTerrainDef { X = gx, Z = gz, Y = [.. h.Select(v => v == 0 ? 0f : -v)], Diagonal = new int[nx * nz] };
        var chao = new SceneMesh { Name = NomeChao };
        for (int i = 0; i <= nx; i++)
            for (int k = 0; k <= nz; k++)
                chao.Positions.Add(new Vector3(gx[i], t.Y[i * (nz + 1) + k], gz[k]));
        const byte C = 120;
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                int q0 = i * (nz + 1) + k, q1 = (i + 1) * (nz + 1) + k, q2 = (i + 1) * (nz + 1) + k + 1, q3 = i * (nz + 1) + k + 1;
                if (MathF.Abs(t.Y[q0] - t.Y[q2]) <= MathF.Abs(t.Y[q1] - t.Y[q3]))
                {
                    chao.Triangles.Add(new MeshTriangle(q0, q1, q2, C, C, C));
                    chao.Triangles.Add(new MeshTriangle(q0, q2, q3, C, C, C));
                }
                else
                {
                    chao.Triangles.Add(new MeshTriangle(q0, q1, q3, C, C, C));
                    chao.Triangles.Add(new MeshTriangle(q1, q2, q3, C, C, C));
                    t.Diagonal[i * nz + k] = 1;
                }
            }
        foreach (string p in WorldTerrainDef.ValidarRelevo(t)) avisos.Add("Regra 19: " + p + " (aumente os morros ou o barranco).");
        return new WorldTerrenoGerado(t, chao, t.Desnivel(), t.MaiorInclinacao(), avisos);
    }

    /// <summary>Os pontos da grade num lado: as pontas e os múltiplos da placa entre elas (a textura repete junto); um ponto
    /// a menos de 25 cm de uma ponta sai (o console pede 25 cm entre pontos).</summary>
    private static float[] Grade(float a, float b, float placa)
    {
        var g = new List<float> { a };
        for (int k = (int)MathF.Ceiling(a / placa); k * placa < b; k++)
        {
            float v = k * placa;
            if (v - g[^1] >= 0.25f && b - v >= 0.25f) g.Add(v);
        }
        g.Add(b);
        return [.. g.Select(v => MathF.Round(v, 4))];
    }

    private static List<(Vector2 A, Vector2 B, float S0)> Pontos(List<float[]> e)
    {
        var s = new List<(Vector2, Vector2, float)>();
        float acc = 0;
        for (int k = 0; k + 1 < e.Count; k++)
        {
            if (e[k].Length < 2 || e[k + 1].Length < 2) continue;
            var a = new Vector2(e[k][0], e[k][1]);
            var b = new Vector2(e[k + 1][0], e[k + 1][1]);
            s.Add((a, b, acc));
            acc += Vector2.Distance(a, b);
        }
        return s;
    }

    private static float Suave(float k)
    {
        k = Math.Clamp(k, 0f, 1f);
        return k * k * (3 - 2 * k);
    }

    private static float Altura(WorldTerrenoReceita r, float x, float z, float x0, float z0, float x1, float z1,
        List<(Vector2 A, Vector2 B, float S0)> estrada, IReadOnlyList<Vector2> portas)
    {
        // os morros: o ruído em 3 camadas, de 0 à altura pedida
        float esc = Math.Max(2f, r.EscalaMorros), f = 0, amp = 1, soma = 0, freq = 1;
        for (int o = 0; o < 3; o++)
        {
            f += amp * Ps2.Ps2TerrenoGerador.Ruido(x * freq / esc, z * freq / esc, r.Semente + o * 1013);
            soma += amp;
            amp *= 0.45f;
            freq *= 2;
        }
        float y = r.Morros * Math.Clamp((f / soma + 1f) / 2f, 0f, 1f);
        // o barranco: o chão sobe junto do limite
        float borda = Math.Min(Math.Min(x - x0, x1 - x), Math.Min(z - z0, z1 - z));
        if (r.LarguraBarranco > 0) y += r.Barranco * Suave(1f - borda / r.LarguraBarranco);
        // a estrada: o leito sobe e desce devagar ao longo dela, com o abaulado e as valetas
        if (estrada.Count > 0)
        {
            float melhor = float.MaxValue, s = 0;
            var p = new Vector2(x, z);
            foreach ((Vector2 a, Vector2 b, float s0) in estrada)
            {
                Vector2 ab = b - a;
                float l2 = ab.LengthSquared(), u = l2 > 0 ? Math.Clamp(Vector2.Dot(p - a, ab) / l2, 0, 1) : 0;
                float d = Vector2.Distance(p, a + ab * u);
                if (d < melhor) { melhor = d; s = s0 + u * MathF.Sqrt(l2); }
            }
            float leito = 0.5f * r.Morros * (0.5f + 0.5f * MathF.Sin(s * 0.11f + r.Semente)), w = Math.Max(0.5f, r.LarguraEstrada / 2);
            if (melhor <= w) y = leito + 0.10f - 0.03f * (melhor / w) * (melhor / w);
            else if (melhor <= w + 1.2f) y = leito - r.Valeta;
            else
            {
                float k = Suave((melhor - w - 1.2f) / 3f);
                y = (leito - r.Valeta) * (1 - k) + y * k;
            }
        }
        // perto das portas o chão volta ao zero (a chegada no nível da sala vizinha)
        foreach (Vector2 q in portas)
        {
            float d = Vector2.Distance(q, new Vector2(x, z));
            if (d < r.RaioPorta) y *= Suave(d / r.RaioPorta);
        }
        return y;
    }

    private static bool Par(float[] h, bool[] preso, int a, int b, float max)
    {
        float d = h[b] - h[a];
        if (MathF.Abs(d) <= max + 1e-4f || (preso[a] && preso[b])) return false;
        float sobra = MathF.Abs(d) - max, sinal = MathF.Sign(d);
        if (preso[a]) h[b] -= sinal * sobra;
        else if (preso[b]) h[a] += sinal * sobra;
        else { h[a] += sinal * sobra / 2; h[b] -= sinal * sobra / 2; }
        return true;
    }

    /// <summary>As portas da sala: o centro do gatilho de cada portal que sai dela e o ponto de chegada de cada um que entra.</summary>
    public static List<Vector2> PortasDaSala(WorldFile w, uint sala)
    {
        var p = new List<Vector2>();
        foreach (WorldPortalDef d in w.Portals)
        {
            if (d.From == sala && d.TriggerMin.Length >= 3 && d.TriggerMax.Length >= 3)
                p.Add(new Vector2((d.TriggerMin[0] + d.TriggerMax[0]) / 2, (d.TriggerMin[2] + d.TriggerMax[2]) / 2));
            if (d.To == sala && d.Spawn.Length >= 3) p.Add(new Vector2(d.Spawn[0], d.Spawn[2]));
        }
        return p;
    }

    /// <summary>
    /// Grava o terreno gerado na sala: o <c>terreno</c> do rooms.json (só ele: o resto da sala e das outras como estava no
    /// disco) e o objeto <see cref="NomeChao"/> na cena da sala (o anterior com esse nome sai; o resto da cena fica). Os
    /// outros objetos não mudam de altura: o Alinhador (<c>ps1cli alinhar</c>) assenta o que ficou no ar ou enterrado.
    /// </summary>
    public static void Gravar(string projectDir, uint salaId, WorldTerrenoGerado g)
    {
        string arq = Path.Combine(projectDir, WorldFile.FileName);
        WorldFile w = WorldFile.Load(arq);
        WorldRoomDef sala = w.Rooms.FirstOrDefault(r => r.Id == salaId) ?? throw new ArgumentException($"a sala {salaId} não existe no rooms.json");
        sala.Terreno = g.Terreno;
        if (string.IsNullOrWhiteSpace(sala.Scene)) sala.Scene = $"scenes/sala_{salaId}.ps1scene.json";
        w.Save(arq);
        string cena = Path.Combine(projectDir, sala.Scene);
        List<SceneObject> objs = File.Exists(cena) ? SceneFile.Load(cena) : [];
        objs.RemoveAll(o => o.Name == NomeChao);
        objs.Insert(0, new SceneObject { Name = NomeChao, Mesh = g.Chao, Collision = CollisionMode.Atravessavel });
        Directory.CreateDirectory(Path.GetDirectoryName(cena)!);
        SceneFile.SaveObjects(objs, cena);
    }
}
