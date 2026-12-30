using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>
/// O alinhador (10/11/2026, o pedido do usuário depois do corvo dentro da placa e das pernas no morro): em cada sala de um
/// jogo de PS1, cada objeto da cena, cada sprite e cada NPC é conferido contra o chão (o terreno da sala e as caixas de piso)
/// e contra o apoio dele (o topo do objeto embaixo). O que flutua ou está enterrado além do normal é listado; com aplicar,
/// o que flutua desce até o apoio e o sprite pousa nele.
/// </summary>
/// <remarks>
/// As regras (as medidas em metros; Y da cena para baixo, como o PS1):
/// - apoiado: a base do objeto até <see cref="Folga"/> do chão ou do topo de um objeto embaixo dele;
/// - flutuando: a base entre <see cref="Folga"/> e <see cref="AltoDeProposito"/> acima do apoio, sem nada embaixo (acima
///   disso é de propósito: a lâmpada pendurada, a hélice do moinho, o que voa);
/// - enterrado: a base mais de <see cref="EnterradoMax"/> abaixo do chão (o gerador assenta 40 cm abaixo de propósito, para
///   o morro não deixar vão: isso não conta);
/// - fora da conta: o chão, o teto, as paredes do limite, as áreas e as caixas só de chão, os filhos (vão com o pai), os
///   escondidos, a câmera e o que está girado em X ou Z (inclinado de propósito).
/// </remarks>
public static class Alinhador
{
    public const float Folga = 0.06f;
    /// <summary>O sprite com o pé dentro do apoio até isto (o corvo 11 cm dentro da placa) pousa no topo; mais fundo é de propósito (pendurado).</summary>
    public const float SpriteDentroMax = 0.15f;
    public const float AltoDeProposito = 0.6f;
    public const float EnterradoMax = 0.45f;

