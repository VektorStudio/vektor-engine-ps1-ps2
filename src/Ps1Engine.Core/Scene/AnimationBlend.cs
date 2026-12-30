namespace Ps1Engine.Core.Scene;

/// <summary>
/// A mistura de animações por velocidade e direção (item 52d, o "blend space 2D") e a inclinação do corpo nas curvas,
/// com as mesmas contas de inteiros do PS1 (projects/MeuJogoPS1/src/character.c: <c>Blend_Weights</c> e
/// <c>Blend_LeanTarget</c>) e a conta de referência em double, para os testes conferirem uma contra a outra.
/// <para>As entradas são a velocidade do personagem no espaço dele: <c>f</c> para a frente (ou para trás, pelo valor
/// absoluto) e <c>s</c> para o lado (+ = direita). Os clipes: parado (0, 0), andar (0, andar), correr (0, correr) e,
/// se o personagem tiver, "lado esquerdo" e "lado direito" (±andar, 0).</para>
/// <list type="number">
/// <item>o tamanho da velocidade é o maior dos dois eixos, m = max(|f|, |s|) (sem raiz quadrada no PS1);</item>
/// <item>a parte de lado é a = |s| / (|f| + |s|) quando o clipe daquele lado existe (senão 0: anda de frente);</item>
/// <item>até a velocidade de andar, t = m / andar: parado 1 − t, andar t·(1 − a), lado t·a;</item>
/// <item>acima dela, u = (m − andar) / (correr − andar) (até 1): lado a, andar (1 − a)(1 − u), correr (1 − a)·u (sem
/// o clipe correr, o andar fica com tudo).</item>
/// </list>
/// O parado fica com o que sobra (os pesos somam exatamente 4096 no PS1).
/// </summary>
public static class AnimationBlend
{
    public const int One = 4096;
    public const int Parado = 0, Andar = 1, Correr = 2, LadoEsquerdo = 3, LadoDireito = 4, Count = 5;

    /// <summary>Os nomes dos clipes que o jogo procura (o do lado é opcional: sem ele, o personagem anda de frente).</summary>
    public static readonly string[] ClipNames = ["parado", "andar", "correr", "lado esquerdo", "lado direito"];

    /// <summary>A inclinação máxima nas curvas: 8 graus (91/4096 de volta).</summary>
    public const int LeanMax = 91;

    /// <summary>A conta de referência (double): os 5 pesos (somam 1).</summary>
    public static double[] Weights(double f, double s, double walk, double run, bool hasRun, bool hasLeft, bool hasRight)
    {
        var w = new double[Count];
        double af = Math.Abs(f), aS = Math.Abs(s), m = Math.Max(af, aS);
        if (m <= 0 || walk <= 0)
        {
            w[Parado] = 1;
            return w;
        }
        bool side = s > 0 ? hasRight : s < 0 && hasLeft;
        double a = side ? aS / (af + aS) : 0;
        int sideClip = s > 0 ? LadoDireito : LadoEsquerdo;
        if (m <= walk)
        {
            double t = m / walk;
            w[Andar] = t * (1 - a);
            if (side) w[sideClip] = t * a;
        }
        else
        {
            double u = run > walk ? Math.Min(1, (m - walk) / (run - walk)) : 1;
            if (side) w[sideClip] = a;
            w[Andar] = (1 - a) * (1 - u);
            w[hasRun ? Correr : Andar] += (1 - a) * u;
        }
        w[Parado] = 1 - w[Andar] - w[Correr] - w[LadoEsquerdo] - w[LadoDireito];
        return w;
    }

    /// <summary>As mesmas contas em inteiros (Q12), como o character.c: f, s, andar e correr na mesma unidade (o jogo usa
    /// unidades do mundo por segundo). Os pesos somam 4096.</summary>
    public static int[] WeightsQ12(int f, int s, int walk, int run, bool hasRun, bool hasLeft, bool hasRight)
    {
        var w = new int[Count];
        int af = Math.Abs(f), aS = Math.Abs(s), m = Math.Max(af, aS);
        if (m <= 0 || walk <= 0)
        {
            w[Parado] = One;
            return w;
        }
        bool side = s > 0 ? hasRight : s < 0 && hasLeft;
        int a = side ? (int)((long)aS * One / (af + aS)) : 0;
        int sideClip = s > 0 ? LadoDireito : LadoEsquerdo;
        if (m <= walk)
        {
            int t = (int)((long)m * One / walk);
            w[Andar] = (t * (One - a)) >> 12;
            if (side) w[sideClip] = (t * a) >> 12;
        }
        else
        {
            int u = run > walk ? (int)Math.Min(One, (long)(m - walk) * One / (run - walk)) : One;
            if (side) w[sideClip] = a;
            w[Andar] = ((One - a) * (One - u)) >> 12;
            w[hasRun ? Correr : Andar] += ((One - a) * u) >> 12;
        }
        w[Parado] = One - w[Andar] - w[Correr] - w[LadoEsquerdo] - w[LadoDireito];
        return w;
    }

    /// <summary>
    /// A inclinação que o corpo quer nas curvas (referência em double, em 1/4096 de volta): o ângulo da curva feita na
    /// velocidade v (m/s) girando ω (rad/s), tan θ = v·ω/g, pela aproximação θ ≈ v·ω/g dos ângulos pequenos; até
    /// <see cref="LeanMax"/>. + = para a direita (o giro positivo do PS1 vira para a direita).
    /// </summary>
    public static double LeanTarget(double speedMetersPerSecond, double turnRadiansPerSecond)
    {
        double units = speedMetersPerSecond * turnRadiansPerSecond / 9.8 * One / (2 * Math.PI);
        return Math.Clamp(units, -LeanMax, LeanMax);
    }

    /// <summary>A mesma conta do PS1: a velocidade em fix16 (65536 = 1 m/s) e o giro em 1/4096 de volta por segundo.
    /// θ = v·ω/g com ω em 1/4096 de volta: o 2π some (θ em 1/4096 de volta = v·ω_u/g).</summary>
    public static int LeanTargetQ12(int speedFix16, int turnUnitsPerSecond)
    {
        long units = ((long)(speedFix16 >> 8) * turnUnitsPerSecond) / 2509; // 9,8 m/s² × 256
        return (int)Math.Clamp(units, -LeanMax, LeanMax);
    }

    /// <summary>Um quadro de vídeo da inclinação (PS1): anda 1/8 do que falta, pelo menos 1 (chega a 0 exato).</summary>
    public static int LeanStep(int lean, int target)
    {
        int d = target - lean;
        if (d == 0) return lean;
        int step = d / 8;
        if (step == 0) step = d > 0 ? 1 : -1;
        return lean + step;
    }
}
