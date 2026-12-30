using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 6 das ferramentas (23/10): várias câmeras fixas por sala. A câmera com gatilho (um retângulo no chão) vai para o
/// jogo como uma linha da tabela RoomCamZone da sala; o gatilho fica no arquivo da cena e só vale nas câmeras.
/// </summary>
public sealed class CameraGatilhoTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gatilho_").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void TheTriggerIsSavedOnlyOnCamerasAndComesBackInOrder()
    {
        var cam = new SceneObject { Name = "Corredor", Kind = ObjectKind.Camera, Mesh = Primitives.Cube(0.2f), Gatilho = [2f, 3f, -1f, -2f] };
        var caixa = new SceneObject { Name = "Caixa", Mesh = Primitives.Cube(1), Gatilho = [0, 0, 1, 1] };
        string arq = Path.Combine(_dir, "sala.ps1scene.json");
        SceneFile.SaveObjects([cam, caixa], arq);
        List<SceneObject> lidos = SceneFile.Load(arq);
        Assert.Equal(new float[] { -1f, -2f, 2f, 3f }, lidos.Single(o => o.Name == "Corredor").Gatilho); // o menor primeiro
        Assert.Null(lidos.Single(o => o.Name == "Caixa").Gatilho);                         // só as câmeras têm gatilho
        Assert.Equal(cam.Gatilho, cam.CloneWithSameId().Gatilho);
    }

    [Fact]
    public void TheGameGetsOneZoneTablePerRoom()
    {
        var view = new GteMatrix([4096, 0, 0, 0, 4096, 0, 0, 0, 4096], [0, 512, 3072]);
        var r = new RoomGraphRoom(1, "S", "", "", -4096, -3072, -4096, 4096, 0, 4096, 1, 0, 0, 0)
        {
            CameraZones = [new RoomCameraZoneExport(-4096, -4096, 0, 4096, view), new RoomCameraZoneExport(0, -4096, 4096, 4096, view)],
        };
        string c = WorldRoomsCodegen.GenerateDataSource("t", [r], []).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains("static const RoomCamZone s_Room0_CamZones[2] __attribute__((aligned(4))) = {", c, StringComparison.Ordinal);
        Assert.Contains("    { -4096, -4096, 0, 4096, { { {4096, 0, 0}, {0, 4096, 0}, {0, 0, 4096} }, { 0, 512, 3072 } } },", c, StringComparison.Ordinal);
        Assert.Contains(", 2, 0, s_Room0_CamZones, 0x00000000u, 0, 0, NULL, ", c, StringComparison.Ordinal);
        string sem = WorldRoomsCodegen.GenerateDataSource("t", [r with { CameraZones = [] }], []);
        Assert.Contains(", 0, 0, NULL, 0x00000000u, 0, 0, NULL, ", sem, StringComparison.Ordinal);
        Assert.Contains("const struct RoomCamZone *cam_zones;", WorldRoomsCodegen.CanonicalHeader, StringComparison.Ordinal);
        // um gatilho fora do int16 é recusado (o PS1 guarda o retângulo em 16 bits)
        var longe = r with { CameraZones = [new RoomCameraZoneExport(0, 0, 40000, 10, view)] };
        Assert.ThrowsAny<Exception>(() => WorldRoomsCodegen.GenerateDataSource("t", [longe], []));
    }
}
