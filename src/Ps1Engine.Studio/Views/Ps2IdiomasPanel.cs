using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS11 f (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): a sub-aba 🌐 Idiomas da 📜 Lógica do PS2. O jogo é escrito em
/// português; aqui ficam os outros idiomas (<see cref="Ps2Idiomas"/>, o idiomas.json): o 🔎 Juntar traz os textos que o
/// jogo.lua mostra pelo ps2.texto, ps2.dialogo, ps2.legenda e ps2.traduzir, e cada um ganha a tradução ao lado. O texto
/// sem tradução aparece em português. O jogador escolhe o idioma nas Opções do jogo.
/// </summary>
public sealed class Ps2IdiomasPanel : UserControl
{
    private readonly string _pasta;
    private Ps2ArquivoIdiomas _arquivo = new();
    private readonly ComboBox _idiomas = new() { Name = "IdiomasCombo", MinWidth = 200 };
    private readonly TextBox _novo = new() { Name = "IdiomaNovoBox", Watermark = "nome do idioma (ex.: English)", Width = 220 };
    private readonly StackPanel _linhas = new() { Spacing = 4 };
    private readonly TextBlock _contagem = new() { Name = "IdiomasContagemText", FontSize = 12 };
    private readonly TextBlock _problemas = new() { Name = "IdiomasProblemasText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly List<(string Pt, TextBox Traducao)> _campos = [];

    /// <summary>A última mensagem (vai para o rodapé da janela).</summary>
    public event Action<string>? StatusMudou;

    /// <summary>O arquivo como está na tela (os testes conferem por aqui).</summary>
    public Ps2ArquivoIdiomas Arquivo
    {
        get
        {
            GuardarCampos();
            return _arquivo;
        }
    }

    public Ps2IdiomasPanel(string pasta)
    {
        _pasta = pasta;
        Name = "Ps2IdiomasRaiz";
        var pilha = new StackPanel { Margin = new Thickness(8), Spacing = 8, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left };
        pilha.Children.Add(new TextBlock { Text = "🌐 Os idiomas do jogo", FontWeight = FontWeight.Bold, FontSize = 15, Foreground = Tema.Pincel(Tema.Azul) });
        pilha.Children.Add(Dica($"O jogo é escrito em português. Cada idioma a mais traduz os textos que o jogo mostra pelo ps2.texto, ps2.dialogo, ps2.legenda e ps2.traduzir; o que ficar sem tradução aparece em português. O jogador escolhe nas Opções do jogo. Até {Ps2Idiomas.IdiomasMax} idiomas, {Ps2Idiomas.ParesMax} textos em cada um e {Ps2Idiomas.PoolMax / 1024} KB de texto traduzido no total (os limites da engine)."));
        var topo = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        topo.Children.Add(new TextBlock { Text = "Idioma:", VerticalAlignment = VerticalAlignment.Center });
        topo.Children.Add(_idiomas);
        topo.Children.Add(Botao("IdiomaTirarBotao", "🗑 Tirar o idioma", TirarIdioma));
        topo.Children.Add(_novo);
        topo.Children.Add(Botao("IdiomaNovoBotao", "➕ Novo idioma", () => NovoIdioma(_novo.Text ?? "")));
        pilha.Children.Add(topo);
        var acoes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        acoes.Children.Add(Botao("IdiomasJuntarBotao", "🔎 Juntar os textos do jogo", () => JuntarTextos()));
        acoes.Children.Add(_contagem);
        pilha.Children.Add(acoes);
        pilha.Children.Add(_linhas);
        pilha.Children.Add(_problemas);
        var gravar = Botao("IdiomasGravarBotao", "💾 Gravar os idiomas", () => Gravar());
        gravar.Background = Tema.Pincel(Tema.Azul);
        gravar.Foreground = Tema.Pincel(Tema.Fundo0);
        pilha.Children.Add(gravar);
        Content = new ScrollViewer { Content = pilha };
        _idiomas.SelectionChanged += (_, _) => MostrarIdioma();
        Ler();
    }

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    private static Button Botao(string nome, string texto, Action acao) => Pecas.Botao(texto, acao, nome);

    private Ps2Idioma? Atual => _idiomas.SelectedIndex is int i and >= 0 && i < _arquivo.Idiomas.Count ? _arquivo.Idiomas[i] : null;

    /// <summary>Relê o idiomas.json.</summary>
    public void Ler()
    {
        try
        {
            _arquivo = Ps2Idiomas.Ler(_pasta);
        }
        catch (System.Text.Json.JsonException e)
        {
            _arquivo = new Ps2ArquivoIdiomas();
            Avisar($"✕ O {Ps2Idiomas.Arquivo} não abre: {e.Message}");
        }
        AtualizarIdiomas(0);
    }

    private void AtualizarIdiomas(int escolher)
    {
        _campos.Clear();
        _idiomas.ItemsSource = _arquivo.Idiomas.Select(i => i.Nome).ToList();
        _idiomas.SelectedIndex = _arquivo.Idiomas.Count > 0 ? Math.Clamp(escolher, 0, _arquivo.Idiomas.Count - 1) : -1;
        MostrarIdioma();
    }

    private void GuardarCampos()
    {
        if (Atual is not { } i) return;
        foreach (var (pt, caixa) in _campos) i.Textos[pt] = caixa.Text ?? "";
    }

    private void MostrarIdioma()
    {
        _linhas.Children.Clear();
        _campos.Clear();
        if (Atual is not { } i)
        {
            _linhas.Children.Add(Dica("Nenhum idioma além do português. Escreva o nome e toque em ➕ Novo idioma."));
            Conferir();
            return;
        }
        foreach (var (pt, tr) in i.Textos)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
            g.Children.Add(new TextBlock { Text = pt, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Tema.Pincel(Tema.Texto2) });
            var caixa = new TextBox { Text = tr, Watermark = "(sem tradução: vai em português)", AcceptsReturn = false };
            caixa.TextChanged += (_, _) => Conferir();
            Grid.SetColumn(caixa, 2);
            g.Children.Add(caixa);
            _linhas.Children.Add(g);
            _campos.Add((pt, caixa));
        }
        if (i.Textos.Count == 0) _linhas.Children.Add(Dica("Sem textos ainda: toque em 🔎 Juntar os textos do jogo."));
        Conferir();
    }

