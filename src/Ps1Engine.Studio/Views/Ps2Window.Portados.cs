using Avalonia.Controls;
using Avalonia.Interactivity;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// As abas que vieram da engine do PS1 (07/11/2026): o mesmo painel, com os limites e os formatos do PS2. A fila completa
/// do porte está em docs/ps2/PORTE_DA_ENGINE_PS1.md.
/// </summary>
public partial class Ps2Window
{
    /// <summary>A aba 🎭 Sprites (quadros, folhas, animação, pixel art).</summary>
    public SpritesViewModel? SpritesVm { get; private set; }

    /// <summary>A aba 🎼 Compositor (o piano-roll; no jogo vai como MIDI).</summary>
    public CompositorViewModel? CompositorVm { get; private set; }

    /// <summary>A aba 📣 Vitrine (o vídeo de divulgação do jogo).</summary>
    public VitrineViewModel? VitrineVm { get; private set; }

    private string _pastaProjeto = "";

    /// <summary>O ▶ Jogar aqui (o PCSX2 encaixado na janela, com o console do EE ao vivo).</summary>
    public Ps2JogarPanel? JogarAqui { get; private set; }

    private void IniciarJogarAqui(Ps1Engine.Core.Ps2.Ps2Ferramentas f)
    {
        JogarAqui = new Ps2JogarPanel(async () => Vm == null ? null : await Vm.CompilarParaJogarAqui(), f, () => _pastaProjeto)
        {
            Opcoes = () => (Vm?.Pcsx2Rede ?? false, Vm?.Pcsx2Multitap ?? false),
        };
        JogarAquiHost.Content = JogarAqui;
    }

