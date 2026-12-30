using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Pisos (colisão "Piso"): as caixas de chão das peças (bloco, plataforma, laje, rampa, escada), os andares com as
/// paredes de cada um, e a conta de subir e cair (a mesma do collision.c; o WALKTEST do jogo faz o mesmo percurso).
/// </summary>
public class WalkFloorTests
{
    private static SceneObject Piece(string name, Vector3 pos)
    {
        var o = new SceneObject { Name = name, Mesh = Props.Create(name), Position = pos };
        if (Props.IsFloor(name)) o.Collision = CollisionMode.Piso;
        return o;
    }

    private static List<ColliderBox> Walk(params SceneObject[] objs) => RoomCollision.WalkBoxes(objs, o => o.LocalMatrix);

    [Fact]
    public void BlockAndPlatformBecomeOneFloorBoxEach()
    {
        ColliderBox step = Assert.Single(Walk(Piece("Bloco", new Vector3(1.5f, 0, 0.5f))));
        Assert.True(step.Walk);
        Assert.Equal(-0.3f, step.Min.Y, 3);
        Assert.Equal(0f, step.Max.Y, 3);
        Assert.Equal(new Vector2(1, 0), new Vector2(step.Min.X, step.Min.Z), new Vec2Eq());
        Assert.Equal(new Vector2(2, 1), new Vector2(step.Max.X, step.Max.Z), new Vec2Eq());
        ColliderBox plat = Assert.Single(Walk(Piece("Plataforma", Vector3.Zero)));
        Assert.Equal(-1f, plat.Min.Y, 3);
        // um objeto que não é piso não vira chão
        var box = Piece("Caixa", Vector3.Zero);
        Assert.Empty(Walk(box));
    }

    [Fact]
    public void RampIsOneSlopedBoxAndStairsRiseInSteps()
    {
        // F23: a rampa (sobe 1 m em 3 m de Z) vira uma caixa só, com o topo de 0 (o pé) a -1 m (o alto) em +Z
        ColliderBox ramp = Assert.Single(Walk(Piece("Rampa", Vector3.Zero)));
        Assert.Equal(3, ramp.Rampa);
        Assert.Equal(-1f, ramp.Min.Y, 3);
        Assert.Equal(0f, ramp.RampaY, 3);
        Assert.Empty(RoomCollision.Levels([ramp]).Where(l => l != 0f));
        // subindo e descendo andando (a conta do collision.c): chega a -1 m e volta sem nenhum quadro no ar
        List<RoomColliderExport> units = [Export(ramp)];
        Assert.Equal((byte)(RoomCollision.RampaBase + 3), units[0].ItemId);
        Assert.Equal(-512, RoomCollision.TopoUnits(units[0], 0, 1536));
        int foot = 0, fall = 0, noAr = 0;
        for (int z = -400; z <= 3000; z += 40) RoomCollision.StepUnits(units, 0, z, ref foot, ref fall);
        Assert.InRange(foot, -1024, -990); // o último passo (z = 3000) fica a 7 cm da ponta
        for (int z = 3000; z >= -400; z -= 40)
        {
            RoomCollision.StepUnits(units, 0, z, ref foot, ref fall);
            if (fall != 0) noAr++;
        }
        Assert.Equal((0, 0), (foot, noAr));
        Assert.True(RoomCollision.PenetraUnits(units, -800, 2500, 0, 256)); // do lado, lá em cima: barra
        Assert.False(RoomCollision.PenetraUnits(units, 0, -200, 0, 256));  // no pé: entra
        List<ColliderBox> stairs = Walk(Piece("Escada até o andar", Vector3.Zero));
        Assert.Equal(12, stairs.Count);
        Assert.Equal(-3f, stairs.Min(b => b.Min.Y), 3);
    }

