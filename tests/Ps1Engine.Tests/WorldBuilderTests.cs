using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Capítulo 3 do Viewport 3D: a cena de cada sala vira dados do jogo (TMD, câmera, entidades, portais) em unidades
/// da GTE. Os testes conferem as contas que o C do jogo (room_render.c) assume.
/// </summary>
public class WorldBuilderTests
{
    /// <summary>GTE: v' = M·v + T (vetor-coluna, M em Q12, T em unidades).</summary>
    private static Vector3 ApplyGte(GteMatrix g, Vector3 v) => new(
        (g.M[0] * v.X + g.M[1] * v.Y + g.M[2] * v.Z) / 4096f + g.T[0],
        (g.M[3] * v.X + g.M[4] * v.Y + g.M[5] * v.Z) / 4096f + g.T[1],
        (g.M[6] * v.X + g.M[7] * v.Y + g.M[8] * v.Z) / 4096f + g.T[2]);

    [Fact]
    public void GteMatrixMatchesSystemNumerics()
    {
        Matrix4x4 n = Matrix4x4.CreateScale(1.5f) * Matrix4x4.CreateFromYawPitchRoll(0.7f, -0.3f, 0.2f) * Matrix4x4.CreateTranslation(1, -2, 3);
        GteMatrix g = WorldBuilder.ToGte(n);
        Assert.Equal(new[] { 1024, -2048, 3072 }, g.T);
        foreach (Vector3 v in new[] { new Vector3(1024, 0, 0), new Vector3(0, 512, -300), new Vector3(-700, 200, 900) })
        {
            // a translação da GTE já está em unidades; a de System.Numerics em metros
            Vector3 expected = Vector3.Transform(v / 1024f, n) * 1024f;
            Vector3 got = ApplyGte(g, v);
            Assert.True(Vector3.Distance(expected, got) < 3f, $"{expected} != {got}");
        }
    }

