using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Personagens prontos de baixa contagem de polígonos, feitos de peças rígidas presas em juntas (a técnica da maioria
/// dos jogos de PS1: cada peça é uma malha que gira inteira, sem deformar vértices). Eixos do PS1: Y para baixo,
/// o personagem olha para <b>+Z</b> (a frente do jogo e da câmera da sala), a direita dele é +X, os pés ficam em
/// Y = 0 na origem da raiz. A raiz é um objeto vazio (é o ponto que o jogo posiciona) e guarda os clipes e o perfil.
/// <para>Clipes a 30 quadros/s. Cada chave é uma pose completa (todas as peças), então trocar de clipe nunca deixa
/// uma peça na pose do clipe anterior. Rotações das chaves = repouso da peça + o movimento.</para>
/// <para>Sinais (Y para baixo, frente +Z): girar em X positivo leva para a frente o que pende para baixo (coxa,
/// braço) e levanta a frente do que aponta para a frente (cabeça, corpo); em Z positivo, o que fica à esquerda (−X)
/// sobe; em Y positivo, a ponta de algo à esquerda vai para a frente. A direita é o espelho (Y e Z trocam de sinal).</para>
/// </summary>
public static class CharacterPresets
{
    /// <summary>Personagens prontos (os quatro últimos são inimigos, já com o perfil de inimigo).</summary>
    public static readonly string[] Names = ["Soldado", "Humano", "Cão monstro", "Pessoa estranha", "Corvo", "Aranha gigante"];

    public static readonly string[] EnemyNames = ["Cão monstro", "Pessoa estranha", "Corvo", "Aranha gigante"];

    /// <summary>O clipe do pulo do jogador; nos inimigos que andam, o de quando estão no ar (caindo de uma beirada).</summary>
    public const string JumpClip = "pular";

    /// <summary>Clipes do jogador (Soldado/Humano).</summary>
    public static readonly string[] ClipNames = ["parado", "andar", "correr", "mirar", "atirar", "ser atingido", "morrer", JumpClip];

    /// <summary>
    /// Clipes dos inimigos (o jogo procura estes nomes; quem voa usa "parado" = pairar, "andar"/"correr" = voar). Os que
    /// andam têm também <see cref="JumpClip"/> (no ar); o corvo não (voa).
    /// </summary>
    public static readonly string[] EnemyClipNames = ["parado", "andar", "correr", "atacar", "ser atingido", "morrer"];

    /// <summary>Os clipes que o personagem pronto tem (o inimigo que anda ganha o "pular").</summary>
    public static string[] ClipNamesOf(string preset) => preset switch
    {
        "Soldado" or "Humano" => ClipNames,
        "Corvo" => EnemyClipNames,
        _ => [.. EnemyClipNames, JumpClip],
    };

    /// <summary>
    /// De qual personagem pronto vem este personagem (as mesmas peças): o Humano e a Pessoa estranha têm as mesmas peças
    /// e se separam pelo papel (inimigo). Null = feito à mão ou peças trocadas.
    /// </summary>
    public static string? PresetOf(IReadOnlyList<SceneObject> objects, SceneObject root)
    {
        var mine = CharacterRig.Parts(objects, root).Where(p => p != root).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        foreach (string preset in Names)
        {
            var theirs = Create(preset, Vector3.Zero).Skip(1).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            if (!mine.SetEquals(theirs)) continue;
            if (preset == "Humano" && root.Profile?.Role == CharacterRole.Inimigo) continue; // mesmas peças da Pessoa estranha
            if (preset == "Pessoa estranha" && root.Profile?.Role != CharacterRole.Inimigo) continue;
            return preset;
        }
        return null;
    }

    /// <summary>
    /// "Atualizar animações do modelo" no projeto inteiro (<c>ps1cli animacoes</c>): os personagens de
    /// <c>characters/*.ps1char.json</c> e os das cenas (<c>scenes/*.ps1scene.json</c>) ganham os clipes que faltam do
    /// personagem pronto de que vieram. Só regrava o arquivo que mudou. Devolve (arquivo, personagem, clipes acrescentados).
    /// </summary>
    public static List<(string File, string Character, List<string> Added)> UpdateProjectFiles(string projectDir)
    {
        var report = new List<(string, string, List<string>)>();
        var files = new List<string>();
        foreach (string folder in new[] { World.CharacterBuilder.Folder, "scenes" })
        {
            string dir = Path.Combine(projectDir, folder);
            if (Directory.Exists(dir)) files.AddRange(Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal));
        }
        foreach (string file in files)
        {
            if (!file.EndsWith(World.CharacterBuilder.Extension, StringComparison.Ordinal) && !file.EndsWith(".ps1scene.json", StringComparison.Ordinal)) continue;
            List<SceneObject> objs = SceneFile.Load(file);
            bool changed = false;
            foreach (SceneObject root in objs.Where(o => o.Clips != null && (o.ParentId == null || objs.All(p => p.Id != o.ParentId))).ToList())
            {
                var (clips, added) = WithMissingClips(objs, root);
                if (added.Count == 0) continue;
                root.Clips = clips;
                changed = true;
                report.Add((Path.GetRelativePath(projectDir, file), root.Name, added));
            }
            if (changed) SceneFile.SaveObjects(objs, file);
        }
        return report;
    }

    /// <summary>
    /// "Atualizar animações do modelo": os clipes do personagem pronto que este personagem ainda não tem (pelo nome; os
    /// que já existem, editados ou não, ficam como estão). Devolve a lista nova e os nomes acrescentados (vazio se nada
    /// falta ou se o personagem não vem de um personagem pronto).
    /// </summary>
    public static (List<AnimationClip> Clips, List<string> Added) WithMissingClips(IReadOnlyList<SceneObject> objects, SceneObject root)
    {
        List<AnimationClip> clips = [.. root.Clips ?? []];
        var added = new List<string>();
        if (PresetOf(objects, root) is not { } preset) return (clips, added);
        foreach (AnimationClip c in Create(preset, Vector3.Zero)[0].Clips ?? [])
        {
            if (clips.Any(x => x.Name == c.Name)) continue;
            clips.Add(c);
            added.Add(c.Name);
        }
        return (clips, added);
    }

    private sealed record BoxDef(Vector3 Center, Vector3 Half, (byte R, byte G, byte B) Color);

    private sealed record PartDef(string Name, string? Parent, Vector3 Joint, BoxDef[] Boxes, Vector3 RestRot = default);

    /// <summary>Esqueleto: peças e qual delas é o "corpo" (a que sobe, desce e anda na pose).</summary>
    private sealed record Rig(PartDef[] Parts, string Body)
    {
        public Dictionary<string, Vector3> Joints { get; } = Parts.ToDictionary(p => p.Name, p => p.Joint, StringComparer.Ordinal);
        public Dictionary<string, Vector3> RestRot { get; } = Parts.ToDictionary(p => p.Name, p => p.RestRot, StringComparer.Ordinal);
    }

    private static BoxDef B(float cx, float cy, float cz, float hx, float hy, float hz, (byte, byte, byte) c) =>
        new(new Vector3(cx, cy, cz), new Vector3(hx, hy, hz), c);

    private static SceneMesh Mesh(string name, IEnumerable<BoxDef> boxes)
    {
        var m = new SceneMesh { Name = name };
        foreach (BoxDef b in boxes)
        {
            SceneMesh cube = Primitives.Create("Cubo"); // 2 m, faces para fora
            int first = m.Positions.Count;
            m.Positions.AddRange(cube.Positions.Select(p => b.Center + p * b.Half));
            m.Triangles.AddRange(cube.Triangles.Select(t => new MeshTriangle(t.I0 + first, t.I1 + first, t.I2 + first, b.Color.R, b.Color.G, b.Color.B)));
        }
        return m;
    }

    /// <summary>
    /// Cria o personagem: a raiz (vazia, com os clipes e o perfil) e as peças, prontos para
    /// <see cref="SceneDocument.AddGroup"/>.
    /// </summary>
    public static List<SceneObject> Create(string preset, Vector3 position)
    {
        (Rig rig, IEnumerable<AnimationClip> clips, CharacterProfile? profile) = preset switch
        {
            "Soldado" => Human(SoldierLook, gun: true),
            "Humano" => Human(SoldierLook, gun: false),
            "Cão monstro" => Dog(),
            "Pessoa estranha" => Strange(),
            "Corvo" => Crow(),
            "Aranha gigante" => Spider(),
            _ => throw new ArgumentException($"Personagem pronto desconhecido: {preset}", nameof(preset)),
        };
        var root = new SceneObject { Name = preset, Mesh = new SceneMesh { Name = preset }, Position = position, Kind = ObjectKind.Entity, Profile = profile };
        var objs = new List<SceneObject> { root };
        var byName = new Dictionary<string, SceneObject>(StringComparer.Ordinal);
        foreach (PartDef d in rig.Parts)
        {
            var o = new SceneObject
            {
                Name = d.Name, Mesh = Mesh(d.Name, d.Boxes), Position = d.Joint, RotationDegrees = d.RestRot, Kind = ObjectKind.Entity,
                ParentId = d.Parent == null ? root.Id : byName[d.Parent].Id,
            };
            byName[d.Name] = o;
            objs.Add(o);
        }
        root.Clips = [.. clips];
        return objs;
    }

    // ---------------------------------------------------------------- poses

    /// <summary>Pose: movimento (graus, somado ao repouso) por peça e, opcionalmente, a posição do corpo.</summary>
    private sealed class Pose
    {
        public Dictionary<string, Vector3> Rot { get; } = new(StringComparer.Ordinal);
        public Vector3? Hips { get; set; }

        public Pose R(string part, float x, float y = 0, float z = 0)
        {
            Rot[part] = new Vector3(x, y, z);
            return this;
        }

        /// <summary>Mesmo movimento nos dois lados: a peça "...E" e o espelho na "...D".</summary>
        public Pose Both(string leftPart, float x, float y = 0, float z = 0)
        {
            Rot[leftPart] = new Vector3(x, y, z);
            Rot[leftPart[..^1] + "D"] = new Vector3(x, -y, -z);
            return this;
        }

        public Pose Clone()
        {
            var p = new Pose { Hips = Hips };
            foreach (var (k, v) in Rot) p.Rot[k] = v;
            return p;
        }

        /// <summary>Espelha esquerda ↔ direita (para os ciclos de andar e correr).</summary>
        public Pose Mirror()
        {
            var p = new Pose { Hips = Hips };
            foreach (var (k, v) in Rot)
            {
                string m = k.EndsWith('E') ? k[..^1] + "D" : k.EndsWith('D') ? k[..^1] + "E" : k;
                p.Rot[m] = new Vector3(v.X, -v.Y, -v.Z);
            }
            return p;
        }
    }

    private static AnimationClip Build(string name, int frames, bool loop, Rig rig, params (int Frame, Pose Pose)[] keys)
    {
        var tracks = rig.Joints.Keys.ToDictionary(p => p, _ => new List<Keyframe>(), StringComparer.Ordinal);
        foreach (var (f, pose) in keys)
        {
            foreach (var (part, joint) in rig.Joints)
            {
                Vector3 pos = part == rig.Body && pose.Hips is { } h ? h : joint;
                tracks[part].Add(new Keyframe(f, pos, rig.RestRot[part] + pose.Rot.GetValueOrDefault(part)));
            }
        }
        return new AnimationClip(name, frames, loop, tracks.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Keyframe>)kv.Value, StringComparer.Ordinal));
    }

    private static Vector3 At(float y, float z = 0) => new(0, y, z);

    // ---------------------------------------------------------------- humanos

    private sealed record HumanLook((byte, byte, byte) Skin, (byte, byte, byte) Shirt, (byte, byte, byte) Pants, (byte, byte, byte) Boots, (byte, byte, byte) Eyes);

    private static readonly HumanLook SoldierLook = new((200, 160, 120), (70, 100, 60), (50, 55, 75), (35, 30, 30), (25, 25, 30));

    private static Rig HumanRig(HumanLook look, bool gun, Vector3 headRest = default)
    {
        var parts = new List<PartDef>
        {
            new("Quadril", null, new Vector3(0, -0.95f, 0), [B(0, 0, 0, 0.17f, 0.09f, 0.1f, look.Pants)]),
            new("Tronco", "Quadril", new Vector3(0, -0.08f, 0), [B(0, -0.26f, 0, 0.2f, 0.26f, 0.11f, look.Shirt)]),
            new("Cabeça", "Tronco", new Vector3(0, -0.54f, 0),
            [
                B(0, -0.13f, 0.01f, 0.1f, 0.13f, 0.11f, look.Skin),
                B(0, -0.15f, 0.115f, 0.07f, 0.02f, 0.01f, look.Eyes), // "olhos": mostra a frente
            ], headRest),
        };
        foreach (var (side, x) in new[] { ("E", -1f), ("D", 1f) })
        {
            parts.Add(new PartDef("Braço" + side, "Tronco", new Vector3(0.26f * x, -0.48f, 0), [B(0, 0.15f, 0, 0.055f, 0.15f, 0.055f, look.Shirt)]));
            parts.Add(new PartDef("Antebraço" + side, "Braço" + side, new Vector3(0, 0.3f, 0),
                [B(0, 0.12f, 0, 0.05f, 0.12f, 0.05f, look.Shirt), B(0, 0.27f, 0, 0.045f, 0.04f, 0.045f, look.Skin)]));
            parts.Add(new PartDef("Coxa" + side, "Quadril", new Vector3(0.1f * x, 0.07f, 0), [B(0, 0.21f, 0, 0.07f, 0.21f, 0.075f, look.Pants)]));
            parts.Add(new PartDef("Canela" + side, "Coxa" + side, new Vector3(0, 0.42f, 0),
                [B(0, 0.2f, 0, 0.06f, 0.2f, 0.06f, look.Pants), B(0, 0.43f, 0.04f, 0.06f, 0.03f, 0.11f, look.Boots)])); // sola em Y = 0
        }
        if (gun)
        {
            // presa na mão direita, ao longo do antebraço: com o braço esticado para a frente, aponta para a frente
            parts.Add(new PartDef("Arma", "AntebraçoD", new Vector3(0, 0.27f, 0), [B(0, 0.1f, 0.03f, 0.025f, 0.13f, 0.04f, (45, 45, 50))]));
        }
        return new Rig([.. parts], "Quadril");
    }

    private static (Rig, IEnumerable<AnimationClip>, CharacterProfile?) Human(HumanLook look, bool gun)
    {
        Rig rig = HumanRig(look, gun);
        return (rig, HumanClips(rig), null);
    }

    private static IEnumerable<AnimationClip> HumanClips(Rig rig)
    {
        var none = new Pose();

        var breathe = new Pose().R("Tronco", -2).R("Cabeça", 2).R("BraçoE", 0, 0, 4).R("BraçoD", 0, 0, -4);
        yield return Build("parado", 60, true, rig, (0, none), (30, breathe));

        var stepL = new Pose { Hips = At(-0.93f) }
            .R("CoxaE", 25).R("CanelaE", -5).R("CoxaD", -20).R("CanelaD", -25)
            .R("BraçoE", -20).R("AntebraçoE", 10).R("BraçoD", 20).R("AntebraçoD", 15);
        var passL = new Pose { Hips = At(-0.97f) }.R("CoxaD", 10).R("CanelaD", -45).R("AntebraçoE", 8).R("AntebraçoD", 8);
        yield return Build("andar", 32, true, rig, (0, stepL), (8, passL), (16, stepL.Mirror()), (24, passL.Mirror()));

        var runL = new Pose { Hips = At(-0.92f) }
            .R("Tronco", -12).R("CoxaE", 45).R("CanelaE", -15).R("CoxaD", -35).R("CanelaD", -70)
            .R("BraçoE", -45).R("AntebraçoE", 80).R("BraçoD", 45).R("AntebraçoD", 80);
        var runPass = new Pose { Hips = At(-0.99f) }
            .R("Tronco", -12).R("CoxaD", 20).R("CanelaD", -90).R("AntebraçoE", 80).R("AntebraçoD", 80);
        yield return Build("correr", 20, true, rig, (0, runL), (5, runPass), (10, runL.Mirror()), (15, runPass.Mirror()));

        Pose Aim(float recoil = 0) => new Pose()
            .R("BraçoD", 90 + recoil).R("BraçoE", 80 + recoil * 0.6f, 0, -20).R("AntebraçoE", 15)
            .R("Tronco", recoil * 0.3f).R("Cabeça", -5 + recoil * 0.3f);
        yield return Build("mirar", 30, true, rig, (0, Aim()), (15, Aim().R("Tronco", 0, 2)), (29, Aim()));
        yield return Build("atirar", 10, false, rig, (0, Aim()), (2, Aim(15)), (9, Aim()));

        yield return Build("ser atingido", 14, false, rig, (0, none), (4, HumanHit()), (13, none));

        var buckle = new Pose { Hips = At(-0.8f) }
            .R("CoxaE", 40).R("CanelaE", -60).R("CoxaD", 35).R("CanelaD", -55).R("Tronco", -15).R("Cabeça", -10)
            .R("BraçoE", 0, 0, 20).R("BraçoD", 0, 0, -20);
        var falling = new Pose { Hips = At(-0.5f, -0.3f) }
            .R("Quadril", 45).R("Tronco", 10).R("CoxaE", 20).R("CanelaE", -20).R("CoxaD", 20).R("CanelaD", -20)
            .R("BraçoE", 0, 0, 40).R("BraçoD", 0, 0, -40);
        var lying = new Pose { Hips = At(-0.14f, -0.6f) }
            .R("Quadril", 88).R("Cabeça", 10).R("BraçoE", 0, 0, 60).R("BraçoD", 0, 0, -60);
        yield return Build("morrer", 45, false, rig, (0, none), (8, buckle), (22, falling), (34, lying), (44, lying));

        // pular (~0,6 s no ar): agacha e empurra, encolhe as pernas no alto, estica para pousar e amortece
        var takeoff = new Pose { Hips = At(-0.86f) }.Both("CoxaE", 35).Both("CanelaE", -60).R("Tronco", -12).Both("BraçoE", -30);
        var push = new Pose { Hips = At(-0.97f) }.Both("CoxaE", -5).Both("CanelaE", -5).R("Tronco", 4).Both("BraçoE", 60, 0, 10);
        var tuck = new Pose { Hips = At(-0.95f) }.R("CoxaE", 55).R("CanelaE", -75).R("CoxaD", 35).R("CanelaD", -55)
            .Both("BraçoE", 40, 0, 25).Both("AntebraçoE", 30);
        var reach = new Pose { Hips = At(-0.96f) }.Both("CoxaE", 25).Both("CanelaE", -30).Both("BraçoE", 20, 0, 35);
        var land = new Pose { Hips = At(-0.88f) }.Both("CoxaE", 30).Both("CanelaE", -50).R("Tronco", -8).Both("BraçoE", 10, 0, 20);
        yield return Build(JumpClip, 20, false, rig, (0, takeoff), (3, push), (9, tuck), (16, reach), (19, land));
    }

    /// <summary>
    /// Os clipes de gente para os personagens feitos pela IA (o rig do <c>IaRig</c>, DT-130): o "parado", o "andar" e o
    /// "correr" com o movimento de uma pessoa, no lugar dos do personagem pronto (feitos para as caixas: o braço balança
    /// 20° sem cotovelo e o tronco não mexe, e na malha da IA isso parece um robô). Os mesmos nomes, quadros e laço dos
    /// prontos (o jogo e a mistura por velocidade não mudam); os prontos do Studio e do PS1 continuam com os deles. O ciclo
    /// tem uma chave a cada 4 quadros (2 no correr): a perna pelas fases da passada (o calcanhar na frente, o joelho que
    /// amortece, a perna de apoio esticada, o joelho dobrado no balanço), o quadril que desce na pisada e sobe no apoio, o
    /// quadril e os ombros girando em sentidos contrários (a cabeça compensa e olha para a frente) e o braço oposto à perna,
    /// com o cotovelo dobrando mais quando ele vai para a frente. Só para o "Humano" e o "Soldado" (a "Pessoa estranha" tem
    /// o andar dela); null nos outros.
    /// </summary>
    public static IReadOnlyList<AnimationClip>? HumanClipsNaturais(string preset)
    {
        if (preset is not ("Humano" or "Soldado")) return null;
        Rig rig = HumanRig(SoldierLook, gun: preset == "Soldado");
        static float Cos(int k, int n) => MathF.Cos(2 * MathF.PI * k / n);

        // parado (60 quadros): a respiração (o tronco e os ombros), o peso que troca de lado devagar, a cabeça que olha em
        // volta um pouco; os cotovelos e os joelhos soltos (nem travados nem esticados)
        Pose Parado(float resp, float peso, float olhar) => new Pose { Hips = At(-0.95f + 0.004f * resp) }
            .R("Quadril", 0, 0, 1.5f * peso).R("Tronco", -1.5f * resp, 0, -1.5f * peso).R("Cabeça", 1.5f * resp, 4 * olhar, 0.5f * peso)
            .R("BraçoE", 2, 0, 4 + 1.5f * resp).R("BraçoD", 2, 0, -4 - 1.5f * resp).R("AntebraçoE", 12).R("AntebraçoD", 12)
            .R("CoxaE", 2 + 2 * MathF.Max(0, -peso)).R("CanelaE", -3 - 4 * MathF.Max(0, -peso))
            .R("CoxaD", 2 + 2 * MathF.Max(0, peso)).R("CanelaD", -3 - 4 * MathF.Max(0, peso));
        var parado = Build("parado", 60, true, rig, (0, Parado(0, 1, 0)), (15, Parado(1, 0, 1)), (30, Parado(0, -1, 0)), (45, Parado(1, 0, -1)));

        // andar (32 quadros): as fases da perna esquerda a cada 1/8 do ciclo (o calcanhar esquerdo pisa no quadro 0);
        // a direita é a mesma meio ciclo depois. Graus: a coxa (+ para a frente) e o joelho (- dobrado)
        float[] coxaA = [25, 20, 8, -5, -15, -8, 14, 27], joelhoA = [-3, -16, -8, -4, -14, -45, -62, -26];
        float[] alturaA = [-0.93f, -0.935f, -0.955f, -0.945f, -0.93f, -0.935f, -0.955f, -0.945f];
        var chavesA = new (int, Pose)[8];
        for (int k = 0; k < 8; k++)
        {
            int d = (k + 4) % 8;
            float c = Cos(k, 8); // 1 no quadro 0 (a perna esquerda na frente: o braço esquerdo atrás)
            float bE = -24 * c, bD = 24 * c;
            chavesA[k] = (k * 4, new Pose { Hips = At(alturaA[k]) }
                .R("Quadril", 0, 5 * c, 0).R("Tronco", -4, -10 * c, 0).R("Cabeça", 2, 5 * c, 0)
                .R("CoxaE", coxaA[k]).R("CanelaE", joelhoA[k]).R("CoxaD", coxaA[d]).R("CanelaD", joelhoA[d])
                .R("BraçoE", bE, 0, 5).R("BraçoD", bD, 0, -5)
                .R("AntebraçoE", 16 + 0.6f * MathF.Max(0, bE)).R("AntebraçoD", 16 + 0.6f * MathF.Max(0, bD)));
        }
        var andar = Build("andar", 32, true, rig, chavesA);

        // correr (20 quadros): a mesma ideia com a fase de voo (as duas pernas no ar logo depois de cada impulso), o tronco
        // inclinado, os cotovelos dobrados perto de 90° e o braço balançando mais
        float[] coxaC = [35, 25, 10, -10, -20, -10, 15, 40, 48, 42], joelhoC = [-20, -40, -35, -20, -25, -70, -110, -100, -55, -25];
        float[] alturaC = [-0.92f, -0.90f, -0.925f, -0.965f, -0.985f, -0.92f, -0.90f, -0.925f, -0.965f, -0.985f];
        var chavesC = new (int, Pose)[10];
        for (int k = 0; k < 10; k++)
        {
            int d = (k + 5) % 10;
            float c = Cos(k, 10);
            float bE = -45 * c, bD = 45 * c;
            chavesC[k] = (k * 2, new Pose { Hips = At(alturaC[k]) }
                .R("Quadril", 0, 7 * c, 0).R("Tronco", -12, -14 * c, 0).R("Cabeça", 9, 7 * c, 0)
                .R("CoxaE", coxaC[k]).R("CanelaE", joelhoC[k]).R("CoxaD", coxaC[d]).R("CanelaD", joelhoC[d])
                .R("BraçoE", bE, 0, 8).R("BraçoD", bD, 0, -8)
                .R("AntebraçoE", 80 + 0.25f * MathF.Max(0, bE)).R("AntebraçoD", 80 + 0.25f * MathF.Max(0, bD)));
        }
        var correr = Build("correr", 20, true, rig, chavesC);
        return [parado, andar, correr];
    }

    private static Pose HumanHit() => new Pose { Hips = At(-0.93f, -0.12f) }
        .R("Tronco", 22).R("Cabeça", 25).R("BraçoE", -20, 0, 35).R("BraçoD", -20, 0, -35).R("CoxaE", -10).R("CoxaD", 5);

    // ---------------------------------------------------------------- pessoa estranha

    /// <summary>Pessoa estranha (estilo zumbi): pele pálida, roupa suja, olhos vermelhos, cabeça torta, braços estendidos.</summary>
    private static (Rig, IEnumerable<AnimationClip>, CharacterProfile?) Strange()
    {
        var look = new HumanLook((150, 170, 135), (85, 75, 60), (55, 50, 45), (40, 35, 30), (210, 30, 30));
        Rig rig = HumanRig(look, gun: false, headRest: new Vector3(0, 0, 14));
        var profile = new CharacterProfile
        {
            Role = CharacterRole.Inimigo, Health = 75, AttackDamage = 20, WalkSpeed = 0.8f, RunSpeed = 2.2f, SightRange = 9,
            AttackRange = 1.1f, AttackCooldown = 1.6f, AttackHitFrame = 9, HitRadius = 0.4f, BodyHeight = 1.0f,
        };
        return (rig, StrangeClips(rig), profile);
    }

    private static IEnumerable<AnimationClip> StrangeClips(Rig rig)
    {
        var none = new Pose();
        var swayA = new Pose().R("Tronco", -8, 0, 5).R("Cabeça", 5, 0, 10).R("BraçoE", 15, 0, 8).R("BraçoD", 10, 0, -6);
        var swayB = new Pose().R("Tronco", -8, 0, -4).R("Cabeça", 8, 0, -10).R("BraçoE", 10, 0, 4).R("BraçoD", 15, 0, -10);
        yield return Build("parado", 60, true, rig, (0, swayA), (30, swayB));

        // andar arrastado com os braços estendidos para a frente
        Pose Arms(Pose p, float a) => p.R("BraçoE", a, 0, -6).R("BraçoD", a - 5, 0, 6).R("AntebraçoE", 5).R("AntebraçoD", 10);
        var step = Arms(new Pose { Hips = At(-0.93f) }.R("Tronco", -10, 0, 6).R("CoxaE", 18).R("CanelaE", -5).R("CoxaD", -12).R("CanelaD", -20), 75);
        var pass = Arms(new Pose { Hips = At(-0.95f) }.R("Tronco", -10).R("CoxaD", 8).R("CanelaD", -30), 72);
        yield return Build("andar", 40, true, rig, (0, step), (10, pass), (20, step.Mirror()), (30, pass.Mirror()));

        var run = Arms(new Pose { Hips = At(-0.92f) }.R("Tronco", -18, 0, 8).R("CoxaE", 32).R("CanelaE", -10).R("CoxaD", -25).R("CanelaD", -45), 85);
        var runPass = Arms(new Pose { Hips = At(-0.97f) }.R("Tronco", -18).R("CoxaD", 15).R("CanelaD", -70), 82);
        yield return Build("correr", 24, true, rig, (0, run), (6, runPass), (12, run.Mirror()), (18, runPass.Mirror()));

        var reach = Arms(new Pose(), 70);
        var windUp = new Pose().R("Tronco", 8).R("BraçoE", 125, 0, -10).R("BraçoD", 120, 0, 10).R("Cabeça", 10);
        var strike = new Pose { Hips = At(-0.95f, 0.15f) }.R("Tronco", -25).R("BraçoE", 40, 0, -15).R("BraçoD", 40, 0, 15)
            .R("AntebraçoE", 20).R("AntebraçoD", 20).R("Cabeça", -15).R("CoxaE", 15).R("CanelaE", -10);
        yield return Build("atacar", 18, false, rig, (0, reach), (5, windUp), (9, strike), (17, reach));

        yield return Build("ser atingido", 14, false, rig, (0, none), (4, HumanHit()), (13, none));

        // cai de cara no chão
        var buckle = new Pose { Hips = At(-0.88f) }.R("CoxaE", 40).R("CanelaE", -60).R("CoxaD", 35).R("CanelaD", -55).R("Tronco", -20);
        var falling = new Pose { Hips = At(-0.82f, 0.3f) }.R("Quadril", -40).R("Tronco", -10).R("BraçoE", 60, 0, 20).R("BraçoD", 60, 0, -20);
        var lying = new Pose { Hips = At(-0.14f, 0.6f) }.R("Quadril", -88).R("Cabeça", 0, 30).R("BraçoE", 0, 0, 60).R("BraçoD", 0, 0, -60);
        yield return Build("morrer", 45, false, rig, (0, none), (8, buckle), (22, falling), (34, lying), (44, lying));

        // no ar (caindo de uma beirada): braços para cima se debatendo, pernas dobradas
        var flail = new Pose { Hips = At(-0.95f) }.R("BraçoE", 140, 0, 20).R("BraçoD", 120, 0, -30).Both("CoxaE", 30).Both("CanelaE", -45).R("Cabeça", -15);
        var flail2 = new Pose { Hips = At(-0.95f) }.R("BraçoE", 120, 0, 30).R("BraçoD", 140, 0, -20).R("CoxaE", 40).R("CanelaE", -60).R("CoxaD", 20).R("CanelaD", -30).R("Cabeça", -15);
        yield return Build(JumpClip, 12, false, rig, (0, flail), (6, flail2), (11, flail));
    }

    // ---------------------------------------------------------------- cão monstro

    private static (Rig, IEnumerable<AnimationClip>, CharacterProfile?) Dog()
    {
        (byte, byte, byte) hide = (95, 40, 35), dark = (80, 35, 30), head = (115, 50, 45), bone = (200, 190, 170);
        var parts = new List<PartDef>
        {
            new("Corpo", null, new Vector3(0, -0.70f, 0), [B(0, 0, 0, 0.17f, 0.15f, 0.42f, hide), B(0, -0.17f, 0, 0.04f, 0.03f, 0.34f, bone)]),
            new("Cabeça", "Corpo", new Vector3(0, -0.10f, 0.42f),
            [
                B(0, -0.03f, 0.14f, 0.12f, 0.10f, 0.14f, head), B(0, 0.02f, 0.32f, 0.08f, 0.06f, 0.10f, (130, 60, 50)),
                B(-0.07f, -0.07f, 0.27f, 0.025f, 0.02f, 0.01f, (240, 220, 40)), B(0.07f, -0.07f, 0.27f, 0.025f, 0.02f, 0.01f, (240, 220, 40)),
            ]),
            new("Mandíbula", "Cabeça", new Vector3(0, 0.07f, 0.20f), [B(0, 0.03f, 0.12f, 0.07f, 0.03f, 0.12f, (140, 55, 50)), B(0, -0.005f, 0.15f, 0.06f, 0.01f, 0.09f, (235, 230, 210))]),
            new("Cauda", "Corpo", new Vector3(0, -0.08f, -0.42f), [B(0, 0, -0.2f, 0.03f, 0.03f, 0.2f, dark)], new Vector3(-25, 0, 0)),
        };
        foreach (var (pos, z) in new[] { ("F", 0.30f), ("T", -0.32f) })
        {
            foreach (var (side, x) in new[] { ("E", -0.12f), ("D", 0.12f) })
            {
                parts.Add(new PartDef("Coxa" + pos + side, "Corpo", new Vector3(x, 0.1f, z), [B(0, 0.15f, 0, 0.05f, 0.15f, 0.055f, hide)]));
                parts.Add(new PartDef("Canela" + pos + side, "Coxa" + pos + side, new Vector3(0, 0.3f, 0),
                    [B(0, 0.14f, 0, 0.04f, 0.14f, 0.04f, dark), B(0, 0.285f, 0.03f, 0.05f, 0.015f, 0.06f, (40, 30, 30))]));
            }
        }
        var rig = new Rig([.. parts], "Corpo");
        var profile = new CharacterProfile
        {
            Role = CharacterRole.Inimigo, Health = 50, AttackDamage = 15, WalkSpeed = 1.6f, RunSpeed = 6f, SightRange = 12,
            AttackRange = 1.3f, AttackCooldown = 1.0f, AttackHitFrame = 8, HitRadius = 0.45f, BodyHeight = 0.7f,
        };
        return (rig, DogClips(rig), profile);
    }

    private static IEnumerable<AnimationClip> DogClips(Rig rig)
    {
        var none = new Pose();
        yield return Build("parado", 60, true, rig,
            (0, new Pose().R("Cauda", 0, 20)), (15, new Pose { Hips = At(-0.69f) }.R("Cauda", 0, -20).R("Cabeça", -4, 6)),
            (30, new Pose().R("Cauda", 0, 20)), (45, new Pose { Hips = At(-0.69f) }.R("Cauda", 0, -20).R("Cabeça", -4, -6)));

        // trote: pares em diagonal (frente esquerda + trás direita) juntos
        var step = new Pose { Hips = At(-0.69f) }
            .R("CoxaFE", 22).R("CanelaFE", -8).R("CoxaTD", 22).R("CanelaTD", -8)
            .R("CoxaFD", -18).R("CanelaFD", -20).R("CoxaTE", -18).R("CanelaTE", -20).R("Cauda", 0, 10).R("Cabeça", 3);
        var pass = new Pose { Hips = At(-0.71f) }.R("CoxaFD", 5).R("CanelaFD", -40).R("CoxaTE", 5).R("CanelaTE", -40);
        yield return Build("andar", 32, true, rig, (0, step), (8, pass), (16, step.Mirror()), (24, pass.Mirror()));

        // galope: patas da frente juntas, de trás juntas, corpo balançando
        var reach = new Pose { Hips = At(-0.72f) }.R("Corpo", 6)
            .Both("CoxaFE", 45).Both("CanelaFE", -10).Both("CoxaTE", -40).Both("CanelaTE", -20).R("Cabeça", -5).R("Mandíbula", -10).R("Cauda", -10);
        var gather = new Pose { Hips = At(-0.66f) }.R("Corpo", -6)
            .Both("CoxaFE", -35).Both("CanelaFE", -50).Both("CoxaTE", 40).Both("CanelaTE", -30).R("Cabeça", -8).R("Mandíbula", -10).R("Cauda", 10);
        yield return Build("correr", 16, true, rig, (0, reach), (4, gather), (8, reach.Clone().R("Cauda", -15)), (12, gather));

        // bote: agacha, salta para a frente mordendo
        var crouch = new Pose { Hips = At(-0.70f, -0.12f) }.R("Corpo", -6)
            .Both("CoxaFE", 12).Both("CanelaFE", -20).Both("CoxaTE", -10).Both("CanelaTE", -35).R("Cabeça", 10);
        var lunge = new Pose { Hips = At(-0.74f, 0.28f) }.R("Corpo", 10)
            .Both("CoxaFE", 50).Both("CanelaFE", -5).Both("CoxaTE", -40).R("Cabeça", -15).R("Mandíbula", -40);
        var bite = lunge.Clone().R("Mandíbula", 0);
        yield return Build("atacar", 16, false, rig, (0, none), (4, crouch), (8, lunge), (10, bite), (15, none));

        var hit = new Pose { Hips = At(-0.76f, -0.15f) }.R("Corpo", 12, 0, 8).R("Cabeça", 25, 15).R("Mandíbula", -30).R("Cauda", -40);
        yield return Build("ser atingido", 12, false, rig, (0, none), (4, hit), (11, none));

        // cai de lado: rolado 85° em Z, as patas ficam para o lado
        var buckle = new Pose { Hips = At(-0.66f) }.Both("CoxaFE", 30).Both("CanelaFE", -60).Both("CoxaTE", -30).Both("CanelaTE", -50).R("Cabeça", -20);
        var side = new Pose { Hips = At(-0.24f) }.R("Corpo", 0, 0, 85).R("Cabeça", 0, 0, 10).R("Mandíbula", -25).Both("CoxaFE", 10).Both("CoxaTE", -10);
        yield return Build("morrer", 40, false, rig, (0, none), (8, buckle), (20, side), (39, side));

        // no ar: patas da frente esticadas para a frente, as de trás para trás, cauda para cima
        var leap = new Pose { Hips = At(-0.72f) }.R("Corpo", -4).Both("CoxaFE", 50).Both("CanelaFE", -10).Both("CoxaTE", -45).Both("CanelaTE", -15)
            .R("Cabeça", -8).R("Mandíbula", -15).R("Cauda", -25);
        var brace = leap.Clone().R("Corpo", 6).Both("CoxaFE", 35).Both("CanelaFE", -25).R("Mandíbula", -5);
        yield return Build(JumpClip, 12, false, rig, (0, leap), (8, brace), (11, brace));
    }

    // ---------------------------------------------------------------- corvo

    private static (Rig, IEnumerable<AnimationClip>, CharacterProfile?) Crow()
    {
        (byte, byte, byte) black = (25, 25, 30), wing = (30, 30, 36), tip = (22, 22, 28);
        var parts = new List<PartDef>
        {
            new("Corpo", null, new Vector3(0, -0.15f, 0), [B(0, 0, 0, 0.08f, 0.08f, 0.17f, black), B(0, 0.03f, 0.08f, 0.06f, 0.05f, 0.08f, (40, 40, 48))]),
            new("Cabeça", "Corpo", new Vector3(0, -0.05f, 0.17f),
            [
                B(0, 0, 0.05f, 0.06f, 0.06f, 0.06f, (20, 20, 24)), B(0, 0.015f, 0.15f, 0.018f, 0.018f, 0.06f, (190, 160, 60)),
                B(-0.045f, -0.02f, 0.085f, 0.012f, 0.012f, 0.008f, (230, 30, 30)), B(0.045f, -0.02f, 0.085f, 0.012f, 0.012f, 0.008f, (230, 30, 30)),
            ]),
            new("Cauda", "Corpo", new Vector3(0, -0.01f, -0.17f), [B(0, 0, -0.1f, 0.07f, 0.01f, 0.1f, (20, 20, 24))], new Vector3(-10, 0, 0)),
        };
        foreach (var (side, x) in new[] { ("E", -1f), ("D", 1f) })
        {
            parts.Add(new PartDef("Asa" + side, "Corpo", new Vector3(0.07f * x, -0.03f, 0.02f), [B(0.18f * x, 0, 0, 0.18f, 0.012f, 0.09f, wing)]));
            parts.Add(new PartDef("PontaAsa" + side, "Asa" + side, new Vector3(0.36f * x, 0, 0), [B(0.14f * x, 0, -0.03f, 0.14f, 0.01f, 0.07f, tip)]));
        }
        var rig = new Rig([.. parts], "Corpo");
        var profile = new CharacterProfile
        {
            Role = CharacterRole.Inimigo, Movement = CharacterMovement.Voo, FlyHeight = 2.2f, Health = 25, AttackDamage = 8,
            WalkSpeed = 3f, RunSpeed = 6.5f, SightRange = 14, AttackRange = 0.9f, AttackCooldown = 0.9f, AttackHitFrame = 7,
            HitRadius = 0.45f, BodyHeight = 0f,
        };
        return (rig, CrowClips(rig), profile);
    }

    private static IEnumerable<AnimationClip> CrowClips(Rig rig)
    {
        Pose Wings(float a, float t) => new Pose().Both("AsaE", 0, 0, a).Both("PontaAsaE", 0, 0, t);
        // pairar: corpo levantado, batidas curtas
        yield return Build("parado", 12, true, rig, (0, Wings(45, 20).R("Corpo", 15).R("Cauda", -20)), (6, Wings(-30, -15).R("Corpo", 15).R("Cauda", -20)));
        yield return Build("andar", 16, true, rig, (0, Wings(40, 15).R("Corpo", -5).R("Cabeça", 5)), (8, Wings(-35, -15).R("Corpo", -5).R("Cabeça", 5)));
        yield return Build("correr", 10, true, rig, (0, Wings(30, 10).R("Corpo", -12)), (5, Wings(-40, -20).R("Corpo", -12)));
        // mergulho: asas para trás, bico para baixo, bica no quadro 7
        var swept = new Pose().Both("AsaE", 0, -50, 10).Both("PontaAsaE", 0, -20, 0).R("Corpo", -40).R("Cabeça", -15);
        var peck = swept.Clone().R("Corpo", -45).R("Cabeça", -35);
        yield return Build("atacar", 14, false, rig, (0, Wings(40, 15)), (4, swept), (7, peck), (10, Wings(50, 20).R("Corpo", 10)), (13, Wings(0, 0)));
        var hit = new Pose().R("Corpo", 20, 0, 35).R("AsaE", 0, 0, 60).R("AsaD", 0, 0, -10).R("Cabeça", 0, 30);
        yield return Build("ser atingido", 10, false, rig, (0, new Pose()), (3, hit), (9, new Pose()));
        // morrer: gira de barriga para cima e fecha as asas (o jogo faz o corpo cair até o chão)
        var flail = new Pose().R("Corpo", 0, 0, 60).R("AsaE", 0, 0, 70).R("AsaD", 0, 0, 20);
        var dead = new Pose().R("Corpo", 30, 0, 170).Both("AsaE", 0, 0, -20).R("Cabeça", 30);
        yield return Build("morrer", 30, false, rig, (0, new Pose()), (6, flail), (14, dead), (29, dead));
    }

    // ---------------------------------------------------------------- aranha gigante

    private static readonly float[] SpiderLegZ = [0.22f, 0.12f, 0.02f, -0.08f];
    private static readonly float[] SpiderLegSpread = [35, 12, -12, -35];

    private static (Rig, IEnumerable<AnimationClip>, CharacterProfile?) Spider()
    {
        (byte, byte, byte) shell = (45, 35, 30), leg = (40, 30, 25), red = (240, 40, 40);
        var parts = new List<PartDef>
        {
            new("Corpo", null, new Vector3(0, -0.45f, 0),
            [
                B(0, 0, 0.12f, 0.17f, 0.11f, 0.15f, shell),
                B(-0.06f, -0.06f, 0.27f, 0.025f, 0.025f, 0.01f, red), B(0.06f, -0.06f, 0.27f, 0.025f, 0.025f, 0.01f, red),
                B(-0.02f, -0.08f, 0.27f, 0.02f, 0.02f, 0.01f, red), B(0.02f, -0.08f, 0.27f, 0.02f, 0.02f, 0.01f, red),
            ]),
            new("Abdômen", "Corpo", new Vector3(0, -0.03f, -0.05f), [B(0, -0.04f, -0.3f, 0.24f, 0.18f, 0.28f, (60, 30, 25)), B(0, -0.22f, -0.3f, 0.06f, 0.01f, 0.1f, (200, 30, 30))]),
            new("Presas", "Corpo", new Vector3(0, 0.05f, 0.27f), [B(-0.05f, 0.06f, 0.02f, 0.025f, 0.07f, 0.025f, (220, 210, 190)), B(0.05f, 0.06f, 0.02f, 0.025f, 0.07f, 0.025f, (220, 210, 190))]),
        };
        for (int i = 0; i < 4; i++)
        {
            foreach (var (side, x) in new[] { ("E", -1f), ("D", 1f) })
            {
                string n = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                // fêmur sai para o lado e para cima (35°), aberto para a frente ou para trás conforme o par
                parts.Add(new PartDef("Fêmur" + n + side, "Corpo", new Vector3(0.16f * x, 0, SpiderLegZ[i]),
                    [B(0.18f * x, 0, 0, 0.18f, 0.025f, 0.025f, leg)], new Vector3(0, SpiderLegSpread[i] * -x, 35 * -x)));
                // tíbia desce até o chão
                parts.Add(new PartDef("Tíbia" + n + side, "Fêmur" + n + side, new Vector3(0.36f * x, 0, 0),
                    [B(0, 0.33f, 0, 0.022f, 0.33f, 0.022f, leg)], new Vector3(0, 0, -35 * -x)));
            }
        }
        var rig = new Rig([.. parts], "Corpo");
        var profile = new CharacterProfile
        {
            Role = CharacterRole.Inimigo, Health = 100, AttackDamage = 18, WalkSpeed = 1.2f, RunSpeed = 3.5f, SightRange = 10,
            AttackRange = 1.5f, AttackCooldown = 1.4f, AttackHitFrame = 8, HitRadius = 0.55f, BodyHeight = 0.45f, PoisonSeconds = 6,
        };
        return (rig, SpiderClips(rig), profile);
    }

    /// <summary>Movimento de uma pata: à frente/atrás (graus) e levantada (graus), nos sinais do lado dela.</summary>
    private static Pose Leg(Pose p, int i, string side, float forward, float lift)
    {
        float s = side == "E" ? 1 : -1;
        string n = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return p.R("Fêmur" + n + side, 0, forward * s, lift * s);
    }

    /// <summary>Andar em dois grupos de quatro patas alternados (1E, 2D, 3E, 4D contra os outros).</summary>
    private static Pose Gait(float amp, float lift, float y, bool passing)
    {
        var p = new Pose { Hips = At(y) };
        for (int i = 0; i < 4; i++)
        {
            bool groupA = i % 2 == 0;
            Leg(p, i, groupA ? "E" : "D", passing ? 0 : amp, 0);
            Leg(p, i, groupA ? "D" : "E", passing ? 0 : -amp, passing ? lift : 0);
        }
        return p;
    }

    private static IEnumerable<AnimationClip> SpiderClips(Rig rig)
    {
        var none = new Pose();
        yield return Build("parado", 60, true, rig, (0, none), (30, new Pose { Hips = At(-0.43f) }.R("Abdômen", 4).R("Presas", 8)));
        var stepA = Gait(12, 10, -0.45f, false);
        var passA = Gait(12, 10, -0.46f, true);
        yield return Build("andar", 24, true, rig, (0, stepA), (6, passA), (12, stepA.Mirror()), (18, passA.Mirror()));
        var runA = Gait(22, 15, -0.42f, false);
        var runPass = Gait(22, 15, -0.44f, true);
        yield return Build("correr", 12, true, rig, (0, runA), (3, runPass), (6, runA.Mirror()), (9, runPass.Mirror()));
        // ataque: empina levantando as patas da frente e dá o bote com as presas
        var rear = Leg(Leg(new Pose { Hips = At(-0.5f, -0.05f) }.R("Corpo", 20).R("Presas", -30), 0, "E", 20, 50), 0, "D", 20, 50);
        var strike = Leg(Leg(new Pose { Hips = At(-0.5f, 0.25f) }.R("Corpo", -15).R("Presas", 30), 0, "E", 35, 10), 0, "D", 35, 10);
        yield return Build("atacar", 16, false, rig, (0, none), (5, rear), (8, strike), (15, none));
        var hit = Leg(Leg(new Pose { Hips = At(-0.5f, -0.12f) }.R("Corpo", 12, 0, 6).R("Abdômen", 10), 1, "E", 0, 15), 2, "D", 0, 15);
        yield return Build("ser atingido", 10, false, rig, (0, none), (3, hit), (9, none));
        // morrer: o corpo desce e as patas se dobram para baixo dele
        var drop = new Pose { Hips = At(-0.3f) };
        var curl = new Pose { Hips = At(-0.22f) }.R("Corpo", -5);
        for (int i = 0; i < 4; i++)
        {
            Leg(drop, i, "E", 0, 20);
            Leg(drop, i, "D", 0, 20);
            Leg(curl, i, "E", 0, 30);
            Leg(curl, i, "D", 0, 30);
            // a tíbia dobra para dentro, para baixo do corpo (Z negativo na esquerda)
            string n = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            curl.R("Tíbia" + n + "E", 0, 0, -70).R("Tíbia" + n + "D", 0, 0, 70);
        }
        yield return Build("morrer", 36, false, rig, (0, none), (8, drop), (20, curl), (35, curl));

        // no ar: as oito patas abertas e levantadas, presas abertas
        var spread = new Pose { Hips = At(-0.46f) }.R("Presas", -25);
        var spread2 = new Pose { Hips = At(-0.46f) }.R("Presas", -10).R("Abdômen", 8);
        for (int i = 0; i < 4; i++)
        {
            Leg(spread, i, "E", 0, 30);
            Leg(spread, i, "D", 0, 30);
            Leg(spread2, i, "E", 0, 18);
            Leg(spread2, i, "D", 0, 18);
        }
        yield return Build(JumpClip, 12, false, rig, (0, spread), (6, spread2), (11, spread));
    }
}
