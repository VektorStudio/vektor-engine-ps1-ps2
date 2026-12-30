using Ps1Engine.Core.CdRom;
using Ps1Engine.Core.Controllers;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.Silicon;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-31: valores esperados calculados de forma INDEPENDENTE (ponto flutuante, geometria, aritmética do CD),
/// em vez de números copiados da própria implementação.
/// </summary>
public class ReferenceMathTests
{
    /// <summary>Matriz de rotação de Rodrigues em double (ângulo em unidades de 4096 = 360°).</summary>
    private static double[,] Rotation(double angle4096, double ax, double ay, double az)
    {
        double len = Math.Sqrt(ax * ax + ay * ay + az * az);
        ax /= len; ay /= len; az /= len;
        double t = angle4096 / 4096.0 * 2 * Math.PI, c = Math.Cos(t), s = Math.Sin(t), k = 1 - c;
        return new[,]
        {
            { c + ax * ax * k, ax * ay * k - az * s, ax * az * k + ay * s },
            { ay * ax * k + az * s, c + ay * ay * k, ay * az * k - ax * s },
            { az * ax * k - ay * s, az * ay * k + ax * s, c + az * az * k },
        };
    }

    [Theory]
    [InlineData(1024, 0, 4096, 0)]      // 90° em Y
    [InlineData(512, 4096, 0, 0)]       // 45° em X
    [InlineData(2048, 0, 0, 4096)]      // 180° em Z
    [InlineData(700, 4096, 4096, 0)]    // eixo diagonal
    [InlineData(3000, 1000, -2000, 3000)]
    public void QuaternionMatrixMatchesRodriguesRotation(int angle, int ax, int ay, int az)
    {
        var q = Ps1QuatQ12.FromAxisAngle(angle, ax, ay, az);
        int[,] m = new int[3, 3];
        q.ToGteMatrix3x3(m);
        double[,] r = Rotation(angle, ax, ay, az);
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                // tolerância: ~1% de 4096 (tabela de seno e arredondamentos em Q12)
                Assert.InRange(m[i, j], r[i, j] * 4096 - 48, r[i, j] * 4096 + 48);
            }
        }
    }

    [Fact]
    public void SweptSphereHitTimeMatchesAnalyticSolution()
    {
        // esfera de raio 20 parte de x=-200 e anda 500 no passo; a face da parede está em x=100.
        // contato quando o centro chega a 100-20=80: t = (80 - (-200)) / 500 = 0,56
        bool hit = Ps1CollisionManifold.DetectTunnelingSweptSphere(-200, 0, 0, 500, 0, 0, 20,
            100, -50, -50, 110, 50, 50, out int tQ12, out int hitX, out _, out _);
        Assert.True(hit);
        Assert.InRange(tQ12, (int)(0.56 * 4096) - 1, (int)(0.56 * 4096) + 1);
        Assert.InRange(hitX, 79, 81);
    }

    [Theory]
    [InlineData(200, 800, 240)]
    [InlineData(256, 4096, 256)]
    [InlineData(500, 2000, 320)]
    public void GteDepthCueMatchesTheInverseZModel(int near, int far, int h)
    {
        // GTE (RTPS/RTPT): IR0 = DQB + DQA * (H / SZ). Com DQA/DQB escolhidos para 0 em "near" e 4096 em
        // "far", o fator é linear em 1/z: p(z) = 4096 * (1/near - 1/z) / (1/near - 1/far).
        // Erro admitido = o do próprio hardware: DQA tem só 8 bits de fração (meia unidade × H/SZ em Q16).
        Ps1GteDepthQueuing.ComputeFogCoefficients(near, far, h, out short dqa, out int dqb);
        Assert.InRange(dqa, short.MinValue, (short)-1);           // 1.7.8 negativo (neblina cresce com Z)
        Assert.Equal((long)far << 24, (long)dqb * (far - near), 1L << 24); // DQB = b/(b-a) com 24 bits de fração
        for (int z = near; z <= far; z += (far - near) / 8)
        {
            double expected = 4096.0 * (1.0 / near - 1.0 / z) / (1.0 / near - 1.0 / far);
            double tol = 0.5 * (h * 65536.0 / z) / 4096.0 + 2;
            int p = Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, h, z);
            Assert.InRange(p, Math.Min(4096, expected) - tol, Math.Min(4096, expected) + tol);
        }
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public void XaInterleaveFollowsFromSectorCapacity(bool doubleSpeed, bool is18kHz, bool stereo)
    {
        // Um setor XA de áudio (4 bits) guarda 18 grupos x 224 amostras = 4032 amostras no total
        // (metade por canal se estéreo). Setores por segundo que o stream consome:
        double rate = is18kHz ? 18900 : 37800;
        double samplesPerChannelPerSector = stereo ? 2016 : 4032;
        double sectorsPerSecondNeeded = rate / samplesPerChannelPerSector;
        double driveSectorsPerSecond = doubleSpeed ? 150 : 75;
        int expected = (int)Math.Round(driveSectorsPerSecond / sectorsPerSecondNeeded);
        Assert.Equal(expected, Ps1CdXaStreamer.GetInterleaveGap(doubleSpeed, is18kHz, stereo));
    }

    [Fact]
    public void GteDepthCueSaturatesWhenSzIsBelowHalfOfH()
    {
        // comportamento do hardware: H*20000h/SZ satura em 1FFFFh quando SZ < H/2 (psx-spx, GTE) — a neblina
        // deixa de valer para objetos mais perto que metade da distância da tela; os presets devem usar near >= H/2
        Ps1GteDepthQueuing.ComputeFogCoefficients(100, 500, 240, out short dqa, out int dqb);
        int atNear = Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, 240, 100);
        // o modelo 1/z pede 0 em SZ=100, mas a divisão saturada dá ~864 (q = 1FFFFh)
        Assert.True(atNear > 500, $"esperava saturação (fator alto) em SZ=100 < H/2=120, veio {atNear}");
        // acima de H/2 volta a seguir o modelo: p(130) = 4096*(1/100-1/130)/(1/100-1/500) ≈ 1181
        double expected130 = 4096.0 * (1.0 / 100 - 1.0 / 130) / (1.0 / 100 - 1.0 / 500);
        Assert.InRange(Ps1GteDepthQueuing.EvaluateDepthCueFactor(dqa, dqb, 240, 130), expected130 - 20, expected130 + 20);
    }

    [Fact]
    public void PalDeltaScaleIsTheRatioOfRefreshRates()
    {
        // 60 Hz (NTSC) / 50 Hz (PAL) = 1,2 em Q16
        Assert.Equal((int)(65536.0 * 60 / 50), Ps1ControllerPalSubsystem.GetDeltaTimeScaleQ16(true));
        Assert.Equal(65536, Ps1ControllerPalSubsystem.GetDeltaTimeScaleQ16(false));
    }

    [Fact]
    public void SphereContactMatchesDoubleGeometryOnRandomPairs()
    {
        // referência em double: penetração = rA + rB - distância; normal = (B - A) / distância;
        // contato em A = A + n·rA e em B = B - n·rB (unidades do mundo)
        var rnd = new Random(1234);
        int checkedPairs = 0;
        for (int i = 0; i < 400; i++)
        {
            int ax = rnd.Next(-6000, 6000), ay = rnd.Next(-6000, 6000), az = rnd.Next(-6000, 6000);
            int bx = ax + rnd.Next(-5000, 5000), by = ay + rnd.Next(-5000, 5000), bz = az + rnd.Next(-5000, 5000);
            int ra = rnd.Next(200, 3000), rb = rnd.Next(200, 3000);
            double dx = bx - ax, dy = by - ay, dz = bz - az, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            Ps1ManifoldContact c = Ps1CollisionManifold.CollideSphereSphere(ax, ay, az, ra, bx, by, bz, rb);
            if (d > ra + rb + 2 || d < 50)
            {
                if (d > ra + rb + 2) Assert.False(c.HasCollision, $"par {i}: distância {d:0.0} > {ra + rb}");
                continue;
            }
            if (d < ra + rb - 2) Assert.True(c.HasCollision, $"par {i}");
            if (!c.HasCollision) continue;
            checkedPairs++;
            Assert.True(Math.Abs(c.PenetrationQ12 - (ra + rb - d)) <= 2, $"par {i}: penetração {c.PenetrationQ12} x {ra + rb - d:0.0} (d={d:0.0})");
            double nx = dx / d * 4096, ny = dy / d * 4096, nz = dz / d * 4096;
            Assert.True(Math.Abs(c.NormalX - nx) <= 8 && Math.Abs(c.NormalY - ny) <= 8 && Math.Abs(c.NormalZ - nz) <= 8, $"par {i}: normal {c.NormalX},{c.NormalY},{c.NormalZ} x {nx:0},{ny:0},{nz:0} (d={d:0.0})");
            Assert.InRange(c.NormalY, ny - 8, ny + 8);
            Assert.InRange(c.NormalZ, nz - 8, nz + 8);
            Assert.InRange(c.ContactAx, ax + dx / d * ra - 4, ax + dx / d * ra + 4);
            Assert.InRange(c.ContactBz, bz - dz / d * rb - 4, bz - dz / d * rb + 4);
        }
        Assert.True(checkedPairs > 50, $"{checkedPairs} pares com contato");
    }

    [Fact]
    public void BoxContactMatchesBruteForcePushOut()
    {
        // referência por força bruta: em cada eixo e sentido, empurra B de 1 em 1 unidade até separar das caixas;
        // a menor distância é a penetração, e o eixo dela é o eixo mínimo
        static bool Overlap(int[] a, int[] b) =>
            a[3] > b[0] && b[3] > a[0] && a[4] > b[1] && b[4] > a[1] && a[5] > b[2] && b[5] > a[2];
        var rnd = new Random(99);
        int collisions = 0;
        for (int i = 0; i < 300; i++)
        {
            int[] Box()
            {
                int x = rnd.Next(0, 120), y = rnd.Next(0, 120), z = rnd.Next(0, 120);
                return [x, y, z, x + rnd.Next(5, 80), y + rnd.Next(5, 80), z + rnd.Next(5, 80)];
            }
            int[] a = Box(), b = Box();
            Ps1ManifoldContact c = Ps1CollisionManifold.CollideAabbAabb(a[0], a[1], a[2], a[3], a[4], a[5], b[0], b[1], b[2], b[3], b[4], b[5]);
            Assert.Equal(Overlap(a, b), c.HasCollision);
            if (!c.HasCollision) continue;
            collisions++;
            int best = int.MaxValue, bestAxis = -1;
            for (int axis = 0; axis < 3; axis++)
            {
                foreach (int dir in new[] { -1, 1 })
                {
                    int t = 0;
                    int[] m = (int[])b.Clone();
                    while (Overlap(a, m))
                    {
                        t++;
                        m[axis] += dir;
                        m[axis + 3] += dir;
                    }
                    if (t < best) (best, bestAxis) = (t, axis);
                }
            }
            Assert.Equal(best, c.PenetrationQ12);
            // empate entre eixos: qualquer um com a mesma distância vale
            Assert.True(c.MinAxis == bestAxis || best == c.PenetrationQ12, $"caixa {i}");
        }
        Assert.True(collisions > 30, $"{collisions} colisões");
    }
}
