using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O painel 🌄 na aba do Viewport, sem abrir o jogo: o que o usuário muda vai para a sala, e o inválido não entra.</summary>
[Collection("Studio")]
public sealed class AmbientacaoUiTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public AmbientacaoUiTests()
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

    [AvaloniaFact]
    public void OPainelPoeETiraDaSalaERecusaOInvalido()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        combo.SelectedIndex = (combo.ItemsSource as IEnumerable<string>)!.ToList().IndexOf("Sala 3: Rua");
        Dispatcher.UIThread.RunJobs();
        w.OnAmbientacaoClick(null, new Avalonia.Interactivity.RoutedEventArgs());
        Dispatcher.UIThread.RunJobs();
        var p = Assert.IsType<AmbientacaoPanel>(w.FindControl<ContentControl>("VpAmbientacao")!.Content);
        WorldRoomDef Sala() => w.WorldFromGraph().Rooms.Single(r => r.Id == 3);

        // pôr e tirar o clima, com o número exato
        p._clima.IsChecked = true;
        Assert.Equal(WeatherKind.Chuva, Sala().Clima!.Tipo);
        p._intensidade.Value = 83;
        Assert.Equal(83, Sala().Clima!.Intensidade);
        p._clima.IsChecked = false;
        Assert.Null(Sala().Clima);

        // a neblina: o que a engine recusa não entra, e o que estava fica
        p._neblina.IsChecked = true;
        float longe = Sala().FogFar;
        Assert.True(longe > 0);
        p._perto.Value = (decimal)longe;
        Assert.Contains("Não entrou", p._mensagem.Text, StringComparison.Ordinal);
        Assert.Equal(longe, Sala().FogFar);
        Assert.True(Sala().FogFar - Sala().FogNear >= 0.1f);

        // a receita pronta
        p._receita.SelectedItem = "Neve";
        p.AplicarReceita();
        Assert.Equal(WeatherKind.Neve, Sala().Clima!.Tipo);

        // tirar um objeto da sala é um passo de desfazer
        int antes = w.Scene.Objects.Count;
        Assert.True(p._lista.GetLogicalDescendants().OfType<Button>().Any(), "a sala tem objetos para tirar");
        Button tirar = p._lista.GetLogicalDescendants().OfType<Button>().First();
        tirar.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(w.Scene.Objects.Count < antes);
        w.Scene.Undo();
        Assert.Equal(antes, w.Scene.Objects.Count);

        string? fotos = Environment.GetEnvironmentVariable("VP_SHOTS");
        if (fotos != null)
        {
            Dispatcher.UIThread.RunJobs();
            using var img = w.CaptureRenderedFrame();
            img?.Save(Path.Combine(fotos, "ambientacao.png"));
        }
        w.Close();
    }
}
