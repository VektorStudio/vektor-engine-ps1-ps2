using System.Numerics;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um lugar do mapa para o "Ir para" (a caixa no espaço do Studio: Y para baixo).</summary>
public sealed record Ps2MapaDestino(string Rotulo, Vector3 Min, Vector3 Max)
{
    public override string ToString() => Rotulo;
}

/// <summary>
/// O mapa de uma sala do jogo de PS2 no viewport (a aba 👾 Spawns): o terreno, os objetos que o script põe na sala
/// (<see cref="Ps2MapaJogo"/>) e os do cena.json, e por cima as marcas: os spawns do spawns.json (que se escolhem com o
/// clique), as criaturas e as portas do script e o começo do jogador. As contas de eixo: o jogo usa Y para cima; o Studio,
/// Y para baixo (o Y troca de sinal, como na 🏠 Cena).
/// </summary>
public static class Ps2MapaVista
{
    public static readonly Color CorMob = Color.FromRgb(0xF3, 0x8B, 0xA8), CorNpc = Color.FromRgb(0xA6, 0xE3, 0xA1),
        CorChefe = Color.FromRgb(0xCB, 0xA6, 0xF7), CorPorta = Color.FromRgb(0xF9, 0xE2, 0xAF), CorComeco = Color.FromRgb(0x89, 0xB4, 0xFA),
        CorScript = Color.FromRgb(0x93, 0x99, 0xB2);

    /// <summary>Do jogo (Y para cima) para o Studio (Y para baixo).</summary>
    public static Vector3 NoStudio(float x, float y, float z) => new(x, -y, z);

    /// <summary>Do Studio para o jogo.</summary>
    public static (float X, float Y, float Z) NoJogo(Vector3 v) => (v.X, -v.Y, v.Z);

    public static Color CorDoTipo(string tipo) => tipo switch { "npc" => CorNpc, "chefe" => CorChefe, _ => CorMob };

    /// <summary>A malha do terreno do projeto (a mesma grade do terreno.c: centrada na origem, a cor de cada vértice).</summary>
    public static SceneMesh MalhaTerreno(Ps2TerrenoDados t)
    {
        var m = new SceneMesh { Name = "terreno" };
        int n = t.Lado;
        float celula = t.Tamanho / (n - 1);
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                m.Positions.Add(NoStudio(-0.5f * t.Tamanho + x * celula, t.Altura[z * n + x], -0.5f * t.Tamanho + z * celula));
        byte C(float v) => (byte)Math.Clamp((int)(v * 255f), 0, 255);
        for (int z = 0; z + 1 < n; z++)
            for (int x = 0; x + 1 < n; x++)
            {
                int a = z * n + x, b = a + 1, c = a + n + 1, d = a + n;
                Vector3 cor = t.Cor[a];
                m.Triangles.Add(new MeshTriangle(a, b, c, C(cor.X), C(cor.Y), C(cor.Z)));
                m.Triangles.Add(new MeshTriangle(a, c, d, C(cor.X), C(cor.Y), C(cor.Z)));
            }
        return m;
    }

    /// <summary>
    /// A sala no viewport: o terreno (se o projeto tem) e os objetos da sala como ela começa, do script e do cena.json.
    /// faltaram = os objetos sem malha no projeto (não aparecem). malhas = o cache das malhas (por modelo).
    /// </summary>
    public static SceneDocument Montar(string pasta, string sala, Ps2MapaJogo? mapa, IReadOnlyList<SalaCena> cena, Ps2TerrenoDados? terreno,
                                       Dictionary<string, SceneMesh?> malhas, out int faltaram)
    {
        var doc = new SceneDocument();
        faltaram = 0;
        if (terreno != null) doc.Add(MalhaTerreno(terreno), "terreno", Vector3.Zero);
        IEnumerable<Ps2Colocacao> objs = (mapa?.Objetos ?? []).Where(o => o.Sala == sala)
            .Concat(cena.Where(s => s.Nome == sala).SelectMany(s => s.Objetos.Select(o => new Ps2Colocacao(sala, o.Modelo, o.X, o.Y, o.Z, o.Giro, o.Escala))));
        foreach (Ps2Colocacao o in objs)
        {
            if (!malhas.TryGetValue(o.Modelo, out SceneMesh? m)) malhas[o.Modelo] = m = Ps2CenaViewModel.CarregarMalha(pasta, o.Modelo, out _);
            if (m == null)
            {
                faltaram++;
                continue;
            }
            SceneObject so = doc.Add(m, o.Modelo, NoStudio(o.X, o.Y, o.Z));
            so.RotationDegrees = new Vector3(0, o.Giro * 180f / MathF.PI, 0);
            so.Scale = new Vector3(o.Escala);
        }
        doc.DeselectAll();
        return doc;
    }

