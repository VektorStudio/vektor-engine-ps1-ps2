using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// O "Material do console" do PS1 (item 7 das ferramentas estilo Blender, 04/11/2026), aberto pelo botão 🎨 Material do
/// painel de Textura do Viewport: no lugar dos nós de shader do Blender (o PS1 não tem shader), uma janela com tudo o que
/// a GPU do PS1 faz com o objeto escolhido — a textura da biblioteca e a repetição, a mistura (vidro, fogo, sombra), o
/// decalque e o reflexo de metal —, a prévia do objeto sozinho e a conta do custo (a VRAM da textura com a paleta, as
/// passadas, os triângulos). Cada mudança vai para os objetos selecionados pela cena do Viewport, com desfazer.
/// </summary>
public sealed class MaterialWindow : Window
{
    private const string Nenhuma = "(nenhuma: cor por face)";
    private static readonly IBrush Texto = Tema.Pincel("#CDD6F4");
    private readonly SceneDocument _cena;
    private readonly Func<IReadOnlyList<TextureEntry>> _biblioteca;
    private readonly Action _aoMudar;
    private readonly ComboBox _textura = new() { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _repete = new() { Minimum = (decimal)ObjectTexture.MinTile, Maximum = (decimal)ObjectTexture.MaxTile, Increment = 0.25m, FormatString = "0.00", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _mistura = new() { ItemsSource = SceneObject.MisturaNomes, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _decalque = new() { ItemsSource = SceneObject.DecalqueNomes, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Slider _reflexo = new() { Minimum = 0, Maximum = 100, SmallChange = 5, LargeChange = 25 };
    private readonly TextBlock _titulo = new() { FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#F9E2AF") };
    private readonly TextBlock _resumo = new() { FontSize = 11, Foreground = Texto, TextWrapping = TextWrapping.Wrap };
    private List<TextureEntry> _texturas = [];
    private bool _lendo;

    /// <param name="cena">A cena do Viewport (as mudanças vão para os selecionados, com desfazer).</param>
    /// <param name="biblioteca">As texturas da biblioteca do projeto, lidas de novo a cada atualização.</param>
    /// <param name="aoMudar">Avisa o Studio para redesenhar os painéis depois de uma mudança.</param>
    public MaterialWindow(SceneDocument cena, Func<IReadOnlyList<TextureEntry>> biblioteca, Action aoMudar)
    {
        _cena = cena;
        _biblioteca = biblioteca;
        _aoMudar = aoMudar;
        Title = "Material do console (PS1)";
        Width = 1000;
        Height = 620;
        Background = Tema.Pincel("#1E1E2E");
        Vista = new Viewport3DControl { Ps1Preview = true, Dithering = false };
        Vista.TextureLookup = n => _texturas.FirstOrDefault(t => t.Name == n);

        var form = new StackPanel { Spacing = 5, Margin = new Thickness(8), Width = 340 };
        form.Children.Add(_titulo);
        void Linha(string rotulo, Control c, string dica)
        {
            var t = new TextBlock { Text = rotulo, FontSize = 11, Foreground = Texto, Margin = new Thickness(0, 4, 0, 0) };
            ToolTip.SetTip(c, dica);
            form.Children.Add(t);
            form.Children.Add(c);
        }
        Linha("Textura (biblioteca do projeto)", _textura, "A TIM de 4 ou 8 bits com paleta (assets/textures). A cor 0 da paleta é a transparente. '(nenhuma)' volta para a cor de cada face.");
        Linha("Repetir a cada (m)", _repete, "O tamanho de uma repetição da textura. No PS1 cada repetição vira 2 triângulos: repetições pequenas pesam mais.");
        Linha("Mistura no jogo", _mistura, "Os modos de semitransparência da GPU do PS1: meio a meio (vidro, água), soma (fogo, luz), subtrai (sombra), um quarto (névoa leve). A GPU lê o fundo de cada pixel misturado.");
        Linha("Decalque", _decalque, "Uma placa com a mancha encostada na parede: o build assa a mancha na textura da parede (não vira geometria).");
        Linha("Reflexo de metal (entidades)", _reflexo, "Uma 2ª passada com a textura de reflexo somada, que corre pela lataria conforme a câmera. Só nas entidades; custa os triângulos mais uma vez.");
        form.Children.Add(new TextBlock { Text = "O que o console vai fazer", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#89B4FA"), Margin = new Thickness(0, 10, 0, 0) });
        form.Children.Add(_resumo);

        _textura.SelectionChanged += (_, _) => Mudar(() => _textura.SelectedIndex >= 0 && TrocarTextura());
        _repete.ValueChanged += (_, _) => Mudar(TrocarRepeticao);
        _mistura.SelectionChanged += (_, _) => Mudar(() => _mistura.SelectedIndex >= 0 && _cena.SetMistura(_cena.Selected, (byte)_mistura.SelectedIndex));
        _decalque.SelectionChanged += (_, _) => Mudar(() => _decalque.SelectedIndex >= 0 && _cena.SetDecalque(_cena.Selected, (byte)_decalque.SelectedIndex));
        _reflexo.ValueChanged += (_, _) => Mudar(() => _cena.SetReflexo(_cena.Selected, (float)(_reflexo.Value / 100)));
        _cena.Changed += Ler;
        Closed += (_, _) => _cena.Changed -= Ler;

        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grade.Children.Add(new ScrollViewer { Content = form });
        var direita = new Border { Background = Tema.Pincel("#11111B"), Child = Vista, Margin = new Thickness(6) };
        Grid.SetColumn(direita, 1);
        grade.Children.Add(direita);
        Content = grade;
        Ler();
        Vista.FrameAll();
    }

    /// <summary>A prévia do objeto ativo sozinho, com o material.</summary>
    public Viewport3DControl Vista { get; }

    /// <summary>O resumo do custo do material do objeto ativo.</summary>
    public string Resumo => _resumo.Text ?? string.Empty;

    public string? TexturaEscolhida => _textura.SelectedIndex > 0 ? _texturas[_textura.SelectedIndex - 1].Name : null;

    public int Mistura { get => _mistura.SelectedIndex; set => _mistura.SelectedIndex = value; }

    public int Decalque { get => _decalque.SelectedIndex; set => _decalque.SelectedIndex = value; }

    public double Reflexo { get => _reflexo.Value; set => _reflexo.Value = value; }

    public double Repeticao { get => (double)(_repete.Value ?? 1); set => _repete.Value = (decimal)value; }

    /// <summary>Escolhe a textura pelo nome (null = nenhuma).</summary>
    public void EscolherTextura(string? nome) =>
        _textura.SelectedIndex = nome == null ? 0 : _texturas.FindIndex(t => t.Name == nome) + 1;

    private void Mudar(Func<bool> acao)
    {
        if (_lendo || _cena.Selected.Count == 0) return;
        if (acao()) _aoMudar();
        Ler();
    }

    private bool TrocarTextura()
    {
        string? nome = TexturaEscolhida;
        if (nome == null) return _cena.SetTexture(_cena.Selected, null, "Material: sem textura") > 0;
        float tile = _cena.Active?.Texture?.TileMeters ?? (float)Repeticao;
        return _cena.SetTexture(_cena.Selected, new ObjectTexture(nome, tile), "Material: textura") > 0;
    }

    private bool TrocarRepeticao()
    {
        if (_cena.Active?.Texture is not { } t) return false;
        float tile = Math.Clamp((float)Repeticao, ObjectTexture.MinTile, ObjectTexture.MaxTile);
        return MathF.Abs(t.TileMeters - tile) > 1e-4f && _cena.SetTexture(_cena.Selected, t with { TileMeters = tile }, "Material: repetição") > 0;
    }

    /// <summary>Lê o objeto ativo para os campos, a prévia e o resumo.</summary>
    private void Ler()
    {
        _lendo = true;
        try
        {
            _texturas = [.. _biblioteca()];
            SceneObject? a = _cena.Active;
            bool pode = a != null && a.Kind != ObjectKind.Camera && a.Clips == null;
            _textura.ItemsSource = new[] { Nenhuma }.Concat(_texturas.Select(t => $"{t.Name} {t.Width}×{t.Height}, {t.Bpp} bits")).ToList();
            foreach (Control c in new Control[] { _textura, _repete, _mistura, _decalque, _reflexo }) c.IsEnabled = pode;
            if (a == null || !pode)
            {
                _titulo.Text = a == null ? "Nenhum objeto escolhido" : $"{a.Name}: câmeras e personagens não têm este material";
                _resumo.Text = "Escolha um objeto do cenário ou uma entidade no Viewport.";
                Vista.Scene = new SceneDocument();
                return;
            }
            _titulo.Text = $"{a.Name} ({(a.Kind == ObjectKind.Entity ? "entidade" : "cenário")})" + (_cena.Selected.Count > 1 ? $" e mais {_cena.Selected.Count - 1}" : "");
            int idx = a.Texture is { } ot ? _texturas.FindIndex(t => t.Name == ot.Name) + 1 : 0;
            _textura.SelectedIndex = Math.Max(0, idx);
            _repete.IsEnabled = a.Texture != null;
            _repete.Value = (decimal)(a.Texture?.TileMeters ?? 1f);
            _mistura.SelectedIndex = Math.Clamp((int)a.Mistura, 0, SceneObject.MisturaNomes.Length - 1);
            _decalque.SelectedIndex = Math.Clamp((int)a.Decalque, 0, SceneObject.DecalqueNomes.Length - 1);
            _decalque.IsEnabled = a.Kind == ObjectKind.Scenery;
            _reflexo.IsEnabled = a.Kind == ObjectKind.Entity;
            _reflexo.Value = Math.Round(a.Reflexo * 100);
            TextureEntry? tex = a.Texture is { } t2 ? _texturas.FirstOrDefault(t => t.Name == t2.Name) : null;
            _resumo.Text = string.Join("\n", MaterialConsole.ResumoPs1(a, tex).Select(l => "• " + l));

            // a prévia: o objeto sozinho na origem, com a textura e a repetição dele
            var doc = new SceneDocument();
            SceneObject so = doc.Add(a.Mesh, a.Name);
            so.Texture = a.Texture;
            so.Mistura = a.Mistura;
            doc.DeselectAll();
            Vista.Scene = doc;
            Vista.InvalidateVisual();
        }
        finally
        {
            _lendo = false;
        }
    }
}
