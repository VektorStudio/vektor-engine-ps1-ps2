using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Ps1Engine.Studio;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Ps1Engine.Tests.StudioHeadlessApp))]

namespace Ps1Engine.Tests;

/// <summary>Studio sem janela real (Avalonia.Headless): permite clicar nos controles por automação (DT-32).</summary>
public static class StudioHeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Abre o MainWindow numa pasta temporária com uma cópia do jogo. O Studio grava log e config.ini na pasta
/// atual e restaura o último projeto: por isso o teste troca a pasta atual e NUNCA chama ProjectContext.Initialize
/// (que voltaria para a raiz do repositório real).
/// </summary>
/// <summary>Os testes de interface trocam a pasta atual do processo: rodam em série, nunca em paralelo.</summary>
[CollectionDefinition("Studio", DisableParallelization = true)]
public sealed class StudioUiTestGroup
{
}

[Collection("Studio")]
public sealed class StudioHeadlessTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;
    private readonly string _oldCwd;

    public StudioHeadlessTests()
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
            // o log do Studio pode ainda estar aberto por um instante; a pasta é temporária
        }
    }

    internal static string LogText(Window w) =>
        w.FindControl<TextBox>("ConsoleLogTextBox")?.Text ?? string.Empty;

    [AvaloniaFact]
    public void TheWindowOpensWithoutReadingTheWholeProjectAndTheEditorChecksOnlyWhenSeen()
    {
        // 22/10 (o Studio demorava a abrir e travava no editor de código): a abertura lê só os arquivos que o editor mostra,
        // e a conferência das regras de silício espera a aba do editor aparecer
        var w = new MainWindow();
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(w.EditorBufferKeys, k => k is "src/room_render.c" or "include/world_rooms.h");
        Assert.Contains("src/main.c", w.EditorBufferKeys);
        Assert.Equal(File.ReadAllText(Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(_project, "src/main.c")), w.FindControl<TextEditor>("CodeEditor")!.Text); // P07: o main.c é o da engine única
        Assert.False(w.EditorCheckDone);                                   // o editor ainda não apareceu
        MainWindow.AbrirAba(w.FindControl<TabItem>("CodeTab"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.EditorCheckDone);
        // o editor é o AvaloniaEdit (DT-415): os números de linha são dele, e o documento tem as linhas do arquivo
        TextEditor ed = w.FindControl<TextEditor>("CodeEditor")!;
        Assert.True(ed.ShowLineNumbers);
        string mainC = Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(_project, "src/main.c"); // P07: o da engine única (a cópia do teste)
        int linhas = File.ReadAllText(mainC).Count(c => c == '\n') + 1; // a última, vazia, também conta
        Assert.Equal(linhas, ed.Document.LineCount);

        // o "Salvar" ao fechar grava no projeto só o que mudou, e nada na pasta atual (antes gravava todos os buffers nela)
        ed.Text += "\n/* salvo pelo teste */\n";
        Dispatcher.UIThread.RunJobs();
        w.RunEditorCheck();                                                // o que a espera de 0,4 s sem tecla faz
        Assert.True(w.EditorCheckDone);
        Assert.Equal(linhas + 2, ed.Document.LineCount);
        w.SaveAllProjectChanges();
        Assert.EndsWith("/* salvo pelo teste */\n", File.ReadAllText(mainC), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_project, "src", "main.c"))); // P07: salvar não cria a cópia da engine no jogo
        Assert.False(File.Exists(Path.Combine(_root, "src", "main.c")));
        Assert.False(File.Exists(Path.Combine(_root, "include", "ps1_opt.h")));
        // o modelo do ps1_opt.h que o editor tem na memória não sobrescreve o do projeto
        Assert.Equal(File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "include", "ps1_opt.h")),
            File.ReadAllText(Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(_project, "include/ps1_opt.h"))); // P07: o da engine única

        // o Ctrl+Z dentro do editor é o desfazer do Studio (por arquivo), não o próprio do AvaloniaEdit
        string antes = ed.Text;
        ed.Text = antes + "int desfeito;\n";
        Dispatcher.UIThread.RunJobs();
        ed.TextArea.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Z, KeyModifiers = Avalonia.Input.KeyModifiers.Control, Source = ed.TextArea });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(antes, ed.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void MainWindowOpensOnTheTemporaryProjectWithoutTouchingTheRepository()
    {
        var w = new MainWindow();
        w.Show();
        string log = LogText(w);
        Assert.Contains(_project, log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("✖", log, StringComparison.Ordinal);
        // a configuração foi gravada na pasta temporária, não no repositório
        Assert.True(File.Exists(Path.Combine(_root, "config.ini")));
        w.Close();
    }


    [AvaloniaFact]
    public void TheTelemetryPanelsShowWhatTheRunningGameSends()
    {
        // um log do DuckStation de mentira: o Studio lê só o que entrou depois de abrir o jogo
        string log = Path.Combine(_root, "duckstation.log");
        File.WriteAllText(log, "I/TTY: PS1ENGINE:PERF quadro=60 cpu=999 linhas gpu=0 linhas (de 263) sala=9 tri desenhados=1 de 1\n");
        var w = new MainWindow();
        w.Show();
        string Txt(string n) => w.FindControl<TextBlock>(n)!.Text ?? "";
        Assert.StartsWith("—", Txt("TelemetryCpuText"), StringComparison.Ordinal); // sem número de enfeite antes do jogo
        w.StartLiveTelemetry(log);
        Assert.Contains("esperando", Txt("TelemetryCpuText"), StringComparison.Ordinal);
        File.AppendAllText(log, "I/TTY: PS1ENGINE:PERF quadro=240 cpu=200 linhas gpu=0 linhas (de 263) sala=1 tri desenhados=812 de 1490\n" +
            "I/TTY: PS1ENGINE:STACK quadro=240 usada=5120 livre=11264 bytes\n");
        w.PollLiveTelemetry();
        Assert.Equal("200 de 263 linhas (76%)", Txt("TelemetryCpuText"));
        Assert.Contains("812 de 1490 tri", Txt("TelemetryGpuText"), StringComparison.Ordinal);
        Assert.Contains("o quadro dá 60", Txt("TelemetryFpsText"), StringComparison.Ordinal);
        Assert.Contains("pilha 5120 B usada", Txt("TelemetryRamText"), StringComparison.Ordinal);
        Assert.Contains("não manda", Txt("TelemetrySpuText"), StringComparison.Ordinal);
        Assert.Equal(1u, w.Telemetria!.Sala);
        // DSU8 parte d: o gráfico da CPU mostra a medida contra o limite do projeto (30 fps: 526 linhas), com o estado em
        // palavras; a barra de status resume em uma linha
        var cpu = w.FindControl<Ps1Engine.Studio.Views.GraficoOrcamento>("GraficoCpu")!;
        Assert.Equal([200.0], cpu.Valores);
        Assert.Equal(Ps1Engine.Core.World.GameFlowDef.LinesBudget(Ps1Engine.Core.World.GameFlowDef.Load(_project).FramesPerSecond), cpu.Limite);
        Assert.Equal(Ps1Engine.Studio.Views.EstadoOrcamento.Dentro, cpu.Estado);
        Assert.Equal("✔ dentro", cpu.TextoEstado);
        Assert.Equal(Ps1Engine.Studio.Views.EstadoOrcamento.SemDados, w.FindControl<Ps1Engine.Studio.Views.GraficoOrcamento>("GraficoSpu")!.Estado);
        Assert.Contains("CPU 200/", w.FindControl<Button>("StatusBarOrcamento")!.Content?.ToString() ?? "", StringComparison.Ordinal);
        w.StopLiveTelemetry();
        Assert.Null(w.Telemetria);
        Assert.Contains("sem conexão", Txt("TelemetryCpuText"), StringComparison.Ordinal);
        Assert.Equal("— abra o jogo", cpu.TextoEstado);
        w.Close();
    }

    /// <summary>Clica no botão por automação (o mesmo evento de um clique do usuário).</summary>
    internal static void Click(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    internal static Button FindButton(Window w, Func<Button, bool> match) =>
        w.GetVisualDescendants().OfType<Button>().FirstOrDefault(match)
        ?? w.GetLogicalDescendantsOfType<Button>().FirstOrDefault(match)
        ?? BotoesDosMenus(w).First(match);

    /// <summary>
    /// Os botões da janela: os da tela, os das seções fechadas do painel do objeto e os que moram nos menus ▾ da barra
    /// da Cena (DSU8 parte c). O menu e a seção fechados não estão na tela, mas o botão continua lá, com o mesmo clique.
    /// </summary>
    internal static IEnumerable<Button> BotoesDaJanela(Window w) =>
        w.GetVisualDescendants().OfType<Button>().Concat(w.GetLogicalDescendants().OfType<Button>()).Concat(BotoesDosMenus(w)).Distinct();

    private static IEnumerable<Button> BotoesDosMenus(Window w) =>
        w.GetLogicalDescendants().OfType<DropDownButton>()
            .Select(d => (d.Flyout as Flyout)?.Content).OfType<Control>()
            .SelectMany(c => c.GetLogicalDescendants().OfType<Button>());

    [AvaloniaFact]
    public void StrPanelReadsTheRealStrOfTheProject()
    {
        // DT-47: o painel lê o .str de verdade do projeto (a abertura), não setores feitos por ele mesmo; desde a decisão D4
        // ele fica no Laboratório (F9 abre a janela no bloco do CD-XA e do STR)
        var mw = new MainWindow();
        mw.Show();
        Ps1Engine.Studio.Views.LaboratorioWindow w = mw.AbrirLaboratorio(2);
        Assert.Same(w, mw.AbrirLaboratorio(2)); // a mesma janela, trazida para a frente
        w.FindControl<TextBox>("StrFrameNumberBox")!.Text = "10";
        Assert.True(w.AnalyzeStr());
        string magic = w.FindControl<TextBlock>("TxtStrMagic")!.Text ?? string.Empty;
        Assert.Contains("Quadro 10: StSTATUS 0x0160 | StTYPE 0x8001", magic, StringComparison.Ordinal);
        Assert.Contains("cabeçalho válido (Filefrmt)", magic, StringComparison.Ordinal);
        Assert.Contains("ABERTURA: 58 quadros 320x240", w.FindControl<TextBlock>("TxtStrStatus")!.Text, StringComparison.Ordinal);
        Assert.Contains("AVVVVVVV", w.FindControl<TextBlock>("TxtStrLayout")!.Text, StringComparison.Ordinal); // 1 de som a cada 8
        Assert.Contains("150 setores por segundo", w.FindControl<TextBlock>("TxtStrSetoresPorQuadro")!.Text, StringComparison.Ordinal);
        w.FindControl<TextBox>("StrFrameNumberBox")!.Text = "999";
        Assert.False(w.AnalyzeStr());
        w.Close();
        mw.Close();
    }
}

internal static class LogicalTreeExtensions
{
    public static IEnumerable<T> GetLogicalDescendantsOfType<T>(this Avalonia.LogicalTree.ILogical root)
    {
        foreach (var child in root.LogicalChildren)
        {
            if (child is T t)
            {
                yield return t;
            }
            foreach (var d in GetLogicalDescendantsOfType<T>(child))
            {
                yield return d;
            }
        }
    }
}
