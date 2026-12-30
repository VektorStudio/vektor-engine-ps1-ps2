using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

public class WorldRoomsCodegenTests
{
    private static readonly RoomGraphRoom[] Rooms =
    [
        new(1, "Hall \"Principal\"", "HALL.TMD", "HALL.TIM", -2048, -1024, -2048, 2048, 1024, 2048, 65536, 1, 2, 3),
        new(2, "Corredor", "CORR.TMD", "CORR.TIM", -512, -512, -4096, 512, 512, 4096, 32768, 0, 0, 0),
    ];

    private static readonly RoomGraphLink[] Links = [new(1, 2, 1)];

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Ps1EngineStudio.sln")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");
    }

    [Fact]
    public void CanonicalHeaderMatchesGameProjectHeader()
    {
        string disk = File.ReadAllText(Path.Combine(RepoRoot(), "projects", "MeuJogoPS1", "include", "world_rooms.h"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(disk, WorldRoomsCodegen.CanonicalHeader.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void DataSourceDefinesTablesAndEscapesStrings()
    {
        string c = WorldRoomsCodegen.GenerateDataSource("Teste */ Grafo", Rooms, Links);

        Assert.Contains(WorldRoomsCodegen.GeneratorMarker, c, StringComparison.Ordinal);
        Assert.Contains("const WorldRoom g_WorldRooms[2]", c, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_WorldRoomCount = 2;", c, StringComparison.Ordinal);
        Assert.Contains("static const PortalDefinition s_Room0_Portals[1]", c, StringComparison.Ordinal);
        Assert.Contains("\"Hall \\\"Principal\\\"\"", c, StringComparison.Ordinal);
        Assert.Contains("0, NULL,", c, StringComparison.Ordinal); // sala 2 sem portais
        Assert.DoesNotContain("Teste */", c, StringComparison.Ordinal); // comentário C não pode ser fechado pelo título
        Assert.Contains("WorldRoomsData_GetRoomEntities", c, StringComparison.Ordinal);
        Assert.DoesNotContain("WorldRooms_GetRoom(", c, StringComparison.Ordinal); // a API do runtime fica em world_rooms.c
    }

    [Fact]
    public void CoordinatesOutsideInt16AreRejected()
    {
        RoomGraphRoom bad = Rooms[0] with { MaxX = 40000 };
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldRoomsCodegen.GenerateDataSource("x", [bad], []));
    }

    [Fact]
    public void WriteToProjectPreservesHandWrittenFiles()
    {
        string dir = Directory.CreateTempSubdirectory("ps1rooms_").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "src"));
            string runtimeImpl = Path.Combine(dir, "src", "world_rooms.c");
            string data = Path.Combine(dir, "src", "world_rooms_data.c");
            File.WriteAllText(runtimeImpl, "/* implementação do runtime */");
            File.WriteAllText(data, "/* exportado por outra ferramenta */");

            WorldRoomsWriteResult r1 = WorldRoomsCodegen.WriteToProject(dir, "G", Rooms, Links);
            Assert.True(r1.HeaderWritten);
            Assert.False(r1.DataWritten);
            Assert.Equal("/* exportado por outra ferramenta */", File.ReadAllText(data));
            Assert.Equal("/* implementação do runtime */", File.ReadAllText(runtimeImpl));

            File.Delete(data);
            WorldRoomsWriteResult r2 = WorldRoomsCodegen.WriteToProject(dir, "G", Rooms, Links);
            Assert.True(r2.DataWritten);
            Assert.False(r2.HeaderWritten);
            Assert.Contains(WorldRoomsCodegen.GeneratorMarker, File.ReadAllText(data), StringComparison.Ordinal);

            WorldRoomsWriteResult r3 = WorldRoomsCodegen.WriteToProject(dir, "G", Rooms, Links);
            Assert.False(r3.DataWritten);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
