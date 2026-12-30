using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 🧩 Nós (item 52c): os scripts visuais por nós do PS1. O mesmo editor gera o eventos.ps1s (a aba 📜 Scripts) ou a
/// IA de um personagem (ia/&lt;nome&gt;.ps1ia, a aba 🧠 IA); o grafo fica ao lado do texto (eventos.nos.json,
/// ia/&lt;nome&gt;.nos.json) e o texto gerado continua editável nas abas de sempre.
/// </summary>
public partial class MainWindow
{
    private NosPanel? _nosPanel;
    private ComboBox? _nosArquivo;

    internal NosViewModel? NosVm => _nosPanel?.DataContext as NosViewModel;

    internal ComboBox? NosArquivo => _nosArquivo;

    private void InitNosTab()
    {
        if (NosHost == null || _nosPanel != null) return;
        _nosPanel = new NosPanel();
        _nosArquivo = new ComboBox { Name = "NosArquivo", MinWidth = 320, FontSize = 12 };
        _nosArquivo.SelectionChanged += (_, _) => AbrirNos();
        var recarregar = new Button { Content = "↻", Padding = new Thickness(8, 3) };
        recarregar.Click += (_, _) => ListarNos();
        _nosPanel.Topo.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 6),
            Children =
            {
                new TextBlock { Text = "Script:", VerticalAlignment = VerticalAlignment.Center, Foreground = Tema.Pincel("#CDD6F4") },
                _nosArquivo, recarregar,
                new TextBlock
                {
                    Text = "Os eventos (VM de scripts) ou a IA de um personagem. O texto gerado vai para as abas 📜 Scripts e 🧠 IA.",
                    VerticalAlignment = VerticalAlignment.Center, FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"),
                },
            },
        };
        NosHost.Child = _nosPanel;
        ListarNos();
        if (MainTabControl != null) MainTabControl.SelectionChanged += (_, e) =>
        {
            if (e.Source is TabControl && ReferenceEquals(AbaAtual, NosTab)) ListarNos();
        };
    }

    /// <summary>Os scripts que dá para fazer por nós: os eventos e a IA de cada personagem do projeto.</summary>
    internal void ListarNos()
    {
        if (_nosArquivo == null) return;
        string? antes = _nosArquivo.SelectedItem as string;
        var itens = new List<string> { "📜 Eventos do jogo (eventos.ps1s)" };
        itens.AddRange(AiCompiler.CharacterNames(ProjectContext.ProjectDir).Select(n => "🧠 IA: " + n));
        _nosArquivo.ItemsSource = itens;
        _nosArquivo.SelectedIndex = Math.Max(0, antes == null ? 0 : itens.IndexOf(antes));
        AbrirNos();
    }

    private void AbrirNos()
    {
        if (_nosPanel == null || _nosArquivo?.SelectedItem is not string item) return;
        string dir = ProjectContext.ProjectDir;
        if (item.StartsWith("🧠 IA: ", StringComparison.Ordinal))
        {
            string nome = item["🧠 IA: ".Length..];
            string texto = AiCompiler.PathFor(dir, nome);
            _nosPanel.DataContext = new NosViewModel(AlvoGrafo.Ps1Ia, new NosAcoes
            {
                CaminhoGrafo = () => GrafoScript.ArquivoDoGrafo(texto),
                Personagem = nome,
                TextoGravado = _ =>
                {
                    AiCompiler.BuildProject(ProjectContext.ProjectDir);
                    if (AiVm != null && AiVm.SelectedCharacter == nome)
                    {
                        AiVm.SelectedCharacter = null;
                        AiVm.SelectedCharacter = nome;
                    }
                },
            });
            return;
        }
        _nosPanel.DataContext = new NosViewModel(AlvoGrafo.Ps1Eventos, new NosAcoes
        {
            CaminhoGrafo = () => GrafoScript.ArquivoDoGrafo(Path.Combine(ProjectContext.ProjectDir, ScriptCompiler.FileName)),
            TextoGravado = _ =>
            {
                ScriptCompiler.BuildProject(ProjectContext.ProjectDir);
                LoadScripts();
            },
        });
    }
}