    /// <summary>A caixa de uma criatura em pé no ponto (x, y, z) do jogo: 0,7 m de largura e 1,8 m de altura.</summary>
    public static (Vector3 Min, Vector3 Max) CaixaDePe(float x, float y, float z) =>
        (NoStudio(x - 0.35f, y + 1.8f, z - 0.35f), NoStudio(x + 0.35f, y, z + 0.35f));

    /// <summary>
    /// As marcas da sala: os spawns do spawns.json (Id = o índice na lista, escolhem com o clique), as criaturas e os spawns
    /// que o script cria, as portas e o começo do jogador.
    /// </summary>
    /// <summary>
    /// 07/11 (I3): a IA do spawn escolhido no mapa: o círculo da visão (verde) e o do alcance (vermelho) no chão, feitos de
    /// caixinhas, e os pontos da patrulha numerados (amarelo). Os raios são os do spawn ou os de fábrica do tipo.
    /// </summary>
    public static List<ViewportOverlay> CirculosDaIa(SpawnLinha s)
    {
        var r = new List<ViewportOverlay>();
        var fab = Ps1Engine.Core.Ps2.Ps2IaSimulador.Padrao(s.Tipo);
        float visao = s.Visao > 0 ? (float)s.Visao : fab.Visao, alcance = s.Alcance > 0 ? (float)s.Alcance : fab.Alcance;
        void Circulo(float raio, Color cor, string nome)
        {
            const int Pontos = 32;
            for (int k = 0; k < Pontos; k++)
            {
                float a = 2 * MathF.PI * k / Pontos, x = (float)s.X + raio * MathF.Cos(a), z = (float)s.Z + raio * MathF.Sin(a);
                Vector3 c = NoStudio(x, (float)s.Y, z);
                r.Add(new ViewportOverlay(c - new Vector3(0.04f), c + new Vector3(0.04f), cor, k == 0 ? nome : ""));
            }
        }
        Circulo(visao, Color.FromRgb(120, 220, 120), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"👁 visão {visao:0.#} m"));
        Circulo(alcance, Color.FromRgb(240, 90, 90), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"⚔ alcance {alcance:0.#} m"));
        List<float> pat = SpawnLinha.LerPatrulha(s.Patrulha);
        for (int k = 0; k + 1 < pat.Count; k += 2)
        {
            var (mn, mx) = CaixaDePe(pat[k], (float)s.Y, pat[k + 1]);
            r.Add(new ViewportOverlay(mn, mx, Color.FromRgb(240, 210, 80), $"🚶 patrulha {k / 2 + 1}"));
        }
        return r;
    }

    public static List<ViewportOverlay> Marcas(string sala, IReadOnlyList<SpawnLinha> spawns, SpawnLinha? escolhido, Ps2MapaJogo? mapa)
    {
        var r = new List<ViewportOverlay>();
        for (int i = 0; i < spawns.Count; i++)
        {
            SpawnLinha s = spawns[i];
            if (s.Sala.Trim() != sala) continue;
            var (mn, mx) = CaixaDePe((float)s.X, (float)s.Y, (float)s.Z);
            string rot = $"{(ReferenceEquals(s, escolhido) ? "▶ " : "")}👾 {s.Nome} ({s.Tipo}{(s.Ator.Trim().Length > 0 ? ", " + s.Ator.Trim() : "")})";
            r.Add(new ViewportOverlay(mn, mx, ReferenceEquals(s, escolhido) ? Colors.White : CorDoTipo(s.Tipo), rot, NoStudio((float)s.X, (float)s.Y, (float)s.Z), i));
        }
        if (escolhido != null && escolhido.Sala.Trim() == sala) r.AddRange(CirculosDaIa(escolhido));
        if (mapa == null) return r;
        foreach (Ps2MapaEntidade e in mapa.Entidades.Where(e => e.Sala == sala))
        {
            var (mn, mx) = CaixaDePe(e.X, e.Y, e.Z);
            string quem = e.Ator.Length > 0 ? $"{e.Tipo} {e.Ator}" : e.Tipo;
            string rot = $"🧍 {quem} (jogo.lua{(e.DoSpawn ? ", ps2.spawn" : "")}{(e.Marca > 0 ? $", só com a marca {e.Marca}" : "")})";
            r.Add(new ViewportOverlay(mn, mx, e.Marca > 0 ? CorScript : CorDoTipo(e.Tipo), rot, NoStudio(e.X, e.Y, e.Z)));
        }
        foreach (Ps2MapaPorta p in mapa.Portas.Where(p => p.Sala == sala))
            r.Add(new ViewportOverlay(NoStudio(p.Min[0], p.Max[1], p.Min[2]), NoStudio(p.Max[0], p.Min[1], p.Max[2]), CorPorta, "🚪 porta → " + p.Destino));
        if (mapa.Comeco is { } c && c.Sala == sala)
        {
            var (mn, mx) = CaixaDePe(c.X, c.Y, c.Z);
            r.Add(new ViewportOverlay(mn, mx, CorComeco, "🚩 começo do jogador", NoStudio(c.X, c.Y, c.Z)));
        }
        return r;
    }

    /// <summary>
    /// Os lugares do "Ir para" da sala: a sala inteira (os objetos dela), o começo do jogador, cada porta, cada spawn e cada
    /// criatura do script.
    /// </summary>
    public static List<Ps2MapaDestino> Destinos(string sala, SceneDocument doc, IReadOnlyList<SpawnLinha> spawns, Ps2MapaJogo? mapa)
    {
        var r = new List<Ps2MapaDestino>();
        var pts = doc.Objects.Where(o => o.Name != "terreno").SelectMany(o => o.Mesh.Positions.Select(p => Vector3.Transform(p, doc.WorldMatrix(o)))).ToList();
        if (pts.Count > 0)
            r.Add(new Ps2MapaDestino($"🏠 a sala {sala} inteira", new Vector3(pts.Min(p => p.X), pts.Min(p => p.Y), pts.Min(p => p.Z)),
                                     new Vector3(pts.Max(p => p.X), pts.Max(p => p.Y), pts.Max(p => p.Z))));
        static Ps2MapaDestino Perto(string rot, Vector3 c) => new(rot, c - new Vector3(3, 2.5f, 3), c + new Vector3(3, 0.5f, 3));
        if (mapa?.Comeco is { } co && co.Sala == sala) r.Add(Perto("🚩 o começo do jogador", NoStudio(co.X, co.Y, co.Z)));
        foreach (Ps2MapaPorta p in mapa?.Portas.Where(p => p.Sala == sala) ?? [])
            r.Add(Perto("🚪 a porta para " + p.Destino, NoStudio((p.Min[0] + p.Max[0]) / 2, p.Min[1], (p.Min[2] + p.Max[2]) / 2)));
        foreach (SpawnLinha s in spawns.Where(s => s.Sala.Trim() == sala))
            r.Add(Perto($"👾 o spawn {s.Nome} ({s.Tipo})", NoStudio((float)s.X, (float)s.Y, (float)s.Z)));
        foreach (Ps2MapaEntidade e in mapa?.Entidades.Where(e => e.Sala == sala) ?? [])
            r.Add(Perto($"🧍 {e.Tipo}{(e.Ator.Length > 0 ? " " + e.Ator : "")} (jogo.lua{(e.Marca > 0 ? $", marca {e.Marca}" : "")})", NoStudio(e.X, e.Y, e.Z)));
        return r;
    }
}
