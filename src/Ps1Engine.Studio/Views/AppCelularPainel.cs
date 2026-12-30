using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O app do celular (o PS2Scan3D da captura, do Modelo 3D e do Filme 3D) na tela inicial do Studio (04/11/2026): o mesmo
/// estado do APK e os mesmos botões da aba 📱 Captura do PS2 (gerar, instalar pelo cabo, abrir a pasta), sem precisar
/// abrir um projeto de PS2. A regra é toda do <see cref="AppCelular"/> (Core); aqui só a tela.
/// </summary>
public sealed class AppCelularPainel : Border
{
    private static readonly IBrush Texto = Tema.Pincel("#CDD6F4");
    private static readonly IBrush Dica = Tema.Pincel("#A6ADC8");
    private string? _pasta;
    private ServidorAtualizacaoApp? _servidorOta;

    public TextBlock Estado { get; } = new() { FontSize = 11, Foreground = Dica, TextWrapping = TextWrapping.Wrap };
    public TextBlock Saida { get; } = new() { FontSize = 11, Foreground = Dica, FontFamily = Tema.FonteMono, TextWrapping = TextWrapping.Wrap, MaxHeight = 160 };
    public Button Gerar { get; } = Botao("🔨 Gerar o APK novo");
    public Button Instalar { get; } = Botao("📲 Instalar no celular pelo cabo");
    public Button Pasta { get; } = Botao("📂 Abrir a pasta do APK");
    public ToggleButton EnviarOta { get; } = new()
    {
        Content = "📡 Enviar atualização via Wi-Fi",
        Background = Tema.Pincel("#313244"),
        Foreground = Texto,
        Padding = new Thickness(10, 6),
    };

