using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS11 b (20/11/2026, docs/ps2/STUDIO_LACUNAS_PS2.md): a sub-aba 🎞 Abertura e telas do 🎬 Diretor do PS2. Dá tela ao
/// que já existia só no ps2projeto.json e no build:
/// <list type="bullet">
/// <item>a abertura em fases (<see cref="Ps2Abertura"/>: até 6 telas com a cor, a imagem, o aparecer, o ficar e o sumir);</item>
/// <item>o "não pular" da abertura (<c>aberturaSemPular</c>);</item>
/// <item>a demonstração (<c>demonstracao</c>: os segundos parado no título até tocar a fita disco/DEMO.BIN);</item>
/// <item>as imagens de assets/telas (<see cref="Ps2Imagens"/>: as telas cheias e a carregando.png).</item>
/// </list>
/// A conferência é a do Core; gravar mexe só nesses três campos do ps2projeto.json (os outros ficam como estão).
/// </summary>
public sealed class Ps2AberturaPanel : UserControl
{
    private const string SoCor = "(só a cor de fundo)";
    private readonly string _pasta;
    private readonly List<Ps2FaseAbertura> _fases = [];
    private readonly ListBox _lista = new() { Name = "AberturaFasesList", MaxHeight = 190, MinHeight = 60 };
    private readonly ComboBox _imagem = new() { Name = "AberturaImagemCombo", MinWidth = 220 };
    private readonly NumericUpDown _r = Numero("AberturaCorR", 0, 255), _g = Numero("AberturaCorG", 0, 255), _b = Numero("AberturaCorB", 0, 255);
    private readonly NumericUpDown _aparecer = Numero("AberturaAparecer", 0, 240), _ficar = Numero("AberturaFicar", 1, 1800), _sumir = Numero("AberturaSumir", 0, 240);
    private readonly ComboBox _curva = new() { Name = "AberturaCurvaCombo", ItemsSource = Ps2Abertura.Curvas, MinWidth = 110 };
    private readonly CheckBox _semPular = new() { Name = "AberturaSemPularBox", Content = "Start e X não pulam a abertura" };
    private readonly NumericUpDown _demo = Numero("DemonstracaoBox", 0, 120);
    private readonly TextBlock _demoInfo = Dica("");
    private readonly ListBox _telas = new() { Name = "TelasList", MaxHeight = 170, MinHeight = 40 };
    private readonly TextBlock _problemas = new() { Name = "AberturaProblemasText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly StackPanel _editor = new() { Spacing = 6 };
    private bool _carregando;

    /// <summary>A última mensagem (vai para o rodapé da janela).</summary>
    public event Action<string>? StatusMudou;

    /// <summary>As fases como estão na tela (os testes conferem por aqui).</summary>
    public IReadOnlyList<Ps2FaseAbertura> Fases => _fases;

    public Ps2AberturaPanel(string pasta)
    {
        _pasta = pasta;
        Name = "Ps2AberturaRaiz";
        var pilha = new StackPanel { Margin = new Thickness(8), Spacing = 8, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };

        pilha.Children.Add(Titulo("🎞 A abertura em fases"));
        pilha.Children.Add(Dica($"Antes da intro do jogo, até {Ps2Abertura.MaxFases} telas: a cor de fundo, uma imagem de {Ps2Imagens.Pasta} no meio e o tempo de aparecer, ficar e sumir (em quadros: 60 = 1 segundo). Sem fase nenhuma, o jogo não tem abertura."));
        pilha.Children.Add(_lista);
        var botoes = new WrapPanel();
        botoes.Children.Add(Botao("AberturaNovaBotao", "➕ Nova fase", NovaFase));
        botoes.Children.Add(Botao("AberturaTirarBotao", "🗑 Tirar a fase", TirarFase));
        botoes.Children.Add(Botao("AberturaSubirBotao", "▲ Subir", () => Mover(-1)));
        botoes.Children.Add(Botao("AberturaDescerBotao", "▼ Descer", () => Mover(1)));
        pilha.Children.Add(botoes);
        _editor.Children.Add(Linha("Imagem:", _imagem));
        _editor.Children.Add(Linha("Cor de fundo (R G B):", _r, _g, _b));
        _editor.Children.Add(Linha("Quadros: aparecer, ficar, sumir:", _aparecer, _ficar, _sumir));
        _editor.Children.Add(Linha("Curva:", _curva));
        pilha.Children.Add(_editor);
        pilha.Children.Add(_semPular);

        pilha.Children.Add(Titulo("🎮 A demonstração"));
        pilha.Children.Add(Dica("Com o título parado estes segundos, o jogo toca a fita disco/DEMO.BIN (gravada pelo ⏺ Gravar partida, começando na tela de título); um botão volta ao título. 0 = desligada; de 5 a 120. Só nos jogos com o menu (📋 Créditos e menu)."));
        pilha.Children.Add(Linha("Segundos parado:", _demo));
        pilha.Children.Add(_demoInfo);

        pilha.Children.Add(Titulo("🖼 As imagens de " + Ps2Imagens.Pasta));
        pilha.Children.Add(Dica("Cada imagem (.png, .jpg ou .bmp) vira um quadro do IPU no tamanho do jogo (até 640x448; as de lado potência de 2 até 256 ficam iguais e servem de textura). A carregando.png aparece enquanto o jogo monta o mundo. O jogo usa pelo nome sem a extensão."));
        pilha.Children.Add(_telas);
        var botoesTelas = new WrapPanel();
        botoesTelas.Children.Add(Botao("TelaPorBotao", "📥 Pôr imagem...", PorImagemPeloSeletor));
        botoesTelas.Children.Add(Botao("TelaPastaBotao", "📂 Abrir a pasta", () => Abrir(Path.Combine(_pasta, Ps2Imagens.Pasta))));
        pilha.Children.Add(botoesTelas);

        pilha.Children.Add(_problemas);
        var gravar = Botao("AberturaGravarBotao", "💾 Gravar a abertura e a demonstração", () => Gravar());
        gravar.Background = Tema.Pincel(Tema.Azul);
        gravar.Foreground = Tema.Pincel(Tema.Fundo0);
        pilha.Children.Add(gravar);
        Content = new ScrollViewer { Content = pilha };

        _lista.SelectionChanged += (_, _) => MostrarFase();
        _imagem.SelectionChanged += (_, _) => GuardarFase();
        _curva.SelectionChanged += (_, _) => GuardarFase();
        foreach (NumericUpDown n in new[] { _r, _g, _b, _aparecer, _ficar, _sumir })
            n.ValueChanged += (_, _) => GuardarFase();
        _demo.ValueChanged += (_, _) => Conferir();
        Ler();
    }

    private static NumericUpDown Numero(string nome, int min, int max) =>
        new() { Name = nome, Minimum = min, Maximum = max, Increment = 1, FormatString = "0", Width = 110 };

    private static TextBlock Titulo(string t) => Pecas.Titulo(t);

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    private static Button Botao(string nome, string texto, Action acao) => Pecas.Botao(texto, acao, nome);

    private static StackPanel Linha(string rotulo, params Control[] controles)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        s.Children.Add(new TextBlock { Text = rotulo, VerticalAlignment = VerticalAlignment.Center, MinWidth = 200 });
        foreach (Control c in controles) s.Children.Add(c);
        return s;
    }

