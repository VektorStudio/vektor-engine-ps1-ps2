using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 52d (2.5): a mistura de animações por velocidade e direção e a inclinação nas curvas do PS1. As contas de
/// inteiros (Q12/Q14, as mesmas do character.c) conferidas contra a conta em double, com as poses de verdade do Soldado.
/// </summary>
public class AnimationBlendTests
{
    private const int Walk = 1434, Run = 4096; // 1,4 e 4 m/s em unidades do mundo por segundo (1 m = 1024)

    [Fact]
    public void BlendSpaceWeightsInQ12MatchTheDoubleMathAndAlwaysSum4096()
    {
        int worst = 0;
        foreach (bool hasRun in new[] { true, false })
        foreach (bool hasSides in new[] { true, false })
        {
            for (int f = -Run - 300; f <= Run + 300; f += 97)
            for (int s = -Run - 300; s <= Run + 300; s += 131)
            {
                int[] q = AnimationBlend.WeightsQ12(f, s, Walk, Run, hasRun, hasSides, hasSides);
                double[] d = AnimationBlend.Weights(f, s, Walk, Run, hasRun, hasSides, hasSides);
                Assert.Equal(AnimationBlend.One, q.Sum());
                Assert.All(q, w => Assert.InRange(w, 0, AnimationBlend.One));
                for (int k = 0; k < AnimationBlend.Count; k++) worst = Math.Max(worst, Math.Abs(q[k] - (int)Math.Round(d[k] * 4096)));
                if (!hasRun) Assert.Equal(0, q[AnimationBlend.Correr]);
                if (!hasSides) Assert.Equal(0, q[AnimationBlend.LadoEsquerdo] + q[AnimationBlend.LadoDireito]);
            }
        }
        Assert.True(worst <= 3, $"a maior diferença do Q12 para o double foi {worst}/4096");
    }

    [Fact]
    public void BlendSpaceCornersAreThePureClips()
    {
        int[] W(int f, int s) => AnimationBlend.WeightsQ12(f, s, Walk, Run, true, true, true);
        Assert.Equal(4096, W(0, 0)[AnimationBlend.Parado]);
        Assert.Equal(4096, W(Walk, 0)[AnimationBlend.Andar]);
        Assert.Equal(4096, W(-Walk, 0)[AnimationBlend.Andar]); // de costas: o andar (o jogo não tem clipe de costas)
        Assert.Equal(4096, W(Run, 0)[AnimationBlend.Correr]);
        Assert.Equal(4096, W(0, Walk)[AnimationBlend.LadoDireito]);
        Assert.Equal(4096, W(0, -Walk)[AnimationBlend.LadoEsquerdo]);
        // metade da velocidade de andar: meio parado, meio andar
        Assert.InRange(W(Walk / 2, 0)[AnimationBlend.Andar], 2046, 2048);
        // na diagonal (frente e lado iguais), andar e lado meio a meio
        int[] diag = W(Walk, Walk);
        Assert.Equal(2048, diag[AnimationBlend.Andar]);
        Assert.Equal(2048, diag[AnimationBlend.LadoDireito]);
        // sem o clipe do lado, anda de frente (o comportamento de antes)
        Assert.Equal(4096, AnimationBlend.WeightsQ12(0, Walk, Walk, Run, true, false, false)[AnimationBlend.Andar]);
    }

    /// <summary>A conta em double de uma mistura: quatérnios virados para a 1ª, somados pelos pesos e normalizados.</summary>
    private static (double[] M, double[] T) BlendDouble(IReadOnlyList<PoseQ> poses, IReadOnlyList<int> weights)
    {
        double w = 0, x = 0, y = 0, z = 0, tx = 0, ty = 0, tz = 0;
        PoseQ b = poses[0];
        for (int i = 0; i < poses.Count; i++)
        {
            PoseQ p = poses[i];
            double k = weights[i] / 4096.0, sg = (long)b.W * p.W + (long)b.X * p.X + (long)b.Y * p.Y + (long)b.Z * p.Z < 0 ? -1 : 1;
            double n = Math.Sqrt((double)p.W * p.W + (double)p.X * p.X + (double)p.Y * p.Y + (double)p.Z * p.Z);
            w += sg * k * p.W / n;
            x += sg * k * p.X / n;
            y += sg * k * p.Y / n;
            z += sg * k * p.Z / n;
            tx += k * p.Tx;
            ty += k * p.Ty;
            tz += k * p.Tz;
        }
        double l = Math.Sqrt(w * w + x * x + y * y + z * z);
        (w, x, y, z) = (w / l, x / l, y / l, z / l);
        double[] m =
        [
            1 - 2 * (y * y + z * z), 2 * (x * y - w * z), 2 * (x * z + w * y),
            2 * (x * y + w * z), 1 - 2 * (x * x + z * z), 2 * (y * z - w * x),
            2 * (x * z - w * y), 2 * (y * z + w * x), 1 - 2 * (x * x + y * y),
        ];
        return (m, [tx, ty, tz]);
    }

