using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Infra;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        var cfg = EngineConfig.Load();
        Tema.AplicarGuardado(cfg);
        Idiomas.Traducao.Iniciar(cfg.Idioma);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Nota: Avalonia 11.0.x não expõe Dispatcher.UIThread.UnhandledException (entrou no 11.1).
        // Exceções da UI são capturadas pelo try/catch em Program.Main e AppDomain.CurrentDomain.UnhandledException,
        // gerando crash_*.txt e MessageBoxW nativo (VEKTOR-CRASH-001 / VEKTOR-BOOT-001).

        // o ícone do aplicativo (item 47), em todas as janelas do PS1 e do PS2, quando o Assets/app.ico existe
        string ico = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        if (File.Exists(ico))
        {
            var icone = new WindowIcon(ico);
            Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) => w.Icon ??= icone);
        }
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // a conferência das ferramentas fora do git (FFmpeg, psxavenc, compiladores), uma vez, na primeira janela:
            // o que faltar aparece num aviso logo ao abrir, e não só quando o build reprovar (DT-450)
            Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) => ConferirFerramentasUmaVez(w));
            // com --project, direto na tela da plataforma do projeto; sem ele, a tela inicial (DT-87): continuar, abrir
            // ou criar, com os blocos PS1 e PS2 separados
            string root = ProjectContext.WorkspaceRoot ?? (Program.ModoLite ? ProjectContext.LiteProjectsRoot() : Directory.GetCurrentDirectory());
            if (Program.ModoLite && ProjectContext.WorkspaceRoot == null)
            {
                Directory.CreateDirectory(root);
            }
            string? provaPng = Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_PROVA_PNG");
            string? provaAba = Environment.GetEnvironmentVariable("VEKTOR_PROVA_ABA");
            if (!string.IsNullOrWhiteSpace(provaPng) && !ProjectContext.ProjetoExplicito && string.Equals(provaAba, "cockpit", StringComparison.OrdinalIgnoreCase))
            {
                // Em modo de prova automática no Linux/Desktop, cria/usa um projeto temporário real da plataforma ativa
                string tmpProj = Path.Combine(Path.GetTempPath(), "vektor_prova_" + (Program.Somente == Plataforma.PS2 ? "ps2" : "ps1"));
                Directory.CreateDirectory(tmpProj);
                if (Program.Somente == Plataforma.PS2)
                {
                    string pj = Path.Combine(tmpProj, "ps2projeto.json");
                    if (!File.Exists(pj)) File.WriteAllText(pj, "{ \"nome\": \"DemoLinuxPS2\", \"desenho\": \"vu1\", \"tela\": \"16\", \"texturas\": \"auto\" }");
                    desktop.MainWindow = new Ps2Window(tmpProj, new Ps2Ferramentas(root)) { Width = 1340, Height = 860, PerguntarAoFechar = false };
                }
                else
                {
                    string wj = Path.Combine(tmpProj, "world.json");
                    if (!File.Exists(wj)) File.WriteAllText(wj, "{ \"rooms\": [ { \"id\": 1, \"name\": \"SalaLinuxPS1\", \"objects\": [] } ] }");
                    ProjectContext.SetProject(tmpProj);
                    desktop.MainWindow = new MainWindow { Width = 1340, Height = 860 };
                }
            }
            else if (ProjectContext.ProjetoExplicito)
            {
                desktop.MainWindow = JanelaDe(new ProjetoStudio(StudioInicio.PlataformaDe(ProjectContext.ProjectDir) ?? Plataforma.PS1, ProjectContext.ProjectDir, ""), root);
            }
            else
            {
                var vm = new InicioViewModel(root, EngineConfig.Load(), somente: Program.Somente);
                var inicio = new InicioWindow { DataContext = vm };
                vm.Abrir += p =>
                {
                    Window w = JanelaDe(p, root);
                    desktop.MainWindow = w;
                    w.Show();
                    inicio.Close();
                };
                desktop.MainWindow = inicio;
            }
            if (!string.IsNullOrWhiteSpace(provaPng) && desktop.MainWindow is { } winProva)
            {
                AgendarCapturaProva(desktop, winProva, provaPng, provaAba);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static int _conferiu;

    private static async void ConferirFerramentasUmaVez(Window janela)
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_PROVA_PNG"))) return;
        if (Interlocked.Exchange(ref _conferiu, 1) == 1) return;
        try
        {
            string? liteHome = Program.Somente == Plataforma.PS2 ? AtualizarEngine.LiteHomePs2() : AtualizarEngine.LiteHomePs1();
            string raiz = liteHome ?? (Program.ModoLite ? AppContext.BaseDirectory : null) ?? ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory();
            var (aviso, eventos) = await Task.Run(() =>
            {
                List<FerramentaConferida> lista = ConferenciaFerramentas.Conferir(raiz);
                List<EventoDiagnosticoEngine> evs = ConferenciaFerramentas.ConferirEventos(raiz);
                return (ConferenciaFerramentas.Aviso(lista), evs);
            });
            foreach (EventoDiagnosticoEngine ev in eventos)
                DiagnosticoEngine.Emitir(ev, Program.ModoAtual());
            if (aviso == null) return;
            JanelaViva.Avisar(janela, aviso, () => new LiteDiagnosticoWindow(Program.Somente == Plataforma.PS2, liteHome, raiz).Show(janela));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var ev = CatalogoErrosEngine.Crash(
                CatalogoErrosEngine.CrashIoAcesso,
                "Falha ao conferir ferramentas no boot",
                "O preflight de ferramentas encontrou um erro de acesso.",
                ex);
            DiagnosticoEngine.Emitir(ev, Program.ModoAtual());
            JanelaViva.Avisar(janela, $"⚠ [{ev.Codigo}] {ev.OQueFalhou}");
        }
    }

    /// <summary>A janela da plataforma: a do PS1 (MainWindow, que abre o último projeto de PS1 guardado) ou a do PS2.</summary>
    private static Window JanelaDe(ProjetoStudio p, string root)
    {
        // o jogo 2D (item 51d/51e, o jogo2d.json): o editor de mapa e de sprites, com o build do console do projeto
        if (Ps1Engine.Core.Jogo2d.Jogo2dInfo.Eh2d(p.Caminho)) return new Editor2dWindow(p.Caminho, p.Plataforma == Plataforma.PS2, root);
        if (p.Plataforma == Plataforma.PS2) return new Ps2Window(p.Caminho, new Ps2Ferramentas(root)) { PerguntarAoFechar = true };
        ProjectContext.SetProject(p.Caminho);
        return new MainWindow();
    }

    private static void AgendarCapturaProva(IClassicDesktopStyleApplicationLifetime desktop, Window janela, string caminhoPng, string? abaAlvo)
    {
        janela.Opened += async (_, _) =>
        {
            await Task.Delay(650);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (string.Equals(abaAlvo, "cockpit", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(abaAlvo, "realismo", StringComparison.OrdinalIgnoreCase))
                {
                    if (janela is MainWindow mw)
                    {
                        if (mw.FindControl<TabControl>("MainTabControl") is { } mt && mw.FindControl<TabItem>("EtapaProjeto") is { } ep)
                            mt.SelectedItem = ep;
                        if (mw.FindControl<TabControl>("EtapaProjetoSubTabs") is { } sub && mw.FindControl<TabItem>("CockpitPs1Tab") is { } cp)
                            sub.SelectedItem = cp;
                        mw.CockpitPainel?.Atualizar();
                    }
                    else if (janela is Ps2Window pw)
                    {
                        if (pw.FindControl<TabControl>("Abas") is { } abas && pw.FindControl<TabItem>("AbaProjeto") is { } ap)
                            abas.SelectedItem = ap;
                        if (pw.FindControl<TabItem>("AbaCockpitPs2") is { } cp2 && cp2.Parent is TabControl subPs2)
                            subPs2.SelectedItem = cp2;
                        pw.CockpitPanel?.Atualizar();
                    }
                }
            });
            await Task.Delay(350);
            if (string.Equals(abaAlvo, "realismo", StringComparison.OrdinalIgnoreCase) && janela is Ps2Window pwRealismo)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (pwRealismo.CockpitPanel is { } pnl)
                    {
                        pnl.ScrollPrincipal.UpdateLayout();
                        pnl.ScrollPrincipal.Offset = new Vector(0, 760);
                    }
                });
            }
            await Task.Delay(350);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                string full = Path.GetFullPath(caminhoPng);
                if (Path.GetDirectoryName(full) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
                double bw = janela.Bounds.Width > 0 ? janela.Bounds.Width : (janela.Width > 0 ? janela.Width : 1280);
                double bh = janela.Bounds.Height > 0 ? janela.Bounds.Height : (janela.Height > 0 ? janela.Height : 820);
                int pxW = Math.Max(640, (int)Math.Round(bw * 1.5));
                int pxH = Math.Max(480, (int)Math.Round(bh * 1.5));
                using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(
                    new PixelSize(pxW, pxH),
                    new Vector(144.0, 144.0));
                rtb.Render(janela);
                rtb.Save(full);
                Console.WriteLine("PROVA_PNG_OK:" + full);
                desktop.Shutdown(0);
            });
        };
    }
}
