using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2.Rede;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS11 d (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): o analisador de rede do PS2 (<see cref="Ps2RedeAnalisador"/>, o
/// mesmo do <c>ps1cli analisador</c>) dentro da 🌐 Rede. Ele fica no meio, entre o jogo e o servidor: recebe os datagramas
/// numa porta UDP, estraga como uma rede ruim (perda, repetidos, ordem trocada, bits trocados, atraso e banda) e repassa.
/// O relatório mostra o que passou em cada sentido e o pico de banda contra o teto do jogo (48 KB/s). Os perfis são os do
/// autoteste REDECAOS.
/// </summary>
public sealed class Ps2AnalisadorRedePanel : UserControl, IDisposable
{
    /// <summary>Desliga o analisador e solta o cancelamento.</summary>
    public void Dispose()
    {
        _parar?.Cancel();
        _parar?.Dispose();
        _parar = null;
    }

    private static readonly string[] Perfis = ["limpa", "casa", "ruim", "pedido52"];
    private readonly ComboBox _perfil = new() { Name = "AnalisadorPerfilCombo", ItemsSource = Perfis, SelectedIndex = 1, MinWidth = 140 };
    private readonly NumericUpDown _perda = Numero("AnalisadorPerda", 100), _duplicar = Numero("AnalisadorDuplicar", 100), _reordenar = Numero("AnalisadorReordenar", 100), _corromper = Numero("AnalisadorCorromper", 100);
    private readonly NumericUpDown _atraso = Numero("AnalisadorAtraso", 5000), _variacao = Numero("AnalisadorVariacao", 5000), _banda = Numero("AnalisadorBanda", 100000);
    private readonly NumericUpDown _porta = Numero("AnalisadorPorta", 65535);
    private readonly TextBox _servidor = new() { Name = "AnalisadorServidorBox", Width = 200, Text = $"127.0.0.1:{Ps2RedeServidor.PortaPadrao}" };
    private readonly Button _ligar = new() { Name = "AnalisadorLigarBotao", Content = "▶ Ligar o analisador" };
    private readonly Button _desligar = new() { Name = "AnalisadorDesligarBotao", Content = "⏹ Desligar", IsEnabled = false };
    private readonly TextBlock _como = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBox _relatorio = new() { Name = "AnalisadorRelatorioBox", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 160, FontFamily = Tema.FonteMono, FontSize = 11 };
    private CancellationTokenSource? _parar;
    private Task? _rodando;
    private string _csv = "";

    /// <summary>O analisador em andamento (os testes esperam por ele).</summary>
    public Task Rodando => _rodando ?? Task.CompletedTask;

    /// <summary>O último relatório.</summary>
    public string Relatorio => _relatorio.Text ?? "";

    public Ps2AnalisadorRedePanel()
    {
        Name = "Ps2AnalisadorRaiz";
        var pilha = new StackPanel { Margin = new Thickness(6), Spacing = 6, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        pilha.Children.Add(Dica("Põe uma rede ruim de mentira entre o jogo e o servidor, para ver se o online aguenta. O jogo manda para a porta do analisador (no REDE.CFG), e o analisador repassa ao servidor (o 🌐 servidor desta aba, a 27200)."));
        pilha.Children.Add(Linha("Perfil:", _perfil));
        pilha.Children.Add(Linha("Perda, repetidos, ordem trocada, bits trocados (%):", _perda, _duplicar, _reordenar, _corromper));
        pilha.Children.Add(Linha("Atraso e variação (ms), banda (KB/s, 0 = sem limite):", _atraso, _variacao, _banda));
        pilha.Children.Add(Linha("Porta do analisador e o servidor (IP:porta):", _porta, _servidor));
        var botoes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _ligar.Classes.Add("acao");
        _desligar.Classes.Add("acao");
        var csv = new Button { Name = "AnalisadorCsvBotao", Content = "💾 Salvar o CSV por segundo..." };
        csv.Classes.Add("acao");
        botoes.Children.Add(_ligar);
        botoes.Children.Add(_desligar);
        botoes.Children.Add(csv);
        pilha.Children.Add(botoes);
        pilha.Children.Add(_como);
        pilha.Children.Add(_relatorio);
        Content = pilha;

        _porta.Value = Ps2RedeAnalisador.PortaPadrao;
        _perfil.SelectionChanged += (_, _) => AplicarPerfil();
        AplicarPerfil();
        _ligar.Click += (_, _) => Ligar();
        _desligar.Click += (_, _) => Desligar();
        csv.Click += async (_, _) => await SalvarCsv();
        DetachedFromVisualTree += (_, _) => Dispose(); // fechar a janela solta a porta
    }

    private static NumericUpDown Numero(string nome, int max) =>
        new() { Name = nome, Minimum = 0, Maximum = max, Increment = 1, FormatString = "0", Width = 90 };

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    private static StackPanel Linha(string rotulo, params Control[] controles)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        s.Children.Add(new TextBlock { Text = rotulo, VerticalAlignment = VerticalAlignment.Center, MinWidth = 330 });
        foreach (Control c in controles) s.Children.Add(c);
        return s;
    }

    private void AplicarPerfil()
    {
        if (Ps2RedeCondicoes.DoPerfil(_perfil.SelectedItem as string) is not { } c) return;
        _perda.Value = c.Perda;
        _duplicar.Value = c.Duplicar;
        _reordenar.Value = c.Reordenar;
        _corromper.Value = c.Corromper;
        _atraso.Value = c.AtrasoMs;
        _variacao.Value = c.VariacaoMs;
        _banda.Value = c.BandaKBps;
    }

    /// <summary>As condições como estão na tela.</summary>
    public Ps2RedeCondicoes Condicoes() => new(
        (int)(_perda.Value ?? 0), (int)(_duplicar.Value ?? 0), (int)(_reordenar.Value ?? 0), (int)(_corromper.Value ?? 0),
        (int)(_atraso.Value ?? 0), (int)(_variacao.Value ?? 0), (int)(_banda.Value ?? 0));

    /// <summary>Liga o analisador (null) ou diz por que não ligou.</summary>
    public string? Ligar()
    {
        if (_rodando is { IsCompleted: false }) return "o analisador já está ligado";
        if (!IPEndPoint.TryParse(_servidor.Text?.Trim() ?? "", out IPEndPoint? servidor) || servidor.Port == 0)
            return Mostrar("✕ O servidor é IP:porta (por exemplo 127.0.0.1:27200).");
        Ps2RedeCondicoes c = Condicoes();
        Ps2RedeAnalisador a;
        try
        {
            a = new Ps2RedeAnalisador((int)(_porta.Value ?? Ps2RedeAnalisador.PortaPadrao), servidor, c);
        }
        catch (System.Net.Sockets.SocketException e)
        {
            return Mostrar($"✕ A porta UDP não abriu ({e.Message}): escolha outra.");
        }
        var ips = Ps2RedeServidorUdp.EnderecosLocais();
        _como.Text = $"Ligado na porta UDP {a.Porta}, repassando a {servidor}; rede de teste: {c}. No REDE.CFG do jogo: servidor={(ips.Count > 0 ? ips[0] : "(o IP do PC)")} e porta={a.Porta}.";
        _parar?.Dispose();
        _parar = new CancellationTokenSource();
        CancellationToken ct = _parar.Token;
        _ligar.IsEnabled = false;
        _desligar.IsEnabled = true;
        _relatorio.Text = "Esperando o jogo mandar o primeiro datagrama...";
        // o relatório é montado na linha do analisador (a cada segundo e no fim) e só o texto vem para a tela
        _rodando = Task.Run(() =>
        {
            using (a)
            {
                a.Rodar(ct, () =>
                {
                    string r = a.Relatorio();
                    Dispatcher.UIThread.Post(() => _relatorio.Text = r);
                });
                string fim = a.Relatorio(), csv = a.Csv();
                Dispatcher.UIThread.Post(() =>
                {
                    _relatorio.Text = fim;
                    _csv = csv;
                    _ligar.IsEnabled = true;
                    _desligar.IsEnabled = false;
                    _como.Text = "Desligado. O relatório abaixo é o da última rodada.";
                });
            }
        }, CancellationToken.None);
        return null;
    }

    /// <summary>Desliga o analisador (solta a porta UDP).</summary>
    public void Desligar() => _parar?.Cancel();

    private string Mostrar(string s)
    {
        _como.Text = s;
        return s;
    }

    private async Task SalvarCsv()
    {
        if (_csv.Length == 0)
        {
            _como.Text = "Ainda não há CSV: ligue, deixe o jogo falar com o servidor e desligue.";
            return;
        }
        if (TopLevel.GetTopLevel(this) is not { } topo) return;
        var arq = await topo.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "O CSV do analisador",
            SuggestedFileName = "analisador.csv",
        });
        if (arq?.TryGetLocalPath() is { } caminho)
        {
            await File.WriteAllTextAsync(caminho, _csv);
            _como.Text = "O CSV por segundo: " + caminho;
        }
    }
}
