using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Input;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Aba Controles pela interface: apertar botões no controle desenhado, ver a animação, trocar botões, analógico, salvar.</summary>
[Collection("Studio")]
public sealed class ControlsUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ControlsUiTests()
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
    public void PadSimulatesTheGameAndBindingsAreEditedAndSaved()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.InitControlsTab();
        var pad = w.FindControl<PadView>("CtlPad")!;

        // clicar em R2 e depois em ✕ no desenho: mira e atira
        pad.ClickAt(PadView.CenterOf(PadButton.R2));
        Assert.Equal("mirar", w.StickClip);
        pad.ClickAt(PadView.CenterOf(PadButton.Cross));
        Assert.Equal("atirar", w.StickClip);
        Assert.Contains("Atirar", w.FindControl<TextBlock>("CtlPadInfo")!.Text, StringComparison.Ordinal);
        pad.ClickAt(PadView.CenterOf(PadButton.R2)); // solta o R2: atirar só mirando
        Assert.Equal("parado", w.StickClip);

        // ▶ de "Correr": aperta andar + correr
        w.ShowAction(GameControls.ActionIndex("CORRER"));
        Assert.Equal(PadButton.Up | PadButton.Circle, pad.Pressed);
        Assert.Equal("correr", w.StickClip);
        Assert.NotNull(w.StickPoseNow);
        w.AdvanceStick(5);
        Assert.Contains("quadro 5", w.FindControl<StickFigureView>("CtlFigure")!.Caption, StringComparison.Ordinal);

        // analógico: com o controle no modo digital, inclinar não anda; com ANALOG ligado, anda
        pad.ReleaseAll();
        pad.SetStick(0, 128, 60);
        Assert.Equal("parado", w.StickClip);
        pad.ClickAt(new Avalonia.Point(220, 122)); // botão ANALOG
        Assert.True(pad.AnalogMode);
        Assert.Equal("andar", w.StickClip);
        pad.SetStick(0, 128, 0);
        Assert.Equal("correr", w.StickClip);
        // desligar o analógico no projeto: o jogo ignora
        w.FindControl<CheckBox>("CtlAnalog")!.IsChecked = false;
        Assert.Equal("parado", w.StickClip);
        Assert.False(w.GameControlsFile.Analog.Enabled);
        w.FindControl<CheckBox>("CtlAnalog")!.IsChecked = true;

        // zona morta inválida recusada
        w.FindControl<TextBox>("CtlDeadzone")!.Text = "90";
        Assert.False(w.ApplyDeadzoneField());
        w.FindControl<TextBox>("CtlDeadzone")!.Text = "20";
        Assert.True(w.ApplyDeadzoneField());

        // conflito: correr no R2 (que é mirar) não salva
        w.SetControlBinding("CORRER", "R2", null);
        Assert.Contains("✖", w.FindControl<TextBlock>("CtlProblems")!.Text, StringComparison.Ordinal);
        Assert.False(w.SaveControls());
        // trocar: pular no CIRCULO (que o correr deixou) e correr no TRIANGULO (que era do pular): sem conflito
        w.SetControlBinding("PULAR", "CIRCULO", null);
        w.SetControlBinding("CORRER", "TRIANGULO", null);
        Assert.StartsWith("✔", w.FindControl<TextBlock>("CtlProblems")!.Text, StringComparison.Ordinal);
        pad.ReleaseAll();
        pad.Pressed = PadButton.Up | PadButton.Triangle;
        Assert.Equal("correr", w.StickClip);
        Assert.Equal(PadButton.Triangle, pad.Highlight);

        Assert.True(w.SaveControls());
        ControlsFile saved = ControlsFile.LoadOrDefaults(_project);
        Assert.Equal(["TRIANGULO"], saved.Bindings["CORRER"]);
        Assert.Equal(["CIRCULO"], saved.Bindings["PULAR"]);
        Assert.Equal(20, saved.Analog.DeadzonePercent);
        string c = File.ReadAllText(Path.Combine(_project, "src", "controls_data.c"));
        Assert.Contains("PAD_TRIANGLE, /* ACT_CORRER", c, StringComparison.Ordinal);
        Assert.Contains("25, /* zona morta (20%) */", c, StringComparison.Ordinal);

        // foto da aba
        MainWindow.AbrirAba(w.FindControl<TabItem>("CtlTab"));
        pad.Pressed = PadButton.R2 | PadButton.Cross;
        w.AdvanceStick(3);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "controles_aba.png"));
        w.Close();
    }
}
