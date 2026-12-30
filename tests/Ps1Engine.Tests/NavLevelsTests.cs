using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// NavLevels (= nav.c do jogo, com andares): as salas de teste do NAVFLOORTEST e do NAV3TEST dão os mesmos números que
/// o PS1 imprime (lugares na grade, tamanho do caminho, passos andando) e o inimigo chega em cima.
/// </summary>
public class NavLevelsTests
{
    private const byte F = RoomCollision.ColliderFloor;

    /// <summary>A sala do NAVFLOORTEST: plataforma de 1,5 m e escada de 6 degraus de 25 cm.</summary>
    internal static List<RoomColliderExport> FloorRoom()
    {
        var b = new List<RoomColliderExport>();
        for (int i = 0; i < 6; i++) b.Add(new(1024 + 512 * i, 0, 1024 + 512 * (i + 1), 1024, -256 * (i + 1), 0, 0, F));
        b.Add(new(4096, 0, 8192, 4096, -1536, 0, 0, F));
        return b;
    }

    /// <summary>A sala do NAV3TEST: duas lajes (2,25 m e 4,5 m), cada uma com uma escada de 9 degraus.</summary>
    internal static List<RoomColliderExport> ThreeFloors()
    {
        var b = new List<RoomColliderExport>();
        for (int i = 0; i < 9; i++) b.Add(new(512 * i, 0, 512 * (i + 1), 1024, -256 * (i + 1), 0, 0, F));
        b.Add(new(4608, 0, 16384, 4096, -2304, -2099, 0, F));
        for (int i = 0; i < 9; i++) b.Add(new(4608 + 512 * i, 0, 4608 + 512 * (i + 1), 1024, -2304 - 256 * (i + 1), -2304, 0, F));
        b.Add(new(9216, 0, 16384, 4096, -4608, -4403, 0, F));
        return b;
    }

    [Fact]
    public void FloorRoomMatchesTheGame()
    {
        List<RoomColliderExport> boxes = FloorRoom();
        NavLevels g = NavLevels.Build(0, 0, 8192, 4096, boxes);
        Assert.Equal(PsFloor.Nodes, g.NodeCount);
        g.SetGoal(6144, -1536, 2560);
        Assert.Equal(PsFloor.Path, g.DistanceAt(512, 0, 3584));
        var up = g.Walk(boxes, 512, 0, 3584, 600);
        Assert.True(up.Reached);
        Assert.Equal(PsFloor.UpSteps, up.Steps);
        g.SetGoal(512, 0, 3584);
        var down = g.Walk(boxes, up.X, -1536, up.Z, 600);
        Assert.True(down.Reached);
        Assert.Equal(PsFloor.DownSteps, down.Steps);
    }

    [Fact]
    public void ThreeFloorsOneAboveTheOtherAndTheEnemyClimbsBothStairs()
    {
        List<RoomColliderExport> boxes = ThreeFloors();
        NavLevels g = NavLevels.Build(0, 0, 16384, 4096, boxes);
        Assert.Equal(3, g.UsedLevels);
        // no fundo da sala, a mesma célula tem o chão, a 1ª laje e a 2ª
        int cx = 12800 / NavLevels.Cell, cz = 3584 / NavLevels.Cell;
        var heights = Enumerable.Range(0, NavLevels.Levels).Select(l => g.HeightAt(cx, cz, l)).ToList();
        Assert.Equal([0, -2304, -4608], heights.Select(h => h!.Value).OrderDescending());
        Assert.Equal(Ps3.Nodes, g.NodeCount);
        g.SetGoal(12800, -4608, 2560);
        Assert.Equal(Ps3.Path, g.DistanceAt(12800, 0, 3584));
        var walk = g.Walk(boxes, 12800, 0, 3584, 1500);
        Assert.True(walk.Reached, $"parou em {walk.X},{walk.Y},{walk.Z} depois de {walk.Steps} passos");
        Assert.Equal(Ps3.Steps, walk.Steps);
    }

    [Fact]
    public void RoomWithoutFloorsUsesOneLevel()
    {
        List<RoomColliderExport> wall = [new(2048, 1024, 2560, 3072, -1843, -154, 0)];
        NavLevels g = NavLevels.Build(0, 0, 4096, 4096, wall);
        Assert.Equal(1, g.UsedLevels);
        Assert.True(g.BlockedCount > 0);
        Assert.Equal(64 - g.BlockedCount, g.NodeCount);
    }

    /// <summary>Os números que o PS1 imprimiu (NAVFLOORTEST e NAV3TEST no gate do emulador).</summary>
    private static class PsFloor
    {
        public const int Nodes = 128, Path = 16, UpSteps = 75, DownSteps = 45;
    }

    private static class Ps3
    {
        public const int Nodes = 552, Path = 51, Steps = 236;
    }

    /// <summary>
    /// QH2m3 (12/11/2026, os mapas maiores): a grade pelo tamanho da sala. A célula fica em 0,5 m enquanto a sala cabe nos
    /// 6.144 lugares (com 1 nível numa sala sem piso) e cresce de 0,25 m em 0,25 m só na sala grande com pisos.
    /// </summary>
    [Theory]
    [InlineData(24, 30, 1, 512, 48, 60)]   // a estrada de hoje, sem piso: 2.880 lugares
    [InlineData(48, 30, 1, 512, 96, 60)]   // a estrada alargada do QH2a: 5.760 lugares, ainda 0,5 m
    [InlineData(14, 10, 3, 512, 28, 20)]   // o celeiro, com pisos: 1.680 lugares
    [InlineData(48, 30, 3, 1024, 48, 30)]  // a sala grande com pisos: 0,75 m não cabe (7.680), 1 m cabe (4.320)
    [InlineData(32, 32, 3, 768, 43, 43)]   // a sala de 32 m com pisos (era o máximo de antes): 5.547 lugares a 0,75 m
    public void AGradeSegueOTamanhoDaSala(int wM, int dM, int niveis, int cell, int w, int h)
    {
        var (c, gw, gh) = NavLevels.Layout(wM * 1024, dM * 1024, niveis);
        Assert.Equal((cell, w, h), (c, gw, gh));
        Assert.True(gw * gh * niveis <= NavLevels.NodeBudget);
    }

    [Fact]
    public void ASalaGrandeSemPisoAndaAte50m()
    {
        // 48 x 30 m sem piso: a grade inteira em 0,5 m, e o caminho atravessa a sala de ponta a ponta
        NavLevels g = NavLevels.Build(0, 0, 48 * 1024, 30 * 1024, []);
        Assert.Equal((512, 96, 60, 1), (g.CellSize, g.Width, g.Height, g.UsedLevels));
        g.SetGoal(47 * 1024, 0, 29 * 1024);
        // a diagonal: o maior dos dois lados em células, da célula (1, 1) à (94, 58): 93 de x, 57 de z
        Assert.Equal(93, g.DistanceAt(512, 0, 512));
    }
}
