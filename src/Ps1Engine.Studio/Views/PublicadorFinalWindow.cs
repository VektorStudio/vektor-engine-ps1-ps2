using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Assistente de Release Check e Publicação Final do PS1: audita salas, portais, scripts, fontes PT-BR,
/// RAM/disco e gera o pacote completo em <c>output/RELEASE_FINAL</c> (.BIN/.CUE + .VCD POPStarter + relatório).
/// </summary>
public sealed class PublicadorFinalWindow : Window
{
    private readonly string _projectDir;
    private readonly ListBox _lista = new();
    private readonly TextBlock _resumo = new() { FontSize = 12, FontWeight = FontWeight.Bold };

    public PublicadorFinalWindow(string projectDir)
    {
        _projectDir = projectDir;
        Title = "Publicar Jogo Final (Release Check + CD + PS2 POPStarter)";
        Width = 760;
        Height = 520;
        Background = Tema.Pincel("#1E1E2E");

        var auditBtn = new Button { Content = "🔍 Reauditar projeto", Background = Tema.Pincel("#313244"), Foreground = Tema.Pincel("#CDD6F4"), Padding = new Thickness(12, 6) };
        auditBtn.Click += (_, _) => RodarAuditoria();

        var exportBtn = new Button { Content = "🚀 Exportar Pacote Final (.CUE + .VCD PS2 + Relatório)", Background = Tema.Pincel("#A6E3A1"), Foreground = Tema.Pincel("#11111B"), FontWeight = FontWeight.Bold, Padding = new Thickness(14, 6) };
        exportBtn.Click += (_, _) => Exportar();

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10), Children = { auditBtn, exportBtn, _resumo } };
        var dock = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        dock.Children.Add(new Border { BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _lista });
        Content = dock;
        RodarAuditoria();
    }

    public ResultadoAuditoriaFinal RodarAuditoria()
    {
        ResultadoAuditoriaFinal r = PublicadorFinal.Auditar(_projectDir);
        _lista.ItemsSource = r.Itens.Select(it =>
        {
            string icon = it.Nivel switch
            {
                SeveridadeAuditoria.Ok => "✔",
                SeveridadeAuditoria.Aviso => "⚠",
                _ => "✖",
            };
            return $"{icon} [{it.Area}] {it.Mensagem}";
        }).ToList();
        _resumo.Text = r.ProntoParaPublicar
            ? $"Pronto ({r.Avisos} aviso(s))"
            : $"{r.Erros} erro(s), {r.Avisos} aviso(s)";
        _resumo.Foreground = Tema.Pincel(r.ProntoParaPublicar ? "#A6E3A1" : "#F38BA8");
        return r;
    }

    private void Exportar()
    {
        ResultadoPacoteFinal pkg = PublicadorFinal.ExportarPacote(_projectDir);
        RodarAuditoria();
        _resumo.Text = $"✔ Exportado em {Path.GetFileName(pkg.PastaSaida)} (VCD: {(pkg.VcdGerado != null ? "Sim" : "Sem ISO")})";
        _resumo.Foreground = Tema.Pincel("#A6E3A1");
    }
}
