using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A janela do projeto de PS2 (ver <see cref="Ps2ProjetoViewModel"/>): só os diálogos de arquivo, o arrastar e a troca
/// de abas. As 6 abas seguem a ordem do trabalho (aval de 2026-10-16): ⚙ Projeto, 🧱 Modelos 3D, 🗺 Mundo, 🔊 Som,
/// 📜 Lógica (Lua) e ▶ Testar e lançar; cada uma com as suas sub-abas.
/// </summary>
public partial class Ps2Window : Window
{
    public Ps2Window()
    {
        InitializeComponent();
        // DS7 (20/11/2026): as 9 etapas sempre na coluna da esquerda, como as 7 da janela do PS1 (antes ficavam em cima)
        JanelaViva.Ligar(this, Abas, etapasDeLado: true);
    }

    /// <summary>
    /// A leitura dos mapas do jogo (o Lua do PC) que a janela começa ao abrir (A17): os Spawns e as Cinemáticas ficam
    /// sem as salas até ela terminar. Os testes esperam por ela; a interface não.
    /// </summary>
    public Task MapasLidos { get; private set; } = Task.CompletedTask;

    private static async Task LerMapas(Ps2SpawnsViewModel spawns, Ps2CinematicasViewModel cinematicas)
    {
        await spawns.LerMapaAsync();
        await cinematicas.LerSalasAsync();
    }

    private void OnAparenciaClick(object? sender, RoutedEventArgs e) => JanelaViva.AbrirAparencia(this);

    private void OnBuscarTopoClick(object? sender, RoutedEventArgs e) => JanelaViva.AbrirBusca(this);