    [Fact]
    public void FloorSlabMakesASecondLevelWithItsOwnWalls()
    {
        SceneObject slab = Piece("Laje de andar", Vector3.Zero);
        SceneObject wall = Piece("Parede", new Vector3(0, 0, 5));
        wall.Scale = new Vector3(1, 2, 1); // 6 m de altura: passa pelos dois andares
        List<ColliderBox> walk = Walk(slab);
        Assert.Equal([0f, -3f], RoomCollision.Levels(walk));
        // os degraus da escada não viram andar (pequenos)
        Assert.Equal([0f], RoomCollision.Levels(Walk(Piece("Escada até o andar", Vector3.Zero))));
        List<ColliderBox> all = RoomCollision.AllColliders([slab, wall], o => o.LocalMatrix, [], _ => 0);
        Assert.Contains(all, b => !b.Walk && b.Min.Y < -3f);  // a parede bloqueia lá em cima
        Assert.Contains(all, b => !b.Walk && b.Max.Y > -1f);  // e no chão
        Assert.Single(all, b => b.Walk);
        // a laje (3 m acima) não bloqueia quem anda embaixo
        List<RoomColliderExport> units = [.. all.Select(Export)];
        Assert.Equal((0, 0), RoomCollision.ResolveUnits(units, 0, 0, 0, 256));
    }

    /// <summary>O mesmo percurso do WALKTEST do jogo, com as mesmas caixas: os mesmos números no fim.</summary>
    [Fact]
    public void StepUpAndFallMatchTheGameWalkTest()
    {
        RoomColliderExport[] boxes =
        [
            new(1024, 0, 2048, 1024, -307, 0, 0, RoomCollision.ColliderFloor),
            new(2048, 0, 3072, 1024, -614, 0, 0, RoomCollision.ColliderFloor),
            new(3072, 0, 4096, 1024, -1536, 0, 0, RoomCollision.ColliderFloor),
        ];
        int x = 0, z = 512, y = 0, fall = 0;
        bool slow = false, sawStep = false;
        for (int i = 0; i < 120; i++)
        {
            int before = y;
            x += 40;
            (x, z) = RoomCollision.ResolveUnits(boxes, x, z, y, 256);
            RoomCollision.StepUnits(boxes, x, z, ref y, ref fall);
            if (before - y > 0 && before - y <= RoomCollision.StepRise) slow = true;
            if (y == -307) sawStep = true;
        }
        Assert.True(slow && sawStep);
        Assert.Equal(3072 - 256, x);  // parou encostado no bloco alto (parede)
        Assert.Equal(-614, y);        // em cima da plataforma
        int frames = 0;
        for (int i = 0; i < 120; i++)
        {
            x -= 40;
            (x, z) = RoomCollision.ResolveUnits(boxes, x, z, y, 256);
            RoomCollision.StepUnits(boxes, x, z, ref y, ref fall);
            if (y != 0) frames++;
        }
        Assert.Equal((0, 0), (y, fall)); // caiu de volta no chão
        Assert.True(frames > 20, $"{frames} quadros: a queda não é de uma vez");
        // sala sem caixa de chão, parado no chão (o jogo passa a altura em que está parado): a altura não muda
        int y2 = -100, f2 = 0;
        RoomCollision.StepUnits([new RoomColliderExport(0, 0, 10, 10, -10, 0, 0)], 5, 5, ref y2, ref f2, -100);
        Assert.Equal(-100, y2);
    }

    [Fact]
    public void CodegenWritesTheFloorFlag()
    {
        var rooms = new List<RoomGraphRoom>
        {
            new(1, "a", "", "", 0, -3000, 0, 4096, 0, 4096, 0, 0, 0, 0)
            {
                Colliders = [new RoomColliderExport(0, 0, 1024, 1024, -307, 0, 0, RoomCollision.ColliderFloor), new RoomColliderExport(0, 0, 10, 10, -1843, -154, 0)],
            },
        };
        string c = WorldRoomsCodegen.GenerateDataSource("pisos", rooms, []);
        Assert.Contains("{ 0, 0, 1024, 1024, -307, 0, 0, 1 },", c, StringComparison.Ordinal);
        Assert.Contains("{ 0, 0, 10, 10, -1843, -154, 0, 0 },", c, StringComparison.Ordinal);
        Assert.Contains("uint8_t item_id, flags;", WorldRoomsCodegen.CanonicalHeader, StringComparison.Ordinal);
    }

    private static RoomColliderExport Export(ColliderBox b) => WorldBuilder.ExportBox(b);

    private static int U(float m) => WorldBuilder.ToUnits(m);

    private sealed class Vec2Eq : IEqualityComparer<Vector2>
    {
        public bool Equals(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < 1e-3f;

        public int GetHashCode(Vector2 v) => 0;
    }
}
