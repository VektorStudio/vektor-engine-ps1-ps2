using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;
using IOPath = System.IO.Path;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Editor visual completo de grafo de estados para IA de MOBs e Árvore de Diálogos (até 4 escolhas):
/// conectado diretamente a <see cref="Ps2IaDialogo"/> (PS2: JSON → Lua determinístico zero-alloc)
/// e exportação compatível com <c>ai_vm</c> (<c>.ps1ia</c> no PS1).
/// Inclui inspector do nó selecionado (velocidade, visão, alcance, estado inicial, remover estado/transição)
/// e editor de diálogo ramificado com preview em tempo real.
/// </summary>
public sealed class IaDialogoGrafoPanel : UserControl
{
    private static readonly JsonSerializerOptions s_jsonLeitura = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions s_jsonEscrita = new() { WriteIndented = true };

    private string _pasta;
    private readonly Canvas _canvas = new() { Width = 780, Height = 340, Background = new SolidColorBrush(Color.Parse("#141420")) };
    private readonly TextBox _nomeBox = new() { Text = "guarda", Width = 130 };
    private readonly ComboBox _modoCombo = new() { Width = 190 };
    private readonly TextBox _estadoIdBox = new() { Width = 115, Watermark = "id_estado" };
    private readonly ComboBox _comportamentoCombo = new() { Width = 130 };
    private readonly ComboBox _transOrigemCombo = new() { Width = 110 };
    private readonly ComboBox _transCondCombo = new() { Width = 120 };
    private readonly ComboBox _transDestinoCombo = new() { Width = 110 };
    private readonly TextBox _transValorBox = new() { Text = "6", Width = 54 };

    // Inspector do nó selecionado
    private readonly TextBlock _selTitulo = new() { Text = "Nenhum estado selecionado", FontWeight = FontWeight.Bold };
    private readonly TextBox _selVel = new() { Width = 62 };
    private readonly TextBox _selVisao = new() { Width = 62 };
    private readonly TextBox _selAlcance = new() { Width = 62 };
    private readonly ComboBox _selComp = new() { Width = 130 };
    private readonly ListBox _selTransList = new() { MinHeight = 70, MaxHeight = 110 };

    // Editor simples de árvore de diálogo (até 4 escolhas, PS2 dialogo.c)
    private readonly TextBox _dlgFalante = new() { Text = "Guarda", Width = 120 };
    private readonly TextBox _dlgTexto = new() { Text = "Quem está aí?", Width = 280 };
    private readonly TextBox _dlgEsc1 = new() { Text = "Sou um amigo", Width = 150 };
    private readonly TextBox _dlgEsc2 = new() { Text = "Ninguém...", Width = 150 };
    private readonly TextBox _dlgEsc3 = new() { Watermark = "escolha 3 (opcional)", Width = 150 };
    private readonly TextBox _dlgEsc4 = new() { Watermark = "escolha 4 (opcional)", Width = 150 };

