using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Objetos prontos (etapa E): cada um fechado (toda aresta usada uma vez em cada sentido), com as faces para fora
/// (volume positivo), no chão (Y máximo = 0, Y para baixo), leve (poucos triângulos), aceitando textura (corte por
/// repetição) e exportável para o jogo; e pela interface, o menu Adicionar.
/// </summary>
public class PropsTests
{
    [Theory]
    [MemberData(nameof(Names))]
    public void PropIsClosedOutwardOnTheGroundAndLight(string name)
    {
        SceneMesh m = Props.Create(name);
        Assert.InRange(m.Triangles.Count, 8, 200); // a rampa (cunha fechada) tem 8
        // fechado: cada aresta (a→b) aparece uma vez e a contrária (b→a) também
        var edges = new Dictionary<(int, int), int>();
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (var e in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) }) edges[e] = edges.GetValueOrDefault(e) + 1;
        }
        Assert.All(edges, kv => Assert.Equal(1, kv.Value));
        Assert.All(edges.Keys, e => Assert.True(edges.ContainsKey((e.Item2, e.Item1)), $"{name}: aresta sem par (buraco)"));
        // faces para fora: volume (com sinal) positivo, e não há triângulo degenerado
        float vol = 0;
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            Assert.True(Vector3.Cross(b - a, c - a).Length() > 1e-6f, $"{name}: triângulo degenerado");
            vol += Vector3.Dot(a, Vector3.Cross(b, c)) / 6;
        }
        Assert.True(vol > 0, $"{name}: volume {vol} (faces para dentro?)");
        // no chão: o ponto mais baixo (maior Y) é 0; a laje de andar fica a 3 m de propósito (o piso do 2º andar)
        Assert.Equal(name == "Laje de andar" ? -2.8f : 0f, m.Positions.Max(p => p.Y), 4);
        // aceita textura: o corte por repetição de 1 m funciona
        Assert.NotEmpty(TexturePlan.MapMesh(m, null, 1f, 64, 64));
    }

    public static TheoryData<string> Names()
    {
        var d = new TheoryData<string>();
        foreach (var (n, _, _) in Props.All) d.Add(n);
        return d;
    }

    [Fact]
    public void UnknownPropIsRefused() => Assert.Throws<ArgumentException>(() => Props.Create("Disco voador"));
}

/// <summary>Objetos prontos pela interface: adicionar pelo Studio, pôr textura, exportar para o jogo e a foto da vitrine.</summary>
[Collection("Studio")]
public sealed class PropsUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public PropsUiTests()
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
    public void AddEveryPropTextureSomeAndExport()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 2: Corredor");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        int before = v.Scene.Objects.Count;

        // vitrine: os objetos em fila no corredor (2,5 m entre eles, duas fileiras)
        int i = 0;
        foreach (var (name, _, _) in Props.All)
        {
            v.Camera.Target = new Vector3(-6 + (i % 7) * 2, 0, 2 + (i / 7) * 5);
            SceneObject o = w.AddProp(name);
            Assert.Equal(ObjectKind.Scenery, o.Kind);
            Assert.Equal(0f, o.Position.Y);
            Assert.True(v.Scene.IsSelected(o.Id));
            i++;
        }
        Assert.Equal(before + Props.All.Length, v.Scene.Objects.Count);

        // textura em alguns (o selecionado é o último adicionado; seleciona a casa e a caixa)
        v.Scene.SelectOnly(v.Scene.Objects.Single(o => o.Name == "Casa pequena").Id);
        Assert.Equal(1, w.ApplyTexture("tijo"));
        v.Scene.SelectOnly(v.Scene.Objects.Single(o => o.Name == "Caixa").Id);
        Assert.Equal(1, w.ApplyTexture("made"));

        // a cena com todos os objetos exporta para o jogo (trocar de sala grava a cena da sala 2)
        combo.SelectedIndex = rooms.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        WorldBuildResult r = WorldBuilder.BuildIfPresent(_project)!;
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Contains(r.Rooms, room => room.Id == 2 && room.SceneryTriangles > 600);

        // vitrine numa cena avulsa (sem sala): todos em duas fileiras, a casa e a caixa com textura
        combo.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Empty(v.Scene.Objects);
        i = 0;
        foreach (var (name, _, _) in Props.All)
        {
            v.Camera.Target = new Vector3(-9f + (i % 5) * 4.5f, 0, (i / 5) * 5.5f);
            SceneObject o = w.AddProp(name);
            if (name == "Casa pequena") w.ApplyTexture("tijo");
            if (name == "Caixa") w.ApplyTexture("made");
            i++;
        }
        v.Scene.DeselectAll();
        v.Ps1Preview = false;
        v.FrameAll();
        v.Camera.Yaw = 200;
        v.Camera.Pitch = 30;
        v.Camera.Distance *= 0.8f;
        Assert.Equal(string.Empty, v.BudgetSummary); // cena avulsa: sem a regra da sala
        v.InvalidateVisual();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "objetos_prontos.png"));
        v.Ps1Preview = true;
        v.InvalidateVisual();
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "objetos_prontos_ps1.png"));
        w.Close();
    }
}
