using Ps1Engine.Core.Input;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O pulo (ação PULAR): a mesma conta do collision.c (Collision_TryJump e Collision_StepY), com os números do JUMPTEST
/// do jogo; e o botão padrão, que não briga com o START + △ dos projetos.
/// </summary>
public class JumpTests
{
    [Fact]
    public void JumpInARoomWithoutFloorsGoesUpAndBackToTheSameHeight()
    {
        RoomColliderExport[] none = [];
        int y = -100, fall = 0, apex = -100, frames = 0;
        Assert.True(RoomCollision.TryJumpUnits(none, 0, 0, ref y, ref fall, -100));
        Assert.False(RoomCollision.TryJumpUnits(none, 0, 0, ref y, ref fall, -100)); // no ar: não pula de novo
        while (fall != 0 && frames < 200)
        {
            RoomCollision.StepUnits(none, 0, 0, ref y, ref fall, -100);
            apex = Math.Min(apex, y);
            frames++;
        }
        Assert.Equal(-100, y);
        Assert.InRange(-100 - apex, 500, 560); // ~52 cm
        Assert.InRange(frames, 30, 45);        // ~0,6 s
        // parado no chão de uma sala sem piso, nada muda (o jogo de antes continua igual)
        int y2 = -100, f2 = 0;
        RoomCollision.StepUnits(none, 0, 0, ref y2, ref f2, -100);
        Assert.Equal((-100, 0), (y2, f2));
    }

    [Fact]
    public void JumpStopsAtTheCeiling()
    {
        // EF39 (21/11): o teto (uma caixa de 1,85 m a 2,4 m acima do chão) para a subida do pulo, que começa a cair
        RoomColliderExport[] teto = [new(-1024, -1024, 1024, 1024, -2500, -1900, 0, 0)];
        int y = 0, fall = 0, apex = 0, frames = 0;
        Assert.True(RoomCollision.TryJumpUnits([], 0, 0, ref y, ref fall, 0));
        while (fall != 0 && frames < 200)
        {
            RoomCollision.StepUnits(teto, 0, 0, ref y, ref fall, 0);
            apex = Math.Min(apex, y);
            frames++;
        }
        Assert.Equal(0, y);
        Assert.InRange(-apex, 1, 160); // a cabeça bateu: sem o teto o pulo sobe ~52 cm (532 unidades)
    }

    [Fact]
    public void JumpClimbsABoxTooHighToWalkUp()
    {
        RoomColliderExport[] box = [new(1024, 0, 2048, 1024, -700, 0, 0, RoomCollision.ColliderFloor)];
        int x = 0, z = 512, y = 0, fall = 0;
        for (int i = 0; i < 60; i++)
        {
            x += 40;
            (x, z) = RoomCollision.ResolveUnits(box, x, z, y, 256);
            RoomCollision.StepUnits(box, x, z, ref y, ref fall);
        }
        Assert.Equal(0, y);                    // andando, para encostado (70 cm é mais que um degrau)
        Assert.True(x <= 1024 - 256 + 2);
        Assert.True(RoomCollision.TryJumpUnits(box, x, z, ref y, ref fall));
        for (int i = 0; i < 25; i++) // 1 m andando: fica em cima da caixa (que tem 1 m)
        {
            x += 40;
            (x, z) = RoomCollision.ResolveUnits(box, x, z, y, 256);
            RoomCollision.StepUnits(box, x, z, ref y, ref fall);
        }
        Assert.Equal(-700, y);                 // pulando, sobe
        Assert.True(x > 1024);
    }

    [Fact]
    public void JumpActionIsTriangleAndKeepsTheSaveCombo()
    {
        Assert.Equal("PULAR", GameControls.Actions[^2].Id); // como ACT_PULAR no input_map.h (depois dele, a FOTO, DT-191)
        ControlsFile f = ControlsFile.Defaults();
        Assert.Equal(["TRIANGULO"], f.Bindings["PULAR"]);
        Assert.Empty(GameControls.Check(f).Errors);
        int jump = GameControls.ActionIndex("PULAR"), save = GameControls.ActionIndex("SALVAR");
        // △ sozinho pula; START + △ salva e não pula
        Assert.NotEqual(0u, GameControls.Resolve(f, new PadSnapshot(PadButton.Triangle)).Held & (1u << jump));
        ResolvedInput both = GameControls.Resolve(f, new PadSnapshot(PadButton.Triangle | PadButton.Start));
        Assert.NotEqual(0u, both.Held & (1u << save));
        Assert.Equal(0u, both.Held & (1u << jump));
    }
}