    private static void Abrir(string pasta)
    {
        Directory.CreateDirectory(pasta);
        Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(pasta);
    }

    /// <summary>Relê o ps2projeto.json e a pasta das imagens.</summary>
    public void Ler()
    {
        _carregando = true;
        try
        {
            Ps2ProjetoInfo info = Ps2Projeto.Info(_pasta) ?? new Ps2ProjetoInfo();
            _fases.Clear();
            _fases.AddRange(info.Abertura ?? []);
            _semPular.IsChecked = info.AberturaSemPular;
            _demo.Value = info.Demonstracao;
            var nomes = Ps2Imagens.Fontes(_pasta).Select(Ps2Imagens.Nome).ToList();
            _imagem.ItemsSource = new[] { SoCor }.Concat(nomes).ToList();
            _telas.ItemsSource = Ps2Imagens.Fontes(_pasta).Select(DescreverTela).ToList();
            AtualizarLista(_fases.Count > 0 ? 0 : -1);
        }
        finally
        {
            _carregando = false;
        }
        Conferir();
    }

    private static string DescreverTela(string arquivo)
    {
        using SkiaSharp.SKCodec? c = SkiaSharp.SKCodec.Create(arquivo);
        string tam = c == null ? "não abre" : $"{c.Info.Width}x{c.Info.Height} → {Ps2Imagens.Lados(c.Info.Width, c.Info.Height).Largura}x{Ps2Imagens.Lados(c.Info.Width, c.Info.Height).Altura} no jogo";
        return $"{Ps2Imagens.Nome(arquivo)}  ({Path.GetFileName(arquivo)}, {tam})";
    }

