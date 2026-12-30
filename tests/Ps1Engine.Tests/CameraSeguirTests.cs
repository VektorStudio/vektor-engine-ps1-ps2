using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A câmera que segue o jogador e o modo foto no PS1 (DT-191): os limites do campo da sala, o C gerado (follow_dist e
/// follow_height no fim da RoomDefinition), a ação FOTO no mapa de controles e o campo "seguir" do painel da sala. A
/// conta da vista (o braço, o amortecimento, a órbita do modo foto) é provada no console pelo CAMSEGUETEST.
/// </summary>
public class CameraSeguirTests
{
    private static readonly string[] StartR1 = ["START", "R1"];

    [Theory]
    [InlineData(0f, 0f, 0, true)]      // sem câmera de seguir
    [InlineData(3.5f, 1.6f, 2, true)]
    [InlineData(1f, 0.3f, 2, true)]
    [InlineData(12f, 6f, 2, true)]
    [InlineData(0.5f, 1.6f, 2, false)]
    [InlineData(3.5f, 7f, 2, false)]
    [InlineData(3.5f, 0f, 1, false)]   // só um número
    public void OsLimitesDaCameraDeSeguir(float d, float h, int n, bool ok)
    {
        float[]? c = n == 0 ? null : n == 1 ? [d] : [d, h];
        Assert.Equal(ok, WorldRoomDef.ValidateFollow(c).Count == 0);
    }

    [Fact]
    public void OCabecalhoTemOsCamposNoFimEOsProjetosBatem()
    {
        Assert.Contains("uint16_t follow_dist, follow_height;\n", WorldRoomsCodegen.CanonicalHeader.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        foreach (string p in new[] { "MeuJogoPS1", "CasaFechada" })
        {
            string h = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", p, "include", "world_rooms.h"));
            Assert.Contains("uint16_t follow_dist, follow_height;", h, StringComparison.Ordinal);
        }
        // P07: o input_map.h é da engine única (engines/ps1), o mesmo para os dois jogos
        string im = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "include", "input_map.h"));
        Assert.Contains("ACT_PULAR, ACT_FOTO,", im, StringComparison.Ordinal);
    }

    [Fact]
    public void AAcaoFotoEAUltimaComStartMaisR1()
    {
        GameActionDef foto = GameControls.Actions[^1];
        Assert.Equal("FOTO", foto.Id);
        Assert.Equal(StartR1, foto.DefaultButtons);
        var (errors, _) = GameControls.Check(ControlsFile.Defaults());
        Assert.Empty(errors); // não colide com nenhuma outra ação
    }

    [Fact]
    public void AExportacaoLevaADistanciaEAAlturaEmUnidades()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            w.Rooms.Single(r => r.Id == 3).CameraSeguir = [3.5f, 1.6f];
            w.Save(path);
            Assert.Contains("\"cameraSeguir\"", File.ReadAllText(path), StringComparison.Ordinal);
            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            string sala3 = c.Split('\n').Single(l => l.StartsWith("    { 3, \"", StringComparison.Ordinal));
            Assert.Contains(", 3584, 1638, 0, 0, NULL, 0x00000000u, 0, 0, NULL, ", sala3, StringComparison.Ordinal); // + as câmeras com gatilho (nenhuma)
            string sala1 = c.Split('\n').Single(l => l.StartsWith("    { 1, \"", StringComparison.Ordinal));
            Assert.Contains(", 0, 0, 0, 0, NULL, 0x00000000u, 0, 0, NULL, ", sala1, StringComparison.Ordinal); // as outras salas seguem com a câmera fixa
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>O campo "seguir (m)" no painel da sala: grava, recusa o inválido e vazio volta à câmera fixa.</summary>
[Collection("Studio")]
public sealed class CameraSeguirUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public CameraSeguirUiTests()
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

    private static readonly float[] Seguir = [3.5f, 1.6f];

    [AvaloniaFact]
    public void OCampoSeguirGravaERecusaOInvalido()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 3: Rua");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var seg = w.FindControl<TextBox>("VpRoomFollow")!;
        Assert.Equal("", seg.Text);
        seg.Text = "0,5 1";
        Assert.False(w.ApplyRoomFollow());
        Assert.Null(w.WorldFromGraph().Rooms.Single(r => r.Id == 3).CameraSeguir);
        seg.Text = "3,5 1,6";
        Assert.True(w.ApplyRoomFollow());
        Assert.Equal(Seguir, w.WorldFromGraph().Rooms.Single(r => r.Id == 3).CameraSeguir!);
        seg.Text = "";
        Assert.True(w.ApplyRoomFollow());
        Assert.Null(w.WorldFromGraph().Rooms.Single(r => r.Id == 3).CameraSeguir);
        w.Close();
    }
}