    private readonly TextBox _previewBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        MinHeight = 150,
        FontFamily = Temas.Tema.FonteMono,
        FontSize = 12
    };
    private readonly TextBlock _statusText = new() { Text = "Clique em um nó para editar propriedades ou arraste para reorganizar.", Opacity = 0.85 };

    private readonly Dictionary<string, Point> _pos = new(StringComparer.OrdinalIgnoreCase);
    private MaquinaIaPs2 _maquina = CriarExemploPadrao();
    private string? _selecionado = "patrulha";
    private string? _arrastando;
    private Point _dragOffset;
    private bool _syncingInspector;

    public event Action<string>? StatusMudou;

    public IaDialogoGrafoPanel(string pasta, bool iniciarPs1 = false)
    {
        _pasta = pasta;
        Name = "IaDialogoGrafoRaiz";

        string[] comportamentos = ["parado", "patrulha", "investigar_som", "alerta", "perseguir", "cobertura", "atacar", "fugir"];
        _modoCombo.ItemsSource = new[] { "PS2 (Lua / Ps2IaDialogo)", "PS1 (ai_vm / .ps1ia)" };
        _modoCombo.SelectedIndex = iniciarPs1 ? 1 : 0;
        _modoCombo.SelectionChanged += (_, _) => AtualizarPreview();

        _comportamentoCombo.ItemsSource = comportamentos;
        _comportamentoCombo.SelectedIndex = 1;
        _selComp.ItemsSource = comportamentos;
        _selComp.SelectionChanged += (_, _) => AplicarInspector();

        _transCondCombo.ItemsSource = new[] { "viu_jogador", "ouviu_som", "dist_menor", "dist_maior", "hp_abaixo", "tempo_estado" };
        _transCondCombo.SelectedIndex = 0;

        _selVel.LostFocus += (_, _) => AplicarInspector();
        _selVisao.LostFocus += (_, _) => AplicarInspector();
        _selAlcance.LostFocus += (_, _) => AplicarInspector();

        foreach (var tb in new[] { _dlgFalante, _dlgTexto, _dlgEsc1, _dlgEsc2, _dlgEsc3, _dlgEsc4 })
            tb.LostFocus += (_, _) => AtualizarPreview();

        var btnAddEstado = new Button { Content = "+ Estado" };
        btnAddEstado.Click += (_, _) => AdicionarEstado();

        var btnAddTrans = new Button { Content = "+ Transição" };
        btnAddTrans.Click += (_, _) => AdicionarTransicao();

        var btnInicial = new Button { Content = "★ Definir Inicial" };
        btnInicial.Click += (_, _) => DefinirInicial();

        var btnRemEstado = new Button { Content = "🗑 Remover Estado" };
        btnRemEstado.Click += (_, _) => RemoverEstado();

        var btnRemTrans = new Button { Content = "✕ Remover Transição" };
        btnRemTrans.Click += (_, _) => RemoverTransicao();

        var btnSalvar = new Button { Content = "💾 Salvar JSON + Exportar" };
        btnSalvar.Classes.Add("acao");
        btnSalvar.Click += (_, _) => SalvarEExportar();

        var btnCarregar = new Button { Content = "↻ Carregar JSON" };
        btnCarregar.Click += (_, _) => CarregarJson();

        _canvas.PointerMoved += CanvasPointerMoved;
        _canvas.PointerReleased += (_, _) => _arrastando = null;

        var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        topBar.Children.Add(Rotulo("Nome:", _nomeBox));
        topBar.Children.Add(Rotulo("Alvo:", _modoCombo));
        topBar.Children.Add(btnCarregar);
        topBar.Children.Add(new TextBlock { Text = "  " });
        topBar.Children.Add(btnSalvar);

        var editBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        editBar.Children.Add(Rotulo("Novo estado:", _estadoIdBox));
        editBar.Children.Add(_comportamentoCombo);
        editBar.Children.Add(btnAddEstado);
        editBar.Children.Add(new TextBlock { Text = "   " });
        editBar.Children.Add(Rotulo("De:", _transOrigemCombo));
        editBar.Children.Add(_transCondCombo);
        editBar.Children.Add(Rotulo("Val:", _transValorBox));
        editBar.Children.Add(Rotulo("→", _transDestinoCombo));
        editBar.Children.Add(btnAddTrans);

        var inspectorBox = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1A1B26")),
            BorderBrush = new SolidColorBrush(Color.Parse("#3B3B54")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    _selTitulo,
                    new WrapPanel
                    {
                        Children =
                        {
                            Rotulo("Comp.:", _selComp),
                            Rotulo("Vel. (m/s):", _selVel),
                            Rotulo("Visão (m):", _selVisao),
                            Rotulo("Alcance (m):", _selAlcance),
                            btnInicial,
                            new TextBlock { Text = " " },
                            btnRemEstado
                        }
                    },
                    new TextBlock { Text = "Transições saindo deste estado:", FontSize = 11, Opacity = 0.8 },
                    _selTransList,
                    btnRemTrans
                }
            }
        };

        var dialogoExpander = new Expander
        {
            Header = "💬 Diálogo ramificado rápido (até 4 escolhas — gera Lua para dialogo.c)",
            IsExpanded = false,
            Content = new StackPanel
            {
                Spacing = 6,
                Margin = new Thickness(4),
                Children =
                {
                    new WrapPanel { Children = { Rotulo("Falante:", _dlgFalante), Rotulo("Texto:", _dlgTexto) } },
                    new WrapPanel { Children = { Rotulo("1:", _dlgEsc1), Rotulo("2:", _dlgEsc2), Rotulo("3:", _dlgEsc3), Rotulo("4:", _dlgEsc4) } }
                }
            }
        };

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(12),
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "Editor Visual de Grafo — IA de MOBs & Diálogos", FontSize = 16, FontWeight = FontWeight.Bold },
                    topBar,
                    editBar,
                    new Border { BorderBrush = new SolidColorBrush(Color.Parse("#3B3B54")), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _canvas },
                    _statusText,
                    inspectorBox,
                    dialogoExpander,
                    new TextBlock { Text = "Saída gerada (Lua PS2 / .ps1ia PS1):", FontWeight = FontWeight.Bold },
                    _previewBox
                }
            }
        };

        DistribuirNos();
        Redesenhar();
    }

    public void DefinirProjeto(string pasta)
    {
        if (!string.IsNullOrWhiteSpace(pasta)) _pasta = pasta;
    }

    private static StackPanel Rotulo(string txt, Control ctl) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        Margin = new Thickness(0, 0, 10, 4),
        Children = { new TextBlock { Text = txt, VerticalAlignment = VerticalAlignment.Center }, ctl }
    };

    private static float LerFloat(string? s, float padrao) =>
        float.TryParse((s ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0 ? v : padrao;

    private static MaquinaIaPs2 CriarExemploPadrao() => new()
    {
        Nome = "guarda",
        EstadoInicial = "patrulha",
        Estados =
        [
            new EstadoIaPs2
            {
                Id = "patrulha", Comportamento = "patrulha", Velocidade = 1.6f, VisaoMetros = 12f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "viu_jogador", Destino = "perseguir" },
                    new TransicaoIaPs2 { Condicao = "ouviu_som", Destino = "investigar" }
                ]
            },
            new EstadoIaPs2
            {
                Id = "investigar", Comportamento = "investigar_som", Velocidade = 1.8f, VisaoMetros = 14f,
                Transicoes = [new TransicaoIaPs2 { Condicao = "viu_jogador", Destino = "perseguir" }]
            },
            new EstadoIaPs2
            {
                Id = "perseguir", Comportamento = "perseguir", Velocidade = 2.8f, VisaoMetros = 16f, AlcanceAtaque = 2.2f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "dist_menor", Valor = 2.2f, Destino = "atacar" },
                    new TransicaoIaPs2 { Condicao = "hp_abaixo", Valor = 25f, Destino = "fugir" }
                ]
            },
            new EstadoIaPs2
            {
                Id = "atacar", Comportamento = "atacar", AlcanceAtaque = 2.2f,
                Transicoes = [new TransicaoIaPs2 { Condicao = "dist_maior", Valor = 3.0f, Destino = "perseguir" }]
            },
            new EstadoIaPs2
            {
                Id = "fugir", Comportamento = "fugir", Velocidade = 3.2f,
                Transicoes = [new TransicaoIaPs2 { Condicao = "dist_maior", Valor = 12.0f, Destino = "patrulha" }]
            }
        ]
    };

    private EstadoIaPs2? EstadoSelecionado() =>
        _selecionado == null ? null : _maquina.Estados.FirstOrDefault(e => string.Equals(e.Id, _selecionado, StringComparison.OrdinalIgnoreCase));

    private void SincronizarInspector()
    {
        _syncingInspector = true;
        try
        {
            var est = EstadoSelecionado();
            if (est == null)
            {
                _selTitulo.Text = "Nenhum estado selecionado";
                _selTransList.ItemsSource = Array.Empty<string>();
                return;
            }
            bool ini = string.Equals(est.Id, _maquina.EstadoInicial, StringComparison.OrdinalIgnoreCase);
            _selTitulo.Text = $"Estado selecionado: {est.Id}" + (ini ? " ★ (inicial)" : "");
            _selComp.SelectedItem = est.Comportamento;
            _selVel.Text = est.Velocidade.ToString("0.##", CultureInfo.InvariantCulture);
            _selVisao.Text = est.VisaoMetros.ToString("0.##", CultureInfo.InvariantCulture);
            _selAlcance.Text = est.AlcanceAtaque.ToString("0.##", CultureInfo.InvariantCulture);
            _selTransList.ItemsSource = est.Transicoes
                .Select((t, i) => $"{i + 1}. se {t.Condicao}" + (t.Valor > 0 ? $"({t.Valor:0.#})" : "") + $" → {t.Destino}")
                .ToList();
        }
        finally { _syncingInspector = false; }
    }

    private void AplicarInspector()
    {
        if (_syncingInspector) return;
        var est = EstadoSelecionado();
        if (est == null) return;
        if (_selComp.SelectedItem is string c) est.Comportamento = c;
        est.Velocidade = LerFloat(_selVel.Text, est.Velocidade);
        est.VisaoMetros = LerFloat(_selVisao.Text, est.VisaoMetros);
        est.AlcanceAtaque = LerFloat(_selAlcance.Text, est.AlcanceAtaque);
        Redesenhar();
    }

    private void DefinirInicial()
    {
        var est = EstadoSelecionado();
        if (est == null) return;
        _maquina.EstadoInicial = est.Id;
        Redesenhar();
    }

    private void RemoverEstado()
    {
        var est = EstadoSelecionado();
        if (est == null || _maquina.Estados.Count <= 1) return;
        _maquina.Estados.Remove(est);
        foreach (var e in _maquina.Estados)
            e.Transicoes.RemoveAll(t => string.Equals(t.Destino, est.Id, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(_maquina.EstadoInicial, est.Id, StringComparison.OrdinalIgnoreCase))
            _maquina.EstadoInicial = _maquina.Estados[0].Id;
        _selecionado = _maquina.Estados[0].Id;
        Redesenhar();
    }

    private void RemoverTransicao()
    {
        var est = EstadoSelecionado();
        int idx = _selTransList.SelectedIndex;
        if (est == null || idx < 0 || idx >= est.Transicoes.Count) return;
        est.Transicoes.RemoveAt(idx);
        Redesenhar();
    }

    private void DistribuirNos()
    {
        _pos.Clear();
        double cx = 390, cy = 165;
        int n = Math.Max(1, _maquina.Estados.Count);
        for (int i = 0; i < _maquina.Estados.Count; i++)
        {
            double ang = (Math.PI * 2.0 * i) / n - Math.PI * 0.5;
            double x = cx + Math.Cos(ang) * 240 - 68;
            double y = cy + Math.Sin(ang) * 110 - 26;
            _pos[_maquina.Estados[i].Id] = new Point(Math.Clamp(x, 10, 620), Math.Clamp(y, 10, 275));
        }
    }

    private void AdicionarEstado()
    {
        string id = (_estadoIdBox.Text ?? "").Trim();
        if (id.Length == 0 || _maquina.Estados.Any(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            _statusText.Text = "Informe um ID de estado único.";
            return;
        }
        _maquina.Estados.Add(new EstadoIaPs2
        {
            Id = id,
            Comportamento = _comportamentoCombo.SelectedItem?.ToString() ?? "patrulha",
            Velocidade = 2.0f,
            VisaoMetros = 12f,
            AlcanceAtaque = 2.0f
        });
        _pos[id] = new Point(60 + (_maquina.Estados.Count * 40) % 520, 40 + (_maquina.Estados.Count * 35) % 220);
        _selecionado = id;
        _estadoIdBox.Text = "";
        Redesenhar();
    }

    private void AdicionarTransicao()
    {
        string? orig = _transOrigemCombo.SelectedItem?.ToString();
        string? dest = _transDestinoCombo.SelectedItem?.ToString();
        string? cond = _transCondCombo.SelectedItem?.ToString();
        if (orig == null || dest == null || cond == null) return;
        var st = _maquina.Estados.FirstOrDefault(e => e.Id == orig);
        if (st == null) return;
        float val = LerFloat(_transValorBox.Text, 0f);
        st.Transicoes.Add(new TransicaoIaPs2 { Condicao = cond, Valor = val, Destino = dest });
        _selecionado = orig;
        Redesenhar();
    }

    private void Redesenhar()
    {
        _canvas.Children.Clear();
        var ids = _maquina.Estados.Select(e => e.Id).ToList();
        _transOrigemCombo.ItemsSource = ids;
        _transDestinoCombo.ItemsSource = ids;
        if (_transOrigemCombo.SelectedIndex < 0 && ids.Count > 0) _transOrigemCombo.SelectedIndex = 0;
        if (_transDestinoCombo.SelectedIndex < 0 && ids.Count > 1) _transDestinoCombo.SelectedIndex = 1;

        foreach (var est in _maquina.Estados)
        {
            if (!_pos.TryGetValue(est.Id, out var p0)) continue;
            var c0 = new Point(p0.X + 68, p0.Y + 26);
            foreach (var tr in est.Transicoes)
            {
                if (!_pos.TryGetValue(tr.Destino, out var p1)) continue;
                var c1 = new Point(p1.X + 68, p1.Y + 26);
                _canvas.Children.Add(new Line
                {
                    StartPoint = c0,
                    EndPoint = c1,
                    Stroke = new SolidColorBrush(Color.Parse("#7AA2F7")),
                    StrokeThickness = 2
                });
                var mid = new Point((c0.X + c1.X) * 0.5, (c0.Y + c1.Y) * 0.5 - 10);
                var lbl = new TextBlock
                {
                    Text = tr.Condicao + (tr.Valor > 0 ? $"({tr.Valor:0.#})" : ""),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.Parse("#C0CAF5")),
                    Background = new SolidColorBrush(Color.Parse("#AA141420"))
                };
                Canvas.SetLeft(lbl, mid.X - 30);
                Canvas.SetTop(lbl, mid.Y);
                _canvas.Children.Add(lbl);
            }
        }

        foreach (var est in _maquina.Estados)
        {
            if (!_pos.TryGetValue(est.Id, out var p)) p = new Point(20, 20);
            bool inicial = string.Equals(est.Id, _maquina.EstadoInicial, StringComparison.OrdinalIgnoreCase);
            bool sel = string.Equals(est.Id, _selecionado, StringComparison.OrdinalIgnoreCase);
            var card = new Border
            {
                Width = 136,
                Height = 52,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(sel ? 3 : (inicial ? 2 : 1.5)),
                BorderBrush = new SolidColorBrush(Color.Parse(sel ? "#F9E2AF" : (inicial ? "#9ECE6A" : "#565F89"))),
                Background = new SolidColorBrush(Color.Parse(inicial ? "#243528" : "#24283B")),
                Padding = new Thickness(8, 6),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = (inicial ? "★ " : "") + est.Id, FontWeight = FontWeight.Bold, FontSize = 12, Foreground = Brushes.White },
                        new TextBlock { Text = $"{est.Comportamento} ({est.Velocidade:0.#}m/s)", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#A9B1D6")) }
                    }
                }
            };
            string idCap = est.Id;
            card.PointerPressed += (_, ev) =>
            {
                _selecionado = idCap;
                _arrastando = idCap;
                var pt = ev.GetPosition(_canvas);
                var atual = _pos.GetValueOrDefault(idCap);
                _dragOffset = new Point(pt.X - atual.X, pt.Y - atual.Y);
                _statusText.Text = $"Estado '{idCap}' selecionado ({est.Comportamento}).";
                Redesenhar();
            };
            Canvas.SetLeft(card, p.X);
            Canvas.SetTop(card, p.Y);
            _canvas.Children.Add(card);
        }

        SincronizarInspector();
        AtualizarPreview();
    }

    private void CanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_arrastando == null) return;
        var pt = e.GetPosition(_canvas);
        _pos[_arrastando] = new Point(Math.Clamp(pt.X - _dragOffset.X, 4, 636), Math.Clamp(pt.Y - _dragOffset.Y, 4, 284));
        Redesenhar();
    }

    private ArvoreDialogoPs2 MontarArvoreDialogo()
    {
        var escolhas = new List<EscolhaDialogoPs2>();
        foreach (var tb in new[] { _dlgEsc1, _dlgEsc2, _dlgEsc3, _dlgEsc4 })
        {
            string txt = (tb.Text ?? "").Trim();
            if (txt.Length > 0) escolhas.Add(new EscolhaDialogoPs2 { Texto = txt, Destino = "" });
        }
        return new ArvoreDialogoPs2
        {
            Nome = string.IsNullOrWhiteSpace(_nomeBox.Text) ? "conversa" : _nomeBox.Text.Trim(),
            NoInicial = "inicio",
            Nos = [new NoDialogoPs2 { Id = "inicio", Falante = _dlgFalante.Text ?? "", Texto = _dlgTexto.Text ?? "", Escolhas = escolhas }]
        };
    }

    private string GerarPs1Ia()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Gerado pelo Editor Visual de Grafo (ai_vm PS1)");
        sb.AppendLine(CultureInfo.InvariantCulture, $"personagem {_maquina.Nome}");
        foreach (var est in _maquina.Estados)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"estado {est.Id}");
            switch (est.Comportamento)
            {
                case "patrulha": sb.AppendLine("  olhar jogador"); break;
                case "perseguir": sb.AppendLine("  andar jogador"); sb.AppendLine("  correr"); break;
                case "atacar": sb.AppendLine("  atacar"); break;
                case "fugir": sb.AppendLine("  fugir"); break;
                case "cobertura": sb.AppendLine("  cobertura"); break;
                default: sb.AppendLine("  parado"); break;
            }
            foreach (var tr in est.Transicoes)
            {
                string cond = tr.Condicao switch
                {
                    "viu_jogador" => "ve_jogador",
                    "ouviu_som" => "ouviu",
                    "dist_menor" => $"dist < {(int)(tr.Valor * 1024)}",
                    "dist_maior" => $"dist > {(int)(tr.Valor * 1024)}",
                    "hp_abaixo" => $"vida < {(int)tr.Valor}",
                    _ => "tempo > 1000"
                };
                sb.AppendLine(CultureInfo.InvariantCulture, $"  se {cond} entao ir {tr.Destino}");
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private void AtualizarPreview()
    {
        _maquina.Nome = string.IsNullOrWhiteSpace(_nomeBox.Text) ? "guarda" : _nomeBox.Text.Trim();
        if (_modoCombo.SelectedIndex == 0)
        {
            var arv = MontarArvoreDialogo();
            _previewBox.Text = Ps2IaDialogo.CompilarFsmLua(_maquina) + "\n\n-- Diálogo (dialogo.c, até 4 escolhas)\n" + Ps2IaDialogo.CompilarDialogoLua(arv);
        }
        else
        {
            _previewBox.Text = GerarPs1Ia();
        }
    }

    private void CarregarJson()
    {
        string path = IOPath.Combine(_pasta, "scripts", $"ia_{_maquina.Nome}.json");
        if (!File.Exists(path))
        {
            _statusText.Text = $"Arquivo não encontrado: {path}";
            return;
        }
        try
        {
            var lida = JsonSerializer.Deserialize<MaquinaIaPs2>(File.ReadAllText(path), s_jsonLeitura);
            if (lida != null && lida.Estados.Count > 0)
            {
                _maquina = lida;
                _nomeBox.Text = lida.Nome;
                _selecionado = lida.EstadoInicial;
                DistribuirNos();
                Redesenhar();
                _statusText.Text = $"✔ Carregado: {path}";
            }
        }
        catch (Exception ex) { _statusText.Text = $"✖ Erro ao ler JSON: {ex.Message}"; }
    }

    private void SalvarEExportar()
    {
        _maquina.Nome = string.IsNullOrWhiteSpace(_nomeBox.Text) ? "guarda" : _nomeBox.Text.Trim();
        string dir = IOPath.Combine(_pasta, "scripts");
        Directory.CreateDirectory(dir);
        string jsonPath = IOPath.Combine(dir, $"ia_{_maquina.Nome}.json");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(_maquina, s_jsonEscrita));

        if (_modoCombo.SelectedIndex == 0)
        {
            string luaPath = IOPath.Combine(dir, $"ia_{_maquina.Nome}.lua");
            var arv = MontarArvoreDialogo();
            File.WriteAllText(luaPath, Ps2IaDialogo.CompilarFsmLua(_maquina) + "\n\n" + Ps2IaDialogo.CompilarDialogoLua(arv));
            File.WriteAllText(IOPath.Combine(dir, $"dialogo_{_maquina.Nome}.json"), Ps2IaDialogo.SerializarDialogoJson(arv));
            _statusText.Text = $"✔ Salvo: ia_{_maquina.Nome}.json + dialogo_{_maquina.Nome}.json + ia_{_maquina.Nome}.lua";
        }
        else
        {
            string iaDir = IOPath.Combine(_pasta, "ia");
            Directory.CreateDirectory(iaDir);
            string iaPath = IOPath.Combine(iaDir, $"{_maquina.Nome}.ps1ia");
            File.WriteAllText(iaPath, GerarPs1Ia());
            _statusText.Text = $"✔ Salvo: ia_{_maquina.Nome}.json + ia/{_maquina.Nome}.ps1ia";
        }
        StatusMudou?.Invoke(_statusText.Text);
    }
}