    public Ps2Window(string pasta, Ps2Ferramentas f) : this()
    {
        if (Program.ModoLite)
        {
            // AbaEditorPersonagem (C# puro) e AbaCaptura (importação .psmov3d/.zip) ficam disponíveis no PS2 Lite;
            // apenas a geração de personagem por IA local fica oculta até os módulos opcionais serem instalados.
            GerarPersonagemCapturaBotao.IsVisible = false;
        }
        DataContext = new Ps2ProjetoViewModel(pasta, f, a => Dispatcher.UIThread.Post(a));
        // o resultado de toda ação também aparece num balão, não só no texto pequeno do rodapé
        if (Vm != null)
            Vm.PropertyChanged += (_, ev) =>
            {
                if (ev.PropertyName == nameof(Ps2ProjetoViewModel.Status)) JanelaViva.Avisar(this, Vm.Status);
            };
        var modelagem = new Ps2ModelagemViewModel(pasta);
        ModelagemPanel.DataContext = modelagem;
        // PA2: a linha do tempo lista os mesmos .glb com esqueleto da Modelagem (o jogador, os atores e os da Produção IA)
        AnimacaoPanel.DataContext = new Ps2AnimacaoViewModel(pasta, () =>
        {
            modelagem.AtualizarPersonagens();
            return modelagem.Personagens;
        });
        ModelosPanel.OtimizarPedido += AbrirNaOtimizacao;
        // 07/11 (A17): o mapa do jogo (o Lua do PC, até 30 s cada) é lido depois da janela abrir, sem travar
        var spawns = new Ps2SpawnsViewModel(pasta, false);
        SpawnsPanel.DataContext = spawns;
        var cinematicas = new Ps2CinematicasViewModel(pasta, false);
        CinematicasPanel.DataContext = cinematicas;
        Opened += (_, _) => MapasLidos = LerMapas(spawns, cinematicas);
        // o Filme 3D (item 54c): a exportação em tempo real grava no cinematicas.json, então a aba das cinemáticas relê
        var filme3d = new Filme3dPanel(() => pasta);
        Filme3dHost.Content = filme3d;
        filme3d.Recarregar();
        // a exportação grava no cinematicas.json: a aba relê, senão o 💾 dela apagaria a cena nova (auditoria A9)
        filme3d.Exportou += cinematicas.Recarregar;
        var cena = new Ps2CenaViewModel(pasta);
        CenaPanel.DataContext = cena;
        // HE17 (22/11/2026): a sub-aba 🖼 Fundo pré-renderizado da 🏠 Cena
        CenaPanel.FundoPanel.DataContext = new Ps2FundoViewModel(pasta, f.RepoRoot);
        // HE16 (22/11/2026): a sub-aba 🧱 Sala RenderWare da 🏠 Cena
        CenaPanel.RwSalaPanel.DataContext = new Ps2RwSalaViewModel(pasta);
        LigarOsPaineis(cena, spawns, cinematicas, modelagem);
        // o script por nós (item 52c): gera o scripts/jogo.lua, conferido no Lua do PC antes de gravar; o editor de texto recarrega
        NosPs2Panel.DataContext = new NosViewModel(Ps1Engine.Core.Scripting.AlvoGrafo.Ps2Lua, new NosAcoes
        {
            CaminhoGrafo = () => Path.Combine(pasta, "scripts", "jogo.nos.json"),
            TextoAtual = () => Vm?.Script,
            TextoGravado = t =>
            {
                if (Vm != null) Vm.Script = t;
            },
            ConferirLua = t => new Ps2ScriptIa(f.RepoRoot, Vm?.Executor ?? new Ps1Engine.Core.Producao.IaExecutorProcesso()).Conferir(t),
        });
        // a aba 🌐 Rede & Jogo Online (item 50e): o servidor para quando a janela fecha
        RedeVm = new Ps2RedeViewModel(Vm!, f, a => Dispatcher.UIThread.Post(a));
        RedePanel.DataContext = RedeVm;
        Closed += (_, _) =>
        {
            _servidorOta?.Dispose();
            _servidorOta = null;
            RedeVm.Dispose();
            Vm?.Dispose(); // a vigia da recepção e a prévia UDP da captura param com a janela
        };
        IniciarIa(pasta);
        IniciarPortados(pasta);
        IniciarEstado(pasta);
        IniciarConteudo(pasta); // CT1 a CT3 (28/11): a lista do conteúdo e a caixa de entrada
        IniciarTerrenoClique(); // GP10 (20/11): a estrada desenhada na vista de cima
        // DS11 e (20/11): o cartão de memória completo, com o ps2link para o console pelo IP do 📡 Console
        CartaoHost.Content = new Ps2CartaoPanel(f, () => Vm?.ConsoleIp ?? "");
        IniciarJogarAqui(f);
        IniciarEditor(pasta);
        SistemasPs2Panel.Carregar(pasta);
        AddHandler(DragDrop.DropEvent, OnDrop);
        _appPasta = Ps1Engine.Core.Ps2.Captura.AppCelular.Pasta(f.RepoRoot);
        AppEstadoText.Text = Ps1Engine.Core.Ps2.Captura.AppCelular.Estado(_appPasta);
        GerarApkBotao.IsEnabled = Ps1Engine.Core.Ps2.Captura.AppCelular.TemCodigoFonte(_appPasta);
        IniciarHardwareIaPs2();
    }

    private bool _carregandoPerfilIa;

    private void IniciarHardwareIaPs2()
    {
        Ps2IaHardwareResumo.Text = Ps1Engine.Core.Producao.IaHardwareDetector.Detectar().Resumo;
        _carregandoPerfilIa = true;
        string atual = MainWindow.IaTools().PerfilHardware;
        int idx = Ps1Engine.Core.Producao.IaHardwareDetector.Perfis.ToList().IndexOf(atual);
        Ps2IaPerfilCombo.SelectedIndex = idx >= 0 ? idx : 0;
        _carregandoPerfilIa = false;
    }

