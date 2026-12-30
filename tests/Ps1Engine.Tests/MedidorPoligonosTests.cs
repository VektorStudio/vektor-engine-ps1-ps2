using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O medidor de polígonos (bloco 4 das ferramentas, 23/10): âmbar a partir de 2500 e vermelho a partir de 3000, a regra
/// no peso da sala e o medidor no cabeçalho do Viewport e no Game Director, com o número da sala aberta.
/// </summary>
[Collection("Studio")]
public sealed class MedidorPoligonosTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public MedidorPoligonosTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        _root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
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
    public void TheLimitsAreAmberAt2500AndRedAt3000()
    {
        Assert.Equal(BudgetLevel.Ok, Ps1Budget.NivelPoligonos(2499));
        Assert.Equal(BudgetLevel.Aviso, Ps1Budget.NivelPoligonos(2500));
        Assert.Equal(BudgetLevel.Aviso, Ps1Budget.NivelPoligonos(2999));
        Assert.Equal(BudgetLevel.Excesso, Ps1Budget.NivelPoligonos(3000));
        var input = new BudgetInput();
        for (int i = 0; i < 2600; i++) input.RoomTriangles.Add((default, default, default));
        input.Characters.Add(("Jogador", 450));
        Assert.Equal(3050, Ps1Budget.ContarPoligonos(input));
        BudgetRule r = Ps1Budget.Evaluate(input).Single(x => x.Name.StartsWith("Polígonos", StringComparison.Ordinal));
        Assert.Equal((BudgetLevel.Excesso, "3050 polígonos"), (r.Level, r.Value));
    }

    [AvaloniaFact]
    public void TheMeterShowsTheOpenRoomInTheViewportAndTheDirector()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var vp = w.FindControl<MedidorPoligonos>("VpMedidorPoligonos")!;
        var dir = w.FindControl<MedidorPoligonos>("DirectorMedidorPoligonos")!;
        w.StructureVm!.OpenRoomCommand.Execute(1u);                         // abre a sala 1 no Viewport (o botão do Director)
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1u, w.ViewportRoomId);
        Assert.True(vp.Poligonos > 0, $"medidor do Viewport: {vp.Poligonos}");
        Assert.Equal(vp.Poligonos, dir.Poligonos);
        Assert.Equal(Ps1Budget.NivelPoligonos(vp.Poligonos), vp.Nivel);
        Assert.Contains(w.RoomBudgetRules, x => x.Name.StartsWith("Polígonos", StringComparison.Ordinal) && x.Value == $"{vp.Poligonos} polígonos");
        w.Close();
    }
}
