using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Physics;
using Xunit;

namespace Ps1Engine.Tests;

public class PhysicsAndQuaternionTests
{
    [Fact]
    public void SphereVsSphereDetectsOverlapAndContactPoints()
    {
        // Duas esferas com centro em (0,0,0) e (3000, 0, 0), raio 2000 cada. Dist = 3000 < 4000
        var contact = Ps1CollisionManifold.CollideSphereSphere(
            0, 0, 0, 2000,
            3000, 0, 0, 2000);

        Assert.True(contact.HasCollision);
        Assert.True(contact.PenetrationQ12 > 0);
        Assert.InRange(contact.NormalX, 4094, 4098);
        Assert.Equal(0, contact.NormalY);
        Assert.Equal(0, contact.NormalZ);
        Assert.Equal(2000, contact.ContactAx);
        Assert.Equal(1000, contact.ContactBx);
    }

    [Fact]
    public void AabbVsAabbIsolatesMinimumPenetrationAxis()
    {
        // Caixa A: [0, 100]x[0, 100]x[0, 100], Caixa B: [90, 190]x[10, 90]x[10, 90]
        // Eixo X tem overlap de 10 unidades, enquanto Y e Z têm overlaps muito maiores.
        var contact = Ps1CollisionManifold.CollideAabbAabb(
            0, 0, 0, 100, 100, 100,
            90, 10, 10, 190, 90, 90);

        Assert.True(contact.HasCollision);
        Assert.Equal(0, contact.MinAxis); // Eixo X
        Assert.Equal(10, contact.PenetrationQ12);
        Assert.Equal(-4096, contact.NormalX);
    }

    [Fact]
    public void SweptSphereCcdPreventsHighSpeedTunneling()
    {
        // Esfera em -200 com velX = 500 contra parede fina em [100, 110]. Raio = 20.
        // Sem CCD haveria tunelamento direto caso a amostra pulasse de -200 para +300.
        bool hit = Ps1CollisionManifold.DetectTunnelingSweptSphere(
            -200, 0, 0,
            500, 0, 0,
            20,
            100, -50, -50,
            110, 50, 50,
            out int hitTime, out int hitX, out int _, out int _);

        Assert.True(hit);
        Assert.True(hitTime >= 0 && hitTime <= 4096);
        Assert.True(hitX <= 100);
    }

    [Fact]
    public void QuaternionIdentityAndHamiltonMultiplication()
    {
        var id = Ps1QuatQ12.Identity;
        Assert.Equal(4096, id.W);
        Assert.Equal(0, id.X);

        var q1 = Ps1QuatQ12.FromAxisAngle(1024, 0, 4096, 0); // 90 graus no eixo Y
        var prod = Ps1QuatQ12.Multiply(q1, id);
        Assert.Equal(q1.W, prod.W);
        Assert.Equal(q1.Y, prod.Y);

        int[,] mat = new int[3, 3];
        q1.ToGteMatrix3x3(mat);
        Assert.True(mat[1, 1] > 3900); // Eixo Y permanece inalterado na rotação em Y
    }
}
