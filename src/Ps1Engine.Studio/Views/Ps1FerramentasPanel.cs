using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// FR3 (20/11/2026, docs/STUDIO_LACUNAS_PS1.md): a sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar do PS1. Um botão
/// para cada ferramenta do ps1cli que só existia no terminal (<see cref="Ps1FerramentasCli"/>): a prova do final, o
/// simulador, as regras clássicas, o alinhador, as animações, as paletas das salas, as texturas padrão e a tradução. O botão
/// roda o ps1cli de tools/bin com o projeto aberto e mostra a saída aqui, linha a linha.
/// </summary>
public sealed class Ps1FerramentasPanel : UserControl
{
    private readonly Func<string> _pasta;
    private readonly Func<string> _raiz;
    private readonly List<Button> _botoes = [];
    private readonly Button _parar = new() { Name = "FerrPararBotao", Content = "⏹ Parar", IsEnabled = false };
    private readonly TextBox _saida = new()
    {
        Name = "FerrSaidaText", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 260,
        FontFamily = Temas.Tema.FonteMono, FontSize = 11,
    };
    private readonly TextBlock _estado = new() { Name = "FerrEstadoText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private Action? _cancelar; // o Cancel da rodada atual (o CancellationTokenSource vive só dentro dela)

    /// <summary>A última mensagem (vai para o rodapé da janela).</summary>
    public event Action<string>? StatusMudou;

    /// <summary>Uma ferramenta que grava arquivos do projeto terminou (a janela relê o que mudou).</summary>
    public event Action<FerramentaCli>? ProjetoMudou;

    /// <summary>O último resultado (para os testes).</summary>
    public ResultadoFerramenta? Ultimo { get; private set; }

    public Ps1FerramentasPanel(Func<string> pasta, Func<string> raiz)
    {
        _pasta = pasta;
        _raiz = raiz;
        var lista = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (FerramentaCli f in Ps1FerramentasCli.Todas)
        {
            var b = new Button { Name = "Ferr_" + f.Id, Content = f.Rotulo, Margin = new Thickness(0, 0, 6, 6), Tag = f };
            ToolTip.SetTip(b, f.Dica + (f.Muda ? " Grava arquivos do projeto." : "") + (f.Demorada ? " Pode levar minutos." : ""));
            b.Click += async (_, _) => await RodarAsync(f);
            _botoes.Add(b);
            lista.Children.Add(b);
        }
        _parar.Click += (_, _) => _cancelar?.Invoke();
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(12),
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "🧰 Ferramentas do jogo", FontSize = 16, FontWeight = FontWeight.Bold },
                    new TextBlock
                    {
                        Text = "Cada botão roda a ferramenta do ps1cli no jogo aberto e mostra o que ela disse. As que gravam arquivos avisam; " +
                               "salve o que estiver aberto antes delas. Passe o mouse para ver o que cada uma faz.",
                        TextWrapping = TextWrapping.Wrap, FontSize = 12,
                    },
                    lista,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _parar, _estado } },
                    _saida,
                },
            },
        };
    }

    /// <summary>Roda uma ferramenta pelo id (o botão faz o mesmo).</summary>
    public Task<ResultadoFerramenta> RodarAsync(string id) =>
        RodarAsync(Ps1FerramentasCli.Achar(id) ?? throw new ArgumentException("ferramenta desconhecida: " + id, nameof(id)));

    private async Task<ResultadoFerramenta> RodarAsync(FerramentaCli f)
    {
        string pasta = _pasta();
        if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta))
        {
            Mostrar("✕ Abra um projeto de PS1 primeiro.");
            return Ultimo = new ResultadoFerramenta(2, "sem projeto aberto");
        }
        foreach (Button b in _botoes) b.IsEnabled = false;
        _parar.IsEnabled = true;
        _saida.Text = "> ps1cli " + string.Join(' ', Ps1FerramentasCli.Argumentos(f, pasta)) + "\n";
        Mostrar("… " + f.Rotulo + " rodando");
        using var cts = new CancellationTokenSource();
        _cancelar = cts.Cancel;
        ResultadoFerramenta r;
        try
        {
            r = await Ps1FerramentasCli.RodarAsync(_raiz(), f, pasta,
                l => Dispatcher.UIThread.Post(() => _saida.Text += l + "\n"), cts.Token);
        }
        finally
        {
            foreach (Button b in _botoes) b.IsEnabled = true;
            _parar.IsEnabled = false;
            _cancelar = null;
        }
        Dispatcher.UIThread.RunJobs();
        _saida.Text = "> ps1cli " + string.Join(' ', Ps1FerramentasCli.Argumentos(f, pasta)) + "\n" + r.Saida;
        Ultimo = r;
        Mostrar(r.Codigo switch
        {
            0 => $"✔ {f.Rotulo}: terminou sem problema.",
            -1 => $"⏹ {f.Rotulo}: parado.",
            127 => "✕ " + r.Saida,
            _ => $"✕ {f.Rotulo}: a ferramenta achou problema (código {r.Codigo}); veja a saída.",
        });
        if (f.Muda && r.Codigo is 0 or 1) ProjetoMudou?.Invoke(f);
        return r;
    }

    private void Mostrar(string s)
    {
        _estado.Text = s;
        StatusMudou?.Invoke(s);
    }
}
