using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Abertura em fases: validação, o C gerado (tabela de fases com a cor esperada no centro) e o editor do Studio.</summary>
[Collection("Studio")]
public sealed class SplashPhasesTests : IDisposable
{
    private static readonly int[] Blue = [0, 16, 64];
    private static readonly int[] Gray = [10, 20, 30];
    private readonly string _project;
    private readonly string _oldCwd;

    public SplashPhasesTests()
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
    public void ValidatesAndGeneratesThePhaseTable()
    {
        var f = new GameFlowDef();
        f.SplashPhases.Add(new SplashPhase { Color = [90, 0, 0], FadeIn = 20, Hold = 40, FadeOut = 20, Curve = SplashCurve.Suave });
        f.SplashPhases.Add(new SplashPhase { Color = [0, 16, 64], Sound = "MENUOK", Track = 3, Curve = SplashCurve.Linear });
        Assert.Empty(f.Validate(null).Where(p => p.Contains("fase", StringComparison.Ordinal)));
        string c = GameFlowCodegen.Source(f);
        Assert.Contains("static const SplashPhase s_SplashPhases[2] = {", c, StringComparison.Ordinal);
        Assert.Contains("{ NULL, NULL, 20, 40, 20, 90, 0, 0, 1, 0, 0, { 88, 0, 0 }, 0 },", c, StringComparison.Ordinal); // 90 em 15 bits = 88
        Assert.Contains("{ NULL, \"MENUOK\", 30, 90, 30, 0, 16, 64, 0, 3, 0, { 0, 16, 64 }, 0 },", c, StringComparison.Ordinal);
        Assert.Contains("    2,\n    s_SplashPhases,\n    \"CARREGANDO\",\n    20,\n    0, 1,", c.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("const struct SplashPhase *splash_phases;", GameFlowCodegen.Header, StringComparison.Ordinal);
        Assert.Contains("    0,\n    NULL,\n    \"CARREGANDO\",\n    20,\n    0, 1,", GameFlowCodegen.Source(new GameFlowDef()).Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);

        var bad = new GameFlowDef();
        bad.SplashPhases.Add(new SplashPhase { Hold = 0, Color = [300, 0, 0], Track = 1, Sound = "NAOEXISTE" });
        List<string> p = bad.Validate(null);
        Assert.Contains(p, x => x.Contains("fase 1 da abertura: ficar", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("cor de fundo", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("faixa de música", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("'NAOEXISTE'", StringComparison.Ordinal));
        for (int i = 0; i < 7; i++) bad.SplashPhases.Add(new SplashPhase());
        Assert.Contains(bad.Validate(null), x => x.Contains("no máximo 6 fases", StringComparison.Ordinal));

        // tela de carregamento: texto e quadros mínimos
        Assert.Contains(new GameFlowDef { LoadingMinFrames = 400 }.Validate(null), x => x.Contains("tela de carregamento", StringComparison.Ordinal));
        Assert.Contains("    \"AGUARDE\",\n    5,\n    0, 1,",GameFlowCodegen.Source(new GameFlowDef { LoadingText = "AGUARDE", LoadingMinFrames = 5 }).Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        // vai e volta pelo game_flow.json
        f.Save(_project);
        GameFlowDef back = GameFlowDef.Load(_project);
        Assert.Equal(2, back.SplashPhases.Count);
        Assert.Equal(SplashCurve.Linear, back.SplashPhases[1].Curve);
        Assert.Equal(Blue, back.SplashPhases[1].Color);
    }

    [AvaloniaFact]
    public void StudioEditsThePhases()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        int start = w.SplashPhaseItems.Count;
        w.AddSplashPhase();
        Assert.Equal(start + 1, w.SplashPhaseItems.Count);
        Assert.False(w.SetSplashPhases([.. w.SplashPhaseItems.Select(x => x with { Hold = 0 })], "teste")); // recusado: fica como estava
        Assert.True(w.SplashPhaseItems.All(x => x.Hold > 0));
        Assert.True(w.SetSplashPhases([.. w.SplashPhaseItems, new SplashPhase { Color = [10, 20, 30] }], "teste"));
        w.MoveSplashPhase(w.SplashPhaseItems.Count - 1, -1);
        Assert.Equal(Gray, w.SplashPhaseItems[^2].Color);
        w.RemoveSplashPhase(w.SplashPhaseItems.Count - 2);
        Assert.Equal(start + 1, w.SplashPhaseItems.Count);
        Assert.Equal(start + 1, GameFlowDef.Load(_project).SplashPhases.Count); // gravado no game_flow.json
        w.Close();
    }
}
