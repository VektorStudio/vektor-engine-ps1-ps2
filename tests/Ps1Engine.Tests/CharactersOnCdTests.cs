using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Personagens lidos do CD quando precisa: o .CHR que o Studio grava (cabeçalho, alinhamento, a ordem dos campos do
/// characters.h, a soma), a tabela do characters_data.c sem os dados, e o tamanho do espaço (quem fica sempre + o
/// maior grupo de inimigos de uma sala). A leitura no PS1 é o CHARLOADTEST do emulador.
/// </summary>
public class CharactersOnCdTests
{
    private static BakedCharacter Bake(string preset, string? name = null)
    {
        List<SceneObject> objs = CharacterPresets.Create(preset, Vector3.Zero);
        if (name != null) objs[0].Name = name;
        var problems = new List<string>();
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], problems);
        Assert.Empty(problems);
        return b;
    }

    [Fact]
    public void BlobFollowsTheCLayoutAndChecksum()
    {
        BakedCharacter dog = Bake("Cão monstro");
        var (data, parts, clips, sum) = CharacterBuilder.Blob(dog);
        Assert.Equal("PCHR"u8.ToArray(), data[..4]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4)));
        Assert.Equal(dog.Parts.Count, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6)));
        Assert.Equal(dog.Clips.Count, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8)));
        Assert.Equal((uint)data.Length, BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)));
        Assert.Equal(0, data.Length % 4);
        Assert.All(parts.Concat(clips), o => Assert.Equal(0u, o % 4)); // o PS1 lê palavras alinhadas
        // peça 0: o 1º vértice (x, y, z, 0) e o 1º triângulo (3 índices, cor, 0, normal, 0 = RenderTri de 18 bytes)
        BakedPart p0 = dog.Parts[0];
        Assert.Equal(p0.Vertices[0], BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan((int)parts[0])));
        Assert.Equal(p0.Vertices[2], BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan((int)parts[0] + 4)));
        Assert.Equal(parts[0] + p0.Vertices.Length / 3 * 8, parts[1]); // os triângulos logo depois dos vértices
        var t = p0.Triangles[1];
        int t1 = (int)parts[1] + 18;
        Assert.Equal(t.I2, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(t1 + 4)));
        Assert.Equal(t.R, data[t1 + 6]);
        Assert.Equal(t.Nz, BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(t1 + 14)));
        // clipe 0, pose 1: quatérnio e posição (CharPose de 16 bytes)
        CharPose q = dog.Clips[0].Keys[1];
        int k1 = (int)clips[0] + 16;
        Assert.Equal(q.W, BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(k1)));
        Assert.Equal(q.Tz, BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(k1 + 12)));
        uint s = 0;
        for (int i = 16; i < data.Length; i++) s += data[i];
        Assert.Equal(s, sum);
    }

    [Fact]
    public void TableHasNoDataAndThePoolFitsTheBiggestRoom()
    {
        BakedCharacter player = Bake("Humano", "Jogador") with { Profile = new CharacterProfile { Role = CharacterRole.Jogador } };
        BakedCharacter dog = Bake("Cão monstro"), crow = Bake("Corvo"), spider = Bake("Aranha gigante");
        List<BakedCharacter> chars = [player, dog, crow, spider];
        long Sec(BakedCharacter c) => (CharacterBuilder.Blob(c).Data.Length + 2047) / 2048 * 2048;
        // sala A: cão + corvo; sala B: aranha (e o corvo de novo)
        List<IReadOnlyCollection<int>> rooms = [new[] { 1, 2 }, new[] { 3, 2, 3 }];
        long pool = CharacterBuilder.PoolBytes(chars, rooms);
        Assert.Equal(Sec(player) + Math.Max(Sec(dog) + Sec(crow), Sec(spider) + Sec(crow)), pool);
        Assert.True(pool < chars.Sum(Sec)); // menos que todos juntos
        Assert.Equal(Sec(player) + new[] { Sec(dog), Sec(crow), Sec(spider) }.Max(), CharacterBuilder.PoolBytes(chars, null));

        string c = CharacterBuilder.Generate(chars, rooms);
        Assert.DoesNotContain("static const SVECTOR", c, StringComparison.Ordinal); // malha e poses foram para o CD
        Assert.Contains("\"\\\\ASSETS\\\\CHARS\\\\PERS00.CHR;1\"", c, StringComparison.Ordinal);
        Assert.Contains($", {CharacterBuilder.Blob(player).Checksum}u, 1, s_c0_parts,", c, StringComparison.Ordinal); // o jogador fica sempre
        Assert.Contains($", {CharacterBuilder.Blob(dog).Checksum}u, 0, s_c1_parts,", c, StringComparison.Ordinal);    // inimigo: lido na sala
        Assert.Contains($"uint8_t g_CharPool[{pool}]", c, StringComparison.Ordinal);
        Assert.Contains("NULL }", c, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildWritesTheFilesAndRemovesStaleOnes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "chr_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        Directory.CreateDirectory(Path.Combine(dir, "scenes"));
        try
        {
            var doc = new SceneDocument();
            doc.AddGroup(CharacterPresets.Create("Corvo", new Vector3(0, 0, 3)), "Corvo");
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "A", Scene = WorldRoomDef.DefaultScenePath(1) }] }.Save(WorldFile.PathIn(dir));
            string chrDir = Path.Combine(dir, "assets", CharacterBuilder.BlobFolder);
            Directory.CreateDirectory(chrDir);
            File.WriteAllBytes(Path.Combine(chrDir, "PERS07.CHR"), [1, 2, 3]); // de um personagem que saiu
            CharacterBuildResult r = CharacterBuilder.Build(dir);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            string f = Path.Combine(chrDir, "PERS00.CHR");
            Assert.Equal(CharacterBuilder.Blob(r.Characters[0]).Data, File.ReadAllBytes(f));
            Assert.False(File.Exists(Path.Combine(chrDir, "PERS07.CHR")));
            Assert.Contains(r.Log, l => l.Contains("Personagens no CD", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
