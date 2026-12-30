using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Ps1Engine.Studio.Temas;

/// <summary>
/// DS7 P6 (28/11/2026): as peças dos painéis montados em C#, num lugar só e pelas classes do App.axaml (o botão
/// <c>acao</c>, o título <c>secao</c>, o texto <c>dica</c>). Antes, 4 painéis tinham o próprio "Botao", 2 o próprio
/// "Titulo"/"Bloco" e 2 o próprio "Cartao", cada um com o seu tamanho e o seu espaçamento.
/// </summary>
public static class Pecas
{
    public static Button Botao(string texto, Action acao, string? nome = null)
    {
        var b = new Button { Content = texto, Classes = { "acao" }, Margin = new Thickness(0, 0, 4, 4) };
        if (nome != null) b.Name = nome;
        b.Click += (_, _) => acao();
        return b;
    }

    public static TextBlock Titulo(string t) => new() { Text = t, Classes = { "secao" } };

    public static TextBlock Bloco(string t) => new() { Text = t, Classes = { "dica" } };

    /// <summary>Um cartão com o título (na cor dada; o azul do tema) e o conteúdo embaixo.</summary>
    public static Border Cartao(string titulo, string? cor, params Control[] itens)
    {
        var p = new StackPanel { Spacing = 6 };
        p.Children.Add(new TextBlock { Text = titulo, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel(cor ?? Tema.Azul) });
        foreach (Control c in itens) p.Children.Add(c);
        return new Border
        {
            Background = Tema.Pincel(Tema.Fundo1), BorderBrush = Tema.Pincel(Tema.Sup0), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Child = p,
        };
    }
}
