using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Microsoft.Web.WebView2.Core;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A janela web do Studio (17/11/2026, o pedido do usuário depois da análise do Three.js): uma página dentro do Studio, sem
/// abrir o Edge, o Opera ou o Firefox. Usa o WebView2 (o motor do Edge que vem no Windows) encaixado pelo
/// <see cref="NativeControlHost"/> do Avalonia 11.0, o mesmo jeito do DuckStation na aba Jogar, sem subir o Avalonia.
/// É ferramenta do PC: o que ela mostra não é a prévia do console (REGRAS_DO_PS1.md e REGRAS_DO_PS2.md, seção 6).
/// </summary>
public sealed class NavegadorWindow : Window
{
    private readonly TextBox _endereco = new() { Name = "NavEndereco", MinWidth = 400, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _estado = new() { Name = "NavEstado", Margin = new Thickness(6, 2), Foreground = Tema.Pincel(Tema.Texto) };
    // o WebView2 é do Windows: no Linux (Debian, Ubuntu...) o controle nem é criado e a página abre no navegador do sistema
    private readonly WebView2Host? _web = OperatingSystem.IsWindows() ? new WebView2Host() : null;

    public NavegadorWindow(string? inicio = null)
    {
        Title = "🌐 Janela web (ferramenta do PC, não é a prévia do console)";
        Width = 1100;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb(0x1E, 0x1E, 0x2E));

        var voltar = new Button { Content = "◀", Name = "NavVoltar" };
        var avancar = new Button { Content = "▶", Name = "NavAvancar" };
        var recarregar = new Button { Content = "⟳", Name = "NavRecarregar" };
        var ir = new Button { Content = "Ir", Name = "NavIr" };
        var abrir = new Button { Content = "📂 Abrir arquivo...", Name = "NavAbrir" };
        voltar.Click += (_, _) => _web?.Core?.GoBack();
        avancar.Click += (_, _) => _web?.Core?.GoForward();
        recarregar.Click += (_, _) => _web?.Core?.Reload();
        ir.Click += (_, _) => Navegar(_endereco.Text);
        abrir.Click += async (_, _) => await AbrirArquivo();
        _endereco.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Navegar(_endereco.Text); };

