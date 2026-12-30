using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O item C da depuração pela rede (18/11/2026, o usuário: "Sim os 4"): o GDB do PS2 de verdade dentro do Studio, no
/// 📡 Console, em vez de só pelo terminal. O jogo vai ao console no build de depuração (o ps2gdb, licença só não
/// comercial: esse build não se distribui), para logo depois do boot, e o Studio liga no stub do console (IP:12) pelo
/// mesmo protocolo do depurador do PS1 (<see cref="GdbRemoto"/>): pausar, continuar, um passo, ler uma variável pelo nome
/// (os símbolos do ELF) ou um endereço, pôr e tirar pontos de parada. Os registradores aparecem como o stub manda; a ordem
/// e o tamanho deles no ps2gdb ainda não foram conferidos no console (fica para o teste com o usuário, o item A).
/// </summary>
public sealed class Ps2DepurarConsolePanel : UserControl
{
    /// <summary>Liga: compila o build de depuração, manda ao console e conecta. Devolve a conexão e os símbolos, ou o motivo.</summary>
    public delegate Task<(GdbRemoto? Gdb, ElfSimbolos? Simbolos, string? Erro)> Ligador(CancellationToken cancelar);

    private readonly Ligador _ligar;
    private readonly Action _desligarCliente;
    private GdbRemoto? _gdb;
    private ElfSimbolos? _simbolos;
    private Action? _cancelar;
    private readonly HashSet<uint> _pontos = [];
    private readonly DispatcherTimer _vigia = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private readonly Button _ligarBotao = new() { Name = "GdbLigar", Content = "🐞 Ligar no console" };
    private readonly Button _pausar = new() { Name = "GdbPausar", Content = "⏸ Pausar" };
    private readonly Button _continuar = new() { Name = "GdbContinuar", Content = "▶ Continuar" };
    private readonly Button _passo = new() { Name = "GdbPasso", Content = "⏭ Um passo" };
    private readonly Button _desligar = new() { Name = "GdbDesligar", Content = "✖ Desligar" };
    private readonly TextBlock _estado = new() { Name = "GdbEstado", TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel(Tema.Texto2), Text = "Desligado." };
    private readonly TextBox _alvo = new() { Name = "GdbAlvo", Watermark = "variável (o nome no código) ou endereço (0x00100000)", MinWidth = 300 };
    private readonly TextBox _ponto = new() { Name = "GdbPonto", Watermark = "função ou endereço", MinWidth = 220 };
    private readonly TextBox _saida = new() { Name = "GdbSaida", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = Tema.FonteMono, FontSize = 11, MinHeight = 140 };

