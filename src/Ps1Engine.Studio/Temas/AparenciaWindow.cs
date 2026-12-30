using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Ps1Engine.Studio.Temas;

/// <summary>
/// A janela 🎨 Aparência, igual no PS1 e no PS2: um cartão para cada tema, desenhado com as cores dele. Clicar já aplica
/// em todas as janelas abertas e fica guardado no config.json.
/// </summary>
public sealed class AparenciaWindow : Window
{
    private readonly CheckBox _lateral;
    private readonly CheckBox _avisos;
    private readonly List<(TemaVisual Tema, Button Cartao)> _cartoes = [];
    private bool _carregando = true;

    public AparenciaWindow()
    {
        Title = "🎨 Aparência";
        Width = 880;
        Height = 660;
        MinWidth = 560;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Tema.Pincel(Tema.Fundo2);

        var grade = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (TemaVisual t in Tema.Todos)
        {
            Button cartao = CriarCartao(t);
            _cartoes.Add((t, cartao));
            grade.Children.Add(cartao);
        }

        _lateral = new CheckBox
        {
            Name = "AbasLateraisBox",
            Content = "Abas numa coluna à esquerda (como um índice), em vez de em cima",
            Foreground = Tema.Pincel(Tema.Texto),
            IsChecked = Tema.AbasLaterais,
        };
        _lateral.IsCheckedChanged += (_, _) => Guardar(Tema.Atual.Id);
        _avisos = new CheckBox
        {
            Name = "AvisosBox",
            Content = "Avisos flutuantes: mostrar um balão quando uma ação termina ou dá erro",
            Foreground = Tema.Pincel(Tema.Texto),
            IsChecked = Tema.AvisosFlutuantes,
        };
        _avisos.IsCheckedChanged += (_, _) => Guardar(Tema.Atual.Id);

        var pilha = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        pilha.Children.Add(new TextBlock { Text = "🎨 Escolha o visual", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel(Tema.Azul) });
        pilha.Children.Add(new TextBlock
        {
            Text = "Vale para as engines do PS1 e do PS2. Clique num cartão: a tela muda na hora. O jogo no disco não muda em nada.",
            Foreground = Tema.Pincel(Tema.Texto3),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        });
        pilha.Children.Add(grade);
        pilha.Children.Add(_lateral);
        pilha.Children.Add(_avisos);
        Content = new ScrollViewer { Content = pilha };
        Marcar();
        _carregando = false;
    }

    private Button CriarCartao(TemaVisual t)
    {
        var fundo = t.Amostra(Tema.Fundo2);
        var barra = new Border { Background = t.Amostra(Tema.Fundo0), Height = 18, CornerRadius = new CornerRadius(t.Raio, t.Raio, 0, 0) };
        var cores = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (string papel in new[] { Tema.Azul, Tema.Verde, Tema.Vermelho, Tema.Amarelo, Tema.Roxo })
            cores.Children.Add(new Border { Width = 26, Height = 12, Background = t.Amostra(papel), CornerRadius = new CornerRadius(Math.Min(t.Raio, 4)) });
        var fonte = t.Fonte.Length > 0 ? new FontFamily(t.Fonte) : FontFamily.Default;
        var miolo = new StackPanel { Margin = new Thickness(10, 8), Spacing = 6 };
        miolo.Children.Add(new TextBlock { Text = t.Nome, FontWeight = FontWeight.Bold, FontSize = 14, Foreground = t.Amostra(Tema.Texto), FontFamily = fonte });
        miolo.Children.Add(new TextBlock { Text = t.Descricao, FontSize = 11, Foreground = t.Amostra(Tema.Texto3), TextWrapping = TextWrapping.Wrap, Height = 44, FontFamily = fonte });
        miolo.Children.Add(cores);
        miolo.Children.Add(new Border
        {
            Background = t.Amostra(Tema.Azul),
            CornerRadius = new CornerRadius(t.Raio),
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 4),
            Child = new TextBlock { Text = "▶ Botão", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = t.Amostra(Tema.Fundo0), FontFamily = fonte },
        });
        var corpo = new DockPanel();
        DockPanel.SetDock(barra, Dock.Top);
        corpo.Children.Add(barra);
        corpo.Children.Add(miolo);
        var b = new Button
        {
            Name = "Tema_" + t.Id,
            Width = 268,
            Height = 170,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(0),
            Background = fundo,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(t.Raio),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = corpo,
        };
        b.Click += (_, _) =>
        {
            // o tema que vem com abas de lado já marca a caixa; o usuário ainda pode desmarcar
            _carregando = true;
            _lateral.IsChecked = t.AbasLaterais;
            _carregando = false;
            Guardar(t.Id);
        };
        return b;
    }

    private void Guardar(string id)
    {
        if (_carregando) return;
        Tema.Escolher(id, _lateral.IsChecked == true, _avisos.IsChecked == true);
        Marcar();
    }

    /// <summary>O cartão do tema em uso ganha a borda de destaque.</summary>
    private void Marcar()
    {
        foreach (var (t, cartao) in _cartoes)
            cartao.BorderBrush = t == Tema.Atual ? Tema.Pincel(Tema.Azul) : Tema.Pincel(Tema.Sup0);
    }
}
