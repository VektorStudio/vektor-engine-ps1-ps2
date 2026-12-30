using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 58, 3b: os arquivos das salas na ordem em que o jogo lê, para o disco (build/cd_order.txt, passado ao
/// cdrom_master pelo "make iso"): a sala inicial, depois as vizinhas pelas portas, cada uma com o modelo, as texturas,
/// as entidades e as células.
/// </summary>
public class DiscOrderTests
{
    private static RoomGraphRoom Sala(uint id, string tmd, params string[] tex) =>
        new(id, $"Sala {id}", "", "", 0, 0, 0, 0, 0, 0, 0, 0, 2, 1) { TmdCdPath = $"\\ASSETS\\MODELS\\{tmd};1", Textures = tex };

    [Fact]
    public void TheStartRoomComesFirstThenTheNeighboursByTheDoors()
    {
        // 1 - 2 - 3 e a 4 solta; a inicial é a 2
        RoomGraphRoom[] rooms =
        [
            Sala(1, "S1.TMD", "\\ASSETS\\TEXTURES\\A.TIM;1"),
            Sala(2, "S2.TMD", "\\ASSETS\\TEXTURES\\B.TIM;1", "\\ASSETS\\TEXTURES\\A.TIM;1") with
            {
                Entities = [new RoomEntityExport("\\ASSETS\\MODELS\\BAU.TMD;1", new GteMatrix([4096, 0, 0, 0, 4096, 0, 0, 0, 4096], [0, 0, 0])) { LodCdPaths = ["\\ASSETS\\MODELS\\BAU_L1.TMD;1", null] }],
            },
            Sala(3, "S3.TMD"),
            Sala(4, "S4.TMD"),
        ];
        RoomGraphLink[] links = [new(1, 2, 0), new(3, 2, 0)];
        List<string> order = WorldRoomsCodegen.DiscOrder(rooms, links, 2);
        Assert.Equal(
            ["ASSETS/MODELS/S2.TMD", "ASSETS/TEXTURES/B.TIM", "ASSETS/TEXTURES/A.TIM", "ASSETS/MODELS/BAU.TMD", "ASSETS/MODELS/BAU_L1.TMD",
             "ASSETS/MODELS/S1.TMD", "ASSETS/MODELS/S3.TMD", "ASSETS/MODELS/S4.TMD"], order);
        // a sala inicial que não existe: começa pela primeira
        Assert.Equal("ASSETS/MODELS/S1.TMD", WorldRoomsCodegen.DiscOrder(rooms, links, 99)[0]);
    }

    [Fact]
    public void TheBuildWritesTheOrderForTheDisc()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string[] lines = File.ReadAllLines(Path.Combine(proj, "build", "cd_order.txt"));
            Assert.StartsWith("#", lines[0], StringComparison.Ordinal);
            WorldFile w = WorldFile.Load(WorldFile.PathIn(proj));
            // a 1ª linha é o modelo da sala inicial do jogo de exemplo
            Assert.Equal("ASSETS/MODELS/SALA001.TMD", lines[1]);
            Assert.Equal(lines.Length - 1, lines.Skip(1).Distinct().Count());
            Assert.All(lines.Skip(1), l => Assert.True(File.Exists(Path.Combine(proj, "cd", l)), l));
            Assert.True(w.Rooms.Count > 1);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
