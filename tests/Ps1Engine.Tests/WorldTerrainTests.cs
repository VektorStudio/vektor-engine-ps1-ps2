using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O terreno da sala aberta (10/11/2026, a reforma do Hollow Creek): a altura no triângulo certo da placa (os dois cortes),
/// a validação e a exportação para o C (as tabelas e os campos no fim da RoomDefinition).
/// </summary>
[Collection("Studio")]
public class WorldTerrainTests
{
    /// <summary>2 placas de 1 m: a 1ª partida de (x0, z0) a (x1, z1), a 2ª ao contrário (o TERRAINTEST do console usa as mesmas).</summary>
    private static WorldTerrainDef Duas() => new()
    {
        X = [0, 1, 2],
        Z = [0, 1],
        Y = [0, -0.3f, -0.6f, -0.9f, -0.2f, -0.1f],
        Diagonal = [0, 1],
    };

    [Fact]
    public void TheHeightFollowsTheTriangleOfThePlate()
    {
        WorldTerrainDef t = Duas();
        Assert.Empty(t.Validate());
        // os cantos dão a altura exata
        Assert.Equal(0f, t.Altura(0, 0)!.Value, 4);
        Assert.Equal(-0.9f, t.Altura(1, 1)!.Value, 4);
        Assert.Equal(-0.1f, t.Altura(2, 1)!.Value, 4);
        // placa 0, corte (0,0)-(1,1): o meio de cada triângulo é a média dos 3 cantos dele
        Assert.Equal((0 - 0.6f - 0.9f) / 3, t.Altura(2f / 3, 1f / 3)!.Value, 3);
        Assert.Equal((0 - 0.9f - 0.3f) / 3, t.Altura(1f / 3, 2f / 3)!.Value, 3);
        // placa 1, corte (2,0)-(1,1)
        Assert.Equal((-0.6f - 0.2f - 0.9f) / 3, t.Altura(1 + 1f / 3, 1f / 3)!.Value, 3);
        Assert.Equal((-0.2f - 0.1f - 0.9f) / 3, t.Altura(1 + 2f / 3, 2f / 3)!.Value, 3);
        // fora da grade não vale
        Assert.Null(t.Altura(3, 0.5f));
    }

    /// <summary>A regra 19 (12/11/2026): a sala de céu aberto sem terreno, plana demais ou íngreme demais é recusada.</summary>
    [Fact]
    public void OpenSkyRoomsMustHaveRealRelief()
    {
        Assert.Contains(WorldTerrainDef.ValidarRelevo(null), p => p.Contains("sem terreno", StringComparison.Ordinal));
        WorldTerrainDef plano = Duas(); // 0,9 m de desnível
        Assert.Contains(WorldTerrainDef.ValidarRelevo(plano), p => p.Contains("plano demais", StringComparison.Ordinal));
        WorldTerrainDef morro = CeuTests.MorroDeTeste();
        Assert.Equal(1.6f, morro.Desnivel(), 3);
        Assert.Equal(15f, morro.MaiorInclinacao(), 0);
        Assert.Empty(WorldTerrainDef.ValidarRelevo(morro));
        morro.Y[4] = -3f; // 3 m em 3 m: 45 graus
        Assert.Contains(WorldTerrainDef.ValidarRelevo(morro), p => p.Contains("íngreme", StringComparison.Ordinal));
    }

    [Fact]
    public void BadGridsAreRefused()
    {
        WorldTerrainDef t = Duas();
        t.X = [0, 2, 1];
        Assert.Contains(t.Validate(), p => p.Contains("crescentes", StringComparison.Ordinal));
        t = Duas();
        t.Y = [0, 0, 0];
        Assert.Contains(t.Validate(), p => p.Contains("alturas", StringComparison.Ordinal));
        t = Duas();
        t.Diagonal = [0, 2];
        Assert.Contains(t.Validate(), p => p.Contains("diagonal", StringComparison.Ordinal));
        t = Duas();
        t.Y[3] = -9;
        Assert.Contains(t.Validate(), p => p.Contains("8 m", StringComparison.Ordinal));
    }

    [Fact]
    public void TheRoomExportsItsTerrain()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            world.Rooms[0].Terreno = Duas();
            WorldBuildResult r = WorldBuilder.Build(proj, world);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains("static const int16_t s_Room0_TerrX[3] = { 0, 1024, 2048 };", c, StringComparison.Ordinal);
            Assert.Contains("static const int16_t s_Room0_TerrZ[2] = { 0, 1024 };", c, StringComparison.Ordinal);
            Assert.Contains("0, -307, -614, -922, -205, -102,", c, StringComparison.Ordinal);
            Assert.Contains("static const uint8_t s_Room0_TerrDiag[2] = { 0, 1 };", c, StringComparison.Ordinal);
            Assert.Contains("s_Room0_TerrX, s_Room0_TerrZ, s_Room0_TerrY, s_Room0_TerrDiag, 2, 1, {0, 0}, 0x00000000u, 0x00000000u, 0, 0, 0, {0, 0, 0, 0, 0, 0, 0, 0} },", c, StringComparison.Ordinal);
            Assert.Contains("const int16_t *terrain_x, *terrain_z, *terrain_y;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);
            // a grade errada não vai para o jogo: o build avisa
            world.Rooms[0].Terreno!.Diagonal = [0];
            Assert.Contains(WorldBuilder.Build(proj, world).Problems, p => p.Contains("diagonal", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
