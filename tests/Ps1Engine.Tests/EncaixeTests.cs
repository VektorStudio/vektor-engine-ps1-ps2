using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O encaixe pelas caixas e as guias do editor 3D (item 44).</summary>
public class EncaixeTests
{
    private static Caixa C(float x0, float y0, float z0, float x1, float y1, float z1) => new(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));

    [Fact]
    public void FacesJoinWithinFifteenCentimetersAndLetGoBeyond()
    {
        Caixa parede = C(0, 0, 0, 1, 2, 0.2f);
        Caixa bloco = C(1.1f, 0, 0, 1.6f, 1, 0.2f); // 10 cm à direita da parede
        ResultadoEncaixe r = Encaixe.Calcular(bloco, Vector3.Zero, [parede], null);
        Assert.True(r.Juntou);
        Assert.Equal(-0.1f, r.Delta.X, 4); // a face da esquerda do bloco na da direita da parede: sem fresta
        Assert.Equal(0f, r.Delta.Z, 4);
        // a 20 cm: solta (nada muda)
        ResultadoEncaixe longe = Encaixe.Calcular(bloco.Mover(new Vector3(0.1f, 0, 0)), Vector3.Zero, [parede], null);
        Assert.False(longe.Juntou);
        Assert.Equal(0f, longe.Delta.X, 4);
    }

    [Fact]
    public void CentersAlignWithAGreenGuideAndFarOnesOnlyShowAYellowGuide()
    {
        Caixa outro = C(0, 0, 0, 1, 1, 1);           // centro z = 0,5
        Caixa movendo = C(3, 0, 0.1f, 4, 1, 1.1f);    // longe em X, centro z = 0,6
        ResultadoEncaixe r = Encaixe.Calcular(movendo, Vector3.Zero, [outro], null);
        Assert.True(r.Alinhou);
        Assert.Equal(-0.1f, r.Delta.Z, 4);
        Assert.Contains(r.Guias, g => g.Exata && g.Tipo is "centro" or "borda" && MathF.Abs(g.A.Z - g.B.Z) < 1e-4f);
        // a 30 cm: a guia aparece, mas não encaixa
        ResultadoEncaixe perto = Encaixe.Calcular(movendo.Mover(new Vector3(0, 0, 0.2f)), Vector3.Zero, [outro], null);
        Assert.False(perto.Alinhou);
        Assert.Equal(0f, perto.Delta.Z, 4);
        Assert.Contains(perto.Guias, g => !g.Exata);
    }

    [Fact]
    public void SymmetryAroundTheRoomCenter()
    {
        Caixa sala = C(-5, 0, -5, 5, 3, 5);
        Caixa coluna = C(-3.5f, 0, -0.25f, -2.5f, 3, 0.25f); // centro x = -3
        Caixa movendo = C(2.4f, 0, 3, 3.4f, 3, 3.5f);        // centro x = 2,9: o simétrico é 3
        ResultadoEncaixe r = Encaixe.Calcular(movendo, Vector3.Zero, [coluna], sala);
        Assert.Equal(0.1f, r.Delta.X, 3);
        Assert.Contains(r.Guias, g => g.Tipo == "simetria" && g.Exata);
    }

    [Fact]
    public void FloorDragNeverChangesTheHeight()
    {
        Caixa chao = C(-5, -0.1f, -5, 5, 0, 5);
        Caixa caixa = C(0, 0.05f, 0, 1, 1.05f, 1); // 5 cm acima do chão
        Assert.Equal(-0.05f, Encaixe.Calcular(caixa, Vector3.Zero, [chao], null).Delta.Y, 4);
        Assert.Equal(0f, Encaixe.Calcular(caixa, Vector3.Zero, [chao], null, usarY: false).Delta.Y, 4);
    }

    [Theory]
    [InlineData(0, 90, 0, true)]
    [InlineData(0, -180, 0, true)]
    [InlineData(0, 270.2f, 0, true)]
    [InlineData(0, 45, 0, false)]
    [InlineData(10, 0, 0, false)]
    public void OnlyRightAnglesSnapOnPs1(float x, float y, float z, bool esperado) =>
        Assert.Equal(esperado, Encaixe.Alinhado90(new Vector3(x, y, z)));

    [Fact]
    public void MoveSessionJoinsTheSelectedBlockToTheWallAndSkipsDiagonals()
    {
        var doc = new SceneDocument();
        SceneObject parede = doc.Add(Primitives.Cube(1), "parede", new Vector3(0, 0, 0));
        SceneObject bloco = doc.Add(Primitives.Cube(1), "bloco", new Vector3(1.1f, 0, 0)); // 10 cm de fresta
        doc.SelectOnly(bloco.Id);
        var cam = new OrbitCamera { Distance = 10 };
        var s = new TransformSession(doc, cam, 800, 600, TransformMode.Move, 400, 300) { EncaixeAtivo = true };
        s.MouseMove(400, 300); // sem mexer o mouse: só o encaixe
        Assert.True(s.Encaixou);
        Assert.Equal(1.0f, bloco.Position.X, 3);
        s.Cancel();
        Assert.Equal(1.1f, bloco.Position.X, 3);
        // girado na diagonal (45°): no PS1 não encaixa
        bloco.RotationDegrees = new Vector3(0, 45, 0);
        var d = new TransformSession(doc, cam, 800, 600, TransformMode.Move, 400, 300) { EncaixeAtivo = true };
        d.MouseMove(400, 300);
        Assert.False(d.Encaixou);
        Assert.Empty(d.Guias);
        Assert.Equal(1.1f, bloco.Position.X, 3);
        Assert.NotNull(parede);
    }
}