        var barra = new DockPanel { Margin = new Thickness(4) };
        var esquerda = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 4, 0) };
        esquerda.Children.Add(voltar);
        esquerda.Children.Add(avancar);
        esquerda.Children.Add(recarregar);
        var direita = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(4, 0, 0, 0) };
        direita.Children.Add(ir);
        direita.Children.Add(abrir);
        DockPanel.SetDock(esquerda, Dock.Left);
        DockPanel.SetDock(direita, Dock.Right);
        barra.Children.Add(esquerda);
        barra.Children.Add(direita);
        barra.Children.Add(_endereco);

        var raiz = new DockPanel();
        DockPanel.SetDock(barra, Dock.Top);
        DockPanel.SetDock(_estado, Dock.Bottom);
        raiz.Children.Add(barra);
        raiz.Children.Add(_estado);
        raiz.Children.Add(_web is { } web ? web : MontarPainelLinux());
        Content = raiz;

        if (_web != null) _web.Pronto += core =>
        {
            core.SourceChanged += (_, _) => _endereco.Text = core.Source;
            core.NavigationCompleted += (_, a) =>
                _estado.Text = a.IsSuccess ? "Página carregada." : $"A página não carregou ({a.WebErrorStatus}).";
            _estado.Text = $"WebView2 {core.Environment.BrowserVersionString} pronto.";
            if (!string.IsNullOrWhiteSpace(inicio)) Navegar(inicio);
        };
        if (_web != null) _web.Falhou += msg => _estado.Text = msg;
        else
        {
            _estado.Text = "Linux: a janela web embutida (WebView2) é só do Windows; as páginas abrem no navegador do sistema.";
            if (!string.IsNullOrWhiteSpace(inicio)) Navegar(inicio);
        }
    }

    /// <summary>No Linux: o aviso e o botão que abre o endereço do campo no navegador padrão (xdg-open).</summary>
    private StackPanel MontarPainelLinux()
    {
        var abrir = new Button
        {
            Name = "NavAbrirNoSistema",
            Content = "🌐 Abrir no navegador do sistema (Linux)",
            Padding = new Thickness(18, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        abrir.Click += (_, _) => Navegar(_endereco.Text);
        var pilha = new StackPanel { Spacing = 12, Margin = new Thickness(24), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        pilha.Children.Add(new TextBlock { Text = "A janela web embutida usa o WebView2, que só existe no Windows.", FontSize = 16, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = Tema.Pincel(Tema.Texto), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        pilha.Children.Add(new TextBlock { Text = "No Linux, digite o endereço (ou use \"Abrir arquivo\") e a página abre no seu navegador padrão: Firefox, Chromium, Epiphany ou o que o seu Debian/Ubuntu/Mint usar.", Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        pilha.Children.Add(abrir);
        return pilha;
    }

    /// <summary>Vai para o endereço; sem "://" e com um arquivo que existe, abre o arquivo; senão, põe https://.</summary>
    public void Navegar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        string t = texto.Trim();
        string url = t.Contains("://") ? t : File.Exists(t) ? new Uri(Path.GetFullPath(t)).AbsoluteUri : "https://" + t;
        if (_web == null)
        {
            _endereco.Text = url;
            _estado.Text = Ps1Engine.Core.Common.SistemaOperacional.AbrirNoSistema(url, out string? erroAbrir) ? "Aberto no navegador do sistema: " + url : "✖ " + erroAbrir;
            return;
        }
        if (_web.Core == null) return;
        try { _web.Core.Navigate(url); }
        catch (ArgumentException ex) { _estado.Text = $"Endereço inválido: {ex.Message}"; }
    }

    private async Task AbrirArquivo()
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir uma página ou arquivo",
            AllowMultiple = false,
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } caminho) Navegar(caminho);
    }
}

/// <summary>
/// O WebView2 dentro de uma janela-filha do Windows criada pelo <see cref="NativeControlHost"/>. Só no Windows; nos outros
/// sistemas fica o aviso. O tamanho acompanha o controle em pixels físicos (a escala da tela).
/// </summary>
public sealed class WebView2Host : NativeControlHost
{
    private CoreWebView2Controller? _controller;

    public CoreWebView2? Core => _controller?.CoreWebView2;
    public event Action<CoreWebView2>? Pronto;
    public event Action<string>? Falhou;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var filho = base.CreateNativeControlCore(parent);
        if (OperatingSystem.IsWindows()) _ = Iniciar(filho.Handle);
        else Falhou?.Invoke("A janela web só existe no Windows (WebView2).");
        return filho;
    }

    private async Task Iniciar(IntPtr hwnd)
    {
        try
        {
            string dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Ps1EngineStudio", "WebView2");
            var amb = await CoreWebView2Environment.CreateAsync(null, dados);
            _controller = await amb.CreateCoreWebView2ControllerAsync(hwnd);
            Ajustar();
            Pronto?.Invoke(_controller.CoreWebView2);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Falhou?.Invoke("O WebView2 Runtime não está instalado neste Windows (instale o \"Microsoft Edge WebView2 Runtime\").");
        }
        catch (InvalidOperationException ex)
        {
            Falhou?.Invoke($"O WebView2 não abriu: {ex.Message}");
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty) Ajustar();
    }

    private void Ajustar()
    {
        if (_controller == null) return;
        double escala = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        _controller.Bounds = new System.Drawing.Rectangle(0, 0,
            (int)Math.Ceiling(Bounds.Width * escala), (int)Math.Ceiling(Bounds.Height * escala));
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _controller?.Close();
        _controller = null;
        base.DestroyNativeControlCore(control);
    }
}
