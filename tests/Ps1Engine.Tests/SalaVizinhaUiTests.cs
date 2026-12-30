using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 59 (a pendência do Viewport): com a porta sem tela de carregamento, a sala do outro lado aparece no Viewport,
/// deslocada para a porta de volta encaixar nesta, e não entra na cena aberta. Com a porta comum, nada aparece.
/// </summary>
[Collection("Studio")]
public sealed class SalaVizinhaUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public SalaVizinhaUiTests()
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
    public void TheRoomBehindTheSeamlessDoorShowsInTheViewport()
    {
        // a 1ª porta e a de volta sem tela de carregamento, as duas salas inteiras
        string path = WorldFile.PathIn(_project);
        WorldFile mundo = WorldFile.Load(path);
        WorldPortalDef ida = mundo.Portals.First();
        WorldPortalDef volta = mundo.Portals.FirstOrDefault(p => p.From == ida.To && p.To == ida.From) ?? new WorldPortalDef { From = ida.To, To = ida.From };
        if (!mundo.Portals.Contains(volta)) mundo.Portals.Add(volta);
        ida.Transition = volta.Transition = WorldPortalDef.TransitionSeamless;
        foreach (WorldRoomDef r in mundo.Rooms.Where(r => r.Id == ida.From || r.Id == ida.To)) r.LoadRadius = 0;
        mundo.Save(path);
        Assert.False(WorldBuilder.SeamlessLink(mundo, ida, []).Offset.All(v => v == 0), "a porta de teste tem de deslocar a sala");

        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.FindIndex(n => n.StartsWith($"Sala {ida.From}:", StringComparison.Ordinal));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, w.SalasVizinhasNoViewport);
        Assert.NotEmpty(v.ExtraItems);
        Assert.All(v.ExtraItems, i => Assert.Equal(Guid.Empty, i.Id)); // não dá para escolher
        Assert.DoesNotContain(v.Items, i => v.ExtraItems.Contains(i)); // e não entra na cena aberta

        // outra sala sem porta sem tela: nada a mais
        int outra = rooms.FindIndex(n => !n.StartsWith($"Sala {ida.From}:", StringComparison.Ordinal) && !n.StartsWith($"Sala {ida.To}:", StringComparison.Ordinal));
        if (outra >= 0)
        {
            combo.SelectedIndex = outra;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Empty(v.ExtraItems);
        }
        w.Close();
    }
}
