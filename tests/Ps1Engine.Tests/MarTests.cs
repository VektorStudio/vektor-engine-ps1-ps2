using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Bloco AQ (17/11/2026): o mar da sala do PS1. A validação (a área, o nível, a paleta, a correnteza) e os 8 números que
/// vão para o <c>sea[8]</c> do RoomDefinition (sea.c): a área em unidades, o nível com o y para baixo, os bits e a
/// correnteza; sem mar, tudo zero.
/// </summary>
public class MarTests
{
    [Fact]
    public void OMarValidaAAreaONivelAPaletaEACorrenteza()
    {
        Assert.Empty(new WorldSeaDef().Validate());
        Assert.Empty(new WorldSeaDef { Area = [-22, 8, -12, 16], Nivel = -0.6f, Paleta = "ciano", Espuma = false }.Validate());
        Assert.NotEmpty(new WorldSeaDef { Area = [0, 0, 40, 4] }.Validate());
        Assert.NotEmpty(new WorldSeaDef { Area = [0, 0, 0.5f, 4] }.Validate());
        Assert.NotEmpty(new WorldSeaDef { Paleta = "verde" }.Validate());
        Assert.NotEmpty(new WorldSeaDef { Correnteza = [5, 0] }.Validate());
        Assert.NotEmpty(new WorldSeaDef { Nivel = float.NaN }.Validate());
    }

    [Fact]
    public void OMarViraOsOitoNumerosDaSala()
    {
        short[] c = WorldSeaDef.Codigo(new WorldSeaDef { Area = [-12, 16, -22, 8], Nivel = -0.6f, Paleta = "ciano", Espuma = false, Correnteza = [0.3f, 0.1f] });
        int u(float m) => WorldBuilder.ToUnits(m);
        Assert.Equal(new short[] { (short)u(-22), (short)u(8), (short)u(-12), (short)u(16), (short)u(0.6f), 0x80 | 1 | 2, (short)u(0.3f), (short)u(0.1f) }, c);
        Assert.Equal(new short[8], WorldSeaDef.Codigo(null));
        Assert.Equal(new short[8], WorldSeaDef.Codigo(new WorldSeaDef { Paleta = "verde" }));
    }
}
