using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Ps1Engine.Core.Producao;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// 🤖 Criação autônoma (AG4, 28/11/2026): a ideia, a plataforma, o escopo, a autonomia e o orçamento de gerações; o
/// botão chama o Claude Code sem janela (<see cref="CriacaoAutonoma"/>) e o painel mostra as tarefas e o progresso do
/// <c>PROJECT_STATE.json</c> do projeto (só pelas tarefas, AG2), com o fim do <c>DEVELOPMENT_LOG.md</c> como prévia.
/// </summary>
public sealed class CriacaoAutonomaWindow : Window
{
    private readonly string _projeto;
    private readonly CriacaoAutonoma _criacao;
    public TextBox Ideia { get; } = new() { AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Height = 90, Watermark = "Ex.: um farol numa ilha; achar a chave e acender a luz antes da maré" };
    public ComboBox Plataforma { get; } = new() { ItemsSource = PedidoCriacao.Plataformas, SelectedIndex = 0, MinWidth = 160 };
    public ComboBox Escopo { get; } = new() { ItemsSource = PedidoCriacao.Escopos, SelectedIndex = 0, MinWidth = 320 };
    public ComboBox Autonomia { get; } = new() { ItemsSource = PedidoCriacao.Autonomias, SelectedIndex = 0, MinWidth = 160 };
    public NumericUpDown Orcamento { get; } = new() { Minimum = 0, Maximum = 500, Value = 20, Increment = 1, FormatString = "0", MinWidth = 120 };
    public Button Rodar { get; } = new() { Content = "▶ Planejar", Margin = new Thickness(0, 8, 0, 0) };
    public ProgressBar Progresso { get; } = new() { Minimum = 0, Maximum = 1, Height = 14 };
    public ListBox Tarefas { get; } = new() { Height = 220 };
    public TextBlock Previa { get; } = new() { FontFamily = Tema.FonteMono, FontSize = 11, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    public TextBlock Status { get; } = new() { FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public CriacaoAutonomaWindow(string repositorio, string projeto, CriacaoAutonoma? criacao = null)
    {
        _projeto = projeto;
        _criacao = criacao ?? new CriacaoAutonoma(repositorio);
        Title = "🤖 Criação autônoma";
        Width = 760;
        Height = 820;
        Background = Tema.Pincel(Tema.Fundo2);
        Autonomia.SelectionChanged += (_, _) => Rodar.Content = Autonomia.SelectedIndex == 0 ? "▶ Planejar" : "▶ Seguir as tarefas";
        Rodar.Click += async (_, _) => await RodarAsync();

        var form = new StackPanel { Spacing = 6, Margin = new Thickness(12) };
        form.Children.Add(Rotulo($"O jogo: {projeto}. O Claude Code roda sem janela na sua conta ({_criacao.ClaudeExe ?? "não achado: ponha o caminho em CLAUDE_EXE"})."));
        form.Children.Add(Rotulo("A ideia"));
        form.Children.Add(Ideia);
        form.Children.Add(Linha(("Plataforma", Plataforma), ("Autonomia", Autonomia), ("Gerações de IA", Orcamento)));
        form.Children.Add(Linha(("Escopo", Escopo)));
        form.Children.Add(Rodar);
        form.Children.Add(Status);
        form.Children.Add(Rotulo("O progresso (as tarefas do PROJECT_STATE.json)"));
        form.Children.Add(Progresso);
        form.Children.Add(Tarefas);
        form.Children.Add(Rotulo("A prévia (o fim do DEVELOPMENT_LOG.md)"));
        form.Children.Add(Previa);
        Content = new ScrollViewer { Content = form };
        Atualizar();
    }

    public PedidoCriacao Pedido() => new(Ideia.Text ?? "", (string)Plataforma.SelectedItem!, (string)Escopo.SelectedItem!,
        (string)Autonomia.SelectedItem!, (int)(Orcamento.Value ?? 0));

    /// <summary>Planeja ou segue as tarefas fora da linha da tela e atualiza o painel no fim.</summary>
    public async Task RodarAsync()
    {
        PedidoCriacao p = Pedido();
        var erros = p.Validar();
        if (erros.Count > 0)
        {
            Status.Text = "✖ " + string.Join("; ", erros);
            return;
        }
        Rodar.IsEnabled = false;
        Status.Text = p.Autonomia == "planejamento" ? "⏳ O Claude Code está planejando..." : "⏳ O Claude Code está fazendo as tarefas...";
        try
        {
            string msg = await Task.Run(() => p.Autonomia == "planejamento"
                ? $"✔ {_criacao.Planejar(p, _projeto).Tarefas.Count} tarefas planejadas."
                : $"✔ {_criacao.Seguir(p, _projeto)} tarefa(s) feitas agora.");
            Status.Text = msg;
        }
        catch (Exception x) when (x is InvalidOperationException or InvalidDataException or ArgumentException or IOException)
        {
            Status.Text = "✖ " + x.Message;
        }
        finally
        {
            Rodar.IsEnabled = true;
            Dispatcher.UIThread.Post(Atualizar);
        }
    }

    /// <summary>Relê o estado do projeto: a barra, a lista das tarefas e o fim do registro.</summary>
    public void Atualizar()
    {
        EstadoDoProjeto e = EstadoDoProjeto.Carregar(_projeto, out string deOnde);
        Progresso.Value = e.Progresso;
        string Marca(string s) => s switch { TarefaDoProjeto.Feita => "✔", TarefaDoProjeto.Andando => "⏳", TarefaDoProjeto.Falhou => "✖", _ => "·" };
        Tarefas.ItemsSource = e.Tarefas.Select(t => $"{Marca(t.Estado)} {t.Id}: {t.Titulo}" + (t.Depende.Count > 0 ? $" (depois de {string.Join(", ", t.Depende)})" : "")).ToList();
        string log = Path.Combine(_projeto, EstadoDoProjeto.Log);
        Previa.Text = File.Exists(log) ? string.Join("\n", File.ReadLines(log).TakeLast(12)) : $"(sem registro ainda; o estado: {deOnde})";
    }

    private static TextBlock Rotulo(string t) => new() { Text = t, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private static StackPanel Linha(params (string Rotulo, Control C)[] itens)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        foreach (var (r, c) in itens)
        {
            var col = new StackPanel { Spacing = 2 };
            col.Children.Add(Rotulo(r));
            col.Children.Add(c);
            s.Children.Add(col);
        }
        return s;
    }
}