    public Ps2DepurarConsolePanel(Ligador ligar, Action desligarCliente)
    {
        _ligar = ligar;
        _desligarCliente = desligarCliente;
        Name = "Ps2DepurarConsoleRaiz";
        var lerBotao = new Button { Name = "GdbLer", Content = "🔍 Ler" };
        var registradores = new Button { Name = "GdbRegistradores", Content = "🧮 Registradores" };
        var por = new Button { Name = "GdbPontoPor", Content = "🔴 Pôr o ponto de parada" };
        var tirar = new Button { Name = "GdbPontoTirar", Content = "⭕ Tirar" };
        Content = new Border
        {
            BorderBrush = Tema.Pincel(Tema.Sup0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 8, 0, 0),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = "🐞 Depurar no console, aqui no Studio (o GDB)", FontWeight = FontWeight.Bold, FontSize = 13, Foreground = Tema.Pincel(Tema.Texto) },
                    new TextBlock
                    {
                        Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap,
                        Text = "O jogo vai ao PS2 no build de depuração (o ps2gdb, licença só não comercial: esse build é só para depurar, não distribua) e para logo depois do boot. Ponha os pontos de parada e toque ▶ Continuar.",
                    },
                    Linha(_ligarBotao, _pausar, _continuar, _passo, _desligar),
                    _estado,
                    Linha(_alvo, lerBotao, registradores),
                    Linha(_ponto, por, tirar),
                    _saida,
                },
            },
        };
        _ligarBotao.Click += async (_, _) => await Ligar();
        _pausar.Click += (_, _) => Fazer("pausar", g => "⏸ Parou: " + Parada(g.Pausar()));
        _continuar.Click += (_, _) => Fazer("continuar", g =>
        {
            g.Continuar();
            _vigia.Start();
            return "▶ Rodando: espera um ponto de parada (ou ⏸ Pausar).";
        });
        _passo.Click += (_, _) => Fazer("um passo", g => "⏭ " + Parada(g.Passo()));
        _desligar.Click += (_, _) => Desligar("Desligado.");
        lerBotao.Click += (_, _) => Fazer("ler", g => Ler(g, _alvo.Text ?? ""));
        registradores.Click += (_, _) => Fazer("registradores", g => "🧮 Os registradores como o ps2gdb manda (a ordem confere-se no console):\n" + Grupos(g.Comando("g")));
        por.Click += (_, _) => Fazer("pôr o ponto", g => Ponto(g, _ponto.Text ?? "", true));
        tirar.Click += (_, _) => Fazer("tirar o ponto", g => Ponto(g, _ponto.Text ?? "", false));
        _vigia.Tick += (_, _) => Vigiar();
        DetachedFromVisualTree += (_, _) => Desligar("Desligado (a aba fechou).");
        Habilitar();
    }

    private static WrapPanel Linha(params Control[] c)
    {
        var w = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (Control x in c)
        {
            x.Margin = new Thickness(0, 0, 6, 4);
            w.Children.Add(x);
        }
        return w;
    }

    /// <summary>Liga direto numa conexão pronta (os testes, com um servidor GDB de mentira).</summary>
    public void Usar(GdbRemoto gdb, ElfSimbolos? simbolos)
    {
        _gdb = gdb;
        _simbolos = simbolos;
        _estado.Text = "✔ Ligado: o jogo está parado. Ponha os pontos de parada e toque ▶ Continuar.";
        Habilitar();
    }

    private async Task Ligar()
    {
        using var cts = new CancellationTokenSource();
        _cancelar = cts.Cancel;
        _estado.Text = "⏳ Compilando o build de depuração e mandando ao console (até 1 minuto)...";
        _ligarBotao.IsEnabled = false;
        (GdbRemoto? g, ElfSimbolos? s, string? erro) = await _ligar(cts.Token);
        _cancelar = null;
        if (g == null)
        {
            _estado.Text = "✖ " + (erro ?? "não ligou");
            Habilitar();
            return;
        }
        Usar(g, s);
    }

    private void Desligar(string texto)
    {
        _vigia.Stop();
        _cancelar?.Invoke();
        _gdb?.Dispose();
        _gdb = null;
        _pontos.Clear();
        _desligarCliente();
        _estado.Text = texto;
        Habilitar();
    }

    private void Habilitar()
    {
        bool ligado = _gdb != null;
        _ligarBotao.IsEnabled = !ligado;
        foreach (Button b in new[] { _pausar, _continuar, _passo, _desligar }) b.IsEnabled = ligado;
    }

    /// <summary>Faz um comando do GDB e escreve o resultado; o erro vira uma linha (o console desligou, o endereço não existe).</summary>
    private void Fazer(string nome, Func<GdbRemoto, string> acao)
    {
        if (_gdb is not { } g) return;
        try
        {
            Escrever(acao(g));
        }
        catch (InvalidOperationException e)
        {
            Escrever($"✖ {nome}: {e.Message}");
        }
        catch (IOException e)
        {
            Desligar($"✖ O console parou de responder ({e.Message}). Ligue de novo.");
        }
    }

    private void Vigiar()
    {
        if (_gdb is not { Rodando: true } g)
        {
            _vigia.Stop();
            return;
        }
        try
        {
            if (g.EsperarParada(50) is { } r)
            {
                _vigia.Stop();
                Escrever("🔴 Parou: " + Parada(r));
            }
        }
        catch (IOException e)
        {
            Desligar($"✖ O console parou de responder ({e.Message}).");
        }
    }

    private void Escrever(string s)
    {
        _saida.Text = s + Environment.NewLine + (_saida.Text ?? "");
        _estado.Text = _gdb is { Rodando: true } ? "▶ Rodando." : _gdb != null ? "⏸ Parado." : _estado.Text;
    }

    /// <summary>A resposta de parada do GDB em palavras (S05 = um ponto de parada ou um passo).</summary>
    public static string Parada(string r) => r.Length >= 3 && (r[0] == 'S' || r[0] == 'T')
        ? (r[1..3] switch { "05" => "um ponto de parada ou um passo", "02" => "pausado", "0b" => "falha de memória", "04" => "instrução inválida", _ => "sinal " + r[1..3] }) + $" ({r})"
        : r;

    /// <summary>O endereço de um nome (os símbolos do ELF) ou de um número (0x... ou decimal); null = não achou.</summary>
    public uint? Endereco(string texto)
    {
        string t = texto.Trim();
        if (t.Length == 0) return null;
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && uint.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h)) return h;
        if (uint.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint d)) return d;
        return _simbolos?.EnderecoDe(t);
    }

    private string Ler(GdbRemoto g, string alvo)
    {
        if (Endereco(alvo) is not { } a) return $"✖ \"{alvo}\": não achei esse nome nos símbolos do jogo (escreva o endereço, 0x...).";
        byte[] b = g.Ler(a, 64);
        string nome = _simbolos?.NomeDe(a) is { } n ? $" ({n})" : "";
        uint v = b.Length >= 4 ? BitConverter.ToUInt32(b, 0) : 0;
        return $"🔍 0x{a:X8}{nome}: valor (4 bytes) = {v} (0x{v:X8})\n" + Hexa(a, b);
    }

    private string Ponto(GdbRemoto g, string alvo, bool por)
    {
        if (Endereco(alvo) is not { } a) return $"✖ \"{alvo}\": não achei esse nome nos símbolos do jogo.";
        if (por)
        {
            g.PontoPor(a);
            _pontos.Add(a);
        }
        else
        {
            g.PontoTirar(a);
            _pontos.Remove(a);
        }
        return $"{(por ? "🔴 Ponto de parada em" : "⭕ Tirado o ponto de")} 0x{a:X8}{(_simbolos?.NomeDe(a) is { } n ? " (" + n + ")" : "")}; {_pontos.Count} ponto(s) agora.";
    }

    private static string Hexa(uint inicio, byte[] b)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < b.Length; i += 16)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{inicio + (uint)i:X8}  ");
            for (int j = i; j < Math.Min(i + 16, b.Length); j++) sb.Append(CultureInfo.InvariantCulture, $"{b[j]:X2} ");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private static string Grupos(string g)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < g.Length; i += 16)
        {
            sb.Append(g.AsSpan(i, Math.Min(16, g.Length - i)));
            sb.Append((i / 16) % 4 == 3 ? '\n' : ' ');
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Os pontos de parada postos agora (os testes olham).</summary>
    public IReadOnlyCollection<uint> Pontos => _pontos;

    /// <summary>O que o painel escreveu (os testes olham).</summary>
    public string Saida => _saida.Text ?? "";
}
