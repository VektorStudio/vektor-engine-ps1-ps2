using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Play;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O ▶ Jogar aqui do PS2 (07/11/2026, o que a aba ▶ Jogar do PS1 faz com o DuckStation): compila, abre o PCSX2 só com a
/// tela do jogo (-nogui) e a encaixa dentro do Studio (<see cref="EmulatorHost"/>, o mesmo do PS1), com o console do EE ao
/// vivo embaixo (as linhas PS2ENGINE: e o LUA do jogo). Fora do Windows o jogo abre na janela própria do PCSX2.
/// </summary>
public sealed class Ps2JogarPanel : UserControl
{
    private const int LinhasNaTela = 300;

    private readonly Func<Task<string?>> _compilar;

    /// <summary>DS11 d (20/11/2026): o PCSX2 com a rede e com o multitap (as caixas do ▶ Jogar); null = sem os dois.</summary>
    public Func<(bool Rede, bool Multitap)>? Opcoes { get; set; }
    private readonly Ps2Ferramentas _f;
    private readonly EmulatorHost _host = new() { Name = "Ps2EmulatorHost", MinHeight = 240 };
    private readonly TextBox _console = new()
    {
        Name = "Ps2ConsoleBox",
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = Tema.FonteMono,
        FontSize = 11,
    };
    private readonly TextBlock _status = new() { Name = "Ps2JogarStatus", FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _jogar, _parar;
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private Process? _emu;
    private string _log = "";
    private int _lidas;

    /// <summary>O emulador aberto por este painel (null = nenhum).</summary>
    public Process? Emulador => _emu;

    /// <summary>As linhas do console do EE mostradas agora.</summary>
    public string Console => _console.Text ?? "";

    public string Status => _status.Text ?? "";

    /// <summary>O 🐞 Depurador do EE (as variáveis do jogo pelo PINE do PCSX2).</summary>
    public Ps2DepuradorPanel Depurador { get; }

    public Ps2JogarPanel(Func<Task<string?>> compilar, Ps2Ferramentas f, Func<string> pasta)
    {
        _compilar = compilar;
        _f = f;
        Depurador = new Ps2DepuradorPanel(pasta, f) { Name = "Ps2DepuradorPanel" };
        _jogar = new Button { Content = "▶ Jogar aqui", Name = "Ps2JogarAquiBotao", Classes = { "acao" }, Margin = new Thickness(0, 0, 6, 0) };
        _parar = new Button { Content = "⏹ Parar", Name = "Ps2PararBotao", Classes = { "acao" }, IsEnabled = false };
        _jogar.Click += async (_, _) => await Jogar();
        _parar.Click += (_, _) => Parar();
        var barra = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 0, 6) };
        barra.Children.Add(_jogar);
        barra.Children.Add(_parar);
        barra.Children.Add(new TextBlock
        {
            Text = "Compila e abre o PCSX2 dentro do Studio. Clique na tela do jogo para ele receber o teclado ou use o controle.",
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12,
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = Tema.Pincel(Tema.Texto2),
        });
        var raiz = new DockPanel { Margin = new Thickness(6) };
        DockPanel.SetDock(barra, Dock.Top);
        DockPanel.SetDock(_status, Dock.Top);
        var embaixo = new TabControl { Height = 230, Margin = new Thickness(0, 6, 0, 0) };
        embaixo.Items.Add(new TabItem { Header = "📡 Console do EE", Content = _console });
        embaixo.Items.Add(new TabItem { Header = "🐞 Depurador do EE", Content = Depurador });
        DockPanel.SetDock(embaixo, Dock.Bottom);
        raiz.Children.Add(barra);
        raiz.Children.Add(_status);
        raiz.Children.Add(embaixo);
        raiz.Children.Add(new Border { BorderBrush = Tema.Pincel(Tema.Sup0), BorderThickness = new Thickness(1), Background = Brushes.Black, Child = _host });
        Content = raiz;
        _relogio.Tick += (_, _) => LerConsole();
        // trocar de aba tira o painel da tela (o jogo continua, escondido); fechar a janela fecha o PCSX2 junto
        AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window w && !_ligadoNaJanela)
            {
                _ligadoNaJanela = true;
                w.Closed += (_, _) => Parar();
            }
        };
    }

    private bool _ligadoNaJanela;

    private void Avisar(string s) => _status.Text = s;

    /// <summary>Compila, abre e encaixa. Devolve null (abriu) ou o motivo.</summary>
    public async Task<string?> Jogar()
    {
        if (_emu is { HasExited: false })
        {
            Avisar("O jogo já está aberto: ⏹ Parar antes de abrir de novo.");
            return "já aberto";
        }
        _jogar.IsEnabled = false;
        try
        {
            Avisar("⏳ Compilando...");
            string? elf = await _compilar();
            if (elf == null)
            {
                Avisar("✖ Não compilou: veja o registro da aba 🔨 Testar.");
                return "não compilou";
            }
            (bool rede, bool multitap) = Opcoes?.Invoke() ?? (false, false);
            (Process? p, string log, string? erro) = await Task.Run(() => Ps2Pcsx2.Iniciar(_f, elf, rede: rede, multitap: multitap, jogar: true, pine: Ps2Pine.SlotPadrao));
            if (p == null)
            {
                Avisar("✖ " + erro);
                return erro;
            }
            _emu = p;
            _log = log;
            _lidas = 0;
            _console.Text = "";
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                _host.Detach();
                LerConsole();
                _relogio.Stop();
                _parar.IsEnabled = false;
                Avisar("O PCSX2 fechou.");
            });
            _parar.IsEnabled = true;
            _relogio.Start();
            Avisar("⏳ Abrindo o PCSX2...");
            if (NativeWindows.Supported)
            {
                nint w = await Task.Run(() => NativeWindows.FindMainWindow(p, TimeSpan.FromSeconds(30)));
                Avisar(w != 0 && _host.Attach(w)
                    ? "✔ O jogo está rodando aqui dentro (⏹ Parar fecha o PCSX2)."
                    : "⚠ O jogo abriu, mas não deu para encaixar a tela: ela ficou na janela do PCSX2.");
            }
            else Avisar("✔ O jogo abriu na janela do PCSX2 (o encaixe é só no Windows).");
            Depurador.Ligar(); // o canal do PINE abre junto com a janela; sem ele, o 🔌 do depurador tenta de novo
            return null;
        }
        finally
        {
            _jogar.IsEnabled = true;
        }
    }

    /// <summary>Fecha o PCSX2 aberto por este painel.</summary>
    public void Parar()
    {
        Depurador.Desligar();
        Process? p = _emu;
        _emu = null;
        _relogio.Stop();
        _host.Detach();
        _parar.IsEnabled = false;
        if (p == null) return;
        try
        {
            if (!p.HasExited)
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
            }
        }
        catch (InvalidOperationException)
        {
            // já tinha fechado
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // o mesmo caso acima
        }
        p.Dispose();
        LerConsole();
        Avisar("⏹ Parado.");
    }

    /// <summary>Acrescenta as linhas novas do console do EE (só as que ainda não estão na tela).</summary>
    private void LerConsole()
    {
        if (_log.Length == 0) return;
        List<string> linhas = Ps2Pcsx2.LerConsole(_log);
        if (linhas.Count <= _lidas) return;
        IEnumerable<string> novas = linhas.Skip(_lidas);
        _lidas = linhas.Count;
        var todas = (_console.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Concat(novas).ToList();
        if (todas.Count > LinhasNaTela) todas = todas[^LinhasNaTela..];
        _console.Text = string.Join("\n", todas);
        _console.CaretIndex = _console.Text.Length;
    }
}
