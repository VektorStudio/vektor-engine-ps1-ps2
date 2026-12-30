using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;

namespace Ps1Engine.Studio.Temas;

/// <summary>
/// O que toda janela principal do Studio ganha, no PS1 e no PS2 (07/11/2026): o aviso flutuante quando uma ação termina
/// (antes o resultado só mudava um texto pequeno no rodapé e parecia que o clique não tinha feito nada), a busca de
/// funções (Ctrl+K) e as abas de lado, quando o tema pede.
/// </summary>
public static class JanelaViva
{
    /// <summary>
    /// Liga os recursos numa janela; <paramref name="abas"/> é o controle de abas principal dela. Com
    /// <paramref name="etapasDeLado"/> as abas principais (as 7 etapas da janela do PS1, DSU8) ficam sempre na coluna da
    /// esquerda, qualquer que seja o tema.
    /// </summary>
    public static void Ligar(Window janela, TabControl abas, bool etapasDeLado = false)
    {
        void AplicarAbas()
        {
            bool deLado = etapasDeLado || Tema.AbasLaterais;
            abas.TabStripPlacement = deLado ? Dock.Left : Dock.Top;
            abas.Classes.Set("lateral", deLado);
        }
        AplicarAbas();
        Action reagir = AplicarAbas;
        Tema.Mudou += reagir;
        janela.Closed += (_, _) => Tema.Mudou -= reagir;
        janela.KeyDown += (_, e) =>
        {
            if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control)
            {
                AbrirBusca(janela);
                e.Handled = true;
            }
        };
    }

    /// <summary>Abre a janela 🎨 Aparência presa à janela dada.</summary>
    public static void AbrirAparencia(Window dona) => new AparenciaWindow().Show(dona);

    // ------------------------------------------------------------------ o aviso flutuante

    private const int MaximoLetras = 180;

    /// <summary>O texto do aviso: nada para mensagem vazia; longa é cortada (a inteira continua no rodapé).</summary>
    public static string? TextoDoAviso(string? mensagem)
    {
        if (string.IsNullOrWhiteSpace(mensagem)) return null;
        string t = mensagem.Trim().ReplaceLineEndings(" ");
        return t.Length <= MaximoLetras ? t : t[..MaximoLetras] + "…";
    }

    /// <summary>A cor do aviso pelo começo da mensagem, como o Studio já escreve: ✖ erro, ⚠ atenção, ✔ certo.</summary>
    public static string CorDoAviso(string mensagem) =>
        mensagem.StartsWith('✖') || mensagem.StartsWith('❌') ? Tema.Vermelho
        : mensagem.StartsWith('⚠') ? Tema.Amarelo
        : mensagem.StartsWith('✔') || mensagem.StartsWith('✅') ? Tema.Verde
        : Tema.Azul;

    /// <summary>
    /// Mostra o balão no canto de cima da janela, logo abaixo da barra de botões (antes cobria o ▶ Jogar). O aviso some
    /// sozinho em 3,5 s; o de erro (✖) fica até ser fechado no ✕ (DSU3, 17/11: antes sumia em 7 s, antes de dar para ler)
    /// e, quando a janela passa <paramref name="verRegistro"/>, ganha o botão que abre o registro inteiro.
    /// </summary>
    public static void Avisar(Window janela, string? mensagem, Action? verRegistro = null)
    {
        if (!Tema.AvisosFlutuantes || TextoDoAviso(mensagem) is not { } texto) return;
        if (OverlayLayer.GetOverlayLayer(janela) is not { } camada) return;
        string cor = CorDoAviso(texto);
        bool erro = cor == Tema.Vermelho;
        var conteudo = new StackPanel { Spacing = 8 };
        var linha = new DockPanel();
        var balao = new Border
        {
            Name = "AvisoFlutuante",
            Background = Tema.Pincel(Tema.Fundo1),
            BorderBrush = Tema.Pincel(cor),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(Math.Max(Tema.Atual.Raio, 4)),
            Padding = new Thickness(14, 10),
            MaxWidth = 460,
            Opacity = 0,
            IsHitTestVisible = erro,
            Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) }],
            Child = conteudo,
        };
        void Fechar()
        {
            balao.Opacity = 0;
            DispatcherTimer.RunOnce(() => camada.Children.Remove(balao), TimeSpan.FromMilliseconds(220));
        }
        if (erro)
        {
            var x = new Button { Name = "AvisoFechar", Content = "✕", Padding = new Thickness(6, 0), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            ToolTip.SetTip(x, "Fechar o aviso");
            x.Click += (_, _) => Fechar();
            DockPanel.SetDock(x, Dock.Right);
            linha.Children.Add(x);
        }
        linha.Children.Add(new TextBlock { Text = texto, Foreground = Tema.Pincel(Tema.Texto), FontSize = 13, TextWrapping = TextWrapping.Wrap });
        conteudo.Children.Add(linha);
        if (erro && verRegistro != null)
        {
            var ver = new Button { Name = "AvisoVerRegistro", Content = "📋 Ver o registro inteiro", Padding = new Thickness(10, 4) };
            ver.Click += (_, _) =>
            {
                verRegistro();
                Fechar();
            };
            conteudo.Children.Add(ver);
        }
        // um aviso por vez: o novo toma o lugar do anterior
        foreach (Control velho in camada.Children.OfType<Border>().Where(b => b.Name == "AvisoFlutuante").ToList())
            camada.Children.Remove(velho);
        camada.Children.Add(balao);
        balao.Measure(Size.Infinity);
        Canvas.SetLeft(balao, Math.Max(8, janela.Bounds.Width - balao.DesiredSize.Width - 20));
        Canvas.SetTop(balao, 96);
        Dispatcher.UIThread.Post(() => balao.Opacity = 1, DispatcherPriority.Background);
        if (!erro) DispatcherTimer.RunOnce(Fechar, TimeSpan.FromMilliseconds(3500));
    }

    // ------------------------------------------------------------------ a busca (Ctrl+K)

    /// <summary>Um lugar que a busca acha: uma aba ou um botão, com o caminho de abas até ele.</summary>
    public sealed record ItemDeBusca(string Texto, string Caminho, Control Alvo);

    /// <summary>Todas as abas e botões da janela, inclusive os de abas que nunca foram abertas.</summary>
    public static List<ItemDeBusca> Indexar(Control raiz)
    {
        var itens = new List<ItemDeBusca>();
        void Andar(ILogical no, string caminho)
        {
            string aqui = caminho;
            if (no is TabItem aba && aba.Header is string h)
            {
                itens.Add(new ItemDeBusca(h, caminho, aba));
                aqui = caminho.Length == 0 ? h : caminho + " › " + h;
            }
            else if (no is Button b && TextoDe(b) is { } t)
            {
                itens.Add(new ItemDeBusca(t, caminho, b));
            }
            // o conteúdo de uma aba fechada ainda não é filho lógico dela: desce pelo Content
            if (no is ContentControl { Content: ILogical c } && !no.LogicalChildren.Contains(c)) Andar(c, aqui);
            foreach (ILogical f in no.LogicalChildren) Andar(f, aqui);
        }
        Andar(raiz, "");
        return itens;
    }

    private static string? TextoDe(Button b) => b.Content is string s && s.Length > 1 ? s : null;

    /// <summary>Filtra sem ligar para maiúsculas e acentos; todas as palavras têm de aparecer; aba vem antes de botão.</summary>
    public static List<ItemDeBusca> Filtrar(IEnumerable<ItemDeBusca> itens, string consulta)
    {
        string[] palavras = SemAcento(consulta).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return itens.Where(i =>
            {
                string alvo = SemAcento(i.Texto + " " + i.Caminho);
                return palavras.All(alvo.Contains);
            })
            .OrderBy(i => i.Alvo is TabItem ? 0 : 1).ThenBy(i => i.Texto.Length).ToList();
    }

    private static string SemAcento(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in s.Normalize(System.Text.NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    /// <summary>Abre as abas até o alvo e destaca: é o que a busca faz ao escolher um resultado.</summary>
    public static void IrPara(Control alvo)
    {
        ILogical? no = alvo;
        var abas = new List<TabItem>();
        while (no != null)
        {
            if (no is TabItem t) abas.Insert(0, t);
            no = no.LogicalParent;
        }
        foreach (TabItem t in abas)
        {
            if (t.Parent is TabControl tc) tc.SelectedItem = t;
        }
        Dispatcher.UIThread.Post(() =>
        {
            foreach (TabItem t in abas)
            {
                if (t.Parent is TabControl tc && !ReferenceEquals(tc.SelectedItem, t)) tc.SelectedItem = t;
            }
            alvo.BringIntoView();
            alvo.Focus();
        }, DispatcherPriority.Background);
    }

    public static void AbrirBusca(Window dona)
    {
        List<ItemDeBusca> todos = Indexar(dona);
        var caixa = new TextBox { Watermark = "O que você quer fazer? (ex.: música, disco, textura...)", FontSize = 15, Name = "BuscaBox" };
        var lista = new ListBox { Height = 400, Name = "BuscaLista" };
        var w = new Window
        {
            Title = "🔎 Buscar função",
            Width = 640,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Tema.Pincel(Tema.Fundo2),
        };
        List<ItemDeBusca> achados = [];
        void Atualizar()
        {
            achados = Filtrar(todos, caixa.Text ?? "").Take(60).ToList();
            lista.ItemsSource = achados.Select(i => (i.Alvo is TabItem ? "📑 " : "🔘 ") + i.Texto + (i.Caminho.Length > 0 ? "   —   " + i.Caminho : "")).ToList();
            if (achados.Count > 0) lista.SelectedIndex = 0;
        }
        void Ir()
        {
            if (lista.SelectedIndex < 0 || lista.SelectedIndex >= achados.Count) return;
            Control alvo = achados[lista.SelectedIndex].Alvo;
            w.Close();
            IrPara(alvo);
        }
        caixa.TextChanged += (_, _) => Atualizar();
        caixa.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && lista.SelectedIndex < achados.Count - 1) lista.SelectedIndex++;
            else if (e.Key == Key.Up && lista.SelectedIndex > 0) lista.SelectedIndex--;
            else if (e.Key == Key.Enter) Ir();
            else if (e.Key == Key.Escape) w.Close();
            else return;
            e.Handled = true;
        };
        lista.DoubleTapped += (_, _) => Ir();
        var pilha = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(caixa, Dock.Top);
        pilha.Children.Add(caixa);
        lista.Margin = new Thickness(0, 8, 0, 0);
        pilha.Children.Add(lista);
        w.Content = pilha;
        Atualizar();
        w.Opened += (_, _) => caixa.Focus();
        w.Show(dona);
    }
}
