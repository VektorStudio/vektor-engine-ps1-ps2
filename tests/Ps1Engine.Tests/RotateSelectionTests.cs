using Avalonia.LogicalTree;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Girar a seleção por graus (caixa 0–360° e botões ±1°/±90° no painel de propriedades): todos os selecionados giram
/// no eixo escolhido, o ângulo fica em [0, 360), um filho com o pai selecionado não gira duas vezes, e Ctrl+Z desfaz.
/// </summary>
[Collection("Studio")]
public sealed class RotateSelectionTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public RotateSelectionTests()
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
    public void CoreRotatesAllSelectedWrapsAndSkipsSelectedChildren()
    {
        var doc = new SceneDocument();
        SceneObject wall = doc.Add(Primitives.Cube(1), "Parede");
        SceneObject bottle = doc.Add(Primitives.Cube(1), "Garrafa");
        SceneObject cap = doc.Add(Primitives.Cube(1), "Tampa");
        cap.ParentId = bottle.Id;
        bottle.RotationDegrees = new Vector3(0, 350, 0);
        doc.SelectOnly(wall.Id);
        doc.SelectAll();
        Assert.Equal(2, doc.RotateSelected(1, 15, absolute: false)); // a tampa vai junto com a garrafa
        Assert.Equal(15f, wall.RotationDegrees.Y, 3);
        Assert.Equal(5f, bottle.RotationDegrees.Y, 3);             // 350 + 15 = 365 → 5
        Assert.Equal(0f, cap.RotationDegrees.Y, 3);
        Assert.Equal(2, doc.RotateSelected(1, 90, absolute: true));
        Assert.All(new[] { wall, bottle }, o => Assert.Equal(90f, o.RotationDegrees.Y, 3));
        doc.RotateSelected(0, -1, absolute: false);
        Assert.Equal(359f, wall.RotationDegrees.X, 3);
        Assert.Equal(0f, SceneDocument.WrapDegrees(360));
        Assert.Equal(270f, SceneDocument.WrapDegrees(-90));
        doc.Undo();
        Assert.Equal(0f, doc.Objects.Single(o => o.Name == "Parede").RotationDegrees.X, 3);
        Assert.Equal(0, doc.RotateSelected(3, 10, false)); // eixo inválido
    }

    [AvaloniaFact]
    public void StudioBoxAndButtonsRotateTheSelection()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        SceneObject a = w.AddPrimitive("Cubo");
        SceneObject b = w.AddPrimitive("Esfera");
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        v.Scene.SelectAll();
        w.RotateAxis = 1;
        Assert.Equal(2, w.RotateSelection(45, absolute: true));
        Assert.Equal(45m, w.RotateBoxValue);
        w.RotateSelection(1, absolute: false);
        w.RotateSelection(1, absolute: false);
        Assert.Equal(47f, a.RotationDegrees.Y, 3);
        Assert.Equal(47f, b.RotationDegrees.Y, 3);
        Assert.Equal(47m, w.RotateBoxValue);
        w.RotateSelection(-90, absolute: false);
        Assert.Equal(317f, a.RotationDegrees.Y, 3);
        v.Scene.Undo();
        Assert.Equal(47f, v.Scene.Find(a.Id)!.RotationDegrees.Y, 3);

        // MVVM (T11.2): a tela é a RotatePanel; os botões e a caixa dela giram a seleção
        var panel = w.GetLogicalDescendants().OfType<Ps1Engine.Studio.Views.RotatePanel>().Distinct().Single();
        Assert.Same(w.RotateVm, panel.DataContext);
        v.Scene.SelectAll();
        w.RotateVm!.Refresh();
        Button plus1 = panel.GetLogicalDescendants().OfType<Button>().Distinct().Single(x => x.Name == "RotPlus1");
        plus1.Command!.Execute(plus1.CommandParameter);
        Assert.Equal(48f, v.Scene.Find(a.Id)!.RotationDegrees.Y, 3);
        Assert.Equal(48m, w.RotateBoxValue);
        Button minus90 = panel.GetLogicalDescendants().OfType<Button>().Distinct().Single(x => x.Name == "RotMinus90");
        minus90.Command!.Execute(minus90.CommandParameter);
        Assert.Equal(318f, v.Scene.Find(b.Id)!.RotationDegrees.Y, 3);
        var box = panel.GetLogicalDescendants().OfType<NumericUpDown>().Distinct().Single(x => x.Name == "RotAngleBox");
        box.Value = 10; // digitar na caixa: todos no ângulo
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(10f, v.Scene.Find(a.Id)!.RotationDegrees.Y, 3);
        Assert.Equal(10f, v.Scene.Find(b.Id)!.RotationDegrees.Y, 3);
        w.Close();
    }

    [Fact]
    public void ViewModelRotatesWithoutAWindow()
    {
        var doc = new SceneDocument();
        SceneObject wall = doc.Add(Primitives.Cube(1), "Parede");
        doc.SelectOnly(wall.Id);
        var msgs = new List<string>();
        var vm = new Ps1Engine.Studio.ViewModels.RotateViewModel((ax, d, abs) => doc.RotateSelected(ax, d, abs),
            () => (doc.SelectedObjects.Count(), doc.SelectedObjects.FirstOrDefault()?.RotationDegrees), msgs.Add);
        Assert.True(vm.HasSelection);
        vm.StepCommand.Execute("−1"); // o sinal de menos dos botões
        Assert.Equal(359f, wall.RotationDegrees.Y, 3);
        Assert.Equal(359m, vm.Angle);
        vm.AxisIndex = 0; // outro eixo: a caixa mostra o ângulo nele
        Assert.Equal(0m, vm.Angle);
        vm.Angle = 30;
        Assert.Equal(30f, wall.RotationDegrees.X, 3);
        Assert.Contains("em 30° no eixo X", msgs[^1], StringComparison.Ordinal);
        doc.DeselectAll();
        vm.Refresh();
        Assert.False(vm.HasSelection);
        Assert.Equal(0, vm.Rotate(5, false));
    }
}
