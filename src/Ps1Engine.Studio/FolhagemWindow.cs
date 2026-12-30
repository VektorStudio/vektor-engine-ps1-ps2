using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using SkiaSharp;

namespace Ps1Engine.Studio;

/// <summary>
/// O gerador de folhagem (item 8 das ferramentas estilo Blender, 04/11/2026), a mesma janela no PS1 (menu ➕ Adicionar do
/// Viewport) e no PS2 (a aba 🏠 Cena): o volume (caixa ou esfera), quantos tufos, o tamanho dos cartões, quantos planos
/// cruzados, um ou dois lados, a variação e a semente, a textura da folha e a prévia em 3D com a conta dos triângulos.
/// <b>Pôr na cena</b> manda as opções para quem abriu: o PS1 põe a malha no cenário e uns poucos sprites virados para a
/// câmera na sala; o PS2 grava um tufo como objeto e o repete na sala (<see cref="Folhagem"/>).
/// </summary>
public sealed class FolhagemWindow : Window
{
    private const string NomeTextura = "folhagem";
    private static readonly string[] SemTextura = ["(sem textura)"];
    private static readonly IBrush Texto = Tema.Pincel("#CDD6F4");
    private readonly bool _ps2;
    private readonly Func<FolhagemOpcoes, TextureEntry?, int, string?, string?> _aplicar;
    private readonly List<TextureEntry> _texturas;
    private readonly ComboBox _volume = new() { ItemsSource = new[] { "Caixa", "Esfera (moita)" }, SelectedIndex = 0, FontSize = 11, Width = 150 };
    private readonly NumericUpDown _largura = Num(0.1m, 50, 0.25m, 2, "0.00");
    private readonly NumericUpDown _profundidade = Num(0.1m, 50, 0.25m, 2, "0.00");
    private readonly NumericUpDown _tufos = Num(1, Folhagem.MaxTufos, 1, 12, "0");
    private readonly NumericUpDown _altura = Num(0.05m, 10, 0.05m, 0.6m, "0.00");
    private readonly NumericUpDown _larguraCartao = Num(0.05m, 10, 0.05m, 0.5m, "0.00");
    private readonly NumericUpDown _planos = Num(1, 4, 1, 2, "0");
    private readonly CheckBox _doisLados = new() { Content = "Dois lados (o PS1 não desenha a face de costas)", IsChecked = true, FontSize = 11, Foreground = Texto };
    private readonly NumericUpDown _variacao = Num(0, 0.9m, 0.05m, 0.3m, "0.00");
    private readonly NumericUpDown _semente = Num(0, 99999, 1, 1, "0");
    private readonly ComboBox _textura = new() { FontSize = 11, Width = 220 };
    private readonly NumericUpDown _virados = Num(0, 32, 1, 3, "0");
    private readonly ComboBox _atlas = new() { FontSize = 11, Width = 220 };
    private readonly TextBlock _info = new() { FontSize = 11, Foreground = Texto, TextWrapping = TextWrapping.Wrap, Height = 64 };
    private bool _montando = true;

