using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Colisão automática, terreno do piso, sons por terreno e os ajustes de tom.</summary>
public class CollisionTests
{
    private static SceneObject Prop(string name, Vector3 pos, ObjectKind kind = ObjectKind.Scenery) =>
        new() { Name = name, Mesh = Props.Create(name), Position = pos, Kind = kind };

    private static List<ColliderBox> Boxes(IReadOnlyList<SceneObject> objs, IReadOnlyCollection<(Vector3, Vector3)>? open = null) =>
        RoomCollision.Colliders(objs, o => o.LocalMatrix, open ?? [], _ => 0);

    private static bool Blocked(List<ColliderBox> boxes, float x, float z) =>
        boxes.Any(b => x > b.Min.X && x < b.Max.X && z > b.Min.Z && z < b.Max.Z);

    [Fact]
    public void DoorwayStaysOpenAndWallsBlock()
    {
        List<ColliderBox> boxes = Boxes([Prop("Parede com porta", Vector3.Zero)]);
        Assert.True(Blocked(boxes, -1.2f, 0), "caixas: " + string.Join(" | ", boxes.Select(b => $"{b.Min.X:0.00},{b.Min.Z:0.00}..{b.Max.X:0.00},{b.Max.Z:0.00} y {b.Min.Y:0.00}..{b.Max.Y:0.00}")));  // parede à esquerda do vão
        Assert.True(Blocked(boxes, 1.2f, 0));   // à direita
        Assert.False(Blocked(boxes, 0, 0));     // o vão (1 m, a verga fica acima de 1,8 m)
        // o jogador (raio 0,25 m) passa pelo vão andando em +Z, sem ser empurrado para o lado mais que um pouco
        float x = 0, z = -1;
        for (int i = 0; i < 40; i++)
        {
            z += 0.05f;
            (x, z) = RoomCollision.Resolve(boxes, x, z, RoomCollision.PlayerRadius);
        }
        Assert.True(z > 0.8f, $"passou pelo vão: x={x} z={z}; caixas: " + string.Join(" | ", boxes.Select(b => $"{b.Min.X:0.00},{b.Min.Z:0.00}..{b.Max.X:0.00},{b.Max.Z:0.00}")));
        Assert.InRange(x, -0.2f, 0.2f);
    }

    [Fact]
    public void FloorCeilingTreeTableAndModes()
    {
        var floor = new SceneObject { Name = "Piso", Mesh = Primitives.Plane(2), Scale = new Vector3(4, 1, 4) };
        var ceiling = new SceneObject { Name = "Teto", Mesh = Primitives.Plane(2), Position = new Vector3(0, -2.8f, 0), Scale = new Vector3(4, 1, 4) };
        Assert.Empty(Boxes([floor, ceiling])); // piso e teto não bloqueiam
        List<ColliderBox> table = Boxes([Prop("Mesa", Vector3.Zero)]);
        Assert.True(Blocked(table, 0, 0));      // a mesa bloqueia
        // árvore: o tronco bloqueia, a copa (acima da cabeça) não
        List<ColliderBox> tree = Boxes([Prop("Árvore", Vector3.Zero)]);
        Assert.True(Blocked(tree, 0, 0));
        Assert.False(Blocked(tree, 1.2f, 0));
        // modos: atravessável nunca bloqueia; sólido usa a caixa inteira (até o teto)
        SceneObject wall = Prop("Parede com porta", Vector3.Zero);
        wall.Collision = CollisionMode.Atravessavel;
        Assert.Empty(Boxes([wall]));
        ceiling.Collision = CollisionMode.Solido;
        Assert.Single(Boxes([ceiling]));
    }

