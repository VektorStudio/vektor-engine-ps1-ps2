using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Central de manuais em PDF para o Studio PS1 (Alpha e Lite), resolvendo tanto docs/ps2/manuais do workspace
/// quanto docs/manuais empacotado dentro de VektorEngineLite/PS1.
/// </summary>
public sealed class Ps1ManuaisWindow : Window
{
    private readonly string _raiz;
    private readonly StackPanel _lista = new() { Spacing = 8 };
    private readonly TextBlock _status = new() { Foreground = Brush("#A6ADC8"), FontSize = 12, TextWrapping = TextWrapping.Wrap };

    public Ps1ManuaisWindow(string? raiz = null)
    {
        _raiz = raiz ?? AtualizarEngine.LiteHomePs1() ?? ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory();
        Title = "📖 Manuais da Vektor Engine (PS1)";
        Width = 760;
        Height = 560;
        MinWidth = 580;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("#11111B");

        var root = new DockPanel { Margin = new Thickness(16) };

        var topo = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 12) };
        topo.Children.Add(new TextBlock
        {
            Text = "Manuais oficiais em PDF — PlayStation 1",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush("#CDD6F4"),
        });
        topo.Children.Add(new TextBlock
        {
            Text = "Clique em Abrir PDF para abrir no leitor padrão do sistema (inclui guias de Hardware, Uso e Manual Principal em HD).",
            FontSize = 12,
            Foreground = Brush("#A6ADC8"),
            TextWrapping = TextWrapping.Wrap,
        });
        DockPanel.SetDock(topo, Dock.Top);
        root.Children.Add(topo);

        var rodape = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var btnPasta = Botao("📂 Abrir pasta dos manuais", "#313244");
        btnPasta.Click += (_, _) => AbrirPasta();
        DockPanel.SetDock(btnPasta, Dock.Left);
        rodape.Children.Add(btnPasta);
        var btnFechar = Botao("Fechar", "#45475A");
        btnFechar.Click += (_, _) => Close();
        DockPanel.SetDock(btnFechar, Dock.Right);
        rodape.Children.Add(btnFechar);
        _status.Margin = new Thickness(12, 0, 12, 0);
        _status.VerticalAlignment = VerticalAlignment.Center;
        rodape.Children.Add(_status);
        DockPanel.SetDock(rodape, Dock.Bottom);
        root.Children.Add(rodape);

        root.Children.Add(new ScrollViewer { Content = _lista });
        Content = root;
        CarregarManuais();
    }

    private void CarregarManuais()
    {
        _lista.Children.Clear();
        IReadOnlyList<string> todos = Ps2Manuais.Listar(_raiz);
        var selecionados = todos
            .Where(p => !Path.GetFileName(p).Contains("_PS2.pdf", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (selecionados.Count == 0) selecionados = [.. todos];

        if (selecionados.Count == 0)
        {
            _lista.Children.Add(new TextBlock
            {
                Text = "Nenhum manual PDF encontrado em docs/ps2/manuais ou docs/manuais.",
                Foreground = Brush("#F38BA8"),
                TextWrapping = TextWrapping.Wrap,
            });
            _status.Text = "0 manuais encontrados.";
            return;
        }

        foreach (string pdf in selecionados)
        {
            string nome = Ps2Manuais.Titulo(pdf);
            long bytes = File.Exists(pdf) ? new FileInfo(pdf).Length : 0;
            double mib = bytes / (1024.0 * 1024.0);
            string desc = DescreverManual(Path.GetFileName(pdf));

            var card = new Border
            {
                Background = Brush("#181825"),
                BorderBrush = Brush("#313244"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*, Auto") };
            var info = new StackPanel { Spacing = 3 };
            info.Children.Add(new TextBlock { Text = nome, FontWeight = FontWeight.SemiBold, FontSize = 14, Foreground = Brush("#89B4FA") });
            info.Children.Add(new TextBlock
            {
                Text = string.Create(CultureInfo.InvariantCulture, $"{desc} · {mib:F2} MiB"),
                FontSize = 12,
                Foreground = Brush("#A6ADC8"),
                TextWrapping = TextWrapping.Wrap,
            });
            grid.Children.Add(info);

            var btnAbrir = Botao("📖 Abrir PDF", "#1E3A5F");
            btnAbrir.VerticalAlignment = VerticalAlignment.Center;
            btnAbrir.Click += (_, _) => AbrirPdf(pdf);
            Grid.SetColumn(btnAbrir, 1);
            grid.Children.Add(btnAbrir);

            card.Child = grid;
            _lista.Children.Add(card);
        }

        _status.Text = $"{selecionados.Count} manual(is) disponíveis.";
    }

    private static string DescreverManual(string fileName) => fileName.ToUpperInvariant() switch
    {
        "MANUAL_HARDWARE_PS1.PDF" => "Arquitetura R3000A, GTE Q12, VRAM 1 MB, SPU, CD 2x e Laboratórios F7–F10",
        "MANUAL_USO_PS1.PDF" => "Esteira completa de criação no PS1 Studio, atalhos, IAs e masterização ISO",
        "MANUAL_PRINCIPAL_PS1_E_PS2.PDF" => "Visão unificada PS1 & PS2, comparativo de hardware e Apêndices 2D/TIM2",
        _ => "Manual técnico da Vektor Engine",
    };

    private void AbrirPdf(string pdf)
    {
        try
        {
            Process.Start(Ps2Manuais.ComoAbrir(pdf));
            _status.Text = $"📖 Aberto: {Path.GetFileName(pdf)}";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _status.Text = $"✖ Não foi possível abrir {Path.GetFileName(pdf)}: {ex.Message}";
        }
    }

    private void AbrirPasta()
    {
        IReadOnlyList<string> todos = Ps2Manuais.Listar(_raiz);
        string? first = todos.Count > 0 ? todos[0] : null;
        string? dir = first != null ? Path.GetDirectoryName(first) : Path.Combine(_raiz, "docs", "manuais");
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            _status.Text = "✖ Pasta de manuais não localizada.";
            return;
        }
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(dir);
            _status.Text = $"📂 Pasta aberta: {dir}";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _status.Text = $"✖ Erro ao abrir pasta: {ex.Message}";
        }
    }

    private static Button Botao(string texto, string corHex) => new()
    {
        Content = texto,
        Background = Brush(corHex),
        Foreground = Brush("#CDD6F4"),
        Padding = new Thickness(12, 6),
        CornerRadius = new CornerRadius(5),
    };

    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));
}