    [Fact]
    public void ScaleAboveEightTimesIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldBuilder.ToGte(Matrix4x4.CreateScale(9)));
    }

    [Fact]
    public void CameraViewPutsTheWorldInFrontOfTheLens()
    {
        // câmera 2 m atrás da origem, olhando para +Z: a origem fica 2 m à frente
        Matrix4x4 cam = Matrix4x4.CreateTranslation(0, -1, -2);
        GteMatrix view = WorldBuilder.ToGte(WorldBuilder.ViewFromCamera(cam));
        Vector3 o = ApplyGte(view, Vector3.Zero);
        Assert.Equal(new Vector3(0, 1024, 2048), o);
        // a escala da câmera não entra na vista
        GteMatrix scaled = WorldBuilder.ToGte(WorldBuilder.ViewFromCamera(Matrix4x4.CreateScale(3) * cam));
        Assert.Equal(view.M, scaled.M);
    }

    /// <summary>
    /// NCLIP da GTE (psx-spx): MAC0 = SX0*SY1 + SX1*SY2 + SX2*SY0 - SX0*SY2 - SX1*SY0 - SX2*SY1. O jogo desenha
    /// quando o resultado é NEGATIVO: confere que as faces dos primitivos voltadas para a câmera dão negativo.
    /// </summary>
    [Theory]
    [InlineData("Cubo")]
    [InlineData("Cilindro")]
    [InlineData("Esfera")]
    [InlineData("Plano")]
    public void FrontFacesGiveNegativeNclip(string prim)
    {
        SceneMesh m = Primitives.Create(prim);
        var camPos = new Vector3(0.3f, -1.2f, -4f); // na frente, um pouco acima (para cima é -Y)
        int front = 0;
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float facing = Vector3.Dot(normal, (a + b + c) / 3 - camPos);
            if (MathF.Abs(facing) < 1e-4f) continue;
            (float X, float Y) P(Vector3 v) { Vector3 r = v - camPos; return (r.X / r.Z * 256, r.Y / r.Z * 256); }
            var (sx0, sy0) = P(a);
            var (sx1, sy1) = P(b);
            var (sx2, sy2) = P(c);
            float mac0 = sx0 * sy1 + sx1 * sy2 + sx2 * sy0 - sx0 * sy2 - sx1 * sy0 - sx2 * sy1;
            if (facing < 0)
            {
                front++;
                Assert.True(mac0 < 0, $"{prim}: face da frente com NCLIP {mac0}");
            }
            else
            {
                Assert.True(mac0 > 0, $"{prim}: face de costas com NCLIP {mac0}");
            }
        }
        Assert.True(front > 0);
    }

    private static string NewProject()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mundo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "include"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        Directory.CreateDirectory(Path.Combine(dir, "scenes"));
        return dir;
    }

    private static WorldFile World(params WorldRoomDef[] rooms) => new() { Title = "teste", Rooms = [.. rooms] };

    [Fact]
    public void RoomSceneBecomesTmdCameraEntitiesAndPortals()
    {
        string dir = NewProject();
        try
        {
            var doc = new SceneDocument();
            SceneObject floor = doc.Add(Primitives.Create("Plano"), "Piso");
            floor.Scale = new Vector3(4, 1, 7); // 8 x 14 m: precisa ser dividido
            doc.Add(Primitives.Create("Cubo"), "Bau", new Vector3(2, -0.5f, 5), ObjectKind.Entity);
            SceneObject cam = doc.Add(Primitives.Create("Câmera"), "Camera", new Vector3(0, -2, -2), ObjectKind.Camera);
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            WorldFile world = World(
                new WorldRoomDef { Id = 1, Name = "Hall", Scene = WorldRoomDef.DefaultScenePath(1), BoundsMin = [-4, -3, -1], BoundsMax = [4, 0, 13] },
                new WorldRoomDef { Id = 2, Name = "Vazia" });
            world.Portals.Add(new WorldPortalDef { From = 1, To = 2, TriggerMin = [-1, -2, 12], TriggerMax = [1, 0, 13], Spawn = [0, 0, 0.5f] });

            WorldBuildResult r = WorldBuilder.Build(dir, world);

            Assert.True(r.Ok, string.Join("\n", r.Problems));
            RoomBuildInfo hall = r.Rooms.Single(x => x.Id == 1);
            Assert.True(hall.HasCamera);
            Assert.Equal(1, hall.Entities);
            Assert.True(hall.SceneryTriangles > 2, "o piso de 8 x 14 m tem que ser dividido");
            Assert.True(File.Exists(Path.Combine(dir, "assets", "models", "sala001.tmd")) || File.Exists(Path.Combine(dir, "assets", "models", "SALA001.tmd")));
            Assert.False(r.Rooms.Single(x => x.Id == 2).HasCamera);

            string data = File.ReadAllText(Path.Combine(dir, "src", "world_rooms_data.c"));
            Assert.Contains("SALA001.TMD;1", data);
            Assert.Contains("BAU.TMD;1", data);
            // limites e portal em unidades (1 m = 1024)
            Assert.Contains("{-4096, -3072, -1024, 0}, {4096, 0, 13312, 0}", data);
            Assert.Contains("{ {-1024, -2048, 12288, 0}, {1024, 0, 13312, 0} }, {0, 0, 512, 0}", data);
            // vista da câmera: a câmera em (0,-2,-2) leva a origem para (0, 2048, 2048)
            Assert.Contains("{ 0, 2048, 2048 }", data);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void RoomOverThePrimitiveBufferIsAProblem()
    {
        string dir = NewProject();
        try
        {
            var doc = new SceneDocument();
            SceneMesh big = Primitives.Create("Esfera");
            for (int i = 0; i * big.Triangles.Count <= WorldBuilder.MaxTrianglesPerFrame; i++)
            {
                doc.Add(big, $"Esfera{i}", new Vector3(i * 0.1f, 0, 0));
            }
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            WorldBuildResult r = WorldBuilder.Build(dir, World(new WorldRoomDef { Id = 1, Name = "Pesada", Scene = WorldRoomDef.DefaultScenePath(1) }));
            Assert.False(r.Ok);
            Assert.Contains(r.Problems, p => p.Contains("buffer de primitivas", StringComparison.Ordinal));
            Assert.False(r.Code.DataWritten, "com problema, o código do jogo não é regravado");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ProjectWithoutRoomsJsonIsLeftAlone()
    {
        string dir = NewProject();
        try
        {
            Assert.Null(WorldBuilder.BuildIfPresent(dir));
            File.WriteAllText(Path.Combine(dir, WorldFile.FileName), "{ isto não é json");
            WorldBuildResult? r = WorldBuilder.BuildIfPresent(dir);
            Assert.NotNull(r);
            Assert.False(r!.Ok);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
