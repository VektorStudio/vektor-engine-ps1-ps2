using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Editor visual de arvore de dialogos: lista/grafo visual de nos ramificados com falante, timbre de voz,
/// retrato, até 3 linhas, opções com flags/destino e compilacao direta em <c>eventos.ps1s</c>.
/// </summary>
public sealed class DialogoTreePanel : UserControl
{
    public DialogoArquivo Arquivo { get; private set; } = new();
    public NoDialogo? Selecionado { get; private set; }
    public Action<DialogoArquivo>? AoSalvarESincronizar { get; set; }

    private readonly ListBox _listaNos = new() { Background = Tema.Pincel("#11111B"), Foreground = Tema.Pincel("#CDD6F4") };
    private readonly Canvas _canvas = new() { Background = Tema.Pincel("#11111B"), ClipToBounds = true };
    private readonly TextBox _tbSinal = new();
    private readonly TextBox _tbFalante = new();
    private readonly ComboBox _cbTimbre = new() { ItemsSource = new[] { "homem", "mulher", "robo", "grave", "monstro", "radio", "crianca", "mudo" }, SelectedIndex = 0 };
    private readonly TextBox _tbSom = new();
    private readonly TextBox _tbLinhas = new() { AcceptsReturn = true, Height = 64, TextWrapping = TextWrapping.Wrap };
    private readonly NumericUpDown _nuAtlas = new() { Minimum = 0, Maximum = 8, Increment = 1, Value = 0 };
    private readonly NumericUpDown _nuQuadro = new() { Minimum = 0, Maximum = 255, Increment = 1, Value = 0 };
    private readonly NumericUpDown _nuDarItem = new() { Minimum = 0, Maximum = 16, Increment = 1, Value = 0 };
    private readonly NumericUpDown _nuDarOuro = new() { Minimum = -9999, Maximum = 9999, Increment = 10, Value = 0 };
    private readonly NumericUpDown _nuLoja = new() { Minimum = 0, Maximum = 4, Increment = 1, Value = 0 };
    private readonly StackPanel _opcoesBox = new() { Spacing = 4 };
    private readonly TextBlock _status = new() { Foreground = Tema.Pincel("#A6E3A1"), FontSize = 11 };

    private bool _atualizandoLista;

