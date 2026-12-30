using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Capítulo 3 do viewport pela interface: o mundo do projeto (rooms.json) aparece no Viewport, cada sala abre a
/// própria cena, limites e portais são editados no painel e desenhados, o papel do objeto (cenário, entidade,
/// câmera) e o passo do F5 que gera o mundo. Imagens em VP_SHOTS, se definido.
/// </summary>
[Collection("Studio")]
public sealed class ViewportWorldUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ViewportWorldUiTests()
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
            // o log do Studio pode ainda estar aberto; a pasta é temporária
        }
    }

    private static (MainWindow W, Viewport3DControl V) Open()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return (w, w.FindControl<Viewport3DControl>("Viewport3D")!);
    }

    private static void Shot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "mundo_" + name + ".png"));
    }

    private static void Enter(Window w, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    private static void Eq(float[] actual, float x, float y, float z)
    {
        Assert.Equal(x, actual[0], 4);
        Assert.Equal(y, actual[1], 4);
        Assert.Equal(z, actual[2], 4);
    }

    private WorldFile World() => WorldFile.Load(WorldFile.PathIn(_project));

    [AvaloniaFact]
    public void RoomsComeFromRoomsJsonAndEachRoomOpensItsScene()
    {
        var (w, v) = Open();
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var items = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        Assert.Contains("Sala 1: Hall Principal", items);
        Assert.Contains("Sala 2: Corredor", items);

        combo.SelectedIndex = items.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(1u, w.ViewportRoomId);
        Assert.Contains(v.Scene.Objects, o => o.Name == "Bau" && o.Kind == ObjectKind.Entity);
        Assert.Contains(v.Scene.Objects, o => o.Kind == ObjectKind.Camera);
        // caixas: limites da sala, portal para a sala 2 e a chegada de quem vem da sala 2
        Assert.Contains(v.Overlays, o => o.Label.Contains("limites", StringComparison.Ordinal) && o.Min == new Vector3(-4, -3, -1) && o.Max == new Vector3(4, 0, 13));
        Assert.Contains(v.Overlays, o => o.Label.Contains("Porta → Sala 2", StringComparison.Ordinal));
        Assert.Contains(v.Overlays, o => o.Marker == new Vector3(0, 0, 11));
        Assert.True(w.FindControl<StackPanel>("VpRoomPanel")!.IsVisible);
        string budget = w.FindControl<TextBlock>("VpRoomInfo")!.Text!;
        Assert.Contains("Peso no PS1", budget, StringComparison.Ordinal);
        Assert.Contains("Processador (vista do jogo)", budget, StringComparison.Ordinal);
        Assert.Contains("Buffer de primitivas", budget, StringComparison.Ordinal);
        Assert.Contains("Peso por categoria", budget, StringComparison.Ordinal);
        Assert.Contains("PS1 ", v.BudgetSummary, StringComparison.Ordinal); // resumo no canto do viewport
        Assert.Equal(10, w.RoomBudgetRules.Count); // + "Peso por categoria", "Placa de vídeo (GPU)" (DT-80) e "Polígonos" (23/10)
        Shot(w, "sala1_editor");
        Assert.True(w.ViewThroughGameCamera()); // o mesmo enquadramento do jogo (compare com jogo_quadro_240.png)
        Shot(w, "sala1_pela_camera_do_jogo");

        combo.SelectedIndex = items.IndexOf("Sala 2: Corredor");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(2u, w.ViewportRoomId);
        Assert.DoesNotContain(v.Scene.Objects, o => o.Name == "Bau");
        Assert.Equal((byte)3, v.Atmosphere!.Id); // atmosfera da sala 2 na prévia
        w.Close();
    }

    [AvaloniaFact]
    public void SwitchingRoomsSavesTheSceneOfTheRoom()
    {
        var (w, v) = Open();
        w.SwitchViewportRoom(1);
        int before = v.Scene.Objects.Count;
        w.AddPrimitive("Cubo");
        w.SwitchViewportRoom(2);
        Assert.Equal(before + 1, SceneFile.Load(Path.Combine(_project, "scenes", "sala_1.ps1scene.json")).Count);
        w.SwitchViewportRoom(1);
        Assert.Equal(before + 1, v.Scene.Objects.Count);
        w.Close();
    }

    [AvaloniaFact]
    public void BoundsAndPortalEditedInThePanelGoToRoomsJson()
    {
        var (w, v) = Open();
        w.SwitchViewportRoom(1);
        Enter(w, w.FindControl<TextBox>("VpRoomMin")!, "-5 -3,5 -1");
        Eq(World().Rooms.Single(r => r.Id == 1).BoundsMin, -5f, -3.5f, -1f);
        Assert.Contains(v.Overlays, o => o.Min == new Vector3(-5, -3.5f, -1));

        Enter(w, w.FindControl<TextBox>("VpPortalSpawn")!, "0.5 0 1");
        Eq(World().Portals.Single(p => p.From == 1 && p.To == 2).Spawn, 0.5f, 0f, 1f);

        // valor inválido não grava
        Enter(w, w.FindControl<TextBox>("VpRoomMax")!, "isto não é número");
        Eq(World().Rooms.Single(r => r.Id == 1).BoundsMax, 4f, 0f, 13f);

        // área do portal = caixa do objeto ativo
        SceneObject door = w.AddPrimitive("Cubo");
        door.Position = new Vector3(0, -1, 12.5f);
        door.Scale = new Vector3(1, 1, 0.5f);
        v.Scene.NotifyChanged();
        w.FindControl<Button>("BtnVpPortalFromObject")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        WorldPortalDef portal = World().Portals.Single(p => p.From == 1 && p.To == 2);
        Assert.Equal(-1f, portal.TriggerMin[0], 3);
        Assert.Equal(12f, portal.TriggerMin[2], 3);
        Assert.Equal(13f, portal.TriggerMax[2], 3);
        w.Close();
    }

    [AvaloniaFact]
    public void HazardZonesAreEditedDrawnAndExported()
    {
        var (w, v) = Open();
        w.SwitchViewportRoom(1);
        // a sala 1 do exemplo já tem a zona de fogo
        Assert.Contains(v.Overlays, o => o.Label.StartsWith("Perigo: Fogo 25/s", StringComparison.Ordinal));
        // zona nova na caixa do baú
        SceneObject chest = v.Scene.Objects.Single(o => o.Name == "Bau");
        v.Scene.SelectOnly(chest.Id);
        Assert.NotNull(w.AddHazard());
        Enter(w, w.FindControl<TextBox>("VpHazardDps")!, "40");
        w.FindControl<ComboBox>("VpHazardKind")!.SelectedIndex = (int)Ps1Engine.Core.World.HazardKind.Eletrico;
        Ps1Engine.Core.World.WorldHazardDef h = World().Rooms.Single(r => r.Id == 1).Hazards[^1];
        Assert.Equal((40, Ps1Engine.Core.World.HazardKind.Eletrico), (h.DamagePerSecond, h.Kind));
        Assert.Equal(0f, h.Max[1], 3); // desce até o chão para pegar os pés
        Assert.Contains(v.Overlays, o => o.Label == "Perigo: Elétrico 40/s");
        // valor inválido não grava
        Enter(w, w.FindControl<TextBox>("VpHazardDps")!, "0");
        Assert.Equal(40, World().Rooms.Single(r => r.Id == 1).Hazards[^1].DamagePerSecond);
        // vai para o jogo no F5
        Assert.True(w.BuildWorldFromEditors(_project)!.Ok);
        Assert.Contains(", 40, 4, 0 }", File.ReadAllText(Path.Combine(_project, "src", "world_rooms_data.c")), StringComparison.Ordinal);
        Shot(w, "zonas_de_perigo");
        w.Close();
    }

    [AvaloniaFact]
    public void ObjectRoleAndGameCamera()
    {
        var (w, v) = Open();
        w.SwitchViewportRoom(2);
        v.Camera.Target = new Vector3(0, -1, 4);
        v.Camera.Yaw = 20;
        v.Camera.Pitch = 10;
        v.Camera.Distance = 6;
        foreach (SceneObject c in v.Scene.Objects.Where(o => o.Kind == ObjectKind.Camera).ToList()) v.Scene.SetKind(c.Id, ObjectKind.Scenery);
        SceneObject cam = w.AddGameCameraFromView();
        Assert.Equal(ObjectKind.Camera, v.Scene.Find(cam.Id)!.Kind); // o desfazer devolve cópias: busca pelo id
        Vector3 eye = v.Camera.Eye, fwd = v.Camera.Basis().Forward;
        // a câmera do jogo olha para onde a vista olhava
        Vector3 camFwd = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, v.Scene.WorldMatrix(cam)));
        Assert.True(Vector3.Distance(fwd, camFwd) < 1e-3f, $"{fwd} != {camFwd}");
        Assert.True(Vector3.Distance(eye, cam.Position) < 1e-3f);

        // ver pela câmera do jogo: a vista volta a sair do mesmo ponto, para o mesmo lado
        v.Camera.Yaw = -70;
        v.Camera.Target = Vector3.Zero;
        Assert.True(w.ViewThroughGameCamera());
        Assert.True(Vector3.Distance(eye, v.Camera.Eye) < 1e-2f, $"{eye} != {v.Camera.Eye}");
        Assert.True(Vector3.Distance(fwd, v.Camera.Basis().Forward) < 1e-3f);
        Assert.True(v.Ps1Preview);
        Shot(w, "sala2_pela_camera_do_jogo");

        // papel pelo painel
        var kind = w.FindControl<ComboBox>("VpObjKind")!;
        v.Scene.SelectOnly(cam.Id);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal((int)ObjectKind.Camera, kind.SelectedIndex);
        kind.SelectedIndex = (int)ObjectKind.Entity;
        Assert.Equal(ObjectKind.Entity, cam.Kind);
        Assert.Equal("Mudar tipo", v.Scene.Undo());
        Assert.Equal(ObjectKind.Camera, v.Scene.Find(cam.Id)!.Kind); // o desfazer devolve cópias: busca pelo id
        w.Close();
    }

    [AvaloniaFact]
    public void F5WorldStepWritesTheGameData()
    {
        var (w, v) = Open();
        w.SwitchViewportRoom(1);
        SceneObject chest2 = w.AddPrimitive("Cubo");
        v.Scene.SetKind(chest2.Id, ObjectKind.Entity);
        v.Scene.Rename(chest2.Id, "Caixote");
        WorldBuildResult? r = w.BuildWorldFromEditors(_project);
        Assert.NotNull(r);
        Assert.True(r!.Ok, string.Join("\n", r.Problems));
        string data = File.ReadAllText(Path.Combine(_project, "src", "world_rooms_data.c"));
        Assert.Contains("SALA001.TMD;1", data);
        Assert.Contains("CAIXOTE.TMD;1", data); // a entidade nova virou dado do jogo
        Assert.Equal(3, r.Rooms.Single(x => x.Id == 1).Entities); // baú, mesa e o caixote novo
        Assert.True(File.Exists(Path.Combine(_project, "assets", "models", "caixote.tmd")) || File.Exists(Path.Combine(_project, "assets", "models", "CAIXOTE.tmd")));
        w.Close();
    }
}
