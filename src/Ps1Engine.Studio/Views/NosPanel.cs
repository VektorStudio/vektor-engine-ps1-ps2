using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A tela do editor de scripts por nós (item 52c), a mesma nas duas janelas (cada uma com o seu alvo): a paleta e os
/// valores do nó à esquerda, o grafo no meio (<see cref="NosGrafoControl"/>) e o texto gerado à direita, com o aviso de
/// texto mudado à mão e o "Gerar e gravar". Montada pelo código; os controles têm nome (x:Name) para os testes.
/// </summary>
public sealed class NosPanel : UserControl
{
    private static IBrush B(string c) => Tema.Pincel(c);

    public NosGrafoControl Grafo { get; } = new() { Name = "NosGrafo" };

    /// <summary>Acima de tudo (ex.: no PS1, a escolha entre os eventos e a IA de cada personagem).</summary>
    public ContentControl Topo { get; } = new() { Name = "NosTopo" };

    public NosPanel()
    {
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("250, *, 380"), RowDefinitions = new RowDefinitions("Auto, *"), Margin = new Thickness(6) };
        Grid.SetColumnSpan(Topo, 3);
        root.Children.Add(Topo);

        // esquerda: a paleta e o nó escolhido
        var esq = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 6, 0) };
        esq.Children.Add(new TextBlock { Text = "Nós (o que a linguagem já tem)", FontWeight = FontWeight.Bold, Foreground = B("#CDD6F4") });
        var paleta = new ListBox { Name = "NosPaleta", Height = 260, FontSize = 11 };
        paleta.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(NosViewModel.Tipos)));
        paleta.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(NosViewModel.TipoEscolhido)) { Mode = BindingMode.TwoWay });
        paleta.ItemTemplate = new FuncDataTemplate<TipoNo>((t, _) => new TextBlock
        {
            Text = t == null ? "" : (t.Categoria switch { CategoriaNo.Evento => "▶ ", CategoriaNo.Condicao => "◆ ", CategoriaNo.Variavel => "■ ", _ => "• " }) + t.Rotulo,
        });
        esq.Children.Add(paleta);
        var add = new Button { Name = "NosAdicionar", Content = "➕ Pôr o nó" };
        ToolTip.SetTip(add, "Com um nó escolhido, o novo entra na saída \"depois\" dele");
        add.Bind(Button.CommandProperty, new Binding(nameof(NosViewModel.AdicionarCommand)));
        var del = new Button { Name = "NosApagar", Content = "🗑 Apagar o nó" };
        del.Bind(Button.CommandProperty, new Binding(nameof(NosViewModel.ApagarCommand)));
        esq.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { add, del } });
        var titulo = new TextBlock { Name = "NosTitulo", FontWeight = FontWeight.Bold, Foreground = B("#F9E2AF"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        titulo.Bind(TextBlock.TextProperty, new Binding(nameof(NosViewModel.TituloNo)));
        esq.Children.Add(titulo);
        var campos = new ItemsControl { Name = "NosCampos" };
        campos.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(NosViewModel.Campos)));
        campos.ItemTemplate = new FuncDataTemplate<CampoNoViewModel>((c, _) =>
        {
            var sp = new StackPanel { Spacing = 1, Margin = new Thickness(0, 2) };
            sp.Children.Add(new TextBlock { Text = c?.Rotulo ?? "", FontSize = 11, Foreground = B("#A6ADC8") });
            if (c?.EhEscolha == true)
            {
                var cb = new ComboBox { ItemsSource = c.Opcoes, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 11 };
                cb.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(CampoNoViewModel.Valor)) { Mode = BindingMode.TwoWay });
                sp.Children.Add(cb);
            }
            else
            {
                var tb = new TextBox { FontSize = 11 };
                if (c?.VariasLinhas == true)
                {
                    // o texto livre (DT-210): várias linhas, na letra do código
                    tb.AcceptsReturn = true;
                    tb.MinHeight = 90;
                    tb.FontFamily = Tema.FonteMono;
                    tb.TextWrapping = TextWrapping.NoWrap;
                }
                tb.Bind(TextBox.TextProperty, new Binding(nameof(CampoNoViewModel.Valor)) { Mode = BindingMode.TwoWay });
                sp.Children.Add(tb);
            }
            return sp;
        });
        esq.Children.Add(campos);
        esq.Children.Add(new TextBlock
        {
            Text = "Arraste de uma bolinha de saída até outro nó para ligar; solte no vazio para desligar. Arraste o fundo para andar; Delete apaga.",
            TextWrapping = TextWrapping.Wrap, FontSize = 10.5, Foreground = B("#7F849C"), Margin = new Thickness(0, 8, 0, 0),
        });
        var sv = new ScrollViewer { Content = esq };
        Grid.SetRow(sv, 1);
        root.Children.Add(sv);

        // meio: o grafo
        var borda = new Border { BorderBrush = B("#313244"), BorderThickness = new Thickness(1), Child = Grafo };
        Grid.SetRow(borda, 1);
        Grid.SetColumn(borda, 1);
        root.Children.Add(borda);

        // direita: o texto gerado
        var dir = new DockPanel { Margin = new Thickness(6, 0, 0, 0) };
        var gerar = new Button { Name = "NosGerar", Content = "⚙ Gerar, conferir e gravar", Background = B("#A6E3A1"), Foreground = B("#11111B") };
        gerar.Bind(Button.CommandProperty, new Binding(nameof(NosViewModel.GerarCommand)));
        var sobre = new CheckBox { Name = "NosSobrescrever", Content = "substituir o texto mudado à mão", FontSize = 11 };
        sobre.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(NosViewModel.Sobrescrever)) { Mode = BindingMode.TwoWay });
        var ler = new Button { Name = "NosLerTexto", Content = "📥 Ler o texto para os nós", Background = B("#89B4FA"), Foreground = B("#11111B") };
        ToolTip.SetTip(ler, "Troca o grafo pelo texto do arquivo: o que um nó escreve igual vira o nó; o resto vira um nó de texto livre, que volta igual");
        ler.Bind(Button.CommandProperty, new Binding(nameof(NosViewModel.LerTextoCommand)));
        ler.Bind(Visual.IsVisibleProperty, new Binding(nameof(NosViewModel.PodeLer)));
        var status = new TextBlock { Name = "NosStatus", TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = B("#A6ADC8") };
        status.Bind(TextBlock.TextProperty, new Binding(nameof(NosViewModel.Status)));
        var aviso = new TextBlock { Name = "NosAviso", TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = B("#FAB387") };
        aviso.Bind(TextBlock.TextProperty, new Binding(nameof(NosViewModel.Aviso)));
        var baixo = new StackPanel { Spacing = 4, Margin = new Thickness(0, 6, 0, 0), Children = { aviso, ler, sobre, gerar, status } };
        DockPanel.SetDock(baixo, Dock.Bottom);
        dir.Children.Add(baixo);
        var cab = new TextBlock { Text = "O texto gerado (a prévia; o arquivo só muda no ⚙)", FontWeight = FontWeight.Bold, Foreground = B("#CDD6F4") };
        DockPanel.SetDock(cab, Dock.Top);
        dir.Children.Add(cab);
        var texto = new TextBox { Name = "NosTexto", IsReadOnly = true, AcceptsReturn = true, FontFamily = Tema.FonteMono, FontSize = 11.5, TextWrapping = TextWrapping.NoWrap };
        texto.Bind(TextBox.TextProperty, new Binding(nameof(NosViewModel.Texto)));
        dir.Children.Add(texto);
        Grid.SetRow(dir, 1);
        Grid.SetColumn(dir, 2);
        root.Children.Add(dir);
        Content = root;
        DataContextChanged += (_, _) => Grafo.Vm = DataContext as NosViewModel;
    }
}
