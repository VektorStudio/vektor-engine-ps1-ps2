using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Roteiro do jogo: validação, texto para a fonte da BIOS, o C gerado e a geração junto com as salas.</summary>
public class GameFlowTests
{
    [Fact]
    public void BiosFontTextHasNoAccents()
    {
        Assert.Equal("ACAO E CORACAO", GameFlowDef.ForBiosFont("AÇÃO E CORAÇÃO"));
        Assert.Equal("voce saiu!", GameFlowDef.ForBiosFont("você saiu!"));
        Assert.Equal("seta ?", GameFlowDef.ForBiosFont("seta →"));
    }

    [Fact]
    public void TheVersionGoesToTheHeaderTheFileAndTheValidation()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ps1versao_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var f = new GameFlowDef { Version = "1.0.3" };
            Assert.Equal("V1.0.3 E1.0 2026-10-27", GameFlowCodegen.VersionText(dir, f, new DateTime(2026, 10, 27))); // fora do git: sem o commit; ENG1: a engine 1.0
            GameFlowCodegen.WriteToProject(dir, f);
            string h = File.ReadAllText(Path.Combine(dir, "include", "versao.h"));
            string txt = File.ReadAllText(Path.Combine(dir, "output", "VERSAO.txt")).Trim();
            Assert.Contains($"#define JOGO_VERSAO \"{txt}\"", h, StringComparison.Ordinal);
            Assert.StartsWith("V1.0.3 ", txt, StringComparison.Ordinal);
            Assert.DoesNotContain(f.Validate(null), x => x.Contains("versão", StringComparison.Ordinal));
            Assert.Contains(new GameFlowDef { Version = "1.0 beta!" }.Validate(null), x => x.Contains("versão", StringComparison.Ordinal));
            Assert.Contains(new GameFlowDef { Version = "1.2.3.4.5.6.7" }.Validate(null), x => x.Contains("versão", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ValidationChecksTextsRoomAndArea()
    {
        var world = new WorldFile { Rooms = [new WorldRoomDef { Id = 1 }] };
        var f = new GameFlowDef { EndingRoom = 1 };
        Assert.Empty(f.Validate(world));
        Assert.Contains(new GameFlowDef { Title = "" }.Validate(world), p => p.Contains("título vazio", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { Title = new string('A', 35) }.Validate(world), p => p.Contains("36 colunas", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { EndingRoom = 9 }.Validate(world), p => p.Contains("não existe", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { EndingRoom = 1, EndingMin = [1, 0, 1], EndingMax = [0, 0, 0] }.Validate(world), p => p.Contains("mínimo menor", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { EndingRoom = 1, EndingSeconds = 1 }.Validate(world), p => p.Contains("2 a 30 segundos", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { EndingRoom = 1, EndingLines = [] }.Validate(world), p => p.Contains("1 a 12 linhas", StringComparison.Ordinal));
        Assert.Empty(new GameFlowDef { EndingRoom = 0, EndingSeconds = 0 }.Validate(world)); // sem final: nada do final é conferido
    }

    [Fact]
    public void SourceHasTheScreensAndTheAreaInUnits()
    {
        string c = GameFlowCodegen.Source(new GameFlowDef
        {
            Title = "MANSÃO", PressStart = "APERTE START", Footer = "2026", EndingRoom = 4,
            EndingMin = [-1.5f, -2, 18], EndingMax = [1.5f, 0, 20], EndingLines = ["FIM \"DE\" JOGO", ""], EndingSeconds = 5,
        });
        Assert.Contains("\"MANS\\303\\203O\",", c, StringComparison.Ordinal); // UTF-8 (o jogo tira o acento para a BIOS)
        Assert.Contains("\"FIM \\\"DE\\\" JOGO\",", c, StringComparison.Ordinal);
        Assert.Contains("{ {-1536, -2048, 18432, 0}, {1536, 0, 20480, 0} },", c, StringComparison.Ordinal);
        Assert.Contains("    2,\n    s_EndingLines,\n    5,\n    {0, 0, 8192, 0},\n    NULL,\n", c, StringComparison.Ordinal); // + posição inicial (0, 0, 8 m) e sem abertura do estúdio
        // sem final: 0 linhas
        Assert.Contains("    0,\n    s_EndingLines,", GameFlowCodegen.Source(new GameFlowDef()), StringComparison.Ordinal);
    }

    [Fact]
    public void BuildGeneratesTheFlowWithTheRoomsAndRefusesABadOne()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "game_flow_data.c"));
            Assert.Contains("\"MANSAO (EXEMPLO)\"", c, StringComparison.Ordinal);
            Assert.Contains("const GameFlow g_GameFlow", c, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(proj, "include", "game_flow.h")));
            Assert.Contains(r.Log, l => l.Contains("final na sala 4", StringComparison.Ordinal));

            GameFlowDef f = GameFlowDef.Load(proj);
            f.EndingRoom = 77;
            f.Save(proj);
            WorldBuildResult bad = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(bad.Ok);
            Assert.Contains(bad.Problems, p => p.Contains("sala do final (77)", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Submódulo 6 do Game Director e o botão "Área do final = objeto ativo" do Viewport.</summary>
[Collection("Studio")]
public sealed class GameFlowUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public GameFlowUiTests()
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
    public void FlowPanelAndEndingFromTheViewport()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        MainWindow.AbrirAba(w.FindControl<TabItem>("DirectorAbaRoteiro")); // Diretor › Game Director › Roteiro (DSU8 b)
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Same(w.FindControl<TabItem>("TabGameDirector"), w.AbaAtual);
        Assert.True(w.FindControl<TabItem>("DirectorAbaRoteiro")!.IsSelected);
        Assert.False(w.FindControl<TabItem>("DirectorAbaAbertura")!.IsSelected);
        Assert.Equal("MANSAO (EXEMPLO)", w.FindControl<TextBox>("FlowTitleBox")!.Text);
        Assert.Equal("Sala 4: Avenida", w.FindControl<ComboBox>("FlowEndingRoomCombo")!.SelectedItem as string);
        Assert.Contains("APERTE START", w.FindControl<TextBlock>("FlowPreviewText")!.Text, StringComparison.Ordinal);

        // texto com acento: gravado como está, a prévia mostra sem acento
        w.FindControl<TextBox>("FlowTitleBox")!.Text = "A MANSÃO";
        w.FindControl<TextBox>("FlowEndingSecondsBox")!.Text = "1";
        Assert.False(w.ApplyFlowFields()); // 1 s é pouco
        w.FindControl<TextBox>("FlowEndingSecondsBox")!.Text = "5";
        Assert.True(w.ApplyFlowFields());
        Assert.Equal("A MANSÃO", GameFlowDef.Load(_project).Title);
        Assert.Equal(5, GameFlowDef.Load(_project).EndingSeconds);
        Assert.Contains("A MANSAO", w.FindControl<TextBlock>("FlowPreviewText")!.Text, StringComparison.Ordinal);

        // a tela de carregamento (achado da auditoria de 2026-10-17: estava no game_flow.json sem nenhum campo na tela)
        Assert.Equal(GameFlowDef.Load(_project).LoadingText, w.FindControl<TextBox>("FlowLoadingTextBox")!.Text);
        w.FindControl<TextBox>("FlowLoadingTextBox")!.Text = "AGUARDE";
        w.FindControl<TextBox>("FlowLoadingFramesBox")!.Text = "999";
        Assert.False(w.ApplyFlowFields()); // passa de 300 quadros
        w.FindControl<TextBox>("FlowLoadingFramesBox")!.Text = "45";
        Assert.True(w.ApplyFlowFields());
        Assert.Equal(("AGUARDE", 45), (GameFlowDef.Load(_project).LoadingText, GameFlowDef.Load(_project).LoadingMinFrames));

        // outro submódulo esconde o roteiro
        MainWindow.AbrirAba(w.FindControl<TabItem>("DirectorAbaMenu"));
        Assert.False(w.FindControl<TabItem>("DirectorAbaRoteiro")!.IsSelected);

        // Viewport: o final passa a ser o baú da sala 1
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(w.SetEndingFromActiveObject()); // nada ativo
        SceneObject chest = v.Scene.Objects.First(o => o.Kind == ObjectKind.Entity);
        v.Scene.SelectOnly(chest.Id);
        Assert.True(w.SetEndingFromActiveObject());
        GameFlowDef saved = GameFlowDef.Load(_project);
        Assert.Equal(1u, saved.EndingRoom);
        Assert.Equal(0f, saved.EndingMax[1]); // pés no chão
        Assert.Contains(v.Overlays, o => o.Label == "Final do jogo");
        w.Close();
    }

    [Fact]
    public void CorpseVanishTimeGoesToTheCAndIsRefusedOutOfRange()
    {
        // Q5 (28/11): os segundos até o corpo sumir no lugar do 1º byte que sobrava depois do pulo (o tamanho não muda)
        var f = new GameFlowDef { CorpoSomeSegundos = 4 };
        Assert.Contains("1, 4, { 0, 0 },", GameFlowCodegen.Source(f), StringComparison.Ordinal);
        Assert.Contains("uint8_t jump_enabled, corpo_some_s, jump_pad[2];", GameFlowCodegen.Header, StringComparison.Ordinal);
        Assert.Equal(4, f.Clone().CorpoSomeSegundos);
        Assert.DoesNotContain(f.Validate(null), p => p.Contains("corpo", StringComparison.Ordinal));
        f.CorpoSomeSegundos = 121;
        Assert.Contains(f.Validate(null), p => p.Contains("o corpo que some", StringComparison.Ordinal));
    }
}