    [Fact]
    public void SolidUsesTheConvexFootprintWhenTheObjectIsTurned()
    {
        // um bloco de 2 x 0,4 m girado 45 graus: a caixa alinhada teria ~1,7 x 1,7 m; o envelope convexo fica na tira
        SceneObject bar = new() { Name = "Bancada", Mesh = Primitives.Cube(1), Scale = new Vector3(2f, 1f, 0.4f), RotationDegrees = new Vector3(0, 45, 0), Collision = CollisionMode.Solido };
        List<ColliderBox> boxes = Boxes([bar]);
        Assert.True(boxes.Count > 1);
        // (os pontos no meio das células de 10 cm: na linha entre duas caixas o Blocked, estrito, não conta)
        Assert.True(Blocked(boxes, 0.05f, 0.05f));
        Assert.True(Blocked(boxes, 0.55f, -0.55f) ^ Blocked(boxes, 0.55f, 0.55f)); // a tira vai numa diagonal só
        Assert.False(Blocked(boxes, 0.75f, 0.75f) && Blocked(boxes, 0.75f, -0.75f));
        // reto: a caixa exata, uma só
        bar.RotationDegrees = Vector3.Zero;
        Assert.Single(Boxes([bar]));
        Assert.Equal(4, RoomCollision.HullXZ([new(0, 0, 0), new(1, 5, 0), new(1, 0, 1), new(0, 0, 1), new(0.5f, 0, 0.5f)]).Count);
        Assert.Equal(1f, RoomCollision.AreaXZ(RoomCollision.HullXZ([new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1)])), 3);
    }

    [Fact]
    public void PortalAreasAreFreeAndItemsComeWithTheirBox()
    {
        // uma porta (objeto) dentro da área do portal não bloqueia: o jogador chega nela para apertar o botão
        SceneObject door = Prop("Porta", new Vector3(0, 0, 4));
        Assert.True(Blocked(Boxes([door]), 0, 4));
        Assert.False(Blocked(Boxes([door], [(new Vector3(-0.6f, -2, 3.6f), new Vector3(0.6f, 0, 4.4f))]), 0, 4));
        // o item: a caixa leva o número do item (some quando ele é pego)
        SceneObject key = new() { Name = "Chave", Mesh = Primitives.Cube(2), Position = new Vector3(0, -0.8f, 0), Scale = new Vector3(0.1f), Kind = ObjectKind.Entity };
        List<ColliderBox> boxes = RoomCollision.Colliders([key], o => o.LocalMatrix, [], o => o.Name == "Chave" ? (byte)3 : (byte)0);
        Assert.All(boxes, b => Assert.Equal(3, b.ItemId));
    }

    [Fact]
    public void IntegerResolveMatchesTheMeterResolve()
    {
        List<ColliderBox> boxes = Boxes([Prop("Parede com porta", Vector3.Zero), Prop("Mesa", new Vector3(0, 0, -2)), Prop("Barril", new Vector3(2, 0, -2))]);
        List<RoomColliderExport> units = [.. boxes.Select(b => new RoomColliderExport(U(b.Min.X), U(b.Min.Z), U(b.Max.X), U(b.Max.Z), U(b.Min.Y), U(b.Max.Y), 0))];
        var rnd = new Random(7);
        for (int i = 0; i < 300; i++)
        {
            float x = (float)(rnd.NextDouble() * 6 - 3), z = (float)(rnd.NextDouble() * 6 - 4);
            var (mx, mz) = RoomCollision.Resolve(boxes, x, z, 0.25f);
            var (ux, uz) = RoomCollision.ResolveUnits(units, U(x), U(z), 0, 256);
            Assert.InRange(ux - mx * 1024, -8, 8);
            Assert.InRange(uz - mz * 1024, -8, 8);
        }
        static int U(float m) => (int)MathF.Round(m * 1024);
    }

    [Fact]
    public void SurfacesFromTextureAndFromTheObject()
    {
        var wood = new SceneObject { Name = "Piso", Mesh = Primitives.Plane(2), Scale = new Vector3(2, 1, 2), Texture = new Ps1Engine.Core.Textures.ObjectTexture("made", 1) };
        var rug = new SceneObject { Name = "Tapete", Mesh = Primitives.Plane(2), Scale = new Vector3(0.5f, 1, 0.5f), Surface = SurfaceKind.Carpete };
        var wall = new SceneObject { Name = "Parede", Mesh = Props.Create("Parede"), Texture = new Ps1Engine.Core.Textures.ObjectTexture("tijo", 1) };
        List<SurfaceBox> s = RoomCollision.Surfaces([wood, rug, wall], o => o.LocalMatrix);
        Assert.Contains(s, x => x.Kind == SurfaceKind.Madeira && x.Name == "Piso");
        Assert.Contains(s, x => x.Kind == SurfaceKind.Carpete);
        Assert.DoesNotContain(s, x => x.Name == "Parede"); // parede não é piso
        Assert.Equal(SurfaceKind.Grama, RoomCollision.FromTexture("gram"));
        Assert.Equal(SurfaceKind.Automatico, RoomCollision.FromTexture("xyz"));
    }

    [Fact]
    public void TerrainSoundsAndPitchSettings()
    {
        foreach (SurfaceKind k in Enum.GetValues<SurfaceKind>().Where(k => k != SurfaceKind.Automatico))
        {
            var (walk, run) = GameSounds.TerrainSlots(k);
            foreach (string id in new[] { walk, run })
            {
                SoundSlot slot = GameSounds.Slots.Single(x => x.Id == id);
                Assert.True(("M_" + id).Length <= 8, id); // nome 8.3 do CD
                short[] pcm = SoundSynth.Generate(slot.Synth);
                Assert.True(pcm.Max(v => Math.Abs((int)v)) > 20000, $"{id} tem som");
                Assert.Equal(60, slot.Variation);
            }
        }
        Assert.Equal(("PASSO", "CORRER"), GameSounds.TerrainSlots(SurfaceKind.Automatico));
        // os terrenos soam diferentes entre si (não é o mesmo som com outro nome)
        Assert.NotEqual(SoundSynth.Generate("passo_madeira"), SoundSynth.Generate("passo_metal"));
        // tom e variação no sounds.json: fora da faixa é recusado
        string dir = Directory.CreateTempSubdirectory("snd_").FullName;
        try
        {
            SoundsFile f = SoundsFile.Defaults();
            f.Slots["TIRO"].Pitch = 13;
            f.Save(dir);
            Assert.Throws<InvalidDataException>(() => SoundsFile.LoadOrDefaults(dir));
            f.Slots["TIRO"].Pitch = -3;
            f.Slots["TIRO"].Variation = 500;
            f.Save(dir);
            Assert.Throws<InvalidDataException>(() => SoundsFile.LoadOrDefaults(dir));
            f.Slots["TIRO"].Variation = 120;
            f.Save(dir);
            Assert.Equal(-3, SoundsFile.LoadOrDefaults(dir).Slots["TIRO"].Pitch);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void BuildWritesCollidersSurfacesPitchAndTheCheck()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            SoundsFile s = SoundsFile.LoadOrDefaults(proj);
            s.Slots["PASSO"].Pitch = 12; // uma oitava acima: o PS1 toca com o dobro da taxa
            s.Save(proj);
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains("static const RoomCollider s_Room0_Colliders[", c, StringComparison.Ordinal);
            Assert.Contains("const CollisionCheck g_CollisionCheck[4] = {", c, StringComparison.Ordinal);
            Assert.Contains(r.Log, l => l.Contains("colisão automática", StringComparison.Ordinal));
            SoundBuildResult sb = GameSounds.Build(proj);
            Assert.True(sb.Ok, string.Join("; ", sb.Problems));
            string bank = File.ReadAllText(Path.Combine(proj, "src", "sound_bank_data.c"));
            Assert.Contains("{ \"PASSO\", \"\\\\ASSETS\\\\AUDIO\\\\M_PASSO.VAG;1\", 44100, 55,", bank, StringComparison.Ordinal); // 22050 x 2
            Assert.Contains("\"PMAD\"", bank, StringComparison.Ordinal);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Colisão e terreno pela interface do Viewport.</summary>
[Collection("Studio")]
public sealed class CollisionUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public CollisionUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void ToggleShowsBoxesAndObjectFieldsChangeCollisionAndSurface()
    {
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(1);
        var vp = w.FindControl<Viewport3DControl>("Viewport3D")!;
        w.SetShowColliders(true);
        Assert.True(w.LastColliderCount > 10);
        Assert.Contains(vp.Overlays, o => o.Label.StartsWith("🧱", StringComparison.Ordinal));
        int before = w.LastColliderCount;
        // um objeto da sala vira atravessável: as caixas dele somem (e o desfazer volta)
        SceneObject wall = w.Scene.Objects.First(o => w.CurrentColliders().Any(b => b.Name == o.Name) && o.Kind == ObjectKind.Scenery);
        w.Scene.SelectOnly(wall.Id);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.FindControl<ComboBox>("VpObjCollision")!.SelectedIndex = (int)CollisionMode.Atravessavel;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(CollisionMode.Atravessavel, w.Scene.Find(wall.Id)!.Collision);
        Assert.True(w.LastColliderCount < before);
        w.Scene.Undo();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(CollisionMode.Automatico, w.Scene.Find(wall.Id)!.Collision);
        // terreno do objeto e da sala
        w.FindControl<ComboBox>("VpObjSurface")!.SelectedIndex = (int)SurfaceKind.Metal;
        Assert.Equal(SurfaceKind.Metal, w.Scene.Find(wall.Id)!.Surface);
        w.FindControl<ComboBox>("VpRoomSurface")!.SelectedIndex = (int)SurfaceKind.Terra;
        Assert.Equal(SurfaceKind.Terra, w.WorldFromGraph().Rooms.Single(r => r.Id == 1).Surface);
        w.SetShowColliders(false);
        Assert.DoesNotContain(vp.Overlays, o => o.Label.StartsWith("🧱", StringComparison.Ordinal));
        w.Close();
    }

    /// <summary>As peças de piso nascem com a colisão "Piso"; as caixas de chão aparecem em verde no Viewport.</summary>
    [AvaloniaFact]
    public void FloorPiecesStartAsFloorAndShowGreenBoxes()
    {
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(1);
        var vp = w.FindControl<Viewport3DControl>("Viewport3D")!;
        SceneObject stairs = w.AddProp("Escada até o andar");
        Assert.Equal(CollisionMode.Piso, stairs.Collision);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal((int)CollisionMode.Piso, w.FindControl<ComboBox>("VpObjCollision")!.SelectedIndex);
        Assert.Equal(CollisionMode.Automatico, w.AddProp("Caixa").Collision);
        w.SetShowColliders(true);
        Assert.Equal(12, w.CurrentColliders().Count(b => b.Walk && b.Name == stairs.Name));
        Assert.Contains(vp.Overlays, o => o.Label.StartsWith("🧱", StringComparison.Ordinal) && o.Color == Avalonia.Media.Color.Parse("#A6E3A1"));
        w.Close();
    }
}
