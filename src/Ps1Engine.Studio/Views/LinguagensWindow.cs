using Avalonia;
using Avalonia.Controls;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// 🔤 A linguagem do código do jogo (CP6, 28/11/2026): as opções reais do console do projeto, cada uma com o relatório
/// (o compilador achado, a prova do g++ para o C++); a que não está disponível aparece apagada e não se escolhe.
/// </summary>
public sealed class LinguagensWindow : Window
{
    public List<RadioButton> Opcoes { get; } = [];
    public TextBlock Status { get; } = new() { FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    public LinguagensWindow(string repo, string projeto, bool ps2, IReadOnlyList<LinguagemDoConsole>? lista = null, bool modoLite = false)
    {
        Title = $"🔤 A linguagem do código do jogo ({(ps2 ? "PS2" : "PS1")})";
        Width = 720;
        Height = 520;
        Background = Tema.Pincel(Tema.Fundo2);
        var s = new StackPanel { Spacing = 6, Margin = new Thickness(12) };
        s.Children.Add(new TextBlock
        {
            Text = "O código do jogo fica na pasta codigo/ e passa pelo compilador e pelo gate antes de entrar (CP7). A linguagem vale para o código novo.",
            FontSize = 12, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        string atual = LinguagensDoConsole.Escolhida(projeto);
        foreach (LinguagemDoConsole l in lista ?? LinguagensDoConsole.Conferir(repo, ps2))
        {
            var rb = new RadioButton { GroupName = "linguagem", Content = l.Nome, IsEnabled = l.Disponivel, IsChecked = l.Chave == atual, Tag = l };
            ToolTip.SetTip(rb, l.Detalhe);
            rb.IsCheckedChanged += (_, _) =>
            {
                if (rb.IsChecked != true) return;
                LinguagensDoConsole.Escolher(projeto, l);
                Status.Text = $"✔ {l.Nome} escolhida (codigo/{LinguagensDoConsole.ArquivoEscolha}).";
            };
            Opcoes.Add(rb);
            s.Children.Add(rb);
            s.Children.Add(new TextBlock { Text = "    " + l.Detalhe, FontSize = 11, Foreground = Tema.Pincel(l.Disponivel ? Tema.Texto3 : Tema.Vermelho), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }
        s.Children.Add(Status);
        var conferir = new Button { Content = "✔ Conferir o código do jogo (CP7)", Margin = new Thickness(0, 10, 0, 0) };
        conferir.Click += async (_, _) =>
        {
            conferir.IsEnabled = false;
            Relatorio.Children.Clear();
            RelatorioDeCodigo r = await Task.Run(() => ConferenciaDeCodigo.Conferir(repo, projeto, ps2));
            MostrarRelatorio(projeto, r);
            conferir.IsEnabled = true;
        };
        s.Children.Add(conferir);
        s.Children.Add(Relatorio);

        // CP8: gerar pela IA local (o Qwen2.5-Coder); o resultado só grava depois de passar na conferência
        s.Children.Add(new TextBlock { Text = "🤖 Gerar com IA (local)", FontSize = 14, FontWeight = Avalonia.Media.FontWeight.Bold, Margin = new Thickness(0, 14, 0, 0), Foreground = Tema.Pincel(Tema.Texto) });
        var linha = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        linha.Children.Add(Alvo);
        linha.Children.Add(NomeArquivo);
        s.Children.Add(PedidoIa);
        s.Children.Add(linha);
        var gerar = new Button { Content = "🤖 Gerar e conferir" };
        var gravar = new Button { Content = "💾 Gravar no codigo/", IsEnabled = false };
        var botoes = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        botoes.Children.Add(gerar);
        botoes.Children.Add(gravar);
        s.Children.Add(botoes);
        s.Children.Add(ResultadoIa);
        CodigoGerado? ultimo = null;
        gerar.Click += async (_, _) =>
        {
            Ps1Engine.Core.Producao.IaFerramentas iaTools = MainWindow.IaTools();
            Ps1Engine.Core.Producao.IaModuloDisponibilidade mod = Ps1Engine.Core.Producao.IaModulosStatus.Obter(iaTools, Ps1Engine.Core.Producao.IaModuloRecurso.Codigo);
            if (!mod.Pronto)
            {
                ResultadoIa.Text = $"✖ Módulo de geração de código por IA incompleto: {string.Join("; ", mod.Faltando)}.\nAbra Ferramentas → Módulos e modelos de IA...";
                return;
            }
            gerar.IsEnabled = gravar.IsEnabled = false;
            ResultadoIa.Text = "⏳ ...";
            var ia = new CodigoIa(repo, new Ps1Engine.Core.Ps2.Ps2ScriptIa(repo, iaTools, new Ps1Engine.Core.Producao.IaExecutorProcesso()));
            string alvo = CodigoIa.Alvos[Math.Max(0, Alvo.SelectedIndex)];
            ultimo = await ia.Gerar(projeto, alvo, ps2, NomeArquivo.Text ?? "gerado", PedidoIa.Text ?? "",
                m => Avalonia.Threading.Dispatcher.UIThread.Post(() => ResultadoIa.Text = m));
            ResultadoIa.Text = (ultimo.Ok ? "✔ passou na conferência:\n" : "✖ não passou: " + string.Join("; ", ultimo.Log.TakeLast(2)) + "\n") + ultimo.Texto;
            if (ultimo.Relatorio != null) MostrarRelatorio(projeto, ultimo.Relatorio);
            gravar.IsEnabled = ultimo.Ok;
            gerar.IsEnabled = true;
        };
        gravar.Click += (_, _) =>
        {
            if (ultimo is not { Ok: true }) return;
            CodigoIa.Gravar(projeto, ultimo, new Ps1Engine.Core.Ps2.Ps2ScriptIa(repo, MainWindow.IaTools(), new Ps1Engine.Core.Producao.IaExecutorProcesso()).NomeModelo);
            Status.Text = $"✔ codigo/{ultimo.Arquivo} gravado, com a origem (a IA local) no codigo/origem.json.";
            gravar.IsEnabled = false;
        };
        Content = new ScrollViewer { Content = s };
    }

    public ComboBox Alvo { get; } = new() { ItemsSource = new[] { "C", "Roteiro (eventos)", "IA de inimigo" }, SelectedIndex = 0, MinWidth = 180 };
    public TextBox NomeArquivo { get; } = new() { Text = "gerado", Width = 160, Watermark = "o nome do arquivo" };
    public TextBox PedidoIa { get; } = new() { AcceptsReturn = true, Height = 60, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Watermark = "Ex.: ao pegar o item 3, dobre o dano que o jogador leva por 10 segundos" };
    public TextBox ResultadoIa { get; } = new() { AcceptsReturn = true, IsReadOnly = true, Height = 180, FontFamily = Tema.FonteMono, FontSize = 11 };

    public StackPanel Relatorio { get; } = new() { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };

    /// <summary>O relatório: cada erro é um botão que abre o arquivo na linha; depois os avisos, os ganchos e a RAM.</summary>
    public void MostrarRelatorio(string projeto, RelatorioDeCodigo r)
    {
        Relatorio.Children.Clear();
        Relatorio.Children.Add(new TextBlock { Text = r.Ok ? "✔ O código passou no compilador." : $"✖ {r.Erros.Count} erro(s): clique para abrir na linha.", FontSize = 13, Foreground = Tema.Pincel(r.Ok ? Tema.Verde : Tema.Vermelho) });
        foreach (ErroDeCodigo e in r.Erros)
        {
            var b = new Button { Content = e.ToString(), FontSize = 11, Background = Avalonia.Media.Brushes.Transparent, Foreground = Tema.Pincel(Tema.Vermelho) };
            b.Click += (_, _) => AbrirNaLinha(Path.Combine(projeto, e.Arquivo), e.Linha);
            Relatorio.Children.Add(b);
        }
        foreach (string a in r.Avisos) Relatorio.Children.Add(new TextBlock { Text = "⚠ " + a, FontSize = 11, Foreground = Tema.Pincel(Tema.Amarelo), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        Relatorio.Children.Add(new TextBlock { Text = $"Ganchos usados: {(r.GanchosUsados.Count > 0 ? string.Join(", ", r.GanchosUsados) : "nenhum")}", FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3) });
        Relatorio.Children.Add(new TextBlock { Text = $"RAM: .text {r.Texto}, .data {r.Dados}, .bss {r.Bss} bytes; {r.Orcamento}. O custo de CPU sai no gate da área.", FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
    }

    /// <summary>Abre o arquivo na linha pelo VS Code (code -g arquivo:linha); sem ele, pelo programa do sistema.</summary>
    private static void AbrirNaLinha(string arquivo, int linha)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("code", ["-g", $"{arquivo}:{Math.Max(1, linha)}"]) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(arquivo);
        }
    }
}
