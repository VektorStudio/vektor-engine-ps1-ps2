using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// F7 (29/11): os sons nos quadros da animação. O texto do Studio ("clipe quadro SOM [tom]", o clipe pode ter espaço), a
/// conferência do perfil, a ida e a volta pelo arquivo do personagem e o fim do CharClip em C (o quadro na pose guardada).
/// </summary>
public sealed class ClipSoundTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("clipsom_").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void TheStudioTextGoesAndComesBack()
    {
        List<ClipSound>? l = ClipSound.Ler("andar 4 passo\nser atingido 3 GRITO -50\n\n  atacar 9 GOLPE  ", out string erro);
        Assert.NotNull(l);
        Assert.Equal("", erro);
        Assert.Equal([new ClipSound("andar", 4, "PASSO"), new ClipSound("ser atingido", 3, "GRITO", -50), new ClipSound("atacar", 9, "GOLPE")], l);
        Assert.Equal(l, ClipSound.Ler(ClipSound.Texto(l), out _));
        Assert.Null(ClipSound.Ler("andar PASSO", out erro));
        Assert.Contains("clipe quadro SOM", erro);
    }

    [Fact]
    public void TheProfileRefusesWhatTheConsoleCannotPlay()
    {
        Assert.Empty(new CharacterProfile { ClipSounds = [new ClipSound("andar", 4, "PASSO", 200)] }.Validate());
        Assert.NotEmpty(new CharacterProfile { ClipSounds = [new ClipSound("andar", 4, "PASSO", 300)] }.Validate());
        Assert.NotEmpty(new CharacterProfile { ClipSounds = [new ClipSound("andar", 4, "passo")] }.Validate());
        Assert.NotEmpty(new CharacterProfile { ClipSounds = [.. Enumerable.Range(0, 5).Select(i => new ClipSound("andar", i, "PASSO"))] }.Validate());
    }

    [Fact]
    public void TheSoundsSurviveTheCharacterFile()
    {
        var root = new SceneObject { Name = "Heroi", Mesh = Primitives.Cube(1), Profile = new CharacterProfile { ClipSounds = [new ClipSound("atacar", 9, "GOLPE", -100)] } };
        string arq = Path.Combine(_dir, "heroi.ps1scene.json");
        SceneFile.SaveObjects([root], arq);
        Assert.Equal(root.Profile.ClipSounds, SceneFile.Load(arq).Single().Profile?.ClipSounds);
    }

    [Fact]
    public void TheTableHasEachSoundInTheKeptPoseInClipOrder()
    {
        var p = new CharacterProfile { ClipSounds = [new ClipSound("atacar", 9, "GOLPE", -100), new ClipSound("andar", 4, "PASSO"), new ClipSound("pular", 1, "X")] };
        var ch = new BakedCharacter("Heroi", [], [new BakedClip("andar", 20, true, []) { Step = 1 }, new BakedClip("atacar", 20, false, []) { Step = 2 }]) { Profile = p };
        var semSons = new BakedCharacter("Outro", [], [new BakedClip("andar", 20, true, [])]);
        string t = CharacterBuilder.ClipSoundsTable([semSons, ch]);
        Assert.Contains("const CharClipSom g_CharClipSons[2] = {\n    { &s_c1_clips[0], 4, 0, \"PASSO\" },\n    { &s_c1_clips[1], 4, -100, \"GOLPE\" },\n};", t);
        Assert.Contains("const uint32_t g_CharClipSonsCount = 2;", t);
        Assert.Equal("", CharacterBuilder.ClipSoundsTable([semSons])); // sem sons: a tabela vazia da engine
    }
}
