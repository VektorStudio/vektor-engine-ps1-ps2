using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS11 e (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): o cartão de memória do PS2 completo no Studio, com o mesmo
/// <see cref="Ps2Cartao"/> do <c>ps1cli ps2 cartao</c>: abrir ou formatar uma imagem .ps2 (a do PCSX2 do ▶ Jogar com um
/// botão), andar pelas pastas, tirar um arquivo para o PC, pôr um arquivo do PC, criar e apagar (com a pergunta antes) e
/// pôr o ps2link no cartão para o console de verdade (o <c>ps1cli ps2 console cartao</c>). Cada mudança grava a imagem.
/// A janela 💾 Saves do cartão continua para os saves (editar, .psu).
/// </summary>
public sealed class Ps2CartaoPanel : UserControl
{
    private readonly Ps2Ferramentas _f;
    private readonly Func<string> _ip;
    private readonly TextBlock _arquivo = new() { Name = "CartaoArquivoText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBlock _pastaAtual = new() { Name = "CartaoPastaText", FontWeight = FontWeight.SemiBold };
    private readonly ListBox _lista = new() { Name = "CartaoLista", MinHeight = 160, MaxHeight = 320 };
    private readonly TextBox _novaPasta = new() { Name = "CartaoNovaPastaBox", Watermark = "nome da pasta nova", Width = 200 };
    private readonly TextBlock _status = new() { Name = "CartaoStatusText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private Ps2Cartao? _cartao;
    private string? _imagem;
    private string _pasta = "/";
    private List<Ps2CartaoEntrada> _itens = [];

    /// <summary>A pasta aberta no cartão.</summary>
    public string Pasta => _pasta;

    /// <summary>Os nomes da pasta aberta (as pastas com "/" no fim).</summary>
    public IReadOnlyList<string> Nomes => [.. _itens.Select(e => e.Pasta ? e.Nome + "/" : e.Nome)];

    /// <summary>A última mensagem.</summary>
    public string Status => _status.Text ?? "";

    public Ps2CartaoPanel(Ps2Ferramentas f, Func<string> ipDoConsole)
    {
        _f = f;
        _ip = ipDoConsole;
        Name = "Ps2CartaoRaiz";
        var pilha = new StackPanel { Margin = new Thickness(6), Spacing = 6, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        pilha.Children.Add(Dica("A imagem do cartão de memória (.ps2) do emulador, ou a que vai para o console. Cada mudança grava a imagem na hora. Os saves do jogo ficam na pasta do jogo; a janela 💾 Saves do cartão edita cada um."));
        var abrir = new WrapPanel();
        abrir.Children.Add(Botao("CartaoJogarBotao", "💾 O cartão do PCSX2 do ▶ Jogar", () => Abrir(Ps2Pcsx2.Cartao1Em(Ps2Pcsx2.PastaJogar(_f)))));
        abrir.Children.Add(Botao("CartaoAbrirBotao", "📂 Abrir outra imagem...", AbrirPeloSeletor));
        abrir.Children.Add(Botao("CartaoFormatarBotao", "🆕 Formatar uma imagem nova...", FormatarPeloSeletor));
        pilha.Children.Add(abrir);
        pilha.Children.Add(_arquivo);
        pilha.Children.Add(_pastaAtual);
        pilha.Children.Add(_lista);
        var botoes = new WrapPanel();
        botoes.Children.Add(Botao("CartaoSubirBotao", "⬆ Pasta de cima", Subir));
        botoes.Children.Add(Botao("CartaoEntrarBotao", "📁 Entrar", Entrar));
        botoes.Children.Add(Botao("CartaoTirarBotao", "📤 Tirar para o PC...", TirarPeloSeletor));
        botoes.Children.Add(Botao("CartaoPorBotao", "📥 Pôr um arquivo do PC...", PorPeloSeletor));
        botoes.Children.Add(Botao("CartaoApagarBotao", "🗑 Apagar...", () => _ = ApagarComPergunta()));
        pilha.Children.Add(botoes);
        var nova = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        nova.Children.Add(_novaPasta);
        nova.Children.Add(Botao("CartaoCriarPastaBotao", "➕ Criar a pasta", () => CriarPasta(_novaPasta.Text ?? "")));
        pilha.Children.Add(nova);
        pilha.Children.Add(Botao("CartaoPs2linkBotao", "📡 Pôr o ps2link neste cartão (para o console)", () => PorPs2link()));
        pilha.Children.Add(Dica($"O ps2link vai para {Ps2Console.PastaNoCartao} com o IP do 📡 Console. No console, abra mc0:{Ps2Console.PastaNoCartao}/PS2LINK.ELF pelo uLaunchELF (docs/ps2/TESTE_NO_CONSOLE.md)."));
        pilha.Children.Add(_status);
        Content = new ScrollViewer { Content = pilha };
        _lista.DoubleTapped += (_, _) => Entrar();
        Mostrar();
    }

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    private static Button Botao(string nome, string texto, Action acao) => Pecas.Botao(texto, acao, nome);

    private string Avisar(string s)
    {
        _status.Text = s;
        _status.Foreground = Tema.Pincel(s.StartsWith('✕') ? Tema.Vermelho : Tema.Texto2);
        return s;
    }

    private static string Juntar(string pasta, string nome) => pasta == "/" ? "/" + nome : pasta + "/" + nome;

    private void Mostrar()
    {
        bool aberto = _cartao != null;
        _arquivo.Text = aberto ? $"{_imagem} ({_cartao!.Livre / 1024} KB livres)" : "Nenhum cartão aberto.";
        _pastaAtual.Text = aberto ? "Pasta: " + _pasta : "";
        _itens = aberto ? [.. _cartao!.Listar(_pasta).Where(e => e.Nome is not ("." or ".."))] : [];
        _lista.ItemsSource = _itens.Select(e => e.Pasta
            ? $"📁 {e.Nome}/  ({Math.Max(0, e.Tamanho - 2)} item(ns))"
            : $"📄 {e.Nome}  {e.Tamanho} bytes  {e.Modificado.ToLocalTime():dd/MM/yyyy HH:mm}").ToList();
    }

    private Ps2CartaoEntrada? Escolhido() => _lista.SelectedIndex is int i and >= 0 && i < _itens.Count ? _itens[i] : null;

    /// <summary>Abre uma imagem .ps2 (devolve o erro, ou null).</summary>
    public string? Abrir(string imagem)
    {
        try
        {
            _cartao = Ps2Cartao.Abrir(imagem);
            _imagem = imagem;
            _pasta = "/";
            Mostrar();
            Avisar("✓ Cartão aberto.");
            return null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Avisar("✕ O cartão não abriu: " + e.Message);
        }
    }

    /// <summary>Formata uma imagem nova (recusa se o arquivo já existe: formatar apaga tudo).</summary>
    public string? Formatar(string imagem)
    {
        if (File.Exists(imagem)) return Avisar("✕ Esse arquivo já existe: formatar apagaria tudo nele. Escolha um nome novo.");
        Ps2Cartao novo = Ps2Cartao.Formatar();
        novo.Salvar(imagem);
        return Abrir(imagem);
    }

    private void Gravar(string ok)
    {
        _cartao!.Salvar(_imagem!);
        Mostrar();
        Avisar(ok);
    }

    private void Subir()
    {
        if (_cartao == null || _pasta == "/") return;
        int k = _pasta.LastIndexOf('/');
        _pasta = k <= 0 ? "/" : _pasta[..k];
        Mostrar();
    }

    /// <summary>Entra na pasta escolhida.</summary>
    public void Entrar()
    {
        if (_cartao == null || Escolhido() is not { Pasta: true } e) return;
        _pasta = Juntar(_pasta, e.Nome);
        Mostrar();
    }

    /// <summary>Escolhe um item pelo nome (os testes e a busca usam).</summary>
    public void Escolher(string nome) => _lista.SelectedIndex = _itens.FindIndex(e => e.Nome == nome);

    /// <summary>Copia o arquivo escolhido do cartão para o PC.</summary>
    public string? Tirar(string destino)
    {
        if (_cartao == null || Escolhido() is not { Pasta: false } e) return Avisar("✕ Escolha um arquivo na lista.");
        File.WriteAllBytes(destino, _cartao.Ler(Juntar(_pasta, e.Nome)));
        Avisar($"✓ {e.Nome} → {destino}");
        return null;
    }

    /// <summary>Copia um arquivo do PC para a pasta aberta do cartão (o nome no cartão é o do arquivo).</summary>
    public string? Por(string arquivo)
    {
        if (_cartao == null) return Avisar("✕ Abra um cartão antes.");
        try
        {
            _cartao.Gravar(Juntar(_pasta, Path.GetFileName(arquivo)), File.ReadAllBytes(arquivo));
            Gravar($"✓ {Path.GetFileName(arquivo)} está em {_pasta}.");
            return null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            return Avisar("✕ Não coube ou não deu: " + e.Message);
        }
    }

    /// <summary>Cria uma pasta dentro da aberta.</summary>
    public string? CriarPasta(string nome)
    {
        nome = nome.Trim();
        if (_cartao == null) return Avisar("✕ Abra um cartão antes.");
        if (nome.Length == 0 || nome.Contains('/')) return Avisar("✕ Escreva o nome da pasta (sem barra).");
        try
        {
            _cartao.CriarPasta(Juntar(_pasta, nome));
            Gravar($"✓ Pasta {nome} criada.");
            return null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            return Avisar("✕ " + e.Message);
        }
    }

    /// <summary>Apaga o item escolhido sem perguntar (a tela pergunta antes, em <see cref="ApagarComPergunta"/>).</summary>
    public string? Apagar()
    {
        if (_cartao == null || Escolhido() is not { } e) return Avisar("✕ Escolha um item na lista.");
        try
        {
            _cartao.Apagar(Juntar(_pasta, e.Nome));
            Gravar($"✓ {e.Nome} apagado do cartão.");
            return null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
        {
            return Avisar("✕ " + ex.Message);
        }
    }

    private async Task ApagarComPergunta()
    {
        if (Escolhido() is not { } e) return;
        bool sim = await Confirmacao.Perguntar(TopLevel.GetTopLevel(this) as Window, "Apagar do cartão",
            $"Apagar {(e.Pasta ? "a pasta" : "o arquivo")} {e.Nome} do cartão {Path.GetFileName(_imagem)}? Não tem volta.", "Apagar");
        if (sim) Apagar();
    }

    /// <summary>Põe o ps2link no cartão aberto, com o IP do 📡 Console.</summary>
    public string? PorPs2link()
    {
        if (_cartao == null) return Avisar("✕ Abra ou formate um cartão antes.");
        string ip = _ip().Trim();
        if (!System.Net.IPAddress.TryParse(ip, out System.Net.IPAddress? end)) return Avisar("✕ Escreva o IP do PS2 no 📡 Console antes.");
        byte[] b = end.GetAddressBytes();
        try
        {
            // a mesma rede do IP (a máscara de 24 bits e o gateway no .1), como o ps1cli faz quando não recebe os dois
            Ps2Console.InstalarNoCartao(_f, _cartao, ip, "255.255.255.0", $"{b[0]}.{b[1]}.{b[2]}.1");
            Gravar($"✓ ps2link em {Ps2Console.PastaNoCartao} (IP {ip}).");
            return null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or FileNotFoundException)
        {
            return Avisar("✕ " + e.Message);
        }
    }

    private async void AbrirPeloSeletor()
    {
        if (TopLevel.GetTopLevel(this) is not { } t) return;
        var r = await t.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Imagem do cartão do PS2", FileTypeFilter = [new FilePickerFileType("Cartão do PS2") { Patterns = ["*.ps2", "*.bin"] }] });
        if (r.Count > 0 && r[0].TryGetLocalPath() is { } p) Abrir(p);
    }

    private async void FormatarPeloSeletor()
    {
        if (TopLevel.GetTopLevel(this) is not { } t) return;
        var r = await t.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Imagem nova do cartão", SuggestedFileName = "cartao.ps2", DefaultExtension = "ps2" });
        if (r?.TryGetLocalPath() is { } p) Formatar(p);
    }

    private async void TirarPeloSeletor()
    {
        if (Escolhido() is not { Pasta: false } e || TopLevel.GetTopLevel(this) is not { } t)
        {
            Avisar("✕ Escolha um arquivo na lista.");
            return;
        }
        var r = await t.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Tirar do cartão", SuggestedFileName = e.Nome });
        if (r?.TryGetLocalPath() is { } p) Tirar(p);
    }

    private async void PorPeloSeletor()
    {
        if (TopLevel.GetTopLevel(this) is not { } t) return;
        var r = await t.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Arquivo para o cartão" });
        if (r.Count > 0 && r[0].TryGetLocalPath() is { } p) Por(p);
    }
}
