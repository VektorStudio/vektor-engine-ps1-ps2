using System.Globalization;
using System.Numerics;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio;

/// <summary>
/// O editor de UV (item 3 das ferramentas estilo Blender, 04/11/2026), o mesmo no PS1 (Inspetor de Modelos) e no PS2
/// (a prévia do objeto): à esquerda a textura com a UV (<see cref="UvEditorControl"/>), à direita o modelo em 3D com a
/// textura como fica. Mover (arrastar), girar, escalar, espelhar, encaixar no pixel e costurar valem para os pontos
/// escolhidos; Ctrl+Z e Ctrl+Y desfazem e refazem dentro da janela; <b>Aplicar</b> manda a malha para quem abriu (o
/// PS1 troca a malha do objeto com desfazer; o PS2 grava o modelo do objeto).
/// </summary>
public sealed class UvEditorWindow : Window
{
    private const string NomeTextura = "uveditor";
    private readonly Func<SceneMesh, string?> _aplicar;
    private readonly List<int>? _facesPedidas;
    private readonly TextureEntry? _tex;
    private readonly List<SceneMesh> _desfazer = [];
    private readonly List<SceneMesh> _refazer = [];
    private readonly TextBlock _info = new() { FontSize = 11, Foreground = Tema.Pincel("#CDD6F4"), TextWrapping = TextWrapping.Wrap, FontFamily = Tema.FonteMono };
    private readonly NumericUpDown _angulo = new() { Minimum = -360, Maximum = 360, Increment = 15, Value = 90, FormatString = "0", Width = 130, FontSize = 11 };
    private readonly NumericUpDown _fator = new() { Minimum = 0.05m, Maximum = 20, Increment = 0.25m, Value = 2, FormatString = "0.00", Width = 130, FontSize = 11 };
    private readonly CheckBox _encaixe = new() { Content = "Arrastar de texel em texel", IsChecked = true, FontSize = 11, Foreground = Tema.Pincel("#CDD6F4") };
    private readonly ComboBox _gradeCombo = new() { ItemsSource = new[] { "1×1", "2×2", "4×4" }, SelectedIndex = 1, FontSize = 11, Width = 72 };
    private readonly NumericUpDown _celCol = new() { Minimum = 0, Maximum = 3, Increment = 1, Value = 0, FormatString = "0", Width = 68, FontSize = 11 };
    private readonly NumericUpDown _celRow = new() { Minimum = 0, Maximum = 3, Increment = 1, Value = 0, FormatString = "0", Width = 68, FontSize = 11 };
    private SceneMesh _mesh;

