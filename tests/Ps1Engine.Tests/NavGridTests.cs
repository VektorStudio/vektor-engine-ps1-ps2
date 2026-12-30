using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Grade de navegação dos inimigos (NavLevels = nav.c do jogo): células bloqueadas pela colisão, campo de fluxo que
/// contorna obstáculos sem cortar quina, e o Studio mostrando a mesma grade que o PS1 mediu no hall (NAVTEST), com os
/// andares das peças de piso no Viewport.
/// </summary>
[Collection("Studio")]
public sealed class NavGridTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public NavGridTests()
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

    [Fact]
    public void PathGoesAroundTheWall()
    {
        // sala 6 x 6 m com uma parede de x 1..5 em z 2,8..3,2: do fundo (z 5) até a frente (z 1) tem de dar a volta
        RoomColliderExport wall = new(1024, 2867, 5120, 3277, -1843, 0, 0);
        NavLevels g = NavLevels.Build(0, 0, 6144, 6144, [wall]);
        Assert.Equal((12, 12), (g.Width, g.Height));
        Assert.Null(g.HeightAt(6, 5, 0));                    // célula (3,25 m; 2,75 m): encosta na parede com o raio
        Assert.Equal(0, g.HeightAt(0, 5, 0));                // a passagem livre em x 0..1
        Assert.True(g.BlockedCount > 0);
        g.SetGoal(8 * 512 + 256, 0, 2 * 512 + 256);
        Assert.NotEqual(NavLevels.Far, g.DistanceAt(8 * 512 + 256, 0, 10 * 512 + 256));
        Assert.Null(g.HeightAt(8, 5, 0)); // a linha reta (x = 8) passa pela parede: o caminho tem de contornar
        Assert.Null(g.HeightAt(8, 6, 0));
        var walk = g.Walk([wall], 8 * 512 + 256, 0, 10 * 512 + 256, 600);
        Assert.True(walk.Reached);
        // alvo encostado na parede: o caminho vai até a célula livre mais perto, como no jogo
        g.SetGoal(6 * 512 + 256, 0, 5 * 512 + 256);
        Assert.NotEqual(NavLevels.Far, g.DistanceAt(8 * 512 + 256, 0, 10 * 512 + 256));
        // sem caminho: uma parede de lado a lado separa as duas metades
        RoomColliderExport across = new(-1024, 2867, 7168, 3277, -1843, 0, 0);
        NavLevels closed = NavLevels.Build(0, 0, 6144, 6144, [across]);
        closed.SetGoal(8 * 512 + 256, 0, 2 * 512 + 256);
        Assert.Equal(NavLevels.Far, closed.DistanceAt(8 * 512 + 256, 0, 10 * 512 + 256));
        Assert.NotEmpty(g.BlockedRects());
    }

    [AvaloniaFact]
    public void StudioShowsTheSameGridTheGameMeasured()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SetShowNav(true);
        NavLevels g = w.LastNavGrid!;
        // o NAVTEST do emulador imprimiu "grade 16x28 (84 bloqueadas)" para o hall
        Assert.Equal((16, 28), (g.Width, g.Height));
        Assert.InRange(g.BlockedCount, 80, 88);
        var v = w.FindControl<Viewport3DControl>("Viewport3D");
        Assert.Contains(v!.Overlays, o => o.Label.StartsWith("🧭", StringComparison.Ordinal));
        w.SetShowNav(false);
        Assert.DoesNotContain(v.Overlays, o => o.Label.StartsWith("🧭", StringComparison.Ordinal));
        w.Close();
    }

    /// <summary>Uma laje de andar e a escada até ela: a prévia mostra o 2º nível (em cima da laje) e o seletor filtra.</summary>
    [AvaloniaFact]
    public void StudioShowsTheFloorsOfTheFloorPieces()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        v.Camera.Target = new System.Numerics.Vector3(0, 0, 8); // o meio do hall (sala 1: x -4..4, z -1..13)
        Core.Scene.SceneObject slab = w.AddProp("Laje de andar");
        Core.Scene.SceneObject stairs = w.AddProp("Escada até o andar");
        stairs.Position = new System.Numerics.Vector3(slab.Position.X, 0, slab.Position.Z - 2 - 3.6f); // termina na borda da laje
        w.SetShowNav(true);
        NavLevels g = w.LastNavGrid!;
        Assert.True(g.UsedLevels > 1);
        Assert.True(g.NodesAtLevel(1) > 0, "a laje vira um 2º lugar em pé em cima do chão");
        Assert.Contains(v.Overlays, o => o.Label == "🧭 andar" && o.Min.Y < -2.9f); // em cima da laje (3 m)
        var pick = w.FindControl<ComboBox>("VpNavLevel")!;
        Assert.True(pick.IsVisible);
        pick.SelectedIndex = 1; // só o nível 0 (térreo e degraus)
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(v.Overlays, o => o.Label == "🧭 andar" && o.Min.Y < -2.9f && o.Color == Avalonia.Media.Color.Parse("#A6E3A1"));
        w.SetShowNav(false);
        Assert.False(pick.IsVisible);
        w.Close();
    }
}