    public AppCelularPainel()
    {
        Background = Tema.Pincel("#11111B");
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(10);
        ToolTip.SetTip(Gerar, "Compila o app (o Gradle, sem internet; uns minutos)");
        ToolTip.SetTip(EnviarOta, "Liga servidor HTTP local (porta 47323) para o celular baixar e instalar a atualização via Wi-Fi");
        Gerar.Click += async (_, _) => await GerarAsync();
        Instalar.Click += async (_, _) => await InstalarAsync();
        Pasta.Click += (_, _) => AbrirPasta();
        EnviarOta.IsCheckedChanged += (_, _) => AlternarOta(EnviarOta.IsChecked == true);
        DetachedFromVisualTree += (_, _) => PararOta();
        var botoes = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (Control b in new Control[] { Gerar, Instalar, EnviarOta, Pasta })
        {
            b.Margin = new Thickness(0, 0, 6, 6);
            botoes.Children.Add(b);
        }
        Child = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = "📱 O app no celular (PS2Scan3D: a captura, o Modelo 3D e o Filme 3D)", FontWeight = FontWeight.Bold, Foreground = Texto },
                Estado,
                botoes,
                new TextBlock
                {
                    FontSize = 11, Foreground = Dica, TextWrapping = TextWrapping.Wrap,
                    Text = "Para instalar pelo cabo, uma vez no celular: Configurações > Sobre o telefone > Informações do software > toque 7 vezes em " +
                           "\"Número de compilação\"; em Opções do desenvolvedor, ligue a \"Depuração USB\"; ligue o cabo (de dados, não só de carga) e " +
                           "aceite a pergunta na tela. Sem cabo: copie o app-debug.apk da pasta para o celular e abra ele lá (aceite \"instalar apps desconhecidos\").",
                },
                Saida,
            },
        };
    }

    /// <summary>Procura a pasta do app a partir da raiz do repositório e mostra o estado do APK.</summary>
    public void Iniciar(string raiz)
    {
        _pasta = AppCelular.Pasta(raiz);
        Estado.Text = AppCelular.Estado(_pasta);
        bool temFonte = AppCelular.TemCodigoFonte(_pasta);
        bool temApk = _pasta != null && AppCelular.ApkPreferencial(_pasta) != null;
        Gerar.IsEnabled = temFonte;
        Instalar.IsEnabled = Pasta.IsEnabled = EnviarOta.IsEnabled = temApk;
        ToolTip.SetTip(Gerar, temFonte ? "Compila o app (o Gradle, sem internet; uns minutos)" : "No modo Lite o APK v1.9 já vem pré-compilado dentro do pacote.");
    }

    private void AlternarOta(bool ligar)
    {
        PararOta();
        if (!ligar)
        {
            Saida.Text = "Servidor de atualização via Wi-Fi desligado.";
            return;
        }
        if (_pasta == null) return;
        try
        {
            var srv = ServidorAtualizacaoApp.IniciarDaPasta(_pasta, notas: "Build local do Studio (Estúdio Completo + Ao Vivo + OTA).");
            srv.Mensagem += m => Dispatcher.UIThread.Post(() => Saida.Text = m);
            _servidorOta = srv;
            var ips = AppCelular.EnderecosLocais();
            string ipsTxt = ips.Count > 0 ? string.Join(", ", ips) : "sem rede local";
            Saida.Text = $"📡 Servidor OTA ativo na porta {srv.PortaLocal} (descoberta UDP {srv.PortaUdpLocal}).\n" +
                         $"IPs deste PC: {ipsTxt} · Versão: v{srv.VersionName} (build {srv.VersionCode}, {srv.Bytes / 1048576.0:0.0} MB).\n" +
                         "No app do celular, toque em \"Verificar atualizações (PC via Wi-Fi)\".";
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or UnauthorizedAccessException)
        {
            Saida.Text = "✖ Não iniciou servidor OTA: " + ex.Message;
            EnviarOta.IsChecked = false;
        }
    }

    private void PararOta()
    {
        _servidorOta?.Dispose();
        _servidorOta = null;
    }

    private static Button Botao(string texto) => new()
    {
        Content = texto,
        Background = Tema.Pincel("#313244"),
        Foreground = Texto,
        Padding = new Thickness(10, 6),
    };

    private void Ocupado(bool sim) => Gerar.IsEnabled = Instalar.IsEnabled = !sim;

    private async Task GerarAsync()
    {
        if (_pasta == null) return;
        Ocupado(true);
        Saida.Text = "🔨 Gerando o APK (o Gradle, sem internet; uns minutos)...";
        var (ok, saida) = await AppCelular.Gerar(_pasta);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Saida.Text = (ok ? "✔ APK gerado.\n" : "✖ O APK não foi gerado.\n") + string.Join("\n", saida.Split('\n').TakeLast(12));
            Estado.Text = AppCelular.Estado(_pasta);
            Ocupado(false);
        });
    }

    private async Task InstalarAsync()
    {
        if (_pasta == null) return;
        string aviso = AppCelular.Desatualizado(_pasta)
            ? "⚠ O APK está mais velho que o código do app: gere de novo (🔨) para levar as telas novas. Instalando o que há...\n" : "";
        Ocupado(true);
        Saida.Text = aviso + "📲 Procurando o celular pelo cabo...";
        var (ok, saida) = await AppCelular.Instalar(_pasta);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Saida.Text = aviso + (ok ? "✔ Instalado. Abra o PS2Scan3D no celular e aceite a câmera, o microfone e os dispositivos por perto.\n" : "") + saida.Trim();
            Ocupado(false);
        });
    }

    private void AbrirPasta()
    {
        if (_pasta == null) return;
        string? apk = AppCelular.ApkPreferencial(_pasta);
        if (apk == null)
        {
            Saida.Text = "Ainda não há APK: 🔨 Gerar o APK novo.";
            return;
        }
        string pasta = Path.GetDirectoryName(apk)!;
        try
        {
            string? erroGer = null;
            if (File.Exists(apk)) Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(apk, out erroGer);
            else if (Directory.Exists(pasta)) Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(pasta, out erroGer);
            else Saida.Text = "Ainda não há APK: 🔨 Gerar o APK novo.";
            if (erroGer != null) Saida.Text = "✖ " + erroGer;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Saida.Text = "✖ " + ex.Message;
        }
    }
}
