using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-75 (lado dos dados): zonas de perigo e inimigos das salas no rooms.json, no world_rooms_data.c e no
/// characters_data.c (perfil de cada personagem). O comportamento no PS1 é provado pelos autotestes do jogo
/// (LIFETEST, HAZARDTEST, ENEMYTEST) no gate do emulador.
/// </summary>
public class CombatDataTests
{
    private static string NewProject()
    {
        string dir = Path.Combine(Path.GetTempPath(), "combate_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "include"));
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        Directory.CreateDirectory(Path.Combine(dir, "scenes"));
        return dir;
    }

    [Fact]
    public void HazardsAreValidatedInRoomsJson()
    {
        string dir = NewProject();
        try
        {
            var w = new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "A" }] };
            w.Rooms[0].Hazards.Add(new WorldHazardDef { Min = [0, -1, 0], Max = [1, 0, 1], DamagePerSecond = 30, Kind = HazardKind.Acido });
            string path = WorldFile.PathIn(dir);
            w.Save(path);
            WorldHazardDef back = WorldFile.Load(path).Rooms[0].Hazards.Single();
            Assert.Equal((30, HazardKind.Acido), (back.DamagePerSecond, back.Kind));
            w.Rooms[0].Hazards[0].DamagePerSecond = 0;
            w.Save(path);
            Assert.Throws<InvalidDataException>(() => WorldFile.Load(path));
            w.Rooms[0].Hazards[0] = new WorldHazardDef { Min = [2, 0, 0], Max = [1, 0, 1] };
            w.Save(path);
            Assert.Throws<InvalidDataException>(() => WorldFile.Load(path));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void HazardsAndEnemiesGoToTheGameData()
    {
        string dir = NewProject();
        try
        {
            var doc = new SceneDocument();
            doc.Add(Primitives.Create("Plano"), "Piso");
            List<SceneObject> enemy = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(2, 0, 5)), "Inimigo");
            enemy[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, Health = 50, AttackDamage = 15 };
            enemy[0].RotationDegrees = new Vector3(0, 90, 0); // olhando para +X
            List<SceneObject> neutral = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(-2, 0, 5)), "Enfeite");
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            var world = new WorldFile { Title = "t", Rooms = [new WorldRoomDef { Id = 1, Name = "A", Scene = WorldRoomDef.DefaultScenePath(1), BoundsMin = [-4, -3, -1], BoundsMax = [4, 0, 9] }] };
            world.Rooms[0].Hazards.Add(new WorldHazardDef { Min = [-1, -0.5f, 2], Max = [1, 0, 3], DamagePerSecond = 25, Kind = HazardKind.Fogo });
            world.Save(WorldFile.PathIn(dir));

            WorldBuildResult r = WorldBuilder.Build(dir, world);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            string data = File.ReadAllText(Path.Combine(dir, "src", "world_rooms_data.c"));
            Assert.Contains("{ { {-1024, -512, 2048, 0}, {1024, 0, 3072, 0} }, 25, 1, 0 }", data);
            // só o inimigo, olhando para +X; o spawn padrão (1 ao mesmo tempo, 1 no total, ao entrar, volta sempre, 5 m, 2 s)
            Assert.Contains($"{{ \"{enemy[0].Name}\", {{2048, 0, 5120, 0}}, 4096, 0, 1, 1, 0, 255, 50, 2000, 0, 0 }}", data);
            Assert.DoesNotContain(neutral[0].Name + "\", {", data);
            Assert.Contains("1, s_Room0_Hazards, 1, s_Room0_Enemies, 0, NULL, ", data); // depois vêm a luz e os pedaços da sala
            string header = File.ReadAllText(Path.Combine(dir, "include", "world_rooms.h"));
            Assert.Contains("typedef struct RoomHazard {", header);
            Assert.Contains("typedef struct RoomEnemy {", header);

            // o modelo do inimigo vai para characters_data.c sem precisar gravar em characters/
            CharacterBuildResult c = CharacterBuilder.Build(dir);
            Assert.True(c.Ok, string.Join("\n", c.Problems));
            Assert.Single(c.Characters);
            string chars = File.ReadAllText(Path.Combine(dir, "src", "characters_data.c"));
            // perfil: papel 2 (inimigo), chão, vida 50, dano 15, golpe no quadro 6 (pose 3 a 15/s), 1,4 e 4 m/s, visão 8 m, alcance 1,2 m...
            Assert.Contains("{ 2, 0, 50, 15, 3, 1434, 4096, 8192, 1229, 1200, 0, 410, 922, 0 }", chars); // ..., sem veneno
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AccentedEnemyNameIsTheSameInBothGeneratedFiles()
    {
        string dir = NewProject();
        try
        {
            var doc = new SceneDocument();
            doc.AddGroup(CharacterPresets.Create("Cão monstro", new Vector3(0, 0, 3)), "Cão");
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            var world = new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "Sótão", Scene = WorldRoomDef.DefaultScenePath(1) }] };
            world.Save(WorldFile.PathIn(dir));
            Assert.True(WorldBuilder.Build(dir, world).Ok);
            Assert.True(CharacterBuilder.Build(dir).Ok);
            const string name = @"""C\303\243o monstro"""; // "Cão monstro" em UTF-8 escapado, nos dois arquivos
            Assert.Contains(name, File.ReadAllText(Path.Combine(dir, "src", "world_rooms_data.c")));
            Assert.Contains(name, File.ReadAllText(Path.Combine(dir, "src", "characters_data.c")));
            Assert.Contains(@"""S\303\263t\303\243o""", File.ReadAllText(Path.Combine(dir, "src", "world_rooms_data.c")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TooManyEnemiesOrBadProfileStopTheBuild()
    {
        string dir = NewProject();
        try
        {
            var doc = new SceneDocument();
            for (int i = 0; i <= WorldBuilder.MaxEnemiesPerRoom; i++)
            {
                List<SceneObject> e = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(i, 0, 0)), "x");
                e[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo };
            }
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            var world = new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "A", Scene = WorldRoomDef.DefaultScenePath(1) }] };
            WorldBuildResult r = WorldBuilder.Build(dir, world);
            Assert.Contains(r.Problems, p => p.Contains("inimigos", StringComparison.Ordinal));
            Assert.NotEmpty(new CharacterProfile { Health = 0 }.Validate());
            Assert.Empty(new CharacterProfile().Validate());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SpawnRulesGoToTheGameDataAndAreValidated()
    {
        // item 48d: as regras do perfil viram os campos do RoomEnemy; o "uma vez só" ganha um bit por inimigo no jogo todo
        string dir = NewProject();
        try
        {
            var doc = new SceneDocument();
            List<SceneObject> a = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(1, 0, 2)), "Onda");
            a[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, SpawnMax = 3, SpawnTotal = 5, SpawnNear = true, SpawnDistance = 4.5f, SpawnCooldown = 1.5f, SpawnOnce = true };
            List<SceneObject> b = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(-1, 0, 2)), "Guarda");
            b[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, SpawnMax = 4, SpawnTotal = 0 };
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            var doc2 = new SceneDocument();
            List<SceneObject> c = doc2.AddGroup(CharacterPresets.Create("Humano", new Vector3(0, 0, 3)), "Chefe");
            c[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, SpawnOnce = true };
            SceneFile.Save(doc2, Path.Combine(dir, "scenes", "sala_2.ps1scene.json"));
            var world = new WorldFile
            {
                Rooms = [new WorldRoomDef { Id = 1, Name = "A", Scene = WorldRoomDef.DefaultScenePath(1) }, new WorldRoomDef { Id = 2, Name = "B", Scene = WorldRoomDef.DefaultScenePath(2) }],
            };
            WorldBuildResult r = WorldBuilder.Build(dir, world);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            string data = File.ReadAllText(Path.Combine(dir, "src", "world_rooms_data.c"));
            Assert.Contains($"\"{a[0].Name}\", {{1024, 0, 2048, 0}}, 0, 4096, 3, 5, 1, 0, 45, 1500, 0, 0 }}", data); // o bit 0
            Assert.Contains($"\"{b[0].Name}\", {{-1024, 0, 2048, 0}}, 0, 4096, 4, 0, 0, 255, 50, 2000, 0, 0 }}", data); // sem fim, volta sempre
            Assert.Contains($"\"{c[0].Name}\", {{0, 0, 3072, 0}}, 0, 4096, 1, 1, 0, 1, 50, 2000, 0, 0 }}", data); // o bit 1, na outra sala
            // 3 + 4 = 7 ao mesmo tempo: passa de 6, avisa (não para o build)
            Assert.Contains(r.Log, l => l.Contains("até 7 inimigos ao mesmo tempo", StringComparison.Ordinal));
            Assert.Contains("uint8_t once_bit;", File.ReadAllText(Path.Combine(dir, "include", "world_rooms.h")));
            // o perfil recusa o que o jogo não aceita
            Assert.Contains(new CharacterProfile { SpawnMax = 9 }.Validate(), p => p.Contains("ao mesmo tempo", StringComparison.Ordinal));
            Assert.Contains(new CharacterProfile { SpawnOnce = true, SpawnTotal = 0 }.Validate(), p => p.Contains("uma vez só", StringComparison.Ordinal));
            Assert.NotEmpty(new CharacterProfile { SpawnCooldown = 61 }.Validate());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TheChosenColorVariationOfEachEnemyGoesToTheGameData()
    {
        // DT-232: a variação de cor escolhida no perfil do inimigo da sala vai para o RoomEnemy (0 = em roda, 1 = a base,
        // k + 1 = a variação k); uma variação que o personagem não tem para o build com o motivo
        string dir = NewProject();
        try
        {
            int[][] duas = [[0x804020, -1, -1, -1, -1], [0x204080, -1, -1, -1, -1]];
            var doc = new SceneDocument();
            List<SceneObject> a = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(1, 0, 2)), "Ruivo");
            a[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, Paletas = duas, SpawnPalette = 2 };
            List<SceneObject> b = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(-1, 0, 2)), "Basico");
            b[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, Paletas = duas, SpawnPalette = 0 };
            List<SceneObject> c = doc.AddGroup(CharacterPresets.Create("Humano", new Vector3(0, 0, 3)), "Roda");
            c[0].Profile = new CharacterProfile { Role = CharacterRole.Inimigo, Paletas = duas };
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            var world = new WorldFile { Rooms = [new WorldRoomDef { Id = 1, Name = "A", Scene = WorldRoomDef.DefaultScenePath(1) }] };
            WorldBuildResult r = WorldBuilder.Build(dir, world);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string data = File.ReadAllText(Path.Combine(dir, "src", "world_rooms_data.c"));
            Assert.Contains($"\"{a[0].Name}\", {{1024, 0, 2048, 0}}, 0, 4096, 1, 1, 0, 255, 50, 2000, 3, 0 }}", data);
            Assert.Contains($"\"{b[0].Name}\", {{-1024, 0, 2048, 0}}, 0, 4096, 1, 1, 0, 255, 50, 2000, 1, 0 }}", data);
            Assert.Contains($"\"{c[0].Name}\", {{0, 0, 3072, 0}}, 0, 4096, 1, 1, 0, 255, 50, 2000, 0, 0 }}", data);
            Assert.Contains("uint8_t palette;", File.ReadAllText(Path.Combine(dir, "include", "world_rooms.h")));
            // a variação 3 não existe (o personagem tem 2)
            a[0].Profile = a[0].Profile! with { SpawnPalette = 3 };
            SceneFile.Save(doc, Path.Combine(dir, "scenes", "sala_1.ps1scene.json"));
            WorldBuildResult r2 = WorldBuilder.Build(dir, world);
            Assert.Contains(r2.Problems, p => p.Contains("a variação de cor 3 não existe", StringComparison.Ordinal));
            Assert.NotEmpty(new CharacterProfile { SpawnPalette = -2 }.Validate());
            Assert.NotEmpty(new CharacterProfile { SpawnPalette = CharacterProfile.MaxPaletas + 1 }.Validate());
            Assert.Empty(new CharacterProfile { SpawnPalette = -1 }.Validate());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
