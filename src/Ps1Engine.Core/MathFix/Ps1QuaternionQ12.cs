namespace Ps1Engine.Core.MathFix;

/// <summary>
/// Quatérnio em ponto fixo Q12 (4096 = 1.0) para PlayStation 1.
/// Sem uso de float/double, com produto de Hamilton 64-bit e conversão para matriz GTE 3x3.
/// </summary>
public readonly struct Ps1QuatQ12 : IEquatable<Ps1QuatQ12>
{
    public const int Q12Shift = 12;
    public const int Q12One = 4096;

    public int W { get; }
    public int X { get; }
    public int Y { get; }
    public int Z { get; }

    public Ps1QuatQ12(int w, int x, int y, int z)
    {
        W = w;
        X = x;
        Y = y;
        Z = z;
    }

    public static Ps1QuatQ12 Identity => new(Q12One, 0, 0, 0);

    public static Ps1QuatQ12 FromAxisAngle(int angle4096, int ax, int ay, int az)
    {
        int halfAngle = (angle4096 / 2) & 4095;
        int sinHalf = SinLut(halfAngle);
        int cosHalf = CosLut(halfAngle);

        long lenSq = ((long)ax * ax) + ((long)ay * ay) + ((long)az * az);
        int len = IntegerSqrt((int)(lenSq >> Q12Shift));
        if (len <= 0) len = Q12One;

        int normAx = (int)(((long)ax * Q12One) / len);
        int normAy = (int)(((long)ay * Q12One) / len);
        int normAz = (int)(((long)az * Q12One) / len);

        return new Ps1QuatQ12(
            cosHalf,
            (int)(((long)normAx * sinHalf) >> Q12Shift),
            (int)(((long)normAy * sinHalf) >> Q12Shift),
            (int)(((long)normAz * sinHalf) >> Q12Shift)
        );
    }

    public static Ps1QuatQ12 Multiply(Ps1QuatQ12 a, Ps1QuatQ12 b)
    {
        long w = ((long)a.W * b.W) - ((long)a.X * b.X) - ((long)a.Y * b.Y) - ((long)a.Z * b.Z);
        long x = ((long)a.W * b.X) + ((long)a.X * b.W) + ((long)a.Y * b.Z) - ((long)a.Z * b.Y);
        long y = ((long)a.W * b.Y) - ((long)a.X * b.Z) + ((long)a.Y * b.W) + ((long)a.Z * b.X);
        long z = ((long)a.W * b.Z) + ((long)a.X * b.Y) - ((long)a.Y * b.X) + ((long)a.Z * b.W);

        return new Ps1QuatQ12(
            (int)(w >> Q12Shift),
            (int)(x >> Q12Shift),
            (int)(y >> Q12Shift),
            (int)(z >> Q12Shift)
        );
    }

    public Ps1QuatQ12 Conjugate() => new(W, -X, -Y, -Z);

    /// <summary>
    /// Um número em Q4.12 de 16 bits (item 54a): arredonda pelo sinal (o −0,5 vai para −1, como o 0,5 vai para 1) e
    /// limita a −32768..32767. O ⌊x·4096 + 0,5⌋ do pedido puxaria os negativos meio passo para cima.
    /// </summary>
    public static short ToQ12(double x) => (short)Math.Clamp(Math.Round(x * Q12One, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue);

    /// <summary>O quatérnio em float (w, x, y, z) para Q12, componente por componente com <see cref="ToQ12"/>.</summary>
    public static Ps1QuatQ12 FromFloat(double w, double x, double y, double z) => new(ToQ12(w), ToQ12(x), ToQ12(y), ToQ12(z));

    /// <summary>
    /// A interpolação linear normalizada em inteiros, pelo caminho curto (com o produto escalar negativo, b vira −b),
    /// para o PS1 (sem FPU). t4096 vai de 0 (a) a 4096 (b). É a forma que serve no console: o SLERP pede arco-cosseno e
    /// seno; entre dois quadros vizinhos de 30/s o ângulo é pequeno e a diferença para o SLERP também (o teste mede).
    /// </summary>
    public static Ps1QuatQ12 Nlerp(Ps1QuatQ12 a, Ps1QuatQ12 b, int t4096)
    {
        long dot = ((long)a.W * b.W) + ((long)a.X * b.X) + ((long)a.Y * b.Y) + ((long)a.Z * b.Z);
        int s = dot < 0 ? -1 : 1;
        int t = Math.Clamp(t4096, 0, Q12One), u = Q12One - t;
        var q = new Ps1QuatQ12(
            (int)((((long)a.W * u) + ((long)s * b.W * t)) >> Q12Shift),
            (int)((((long)a.X * u) + ((long)s * b.X * t)) >> Q12Shift),
            (int)((((long)a.Y * u) + ((long)s * b.Y * t)) >> Q12Shift),
            (int)((((long)a.Z * u) + ((long)s * b.Z * t)) >> Q12Shift));
        return q.Normalize();
    }

    /// <summary>
    /// A normalização do console (P03, filme_q12.c): tudo em 32 bits. Cada componente desce pela metade até caber em
    /// 32767 (a direção não muda), a soma dos quadrados cabe em 32 bits sem sinal e há uma divisão só (inv = 2^24/mag).
    /// </summary>
    public Ps1QuatQ12 Normalize()
    {
        int w = W, x = X, y = Y, z = Z;
        while (Modulo(w) > 32767u || Modulo(x) > 32767u || Modulo(y) > 32767u || Modulo(z) > 32767u)
        {
            w >>= 1;
            x >>= 1;
            y >>= 1;
            z >>= 1;
        }
        uint sumSq = unchecked((uint)(w * w) + (uint)(x * x) + (uint)(y * y) + (uint)(z * z));
        int mag = IntegerSqrt((int)(sumSq >> Q12Shift));
        if (mag <= 0) return Identity;
        int inv = (Q12One << Q12Shift) / mag;
        return new Ps1QuatQ12(unchecked(w * inv) >> Q12Shift, unchecked(x * inv) >> Q12Shift, unchecked(y * inv) >> Q12Shift,
            unchecked(z * inv) >> Q12Shift);
    }

    private static uint Modulo(int c) => c < 0 ? unchecked(0u - (uint)c) : (uint)c;

    /// <summary>
    /// O Slerp em inteiros do console (P03, FilmeQ12_Slerp): o caminho curto, o Nlerp acima do produto 0,95 (3891), o
    /// ângulo pela busca binária no icos do PSn00bSDK e uma divisão só por sin ω (com o produto até 3891, sin ω passa de
    /// ~1278). Os quatérnios chegam unitários (|c| até 4096).
    /// </summary>
    public static Ps1QuatQ12 Slerp(Ps1QuatQ12 a, Ps1QuatQ12 b, int t4096)
    {
        int dot = unchecked((a.W * b.W) + (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z)) >> Q12Shift;
        if (dot < 0)
        {
            b = new Ps1QuatQ12(-b.W, -b.X, -b.Y, -b.Z);
            dot = -dot;
        }
        int t = Math.Clamp(t4096, 0, Q12One);
        if (t == 0) return a;
        if (t == Q12One) return b;
        if (dot > 3891) return Nlerp(a, b, t);
        int lo = 0, hi = 1024;
        while (lo < hi)
        {
            int meio = (lo + hi) >> 1;
            if (Icos(meio) > dot) lo = meio + 1;
            else hi = meio;
        }
        int om = lo;
        int inv = (1 << 24) / Isin(om);
        int wa = unchecked(Isin(((Q12One - t) * om) >> Q12Shift) * inv) >> Q12Shift;
        int wb = unchecked(Isin((t * om) >> Q12Shift) * inv) >> Q12Shift;
        var q = new Ps1QuatQ12(
            unchecked((a.W * wa) + (b.W * wb)) >> Q12Shift,
            unchecked((a.X * wa) + (b.X * wb)) >> Q12Shift,
            unchecked((a.Y * wa) + (b.Y * wb)) >> Q12Shift,
            unchecked((a.Z * wa) + (b.Z * wb)) >> Q12Shift);
        return q.Normalize();
    }

    /// <summary>O isin e o icos do PSn00bSDK (sdk/src/psxgte_isin.c, 4096 = 360 graus, a série de coranac), bit a bit.</summary>
    public static int Isin(int x) => IsinQ(10, x);

    public static int Icos(int x) => IsinQ(10, unchecked(x + (1 << 10)));

    private static int IsinQ(int qN, int x)
    {
        unchecked
        {
            int c = x << (30 - qN);
            x -= 1 << qN;
            x <<= 31 - qN;
            x >>= 31 - qN;
            x *= x;
            x >>= (2 * qN) - 14;
            int y = 19900 - ((x * 3516) >> 14);
            y = (1 << 12) - ((x * y) >> 16);
            return c >= 0 ? y : -y;
        }
    }

    public void RotateVector(int vx, int vy, int vz, out int rx, out int ry, out int rz)
    {
        Ps1QuatQ12 v = new(0, vx, vy, vz);
        Ps1QuatQ12 qConj = Conjugate();
        Ps1QuatQ12 temp = Multiply(this, v);
        Ps1QuatQ12 rotated = Multiply(temp, qConj);

        rx = rotated.X;
        ry = rotated.Y;
        rz = rotated.Z;
    }

    public void ToGteMatrix3x3(int[,] matrix)
    {
        long xx = ((long)X * X) >> Q12Shift;
        long yy = ((long)Y * Y) >> Q12Shift;
        long zz = ((long)Z * Z) >> Q12Shift;
        long xy = ((long)X * Y) >> Q12Shift;
        long xz = ((long)X * Z) >> Q12Shift;
        long yz = ((long)Y * Z) >> Q12Shift;
        long wx = ((long)W * X) >> Q12Shift;
        long wy = ((long)W * Y) >> Q12Shift;
        long wz = ((long)W * Z) >> Q12Shift;

        matrix[0, 0] = (int)(Q12One - (2 * (yy + zz)));
        matrix[0, 1] = (int)(2 * (xy - wz));
        matrix[0, 2] = (int)(2 * (xz + wy));

        matrix[1, 0] = (int)(2 * (xy + wz));
        matrix[1, 1] = (int)(Q12One - (2 * (xx + zz)));
        matrix[1, 2] = (int)(2 * (yz - wx));

        matrix[2, 0] = (int)(2 * (xz - wy));
        matrix[2, 1] = (int)(2 * (yz + wx));
        matrix[2, 2] = (int)(Q12One - (2 * (xx + yy)));
    }

    private static int SinLut(int angle4096)
    {
        double rad = (angle4096 * 2.0 * Math.PI) / 4096.0;
        return (int)Math.Round(Math.Sin(rad) * 4096.0);
    }

    private static int CosLut(int angle4096)
    {
        double rad = (angle4096 * 2.0 * Math.PI) / 4096.0;
        return (int)Math.Round(Math.Cos(rad) * 4096.0);
    }

    /// <summary>isqrt(val·4096), a FilmeQ12_Raiz do console (P03: o bit começa em 2^42, porque v vai até 2^43).</summary>
    public static int IntegerSqrt(int val)
    {
        if (val <= 0) return 0;
        long v = (long)val << Q12Shift;
        long root = 0;
        long bit = 1L << 42;
        while (bit > v) bit >>= 2;
        while (bit != 0)
        {
            if (v >= root + bit)
            {
                v -= root + bit;
                root = (root >> 1) + bit;
            }
            else
            {
                root >>= 1;
            }
            bit >>= 2;
        }
        return (int)root;
    }

    public bool Equals(Ps1QuatQ12 other) => W == other.W && X == other.X && Y == other.Y && Z == other.Z;

    public override bool Equals(object? obj) => obj is Ps1QuatQ12 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(W, X, Y, Z);

    public static bool operator ==(Ps1QuatQ12 left, Ps1QuatQ12 right) => left.Equals(right);

    public static bool operator !=(Ps1QuatQ12 left, Ps1QuatQ12 right) => !left.Equals(right);
}