    private void AtualizarLista(int escolher)
    {
        bool antes = _carregando;
        _carregando = true;
        _lista.ItemsSource = _fases.Select((f, i) =>
            $"{i + 1}. {(string.IsNullOrWhiteSpace(f.Imagem) ? "só a cor" : f.Imagem)} · cor {f.Cor.ElementAtOrDefault(0)},{f.Cor.ElementAtOrDefault(1)},{f.Cor.ElementAtOrDefault(2)} · " +
            $"{(f.Aparecer + f.Ficar + f.Sumir) / 60.0:0.0} s ({f.Curva})").ToList();
        _lista.SelectedIndex = escolher;
        _carregando = antes;
        MostrarFase();
    }

    private void MostrarFase()
    {
        int i = _lista.SelectedIndex;
        _editor.IsEnabled = i >= 0 && i < _fases.Count;
        if (!_editor.IsEnabled) return;
        bool antes = _carregando;
        _carregando = true;
        Ps2FaseAbertura f = _fases[i];
        var itens = (List<string>)_imagem.ItemsSource!;
        int k = string.IsNullOrWhiteSpace(f.Imagem) ? 0 : itens.IndexOf(Ps2Imagens.Nome(f.Imagem.Trim()));
        _imagem.SelectedIndex = Math.Max(0, k);
        _r.Value = f.Cor.ElementAtOrDefault(0);
        _g.Value = f.Cor.ElementAtOrDefault(1);
        _b.Value = f.Cor.ElementAtOrDefault(2);
        _aparecer.Value = f.Aparecer;
        _ficar.Value = f.Ficar;
        _sumir.Value = f.Sumir;
        _curva.SelectedItem = Ps2Abertura.Curvas.Contains(f.Curva) ? f.Curva : Ps2Abertura.Curvas[0];
        _carregando = antes;
    }

    private void GuardarFase()
    {
        if (_carregando) return;
        int i = _lista.SelectedIndex;
        if (i < 0 || i >= _fases.Count) return;
        string img = _imagem.SelectedItem as string ?? SoCor;
        _fases[i] = _fases[i] with
        {
            Imagem = img == SoCor ? "" : img,
            Cor = [(int)(_r.Value ?? 0), (int)(_g.Value ?? 0), (int)(_b.Value ?? 0)],
            Aparecer = (int)(_aparecer.Value ?? 0),
            Ficar = (int)(_ficar.Value ?? 1),
            Sumir = (int)(_sumir.Value ?? 0),
            Curva = _curva.SelectedItem as string ?? Ps2Abertura.Curvas[0],
        };
        AtualizarLista(i);
        Conferir();
    }

    /// <summary>Uma fase nova no fim (a imagem é a primeira de assets/telas, se houver).</summary>
    public void NovaFase()
    {
        if (_fases.Count >= Ps2Abertura.MaxFases)
        {
            Avisar($"⚠ A abertura tem no máximo {Ps2Abertura.MaxFases} fases.");
            return;
        }
        string img = Ps2Imagens.Fontes(_pasta).Select(Ps2Imagens.Nome).FirstOrDefault() ?? "";
        _fases.Add(new Ps2FaseAbertura { Imagem = img });
        AtualizarLista(_fases.Count - 1);
        Conferir();
    }

    private void TirarFase()
    {
        int i = _lista.SelectedIndex;
        if (i < 0 || i >= _fases.Count) return;
        _fases.RemoveAt(i);
        AtualizarLista(Math.Min(i, _fases.Count - 1));
        Conferir();
    }