    /// <param name="titulo">O nome do objeto (vai no título).</param>
    /// <param name="mesh">A malha (a janela trabalha numa cópia).</param>
    /// <param name="tex">A textura do objeto (null = a de teste xadrez, 256×256).</param>
    /// <param name="faces">As faces que entram (null = todas as com UV).</param>
    /// <param name="aplicar">Recebe a malha nova; devolve null (deu certo) ou a mensagem do erro.</param>
    /// <param name="ps2">A prévia 3D nos eixos e nas cores do PS2.</param>
    public UvEditorWindow(string titulo, SceneMesh mesh, TextureEntry? tex, IEnumerable<int>? faces, Func<SceneMesh, string?> aplicar, bool ps2 = false)
    {
        _mesh = mesh.Clone();
        _tex = tex;
        _facesPedidas = faces?.ToList();
        _aplicar = aplicar;
        Title = "Editor de UV: " + titulo;
        Width = 1200;
        Height = 760;
        Background = Tema.Pincel("#1E1E2E");
        Vista = new Viewport3DControl { Ps1Preview = !ps2, Dithering = false, EixosPs2 = ps2 };
        Vista.TextureLookup = n => n == NomeTextura ? _tex : null;

        var barra = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
        void Botao(string texto, string dica, Action acao, string? nome = null)
        {
            var b = new Button { Content = texto, FontSize = 11, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 4, 4), Background = Tema.Pincel("#313244"), Foreground = Tema.Pincel("#CDD6F4") };
            if (nome != null) b.Name = nome;
            ToolTip.SetTip(b, dica);
            b.Click += (_, _) => acao();
            barra.Children.Add(b);
        }
        void Texto(string t) => barra.Children.Add(new TextBlock { Text = t, FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 4) });
        Botao("Tudo (A)", "Escolhe todos os pontos (Alt+A nenhum)", () => Uv.SelectAll());
        Botao("Ilha (L)", "Soma a ilha de cada ponto escolhido (ou duplo clique numa face, ou L com o mouse em cima)", EscolherIlhas);
        Texto("Girar:");
        barra.Children.Add(_angulo);
        Botao("↻ Girar", "Gira os pontos escolhidos no ângulo ao lado, em volta do centro deles (positivo = horário)", () => Girar((float)(_angulo.Value ?? 90)));
        Texto("Escala:");
        barra.Children.Add(_fator);
        Botao("⤢ Escalar", "Aumenta ou diminui os pontos escolhidos pelo fator ao lado, em volta do centro deles", () => Escalar((float)(_fator.Value ?? 2)));
        Botao("⇋ Espelhar U", "Espelha os pontos escolhidos na horizontal", () => Espelhar(true));
        Botao("⇵ Espelhar V", "Espelha os pontos escolhidos na vertical", () => Espelhar(false));
        Botao("▦ Encaixar no pixel", "Põe cada ponto escolhido no meio do texel: o byte de UV que o PS1 grava fica exato", Encaixar);
        Botao("⊞ Ajustar 1×1", "Ajusta as faces escolhidas (ou todas) para ocupar a textura inteira (0..1)", () => AjustarInteiro(), "BtnUvAjustar1x1");
        Texto("Atlas:");
        barra.Children.Add(_gradeCombo);
        barra.Children.Add(_celCol);
        barra.Children.Add(_celRow);
        Botao("⊞ Célula", "Ajusta a UV para a célula (col, lin) da grade escolhida (estilo Crocotile/atlas TIM)", () =>
        {
            int g = _gradeCombo.SelectedIndex == 0 ? 1 : _gradeCombo.SelectedIndex == 1 ? 2 : 4;
            AjustarCelula(g, (int)(_celCol.Value ?? 0), (int)(_celRow.Value ?? 0));
        }, "BtnUvAjustarCelula");
        Botao("🧵 Costurar", "Junta os pontos do mesmo vértice da malha que estão separados na UV (vão para o meio deles): as ilhas se ligam nessa aresta", () => Costurar());
        Botao("↶ Desfazer", "Ctrl+Z", () => Desfazer());
        Botao("↷ Refazer", "Ctrl+Y", () => Refazer());
        Botao("✔ Aplicar", "Manda a UV para o objeto (no PS1, com desfazer na cena; no PS2, grava o modelo do objeto)", () => Aplicar(), "BtnAplicarUv");
        _encaixe.IsCheckedChanged += (_, _) => Uv.SnapTexel = _encaixe.IsChecked == true;
        barra.Children.Add(_encaixe);

        Uv.MoveRequested += d => Mudar("Mover", m => UvEditing.Move(m, Uv.Selected, d));
        Uv.SelectionChanged += Info;
        var ajuda = new TextBlock
        {
            Text = "Clique escolhe um ponto (Shift soma), arraste no vazio escolhe pela caixa, duplo clique escolhe a ilha. Arraste um ponto escolhido para mover. Roda aproxima, botão do meio arrasta a vista, Home volta. Vermelho = costura (a aresta separada na UV).",
            FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 6, 4),
        };
        var esquerda = new DockPanel();
        DockPanel.SetDock(ajuda, Dock.Top);
        DockPanel.SetDock(_info, Dock.Bottom);
        _info.Margin = new Thickness(6);
        // a altura fixa: o texto muda a cada clique e a área da UV não pode mudar de tamanho no meio de um arraste
        _info.Height = 56;
        esquerda.Children.Add(ajuda);
        esquerda.Children.Add(_info);
        esquerda.Children.Add(new Border { Child = Uv, Margin = new Thickness(6, 0) });
        var grade = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*") };
        grade.Children.Add(esquerda);
        var direita = new Border { Background = Tema.Pincel("#11111B"), Child = Vista, Margin = new Thickness(6) };
        Grid.SetColumn(direita, 1);
        grade.Children.Add(direita);
        var raiz = new DockPanel();
        DockPanel.SetDock(barra, Dock.Top);
        raiz.Children.Add(barra);
        raiz.Children.Add(grade);
        Content = raiz;
        AddHandler(KeyDownEvent, Teclas, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Atualizar(enquadrar: true);
    }

    /// <summary>A área da UV.</summary>
    public UvEditorControl Uv { get; } = new();

    /// <summary>A prévia 3D.</summary>
    public Viewport3DControl Vista { get; }

    /// <summary>A malha de agora (a cópia da janela).</summary>
    public SceneMesh Malha => _mesh;

    /// <summary>Se já aplicou alguma vez.</summary>
    public bool Aplicado { get; private set; }

    public string InfoText => _info.Text ?? string.Empty;

    private void Atualizar(bool enquadrar = false)
    {
        Uv.Show(_mesh, _facesPedidas, _tex);
        var doc = new SceneDocument();
        SceneObject o = doc.Add(_mesh, "UV");
        o.Texture = new ObjectTexture(NomeTextura);
        doc.DeselectAll();
        Vista.Scene = doc;
        if (enquadrar) Vista.FrameAll();
        Vista.InvalidateVisual();
        Info();
    }

    private void Info()
    {
        int w = Uv.TexWidth, h = Uv.TexHeight;
        var sb = new StringBuilder();
        CultureInfo ci = CultureInfo.InvariantCulture;
        int faces = Uv.Faces.Count;
        if (faces == 0)
        {
            _info.Text = "Esta malha não tem UV. Use a UV automática antes (no Modo Edição, ou 🎨 Abrir em UV no PS2).";
            return;
        }
        int ilhas = UvEditing.Islands(_mesh, Uv.Faces).Count;
        int fora = UvEditing.ForaDoTexel(_mesh, UvEditing.Corners(_mesh, Uv.Faces), w, h);
        sb.Append(ci, $"{faces} faces, {ilhas} ilhas, {Uv.SeamCount} arestas de costura · textura {w}×{h} · {fora} cantos fora do meio do texel");
        if (Uv.Selected.Count > 0)
        {
            var ps = Uv.Selected.Select(c => UvEditing.Get(_mesh, c)).ToList();
            Vector2 lo = ps.Aggregate(Vector2.Min), hi = ps.Aggregate(Vector2.Max);
            sb.Append(ci, $"\nEscolhidos: {Uv.Selected.Count} cantos");
            if (Vector2.Distance(lo, hi) < UvEditing.Mesmo)
                sb.Append(ci, $" · U {lo.X:0.0000} V {lo.Y:0.0000} = byte ({TriangleUv.ToByte(lo.X, w)},{TriangleUv.ToByte(lo.Y, h)})");
            else
                sb.Append(ci, $" · caixa de ({TriangleUv.ToByte(lo.X, w)},{TriangleUv.ToByte(lo.Y, h)}) a ({TriangleUv.ToByte(hi.X, w)},{TriangleUv.ToByte(hi.Y, h)}) em bytes");
        }
        _info.Text = sb.ToString();
    }

    /// <summary>Aplica uma operação na cópia, com desfazer. Devolve se mudou.</summary>
    private bool Mudar(string acao, Func<SceneMesh, SceneMesh?> op)
    {
        if (Uv.Selected.Count == 0 && acao != "Costurar" && !acao.StartsWith("Ajustar", StringComparison.Ordinal))
        {
            _info.Text = $"{acao}: escolha os pontos antes (clique, caixa, A ou duplo clique na ilha).";
            return false;
        }
        SceneMesh? nova = op(_mesh);
        if (nova == null || ReferenceEquals(nova, _mesh)) return false;
        _desfazer.Add(_mesh);
        _refazer.Clear();
        _mesh = nova;
        Atualizar();
        return true;
    }

    internal void EscolherIlhas()
    {
        var faces = Uv.Selected.Select(c => c.Face).Distinct().ToList();
        if (faces.Count == 0) return;
        var ilhas = UvEditing.Islands(_mesh, Uv.Faces).Where(i => i.Any(faces.Contains));
        Uv.Select(Uv.Selected.Concat(ilhas.SelectMany(i => UvEditing.Corners(_mesh, i))));
    }

    public bool Girar(float graus) =>
        Mudar("Girar", m => UvEditing.Rotate(m, Uv.Selected, graus, UvEditing.Center(m, Uv.Selected)));

    public bool Escalar(float fator) =>
        Mudar("Escalar", m => UvEditing.Scale(m, Uv.Selected, new Vector2(fator), UvEditing.Center(m, Uv.Selected)));

    public bool Espelhar(bool horizontal) =>
        Mudar("Espelhar", m => UvEditing.Flip(m, Uv.Selected, horizontal, UvEditing.Center(m, Uv.Selected)));

    public bool Mover(Vector2 delta) => Mudar("Mover", m => UvEditing.Move(m, Uv.Selected, delta));

    public void Encaixar() =>
        Mudar("Encaixar no pixel", m => UvEditing.SnapToTexels(m, Uv.Selected, Uv.TexWidth, Uv.TexHeight));

    public bool AjustarInteiro() => AjustarCelula(1, 0, 0);

    public bool AjustarCelula(int grade, int col, int row)
    {
        int g = Math.Max(1, grade);
        int cx = Math.Clamp(col, 0, g - 1), cy = Math.Clamp(row, 0, g - 1);
        IEnumerable<int> faces = Uv.Selected.Count > 0 ? Uv.Selected.Select(c => c.Face).Distinct() : Uv.Faces;
        Vector2 min = new(cx / (float)g, cy / (float)g);
        Vector2 max = new((cx + 1) / (float)g, (cy + 1) / (float)g);
        return Mudar($"Ajustar {g}×{g}", m => UvEditing.FitToRect(m, faces, min, max, Uv.TexWidth, Uv.TexHeight));
    }

    /// <summary>Costura os escolhidos (ou, sem nada escolhido, todas as faces). Devolve quantos vértices.</summary>
    public int Costurar()
    {
        IEnumerable<int> faces = Uv.Selected.Count > 0 ? Uv.Selected.Select(c => c.Face).Distinct() : Uv.Faces;
        int n = 0;
        Mudar("Costurar", m =>
        {
            var (r, k) = UvEditing.Stitch(m, faces);
            n = k;
            return k == 0 ? null : r;
        });
        if (n == 0) _info.Text = "Costurar: nenhum vértice separado entre as faces escolhidas.\n" + _info.Text;
        return n;
    }

    public bool Desfazer()
    {
        if (_desfazer.Count == 0) return false;
        _refazer.Add(_mesh);
        _mesh = _desfazer[^1];
        _desfazer.RemoveAt(_desfazer.Count - 1);
        Atualizar();
        return true;
    }

    public bool Refazer()
    {
        if (_refazer.Count == 0) return false;
        _desfazer.Add(_mesh);
        _mesh = _refazer[^1];
        _refazer.RemoveAt(_refazer.Count - 1);
        Atualizar();
        return true;
    }

    /// <summary>Manda a malha para quem abriu. Devolve se deu certo.</summary>
    public bool Aplicar()
    {
        string? erro = _aplicar(_mesh.Clone());
        if (erro != null)
        {
            _info.Text = "✖ " + erro;
            return false;
        }
        Aplicado = true;
        _info.Text = "✔ UV aplicada.\n" + _info.Text;
        return true;
    }

    /// <summary>As teclas da janela, pegas na descida (antes da vista 3D, que tem o Ctrl+Z da cena dela).</summary>
    private void Teclas(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift) || ctrl && e.Key == Key.Y)
        {
            Refazer();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Z)
        {
            Desfazer();
            e.Handled = true;
        }
    }
}
