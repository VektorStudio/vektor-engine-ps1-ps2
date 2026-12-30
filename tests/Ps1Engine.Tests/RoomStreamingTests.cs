using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Carregamento por distância (mapas grandes): o exportador divide o cenário em células com TMD próprio, a tabela do C
/// leva as células, o raio e as texturas de cada uma, e a regra de peso confere as vagas da arena.
/// </summary>
public class RoomStreamingTests
{
    [Theory]
    [InlineData(0f, true)]
    [InlineData(4f, true)]
    [InlineData(12f, true)]
    [InlineData(30f, true)]
    [InlineData(3f, false)]
    [InlineData(31f, false)]
    public void LoadRadiusRange(float r, bool ok) => Assert.Equal(ok, WorldRoomDef.ValidateLoadRadius(r).Count == 0);

    [Fact]
    public void CellSideIsHalfTheRadiusWithinLimits()
    {
        Assert.Equal(6f, WorldRoomDef.CellMeters(12));
        Assert.Equal(2f, WorldRoomDef.CellMeters(4));
        Assert.Equal(15f, WorldRoomDef.CellMeters(30));
    }

    [Fact]
    public void AvenueExportsCellsWithTheirOwnTmdAndTextures()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            int start = c.IndexOf("s_Room3_Cells[20]", StringComparison.Ordinal);
            Assert.True(start >= 0, "a avenida (sala 4) tem 20 células");
            string[] lines = c[start..c.IndexOf("};", start, StringComparison.Ordinal)].Split('\n').Where(l => l.Contains("R04C", StringComparison.Ordinal)).ToArray();
            Assert.Equal(20, lines.Length);
            int chunkSum = 0, prev = 0;
            foreach (string l in lines)
            {
                string name = l[(l.IndexOf("MODELS", StringComparison.Ordinal) + 8)..l.IndexOf(".TMD", StringComparison.Ordinal)];
                Assert.True(File.Exists(Path.Combine(proj, "assets", "models", name.ToLowerInvariant() + ".tmd")), name);
                string[] f = l[(l.IndexOf('}') + 2)..].Trim().TrimEnd('}', ',', ' ').Split(',', StringSplitOptions.TrimEntries);
                int first = int.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture), count = int.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture);
                Assert.Equal(prev, first); // as faixas de pedaços seguem uma atrás da outra
                prev = first + count;
                chunkSum += count;
            }
            Assert.Equal(48, chunkSum); // 48 objetos de cenário (a câmera não conta)
            // células das casas usam a textura de tijolo (bit 1: a 0 é a da neblina em imagem da avenida), as outras nenhuma
            Assert.Contains(lines, l => l.Contains(", 2u,", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.Contains(", 0u,", StringComparison.Ordinal));
            // a avenida: raio 12 m (12288) e neblina 4–11 m; as outras salas continuam sem células
            // a textura da neblina em imagem (bit 0) fica sempre carregada
            Assert.Contains("s_Room3_Chunks, 4096, 11264, 20, s_Room3_Cells, 12288, 1u, 0, NULL, ", c, StringComparison.Ordinal);
            Assert.Contains("s_Room0_Chunks, 0, 0, 0, NULL, 0, 2u, 1, s_Room0_Interactions, ", c, StringComparison.Ordinal); // sala 1: a textura do baú (entidade) fica sempre
            Assert.Contains(r.Rooms, room => room.Id == 4 && room.SceneryTriangles > 1000);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void BudgetChecksTheArenaSlotsAndTheFog()
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        WorldRoomDef avenue = WorldFile.Load(WorldFile.PathIn(proj)).Rooms.Single(x => x.Id == 4);
        var doc = new SceneDocument();
        doc.ReplaceAll(SceneFile.Load(Path.Combine(proj, avenue.Scene)));
        BudgetInput input = Ps1Budget.FromScene(doc, 256, 0, Ps1Engine.Core.Textures.TexturePlan.Build(proj));
        Assert.Equal(48, input.SceneryObjects.Count);
        Assert.Equal(20, Ps1Budget.Cells(input.SceneryObjects, 12).Count); // as mesmas 20 células do exportador
        input.LoadRadiusMeters = 12;
        input.FogFarMeters = 11;
        BudgetRule rule = Ps1Budget.Evaluate(input).Single(r => r.Name == "Carregamento");
        Assert.Equal(BudgetLevel.Ok, rule.Level);
        Assert.Contains("20 células de 6 m", rule.Value, StringComparison.Ordinal);
        // raio menor que a neblina: as coisas aparecem do nada
        input.LoadRadiusMeters = 8;
        Assert.Equal(BudgetLevel.Aviso, Ps1Budget.Evaluate(input).Single(r => r.Name == "Carregamento").Level);
        // sem carregamento por distância: sem a regra
        input.LoadRadiusMeters = 0;
        Assert.DoesNotContain(Ps1Budget.Evaluate(input), r => r.Name == "Carregamento");
    }
}

/// <summary>O campo "carregar até (m)" no painel da sala.</summary>
[Collection("Studio")]
public sealed class RoomStreamingUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public RoomStreamingUiTests()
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
    public void LoadRadiusFieldSavesAndFeedsTheRule()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 4: Avenida");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var load = w.FindControl<TextBox>("VpRoomLoad")!;
        Assert.Equal("12", load.Text);
        Assert.Equal("4 11", w.FindControl<TextBox>("VpRoomFog")!.Text);
        Assert.Equal(BudgetLevel.Ok, w.RoomBudgetRules.Single(r => r.Name == "Carregamento").Level);

        load.Text = "3";
        Assert.False(w.ApplyRoomLoadRadius());
        Assert.Equal(12f, w.WorldFromGraph().Rooms.Single(r => r.Id == 4).LoadRadius);

        load.Text = "8";
        Assert.True(w.ApplyRoomLoadRadius());
        Assert.Equal(8f, w.WorldFromGraph().Rooms.Single(r => r.Id == 4).LoadRadius);
        Assert.Equal(BudgetLevel.Aviso, w.RoomBudgetRules.Single(r => r.Name == "Carregamento").Level); // menor que a neblina

        load.Text = "0";
        Assert.True(w.ApplyRoomLoadRadius());
        Assert.DoesNotContain(w.RoomBudgetRules, r => r.Name == "Carregamento");
        w.Close();
    }
}
