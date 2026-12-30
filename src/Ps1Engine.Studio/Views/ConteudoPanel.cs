using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Producao;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// CT1 a CT3 (28/11/2026): a aba 📦 Conteúdo do PS1 e do PS2. Mostra a lista do que o jogo precisa
/// (<see cref="ConteudoDoJogo"/>) com o estado e a origem. Cada linha tem as duas rotas: "gerar pela IA", a IA certa para o
/// tipo com o bloco de contexto da filosofia do jogo (regra 10), e "trazer de fora", pela caixa de entrada
/// (<see cref="CaixaDeEntrada"/>: o tipo, a origem, o autor, a licença e o destino). O botão de aprovar marca o que o
/// usuário aprovou. As imagens e os modelos esperam essa aprovação (regras 6 e 15).
/// </summary>
public sealed class ConteudoPanel : UserControl
{
    private readonly Func<string?> _projeto;
    private readonly Action<RotaIa, ItemConteudo, string> _irPara;
    private readonly bool _modoLite;
    private readonly TextBlock _resumo = new() { Name = "ConteudoResumo", Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _linhas = new() { Name = "ConteudoLinhas", Spacing = 2 };
    private readonly TextBlock _aviso = new() { Name = "ConteudoAviso", Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _arquivos = new() { Name = "EntradaArquivos", MinWidth = 260 };
    private readonly ComboBox _tipo = new() { Name = "EntradaTipo", MinWidth = 110 };
    private readonly TextBox _nome = new() { Name = "EntradaNome", Width = 140, Watermark = "o nome no jogo" };
    private readonly ComboBox _origem = new() { Name = "EntradaOrigem", ItemsSource = new[] { "fora", "ia" }, SelectedIndex = 0 };
    private readonly TextBox _autor = new() { Name = "EntradaAutor", Width = 140, Watermark = "o autor" };
    private readonly TextBox _licenca = new() { Name = "EntradaLicenca", Width = 120, Watermark = "a licença" };
    private readonly ComboBox _destino = new() { Name = "EntradaDestino", MinWidth = 200 };
    private readonly Button _importar = new() { Name = "EntradaImportar", Content = "📥 Importar" };
    private List<ArquivoEntrada> _naCaixa = [];
    private string _destinoPedido = "";

    private static readonly TipoEntrada[] Tipos = [TipoEntrada.Modelo, TipoEntrada.Textura, TipoEntrada.Imagem, TipoEntrada.Som, TipoEntrada.Musica, TipoEntrada.Video];

    /// <param name="projeto">a pasta do projeto aberto</param>
    /// <param name="irPara">a janela abre o lugar da IA (a aba e o pedido já escrito)</param>
    public ConteudoPanel(Func<string?> projeto, Action<RotaIa, ItemConteudo, string> irPara, bool modoLite = false)
    {
        _projeto = projeto;
        _irPara = irPara;
        _modoLite = modoLite;
        if (_modoLite) _origem.ItemsSource = new[] { "fora" };
        Name = "ConteudoRaiz";
        _tipo.ItemsSource = Tipos.Select(CaixaDeEntrada.Texto).ToArray();
        _arquivos.SelectionChanged += (_, _) => AoEscolherArquivo();
        _tipo.SelectionChanged += (_, _) => AtualizarDestinos();
        _importar.Click += (_, _) => Importar();
        var ler = new Button { Name = "ConteudoLer", Content = "↻ Ler a lista" };
        ler.Click += (_, _) => Ler();
        var escolher = new Button { Name = "EntradaEscolher", Content = "📂 Pôr arquivos na caixa…" };
        escolher.Click += async (_, _) => await PorNaCaixa(null);
        var abrir = new Button { Name = "EntradaAbrirPasta", Content = "Abrir a pasta" };
        abrir.Click += (_, _) => AbrirPasta();
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 6, Margin = new Avalonia.Thickness(8),
                Children =
                {
                    new TextBlock { Text = "📦 O conteúdo do jogo", FontWeight = FontWeight.Bold, FontSize = 13, Foreground = Tema.Pincel(Tema.Texto) },
                    new TextBlock
                    {
                        Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap,
                        Text = _modoLite
                            ? "Tudo o que o projeto pede: salas, personagens, objetos, itens, sons, músicas, cenas, falas e vídeos. O build avisa o que falta. Traga conteúdo externo pela caixa de entrada, registre autor e licença e aprove cada arquivo antes de usar."
                            : "Tudo o que o projeto pede: as salas, os personagens, os objetos, os itens, os sons, as músicas, as cenas, as falas e os vídeos. Cada linha tem o estado e a origem. O build avisa o que falta. Gere pela IA (com a filosofia do jogo) ou traga de fora (pela caixa de entrada, com o autor e a licença). Imagens e modelos só vão ao disco aprovados.",
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ler, _resumo } },
                    new ScrollViewer { MaxHeight = 380, Content = _linhas },
                    _aviso,
                    new TextBlock { Text = "📥 A caixa de entrada (a pasta entrada/ do projeto)", FontWeight = FontWeight.Bold, FontSize = 13, Foreground = Tema.Pincel(Tema.Texto) },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { escolher, abrir, _arquivos } },
                    new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            Rotulo("tipo"), _tipo, Rotulo("nome"), _nome, Rotulo("origem"), _origem, Rotulo("autor"), _autor,
                            Rotulo("licença"), _licenca, Rotulo("vai para"), _destino, _importar,
                        },
                    },
                },
            },
        };
    }

    private static TextBlock Rotulo(string t) => new() { Text = t, Classes = { "rotulo" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(8, 0, 4, 0) };

    private static string Texto(EstadoConteudo e) => e switch
    {
        EstadoConteudo.Falta => "✖ falta",
        EstadoConteudo.SemOrigem => "? sem origem",
        EstadoConteudo.FeitoNoStudio => "✎ feito no Studio",
        EstadoConteudo.FeitoPelaIa => "🤖 feito pela IA",
        EstadoConteudo.TrazidoDeFora => "📥 trazido de fora",
        EstadoConteudo.Aprovado => "✔ aprovado",
        _ => "💿 no disco",
    };

    /// <summary>Lê de novo a lista e a caixa de entrada do projeto aberto.</summary>
    public void Ler()
    {
        _linhas.Children.Clear();
        string? p = _projeto();
        if (p == null || !Directory.Exists(p))
        {
            _resumo.Text = "Abra um projeto.";
            return;
        }
        List<ItemConteudo> itens;
        try { itens = ConteudoDoJogo.Listar(p); }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            _resumo.Text = "A lista não abriu: " + e.Message;
            return;
        }
        int falta = itens.Count(i => i.Estado == EstadoConteudo.Falta);
        int espera = itens.Count(i => i.Estado is EstadoConteudo.SemOrigem or EstadoConteudo.FeitoPelaIa or EstadoConteudo.TrazidoDeFora or EstadoConteudo.FeitoNoStudio);
        _resumo.Text = $"{itens.Count} coisa(s): {falta} faltam, {espera} esperam a aprovação.";
        foreach (ItemConteudo i in itens.OrderBy(i => i.Estado).ThenBy(i => i.Tipo))
            _linhas.Children.Add(Linha(p, i));
        LerCaixa(p);
    }

    private Grid Linha(string p, ItemConteudo i)
    {
        var ia = new Button { Content = "🤖 Gerar pela IA", FontSize = 11, IsEnabled = ConteudoDoJogo.Rota(i.Tipo) != RotaIa.Nenhuma };
        ia.Click += (_, _) => GerarPelaIa(p, i);
        var fora = new Button { Content = "📥 Trazer de fora", FontSize = 11, IsEnabled = i.Tipo is not (TipoConteudo.Cena or TipoConteudo.Item or TipoConteudo.Sala) };
        fora.Click += async (_, _) => await PorNaCaixa(i);
        var aprovar = new Button { Content = "✔ Aprovar", FontSize = 11, IsEnabled = i.Estado is not (EstadoConteudo.Falta or EstadoConteudo.Aprovado or EstadoConteudo.NoDisco) };
        aprovar.Click += (_, _) =>
        {
            ConteudoDoJogo.Aprovar(p, i.Chave);
            Ler();
        };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(_modoLite ? "150,110,*,90,0,Auto,Auto" : "150,110,*,90,Auto,Auto,Auto"), Tag = i.Chave };
        void Col(Control c, int n)
        {
            Grid.SetColumn(c, n);
            g.Children.Add(c);
        }
        Col(new TextBlock { Text = Texto(i.Estado), VerticalAlignment = VerticalAlignment.Center }, 0);
        Col(new TextBlock { Text = ConteudoDoJogo.Nome(i.Tipo), VerticalAlignment = VerticalAlignment.Center, Classes = { "rotulo" } }, 1);
        Col(new TextBlock { Text = $"{i.Nome}  ({i.Chave})", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, 2);
        Col(new TextBlock { Text = i.Origem, VerticalAlignment = VerticalAlignment.Center, Classes = { "rotulo" } }, 3);
        if (!_modoLite) Col(ia, 4);
        Col(fora, 5);
        Col(aprovar, 6);
        return g;
    }

    private async void GerarPelaIa(string p, ItemConteudo i)
    {
        if (ConteudoDoJogo.PedidoIa(p, i) is not { } pedido)
        {
            _aviso.Text = "O projeto não tem a FILOSOFIA_DO_JOGO.md com o \"Bloco de contexto\": escreva a filosofia antes de gerar (regra 10).";
            return;
        }
        RotaIa rota = ConteudoDoJogo.Rota(i.Tipo);
        _irPara(rota, i, pedido);
        _aviso.Text = rota switch
        {
            RotaIa.Esteira => "O pedido foi para a aba 🤖 Criar com IA. O que sair espera a sua aprovação aqui.",
            RotaIa.ImagemAgy => "O pedido foi copiado: peça aos agy pelo NanoBanana, com o bloco de estilo da filosofia (regra 6). A imagem só vai ao disco reduzida e aprovada.",
            _ => "O pedido foi copiado e a aba do som foi aberta: cole na IA de efeitos ou de música. O que sair espera a sua aprovação aqui.",
        };
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb) await cb.SetTextAsync(pedido);
    }

    private void LerCaixa(string p)
    {
        _naCaixa = CaixaDeEntrada.Listar(p);
        _arquivos.ItemsSource = _naCaixa.Select(a => $"{Path.GetFileName(a.Caminho)} ({CaixaDeEntrada.Texto(a.Tipo)})").ToArray();
        if (_naCaixa.Count > 0) _arquivos.SelectedIndex = 0;
        _importar.IsEnabled = _naCaixa.Count > 0;
    }

    private void AoEscolherArquivo()
    {
        if (_arquivos.SelectedIndex < 0 || _arquivos.SelectedIndex >= _naCaixa.Count) return;
        ArquivoEntrada a = _naCaixa[_arquivos.SelectedIndex];
        int t = Array.IndexOf(Tipos, a.Tipo);
        _tipo.SelectedIndex = t;
        if (_nome.Text is null or "") _nome.Text = Path.GetFileNameWithoutExtension(a.Caminho);
        AtualizarDestinos();
    }

    private void AtualizarDestinos()
    {
        string? p = _projeto();
        if (p == null || _tipo.SelectedIndex < 0) return;
        var d = new List<(string Valor, string Texto)> { ("", "(só no projeto)") };
        d.AddRange(CaixaDeEntrada.Destinos(p, Tipos[_tipo.SelectedIndex]));
        _destino.ItemsSource = d.Select(x => x.Texto).ToArray();
        _destino.Tag = d;
        int i = d.FindIndex(x => x.Valor == _destinoPedido);
        _destino.SelectedIndex = Math.Max(0, i);
    }

    /// <summary>"Trazer de fora": escolhe os arquivos, copia para entrada/ e já preenche o tipo, o nome e o destino da linha.</summary>
    private async Task PorNaCaixa(ItemConteudo? linha)
    {
        string? p = _projeto();
        if (p == null || TopLevel.GetTopLevel(this)?.StorageProvider is not { } sp) return;
        var arqs = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Os arquivos de fora (modelo, textura, som, música, vídeo, imagem)", AllowMultiple = linha == null });
        Directory.CreateDirectory(CaixaDeEntrada.Pasta(p));
        string? ultimo = null;
        foreach (IStorageFile f in arqs)
        {
            if (f.TryGetLocalPath() is not { } local) continue;
            ultimo = Path.Combine(CaixaDeEntrada.Pasta(p), Path.GetFileName(local));
            File.Copy(local, ultimo, overwrite: true);
        }
        if (ultimo == null) return;
        _destinoPedido = "";
        _nome.Text = "";
        if (linha != null)
        {
            // a mesma chave da linha: o nome do arquivo que a lista espera e o espaço ou a sala dela
            _nome.Text = linha.Chave.Contains('/', StringComparison.Ordinal) ? Path.GetFileNameWithoutExtension(linha.Chave) : linha.Nome;
            if (linha.Tipo == TipoConteudo.Som && !Core.Ps2.Ps2Projeto.EhPs2(p)) _destinoPedido = "som:" + linha.Nome;
        }
        LerCaixa(p);
        _arquivos.SelectedIndex = _naCaixa.FindIndex(a => a.Caminho == ultimo);
        _aviso.Text = "O arquivo está na caixa de entrada: confira o tipo, diga o autor e a licença e aperte 📥 Importar.";
    }

    private void Importar()
    {
        string? p = _projeto();
        if (p == null || _arquivos.SelectedIndex < 0 || _arquivos.SelectedIndex >= _naCaixa.Count) return;
        var destinos = _destino.Tag as List<(string Valor, string Texto)>;
        var pedido = new PedidoEntrada
        {
            Origem = _origem.SelectedItem as string ?? "fora",
            Autor = _autor.Text ?? "",
            Licenca = _licenca.Text ?? "",
            Tipo = _tipo.SelectedIndex >= 0 ? Tipos[_tipo.SelectedIndex] : TipoEntrada.Desconhecido,
            Nome = _nome.Text ?? "",
            Destino = destinos != null && _destino.SelectedIndex > 0 ? destinos[_destino.SelectedIndex].Valor : "",
        };
        ResultadoEntrada r = CaixaDeEntrada.Importar(p, _naCaixa[_arquivos.SelectedIndex].Caminho, pedido);
        _aviso.Text = r.Ok ? $"✔ Entrou como {r.Chave}. {string.Join(" ", r.Avisos)}" : "✖ " + r.Erro;
        if (r.Ok)
        {
            _nome.Text = "";
            _destinoPedido = "";
            Ler();
        }
    }

    private void AbrirPasta()
    {
        if (_projeto() is not { } p) return;
        string d = CaixaDeEntrada.Pasta(p);
        Directory.CreateDirectory(d);
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(d);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            _aviso.Text = "Não deu para abrir a pasta: " + e.Message;
        }
    }
}