    /// <summary>Cria um idioma (devolve o erro, ou null).</summary>
    public string? NovoIdioma(string nome)
    {
        GuardarCampos();
        nome = nome.Trim();
        if (nome.Length == 0) return Avisar("✕ Escreva o nome do idioma.");
        if (_arquivo.Idiomas.Any(x => x.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase))) return Avisar($"✕ O idioma {nome} já existe.");
        if (_arquivo.Idiomas.Count >= Ps2Idiomas.IdiomasMax) return Avisar($"✕ A engine aceita até {Ps2Idiomas.IdiomasMax} idiomas além do português.");
        var novo = new Ps2Idioma { Nome = nome };
        Ps2Idiomas.Juntar(novo, Ps2Idiomas.TextosDoJogo(_pasta));
        _arquivo.Idiomas.Add(novo);
        _novo.Text = "";
        AtualizarIdiomas(_arquivo.Idiomas.Count - 1);
        Avisar($"✓ {nome}: {novo.Textos.Count} texto(s) do jogo para traduzir.");
        return null;
    }

    private void TirarIdioma()
    {
        if (Atual is not { } i) return;
        _arquivo.Idiomas.Remove(i);
        AtualizarIdiomas(0);
        Avisar($"O idioma {i.Nome} saiu da lista (o arquivo só muda ao gravar).");
    }

    /// <summary>Junta no idioma aberto os textos do jogo que faltam. Devolve quantos entraram.</summary>
    public int JuntarTextos()
    {
        GuardarCampos();
        if (Atual is not { } i)
        {
            Avisar("✕ Crie um idioma antes.");
            return 0;
        }
        int n = Ps2Idiomas.Juntar(i, Ps2Idiomas.TextosDoJogo(_pasta));
        MostrarIdioma();
        Avisar(n == 0 ? "Nenhum texto novo no jogo.lua." : $"✓ {n} texto(s) novo(s) do jogo.");
        return n;
    }

    private List<string> Conferir()
    {
        GuardarCampos();
        if (Atual is { } i)
        {
            int feitos = i.Textos.Count(x => x.Value.Trim().Length > 0);
            _contagem.Text = $"{feitos} de {i.Textos.Count} traduzidos";
        }
        else _contagem.Text = "";
        List<string> p = Ps2Idiomas.Conferir(_arquivo);
        _problemas.Text = p.Count == 0 ? "✓ Dentro dos limites da engine." : "✕ " + string.Join("\n✕ ", p);
        _problemas.Foreground = Tema.Pincel(p.Count == 0 ? Tema.Verde : Tema.Vermelho);
        return p;
    }

    /// <summary>Grava o idiomas.json (recusa fora dos limites). Vale na próxima compilação.</summary>
    public bool Gravar()
    {
        List<string> p = Conferir();
        if (p.Count > 0)
        {
            Avisar("✕ Os idiomas não foram gravados: " + p[0]);
            return false;
        }
        Ps2Idiomas.Salvar(_pasta, _arquivo);
        Avisar($"✓ {_arquivo.Idiomas.Count} idioma(s) gravado(s); entram no jogo na próxima compilação.");
        return true;
    }

    private string Avisar(string s)
    {
        StatusMudou?.Invoke(s);
        return s;
    }
}