    /// <summary>O que o alinhador achou: a sala, o nome, o tipo (flutua, enterrado, sprite flutua, sprite enterrado), a distância.</summary>
    public sealed record Achado(int Sala, string Nome, string Tipo, float Distancia, float X, float Z, bool Corrigido)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"sala {Sala}: {Nome} {Tipo} {Distancia * 100:0} cm (em {X:0.0}, {Z:0.0}){(Corrigido ? " — corrigido" : "")}");
    }

    private static readonly HashSet<string> Fora = new(StringComparer.Ordinal)
    {
        "Chao", "Chão", "Teto", "Limite escuro", "Area do terreno", "Terreno (so chao)", "Camera", "Câmera",
    };

    /// <summary>Confere (e, com aplicar, corrige) todas as salas do projeto. Devolve os achados.</summary>
    public static List<Achado> Conferir(string projectDir, bool aplicar)
    {
        WorldFile world = WorldFile.TryLoad(projectDir) ?? throw new InvalidDataException("o projeto não tem rooms.json");
        HashSet<(int, string)> excecoes = Excecoes(projectDir);
        var achados = new List<Achado>();
        bool mudouMundo = false;
        foreach (WorldRoomDef r in world.Rooms)
        {
            string cena = Path.Combine(projectDir, r.Scene);
            if (!File.Exists(cena)) continue;
            List<SceneObject> objs = SceneFile.Load(cena);
            var caixas = objs.Where(Conta).Select(o => (Obj: o, Caixa: CaixaDe(o))).Where(t => t.Caixa.HasValue)
                .Select(t => (t.Obj, Caixa: t.Caixa!.Value)).ToList();
            bool mudouCena = false;
            foreach (var (o, c) in caixas)
            {
                float cx = (c.Min.X + c.Max.X) / 2, cz = (c.Min.Z + c.Max.Z) / 2, baseY = c.Max.Y;
                float apoio = Apoio(r, caixas, o, cx, cz, baseY);
                float acima = apoio - baseY; // > 0: a base está acima do apoio (Y para baixo)
                float altura = c.Max.Y - c.Min.Y;
                if (acima > Folga && acima <= AltoDeProposito && !Preso(caixas, o, c))
                {
                    bool corrige = aplicar && o.Kind is ObjectKind.Scenery or ObjectKind.Entity && !excecoes.Contains(((int)r.Id, o.Name));
                    if (corrige)
                    {
                        o.Position += new Vector3(0, acima, 0);
                        mudouCena = true;
                    }
                    achados.Add(new Achado((int)r.Id, o.Name, "flutua", acima, cx, cz, corrige));
                }
                else if (-acima > EnterradoMax && -acima > altura * 0.5f && c.Min.Y < apoio)
                {
                    // com aplicar: o baixo (até 80 cm) sobe até a base ficar no apoio; o alto fica com 40 cm enterrados
                    bool corrige = aplicar && o.Kind is ObjectKind.Scenery or ObjectKind.Entity && !excecoes.Contains(((int)r.Id, o.Name));
                    if (corrige)
                    {
                        float alvo = altura <= 0.8f ? 0f : 0.4f;
                        o.Position -= new Vector3(0, -acima - alvo, 0);
                        mudouCena = true;
                    }
                    achados.Add(new Achado((int)r.Id, o.Name, "enterrado", -acima, cx, cz, corrige));
                }
            }
            // os sprites (o corvo, a lâmpada, as moscas): o pé no apoio
            foreach (WorldSpriteDef s in r.Sprites)
            {
                if (s.Pos is not { Length: 3 }) continue;
                float apoio = Apoio(r, caixas, null, s.Pos[0], s.Pos[2], s.Pos[1]);
                float acima = apoio - s.Pos[1];
                if (acima > Folga && acima <= AltoDeProposito)
                {
                    if (aplicar)
                    {
                        s.Pos[1] = apoio;
                        mudouMundo = true;
                    }
                    achados.Add(new Achado((int)r.Id, "sprite " + s.Atlas, "flutua", acima, s.Pos[0], s.Pos[2], aplicar));
                }
                else if (-acima > Folga && -acima <= SpriteDentroMax)
                {
                    // o pé dentro do apoio (o corvo 11 cm dentro da placa): pousa no topo
                    if (aplicar)
                    {
                        s.Pos[1] = apoio;
                        mudouMundo = true;
                    }
                    achados.Add(new Achado((int)r.Id, "sprite " + s.Atlas, "enterrado", -acima, s.Pos[0], s.Pos[2], aplicar));
                }
            }
            achados.RemoveAll(a => a.Sala == (int)r.Id && excecoes.Contains((a.Sala, a.Nome)));
            if (mudouCena) SceneFile.SaveObjects(objs, cena);
        }
        if (mudouMundo) world.Save(Path.Combine(projectDir, "rooms.json"));
        return achados;
    }

    /// <summary>
    /// Preso ao lado de outro (a travessa no poste, a parede em cima do rodapé, a porteira no mourão, a prateleira na
    /// parede): a caixa dele encosta (até 2 cm) na de outro objeto que não é atravessável.
    /// </summary>
    private static bool Preso(List<(SceneObject Obj, (Vector3 Min, Vector3 Max) Caixa)> caixas, SceneObject eu, (Vector3 Min, Vector3 Max) c)
    {
        const float e = 0.02f;
        foreach (var (o, k) in caixas)
        {
            if (ReferenceEquals(o, eu) || o.Collision == CollisionMode.Atravessavel) continue;
            if (c.Min.X - e <= k.Max.X && c.Max.X + e >= k.Min.X && c.Min.Y - e <= k.Max.Y && c.Max.Y + e >= k.Min.Y &&
                c.Min.Z - e <= k.Max.Z && c.Max.Z + e >= k.Min.Z)
                return true;
        }
        return false;
    }

    /// <summary>O arquivo das exceções do projeto (o que flutua ou está enterrado de propósito).</summary>
    public const string ArquivoExcecoes = "alinhar.json";

    /// <summary>
    /// As exceções de <see cref="ArquivoExcecoes"/>: uma lista de { "sala": id, "nome": "o nome do objeto (ou sprite X)",
    /// "motivo": "por que é de propósito" }. Sem o motivo a exceção não vale (cada uma tem de dizer por quê).
    /// </summary>
    public static HashSet<(int, string)> Excecoes(string projectDir)
    {
        var s = new HashSet<(int, string)>();
        string p = Path.Combine(projectDir, ArquivoExcecoes);
        if (!File.Exists(p)) return s;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (!e.TryGetProperty("sala", out var sala) || !e.TryGetProperty("nome", out var nome)) continue;
            if (!e.TryGetProperty("motivo", out var motivo) || string.IsNullOrWhiteSpace(motivo.GetString())) continue;
            s.Add((sala.GetInt32(), nome.GetString() ?? ""));
        }
        return s;
    }

    /// <summary>O objeto entra na conta (ver as regras na classe).</summary>
    private static bool Conta(SceneObject o) =>
        !o.Hidden && o.ParentId == null && o.Kind is ObjectKind.Scenery or ObjectKind.Entity && !Fora.Contains(o.Name) &&
        o.Collision is not (CollisionMode.SoChao or CollisionMode.SoArea) && o.Mesh.Positions.Count > 0 &&
        MathF.Abs(o.RotationDegrees.X) < 0.5f && MathF.Abs(o.RotationDegrees.Z) < 0.5f;

    /// <summary>A caixa do objeto no mundo (o giro em Y considerado); null se a malha está vazia.</summary>
    public static (Vector3 Min, Vector3 Max)? CaixaDe(SceneObject o)
    {
        if (o.Mesh.Positions.Count == 0) return null;
        float a = o.RotationDegrees.Y * MathF.PI / 180f, cs = MathF.Cos(a), sn = MathF.Sin(a);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Vector3 p0 in o.Mesh.Positions)
        {
            Vector3 p = p0 * o.Scale;
            p = new Vector3(p.X * cs + p.Z * sn, p.Y, -p.X * sn + p.Z * cs) + o.Position;
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }

    /// <summary>
    /// O apoio em (x, z) para algo com a base em baseY: o terreno da sala (0 sem terreno) ou o topo de um objeto embaixo
    /// (a caixa contém o ponto e o topo fica até a altura da base, com folga); vale o mais alto (o menor Y).
    /// </summary>
    private static float Apoio(WorldRoomDef r, List<(SceneObject Obj, (Vector3 Min, Vector3 Max) Caixa)> caixas, SceneObject? eu, float x,
                               float z, float baseY)
    {
        float chao = r.Terreno?.Altura(x, z) ?? 0f;
        float melhor = chao;
        foreach (var (o, c) in caixas)
        {
            if (ReferenceEquals(o, eu) || o.Collision == CollisionMode.Atravessavel) continue;
            if (x < c.Min.X - 0.02f || x > c.Max.X + 0.02f || z < c.Min.Z - 0.02f || z > c.Max.Z + 0.02f) continue;
            float topo = c.Min.Y;
            if (topo >= baseY - EnterradoMax && topo < melhor) melhor = topo;
        }
        return melhor;
    }
}
