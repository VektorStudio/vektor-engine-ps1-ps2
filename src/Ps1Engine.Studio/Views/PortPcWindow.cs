using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.PortPc;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Janela independente do módulo <b>VektorPortPc</b>: lê o projeto de PS1 ou PS2 em modo somente leitura
/// (sem alterar código-fonte da engine) e gera o port nativo de PC com barra de progresso real.
/// </summary>
public sealed class PortPcWindow : Window
{
    private readonly string _pastaProjeto;
    private readonly TextBox _pastaSaidaBox;
    private readonly CheckBox _retroBox = new() { Content = "Resolução retrô 320×240 (visual autêntico PS1/PS2)", IsChecked = true, Foreground = Brush("#CDD6F4") };
    private readonly ProgressBar _barra = new() { Minimum = 0, Maximum = 100, Value = 0, Height = 18 };
    private readonly TextBlock _etapaTxt = new() { Text = "Pronto para exportar.", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brush("#89B4FA") };
    private readonly TextBlock _logTxt = new() { FontSize = 11, FontFamily = Tema.FonteMono, Foreground = Brush("#CDD6F4"), TextWrapping = TextWrapping.Wrap };
    private readonly Button _btnExportar;
    private readonly Button _btnAbrirPasta;
    private readonly Button _btnExecutar;
    private string? _ultimoExe;
    private Action? _cancelarExportacao;