    private void IniciarPortados(string pasta)
    {
        _pastaProjeto = pasta;
        SpritesVm = new SpritesViewModel(() => pasta) { Ps2 = true };
        SpritesPs2Panel.DataContext = SpritesVm;
        SpritesVm.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName == nameof(SpritesViewModel.Status) && Vm != null && SpritesVm.Status.Length > 0) Vm.Status = SpritesVm.Status;
        };
        CompositorVm = new CompositorViewModel(() => pasta) { Ps2 = true };
        CompositorVm.Tocar += TocarOuParar;
        CompositorVm.NoJogo += _ => Vm?.AtualizarConteudo();
        CompositorVm.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName == nameof(CompositorViewModel.Status) && Vm != null && CompositorVm.Status.Length > 0) Vm.Status = CompositorVm.Status;
        };
        CompositorPs2Panel.DataContext = CompositorVm;
        VitrineVm = new VitrineViewModel(() => pasta) { Ps2 = true };
        VitrinePs2Panel.DataContext = VitrineVm;
        VitrineVm.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName == nameof(VitrineViewModel.Status) && Vm != null && VitrineVm.Status.Length > 0) Vm.Status = VitrineVm.Status;
        };
        void AoAbrir(TabItem aba, Action ler) =>
            aba.PropertyChanged += (_, e) =>
            {
                if (e.Property == TabItem.IsSelectedProperty && aba.IsSelected) ler();
            };
        var sons = new Ps2SonsViewModel(pasta);
        sons.Tocar += TocarOuParar;
        sons.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName == nameof(Ps2SonsViewModel.Status) && Vm != null && sons.Status.Length > 0) Vm.Status = sons.Status;
        };
        SonsPs2Panel.DataContext = sons;
        AoAbrir(AbaSons, sons.Ler);
        var fontes = new Ps2FontesViewModel(pasta);
        fontes.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName == nameof(Ps2FontesViewModel.Status) && Vm != null && fontes.Status.Length > 0) Vm.Status = fontes.Status;
        };
        FontesPs2Panel.DataContext = fontes;
        AoAbrir(AbaFontes, fontes.Ler);
        var grafo = new Ps2GrafoSalasControl();
        GrafoHost.Content = grafo;
        void MostrarGrafo()
        {
            try
            {
                List<Ps1Engine.Core.Ps2.SalaCena> salas = Ps1Engine.Core.Ps2.Ps2Cena.Ler(pasta);
                grafo.Mostrar(salas);
                List<string> quebrados = Ps2GrafoSalasControl.DestinosQuebrados(salas);
                GrafoAvisoText.Text = quebrados.Count == 0
                    ? $"{salas.Count} sala(s). Clique numa sala para abrir na aba 🏠 Cena."
                    : "⚠ Portas sem sala de destino: " + string.Join("; ", quebrados);
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
            {
                GrafoAvisoText.Text = "✖ O cena.json não abre: " + e.Message;
            }
        }
        AoAbrir(AbaGrafoSalas, MostrarGrafo);
        // 07/11 (C4): o aviso dizia "clique numa sala para abrir na 🏠 Cena", mas ninguém ouvia o clique
        grafo.SalaEscolhida += nome =>
        {
            if (CenaPanel.DataContext is not Ps2CenaViewModel cena) return;
            int i = cena.Salas.IndexOf(nome);
            if (i < 0)
            {
                GrafoAvisoText.Text = $"A sala '{nome}' não está na 🏠 Cena (o cena.json foi mudado por fora? Abra a Cena e 🔄).";
                return;
            }
            cena.SalaIndex = i;
            Abas.SelectedItem = AbaMundo;
            AbasMundo.SelectedItem = AbaCena;
        };
        var diretor = new Ps2DiretorViewModel(pasta);
        diretor.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName == nameof(Ps2DiretorViewModel.Status) && Vm != null && diretor.Status.Length > 0) Vm.Status = diretor.Status;
        };
        DiretorPs2Panel.DataContext = diretor;
        AoAbrir(AbaDiretor, diretor.Ler);
        // DS11 b (20/11): a abertura em fases, a demonstração e as imagens de assets/telas
        var abertura = new Ps2AberturaPanel(pasta);
        abertura.StatusMudou += s =>
        {
            if (Vm != null && s.Length > 0) Vm.Status = s;
        };
        AberturaHost.Content = abertura;
        AoAbrir(AbaAbertura, abertura.Ler);
        // DS11 c (20/11): as opções do build (luz, quadro em paralelo, UCAB), a oclusão e o terreno
        var opcoesBuild = new Ps2OpcoesBuildPanel(pasta);
        opcoesBuild.StatusMudou += s =>
        {
            if (Vm != null && s.Length > 0) Vm.Status = s;
        };
        BuildAvancadoHost.Content = opcoesBuild;
        AoAbrir(AbaBuildAvancado, opcoesBuild.Ler);
        // DS11 d (20/11): o analisador de rede na 🌐 Rede (o mesmo do ps1cli analisador)
        AnalisadorHost.Content = new Ps2AnalisadorRedePanel();
        // DS11 f (20/11): os idiomas do jogo (o idiomas.json; o build põe o ps2.idioma_tabela no começo)
        var idiomas = new Ps2IdiomasPanel(pasta);
        idiomas.StatusMudou += s =>
        {
            if (Vm != null && s.Length > 0) Vm.Status = s;
        };
        IdiomasHost.Content = idiomas;
        AoAbrir(AbaIdiomas, idiomas.Ler);
        var controles = new Ps2ControlesPanel(pasta);
        ControlesHost.Content = controles;
        AoAbrir(AbaControles, () => controles.Carregar(pasta));
        var worldBake = new Ps2WorldBakePanel(pasta);
        worldBake.StatusMudou += s => { if (Vm != null && s.Length > 0) Vm.Status = s; };
        WorldBakeHost.Content = worldBake;
        var iaGrafo = new IaDialogoGrafoPanel(pasta);
        iaGrafo.StatusMudou += s => { if (Vm != null && s.Length > 0) Vm.Status = s; };
        IaGrafoHost.Content = iaGrafo;
        var codigo = new Ps2EditorCodigoPanel(pasta);
        CodigoHost.Content = codigo;
        var editorVideo = new Ps2EditorVideoPanel(pasta);
        editorVideo.StatusMudou += s =>
        {
            if (Vm != null && s.Length > 0) Vm.Status = s;
        };
        EditorVideoHost.Content = editorVideo;
        var hardware = new Ps2HardwarePanel(() => pasta);
        HardwareHost.Content = hardware;
        AoAbrir(AbaHardware, hardware.Atualizar);
        // 18/11 (itens B e D da depuração pela rede): os números e as fotos do console de verdade, no 📡 Console
        ConsoleAoVivoHost.Content = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new Ps2ConsoleAoVivoPanel(() => pasta),
                // PRDS6 (28/11): a Central PRDS (o lado do PC e a sessão ao vivo)
                new Ps2CentralPrdsPanel(),
                // item C: o GDB do console dentro do Studio (o 🐞 de antes abria só o terminal)
                new Ps2DepurarConsolePanel(
                    c => Vm != null ? Vm.LigarDepuracaoNoConsole(c) : Task.FromResult<(Ps1Engine.Core.Build.GdbRemoto?, Ps1Engine.Core.Build.ElfSimbolos?, string?)>((null, null, "o projeto não abriu")),
                    () => Vm?.FecharDepuracao()),
            },
        };
        // DSU7 (17/11): o orçamento do hardware do PS2 em gráficos, na aba ▶ Jogar
        var orcamento = new Ps2OrcamentoPanel(() => pasta);
        OrcamentoPs2Host.Content = orcamento;
        AoAbrir(AbaJogarPs2, orcamento.Atualizar);
        AoAbrir(AbaTestar, () =>
        {
            if (AbaJogarPs2.IsSelected) orcamento.Atualizar(); // o ▶ Jogar já nasce escolhido dentro da etapa
        });
        AoAbrir(AbaSpritesQuadros, SpritesVm.Ler);
        AoAbrir(AbaCompositor, CompositorVm.Ler);
        AoAbrir(AbaVitrine, VitrineVm.Ler);
    }

    private void OnLaboratorioClick(object? sender, RoutedEventArgs e) => new Ps2LaboratorioWindow().Show(this);

    private void OnPortPcTopoClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || string.IsNullOrWhiteSpace(Vm.Pasta) || !Directory.Exists(Vm.Pasta))
        {
            if (Vm != null) Vm.Status = "✖ Abra um projeto PS2 antes de exportar o Port para PC Nativo.";
            return;
        }
        new PortPcWindow(Vm.Pasta).Show(this);
    }

    private static void TocarOuParar(string? wav)
    {
        if (wav != null) MainWindow.TocarWav(wav);
        else MainWindow.PararSom();
    }

    /// <summary>O 🎙 Editor de som: gravar e editar, e o resultado vai para os efeitos do projeto.</summary>
    private void OnEditorSomClick(object? sender, RoutedEventArgs e)
    {
        var vm = new EditorSomViewModel(_pastaProjeto, amostra =>
        {
            Vm?.AtualizarConteudo();
            if (Vm != null) Vm.Status = $"🎙 Som salvo pelo editor: {amostra} (entra no jogo na próxima compilação).";
        })
        { Ps2 = true };
        new EditorSomWindow(vm).Show(this);
    }
}
