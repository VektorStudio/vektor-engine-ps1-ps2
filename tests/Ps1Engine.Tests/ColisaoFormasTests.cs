using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// KR3 (28/11/2026): a cópia no Core da colisão por formas do PS1 (o círculo e a linha pelo item_id da caixa). Os mesmos
/// casos do FORMASTEST do collision.c, com os mesmos números: o Core e o jogo empurram para o mesmo lugar.
/// </summary>
public sealed class ColisaoFormasTests
{
    private const int Raio = 256; // COLLISION_RADIUS

    private static readonly RoomColliderExport[] Sala =
    [
        new(-512, -512, 512, 512, -2000, 0, RoomCollision.FormaCirculo), // o círculo de 50 cm no meio
        new(2000, -1000, 4000, 1000, -2000, 0, RoomCollision.FormaLinha), // a linha de (2000,-1000) a (4000,1000)
    ];

    [Fact]
    public void DeDentroDoCirculoSaiParaORaioDeleMaisODoCorpo()
    {
        var (x, z) = RoomCollision.ResolveUnits(Sala, 300, 0, 0, Raio);
        int d = (int)Math.Sqrt((double)x * x + (double)z * z);
        Assert.InRange(d, 764, 772);
        Assert.Equal(0, z);
    }

    [Fact]
    public void NoCantoDaCaixaForaDoCirculoNaoEmpurra()
    {
        Assert.Equal((600, 600), RoomCollision.ResolveUnits(Sala, 600, 600, 0, Raio));
        Assert.False(RoomCollision.PenetraUnits(Sala, 600, 600, 0, Raio));
        Assert.True(RoomCollision.PenetraUnits(Sala, 100, 0, 0, Raio));
    }

    [Fact]
    public void PertoDaLinhaSaiParaORaioMaisAEspessura()
    {
        var (x, z) = RoomCollision.ResolveUnits(Sala, 3000, 50, 0, Raio);
        long dist = ((long)(x - 3000) - z) * 2896 / 4096; // a distância com sinal até a linha z = x - 3000
        Assert.InRange(Math.Abs(dist), 312, 328);
    }

    [Fact]
    public void ALinhaDoOutroCantoVaiDeX0Z1AX1Z0()
    {
        // 0xC3: a mesma caixa com a linha na outra diagonal (z = 3000 - x): o ponto (3000, 50) fica a ~35 unidades dela
        RoomColliderExport[] sala = [new(2000, -1000, 4000, 1000, -2000, 0, RoomCollision.FormaLinha2)];
        var (fx, fz, folga) = RoomCollision.FormaPerto(sala[0], 3000, 50);
        Assert.Equal(RoomCollision.LinhaEspessura, folga);
        Assert.InRange(fx + fz - 3000, -1, 1);
        var (x, z) = RoomCollision.ResolveUnits(sala, 3000, 50, 0, Raio);
        long dist = (x + (long)z - 3000) * 2896 / 4096;
        Assert.InRange(Math.Abs(dist), 312, 328);
    }
}
