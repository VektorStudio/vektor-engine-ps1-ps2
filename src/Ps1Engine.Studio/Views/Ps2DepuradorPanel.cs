using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O 🐞 Depurador do EE (07/11/2026): com o jogo aberto no 🕹 Jogar aqui dentro, liga no PCSX2 pelo PINE e mostra as
/// variáveis do jogo ao vivo (os nomes vêm do build/jogo_simbolos.elf), escreve um valor nelas, mostra um pedaço da RAM e
/// grava ou carrega o estado da máquina. O PCSX2 não dá ponto de parada nem os registradores pelo PINE: para isso, o
/// build de depuração (DEPURAR=1, o ps2gdb) no console.
/// </summary>
public sealed class Ps2DepuradorPanel : UserControl
{
    private readonly Func<string> _pasta;
    private readonly Ps2Ferramentas _f;
    private readonly AutoCompleteBox _nome = new() { Name = "DepNomeBox", Watermark = "nome da variável (ex.: s_quadro)", MinWidth = 220, FilterMode = AutoCompleteFilterMode.Contains };
    private readonly ListBox _vigiadas = new() { Name = "DepVigiadasList", MaxHeight = 160 };
    private readonly TextBox _valor = new() { Name = "DepValorBox", Watermark = "valor novo", Width = 110 };
    private readonly TextBox _endereco = new() { Name = "DepEnderecoBox", Watermark = "endereço em hexa (ex.: 00100000)", Width = 200 };
    private readonly TextBox _memoria = new() { Name = "DepMemoriaBox", IsReadOnly = true, AcceptsReturn = true, FontFamily = Tema.FonteMono, FontSize = 11, Height = 120 };
    private readonly TextBlock _status = new() { Name = "DepStatus", FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<Ps2Simbolo> _vigia = [];
    private List<Ps2Simbolo> _simbolos = [];
    private Ps2Pine? _pine;

    public string Status => _status.Text ?? "";

    /// <summary>As linhas da lista das vigiadas (o nome e o valor de agora).</summary>
    public IReadOnlyList<string> Linhas => _vigiadas.Items.OfType<string>().ToList();

    public Ps2DepuradorPanel(Func<string> pasta, Ps2Ferramentas f)
    {
        _pasta = pasta;
        _f = f;
        var barra = new WrapPanel { Orientation = Orientation.Horizontal };
        barra.Children.Add(Botao("🔌 Ligar no jogo", () => Ligar()));
        barra.Children.Add(Botao("💾 Gravar estado", () => Estado(true)));
        barra.Children.Add(Botao("📂 Carregar estado", () => Estado(false)));
        var vigiar = new WrapPanel { Orientation = Orientation.Horizontal };
        vigiar.Children.Add(_nome);
        vigiar.Children.Add(Botao("➕ Vigiar", () => Vigiar(_nome.Text ?? "")));
        vigiar.Children.Add(Botao("➖ Tirar", () =>
        {
            if (_vigiadas.SelectedIndex >= 0 && _vigiadas.SelectedIndex < _vigia.Count) _vigia.RemoveAt(_vigiadas.SelectedIndex);
            Atualizar();
        }));
        vigiar.Children.Add(_valor);
        vigiar.Children.Add(Botao("✎ Escrever", () => Escrever(_valor.Text ?? "")));
        var mem = new WrapPanel { Orientation = Orientation.Horizontal };
        mem.Children.Add(_endereco);
        mem.Children.Add(Botao("📖 Ler 128 bytes", () => VerMemoria(_endereco.Text ?? "")));
        var pilha = new StackPanel { Spacing = 4, Margin = new Thickness(4) };
        pilha.Children.Add(barra);
        pilha.Children.Add(_status);
        pilha.Children.Add(vigiar);
        pilha.Children.Add(_vigiadas);
        pilha.Children.Add(mem);
        pilha.Children.Add(_memoria);
        Content = new ScrollViewer { Content = pilha };
        _relogio.Tick += (_, _) => Atualizar();
        AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window w) w.Closed += (_, _) => Desligar();
        };
    }

    private static Button Botao(string texto, Action acao) => Pecas.Botao(texto, acao);

    /// <summary>Liga no PCSX2 do 🕹 Jogar aqui dentro e lê os nomes do ELF. Devolve null (ligou) ou o motivo.</summary>
    public string? Ligar()
    {
        Desligar();
        (List<Ps2Simbolo> s, string? p) = Ps2Simbolos.Ler(_f, Ps2Simbolos.ElfDoProjeto(_pasta()));
        _simbolos = s;
        _nome.ItemsSource = s.Select(x => x.Nome).ToList();
        _pine = Ps2Pine.Ligar();
        if (_pine == null)
        {
            _status.Text = "✖ O PCSX2 não respondeu: abra o jogo pelo 🕹 Jogar aqui dentro (ele liga o canal de depuração).";
            return _status.Text;
        }
        string? versao = _pine.LerVersao();
        _status.Text = $"✔ Ligado no {versao ?? "PCSX2"} ({_pine.LerEstado()?.ToString().ToLowerInvariant() ?? "estado desconhecido"}); "
            + (p == null ? $"{s.Count} variáveis do jogo." : "sem os nomes: " + p + ".");
        _relogio.Start();
        return null;
    }

    public void Desligar()
    {
        _relogio.Stop();
        _pine?.Dispose();
        _pine = null;
    }

    /// <summary>Põe a variável na lista das vigiadas (pelo nome exato).</summary>
    public bool Vigiar(string nome)
    {
        Ps2Simbolo? s = _simbolos.FirstOrDefault(x => x.Nome == nome.Trim());
        if (s == null)
        {
            _status.Text = $"✖ \"{nome}\" não é uma variável global do jogo (ligue de novo depois de compilar).";
            return false;
        }
        if (!_vigia.Contains(s)) _vigia.Add(s);
        Atualizar();
        return true;
    }

    private byte[]? Valor(Ps2Simbolo s)
    {
        if (_pine == null) return null;
        try
        {
            return _pine.LerBloco(s.Endereco, (int)Math.Min(s.Tamanho, 16));
        }
        catch (IOException)
        {
            PerdeuALigacao();
            return null;
        }
    }

    private void PerdeuALigacao()
    {
        Desligar();
        _status.Text = "⚠ A ligação com o PCSX2 caiu (o jogo fechou?). 🔌 Ligar de novo.";
    }

    private void Atualizar()
    {
        int escolhida = _vigiadas.SelectedIndex;
        var linhas = new List<string>();
        foreach (Ps2Simbolo s in _vigia)
        {
            byte[]? v = Valor(s);
            linhas.Add(string.Create(CultureInfo.InvariantCulture, $"{s.Nome} @ 0x{s.Endereco:X8} ({s.Tamanho} B) = {(v == null ? "?" : Ps2Simbolos.Mostrar(v))}"));
        }
        _vigiadas.ItemsSource = linhas;
        if (escolhida < linhas.Count) _vigiadas.SelectedIndex = escolhida;
    }

    /// <summary>Escreve o número na variável escolhida (de 1, 2 ou 4 bytes).</summary>
    public bool Escrever(string texto)
    {
        if (_pine == null || _vigiadas.SelectedIndex < 0 || _vigiadas.SelectedIndex >= _vigia.Count)
        {
            _status.Text = "Escolha uma variável vigiada (e ligue no jogo) antes.";
            return false;
        }
        Ps2Simbolo s = _vigia[_vigiadas.SelectedIndex];
        if (s.SoLeitura)
        {
            _status.Text = $"✖ {s.Nome} é de leitura só.";
            return false;
        }
        if (!long.TryParse(texto.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n))
        {
            _status.Text = "✖ O valor é um número inteiro.";
            return false;
        }
        bool ok;
        try
        {
            ok = s.Tamanho switch
            {
                1 => _pine.Escrever1(s.Endereco, unchecked((byte)n)),
                2 => _pine.Escrever2(s.Endereco, unchecked((ushort)n)),
                4 => _pine.Escrever4(s.Endereco, unchecked((uint)n)),
                _ => false,
            };
        }
        catch (IOException)
        {
            PerdeuALigacao();
            return false;
        }
        _status.Text = ok ? $"✔ {s.Nome} = {n}" : $"✖ Não escreveu em {s.Nome} (só variáveis de 1, 2 ou 4 bytes).";
        Atualizar();
        return ok;
    }

    private void VerMemoria(string texto)
    {
        if (_pine == null)
        {
            _status.Text = "🔌 Ligue no jogo antes.";
            return;
        }
        if (!uint.TryParse(texto.Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint end))
        {
            _status.Text = "✖ O endereço é em hexadecimal.";
            return;
        }
        byte[]? b;
        try
        {
            b = _pine.LerBloco(end & ~3u, 128);
        }
        catch (IOException)
        {
            PerdeuALigacao();
            return;
        }
        if (b == null)
        {
            _memoria.Text = "(o PCSX2 recusou: endereço fora da RAM do EE)";
            return;
        }
        var sb = new StringBuilder();
        for (int i = 0; i < b.Length; i += 16)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{(end & ~3u) + i:X8}  ");
            sb.Append(Convert.ToHexString(b, i, 16));
            sb.Append("  ");
            for (int j = 0; j < 16; j++) sb.Append(b[i + j] is >= 32 and < 127 ? (char)b[i + j] : '.');
            sb.Append('\n');
        }
        _memoria.Text = sb.ToString();
    }

    private void Estado(bool gravar)
    {
        if (_pine == null)
        {
            _status.Text = "🔌 Ligue no jogo antes.";
            return;
        }
        try
        {
            bool ok = gravar ? _pine.GravarNoSlot(1) : _pine.CarregarDoSlot(1);
            _status.Text = ok ? (gravar ? "✔ Estado gravado no slot 1 do PCSX2." : "✔ Estado do slot 1 carregado.") : "✖ O PCSX2 recusou.";
        }
        catch (IOException)
        {
            PerdeuALigacao();
        }
    }
}
