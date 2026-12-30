using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Capítulo 5 do viewport: clipes (chaves e interpolação), personagens prontos (proporções, frente para +Z, pés no
/// chão, sentido de cada animação) e a exportação para o jogo (poses por quadro em matrizes da GTE e o C gerado).
/// </summary>
public class CharacterAnimationTests
{
    private static List<SceneObject> Soldier() => CharacterPresets.Create("Soldado", Vector3.Zero);

    private static AnimationClip Clip(List<SceneObject> objs, string name) => objs[0].Clips!.Single(c => c.Name == name);

    /// <summary>Vértices de uma peça no espaço do personagem, no quadro do clipe.</summary>
    private static List<Vector3> PartPoints(List<SceneObject> objs, string part, AnimationClip? clip, float frame)
    {
        var (p, m) = CharacterRig.ModelSpace(objs, objs[0], clip, frame).Single(x => x.Part.Name == part);
        return [.. p.Mesh.Positions.Select(v => Vector3.Transform(v, m))];
    }

    private static Vector3 Center(List<Vector3> pts) => pts.Aggregate(Vector3.Zero, (a, b) => a + b) / pts.Count;

    [Fact]
    public void SampleInterpolatesRotationAndPositionAndLoops()
    {
        var clip = new AnimationClip("t", 20, true, new Dictionary<string, IReadOnlyList<Keyframe>>
        {
            ["P"] = [new Keyframe(0, Vector3.Zero, Vector3.Zero), new Keyframe(10, new Vector3(0, 0, 2), new Vector3(90, 0, 0))],
        });
        var (pos, rot) = clip.Sample("P", 5)!.Value;
        Assert.Equal(new Vector3(0, 0, 1), pos);
        Assert.Equal(45f, SceneDocument.EulerXyzDegrees(Matrix4x4.CreateFromQuaternion(rot)).X, 2);
        // em laço, depois da última chave volta para a primeira (quadro 15 = meio do caminho de 10 até 20≡0)
        var (p15, r15) = clip.Sample("P", 15)!.Value;
        Assert.Equal(new Vector3(0, 0, 1), p15);
        Assert.Equal(45f, SceneDocument.EulerXyzDegrees(Matrix4x4.CreateFromQuaternion(r15)).X, 2);
        Assert.Null(clip.Sample("outra", 3));
        // sem laço: depois da última chave fica nela
        var once = clip.With(loop: false);
        Assert.Equal(new Vector3(0, 0, 2), once.Sample("P", 19)!.Value.Position);
    }

    [Fact]
    public void KeysAreReplacedRemovedAndTruncated()
    {
        var clip = new AnimationClip("t", 30, true);
        clip = clip.WithKey("A", new Keyframe(5, Vector3.One, Vector3.Zero)).WithKey("A", new Keyframe(5, Vector3.Zero, Vector3.UnitX));
        Assert.Single(clip.Tracks["A"]);
        Assert.Equal(Vector3.UnitX, clip.Tracks["A"][0].RotationDegrees);
        clip = clip.WithKey("A", new Keyframe(20, Vector3.Zero, Vector3.Zero));
        Assert.Equal([5, 20], clip.KeyFrames);
        Assert.Null(clip.WithoutKey("A", 7));
        Assert.Equal([20], clip.WithoutKey("A", 5)!.KeyFrames);
        Assert.Equal([5], clip.With(frameCount: 10).KeyFrames);
        Assert.Throws<ArgumentOutOfRangeException>(() => clip.WithKey("A", new Keyframe(30, Vector3.Zero, Vector3.Zero)));
    }

    [Fact]
    public void SoldierStandsOnTheFloorFacingPlusZWithAllClips()
    {
        List<SceneObject> objs = Soldier();
        Assert.Equal(13, objs.Count); // raiz + 12 peças
        Assert.Empty(objs[0].Mesh.Triangles);
        Assert.Equal(CharacterPresets.ClipNames, objs[0].Clips!.Select(c => c.Name));
        var all = CharacterRig.ModelSpace(objs, objs[0], null, 0)
            .SelectMany(x => x.Part.Mesh.Positions.Select(v => Vector3.Transform(v, x.Model))).ToList();
        Assert.Equal(0f, all.Max(p => p.Y), 3);                // sola no chão (Y para baixo)
        Assert.InRange(-all.Min(p => p.Y), 1.6f, 1.85f);        // 1,6 a 1,85 m de altura
        Assert.True(PartPoints(objs, "Cabeça", null, 0).Max(p => p.Z) > 0.11f, "os olhos ficam na frente (+Z)");
        Assert.True(Center(PartPoints(objs, "BraçoE", null, 0)).X < 0, "o braço esquerdo fica em −X");
        foreach (AnimationClip c in objs[0].Clips!)
        {
            Assert.All(objs.Skip(1), p => Assert.True(c.Tracks.ContainsKey(p.Name), $"{c.Name}: sem trilha para {p.Name}"));
        }
        Assert.Equal(204, objs.Sum(o => o.Mesh.Triangles.Count));
        Assert.Equal(12 * 16, CharacterPresets.Create("Humano", Vector3.Zero).Sum(o => o.Mesh.Triangles.Count));
    }

    [Fact]
    public void WalkSwingsTheLegsForwardAndBackAlternately()
    {
        List<SceneObject> objs = Soldier();
        AnimationClip walk = Clip(objs, "andar");
        float LeftFoot(float f) => Center(PartPoints(objs, "CanelaE", walk, f)).Z;
        float RightFoot(float f) => Center(PartPoints(objs, "CanelaD", walk, f)).Z;
        Assert.True(LeftFoot(0) > 0.1f && RightFoot(0) < -0.05f, "quadro 0: esquerda na frente, direita atrás");
        Assert.True(RightFoot(16) > 0.1f && LeftFoot(16) < -0.05f, "quadro 16: o contrário");
        Assert.Equal(LeftFoot(0), LeftFoot(32), 4); // laço
        // braço oposto à perna
        Assert.True(Center(PartPoints(objs, "AntebraçoD", walk, 0)).Z > Center(PartPoints(objs, "AntebraçoE", walk, 0)).Z);
    }

    [Fact]
    public void AimPointsTheGunForwardAndDyingEndsLyingOnTheFloor()
    {
        List<SceneObject> objs = Soldier();
        List<Vector3> gun = PartPoints(objs, "Arma", Clip(objs, "mirar"), 0);
        Assert.True(gun.Max(p => p.Z) > 0.6f, "na mira, a arma fica à frente do corpo");
        Assert.InRange(Center(gun).Y, -1.55f, -1.2f); // na altura do ombro
        AnimationClip die = Clip(objs, "morrer");
        Assert.False(die.Loop);
        var all = CharacterRig.ModelSpace(objs, objs[0], die, die.FrameCount - 1)
            .SelectMany(x => x.Part.Mesh.Positions.Select(v => Vector3.Transform(v, x.Model))).ToList();
        Assert.True(all.Min(p => p.Y) > -0.6f, "deitado: nada acima de 0,6 m");
        Assert.True(all.Max(p => p.Y) < 0.05f, "nada atravessa o chão");
        Assert.True(Center(PartPoints(objs, "Cabeça", die, die.FrameCount - 1)).Z < -0.5f, "caiu de costas (cabeça atrás)");
    }

    [Fact]
    public void CompactPosesRebuildTheMatricesOnThePs1Math()
    {
        // DT-77: cada pose guardada (15/s) volta do quatérnio Q14 com até 2/4096 de diferença, e o quadro do meio, que o
        // PS1 interpola entre duas poses, fica perto do quadro original de 30/s que não foi guardado
        List<SceneObject> objs = Soldier();
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], []);
        int parts = b.Parts.Count, worstKept = 0, worstMid = 0, worstPos = 0;
        foreach (BakedClip c in b.Clips)
        {
            int keys = CharPoseCodec.KeyCount(c.Frames, c.Step);
            Assert.Equal(keys * parts, c.Keys.Length);
            for (int k = 0; k < keys; k++)
            {
                for (int p = 0; p < parts; p++)
                {
                    CharPose q = c.Keys[k * parts + p];
                    GteMatrix original = c.Poses[CharPoseCodec.KeyFrame(k, c.Frames, c.Step) * parts + p];
                    var (rot, pos) = CharPoseCodec.Difference(CharPoseCodec.ToGte(q), original);
                    worstKept = Math.Max(worstKept, rot);
                    worstPos = Math.Max(worstPos, pos);
                    int mid = 2 * k + 1;
                    if (c.Step == 2 && k + 1 < keys && mid < c.Frames)
                    {
                        var (r2, p2) = CharPoseCodec.Difference(CharPoseCodec.ToGte(q, c.Keys[(k + 1) * parts + p], 2048), c.Poses[mid * parts + p]);
                        worstMid = Math.Max(worstMid, r2);
                        worstPos = Math.Max(worstPos, p2);
                    }
                }
            }
        }
        Assert.InRange(worstKept, 0, 2);
        Assert.True(worstMid <= CharPoseCodec.MaxMidError, $"meio: {worstMid}/4096"); // os de 15/s: a interpolação fica perto do original
        Assert.Contains(b.Clips, c => c.Step == 2); // a maioria dos clipes cabe em 15/s
        Assert.InRange(worstPos, 0, 24);
        // o espaço: 16 bytes por peça por pose (15/s) contra 32 por quadro (30/s)
        int before = b.Clips.Sum(c => c.Poses.Length) * 32, after = b.Clips.Sum(c => c.Keys.Length) * 16;
        Assert.True(after * 3 < before, $"{after} x {before}");
        // o quatérnio segue o sinal da pose anterior (a interpolação vai pelo caminho curto)
        foreach (BakedClip c in b.Clips)
        {
            for (int k = 1; k < CharPoseCodec.KeyCount(c.Frames, c.Step); k++)
            {
                for (int p = 0; p < parts; p++)
                {
                    CharPose a = c.Keys[(k - 1) * parts + p], q = c.Keys[k * parts + p];
                    Assert.True(a.W * q.W + a.X * q.X + a.Y * q.Y + a.Z * q.Z >= 0);
                }
            }
        }
    }

    [Fact]
    public void BakedPosesMatchTheEditorWithinOneUnit()
    {
        List<SceneObject> objs = Soldier();
        var problems = new List<string>();
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], problems);
        Assert.Empty(problems);
        Assert.Equal(12, b.Parts.Count);
        Assert.Equal(204, b.Triangles);
        BakedClip run = b.Clips.Single(c => c.Name == "correr");
        Assert.Equal(20 * 12, run.Poses.Length);
        var model = CharacterRig.ModelSpace(objs, objs[0], Clip(objs, "correr"), 7);
        for (int k = 0; k < b.Parts.Count; k++)
        {
            GteMatrix g = run.Poses[7 * b.Parts.Count + k];
            Matrix4x4 m = model.Single(x => x.Part.Name == b.Parts[k].Name).Model;
            for (int i = 0; i < b.Parts[k].Vertices.Length; i += 3)
            {
                var v = new Vector3(b.Parts[k].Vertices[i], b.Parts[k].Vertices[i + 1], b.Parts[k].Vertices[i + 2]);
                // GTE: M·v + T (vetor-coluna, Q12)
                var gte = new Vector3(
                    (g.M[0] * v.X + g.M[1] * v.Y + g.M[2] * v.Z) / 4096f + g.T[0],
                    (g.M[3] * v.X + g.M[4] * v.Y + g.M[5] * v.Z) / 4096f + g.T[1],
                    (g.M[6] * v.X + g.M[7] * v.Y + g.M[8] * v.Z) / 4096f + g.T[2]);
                Vector3 expected = Vector3.Transform(v / 1024f, m) * 1024f;
                Assert.True(Vector3.Distance(gte, expected) < 2.5f, $"{b.Parts[k].Name}: {gte} != {expected}");
            }
        }
        // normais em Q12, para fora
        Assert.All(b.Parts.SelectMany(p => p.Triangles), t => Assert.InRange(t.Nx * t.Nx + t.Ny * t.Ny + t.Nz * t.Nz, 4090 * 4090, 4100 * 4100));
    }

    [Fact]
    public void BuildWritesTheCAndProtectsHandWrittenFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), "chars_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        try
        {
            CharacterBuildResult empty = CharacterBuilder.Build(dir);
            Assert.True(empty.Ok);
            string data = File.ReadAllText(Path.Combine(dir, "src", "characters_data.c"));
            Assert.Contains("g_CharacterCount = 0", data);
            List<SceneObject> objs = Soldier();
            objs[0].Name = "Jogador";
            string path = CharacterBuilder.Save(dir, objs, objs[0]);
            Assert.EndsWith(Path.Combine("characters", "jogador.ps1char.json"), path);
            var (root, loaded) = CharacterBuilder.Load(path);
            Assert.Equal("Jogador", root.Name);
            Assert.Equal(CharacterPresets.ClipNames.Length, root.Clips!.Count);
            Assert.Equal(Clip(objs, "andar").Tracks["CoxaE"], root.Clips.Single(c => c.Name == "andar").Tracks["CoxaE"]);
            CharacterBuildResult r = CharacterBuilder.Build(dir);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            data = File.ReadAllText(Path.Combine(dir, "src", "characters_data.c"));
            Assert.Contains("g_CharacterCount = 1", data);
            Assert.Contains($"\"Jogador\", 12, {CharacterPresets.ClipNames.Length},", data);
            Assert.Contains("\"ser atingido\", 7, 0, 15,", data); // 14 quadros a 30/s = 7 poses a 15/s
            Assert.DoesNotContain("/*.ps1char", data); // "/*" dentro de comentário quebra o -Werror do jogo
            // arquivo escrito à mão (sem o marcador) não é sobrescrito
            File.WriteAllText(Path.Combine(dir, "src", "characters_data.c"), "/* meu */");
            Assert.False(CharacterBuilder.Build(dir).Ok);
            Assert.Equal("/* meu */", File.ReadAllText(Path.Combine(dir, "src", "characters_data.c")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void RenamingAPartRenamesItsTracksAndClipsAreUndoable()
    {
        var doc = new SceneDocument();
        List<SceneObject> objs = doc.AddGroup(Soldier(), "Adicionar");
        SceneObject root = objs[0];
        SceneObject arm = objs.Single(o => o.Name == "BraçoD");
        doc.Rename(arm.Id, "BraçoDireito");
        Assert.All(doc.Find(root.Id)!.Clips!, c =>
        {
            Assert.True(c.Tracks.ContainsKey("BraçoDireito"));
            Assert.False(c.Tracks.ContainsKey("BraçoD"));
        });
        IReadOnlyList<AnimationClip> before = doc.Find(root.Id)!.Clips!;
        doc.SetClips(root.Id, [.. before.Take(2)], "Apagar clipes");
        Assert.Equal(2, doc.Find(root.Id)!.Clips!.Count);
        Assert.Equal("Apagar clipes", doc.Undo());
        Assert.Equal(CharacterPresets.ClipNames.Length, doc.Find(root.Id)!.Clips!.Count);
        // pose: aplicar o quadro põe as peças onde a trilha manda
        SceneObject root2 = doc.Find(root.Id)!;
        CharacterRig.ApplyPose(doc, root2, root2.Clips!.Single(c => c.Name == "mirar"), 0);
        Assert.Equal(90f, doc.Objects.Single(o => o.Name == "BraçoDireito").RotationDegrees.X, 2);
    }

    [Fact]
    public void SceneFileKeepsTheClips()
    {
        var doc = new SceneDocument();
        doc.AddGroup(Soldier(), "Adicionar");
        string path = Path.Combine(Path.GetTempPath(), "cena_" + Guid.NewGuid().ToString("N") + SceneFile.Extension);
        try
        {
            SceneFile.Save(doc, path);
            List<SceneObject> loaded = SceneFile.Load(path);
            SceneObject root = loaded.Single(o => o.Clips != null);
            Assert.Equal(CharacterPresets.ClipNames.Length, root.Clips!.Count);
            AnimationClip die = root.Clips.Single(c => c.Name == "morrer");
            Assert.False(die.Loop);
            Assert.Equal(45, die.FrameCount);
            Assert.Equal([0, 8, 22, 34, 44], die.KeyFrames);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
