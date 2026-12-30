using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Janela de diagnóstico rápido e verificação de integridade SHA-256 para a Vektor Engine Lite (PS1 e PS2).
/// Verifica lite-manifesto.json, workers-manifesto.json, toolchain, emuladores, espaço livre em disco e perfil de IA.
/// </summary>
public sealed class LiteDiagnosticoWindow : Window
{
    private readonly bool _ehPs2;
    private readonly string _raiz;
    private readonly string? _liteHome;
    private readonly StackPanel _blocos = new() { Spacing = 10 };
    private readonly TextBlock _resumoTopo = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#CDD6F4") };

    public LiteDiagnosticoWindow(bool ehPs2 = false, string? liteHome = null, string? raiz = null)
    {
        _ehPs2 = ehPs2;
        _liteHome = liteHome ?? (ehPs2 ? AtualizarEngine.LiteHomePs2() : AtualizarEngine.LiteHomePs1());
        _raiz = raiz ?? _liteHome ?? ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory();

        Title = $"🛡 Diagnóstico & Integridade Lite — {(ehPs2 ? "PlayStation 2" : "PlayStation 1")}";
        Width = 820;
        Height = 640;
        MinWidth = 640;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("#11111B");

        var root = new DockPanel { Margin = new Thickness(16) };

        var topo = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 12) };
        topo.Children.Add(new TextBlock
        {
            Text = $"Diagnóstico de instalação Vektor Engine Lite ({(ehPs2 ? "PS2" : "PS1")})",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush("#CDD6F4"),
        });
        topo.Children.Add(_resumoTopo);
        DockPanel.SetDock(topo, Dock.Top);
        root.Children.Add(topo);

        var rodape = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var btnLogs = Botao("📂 Abrir Pasta de Logs", "#313244");
        btnLogs.Click += (_, _) => AlertaDiagnosticoWindow.AbrirPastaLogs();
        var btnCopiar = Botao("📋 Copiar Relatório", "#313244");
        btnCopiar.Click += async (_, _) =>
        {
            if (Clipboard != null)
                await Clipboard.SetTextAsync(DiagnosticoEngine.FormatarRelatorioCompleto());
            btnCopiar.Content = "✔ Copiado";
        };
        var btnIa = Botao("📦 Gerenciador de IAs...", "#1E3A5F");
        btnIa.Click += (_, _) => new IaModulosWindow().Show(this);
        var btnAtualizar = Botao("↻ Rever tudo", "#313244");
        btnAtualizar.Click += (_, _) => ExecutarDiagnostico();
        var btnFechar = Botao("Fechar", "#45475A");
        btnFechar.Click += (_, _) => Close();
        rodape.Children.Add(btnLogs);
        rodape.Children.Add(btnCopiar);
        rodape.Children.Add(btnIa);
        rodape.Children.Add(btnAtualizar);
        rodape.Children.Add(btnFechar);
        DockPanel.SetDock(rodape, Dock.Bottom);
        root.Children.Add(rodape);

        root.Children.Add(new ScrollViewer { Content = _blocos });
        Content = root;
        ExecutarDiagnostico();
    }

    private void ExecutarDiagnostico()
    {
        _blocos.Children.Clear();

        // 1. Integridade do pacote Lite (lite-manifesto.json + lib/variantes.json)
        if (!string.IsNullOrWhiteSpace(_liteHome) && File.Exists(Path.Combine(_liteHome, AtualizarLite.NomeManifesto)))
        {
            ResultadoVerificacaoLite res = AtualizarLite.VerificarIntegridade(_liteHome);
            string txt = res.Integro
                ? $"✔ Pacote íntegro: {res.TotalArquivos} arquivo(s) verificados com SHA-256 sem divergências em {_liteHome}."
                : $"⚠ {res.Ausentes} ausente(s) e {res.Divergentes} divergente(s) entre {res.TotalArquivos} itens:\n" + string.Join("\n", res.Problemas.Take(8));
            _blocos.Children.Add(Cartao("1. Integridade SHA-256 (lite-manifesto.json)", txt, res.Integro ? "#A6E3A1" : "#F38BA8"));
            _resumoTopo.Text = res.Integro
                ? $"✔ Modo Lite ativo em {_liteHome} · todos os arquivos validados."
                : $"⚠ Atenção em {_liteHome}: foram detectados arquivos ausentes ou alterados.";
        }
        else
        {
            string infoAlpha = string.IsNullOrWhiteSpace(_liteHome)
                ? "Executando em modo Workspace Alpha (ou sem lite-manifesto.json na pasta atual)."
                : $"Manifesto {AtualizarLite.NomeManifesto} não encontrado em {_liteHome}.";
            _blocos.Children.Add(Cartao("1. Integridade SHA-256 (lite-manifesto.json)", infoAlpha, "#F9E2AF"));
            _resumoTopo.Text = $"Raiz ativa: {_raiz}";
        }

        // 2. Toolchain de compilação e utilitários
        if (_ehPs2)
        {
            var f = new Ps2Ferramentas(_raiz);
            List<Ps2Ferramenta> itensPs2 = f.Status();
            Ps2Ferramenta pcsx2 = Ps2Ferramentas.Pcsx2Status();
            string? luaPath = Ps2Ferramentas.FindLuaPc(_raiz);
            string? valPath = Ps2Ferramentas.FindValidadorLua(_raiz);
            string? srvPath = Ps2Ferramentas.FindPs2Servidor(_raiz);
            string? sf2 = ConferenciaFerramentas.AcharSoundFont(_raiz);
            string linkPath = Ps2Console.Ps2Link(f);
            string varPath = !string.IsNullOrWhiteSpace(_liteHome) ? Path.Combine(_liteHome, "lib", "variantes.json") : string.Empty;
            int qtdVar = File.Exists(varPath) ? Ps2LiteVariantes.Carregar(_liteHome!).Variantes.Count : 0;
            string linhasPs2 = string.Join("\n", itensPs2.Select(x => $"• {x.Nome}: {(x.Pronta ? $"✔ OK ({x.Caminho})" : $"⚠ {x.Detalhe}")}"));
            string txtPs2 =
                linhasPs2 + "\n" +
                $"• PCSX2: {(pcsx2.Pronta ? $"✔ OK ({pcsx2.Caminho})" : $"⚠ {pcsx2.Detalhe}")}\n" +
                $"• Lua 5.4 PC (validador): {(luaPath != null && valPath != null ? $"✔ OK ({luaPath})" : "⚠ Não localizado")}\n" +
                $"• ps2servidor.exe: {(srvPath != null ? $"✔ OK ({srvPath})" : "⚠ Não localizado")}\n" +
                $"• PS2LINK.ELF: {(File.Exists(linkPath) ? $"✔ OK ({linkPath})" : "⚠ Não localizado")}\n" +
                $"• FluidR3_GM.sf2: {(sf2 != null ? $"✔ OK ({sf2})" : "⚠ Não encontrado")}\n" +
                $"• Engine Lite 2D/3D pronta: {(qtdVar > 0 ? $"✔ {qtdVar} variantes EE + lib 2D + IOP + VU1" : "ℹ Workspace Alpha")}";
            _blocos.Children.Add(Cartao("2. Toolchain e Emuladores PS2", txtPs2, f.ProntoParaCompilar ? "#89B4FA" : "#F9E2AF"));
        }
        else
        {
            var tm = new ToolchainManager(_raiz);
            Ps1ToolchainReport rep = tm.CheckPs1();
            string libDir = !string.IsNullOrWhiteSpace(_liteHome) ? Path.Combine(_liteHome, "lib") : string.Empty;
            int qtdLibs = Directory.Exists(libDir) ? Directory.GetFiles(libDir, "libvektor_ps1*.a").Length : 0;
            bool temLib2d = !string.IsNullOrWhiteSpace(_liteHome) && File.Exists(Path.Combine(_liteHome, "lib", "libvektor_ps1_2d.a"));
            string? emu = ToolchainManager.FindDuckStation(_raiz);
            string? cli = Ps1FerramentasCli.AcharPs1cli(_raiz);
            string? sf2 = ConferenciaFerramentas.AcharSoundFont(_raiz);
            string? obios = ConferenciaFerramentas.AcharOpenBios(_raiz);
            string txtPs1 =
                $"• GCC MIPS (mipsel-none-elf-gcc): {(rep.Gcc.Ok ? $"✔ {rep.Gcc.Version} ({rep.Gcc.Path})" : $"✖ {rep.Gcc.Problem}")}\n" +
                $"• GNU make: {(rep.Make.Ok ? $"✔ OK ({rep.Make.Path})" : $"✖ {rep.Make.Problem}")}\n" +
                $"• Python 3 (cdrom_master.py): {(rep.Python.Ok ? $"✔ OK ({rep.Python.Path})" : $"✖ {rep.Python.Problem}")}\n" +
                $"• elf2exe: {(rep.Elf2Exe.Ok ? $"✔ OK ({rep.Elf2Exe.Path})" : $"✖ {rep.Elf2Exe.Problem}")}\n" +
                $"• ps1cli: {(cli != null ? $"✔ OK ({cli})" : "✖ Não localizado")}\n" +
                $"• DuckStation: {(emu != null ? $"✔ OK ({emu})" : "⚠ Não localizado")}\n" +
                $"• OpenBIOS: {(obios != null ? $"✔ OK ({obios})" : "⚠ Não localizada")}\n" +
                $"• FluidR3_GM.sf2: {(sf2 != null ? $"✔ OK ({sf2})" : "⚠ Não encontrado")}\n" +
                $"• Bibliotecas binárias PS1 Lite: {(qtdLibs > 0 ? $"✔ {qtdLibs} variante(s) .a{(temLib2d ? " (inclui 2D)" : "")}" : "ℹ Workspace Alpha")}";
            _blocos.Children.Add(Cartao("2. Toolchain e Build PS1", txtPs1, rep.Ready ? "#89B4FA" : "#F9E2AF"));
        }

        // 3. Hardware IA, Perfil de Execução e Espaço Livre em Disco
        IaHardwareInfo hw = IaHardwareDetector.Detectar();
        IaFerramentas iaTools = IaFerramentas.DoAmbienteOuRepositorio(_raiz);
        string espaco = IaPacoteOffline.FormatarEspacoLivre(iaTools.Root);
        int prontos = IaModulosStatus.Avaliar(iaTools).Count(s => s.Pronto);
        string txtIa =
            $"• {hw.Resumo}\n" +
            $"• Perfil preferido ativo: {IaHardwareDetector.RotuloPerfil(iaTools.PerfilHardware)}\n" +
            $"• Pasta de IAs opcionais: {iaTools.Root}\n" +
            $"• {espaco}\n" +
            $"• Módulos prontos neste computador: {prontos}/7 (a ausência de IA nunca bloqueia o Studio nem o build de discos).";
        _blocos.Children.Add(Cartao("3. Hardware IA & Espaço Offline", txtIa, "#A6E3A1"));

        // 4. Últimos Erros & Avisos da Engine
        IReadOnlyList<EventoDiagnosticoEngine> eventos = DiagnosticoEngine.UltimosEventos();
        string txtLog = eventos.Count == 0
            ? $"✔ Nenhum erro ou aviso registrado nesta sessão.\nLog: {DiagnosticoEngine.CaminhoLogPrincipal()}"
            : string.Join("\n", eventos.Reverse().Take(12).Select(e => $"• [{e.Codigo}] {e.Severidade}: {e.Titulo} — {e.OQueFalhou}")) +
              $"\n\nLog completo: {DiagnosticoEngine.CaminhoLogPrincipal()}";
        string corLog = eventos.Any(e => e.Severidade == SeveridadeDiagnostico.Critico) ? "#F38BA8"
            : eventos.Any(e => e.Severidade == SeveridadeDiagnostico.Erro) ? "#FAB387"
            : eventos.Count > 0 ? "#F9E2AF" : "#A6E3A1";
        _blocos.Children.Add(Cartao("4. Últimos Erros & Avisos da Engine", txtLog, corLog));

        // 5. Baixar e Instalar Dependências (1 clique — Windows winget / Debian apt-get)
        _blocos.Children.Add(CriarCartaoInstalador());
    }

    private Border CriarCartaoInstalador()
    {
        var deps = InstaladorDependencias.Listar(_ehPs2, _raiz);
        int faltando = deps.Count(d => !d.Instalada);
        var st = new StackPanel { Spacing = 8 };
        st.Children.Add(new TextBlock
        {
            Text = $"5. Baixar e Instalar Dependências (1 clique) — {(faltando == 0 ? "Tudo instalado!" : $"{faltando} faltante(s)")}",
            FontWeight = FontWeight.Bold,
            FontSize = 14,
            Foreground = Brush(faltando == 0 ? "#A6E3A1" : "#F9E2AF"),
        });
        st.Children.Add(new TextBlock
        {
            Text = OperatingSystem.IsWindows()
                ? "Instala automaticamente via winget / scripts SHA-256. As IAs opcionais (3D, voz, imagem, som) ficam no botão \"Gerenciador de IAs\" abaixo e detectam sua GPU automaticamente (CPU, Vulkan, NVIDIA ou AMD)."
                : "Instala automaticamente via apt-get (Debian/Ubuntu/Mint). As IAs opcionais (3D, voz, imagem, som) ficam no botão \"Gerenciador de IAs\" abaixo e detectam sua GPU automaticamente (CPU, Vulkan, NVIDIA ou AMD).",
            FontSize = 11,
            Foreground = Brush("#A6ADC8"),
            TextWrapping = TextWrapping.Wrap,
        });

        var logTxt = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush("#CDD6F4"),
            FontFamily = Tema.FonteMono,
            TextWrapping = TextWrapping.Wrap,
        };

        var btnTodas = Botao(faltando == 0 ? "✔ Todas as dependências já instaladas" : $"⚡ Instalar TODAS as faltantes ({faltando})", faltando == 0 ? "#313244" : "#1E66F5");
        btnTodas.IsEnabled = faltando > 0;
        btnTodas.Click += async (_, _) =>
        {
            btnTodas.IsEnabled = false;
            logTxt.Text = "⏳ Iniciando instalação de todas as dependências faltantes…";
            var (_, _, resumo) = await InstaladorDependencias.InstalarTodasFaltantesAsync(
                _ehPs2, _raiz,
                msg => Avalonia.Threading.Dispatcher.UIThread.Post(() => logTxt.Text = msg));
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                ExecutarDiagnostico();
            });
            _ = resumo;
        };
        var btnIaInstalar = Botao("📦 Baixar / Instalar IAs Opcionais (qualquer GPU: CPU / NVIDIA / AMD / Intel)…", "#1E3A5F");
        btnIaInstalar.Click += (_, _) => new IaModulosWindow().Show(this);
        st.Children.Add(btnTodas);
        st.Children.Add(btnIaInstalar);

        foreach (DependenciaInstalavel dep in deps)
        {
            var linha = new DockPanel { LastChildFill = true };
            var btn = Botao(dep.Instalada ? "✔ Instalada" : "⬇ Baixar e instalar", dep.Instalada ? "#313244" : "#40A02B");
            btn.IsEnabled = !dep.Instalada;
            btn.Margin = new Thickness(8, 0, 0, 0);
            btn.Click += async (_, _) =>
            {
                btn.IsEnabled = false;
                logTxt.Text = $"⏳ Instalando {dep.Nome}…";
                var (_, msg) = await InstaladorDependencias.InstalarAsync(
                    dep,
                    p => Avalonia.Threading.Dispatcher.UIThread.Post(() => logTxt.Text = p));
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    logTxt.Text = msg;
                    ExecutarDiagnostico();
                });
            };
            DockPanel.SetDock(btn, Dock.Right);
            linha.Children.Add(btn);

            string tag = dep.Obrigatoria ? "[OBRIGATÓRIA]" : "[OPCIONAL]";
            linha.Children.Add(new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"{(dep.Instalada ? "✔" : dep.Obrigatoria ? "✖" : "○")} {dep.Nome} {tag}",
                        FontSize = 12,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = Brush(dep.Instalada ? "#A6E3A1" : dep.Obrigatoria ? "#F38BA8" : "#CDD6F4"),
                    },
                    new TextBlock
                    {
                        Text = dep.Descricao,
                        FontSize = 11,
                        Foreground = Brush("#A6ADC8"),
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            });
            st.Children.Add(new Border
            {
                Background = Brush("#1E1E2E"),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8),
                Child = linha,
            });
        }

        st.Children.Add(logTxt);
        return new Border
        {
            Background = Brush("#181825"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = st,
        };
    }

    private static Border Cartao(string titulo, string corpo, string corHex)
    {
        var st = new StackPanel { Spacing = 6 };
        st.Children.Add(new TextBlock { Text = titulo, FontWeight = FontWeight.Bold, FontSize = 14, Foreground = Brush(corHex) });
        st.Children.Add(new TextBlock { Text = corpo, FontSize = 12, Foreground = Brush("#CDD6F4"), TextWrapping = TextWrapping.Wrap });
        return new Border
        {
            Background = Brush("#181825"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = st,
        };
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
