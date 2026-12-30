using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Common;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Janela técnica padronizada para exibir eventos VEKTOR-* (erros críticos, dependências e crashes).
/// </summary>
public sealed class AlertaDiagnosticoWindow : Window
{
    public AlertaDiagnosticoWindow(EventoDiagnosticoEngine evento, bool ehPs2 = false)
    {
        string corHex = evento.Severidade switch
        {
            SeveridadeDiagnostico.Critico => "#F38BA8",
            SeveridadeDiagnostico.Erro => "#FAB387",
            _ => "#F9E2AF",
        };
        string sevLabel = evento.Severidade switch
        {
            SeveridadeDiagnostico.Critico => "CRÍTICO",
            SeveridadeDiagnostico.Erro => "ERRO",
            _ => "AVISO",
        };

        Title = $"[{evento.Codigo}] {evento.Titulo}";
        Width = 680;
        Height = 460;
        MinWidth = 500;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.Parse("#11111B"));

        var root = new DockPanel { Margin = new Thickness(16) };

        var faixa = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1E1E2E")),
            BorderBrush = new SolidColorBrush(Color.Parse(corHex)),
            BorderThickness = new Thickness(4, 0, 0, 0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 10),
            Margin = new Thickness(0, 0, 0, 12),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"[{evento.Codigo}] {evento.Setor} · {sevLabel}",
                        FontWeight = FontWeight.Bold,
                        FontSize = 13,
                        Foreground = new SolidColorBrush(Color.Parse(corHex)),
                    },
                    new TextBlock
                    {
                        Text = evento.Titulo,
                        FontSize = 17,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.Parse("#CDD6F4")),
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            },
        };
        DockPanel.SetDock(faixa, Dock.Top);
        root.Children.Add(faixa);

        var botoes = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var btnCopiar = Botao("📋 Copiar Relatório Completo", "#313244");
        btnCopiar.Click += async (_, _) =>
        {
            if (Clipboard != null)
                await Clipboard.SetTextAsync(DiagnosticoEngine.FormatarRelatorioCompleto());
            btnCopiar.Content = "✔ Relatório Copiado";
        };
        var btnLogs = Botao("📂 Abrir Pasta de Logs", "#313244");
        btnLogs.Click += (_, _) => AbrirPastaLogs();
        var btnDiag = Botao("🛡 Abrir Diagnóstico Lite", "#1E3A5F");
        btnDiag.Click += (_, _) => new LiteDiagnosticoWindow(ehPs2).Show(this);
        var btnFechar = Botao("Fechar", "#45475A");
        btnFechar.Click += (_, _) => Close();
        botoes.Children.Add(btnCopiar);
        botoes.Children.Add(btnLogs);
        botoes.Children.Add(btnDiag);
        botoes.Children.Add(btnFechar);
        DockPanel.SetDock(botoes, Dock.Bottom);
        root.Children.Add(botoes);

        var corpo = new StackPanel { Spacing = 8 };
        corpo.Children.Add(Bloco("O que falhou", evento.OQueFalhou));
        if (!string.IsNullOrWhiteSpace(evento.CaminhoOuAlvo))
            corpo.Children.Add(Bloco("Arquivo / Pasta verificado", evento.CaminhoOuAlvo));
        corpo.Children.Add(Bloco("Causa provável", evento.CausaProvavel));
        corpo.Children.Add(Bloco("Como corrigir", evento.ComoResolver));

        if (!string.IsNullOrWhiteSpace(evento.DetalheTecnico))
        {
            corpo.Children.Add(new Expander
            {
                Header = "Detalhes Técnicos / Stack Trace",
                IsExpanded = false,
                Content = new TextBox
                {
                    Text = evento.DetalheTecnico,
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = Temas.Tema.FonteMono,
                    FontSize = 11,
                    MaxHeight = 200,
                },
            });
        }

        root.Children.Add(new ScrollViewer { Content = corpo });
        Content = root;
    }

    public static void AbrirPastaLogs()
    {
        try
        {
            string pasta = DiagnosticoEngine.PastaLogs();
            Directory.CreateDirectory(pasta);
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(pasta);
        }
        catch (Exception ex)
        {
            // Evita falha secundária ao tentar abrir o explorer.
            System.Diagnostics.Trace.TraceWarning($"[AlertaDiagnostico] Falha ao abrir pasta de logs: {ex.Message}");
        }
    }

    private static StackPanel Bloco(string rotulo, string texto) => new()
    {
        Spacing = 2,
        Children =
        {
            new TextBlock { Text = rotulo, FontWeight = FontWeight.Bold, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#89B4FA")) },
            new TextBlock { Text = texto, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#CDD6F4")), TextWrapping = TextWrapping.Wrap },
        },
    };

    private static Button Botao(string texto, string corHex) => new()
    {
        Content = texto,
        Background = new SolidColorBrush(Color.Parse(corHex)),
        Foreground = new SolidColorBrush(Color.Parse("#CDD6F4")),
        Padding = new Thickness(10, 6),
        CornerRadius = new CornerRadius(5),
    };
}
