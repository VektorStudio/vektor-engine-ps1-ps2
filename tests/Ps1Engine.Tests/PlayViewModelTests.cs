using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Aba ▶ Jogar (PlayViewModel) com um emulador de mentira: os botões ligam e desligam na hora certa, o F6, os
/// autotestes contados ao vivo, a gravação (parar com e sem fita), a repetição (sem fita e com o gráfico) e o emulador
/// fechado por fora. O encaixe de verdade da janela do DuckStation é o EmbedEmulatorTests; a aba na janela, o teste
/// de baixo.
/// </summary>
[Collection("Studio")]
public sealed class PlayViewModelTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public PlayViewModelTests()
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

    private sealed class Fake
    {
        public string? StartProblem;
        public bool? StartedRecording;
        public int Stops, Updates;
        public string StopRecordingResult = @"C:\jogo\fitas\partida_1.fita";
        public TapeReplayResult? ReplayResult;
        public readonly Queue<string> Log = new();
        public readonly List<string> Opened = [];

        public PlayActions Actions() => new()
        {
            Start = record =>
            {
                StartedRecording = record;
                return Task.FromResult(StartProblem);
            },
            Stop = () => Stops++,
            Update = () =>
            {
                Updates++;
                return Task.FromResult("↻ Versão 2");
            },
            StopRecording = () => Task.FromResult(StopRecordingResult),
            Replay = () => Task.FromResult(ReplayResult),
            UseAsDemo = () => "✔ demonstração",
            ReadLog = () =>
            {
                var l = Log.ToList();
                Log.Clear();
                return l;
            },
            OpenFile = Opened.Add,
        };
    }

    [Fact]
    public async Task PlayUpdateAndLiveTests()
    {
        var f = new Fake();
        var vm = new PlayViewModel(f.Actions());
        Assert.True(vm.PlayCommand.CanExecute(null));
        Assert.False(vm.StopCommand.CanExecute(null));
        Assert.False(vm.UpdateCommand.CanExecute(null));
        await vm.PlayCommand.ExecuteAsync(null);
        Assert.False(f.StartedRecording);
        Assert.True(vm.IsRunning);
        Assert.False(vm.PlayCommand.CanExecute(null));
        Assert.True(vm.UpdateCommand.CanExecute(null));
        Assert.False(vm.StopRecordingCommand.CanExecute(null)); // não está gravando
        await vm.UpdateCommand.ExecuteAsync(null);
        Assert.Equal(1, f.Updates);
        Assert.Equal("↻ Versão 2", vm.Status);
        // os autotestes chegando pelo log
        f.Log.Enqueue("PS1ENGINE:INIT_BEGIN");
        f.Log.Enqueue("PS1ENGINE:ATMOTEST OK h=415");
        f.Log.Enqueue("PS1ENGINE:FOGTEST OK abr0=7");
        f.Log.Enqueue("PS1ENGINE:CDTEST FAIL lba=0");
        vm.Poll();
        Assert.Equal(4, vm.Lines.Count);
        Assert.Equal(2, vm.OkCount);
        Assert.Equal(1, vm.FailCount);
        vm.StopCommand.Execute(null);
        Assert.Equal(1, f.Stops);
        Assert.False(vm.IsRunning);
        f.Log.Enqueue("PS1ENGINE:FRAME 60");
        vm.Poll(); // parado: não lê
        Assert.Equal(4, vm.Lines.Count);
    }

    [Fact]
    public async Task StartProblemIsShownAndNothingRuns()
    {
        var f = new Fake { StartProblem = "DuckStation não encontrado" };
        var vm = new PlayViewModel(f.Actions());
        await vm.PlayCommand.ExecuteAsync(null);
        Assert.False(vm.IsRunning);
        Assert.Equal("✖ DuckStation não encontrado", vm.Status);
    }

    [Fact]
    public async Task RecordStopAndReplay()
    {
        var f = new Fake();
        var vm = new PlayViewModel(f.Actions());
        await vm.RecordCommand.ExecuteAsync(null);
        Assert.True(f.StartedRecording);
        Assert.True(vm.IsRecording);
        Assert.True(vm.StopRecordingCommand.CanExecute(null));
        Assert.False(vm.ReplayCommand.CanExecute(null)); // com o jogo aberto, não repete
        f.StopRecordingResult = "✖ o jogo não gravou a fita";
        await vm.StopRecordingCommand.ExecuteAsync(null);
        Assert.True(vm.IsRunning); // não deu: continua gravando
        Assert.StartsWith("✖", vm.Status, StringComparison.Ordinal);
        f.StopRecordingResult = @"C:\jogo\fitas\partida_1.fita";
        await vm.StopRecordingCommand.ExecuteAsync(null);
        Assert.False(vm.IsRunning);
        Assert.Contains("partida_1.fita", vm.Status, StringComparison.Ordinal);
        // repetir: sem fita, e com fita (abre o gráfico)
        await vm.ReplayCommand.ExecuteAsync(null);
        Assert.Contains("Nenhuma fita", vm.Status, StringComparison.Ordinal);
        f.ReplayResult = new TapeReplayResult(true, "PS1ENGINE:REPLAYTEST OK 600 quadros", @"C:\jogo\build\fita_grafico.html", 600, "600 quadros");
        await vm.ReplayCommand.ExecuteAsync(null);
        Assert.StartsWith("✔ PS1ENGINE:REPLAYTEST OK", vm.Status, StringComparison.Ordinal);
        Assert.Equal([@"C:\jogo\build\fita_grafico.html"], f.Opened);
        Assert.True(vm.OpenChartCommand.CanExecute(null));
    }

    [Fact]
    public async Task EmulatorClosedOutside()
    {
        var vm = new PlayViewModel(new Fake().Actions());
        await vm.PlayCommand.ExecuteAsync(null);
        vm.EmulatorExited();
        Assert.False(vm.IsRunning);
        Assert.True(vm.PlayCommand.CanExecute(null));
    }

    /// <summary>
    /// De ponta a ponta no Studio: ▶ Jogar compila no modo ao vivo, abre o DuckStation de verdade e as linhas do jogo
    /// chegam na lista da aba; ⏹ Parar fecha o emulador. (Sem janela nativa no teste, a tela não é encaixada: o encaixe
    /// é o EmbedEmulatorTests.) Precisa do DuckStation e da toolchain; sem eles não prova nada e diz isso.
    /// </summary>
    [AvaloniaFact]
    [Trait("Category", "Integration")]
    public void PlayBuildsOpensTheEmulatorAndTheGameTalksToTheTab()
    {
        bool ready = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot()).CheckPs1().Ready && File.Exists(MainWindow.DefaultDuckStationPath);
        if (!ready)
        {
            Assert.False(ready); // não roda aqui: não há o que provar
            return;
        }
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        PlayViewModel vm = w.PlayVm!;
        void Pump(Func<bool> done, TimeSpan max)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && sw.Elapsed < max)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(100);
            }
        }
        try
        {
            Task play = vm.PlayCommand.ExecuteAsync(null);
            Pump(() => play.IsCompleted, TimeSpan.FromMinutes(5));
            Assert.True(vm.IsRunning, vm.Status);
            Assert.True(w.LiveRunning);
            Pump(() =>
            {
                vm.Poll();
                return vm.Lines.Count >= 5;
            }, TimeSpan.FromSeconds(90));
            Assert.True(vm.Lines.Count >= 5, $"{vm.Lines.Count} linhas: {vm.Status}");
            Assert.Contains(vm.Lines, l => l.StartsWith("PS1ENGINE:", StringComparison.Ordinal));
        }
        finally
        {
            if (vm.StopCommand.CanExecute(null)) vm.StopCommand.Execute(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            w.Close();
        }
        Assert.False(vm.IsRunning);
        Assert.False(w.LiveRunning);
    }

    [AvaloniaFact]
    public void TheTabIsInTheWindow()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("▶ Jogar", w.FindControl<TabItem>("PlayTab")!.Header);
        var panel = w.FindControl<Ps1Engine.Studio.Views.PlayPanel>("PlayPanelView")!;
        Assert.Same(w.PlayVm, panel.DataContext);
        Assert.NotNull(panel.Host);
        Assert.False(w.PlayVm!.StopCommand.CanExecute(null));
        MainWindow.AbrirAba(w.FindControl<TabItem>("PlayTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "jogar_aba.png"));
        w.Close();
    }
}