    public DialogoTreePanel()
    {
        var top = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 8),
            Children =
            {
                Btn("➕ Novo nó", "#89B4FA", "#11111B", AdicionarNo),
                Btn("🗑 Apagar nó", "#313244", "#F38BA8", ApagarNo),
                Btn("📜 Salvar + Gerar eventos.ps1s", "#A6E3A1", "#11111B", () => AoSalvarESincronizar?.Invoke(Arquivo)),
                _status,
            },
        };

        _listaNos.SelectionChanged += (_, _) =>
        {
            if (_atualizandoLista) return;
            if (_listaNos.SelectedIndex >= 0 && _listaNos.SelectedIndex < Arquivo.Nos.Count)
                SelecionarNo(Arquivo.Nos[_listaNos.SelectedIndex]);
        };

        var dirScroll = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    Lbl("Sinal de entrada (emitir N / quando sinal N):"), _tbSinal,
                    Lbl("Falante:"), _tbFalante,
                    Lbl("Timbre de voz / dublagem:"), _cbTimbre,
                    Lbl("Som VAG opcional (ID no banco, ex: FAL01):"), _tbSom,
                    Lbl("Falas (ate 3 linhas, uma por linha):"), _tbLinhas,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Lbl("Retrato atlas (0=off):"), _nuAtlas, Lbl("Quadro:"), _nuQuadro } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Lbl("Dar item:"), _nuDarItem, Lbl("Ouro:"), _nuDarOuro, Lbl("Loja (1..4):"), _nuLoja } },
                    Lbl("Escolhas (ate 3 opcoes -> flag / proximo nó ID):"), _opcoesBox,
                    Btn("➕ Acrescentar opção", "#313244", "#CDD6F4", AdicionarOpcao),
                    Btn("💾 Aplicar alterações no nó", "#F9E2AF", "#11111B", AplicarEdicaoNo),
                },
            },
        };

        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("220, *, 360") };
        main.Children.Add(new Border { [Grid.ColumnProperty] = 0, BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _listaNos });
        main.Children.Add(new Border { [Grid.ColumnProperty] = 1, BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _canvas });
        main.Children.Add(new Border { [Grid.ColumnProperty] = 2, Background = Tema.Pincel("#181825"), BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Child = dirScroll });

        var dock = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        dock.Children.Add(main);
        Content = dock;
        Carregar(DialogoArquivo.Defaults());
    }

    public void Carregar(DialogoArquivo arq)
    {
        Arquivo = arq ?? new DialogoArquivo();
        AtualizarListaEGrafo();
        if (Arquivo.Nos.Count > 0) _listaNos.SelectedIndex = 0;
    }

    public void MostrarStatus(string txt) => _status.Text = txt;

    private void AtualizarListaEGrafo()
    {
        _atualizandoLista = true;
        try
        {
            int idx = Selecionado != null ? Arquivo.Nos.IndexOf(Selecionado) : -1;
            _listaNos.ItemsSource = Arquivo.Nos.Select(n => $"#{n.Id} [{n.SinalEntrada}] {n.Falante}: {(n.Linhas.FirstOrDefault() ?? "").Trim()}").ToList();
            if (idx >= 0 && idx < Arquivo.Nos.Count) _listaNos.SelectedIndex = idx;
        }
        finally
        {
            _atualizandoLista = false;
        }
        AtualizarGrafo();
    }

    private void AtualizarGrafo()
    {
        _canvas.Children.Clear();
        var porId = Arquivo.Nos.ToDictionary(n => n.Id, n => n);
        foreach (NoDialogo n in Arquivo.Nos)
        {
            foreach (OpcaoDialogo op in n.Opcoes)
            {
                if (op.ProximoNoId <= 0 || !porId.TryGetValue(op.ProximoNoId, out NoDialogo? dst)) continue;
                var line = new Line
                {
                    StartPoint = new Point(n.X + 80, n.Y + 28),
                    EndPoint = new Point(dst.X + 80, dst.Y + 28),
                    Stroke = Tema.Pincel("#89B4FA"),
                    StrokeThickness = 2,
                };
                _canvas.Children.Add(line);
            }
        }
        foreach (NoDialogo n in Arquivo.Nos)
        {
            bool sel = ReferenceEquals(n, Selecionado);
            var card = new Border
            {
                Width = 170,
                Padding = new Thickness(8, 6),
                CornerRadius = new CornerRadius(6),
                Background = Tema.Pincel(sel ? "#313244" : "#1E1E2E"),
                BorderBrush = Tema.Pincel(sel ? "#F9E2AF" : "#45475A"),
                BorderThickness = new Thickness(sel ? 2 : 1),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = $"Nó #{n.Id} • Sinal {n.SinalEntrada}", Foreground = Tema.Pincel("#F9E2AF"), FontWeight = FontWeight.Bold, FontSize = 11 },
                        new TextBlock { Text = $"{n.Falante} ({n.Timbre})", Foreground = Tema.Pincel("#89B4FA"), FontSize = 11 },
                        new TextBlock { Text = string.Join(" / ", n.Linhas.Take(2)), Foreground = Tema.Pincel("#CDD6F4"), FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            Canvas.SetLeft(card, n.X);
            Canvas.SetTop(card, n.Y);
            card.PointerPressed += (_, _) => SelecionarNo(n);
            _canvas.Children.Add(card);
        }
    }

    private void SelecionarNo(NoDialogo n)
    {
        Selecionado = n;
        _tbSinal.Text = n.SinalEntrada.ToString(CultureInfo.InvariantCulture);
        _tbFalante.Text = n.Falante;
        _cbTimbre.SelectedItem = n.Timbre;
        _tbSom.Text = n.SomId;
        _tbLinhas.Text = string.Join(Environment.NewLine, n.Linhas);
        _nuAtlas.Value = n.RetratoAtlas;
        _nuQuadro.Value = n.RetratoQuadro;
        _nuDarItem.Value = n.DarItem;
        _nuDarOuro.Value = n.DarOuro;
        _nuLoja.Value = n.AbrirLoja;
        ReconstruirOpcoes(n);
        AtualizarGrafo();
    }

    private void ReconstruirOpcoes(NoDialogo n)
    {
        _opcoesBox.Children.Clear();
        for (int i = 0; i < n.Opcoes.Count; i++)
        {
            OpcaoDialogo op = n.Opcoes[i];
            int idx = i;
            var tbTxt = new TextBox { Text = op.Texto, Width = 140 };
            var tbDest = new TextBox { Text = op.ProximoNoId.ToString(CultureInfo.InvariantCulture), Width = 48 };
            var tbFlag = new TextBox { Text = op.LigarFlag.ToString(CultureInfo.InvariantCulture), Width = 48 };
            tbTxt.TextChanged += (_, _) => op.Texto = tbTxt.Text ?? "";
            tbDest.TextChanged += (_, _) => { if (int.TryParse(tbDest.Text, out int v)) op.ProximoNoId = v; };
            tbFlag.TextChanged += (_, _) => { if (int.TryParse(tbFlag.Text, out int v)) op.LigarFlag = v; };
            var del = Btn("✕", "#313244", "#F38BA8", () => { n.Opcoes.RemoveAt(idx); ReconstruirOpcoes(n); AtualizarListaEGrafo(); });
            _opcoesBox.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children = { tbTxt, new TextBlock { Text = "→#", VerticalAlignment = VerticalAlignment.Center }, tbDest, new TextBlock { Text = "F:", VerticalAlignment = VerticalAlignment.Center }, tbFlag, del },
            });
        }
    }

    private void AdicionarNo()
    {
        int id = Arquivo.Nos.Count == 0 ? 1 : Arquivo.Nos.Max(x => x.Id) + 1;
        var novo = new NoDialogo
        {
            Id = id,
            SinalEntrada = 119 + id,
            Falante = "Personagem",
            Linhas = ["Nova fala do diálogo."],
            X = 40 + (id % 3) * 210,
            Y = 40 + (id / 3) * 110,
        };
        Arquivo.Nos.Add(novo);
        SelecionarNo(novo);
    }

    private void ApagarNo()
    {
        if (Selecionado == null) return;
        Arquivo.Nos.Remove(Selecionado);
        Selecionado = Arquivo.Nos.FirstOrDefault();
        AtualizarListaEGrafo();
        if (Selecionado != null) SelecionarNo(Selecionado);
    }

    private void AdicionarOpcao()
    {
        if (Selecionado == null || Selecionado.Opcoes.Count >= 3) return;
        Selecionado.Opcoes.Add(new OpcaoDialogo { Texto = "Nova opção" });
        ReconstruirOpcoes(Selecionado);
    }

    private void AplicarEdicaoNo()
    {
        if (Selecionado == null) return;
        if (int.TryParse(_tbSinal.Text, out int sig) && sig > 0) Selecionado.SinalEntrada = sig;
        Selecionado.Falante = _tbFalante.Text ?? "NPC";
        Selecionado.Timbre = _cbTimbre.SelectedItem as string ?? "homem";
        Selecionado.SomId = _tbSom.Text ?? "";
        Selecionado.Linhas = (_tbLinhas.Text ?? "...").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Take(3).ToList();
        if (Selecionado.Linhas.Count == 0) Selecionado.Linhas = ["..."];
        Selecionado.RetratoAtlas = (int)(_nuAtlas.Value ?? 0);
        Selecionado.RetratoQuadro = (int)(_nuQuadro.Value ?? 0);
        Selecionado.DarItem = (int)(_nuDarItem.Value ?? 0);
        Selecionado.DarOuro = (int)(_nuDarOuro.Value ?? 0);
        Selecionado.AbrirLoja = (int)(_nuLoja.Value ?? 0);
        AtualizarListaEGrafo();
        MostrarStatus($"✔ Nó #{Selecionado.Id} atualizado.");
    }

    private static TextBlock Lbl(string t) => new() { Text = t, Foreground = Tema.Pincel("#A6ADC8"), FontSize = 11 };
    private static Button Btn(string t, string bg, string fg, Action click)
    {
        var b = new Button { Content = t, Background = Tema.Pincel(bg), Foreground = Tema.Pincel(fg), Padding = new Thickness(10, 4), CornerRadius = new CornerRadius(4), FontWeight = FontWeight.SemiBold };
        b.Click += (_, _) => click();
        return b;
    }
}