    public PortPcWindow(string pastaProjeto)
    {
        _pastaProjeto = Path.GetFullPath(pastaProjeto);
        string plataforma = "?", nome = Path.GetFileName(_pastaProjeto);
        try { (plataforma, nome) = VektorPortPc.DetectarProjeto(_pastaProjeto); }
        catch (InvalidDataException) { }

        string? gcc = VektorPortPc.AcharCompiladorGcc();
        string saidaPadrao = Path.Combine(_pastaProjeto, "output", "pc_port");

        Title = $"🖥 Port para PC Nativo — VektorPortPc ({plataforma})";
        Width = 700;
        Height = 520;
        MinWidth = 560;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("#11111B");

        _pastaSaidaBox = new TextBox { Text = saidaPadrao, HorizontalAlignment = HorizontalAlignment.Stretch };
        _btnExportar = Botao("🚀 Gerar Port PC Nativo", "#1E66F5");
        _btnAbrirPasta = Botao("📂 Abrir pasta de saída", "#313244");
        _btnExecutar = Botao("▶ Executar .exe nativo", "#40A02B");
        _btnAbrirPasta.IsEnabled = false;
        _btnExecutar.IsEnabled = false;

        var root = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        root.Children.Add(new TextBlock
        {
            Text = $"Exportar Port para PC Nativo — {nome} ({plataforma})",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush("#CDD6F4"),
            TextWrapping = TextWrapping.Wrap,
        });
        root.Children.Add(new TextBlock
        {
            Text = "Módulo isolado (somente leitura): não altera arquivos nem código-fonte das engines PS1/PS2. Exporta malhas, áudios e runner nativo em C (Win32 + GDI32 + WinMM, sem emulador e sem DLLs externas).",
            FontSize = 12,
            Foreground = Brush("#A6ADC8"),
            TextWrapping = TextWrapping.Wrap,
        });

        root.Children.Add(new Border
        {
            Background = Brush("#181825"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = $"Projeto de origem: {_pastaProjeto}", FontSize = 11, Foreground = Brush("#BAC2DE"), TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = gcc != null ? $"✔ Compilador nativo detectado: {gcc}" : "⚠ GCC não encontrado (exportará código C + assets prontos para compilar depois).", FontSize = 11, Foreground = Brush(gcc != null ? "#A6E3A1" : "#F9E2AF"), TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = "Pasta de saída (separada da engine):", FontSize = 12, Foreground = Brush("#CDD6F4") },
                    _pastaSaidaBox,
                    _retroBox,
                },
            },
        });

        root.Children.Add(new Border
        {
            Background = Brush("#181825"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    _etapaTxt,
                    _barra,
                    new ScrollViewer { Height = 120, Content = _logTxt },
                },
            },
        });

        var acoes = new WrapPanel { Orientation = Orientation.Horizontal };
        _btnExportar.Margin = new Thickness(0, 0, 8, 4);
        _btnAbrirPasta.Margin = new Thickness(0, 0, 8, 4);
        _btnExecutar.Margin = new Thickness(0, 0, 8, 4);
        var btnFechar = Botao("Fechar", "#45475A");
        btnFechar.Margin = new Thickness(0, 0, 0, 4);
        btnFechar.Click += (_, _) => Close();
        acoes.Children.Add(_btnExportar);
        acoes.Children.Add(_btnAbrirPasta);
        acoes.Children.Add(_btnExecutar);
        acoes.Children.Add(btnFechar);
        root.Children.Add(acoes);

        _btnExportar.Click += async (_, _) => await ExportarAsync();
        _btnAbrirPasta.Click += (_, _) => AbrirPasta(_pastaSaidaBox.Text?.Trim() ?? saidaPadrao);
        _btnExecutar.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_ultimoExe) && File.Exists(_ultimoExe))
            {
                Process.Start(new ProcessStartInfo(_ultimoExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(_ultimoExe) ?? "",
                    UseShellExecute = true,
                });
            }
        };
        Closed += (_, _) => _cancelarExportacao?.Invoke();

        Content = new ScrollViewer { Content = root };
    }

    private async Task ExportarAsync()
    {
        _btnExportar.IsEnabled = false;
        _btnAbrirPasta.IsEnabled = false;
        _btnExecutar.IsEnabled = false;
        _barra.Value = 0;
        _logTxt.Text = "";
        _ultimoExe = null;
        using var cts = new CancellationTokenSource();
        _cancelarExportacao = cts.Cancel;

        string saida = _pastaSaidaBox.Text?.Trim() ?? Path.Combine(_pastaProjeto, "output", "pc_port");
        bool retro = _retroBox.IsChecked == true;
        var linhas = new List<string>();
        var progresso = new Progress<ProgressoPortPc>(p =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                _barra.Value = p.Porcentagem;
                _etapaTxt.Text = $"{p.Porcentagem}% — {p.Etapa}";
                linhas.Add($"[{p.Porcentagem,3}%] {p.Etapa}: {p.Detalhe}");
                _logTxt.Text = string.Join("\n", linhas);
            });
        });

        try
        {
            ResultadoPortPc res = await VektorPortPc.ExportarAsync(
                new OpcoesPortPc(_pastaProjeto, saida, retro, CompilarExecutavel: true),
                progresso,
                cts.Token);

            _barra.Value = res.Ok ? 100 : _barra.Value;
            _etapaTxt.Text = res.Ok ? "100% — Port PC concluído!" : "✖ Falha ao gerar port PC";
            _etapaTxt.Foreground = Brush(res.Ok ? "#A6E3A1" : "#F38BA8");
            linhas.Add(res.Mensagem);
            foreach (string av in res.Avisos) linhas.Add("⚠ " + av);
            _logTxt.Text = string.Join("\n", linhas);
            _btnAbrirPasta.IsEnabled = Directory.Exists(res.PastaSaida);
            if (!string.IsNullOrWhiteSpace(res.CaminhoExe) && File.Exists(res.CaminhoExe))
            {
                _ultimoExe = res.CaminhoExe;
                _btnExecutar.IsEnabled = true;
            }
        }
        catch (OperationCanceledException)
        {
            _etapaTxt.Text = "Exportação cancelada.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _etapaTxt.Text = "✖ Erro: " + ex.Message;
            _etapaTxt.Foreground = Brush("#F38BA8");
            _logTxt.Text = ex.ToString();
        }
        finally
        {
            _cancelarExportacao = null;
            _btnExportar.IsEnabled = true;
        }
    }

    private static void AbrirPasta(string pasta)
    {
        if (!Directory.Exists(pasta)) return;
        Process.Start(new ProcessStartInfo(pasta) { UseShellExecute = true });
    }

    private static Button Botao(string texto, string corHex) => new()
    {
        Content = texto,
        Background = Brush(corHex),
        Foreground = Brush("#FFFFFF"),
        Padding = new Thickness(12, 7),
        CornerRadius = new CornerRadius(6),
    };

    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));
}
