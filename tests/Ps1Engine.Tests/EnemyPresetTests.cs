using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-75 parte B: inimigos prontos (cão monstro, pessoa estranha, corvo, aranha gigante). Confere as medidas
/// (no chão, sem atravessar o chão), o sentido de cada animação, o perfil e que todos exportam para o jogo.
/// </summary>
public class EnemyPresetTests
{
    private static List<SceneObject> Make(string preset) => CharacterPresets.Create(preset, Vector3.Zero);

    private static AnimationClip Clip(List<SceneObject> objs, string name) => objs[0].Clips!.Single(c => c.Name == name);

    private static List<Vector3> All(List<SceneObject> objs, AnimationClip? clip, float frame) =>
        [.. CharacterRig.ModelSpace(objs, objs[0], clip, frame).SelectMany(x => x.Part.Mesh.Positions.Select(v => Vector3.Transform(v, x.Model)))];

    private static Vector3 Center(List<SceneObject> objs, string part, AnimationClip? clip, float frame)
    {
        var (p, m) = CharacterRig.ModelSpace(objs, objs[0], clip, frame).Single(x => x.Part.Name == part);
        return p.Mesh.Positions.Select(v => Vector3.Transform(v, m)).Aggregate(Vector3.Zero, (a, b) => a + b) / p.Mesh.Positions.Count;
    }

    public static TheoryData<string> Enemies => new() { "Cão monstro", "Pessoa estranha", "Corvo", "Aranha gigante" };

    [Theory]
    [MemberData(nameof(Enemies))]
    public void EnemyHasProfileClipsAndExports(string preset)
    {
        List<SceneObject> objs = Make(preset);
        CharacterProfile p = objs[0].Profile!;
        Assert.Equal(CharacterRole.Inimigo, p.Role);
        Assert.Empty(p.Validate());
        Assert.Equal(CharacterPresets.ClipNamesOf(preset), objs[0].Clips!.Select(c => c.Name)); // quem anda tem também o "pular"
        Assert.True(Clip(objs, "atacar").FrameCount > p.AttackHitFrame, "o golpe acontece dentro do clipe atacar");
        Assert.False(Clip(objs, "morrer").Loop);
        var problems = new List<string>();
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], problems);
        Assert.Empty(problems);
        Assert.InRange(b.Triangles, 100, 400); // baixa contagem de polígonos
    }

    [Theory]
    [InlineData("Cão monstro")]
    [InlineData("Pessoa estranha")]
    [InlineData("Aranha gigante")]
    public void GroundEnemiesStandOnTheFloorAndNeverGoThroughIt(string preset)
    {
        List<SceneObject> objs = Make(preset);
        Assert.InRange(All(objs, null, 0).Max(p => p.Y), -0.03f, 0.03f); // em repouso, apoiado no chão (Y = 0)
        foreach (AnimationClip c in objs[0].Clips!)
        {
            foreach (int f in c.KeyFrames)
            {
                Assert.True(All(objs, c, f).Max(p => p.Y) < 0.08f, $"{preset}/{c.Name} quadro {f} atravessa o chão");
            }
        }
        AnimationClip die = Clip(objs, "morrer");
        Assert.True(All(objs, die, die.FrameCount - 1).Min(p => p.Y) > -0.75f, $"{preset}: morto, fica baixo no chão");
    }

    [Fact]
    public void DogTrotsInDiagonalPairsAndLungesForwardToBite()
    {
        List<SceneObject> dog = Make("Cão monstro");
        AnimationClip walk = Clip(dog, "andar");
        float Z(string part, AnimationClip c, float f) => Center(dog, part, c, f).Z - Center(dog, part, null, 0).Z;
        Assert.True(Z("CanelaFE", walk, 0) > 0.05f && Z("CanelaTD", walk, 0) > 0.05f, "frente-esquerda e trás-direita à frente");
        Assert.True(Z("CanelaFD", walk, 0) < -0.03f && Z("CanelaTE", walk, 0) < -0.03f, "as outras duas atrás");
        AnimationClip attack = Clip(dog, "atacar");
        int hit = dog[0].Profile!.AttackHitFrame;
        Assert.True(Center(dog, "Cabeça", attack, hit).Z > Center(dog, "Cabeça", null, 0).Z + 0.25f, "o bote leva a cabeça para a frente");
        // boca aberta no bote: no espaço da cabeça, a mandíbula desce (a cabeça inteira também se inclina)
        float JawInHead(float f)
        {
            Matrix4x4 head = CharacterRig.ModelSpace(dog, dog[0], attack, f).Single(x => x.Part.Name == "Cabeça").Model;
            Matrix4x4.Invert(head, out Matrix4x4 inv);
            return Vector3.Transform(Center(dog, "Mandíbula", attack, f), inv).Y;
        }
        Assert.True(JawInHead(8) > JawInHead(0) + 0.03f, $"mandíbula aberta: {JawInHead(8)} contra {JawInHead(0)}");
    }

    [Fact]
    public void CrowFlapsItsWingsAndDivesToPeck()
    {
        List<SceneObject> crow = Make("Corvo");
        Assert.Equal(CharacterMovement.Voo, crow[0].Profile!.Movement);
        Assert.True(crow[0].Profile!.FlyHeight > 1.5f);
        AnimationClip fly = Clip(crow, "andar");
        Vector3 body = Center(crow, "Corpo", fly, 0);
        Assert.True(Center(crow, "PontaAsaE", fly, 0).Y < body.Y - 0.1f, "batida para cima: ponta da asa acima do corpo");
        Assert.True(Center(crow, "PontaAsaE", fly, 8).Y > body.Y + 0.1f, "batida para baixo");
        Assert.Equal(Center(crow, "PontaAsaE", fly, 0).Y, Center(crow, "PontaAsaD", fly, 0).Y, 3); // as duas asas juntas
        AnimationClip attack = Clip(crow, "atacar");
        int hit = crow[0].Profile!.AttackHitFrame;
        Vector3 head = Center(crow, "Cabeça", attack, hit), center = Center(crow, "Corpo", attack, hit);
        Assert.True(head.Y > center.Y + 0.05f && head.Z > center.Z, "no mergulho o bico aponta para baixo e para a frente");
    }

    [Fact]
    public void SpiderHasEightLegsAndRearsUpToAttack()
    {
        List<SceneObject> spider = Make("Aranha gigante");
        Assert.Equal(8, spider.Count(o => o.Name.StartsWith("Tíbia", StringComparison.Ordinal)));
        // patas da esquerda em −X, da direita em +X, abertas para os lados
        Assert.All(spider.Where(o => o.Name.StartsWith("Tíbia", StringComparison.Ordinal)), o =>
        {
            float x = Center(spider, o.Name, null, 0).X;
            Assert.True(o.Name.EndsWith('E') ? x < -0.3f : x > 0.3f, $"{o.Name} em X = {x}");
        });
        AnimationClip attack = Clip(spider, "atacar");
        Assert.True(Center(spider, "Tíbia1E", attack, 5).Y < Center(spider, "Tíbia1E", null, 0).Y - 0.15f, "empina levantando as patas da frente");
    }

    [Fact]
    public void StrangePersonWalksWithArmsForwardAndFallsOnItsFace()
    {
        List<SceneObject> p = Make("Pessoa estranha");
        AnimationClip walk = Clip(p, "andar");
        Assert.True(Center(p, "AntebraçoE", walk, 0).Z > 0.35f, "braços estendidos para a frente");
        AnimationClip die = Clip(p, "morrer");
        Assert.True(Center(p, "Cabeça", die, die.FrameCount - 1).Z > 0.8f, "cai para a frente");
    }
}
