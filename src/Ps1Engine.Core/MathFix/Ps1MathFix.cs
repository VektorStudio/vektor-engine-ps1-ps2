namespace Ps1Engine.Core.MathFix;

/// <summary>
/// As contas do math_fix.h do PS1 (P04, runtime/include e projects/MeuJogoPS1/include), bit a bit, em inteiros: a
/// multiplicação e a divisão Q16, o 1/√x em Q12 sem divisão, a distância 3D sem raiz e o produto escalar e o vetorial
/// em Q12. O MathFixTests compara estas contas com as tabelas do autoteste MATHFIX do console.
/// </summary>
public static class Ps1MathFix
{
    /// <summary>O chute do Fix12_InvSqrt: round(2^22 / √m), m = 2^e·(1 + (k + 0,5)/16), e = 14 e depois 15.</summary>
    public static readonly ushort[] InvSqrtChute =
    [
        32268, 31332, 30474, 29682, 28949, 28268, 27632, 27038, 26481, 25956, 25462, 24994, 24552, 24132, 23733, 23354,
        22817, 22155, 21548, 20988, 20470, 19988, 19539, 19119, 18725, 18354, 18004, 17674, 17361, 17064, 16782, 16514,
    ];

    public static int Fix16Mul(int a, int b) => (int)(((long)a * b) >> 16);

    /// <summary>O Fix16_Div: o caminho de 32 bits com |a| &lt; 2^15 e o de 64 bits no resto (o mesmo resultado).</summary>
    public static int Fix16Div(int a, int b)
    {
        if (b == 0) return 0;
        if (a > -32768 && a < 32768) return (a * 65536) / b;
        return unchecked((int)(((long)a << 16) / b));
    }

    /// <summary>1/√x em Q12 (x em Q12), sem divisão: x = M·4^n, o chute pela tabela e 2 passos de Newton em Q14.</summary>
    public static short InvSqrtQ12(uint x)
    {
        if (x < 65) return 32767;
        uint m = x;
        int n = 0;
        while (m >= 1u << 16) { m >>= 2; n++; }
        while (m < 1u << 14) { m <<= 2; n--; }
        int e = m >= 1u << 15 ? 15 : 14;
        uint r = InvSqrtChute[((e & 1) << 4) | (int)((m >> (e - 4)) & 15)];
        unchecked
        {
            for (int passo = 0; passo < 2; passo++)
            {
                uint t = (r * r) >> 14;
                uint u = (m * t) >> 16;
                r = (r * (3u * 16384u - u)) >> 15;
            }
        }
        int s = 4 + n;
        uint y = s > 0 ? (r + (1u << (s - 1))) >> s : r << -s;
        return (short)(y > 32767u ? 32767u : y);
    }

    /// <summary>A distância sem raiz: o maior eixo + 11/32 do médio + 1/4 do menor (erro até ~8,7%).</summary>
    public static int Dist3Octagonal(int dx, int dy, int dz)
    {
        int a = Math.Abs(dx), b = Math.Abs(dy), c = Math.Abs(dz);
        if (a < b) (a, b) = (b, a);
        if (b < c) (b, c) = (c, b);
        if (a < b) (a, b) = (b, a);
        return a + ((11 * b) >> 5) + (c >> 2);
    }

    private static short Sat16(int v) => (short)Math.Clamp(v, short.MinValue, short.MaxValue);

    /// <summary>O Vec3Q12_Dot: cada produto desce &gt;&gt; 12 antes da soma (não estoura o int32) e satura no int16.</summary>
    public static short DotQ12(short ax, short ay, short az, short bx, short by, short bz) =>
        Sat16(((ax * bx) >> 12) + ((ay * by) >> 12) + ((az * bz) >> 12));

    /// <summary>O Vec3Q12_Cross, com a mesma regra do Dot.</summary>
    public static (short X, short Y, short Z) CrossQ12(short ax, short ay, short az, short bx, short by, short bz) =>
        (Sat16(((ay * bz) >> 12) - ((az * by) >> 12)), Sat16(((az * bx) >> 12) - ((ax * bz) >> 12)), Sat16(((ax * by) >> 12) - ((ay * bx) >> 12)));
}