    [Fact]
    public void BlendedPoseOfTheSoldierMatchesTheDoubleMath()
    {
        // parado, andar e correr do Soldado, cada peça em vários quadros e pesos: a matriz que o PS1 monta fica a poucos
        // 1/4096 da conta em double (o caminho curto e a normalização incluídos)
        List<SceneObject> objs = CharacterPresets.Create("Soldado", Vector3.Zero);
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], []);
        int parts = b.Parts.Count;
        BakedClip Clip(string n) => b.Clips.Single(c => c.Name == n);
        BakedClip idle = Clip("parado"), walk = Clip("andar"), run = Clip("correr");
        int[][] weightSets = [[4096, 0, 0], [2048, 2048, 0], [1024, 2048, 1024], [0, 1000, 3096], [300, 3000, 796], [0, 0, 4096]];
        int worstRot = 0, worstPos = 0, checks = 0;
        for (int key = 0; key < 8; key++)
        {
            for (int p = 0; p < parts; p++)
            {
                PoseQ[] poses =
                [
                    CharPoseCodec.Lerp(idle.Keys[(key % CharPoseCodec.KeyCount(idle.Frames, idle.Step)) * parts + p]),
                    CharPoseCodec.Lerp(walk.Keys[(key % CharPoseCodec.KeyCount(walk.Frames, walk.Step)) * parts + p]),
                    CharPoseCodec.Lerp(run.Keys[(key % CharPoseCodec.KeyCount(run.Frames, run.Step)) * parts + p]),
                ];
                foreach (int[] ws in weightSets)
                {
                    GteMatrix g = CharPoseCodec.ToGte(CharPoseCodec.Blend(poses, ws));
                    var (m, t) = BlendDouble(poses, ws);
                    for (int i = 0; i < 9; i++) worstRot = Math.Max(worstRot, (int)Math.Abs(Math.Round(m[i] * 4096) - g.M[i]));
                    for (int i = 0; i < 3; i++) worstPos = Math.Max(worstPos, (int)Math.Abs(Math.Round(t[i]) - g.T[i]));
                    checks++;
                }
            }
        }
        Assert.True(checks > 100);
        Assert.True(worstRot <= 8, $"rotação: {worstRot}/4096");
        Assert.True(worstPos <= 2, $"posição: {worstPos} unidades");
    }

    [Fact]
    public void TwoPoseBlendIsBitForBitTheKeyInterpolation()
    {
        // a mistura de 2 poses é a mesma conta da interpolação entre dois quadros do clipe (o autoteste do PS1 confere isso
        // com o Character_PoseAt)
        List<SceneObject> objs = CharacterPresets.Create("Soldado", Vector3.Zero);
        BakedCharacter b = CharacterBuilder.Bake(objs, objs[0], []);
        BakedClip walk = b.Clips.Single(c => c.Name == "andar");
        int parts = b.Parts.Count;
        for (int p = 0; p < parts; p++)
        {
            CharPose a = walk.Keys[2 * parts + p], c = walk.Keys[3 * parts + p];
            foreach (int f in new[] { 0, 1, 777, 2048, 4095 })
            {
                GteMatrix lerp = CharPoseCodec.ToGte(a, c, f);
                GteMatrix blend = CharPoseCodec.ToGte(CharPoseCodec.Blend([CharPoseCodec.Lerp(a), CharPoseCodec.Lerp(c)], [4096 - f, f]));
                Assert.Equal(lerp.M, blend.M);
                Assert.Equal(lerp.T, blend.T);
            }
        }
    }

    [Fact]
    public void LeanInQ12MatchesTheDoubleMathAndReturnsExactlyToZero()
    {
        int worst = 0;
        for (int v = 0; v <= 4 * 65536; v += 4096)
        {
            for (int turn = -1200; turn <= 1200; turn += 40)
            {
                int q = AnimationBlend.LeanTargetQ12(v, turn);
                double d = AnimationBlend.LeanTarget(v / 65536.0, turn * 2 * Math.PI / 4096);
                worst = Math.Max(worst, Math.Abs(q - (int)Math.Round(d)));
                Assert.InRange(q, -AnimationBlend.LeanMax, AnimationBlend.LeanMax);
                Assert.True(q == 0 || Math.Sign(q) == Math.Sign(turn), "inclina para o lado da curva");
            }
        }
        Assert.True(worst <= 1, $"inclinação: {worst}/4096");
        // correndo e girando: chega ao máximo; parou de girar: volta a 0 exato em poucos quadros
        int lean = 0, target = AnimationBlend.LeanTargetQ12(4 * 65536, 960);
        for (int i = 0; i < 60; i++) lean = AnimationBlend.LeanStep(lean, target);
        Assert.Equal(AnimationBlend.LeanMax, lean);
        int frames = 0;
        while (lean != 0 && frames < 200)
        {
            lean = AnimationBlend.LeanStep(lean, 0);
            frames++;
        }
        Assert.Equal(0, lean);
        Assert.True(frames < 60, $"{frames} quadros para voltar");
    }
}
