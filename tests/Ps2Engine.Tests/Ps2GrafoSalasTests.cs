using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>O grafo de salas do PS2: as caixas sem sobrepor, as portas quebradas e o clique que escolhe a sala.</summary>
[Collection("Ps2")]
public sealed class Ps2GrafoSalasTests
{
    private static SalaCena Sala(string nome, int objetos, params string[] destinos)
    {
        var s = new SalaCena { Nome = nome };
        for (int i = 0; i < objetos; i++) s.Objetos.Add(new ObjetoCena { Modelo = "caixa" });
        foreach (string d in destinos) s.Portas.Add(new PortaCena { Destino = d });
        return s;
    }

    [Fact]
    public void NodesNeverOverlap()
    {
        for (int n = 1; n <= 30; n++)
        {
            var salas = Enumerable.Range(0, n).Select(i => Sala("sala" + i, i % 4)).ToList();
            List<Ps2GrafoSalasControl.NoGrafo> nos = Ps2GrafoSalasControl.Montar(salas);
            Assert.Equal(n, nos.Count);
            for (int a = 0; a < nos.Count; a++)
                for (int b = a + 1; b < nos.Count; b++)
                {
                    var ra = new Rect(nos[a].X, nos[a].Y, Ps2GrafoSalasControl.LarguraNo, Ps2GrafoSalasControl.AlturaNo);
                    var rb = new Rect(nos[b].X, nos[b].Y, Ps2GrafoSalasControl.LarguraNo, Ps2GrafoSalasControl.AlturaNo);
                    Assert.False(ra.Intersects(rb), $"{n} salas: {nos[a].Nome} cobre {nos[b].Nome}");
                }
        }
    }

    [Fact]
    public void NodesCarryNameObjectsAndDoorTargets()
    {
        List<Ps2GrafoSalasControl.NoGrafo> nos = Ps2GrafoSalasControl.Montar([Sala("sala", 3, "porao", "porao", "quarto"), Sala("porao", 0, "sala")]);
        Assert.Equal("sala", nos[0].Nome);
        Assert.Equal(3, nos[0].Objetos);
        Assert.Equal(["porao", "quarto"], nos[0].Destinos); // duas portas para o porão: uma seta só
        Assert.Equal(["sala"], nos[1].Destinos);
    }

    [Fact]
    public void BrokenTargetsAreFoundAndGoodOnesAreNot()
    {
        List<SalaCena> salas =
        [
            Sala("sala", 2, "porao", "sotao"),
            Sala("porao", 1, "sala"),
            Sala("isolada", 5),
            Sala("quarto", 0, ""),
        ];
        List<string> q = Ps2GrafoSalasControl.DestinosQuebrados(salas);
        Assert.Equal(["sala → sotao", "quarto → " + Ps2GrafoSalasControl.SemDestino], q);
        Assert.DoesNotContain(q, l => l.Contains("porao", StringComparison.Ordinal));
        Assert.DoesNotContain(q, l => l.StartsWith("isolada", StringComparison.Ordinal)); // sala sem porta não é erro
    }

    [Fact]
    public void TargetNamesAreCaseSensitiveLikeTheSceneChecker()
    {
        Assert.Equal(["sala → Porao"], Ps2GrafoSalasControl.DestinosQuebrados([Sala("sala", 0, "Porao"), Sala("porao", 0)]));
    }

    [Fact]
    public void EmptyListDoesNotBreak()
    {
        Assert.Empty(Ps2GrafoSalasControl.Montar([]));
        Assert.Empty(Ps2GrafoSalasControl.DestinosQuebrados([]));
    }

    [AvaloniaFact]
    public void ClickingARoomRaisesTheEventWithItsName()
    {
        var grafo = new Ps2GrafoSalasControl();
        var w = new Window { Width = 900, Height = 600, Content = grafo };
        w.Show();
        grafo.Mostrar([]); // vazio também desenha
        w.CaptureRenderedFrame();
        grafo.Mostrar([Sala("sala", 2, "porao", "sotao"), Sala("porao", 1, "sala"), Sala("isolada", 0)]);
        Assert.Equal(3, grafo.Nos.Count);
        var escolhidas = new List<string>();
        grafo.SalaEscolhida += escolhidas.Add;

        Ps2GrafoSalasControl.NoGrafo porao = grafo.Nos.Single(n => n.Nome == "porao");
        var meio = new Point(porao.X + Ps2GrafoSalasControl.LarguraNo / 2, porao.Y + Ps2GrafoSalasControl.AlturaNo / 2);
        w.MouseDown(meio, MouseButton.Left); // o clique de verdade, pela janela
        w.MouseUp(meio, MouseButton.Left);
        Assert.Equal(["porao"], escolhidas);

        Assert.False(grafo.ClicarEm(new Point(1, 1))); // fora das caixas: nada
        Assert.Equal(["porao"], escolhidas);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_grafo_salas.png"));
        w.Close();
    }
}
