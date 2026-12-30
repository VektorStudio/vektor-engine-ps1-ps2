using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2.Prds;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// PRDS6 (28/11/2026): a Central PRDS no 📡 Console do PS2. Liga e para o lado do PC (o <c>tools/prds/central_pc.py</c>,
/// o mesmo do gate) e mostra, a cada segundo, o estado da sessão pelo registro que ele grava: a conexão, a batida, as
/// capacidades, o ping, o FPS da Central, as medidas do hardware, o IOP, os quadros do protocolo v1 e as últimas linhas.
/// </summary>
public sealed class Ps2CentralPrdsPanel : UserControl
{
    private static Process? s_pc; // um só lado do PC por Studio (as portas 4750/4751 são uma só)

    private readonly string? _raiz;
    private readonly Button _ligar = new() { Name = "CentralLigar", Content = "▶ Ligar o lado do PC" };
    private readonly Button _parar = new() { Name = "CentralParar", Content = "■ Parar" };
    private readonly CheckBox _janela = new() { Name = "CentralJanela", Content = "com a janela do monitor (a tela do console ao vivo)" };
    private readonly TextBlock _estado = new() { Name = "CentralEstado", Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _hw = new() { Name = "CentralHardware", Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap, FontFamily = Tema.FonteMono };
    private readonly TextBox _log = new() { Name = "CentralLog", IsReadOnly = true, AcceptsReturn = true, Height = 180, FontFamily = Tema.FonteMono, FontSize = 11, TextWrapping = TextWrapping.NoWrap };
    private readonly TextBox _memEnd = new() { Name = "CentralMemEndereco", Width = 110, Text = "00100000", Watermark = "endereço (hex)" };
    private readonly TextBox _memN = new() { Name = "CentralMemBytes", Width = 60, Text = "256", Watermark = "bytes" };
    private readonly Button _memLer = new() { Name = "CentralMemLer", Content = "🔍 Ler a memória" };
    private readonly Button _gravar = new() { Name = "CentralGravar", Content = "💾 Gravar a sessão" };
    private readonly TextBlock _historico = new() { Name = "CentralHistorico", Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _registro;
    private int _seg;

    static Ps2CentralPrdsPanel()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Parar();
    }

    public Ps2CentralPrdsPanel(string? raiz = null)
    {
        _raiz = raiz ?? Ps2CentralPrds.AcharRaiz(Directory.GetCurrentDirectory(), AppContext.BaseDirectory);
        Name = "Ps2CentralPrdsRaiz";
        _ligar.Click += (_, _) => Ligar();
        _parar.Click += (_, _) =>
        {
            Parar();
            Atualizar();
        };
        _memLer.Click += (_, _) => PedirLeitura();
        _gravar.Click += async (_, _) => await GravarSessao();
        Content = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = "🛰 A Central PRDS (a ISO de diagnóstico aberta pelo OPL)", FontWeight = FontWeight.Bold, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) },
                new TextBlock
                {
                    Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap,
                    Text = "Ligue o lado do PC e abra a CENTRAL_PRDS no console (o roteiro em docs/prds/CENTRAL_PRDS.md). O firewall do Windows tem de deixar o Python receber na porta TCP 4750 e na UDP 4751. Nenhum endereço de rede aparece aqui.",
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _ligar, _parar, _janela } },
                _estado,
                _hw,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = "A memória do console (só leitura, até 4 KB, a RAM do EE e o scratchpad):", VerticalAlignment = VerticalAlignment.Center, Classes = { "rotulo" } },
                        _memEnd, _memN, _memLer,
                    },
                },
                _log,
                new TextBlock { Text = "🗂 As sessões gravadas (tools/prds/saida/sessoes: o registro, os tempos, o monitor, a análise e o relatório)", FontWeight = FontWeight.Bold, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) },
                _gravar,
                _historico,
            },
        };
        _relogio.Tick += (_, _) => Atualizar();
        AttachedToVisualTree += (_, _) =>
        {
            Atualizar();
            _relogio.Start();
        };
        DetachedFromVisualTree += (_, _) => _relogio.Stop();
    }

    /// <summary>O lado do PC está rodando (os testes olham).</summary>
    public static bool Rodando => s_pc is { HasExited: false };

    private void Ligar()
    {
        if (_raiz == null || Rodando) return;
        _registro = Ps2CentralPrds.RegistroNovo(_raiz, DateTime.Now);
        Directory.CreateDirectory(Path.GetDirectoryName(_registro)!);
        try
        {
            s_pc = Process.Start(Ps2CentralPrds.Comando(_raiz, _registro, _janela.IsChecked == true));
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _estado.Text = "O Python não abriu: " + ex.Message;
            return;
        }
        Atualizar();
    }

    /// <summary>PRDS9: manda o pedido de leitura ao lado do PC (os testes chamam direto); false se não deu.</summary>
    public bool PedirLeitura()
    {
        string? pedido = Ps2CentralPrds.PedidoLer(_memEnd.Text ?? "", _memN.Text ?? "");
        if (pedido == null)
        {
            _estado.Text = "O endereço tem de ser hexadecimal e o tamanho de 1 a 4096 bytes.";
            return false;
        }
        if (!Rodando) return false;
        s_pc!.StandardInput.WriteLine(pedido);
        s_pc.StandardInput.Flush();
        return true;
    }

    /// <summary>PRDS13: grava o registro de agora como uma sessão (o sessoes.py gravar) e o relatório em HTML.</summary>
    private async Task GravarSessao()
    {
        string? arq = _registro ?? (_raiz != null ? Ps2CentralPrds.RegistroMaisNovo(Path.Combine(_raiz, Ps2CentralPrds.PastaSaida)) : null);
        if (_raiz == null || arq == null) return;
        _gravar.IsEnabled = false;
        try
        {
            using Process? p = Process.Start(Ps2CentralPrds.ComandoGravar(_raiz, arq));
            if (p != null) await p.WaitForExitAsync();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _historico.Text = "O Python não abriu: " + ex.Message;
        }
        _gravar.IsEnabled = true;
        MostrarHistorico();
    }

    /// <summary>A lista das sessões gravadas (os testes chamam direto).</summary>
    public void MostrarHistorico()
    {
        if (_raiz == null) return;
        List<PrdsSessao> s = Ps2CentralPrds.Sessoes(_raiz);
        _historico.Text = s.Count == 0
            ? "Nenhuma sessão gravada ainda."
            : string.Join("\n", s.Take(15).Select(x => $"{x.Nome}: {x.Gravada}, {x.Linhas} linhas{(x.Alertas.Length > 0 ? ", alertas: " + x.Alertas : "")}"));
    }

    /// <summary>O histórico mostrado (os testes olham).</summary>
    public string Historico => _historico.Text ?? "";

    private static void Parar()
    {
        try
        {
            if (Rodando) s_pc!.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
        s_pc = null;
    }

    /// <summary>Lê o registro de novo e mostra (os testes chamam direto).</summary>
    public void Atualizar()
    {
        _ligar.IsEnabled = _raiz != null && !Rodando;
        _parar.IsEnabled = Rodando;
        _memLer.IsEnabled = Rodando;
        if (_seg++ % 10 == 0) MostrarHistorico(); // a pasta das sessões a cada 10 s
        if (_raiz == null)
        {
            _estado.Text = "Não achei o tools/prds/central_pc.py (o Studio fora do repositório).";
            return;
        }
        string? arq = _registro ?? Ps2CentralPrds.RegistroMaisNovo(Path.Combine(_raiz, Ps2CentralPrds.PastaSaida));
        if (arq == null || !File.Exists(arq))
        {
            _estado.Text = Rodando ? "O lado do PC está esperando a Central..." : "Nenhuma sessão ainda: ligue o lado do PC.";
            _hw.Text = "";
            _log.Text = "";
            return;
        }
        List<string> linhas;
        try
        {
            linhas = Ps2CentralPrds.LerRegistro(arq);
        }
        catch (IOException)
        {
            return;
        }
        Mostrar(Path.GetFileName(arq), linhas);
    }

    /// <summary>O estado pelas linhas (os testes chamam direto).</summary>
    public void Mostrar(string nome, IReadOnlyList<string> linhas)
    {
        PrdsEstado e = Ps2CentralPrds.Ler(linhas);
        string pc = Rodando ? "o lado do PC ligado" : "o lado do PC parado";
        string con = e.Conectada ? "🟢 a Central conectada" : "⚪ a Central não está conectada";
        _estado.Text = $"{con} ({pc}; {nome}, {e.Linhas} linhas)"
            + (e.Voltas > 0 ? $"; conectou de novo {e.Voltas} vez(es)" : "")
            + (e.BatidaVista ? "; a batida chegou" : "")
            + (e.Capacidades != null ? $"\nCapacidades em comum: {e.Capacidades}" : "")
            + (e.Ping != null ? $"\nPing: {e.Ping}" : "")
            + (e.FpsCentral is { } f ? $"\nA Central a {f:0.0} fps" : "")
            + (e.Iop != null ? $"\nIOP: {e.Iop}" : "")
            + (e.Quadros != null ? $"\nQuadros v1: {e.Quadros}" : "")
            + (e.UltimaLeitura != null ? $"\nA última leitura: {e.UltimaLeitura}" : "")
            + (e.LinhasTelemetriaJogo > 0 ? $"\nTelemetria do jogo: {e.LinhasTelemetriaJogo} linha(s)" : "");
        _hw.Text = e.Hardware.Count == 0
            ? "As medidas do hardware aparecem depois do \"Medir o hardware\" na Central."
            : string.Join("\n", e.Hardware.Values.Select(m => $"{m.Nome,-18} {m.Valor,-24} {m.Classe}"));
        _log.Text = string.Join("\n", linhas.TakeLast(40));
        _log.CaretIndex = _log.Text.Length;
    }

    /// <summary>Os textos mostrados (os testes olham).</summary>
    public (string Estado, string Hardware, string Log) Textos => (_estado.Text ?? "", _hw.Text ?? "", _log.Text ?? "");
}