    private void OnPs2IaPerfilChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_carregandoPerfilIa) return;
        int idx = Ps2IaPerfilCombo.SelectedIndex;
        if (idx < 0 || idx >= Ps1Engine.Core.Producao.IaHardwareDetector.Perfis.Count) return;
        string perfil = Ps1Engine.Core.Producao.IaHardwareDetector.Perfis[idx];
        MainWindow.AtualizarConfigIa(c => c.IaPerfilHardware = perfil);
        if (Vm != null) Vm.Status = $"✔ Perfil de IA definido para: {Ps1Engine.Core.Producao.IaHardwareDetector.RotuloPerfil(perfil)}.";
    }

    private void OnGerenciarIaClick(object? sender, RoutedEventArgs e) => new IaModulosWindow().Show(this);

    private void OnOpenLiteDiagnosticoClick(object? sender, RoutedEventArgs e) => new LiteDiagnosticoWindow(ehPs2: true).Show(this);

    // ------------------------------------------------------------------ (07/11) a janela responde

    private Func<bool>? _temMudanca;
    private Action? _salvarTudo;

    /// <summary>Quando verdadeiro, fechar com mudança pergunta o que fazer. O App liga; os testes abrem e fecham sem diálogo.</summary>
    public bool PerguntarAoFechar { get; set; }

    /// <summary>
    /// A auditoria de 07/11: o que era feito nos painéis não chegava ao jogo nem à tela. Agora o Salvar e o Compilar levam
    /// os painéis, o status deles vai para o rodapé e para o balão, o título marca o que não foi salvo e a aba do registro
    /// abre quando algo falha.
    /// </summary>
    private void LigarOsPaineis(Ps2CenaViewModel cena, Ps2SpawnsViewModel spawns, Ps2CinematicasViewModel cinematicas, Ps2ModelagemViewModel modelagem)
    {
        if (Vm is not { } vm) return;
        vm.MarcarComoGravado();
        vm.AntesDeGravar = () =>
        {
            cena.SalvarSeMudou();
            spawns.SalvarSeMudou();
            cinematicas.SalvarSeMudou();
            SistemasPs2Panel.Salvar();
        };
        void Repassar(System.ComponentModel.INotifyPropertyChanged painel, Func<string> status) =>
            painel.PropertyChanged += (_, ev) =>
            {
                if (ev.PropertyName == "Status" && status().Length > 0) vm.Status = status();
            };
        Repassar(cena, () => cena.Status);
        Repassar(spawns, () => spawns.Status);
        Repassar(cinematicas, () => cinematicas.Status);
        Repassar(modelagem, () => modelagem.Status);
        vm.TrabalhoFalhou += () =>
        {
            Abas.SelectedItem = AbaTestar;
            AbasTestar.SelectedIndex = 0;
        };
        // entrar na Cena relê os objetos: o que foi importado ou gerado noutra aba aparece na lista
        Abas.SelectionChanged += (_, _) =>
        {
            if (ReferenceEquals(Abas.SelectedItem, AbaMundo)) cena.AtualizarModelos();
        };
        _temMudanca = () => vm.TemMudanca || cena.TemMudanca || spawns.TemMudanca || cinematicas.TemMudanca;
        _salvarTudo = vm.Salvar;
        var relogio = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) =>
        {
            NaoSalvoSelo.IsVisible = TemMudancaSegura();
        });
        relogio.Start();
        Closed += (_, _) => relogio.Stop();
        Closing += OnFechando;
    }

    private bool TemMudancaSegura()
    {
        try
        {
            return _temMudanca?.Invoke() == true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private bool _fecharDeVez;

    private async void OnFechando(object? sender, WindowClosingEventArgs e)
    {
        if (_fecharDeVez || !PerguntarAoFechar || !TemMudancaSegura()) return;
        e.Cancel = true;
        var dialogo = new Window
        {
            Title = "Fechar o projeto",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Tema.Pincel(Tema.Fundo2),
        };
        string resposta = "cancelar";
        Button B(string texto, string valor, string fundo, string letra)
        {
            var b = new Button { Content = texto, Background = Tema.Pincel(fundo), Foreground = Tema.Pincel(letra), Padding = new Avalonia.Thickness(14, 8) };
            b.Click += (_, _) =>
            {
                resposta = valor;
                dialogo.Close();
            };
            return b;
        }
        var botoes = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        botoes.Children.Add(B("💾 Salvar e fechar", "salvar", Tema.Azul, Tema.Fundo0));
        botoes.Children.Add(B("Fechar sem salvar", "descartar", Tema.Sup0, Tema.Texto));
        botoes.Children.Add(B("Voltar", "cancelar", Tema.Sup0, Tema.Texto));
        var pilha = new StackPanel { Margin = new Avalonia.Thickness(18), Spacing = 14 };
        pilha.Children.Add(new TextBlock { Text = "Há mudanças que ainda não foram gravadas neste projeto.", Foreground = Tema.Pincel(Tema.Texto), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        pilha.Children.Add(botoes);
        dialogo.Content = pilha;
        await dialogo.ShowDialog(this);
        if (resposta == "cancelar") return;
        if (resposta == "salvar") _salvarTudo?.Invoke();
        _fecharDeVez = true;
        Close();
    }

    // ------------------------------------------------------------------ (21/10, item E) o app no celular

    private string? _appPasta;
    private Ps1Engine.Core.Ps2.Captura.ServidorAtualizacaoApp? _servidorOta;

    private async void OnExportarBvhClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Escolha a tomada (.psmov3d / .skel32) para exportar em .bvh",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Tomada PS2Scan3D") { Patterns = ["*.psmov3d", "*.skel32"] }],
        });
        if (files.Count == 0 || files[0].Path.LocalPath is not { Length: > 0 } origem) return;
        try
        {
            string bvh = Ps1Engine.Core.Ps2.Captura.ClaqueteCaptura.ExportarArquivoBvh(origem);
            if (Vm != null) Vm.PreviaInfo = $"✔ BVH exportado: {Path.GetFileName(bvh)} (Blender/Unity/Godot/Unreal).";
            Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(bvh, out _);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException)
        {
            if (Vm != null) Vm.PreviaInfo = "✖ Falha ao exportar .bvh: " + ex.Message;
        }
    }

    private async void OnMesclarAdrClick(object? sender, RoutedEventArgs e)
    {
        var corpoSel = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "1/2 — Escolha a tomada de CORPO (.psmov3d / .skel32)",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Tomada de corpo") { Patterns = ["*.psmov3d", "*.skel32"] }],
        });
        if (corpoSel.Count == 0 || corpoSel[0].Path.LocalPath is not { Length: > 0 } corpo) return;
        var adrSel = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "2/2 — Escolha a tomada de ROSTO/VOZ ADR (.psmov3d)",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Tomada ADR Facial") { Patterns = ["*.psmov3d"] }],
        });
        if (adrSel.Count == 0 || adrSel[0].Path.LocalPath is not { Length: > 0 } adr) return;
        try
        {
            string saida = Path.Combine(Path.GetDirectoryName(corpo) ?? ".", Path.GetFileNameWithoutExtension(corpo) + "_adr.psmov3d");
            int n = Ps1Engine.Core.Ps2.Captura.AdrMescla.Mesclar(corpo, adr, saida);
            if (Vm != null) Vm.PreviaInfo = $"✔ ADR mesclado: {Path.GetFileName(saida)} ({n} quadros com rosto/voz em close).";
            Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(saida, out _);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException)
        {
            if (Vm != null) Vm.PreviaInfo = "✖ Falha ao mesclar ADR: " + ex.Message;
        }
    }

    private async void OnFundirMultiCamClick(object? sender, RoutedEventArgs e)
    {
        var sel = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Escolha 2 ou mais tomadas .psmov3d (ângulos diferentes)",
            AllowMultiple = true,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Tomadas PS2Scan3D") { Patterns = ["*.psmov3d"] }],
        });
        var caminhos = sel.Select(f => f.Path.LocalPath).Where(p => !string.IsNullOrEmpty(p)).ToList();
        if (caminhos.Count < 2)
        {
            if (Vm != null) Vm.PreviaInfo = "Escolha pelo menos 2 arquivos .psmov3d para fundir.";
            return;
        }
        try
        {
            string saida = Path.Combine(Path.GetDirectoryName(caminhos[0]) ?? ".", $"multicam_fundido_{DateTime.Now:yyyyMMdd_HHmmss}.psmov3d");
            int n = Ps1Engine.Core.Ps2.Captura.MultiCameraFusao.FundirArquivosPsmov3d(caminhos, saida);
            if (Vm != null) Vm.PreviaInfo = $"✔ Multi-câmera fundido ({caminhos.Count} cams): {Path.GetFileName(saida)} ({n} quadros).";
            Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(saida, out _);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or ArgumentException)
        {
            if (Vm != null) Vm.PreviaInfo = "✖ Falha ao fundir multi-câmera: " + ex.Message;
        }
    }

    private async void OnImportarVCamClick(object? sender, RoutedEventArgs e)
    {
        var sel = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Escolha a tomada de Câmera Virtual (vcam_*.json)",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Câmera Virtual JSON") { Patterns = ["*.json"] }],
        });
        if (sel.Count == 0 || sel[0].Path.LocalPath is not { Length: > 0 } arq) return;
        try
        {
            var cam = Ps1Engine.Core.Ps2.Captura.VCamPc.LerArquivo(arq);
            float fovMin = cam.Quadros.Count > 0 ? cam.Quadros.Min(q => q.FovGraus) : 0f;
            float fovMax = cam.Quadros.Count > 0 ? cam.Quadros.Max(q => q.FovGraus) : 0f;
            if (Vm != null) Vm.PreviaInfo = $"✔ VCam '{cam.Nome}': {cam.Quadros.Count} quadros · {cam.DuracaoSeg:0.0} s · eixo {cam.TravaEixo} · FOV {fovMin:0}–{fovMax:0}°.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException)
        {
            if (Vm != null) Vm.PreviaInfo = "✖ Falha ao ler VCam: " + ex.Message;
        }
    }

    private void OnEnviarOtaApkClick(object? sender, RoutedEventArgs e)
    {
        bool ligar = EnviarOtaApkBotao.IsChecked == true;
        _servidorOta?.Dispose();
        _servidorOta = null;
        if (!ligar)
        {
            AppSaidaText.Text = "Servidor de atualização via Wi-Fi desligado.";
            return;
        }
        if (_appPasta == null)
        {
            EnviarOtaApkBotao.IsChecked = false;
            return;
        }
        try
        {
            var srv = Ps1Engine.Core.Ps2.Captura.ServidorAtualizacaoApp.IniciarDaPasta(_appPasta, notas: "Build local do Studio (Estúdio Completo + Ao Vivo + OTA).");
            srv.Mensagem += m => Avalonia.Threading.Dispatcher.UIThread.Post(() => AppSaidaText.Text = m);
            _servidorOta = srv;
            var ips = Ps1Engine.Core.Ps2.Captura.AppCelular.EnderecosLocais();
            string ipsTxt = ips.Count > 0 ? string.Join(", ", ips) : "sem rede local";
            AppSaidaText.Text = $"📡 Servidor OTA ativo na porta {srv.PortaLocal} (UDP {srv.PortaUdpLocal}). IPs do PC: {ipsTxt} · v{srv.VersionName} (build {srv.VersionCode}, {srv.Bytes / 1048576.0:0.0} MB).";
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or UnauthorizedAccessException)
        {
            AppSaidaText.Text = "✖ Não iniciou servidor OTA: " + ex.Message;
            EnviarOtaApkBotao.IsChecked = false;
        }
    }

    private async void OnGerarApkClick(object? sender, RoutedEventArgs e)
    {
        if (_appPasta == null) return;
        GerarApkBotao.IsEnabled = InstalarApkBotao.IsEnabled = false;
        AppSaidaText.Text = "🔨 Gerando o APK (o Gradle, sem internet; uns minutos)...";
        var (ok, saida) = await Ps1Engine.Core.Ps2.Captura.AppCelular.Gerar(_appPasta);
        AppSaidaText.Text = (ok ? "✔ APK gerado.\n" : "✖ O APK não foi gerado.\n") + string.Join("\n", saida.Split('\n').TakeLast(12));
        AppEstadoText.Text = Ps1Engine.Core.Ps2.Captura.AppCelular.Estado(_appPasta);
        GerarApkBotao.IsEnabled = InstalarApkBotao.IsEnabled = true;
    }

    private async void OnInstalarApkClick(object? sender, RoutedEventArgs e)
    {
        if (_appPasta == null) return;
        if (Ps1Engine.Core.Ps2.Captura.AppCelular.Desatualizado(_appPasta))
            AppSaidaText.Text = "⚠ O APK está mais velho que o código do app: gere de novo (🔨) para levar as telas novas. Instalando o que há...";
        GerarApkBotao.IsEnabled = InstalarApkBotao.IsEnabled = false;
        var (ok, saida) = await Ps1Engine.Core.Ps2.Captura.AppCelular.Instalar(_appPasta);
        AppSaidaText.Text = (ok ? "✔ Instalado. Abra o PS2Scan3D no celular e aceite a câmera, o microfone e os dispositivos por perto.\n" : "") + saida.Trim();
        GerarApkBotao.IsEnabled = InstalarApkBotao.IsEnabled = true;
    }

    private void OnPastaApkClick(object? sender, RoutedEventArgs e)
    {
        if (_appPasta == null) return;
        string? apk = Ps1Engine.Core.Ps2.Captura.AppCelular.ApkPreferencial(_appPasta);
        if (apk == null)
        {
            AppSaidaText.Text = "Ainda não há APK: 🔨 Gerar o APK novo.";
            return;
        }
        string pasta = Path.GetDirectoryName(apk)!;
        try
        {
            string? erroGer = null;
            if (File.Exists(apk)) Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(apk, out erroGer);
            else if (Directory.Exists(pasta)) Ps1Engine.Core.Common.SistemaOperacional.RevelarNoGerenciador(pasta, out erroGer);
            else AppSaidaText.Text = "Ainda não há APK: 🔨 Gerar o APK novo.";
            if (erroGer != null) AppSaidaText.Text = "✖ " + erroGer;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppSaidaText.Text = "✖ " + ex.Message;
        }
    }

    /// <summary>A aba 🌐 Rede &amp; Jogo Online (o servidor do jogo online).</summary>
    public Ps2RedeViewModel? RedeVm { get; private set; }

    /// <summary>A esteira da Produção IA deste projeto (os limites do PS2 vêm da marca do projeto).</summary>
    public IaProducaoViewModel? IaVm { get; private set; }

    /// <summary>O editor de personagem (item 53): grava o jogador ou um ator do PS2.</summary>
    public EditorPersonagemViewModel? EditorVm { get; private set; }

    private void IniciarEditor(string pasta)
    {
        EditorVm = new EditorPersonagemViewModel(new EditorPersonagemActions
        {
            Projeto = () => pasta,
            Ps2 = true,
            Conversa = () => new Ps1Engine.Core.Producao.Editor.ConversaEditor(MainWindow.IaTools(), MainWindow.IaExecutor),
            IrParaModelos = () =>
            {
                Abas.SelectedItem = AbaModelos;
                AbasModelos.SelectedItem = AbaListaModelos;
            },
        });
        EditorPersonagemView.DataContext = EditorVm;
        if (EditorPersonagemView.Viewport is { } v)
        {
            // como o PS2 mostra: sem a prévia do PS1 e com o gizmo dos eixos do PS2
            v.Ps1Preview = false;
            v.Dithering = false;
            v.EixosPs2 = true;
        }
    }
    private DispatcherTimer? _iaTimer;

    private void IniciarIa(string pasta)
    {
        IaVm = new IaProducaoViewModel(new IaProducaoActions
        {
            Orquestrador = () => new Ps1Engine.Core.Producao.IaOrquestrador(pasta, MainWindow.IaTools(), MainWindow.IaExecutor),
            Status = () => MainWindow.IaTools().Status(),
            Tempos = () => new Ps1Engine.Core.Producao.IaTempos(MainWindow.IaTemposPath ?? Path.Combine(MainWindow.IaTools().Root, "tempos.json")),
            MotorInicial = MainWindow.IndiceMotorModelagem,
            EscolherMotorModelagem = MainWindow.GuardarMotorModelagem,
            // no PS2 não há a cena do Studio do PS1: o objeto de assets/ia vai para o jogo no próximo build
            AdicionarNaCena = objs =>
            {
                Vm?.AtualizarConteudo();
                if (Vm != null) Vm.Status = $"🤖 '{objs[0].Name}' está em assets/ia: entra no jogo no próximo build (▶ Jogar). Para pôr num lugar fixo, use a aba 🏠 Cena.";
            },
            PorNaMao = _ => "✖ No PS2 a arma na mão vem do personagem com esqueleto (.glb) importado na aba 🧱 Modelos 3D; a arma da IA entra como objeto.",
            Tocar = path =>
            {
                if (MainWindow.TocarWav(path) is { } msg && Vm != null) Vm.Status = msg;
            },
            AbrirPasta = path =>
            {
                try
                {
                    Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(path);
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    if (Vm != null) Vm.Status = "✖ Não deu para abrir " + path + ": " + ex.Message;
                }
            },
        });
        IaPanelView.DataContext = IaVm;
        if (IaPanelView.Previa is { } previa)
        {
            // a mesma aba do PS1, mas como o PS2 mostra: sem a prévia do PS1 (240 linhas, cor de 15 bits, o tremido e o
            // pontilhado) e nos eixos do PS2
            previa.Ps1Preview = false;
            previa.Dithering = false;
            previa.EixosPs2 = true;
        }
        var last = System.Diagnostics.Stopwatch.StartNew();
        _iaTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
        {
            double dt = last.Elapsed.TotalSeconds;
            last.Restart();
            IaVm?.AvancarAnimacao(dt);
            if (IaVm?.Busy == true) IaVm.Tick();
        });
        _iaTimer.Start();
        Closed += (_, _) =>
        {
            _iaTimer?.Stop();
            IaVm?.Dispose();
        };
    }

    public Ps2ProjetoViewModel? Vm => DataContext as Ps2ProjetoViewModel;

    /// <summary>O editor de capa e de manual (itens 40a e 40b), com a arte pela IA de imagem do Studio.</summary>
    private void OnCapaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        string dir = Vm.Pasta;
        new CapaWindow(dir, () => new Ps1Engine.Core.Producao.IaOrquestrador(dir, MainWindow.IaTools(), MainWindow.IaExecutor)).Show(this);
    }

    /// <summary>O gerenciador de saves dos cartões do emulador (itens 40e e 40f).</summary>
    private void OnSavesClick(object? sender, RoutedEventArgs e) => new SavesWindow().Show(this);

    /// <summary>Arrastar para a janela: o mesmo caminho do 📥 Importar (o modelo com esqueleto passa pela pergunta).</summary>
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Vm == null || e.Data.GetFiles() is not { } itens) return;
        foreach (IStorageItem i in itens)
            if (i.TryGetLocalPath() is { } p && File.Exists(p)) await ModelosPanel.ImportarAsync(p);
    }

    /// <summary>"Reduzir faces, Blender..." da aba 🧱 Modelos 3D: abre a sub-aba 📐 Criar e otimizar com o objeto escolhido.</summary>
    private void AbrirNaOtimizacao(string pasta)
    {
        if (ModelagemPanel.DataContext is Ps2ModelagemViewModel mvm)
        {
            mvm.AtualizarAssets();
            int i = mvm.Assets.IndexOf(pasta);
            if (i >= 0) mvm.AssetIndex = i;
            else if (Vm != null) Vm.Status = $"{pasta} está fora do jogo: traga de volta para otimizar.";
        }
        Abas.SelectedItem = AbaModelos;
        AbasModelos.SelectedItem = AbaCriarOtimizar;
    }

    /// <summary>O ❓ Manuais do topo: a sub-aba dos manuais.</summary>
    private void OnManuaisTopoClick(object? sender, RoutedEventArgs e)
    {
        Abas.SelectedItem = AbaTestar;
        AbasTestar.SelectedItem = AbaManuais;
    }

    private async Task<string?> EscolherImagem(string titulo)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = titulo,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagens") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"] }],
        });
        return arquivos.Count > 0 ? arquivos[0].TryGetLocalPath() : null;
    }

    private async void OnTim2ImportarClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "TIM2 do PS2 (.tm2)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("TIM2") { Patterns = ["*.tm2"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm.ImportarTim2(p);
    }

    private async Task<string?> EscolherTim2(string titulo)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = titulo,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("TIM2") { Patterns = ["*.tm2"] }],
        });
        return arquivos.Count > 0 ? arquivos[0].TryGetLocalPath() : null;
    }

    // DS11 i (20/11/2026): o tm2 info e o tm2 png do ps1cli
    private async void OnTim2VerClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null && await EscolherTim2("Ver um TIM2 (.tm2)") is { } p) Vm.VerTim2(p);
    }

    private async void OnTim2PngClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || await EscolherTim2("TIM2 para PNG") is not { } p) return;
        var destino = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Gravar o PNG",
            SuggestedFileName = Path.GetFileNameWithoutExtension(p) + ".png",
            DefaultExtension = "png",
        });
        if (destino?.TryGetLocalPath() is { } saida) Vm.Tim2ParaPng(p, saida);
    }

    private async void OnTim2ExportarClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        if (await EscolherImagem("Imagem para gravar como TIM2") is not { } img) return;
        var destino = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Gravar o TIM2",
            SuggestedFileName = Path.GetFileNameWithoutExtension(img) + ".tm2",
            DefaultExtension = "tm2",
        });
        if (destino?.TryGetLocalPath() is { } saida) Vm.ExportarTim2(img, saida);
    }

    private async void OnMapaAlturaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        if (await EscolherImagem("Mapa de altura do terreno (branco = alto)") is { } p) Vm.UsarMapaAltura(p);
    }

    private async void OnRelevoIaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        if (await EscolherImagem("Foto ou desenho para o relevo (Depth-Anything V2 Small)") is { } p) await Vm.GerarRelevo(p);
    }

    private void OnAbrirPastaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(Vm.Pasta);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Vm.Status = "✖ " + ex.Message;
        }
    }

    /// <summary>Dois toques num manual da lista: abre no leitor de PDF (o mesmo do botão).</summary>
    private void OnManualDoubleTapped(object? sender, TappedEventArgs e) => Vm?.AbrirManual();

    private async void OnPrepararClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var pastas = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Pasta (pendrive) para gravar o ps2link" });
        if (pastas.Count > 0 && pastas[0].TryGetLocalPath() is { } p) Vm.PrepararConsole(p);
    }

    // 07/11 (S3): copiar o erro do registro e abrir a pasta do build
    private async void OnCopiarErroClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Vm == null) return;
        string erro = Ps2ProjetoViewModel.PrimeiroErro(Vm.Log);
        if (erro.Length == 0)
        {
            Vm.Status = "Nenhum erro no registro.";
            return;
        }
        if (Clipboard is { } c) await c.SetTextAsync(erro);
        Vm.Status = "📋 O erro foi copiado: " + erro.Split('\n')[0];
    }

    private void OnAbrirBuildClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Vm == null) return;
        string build = Path.Combine(Vm.Pasta, "build");
        Directory.CreateDirectory(build);
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(build);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Vm.Status = "✖ Não abriu a pasta: " + ex.Message;
        }
    }

    private async void OnPublicarFinalClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Ps2EstadoProjeto est = Ps2Prontidao.Calcular(Vm.Pasta);
        var erros = est.Pendencias.Where(p => p.Sinal == Ps2Sinal.Erro).ToList();
        if (erros.Count > 0)
        {
            PublicarResumoText.Text = "✖ Corrija os erros antes de publicar:\n" + string.Join("\n", erros.Select(x => "• " + x.Texto));
            return;
        }
        PublicarResumoText.Text = "⏳ Salvando sistemas, compilando ELF de entrega e montando pacote OPL + ISO...";
        await Vm.GerarIsoCommand.ExecuteAsync(null);
        string avisos = est.Pendencias.Count == 0
            ? "✔ Nenhuma pendência."
            : string.Join("\n", est.Pendencias.Select(x => "• " + x.Texto));
        PublicarResumoText.Text = $"Pacote OPL em {Ps2Entrega.RaizOpl(Vm.Pasta)}\n{avisos}";
    }
}
