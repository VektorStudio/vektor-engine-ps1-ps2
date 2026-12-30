using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Lanterna do jogador: a conta inteira (World.Flashlight, a mesma do room_render.c; o FLASHTEST compara com o PS1)
/// contra a fórmula em ponto flutuante, o roteiro (validação e C gerado), a ação de controle, a regra de peso e o painel.
/// </summary>
[Collection("Studio")]
public sealed class FlashlightTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public FlashlightTests()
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

    /// <summary>A fórmula em ponto flutuante: (1 − d²/r²) × cone(cos²), cone linear em cos² entre as bordas.</summary>
    private static double Reference(int range, int cosIn, int cosOut, int x, int y, int z)
    {
        double d2 = (double)x * x + (double)y * y + (double)z * z, r2 = (double)range * range;
        if (d2 >= r2 || z <= 0) return 0;
        double cos2 = z * (double)z / d2, ci2 = cosIn / 4096.0 * (cosIn / 4096.0), co2 = cosOut / 4096.0 * (cosOut / 4096.0);
        if (cos2 <= co2) return 0;
        double cone = cos2 >= ci2 ? 1 : (cos2 - co2) / (ci2 - co2);
        return cone * (1 - d2 / r2);
    }

    [Fact]
    public void IntegerMathFollowsTheFloatFormula()
    {
        var (range, cosIn, cosOut) = GameFlowCodegen.FlashParams(new GameFlowDef { FlashlightRange = 8, FlashlightAngle = 40 });
        Assert.Equal(8192, range);
        int lit = 0;
        for (int x = -6000; x <= 6000; x += 750)
        {
            for (int z = -2000; z <= 9000; z += 750)
            {
                foreach (int y in new[] { -900, 0, 700 })
                {
                    int got = Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, x, y, z);
                    double want = Reference(range, cosIn, cosOut, x, y, z) * 4096;
                    Assert.InRange(got, 0, 4096);
                    Assert.True(Math.Abs(got - want) <= 4096 * 0.04 + 16, $"({x},{y},{z}): inteiro {got}, flutuante {want:0}");
                    if (got > 0) lit++;
                }
            }
        }
        Assert.True(lit > 10);
        // atrás, além do alcance e fora do cone: nada
        Assert.Equal(0, Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 0, 0, -1000));
        Assert.Equal(0, Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 0, 0, range + 1));
        Assert.Equal(0, Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 4000, 0, 2000));
        // e olhando para o lado: gira junto
        int ahead = Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 300, 0, 3000);
        Assert.InRange(Flashlight.Intensity(0, 0, 0, 4096, 0, range, cosIn, cosOut, 3000, 0, -300), ahead - 4, ahead + 4); // arredondamento
    }

    /// <summary>
    /// 09/11/2026, o estilo 1 (a lanterna presa ao tronco): a abertura de 90 graus dá as bordas de 22,5 e 45 graus; o cone
    /// segue a tabela do refletor (o anel: a amostra 6 é mais fraca que a 5); a frente com a inclinação acende o chão à
    /// frente e embaixo, e a deitada quase não; no eixo, a queda pela distância é a da clássica (o inverso pronto erra pouco).
    /// </summary>
    [Fact]
    public void TheTorsoStyleUsesTheReflectorLutThePitchAndTheHalfInnerCone()
    {
        var (range, cosIn, cosOut) = GameFlowCodegen.FlashParams(new GameFlowDef { FlashlightRange = 5, FlashlightAngle = 90, FlashlightStyle = 1 });
        Assert.Equal(Flashlight.CosQ12(22.5), cosIn);
        Assert.Equal(Flashlight.CosQ12(45), cosOut);
        Assert.Equal(0, Flashlight.Refletor(0));
        Assert.Equal(4096, Flashlight.Refletor(4096));
        Assert.True(Flashlight.RefletorLut[6] < Flashlight.RefletorLut[5], "sem o anel do refletor");
        int fy = (int)Math.Round(Math.Sin(Math.PI / 6) * 4096), fz = (int)Math.Round(Math.Cos(Math.PI / 6) * 4096);
        int inclinada = Flashlight.Intensity(0, 0, 0, 0, fz, range, cosIn, cosOut, 0, 1200, 2000, fy, 1);
        int deitada = Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 0, 1200, 2000, 0, 1);
        Assert.True(inclinada > deitada, $"inclinada {inclinada}, deitada {deitada}");
        int eixo = Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 0, 0, 2000, 0, 1);
        int classica = Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, 0, 0, 2000, 0, 0);
        Assert.InRange(eixo, classica - 40, classica + 40);
    }

    [Fact]
    public void FlowValidatesGeneratesCheckDataAndControls()
    {
        Assert.Contains(new GameFlowDef { FlashlightRange = 40 }.Validate(null), p => p.StartsWith("lanterna: alcance", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { FlashlightAngle = 5 }.Validate(null), p => p.StartsWith("lanterna: abertura", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { FlashlightColor = [1, 2] }.Validate(null), p => p.StartsWith("lanterna: cor", StringComparison.Ordinal));
        var f = new GameFlowDef { FlashlightEnabled = true, FlashlightRange = 6, FlashlightAngle = 50, FlashlightColor = [200, 210, 220] };
        string c = GameFlowCodegen.Source(f);
        var (range, cosIn, cosOut) = GameFlowCodegen.FlashParams(f);
        // padrão: a sombra ligada e o funil no chão desligado (DT-445)
        Assert.Contains($"    1, 1, 200, 210, 220, 1, 0, 0,\n    {range}, {cosIn}, {cosOut},", c, StringComparison.Ordinal);
        f.FlashlightShadows = false;
        f.FlashlightFunnel = true;
        Assert.Contains("    1, 1, 200, 210, 220, 0, 1, 0,\n", GameFlowCodegen.Source(f), StringComparison.Ordinal);
        // 09/11/2026: o byte que sobrava (flash_pad) é o estilo da lanterna
        Assert.Contains("flash_shadows, flash_funnel, flash_estilo;", GameFlowCodegen.Header, StringComparison.Ordinal);
        f.FlashlightStyle = 1;
        Assert.Contains("    1, 1, 200, 210, 220, 0, 1, 1,\n", GameFlowCodegen.Source(f), StringComparison.Ordinal);
        Assert.Contains(new GameFlowDef { FlashlightStyle = 2 }.Validate(null), p => p.StartsWith("lanterna: o estilo", StringComparison.Ordinal));
        Assert.Contains("const FlashCheck g_FlashCheck[12] = {", c, StringComparison.Ordinal);
        var pts = Flashlight.CheckPoints(range);
        Assert.Contains(pts, p => Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, p.X, p.Y, p.Z) > 0);
        Assert.Contains(pts, p => Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, p.X, p.Y, p.Z) == 0);
        Assert.Contains("FlashCheck", GameFlowCodegen.Header, StringComparison.Ordinal);
        // a ação de controle no fim (a ordem é a do enum ACT_* do C)
        Assert.Equal("LANTERNA", GameControls.Actions[^3].Id); // depois dela, o PULAR e a FOTO
        Assert.Equal("L2", Assert.Single(GameControls.Actions[^3].DefaultButtons));
    }

    [Fact]
    public void BudgetAddsTheFlashlightCost()
    {
        var input = new BudgetInput { ProjectionH = 256 };
        for (int i = 0; i < 200; i++)
        {
            float x = i % 20 - 10, z = 4 + i / 20;
            input.RoomTriangles.Add((new(x, 0, z), new(x, -1, z), new(x + 1, 0, z)));
            input.RoomTriangles.Add((new(x, 0, z), new(x + 1, 0, z), new(x, -1, z))); // os dois sentidos: um fica de frente
            input.RoomTextured.Add(false);
            input.RoomTextured.Add(false);
        }
        int Lines(bool flash)
        {
            input.Flashlight = flash;
            string v = Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal)).Value;
            return int.Parse(v[1..v.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
        }
        int off = Lines(false), on = Lines(true);
        Assert.True(on > off, $"{off} -> {on}");
        Assert.Contains("lanterna", Ps1Budget.Evaluate(input).Single(r => r.Name.StartsWith("Processador", StringComparison.Ordinal)).Value, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void StudioPanelSavesTheFlashlight()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SetFlashPanel(true, 6.5, 50);
        Assert.True(w.ApplyFlashPanel());
        GameFlowDef saved = GameFlowDef.Load(_project);
        Assert.True(saved.FlashlightEnabled);
        Assert.Equal(6.5f, saved.FlashlightRange);
        Assert.Equal(50, saved.FlashlightAngle);
        w.SetFlashPanel(true, 6.5, 5); // abertura inválida: o roteiro recusa e nada muda
        Assert.False(w.ApplyFlashPanel());
        Assert.Equal(50, GameFlowDef.Load(_project).FlashlightAngle);
        // MVVM (T11.2): a tela mostra o view model e o que a pessoa muda nela grava
        var panel = w.GetLogicalDescendants().OfType<Ps1Engine.Studio.Views.FlashlightPanel>().Single();
        Assert.Same(w.FlashVm, panel.DataContext);
        var nums = panel.GetLogicalDescendants().OfType<NumericUpDown>().ToList();
        Assert.Equal(6.5m, nums[0].Value);
        Assert.Equal(50m, nums[1].Value);
        nums[1].Value = 70;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(70, GameFlowDef.Load(_project).FlashlightAngle);
        w.Close();
    }
}