    /// <param name="ps2">PS2: o tufo vira um objeto repetido na sala (sem os sprites virados); PS1: a malha no cenário.</param>
    /// <param name="texturas">As texturas que a folha pode usar (no PS1, as da biblioteca).</param>
    /// <param name="atlas">Os atlas de sprite do projeto (só no PS1).</param>
    /// <param name="aplicar">Recebe as opções, a textura, quantos sprites virados e o atlas; devolve null (deu certo) ou o erro.</param>
    public FolhagemWindow(bool ps2, IEnumerable<TextureEntry> texturas, IEnumerable<string> atlas, Func<FolhagemOpcoes, TextureEntry?, int, string?, string?> aplicar)
    {
        _ps2 = ps2;
        _aplicar = aplicar;
        _texturas = [.. texturas];
        Title = ps2 ? "Folhagem (PS2)" : "Folhagem (PS1)";
        Width = 1100;
        Height = 700;
        Background = Tema.Pincel("#1E1E2E");
        Vista = new Viewport3DControl { Ps1Preview = !ps2, Dithering = false, EixosPs2 = ps2 };
        Vista.TextureLookup = n => n == NomeTextura ? Textura : null;

        _textura.ItemsSource = SemTextura.Concat(_texturas.Select(t => t.Name)).ToList();
        _textura.SelectedIndex = _texturas.Count > 0 ? 1 : 0;
        List<string> at = [.. atlas];
        _atlas.ItemsSource = at;
        _atlas.SelectedIndex = at.Count > 0 ? 0 : -1;

        var form = new StackPanel { Spacing = 4, Margin = new Thickness(8), Width = 330 };
        void Linha(string rotulo, Control c, string dica)
        {
            var p = new DockPanel();
            var t = new TextBlock { Text = rotulo, FontSize = 11, Foreground = Texto, Width = 105, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(t, Dock.Left);
            p.Children.Add(t);
            p.Children.Add(c);
            ToolTip.SetTip(p, dica);
            form.Children.Add(p);
        }
        Linha("Volume", _volume, "Caixa: os tufos espalhados no retângulo. Esfera: a moita, os tufos dentro do círculo, mais baixos na borda.");
        Linha("Largura (m)", _largura, "O tamanho do volume em X.");
        Linha("Profundidade (m)", _profundidade, "O tamanho do volume em Z.");
        Linha("Tufos", _tufos, ps2 ? "Quantos tufos. No PS2 cada tufo é um objeto posto na sala (até 64 por sala, contando os outros)." : "Quantos tufos de cartões cruzados.");
        Linha("Altura (m)", _altura, "A altura do cartão (cada tufo varia com a variação).");
        Linha("Largura cartão", _larguraCartao, "A largura de cada cartão (m).");
        Linha("Planos", _planos, "Cartões por tufo, cruzados no meio: 2 = em X, 3 = em estrela.");
        form.Children.Add(_doisLados);
        Linha("Variação", _variacao, "Quanto o tamanho de cada tufo varia: 0 = todos iguais, 0,3 = ±30%.");
        var sem = new DockPanel();
        var nova = Botao("🎲", "Outra semente: outra disposição dos tufos", () => _semente.Value = (_semente.Value ?? 0) + 1);
        DockPanel.SetDock(nova, Dock.Right);
        sem.Children.Add(nova);
        sem.Children.Add(_semente);
        Linha("Semente", sem, "A mesma semente dá a mesma folhagem.");
        var tex = new StackPanel { Spacing = 2 };
        tex.Children.Add(_textura);
        if (ps2) tex.Children.Add(Botao("Abrir imagem...", "Usa um PNG como a textura da folha (a parte transparente recorta a folha)", () => _ = AbrirImagem(), "BtnFolhagemImagem"));
        Linha("Textura", tex, ps2 ? "A textura da folha (o PNG vai para o objeto do tufo)." : "A textura da folha, da biblioteca (a cor 0 da TIM é a transparente: recorta a folha).");
        if (!ps2)
        {
            Linha("Sprites virados", _virados, "Quantos tufos também viram sprites da sala, que olham sempre para a câmera (até 32 por sala no PS1). 0 = nenhum.");
            Linha("Atlas", _atlas, "O atlas de sprite da aba 🎭 Sprites (assets/sprites) que os sprites virados usam.");
        }
        form.Children.Add(_info);
        form.Children.Add(Botao("✔ Pôr na cena", ps2 ? "Grava o tufo como objeto do projeto e põe um por tufo na sala aberta (giro e tamanho de cada um)" : "Põe a malha no cenário (no alvo da câmera) e os sprites virados na sala aberta", () => Aplicar(), "BtnFolhagemAplicar"));

        foreach (NumericUpDown n in new[] { _largura, _profundidade, _tufos, _altura, _larguraCartao, _planos, _variacao, _semente, _virados })
            n.ValueChanged += (_, _) => Atualizar();
        _volume.SelectionChanged += (_, _) => Atualizar();
        _textura.SelectionChanged += (_, _) => Atualizar();
        _doisLados.IsCheckedChanged += (_, _) => Atualizar();

        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grade.Children.Add(new ScrollViewer { Content = form });
        var direita = new Border { Background = Tema.Pincel("#11111B"), Child = Vista, Margin = new Thickness(6) };
        Grid.SetColumn(direita, 1);
        grade.Children.Add(direita);
        Content = grade;
        _montando = false;
        Atualizar(enquadrar: true);
    }

    /// <summary>A prévia 3D.</summary>
    public Viewport3DControl Vista { get; }

    /// <summary>A malha da prévia (o volume inteiro).</summary>
    public SceneMesh Malha { get; private set; } = new();

    public string InfoText => _info.Text ?? string.Empty;

    /// <summary>Quantas vezes o Pôr na cena deu certo.</summary>
    public int Aplicados { get; private set; }

    /// <summary>As opções dos campos.</summary>
    public FolhagemOpcoes Opcoes
    {
        get => new(
            _volume.SelectedIndex == 1 ? VolumeFolhagem.Esfera : VolumeFolhagem.Caixa,
            (float)(_largura.Value ?? 2), (float)(_profundidade.Value ?? 2), (int)(_tufos.Value ?? 12),
            (float)(_altura.Value ?? 0.6m), (float)(_larguraCartao.Value ?? 0.5m), (int)(_planos.Value ?? 2),
            _doisLados.IsChecked == true, (float)(_variacao.Value ?? 0.3m), (int)(_semente.Value ?? 1));
        set
        {
            _montando = true;
            _volume.SelectedIndex = value.Volume == VolumeFolhagem.Esfera ? 1 : 0;
            _largura.Value = (decimal)value.Largura;
            _profundidade.Value = (decimal)value.Profundidade;
            _tufos.Value = value.Tufos;
            _altura.Value = (decimal)value.Altura;
            _larguraCartao.Value = (decimal)value.LarguraCartao;
            _planos.Value = value.Planos;
            _doisLados.IsChecked = value.DoisLados;
            _variacao.Value = (decimal)value.Variacao;
            _semente.Value = value.Semente;
            _montando = false;
            Atualizar(enquadrar: true);
        }
    }

    /// <summary>A textura escolhida (null = sem textura).</summary>
    public TextureEntry? Textura
    {
        get => _textura.SelectedIndex > 0 && _textura.SelectedIndex - 1 < _texturas.Count ? _texturas[_textura.SelectedIndex - 1] : null;
        set
        {
            if (value == null)
            {
                _textura.SelectedIndex = 0;
                return;
            }
            int i = _texturas.IndexOf(value);
            if (i < 0)
            {
                _texturas.Add(value);
                _textura.ItemsSource = SemTextura.Concat(_texturas.Select(t => t.Name)).ToList();
                i = _texturas.Count - 1;
            }
            _textura.SelectedIndex = i + 1;
        }
    }

    /// <summary>Quantos sprites virados (só no PS1).</summary>
    public int Virados
    {
        get => _ps2 ? 0 : (int)(_virados.Value ?? 0);
        set => _virados.Value = value;
    }

    /// <summary>O atlas dos sprites virados (só no PS1).</summary>
    public string? Atlas
    {
        get => _ps2 ? null : _atlas.SelectedItem as string;
        set => _atlas.SelectedItem = value;
    }

    /// <summary>Manda as opções para quem abriu. Devolve se deu certo (o erro fica no texto da janela).</summary>
    public bool Aplicar()
    {
        string? erro = _aplicar(Opcoes, Textura, Virados, Atlas);
        if (erro != null)
        {
            _info.Text = "✖ " + erro;
            return false;
        }
        Aplicados++;
        _info.Text = "✔ Na cena. " + Resumo();
        return true;
    }

    /// <summary>Uma imagem (PNG, JPG) como textura de 32 bits, ou null se não abre.</summary>
    public static TextureEntry? LerImagem(string caminho)
    {
        try
        {
            using SKBitmap? b = SKBitmap.Decode(caminho);
            if (b == null) return null;
            var argb = new int[b.Width * b.Height];
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    SKColor c = b.GetPixel(x, y);
                    argb[y * b.Width + x] = (c.Alpha << 24) | (c.Red << 16) | (c.Green << 8) | c.Blue;
                }
            return new TextureEntry(Path.GetFileNameWithoutExtension(caminho), caminho, b.Width, b.Height, 32, argb);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private async Task AbrirImagem()
    {
        IReadOnlyList<IStorageFile> f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "A textura da folha",
            FileTypeFilter = [new FilePickerFileType("Imagem") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        });
        if (f.Count == 0 || f[0].TryGetLocalPath() is not { } p) return;
        if (LerImagem(p) is { } t) Textura = t;
        else _info.Text = "✖ A imagem não abre.";
    }

    private string Resumo()
    {
        FolhagemOpcoes o = Opcoes;
        CultureInfo ci = CultureInfo.InvariantCulture;
        return _ps2
            ? string.Create(ci, $"{o.Tufos} tufos = {o.Tufos} objetos na sala, {Folhagem.TriangulosPorTufo(o)} triângulos cada ({Folhagem.Triangulos(o)} no total).")
            : string.Create(ci, $"{Folhagem.Triangulos(o)} triângulos no cenário da sala ({o.Tufos} tufos de {Folhagem.TriangulosPorTufo(o)})") +
              (Virados > 0 ? string.Create(ci, $" + {Math.Min(Virados, o.Tufos)} sprites virados.") : ".");
    }

    private void Atualizar(bool enquadrar = false)
    {
        if (_montando) return;
        Malha = Folhagem.Gerar(Opcoes);
        var doc = new SceneDocument();
        SceneObject so = doc.Add(Malha, "Folhagem");
        if (Textura != null) so.Texture = new ObjectTexture(NomeTextura);
        doc.DeselectAll();
        Vista.Scene = doc;
        if (enquadrar) Vista.FrameAll();
        Vista.InvalidateVisual();
        _info.Text = Resumo();
    }

    private static NumericUpDown Num(decimal min, decimal max, decimal passo, decimal valor, string formato) =>
        new() { Minimum = min, Maximum = max, Increment = passo, Value = valor, FormatString = formato, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };

    private static Button Botao(string texto, string dica, Action acao, string? nome = null)
    {
        var b = new Button { Content = texto, FontSize = 11, Padding = new Thickness(8, 4), Margin = new Thickness(0, 2, 4, 2), Background = Tema.Pincel("#313244"), Foreground = Texto };
        if (nome != null) b.Name = nome;
        ToolTip.SetTip(b, dica);
        b.Click += (_, _) => acao();
        return b;
    }
}