    private void Mover(int d)
    {
        int i = _lista.SelectedIndex, j = i + d;
        if (i < 0 || j < 0 || j >= _fases.Count) return;
        (_fases[i], _fases[j]) = (_fases[j], _fases[i]);
        AtualizarLista(j);
    }

    /// <summary>Os problemas que o build recusaria (vazio = certo), mostrados embaixo.</summary>
    public List<string> Conferir()
    {
        var p = Ps2Abertura.Conferir(_fases, Ps2Imagens.Fontes(_pasta).Select(Ps2Imagens.Nome).ToHashSet(StringComparer.Ordinal));
        int demo = (int)(_demo.Value ?? 0);
        if (demo is > 0 and < 5) p.Add("demonstração: 0 (desligada) ou de 5 a 120 segundos");
        Ps2ProjetoInfo? info = Ps2Projeto.Info(_pasta);
        bool temFita = File.Exists(Path.Combine(_pasta, "disco", "DEMO.BIN"));
        _demoInfo.Text = demo == 0 ? "Desligada."
            : info?.Menu != true ? "⚠ O jogo está sem o menu: a demonstração só roda com a tela de título (ligue em 📋 Créditos e menu)."
            : temFita ? $"✓ A fita disco/DEMO.BIN existe: ela toca depois de {demo} s parado no título."
            : "⚠ Falta a fita disco/DEMO.BIN: grave uma partida que comece no título (▶ Testar e lançar → ⏺ Gravar partida) e copie para disco/DEMO.BIN.";
        _problemas.Text = p.Count == 0 ? "✓ A abertura e a demonstração estão certas." : "✕ " + string.Join("\n✕ ", p);
        _problemas.Foreground = Tema.Pincel(p.Count == 0 ? Tema.Verde : Tema.Vermelho);
        return p;
    }

    /// <summary>Grava a abertura, o "não pular" e a demonstração no ps2projeto.json (só esses campos). Recusa com problema.</summary>
    public bool Gravar()
    {
        List<string> p = Conferir();
        if (p.Count > 0)
        {
            Avisar("✕ A abertura não foi gravada: " + p[0]);
            return false;
        }
        Ps2ProjetoInfo info = Ps2Projeto.Info(_pasta) ?? new Ps2ProjetoInfo();
        info.Abertura = _fases.Count > 0 ? [.. _fases] : null;
        info.AberturaSemPular = _semPular.IsChecked == true;
        info.Demonstracao = (int)(_demo.Value ?? 0);
        Ps2Projeto.Salvar(_pasta, info);
        Avisar($"✓ Abertura gravada ({_fases.Count} fase(s)); entra no jogo na próxima compilação.");
        return true;
    }

    /// <summary>Copia uma imagem para assets/telas (o nome no jogo é o do arquivo, sem a extensão).</summary>
    public string? PorImagem(string arquivo)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp"))
        {
            Avisar("✕ A imagem tem de ser .png, .jpg ou .bmp.");
            return null;
        }
        string pasta = Path.Combine(_pasta, Ps2Imagens.Pasta);
        Directory.CreateDirectory(pasta);
        string destino = Path.Combine(pasta, Path.GetFileName(arquivo));
        File.Copy(arquivo, destino, overwrite: true);
        var fases = _fases.ToList();
        int escolhida = _lista.SelectedIndex;
        Ler();
        _fases.Clear();
        _fases.AddRange(fases); // as fases em edição não se perdem ao pôr uma imagem
        AtualizarLista(escolhida);
        Conferir();
        Avisar($"✓ {Path.GetFileName(arquivo)} está em {Ps2Imagens.Pasta} (no jogo: \"{Ps2Imagens.Nome(arquivo)}\").");
        return destino;
    }

    private async void PorImagemPeloSeletor()
    {
        if (TopLevel.GetTopLevel(this) is not { } topo) return;
        IReadOnlyList<IStorageFile> r = await topo.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagem para assets/telas",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp"] }],
        });
        if (r.Count > 0 && r[0].TryGetLocalPath() is { } caminho)
        {
            try
            {
                PorImagem(caminho);
            }
            catch (IOException e)
            {
                Avisar("✕ Não deu para copiar: " + e.Message);
            }
        }
    }

    private void Avisar(string s) => StatusMudou?.Invoke(s);
}
