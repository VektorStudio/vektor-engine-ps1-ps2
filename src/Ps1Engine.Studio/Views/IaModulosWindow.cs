using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Studio.Views;

/// <summary>Janela de gestão dos pesos e runtimes opcionais; arquivos de projetos ficam nos diretórios existentes.</summary>
public sealed class IaModulosWindow : Window
{
    private IaFerramentas _ferramentas;
    private readonly IaGerenciadorModelos _gerenciador;
    private readonly IaGerenciadorRuntime _gerenciadorRuntime;
    private readonly IaGerenciadorAmbientes _gerenciadorAmbientes;
    private readonly IaModelosUsuario _modelosUsuario;
    private readonly IaMotoresPlugaveis _motoresPlugaveis;
    private readonly IaHardwareInfo _hardwareInfo;
    private readonly StackPanel _listaResumo = new() { Spacing = 8 };
    private readonly StackPanel _lista = new() { Spacing = 10 };
    private readonly StackPanel _listaRuntimes = new() { Spacing = 10 };
    private readonly StackPanel _listaAmbientes = new() { Spacing = 10 };
    private readonly StackPanel _listaCustom = new() { Spacing = 8 };
    private readonly StackPanel _listaPlugaveis = new() { Spacing = 8 };
    private readonly ComboBox _plugCategoria = new() { MinWidth = 200 };
    private readonly ComboBox _plugModo = new() { MinWidth = 200 };
    private readonly ComboBox _plugEixos = new() { MinWidth = 150 };
    private readonly ComboBox _plugPerfil = new() { MinWidth = 190 };
    private readonly TextBox _plugNome = new() { Watermark = "Nome (ex.: TRELLIS Local, InstantMesh, XTTS)", MinWidth = 260 };
    private readonly TextBox _plugExe = new() { Watermark = "Executável / Python do venv isolado (ex.: tools/ia/venv_trellis/Scripts/python.exe)" };
    private readonly TextBox _plugArgs = new() { Watermark = "Args (ex.: worker.py --imagem {imagem} --saida {saida} --faces {faces})" };
    private readonly TextBox _plugUrl = new() { Watermark = "URL HTTP local (ex.: http://127.0.0.1:8080/gerar)", IsVisible = false };
    private readonly TextBox _plugPasta = new() { Watermark = "Pasta de trabalho opcional (vazio = tools/ia)", MinWidth = 220 };
    private readonly TextBox _plugEscala = new() { Text = "1.0", Width = 80 };
    private readonly TextBox _plugTimeout = new() { Text = "15", Width = 70 };
    private readonly TextBox _plugRepoHf = new() { Watermark = "Repositório HF opcional (referência/link)" };
    private readonly TextBlock _hardwareResumo = new() { Foreground = Brush("#89DCEB"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _perfilCombo = new() { MinWidth = 260 };
    private readonly CheckBox _filtrarCompativeis = new() { Content = "Filtrar apenas compatíveis com este perfil", Foreground = Brush("#CDD6F4") };
    private readonly ComboBox _customFinalidade = new() { MinWidth = 210 };
    private readonly TextBox _customRepoOuUrl = new() { Watermark = "Repositório HF (ex.: Qwen/Qwen2.5-Coder-7B-Instruct-GGUF) ou URL HTTPS (.gguf/.safetensors)" };
    private readonly TextBox _customNome = new() { Watermark = "Nome amigável (opcional)", MinWidth = 210 };
    private readonly ComboBox _customArquivoHf = new() { HorizontalAlignment = HorizontalAlignment.Stretch, IsVisible = false };
    private IReadOnlyList<ArquivoRemotoHf> _arquivosHfEncontrados = [];
    private bool _atualizandoPerfil;
    private readonly TextBlock _catalogoInfo = new() { Foreground = Brush("#A6ADC8"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#CDD6F4") };
    private readonly ProgressBar _progresso = new() { Minimum = 0, Maximum = 100, Height = 8, IsVisible = false };
    private readonly TextBlock _progressoTexto = new() { Foreground = Brush("#A6ADC8"), FontSize = 12 };
    private readonly Button _cancelar = Botao("Cancelar download", "#7F1D2D");
    private readonly Button _restaurarBackup = Botao("↩ Restaurar backup de módulo IA", "#45475A");
    private readonly TextBlock _espacoLivreTexto = new() { Foreground = Brush("#A6E3A1"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private Action? _cancelarDownload;
    private bool _ocupado;

    public IaModulosWindow()
    {
        _ferramentas = MainWindow.IaTools();
        _gerenciador = new IaGerenciadorModelos(_ferramentas.Root);
        _gerenciadorRuntime = new IaGerenciadorRuntime(_ferramentas.Root);
        _gerenciadorAmbientes = new IaGerenciadorAmbientes(_ferramentas.Root, _ferramentas.Workers);
        _modelosUsuario = new IaModelosUsuario(_ferramentas.Root);
        _motoresPlugaveis = new IaMotoresPlugaveis(_ferramentas.Root);
        _hardwareInfo = IaHardwareDetector.Detectar();
        _cancelar.IsVisible = false;
        Title = "Módulos de IA e modelos — Vektor Lite";
        Width = 960;
        Height = 780;
        MinWidth = 720;
        MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("#11111B");

        _hardwareResumo.Text = _hardwareInfo.Resumo;
        _perfilCombo.ItemsSource = IaHardwareDetector.Perfis.Select(IaHardwareDetector.RotuloPerfil).ToArray();
        _atualizandoPerfil = true;
        int idxPerfil = IaHardwareDetector.Perfis.ToList().IndexOf(_ferramentas.PerfilHardware);
        _perfilCombo.SelectedIndex = idxPerfil >= 0 ? idxPerfil : 0;
        _atualizandoPerfil = false;
        _perfilCombo.SelectionChanged += async (_, _) =>
        {
            if (_atualizandoPerfil || _perfilCombo.SelectedIndex < 0) return;
            string novo = IaHardwareDetector.Perfis[_perfilCombo.SelectedIndex];
            MainWindow.AtualizarConfigIa(c => c.IaPerfilHardware = novo);
            _status.Text = $"✔ Perfil salvo: {IaHardwareDetector.RotuloPerfil(novo)}.";
            await AtualizarListaAsync();
        };
        _filtrarCompativeis.IsCheckedChanged += async (_, _) => await AtualizarListaAsync();

        var hwPainel = new Border
        {
            Background = Brush("#181825"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
        };
        var hwStack = new StackPanel { Spacing = 6 };
        hwStack.Children.Add(new TextBlock { Text = "Hardware detectado e perfil de execução", FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        hwStack.Children.Add(_hardwareResumo);
        var hwLinha = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        hwLinha.Children.Add(_perfilCombo);
        hwLinha.Children.Add(_filtrarCompativeis);
        hwStack.Children.Add(hwLinha);
        hwPainel.Child = hwStack;

        var atualizar = Botao("Atualizar estado", "#45475A");
        atualizar.Click += async (_, _) => await AtualizarListaAsync();
        _restaurarBackup.Click += async (_, _) => await RestaurarBackupAsync();
        var exportarPendrive = Botao("📤 Exportar IAs (pendrive)...", "#313244");
        exportarPendrive.Click += async (_, _) => await ExportarPacoteOfflineAsync();
        var importarPendrive = Botao("📥 Importar IAs (pendrive)...", "#313244");
        importarPendrive.Click += async (_, _) => await ImportarPacoteOfflineAsync();
        var acoesTopo = new WrapPanel { Orientation = Orientation.Horizontal };
        atualizar.Margin = new Thickness(0, 0, 8, 4);
        _restaurarBackup.Margin = new Thickness(0, 0, 8, 4);
        exportarPendrive.Margin = new Thickness(0, 0, 8, 4);
        importarPendrive.Margin = new Thickness(0, 0, 8, 4);
        acoesTopo.Children.Add(atualizar);
        acoesTopo.Children.Add(_restaurarBackup);
        acoesTopo.Children.Add(exportarPendrive);
        acoesTopo.Children.Add(importarPendrive);
        var topo = new StackPanel { Spacing = 8 };
        topo.Children.Add(new TextBlock
        {
            Text = "Módulos opcionais de IA",
            FontSize = 21,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush("#CDD6F4"),
        });
        topo.Children.Add(new TextBlock
        {
            Text = $"Pesos vão para {_gerenciador.PastaModelos}; runtimes vão para {_gerenciadorRuntime.PastaIa}. Pastas já existentes são preservadas. Downloads verificam SHA-256 antes de ativar o módulo.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#A6ADC8"),
        });
        _espacoLivreTexto.Text = $"💾 {IaPacoteOffline.FormatarEspacoLivre(_ferramentas.Root)}";
        topo.Children.Add(_espacoLivreTexto);
        topo.Children.Add(hwPainel);
        topo.Children.Add(acoesTopo);

        _customFinalidade.ItemsSource = new[]
        {
            "Ideação / Texto (.gguf)",
            "Código (.gguf)",
            "Imagem / Capa (.gguf / .safetensors)",
        };
        _customFinalidade.SelectedIndex = 1;
        var consultarHf = Botao("🔍 Consultar arquivos no HF", "#45475A");
        consultarHf.Click += async (_, _) => await ConsultarHuggingFaceAsync();
        var baixarCustom = Botao("⬇ Baixar e adicionar modelo", "#1E66F5");
        baixarCustom.Click += async (_, _) => await BaixarModeloCustomizadoAsync();
        var linhaCustom1 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        linhaCustom1.Children.Add(_customFinalidade);
        linhaCustom1.Children.Add(_customNome);
        var linhaCustom2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        linhaCustom2.Children.Add(consultarHf);
        linhaCustom2.Children.Add(baixarCustom);
        var boxCustom = new Border
        {
            Background = Brush("#1E1E2E"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(13),
        };
        var colCustom = new StackPanel { Spacing = 8 };
        colCustom.Children.Add(new TextBlock
        {
            Text = "Baixe qualquer modelo GGUF/safetensors compatível com o hardware atual (ex.: um modelo 3B/7B leve para notebook de viagem):",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#A6ADC8"),
            FontSize = 12,
        });
        colCustom.Children.Add(linhaCustom1);
        colCustom.Children.Add(_customRepoOuUrl);
        colCustom.Children.Add(_customArquivoHf);
        colCustom.Children.Add(linhaCustom2);
        boxCustom.Child = colCustom;

        var conteudo = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        conteudo.Children.Add(topo);
        conteudo.Children.Add(_catalogoInfo);
        conteudo.Children.Add(_progresso);
        conteudo.Children.Add(_progressoTexto);
        conteudo.Children.Add(_cancelar);
        conteudo.Children.Add(_status);
        conteudo.Children.Add(new TextBlock { Text = "1. Estado dos módulos no Studio", FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        conteudo.Children.Add(_listaResumo);
        conteudo.Children.Add(new Border { Height = 1, Background = Brush("#313244") });
        conteudo.Children.Add(new TextBlock { Text = "2. Runtimes Vulkan para IA de texto e imagem", FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        conteudo.Children.Add(_listaRuntimes);
        conteudo.Children.Add(new Border { Height = 1, Background = Brush("#313244") });
        conteudo.Children.Add(new TextBlock { Text = "3. Ambientes Python, workers e repositórios de IA", FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        conteudo.Children.Add(_listaAmbientes);
        conteudo.Children.Add(new Border { Height = 1, Background = Brush("#313244") });
        conteudo.Children.Add(new TextBlock { Text = "4. Pesos de modelos e snapshots", FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        conteudo.Children.Add(new Border { Height = 1, Background = Brush("#313244") });
        conteudo.Children.Add(_lista);
        conteudo.Children.Add(new Border { Height = 1, Background = Brush("#313244") });
        conteudo.Children.Add(new TextBlock { Text = "5. Outras IAs customizadas (Hugging Face ou URL direta)", FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        conteudo.Children.Add(boxCustom);
        conteudo.Children.Add(_listaCustom);
        conteudo.Children.Add(new Border { Height = 1, Background = Brush("#313244") });
        conteudo.Children.Add(new TextBlock { Text = "6. Motores plugáveis: 3D, Voz e Áudio (ia-motores-3d.json)", FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
        conteudo.Children.Add(CriarPainelPlugaveis());
        conteudo.Children.Add(_listaPlugaveis);

        Content = new ScrollViewer
        {
            Content = conteudo,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        Opened += async (_, _) => await AtualizarListaAsync();
        _cancelar.Click += (_, _) => _cancelarDownload?.Invoke();
        Closed += (_, _) => _cancelarDownload?.Invoke();
    }

    private Task AtualizarListaAsync()
    {
        _ferramentas = MainWindow.IaTools();
        _espacoLivreTexto.Text = $"💾 {IaPacoteOffline.FormatarEspacoLivre(_ferramentas.Root)}";
        _listaResumo.Children.Clear();
        _lista.Children.Clear();
        _listaRuntimes.Children.Clear();
        _listaAmbientes.Children.Clear();
        _listaCustom.Children.Clear();
        _listaPlugaveis.Children.Clear();

        string perfilEfetivo = _ferramentas.PerfilHardware == "auto" ? _hardwareInfo.PerfilRecomendado : _ferramentas.PerfilHardware;
        bool filtrar = _filtrarCompativeis.IsChecked == true;

        IReadOnlyList<IaModuloDisponibilidade> resumo = IaModulosStatus.Avaliar(_ferramentas);
        foreach (IaModuloDisponibilidade m in resumo)
        {
            var cartaoMod = new Border
            {
                Background = Brush("#1E1E2E"),
                BorderBrush = Brush(m.Pronto ? "#40A02B" : "#313244"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8),
            };
            var linhaMod = new StackPanel { Spacing = 3 };
            linhaMod.Children.Add(new TextBlock
            {
                Text = $"{(m.Pronto ? "✔ PRONTO" : "○ OPCIONAL AUSENTE")} — {m.Nome}",
                FontSize = 13,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush(m.Pronto ? "#A6E3A1" : "#CDD6F4"),
            });
            linhaMod.Children.Add(new TextBlock
            {
                Text = $"{m.Detalhe} · hardware: {m.Hardware} · licença: {m.Licenca}",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#A6ADC8"),
                FontSize = 11,
            });
            cartaoMod.Child = linhaMod;
            _listaResumo.Children.Add(cartaoMod);
        }
        foreach (EstadoPacoteRuntimeIa estado in _gerenciadorRuntime.Listar())
        {
            string rotulo = estado.Estado switch
            {
                EstadoRuntimeIa.Instalado => "INSTALADO E GERENCIADO",
                EstadoRuntimeIa.Externo => "DETECTADO (preservado; instalação externa)",
                EstadoRuntimeIa.Invalido => "PASTA EXISTENTE / INCOMPLETA (preservada)",
                _ => "NÃO INSTALADO",
            };
            var cartaoRuntime = new Border
            {
                Background = Brush("#1E1E2E"), BorderBrush = Brush("#313244"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(13),
            };
            var colunaRuntime = new StackPanel { Spacing = 5 };
            colunaRuntime.Children.Add(new TextBlock { Text = estado.Pacote.Nome, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
            colunaRuntime.Children.Add(new TextBlock
            {
                Text = $"{estado.Pacote.Categoria} · {rotulo} · licença: {estado.Pacote.Licenca}",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#A6ADC8"), FontSize = 12,
            });
            colunaRuntime.Children.Add(new TextBlock
            {
                Text = $"Origem: {estado.Pacote.Repositorio} · revisão: {estado.Pacote.Revisao} · destino: {estado.Pacote.Diretorio}",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#7F849C"), FontSize = 11,
            });
            var botoesRuntime = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var instalarRuntime = Botao("Baixar / instalar", "#1E66F5");
            instalarRuntime.Click += async (_, _) => await InstalarRuntimeAsync(estado.Pacote);
            instalarRuntime.IsEnabled = !_ocupado && estado.Estado == EstadoRuntimeIa.Ausente;
            var verificarRuntime = Botao("Verificar", "#45475A");
            verificarRuntime.Click += async (_, _) => await VerificarRuntimeAsync(estado.Pacote);
            verificarRuntime.IsEnabled = !_ocupado && estado.Estado is EstadoRuntimeIa.Instalado or EstadoRuntimeIa.Externo or EstadoRuntimeIa.Invalido;
            var removerRuntime = Botao("Remover runtime", "#7F1D2D");
            removerRuntime.Click += async (_, _) => await RemoverRuntimeAsync(estado.Pacote);
            removerRuntime.IsEnabled = !_ocupado && estado.Estado == EstadoRuntimeIa.Instalado;
            botoesRuntime.Children.Add(instalarRuntime);
            botoesRuntime.Children.Add(verificarRuntime);
            botoesRuntime.Children.Add(removerRuntime);
            colunaRuntime.Children.Add(botoesRuntime);
            cartaoRuntime.Child = colunaRuntime;
            _listaRuntimes.Children.Add(cartaoRuntime);
        }
        foreach (EstadoPacoteAmbienteIa estado in _gerenciadorAmbientes.Listar())
        {
            if (filtrar && !AmbienteCompativel(estado.Pacote, perfilEfetivo)) continue;
            string rotulo = estado.Estado switch
            {
                EstadoAmbienteIa.Instalado => "INSTALADO E GERENCIADO",
                EstadoAmbienteIa.Externo => "DETECTADO (preservado; instalação externa)",
                EstadoAmbienteIa.Invalido => "PASTA EXISTENTE / INCOMPLETA (preservada)",
                _ => "NÃO INSTALADO",
            };
            string tamAmb = estado.Pacote.TamanhoEstimadoBytes is { } bytesAmb ? FormatarBytes(bytesAmb) : "sob demanda";
            var cartaoAmb = new Border
            {
                Background = Brush("#1E1E2E"), BorderBrush = Brush("#313244"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(13),
            };
            var colunaAmb = new StackPanel { Spacing = 5 };
            colunaAmb.Children.Add(new TextBlock { Text = estado.Pacote.Nome, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Brush("#CDD6F4") });
            colunaAmb.Children.Add(new TextBlock
            {
                Text = $"{estado.Pacote.Categoria} ({estado.Pacote.Tipo}) · {rotulo} · hardware: {estado.Pacote.Hardware} · est.: {tamAmb} · licença: {estado.Pacote.Licenca}",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#A6ADC8"), FontSize = 12,
            });
            colunaAmb.Children.Add(new TextBlock
            {
                Text = $"Origem: {estado.Pacote.Repositorio} · revisão: {estado.Pacote.Revisao} · destino: {estado.Pacote.Diretorio}",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#7F849C"), FontSize = 11,
            });
            var botoesAmb = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var instalarAmb = Botao("Instalar / preparar", "#1E66F5");
            instalarAmb.Click += async (_, _) => await InstalarAmbienteAsync(estado.Pacote);
            instalarAmb.IsEnabled = !_ocupado && estado.Estado == EstadoAmbienteIa.Ausente;
            var verificarAmb = Botao("Verificar", "#45475A");
            verificarAmb.Click += async (_, _) => await VerificarAmbienteAsync(estado.Pacote);
            verificarAmb.IsEnabled = !_ocupado && estado.Estado != EstadoAmbienteIa.Ausente;
            var removerAmb = Botao("Remover módulo", "#7F1D2D");
            removerAmb.Click += async (_, _) => await RemoverAmbienteAsync(estado.Pacote);
            removerAmb.IsEnabled = !_ocupado && estado.Estado == EstadoAmbienteIa.Instalado;
            botoesAmb.Children.Add(instalarAmb);
            botoesAmb.Children.Add(verificarAmb);
            botoesAmb.Children.Add(removerAmb);
            colunaAmb.Children.Add(botoesAmb);
            cartaoAmb.Child = colunaAmb;
            _listaAmbientes.Children.Add(cartaoAmb);
        }

        foreach (EstadoPacoteModeloIa estado in _gerenciador.Listar())
        {
            if (filtrar && !ModeloCompativel(estado.Pacote, perfilEfetivo)) continue;
            string infoQtd = estado.Pacote.EhSnapshot ? "snapshot" : $"{estado.ArquivosPresentes}/{estado.Pacote.Arquivos.Count} arquivos";
            string rotulo = estado.Estado switch
            {
                EstadoPacoteIa.Instalado => "PRESENTE",
                EstadoPacoteIa.Parcial => $"PARCIAL — {infoQtd}",
                EstadoPacoteIa.Invalido => "DIVERGENTE",
                _ => "NÃO INSTALADO",
            };
            string grupoTxt = string.IsNullOrWhiteSpace(estado.Pacote.GrupoModulo) ? "" : $" · módulo: {estado.Pacote.GrupoModulo}";
            string hwTxt = string.IsNullOrWhiteSpace(estado.Pacote.Hardware) ? "" : $" · hardware: {estado.Pacote.Hardware}";
            string tamTxt = estado.Pacote.TamanhoEstimadoBytes is { } bMod ? $" · est.: {FormatarBytes(bMod)}" : "";
            var cartao = new Border
            {
                Background = Brush("#1E1E2E"),
                BorderBrush = Brush("#313244"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(13),
            };
            var coluna = new StackPanel { Spacing = 5 };
            coluna.Children.Add(new TextBlock
            {
                Text = estado.Pacote.Nome,
                FontSize = 15,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush("#CDD6F4"),
            });
            coluna.Children.Add(new TextBlock
            {
                Text = $"{estado.Pacote.Categoria}{grupoTxt} · {rotulo}{hwTxt}{tamTxt} · licença: {estado.Pacote.Licenca}",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#A6ADC8"),
                FontSize = 12,
            });
            coluna.Children.Add(new TextBlock
            {
                Text = $"Origem: {estado.Pacote.Repositorio} · revisão: {estado.Pacote.Revisao} · modo: {(estado.Pacote.EhSnapshot ? "snapshot Hugging Face" : "arquivo(s)")}",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#7F849C"),
                FontSize = 11,
            });
            var botoes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var instalar = Botao("Baixar / instalar", "#1E66F5");
            instalar.Click += async (_, _) => await InstalarAsync(estado.Pacote);
            var verificar = Botao("Verificar", "#45475A");
            verificar.Click += async (_, _) => await VerificarAsync(estado.Pacote);
            var remover = Botao("Remover pesos", "#7F1D2D");
            remover.Click += async (_, _) => await RemoverAsync(estado.Pacote);
            bool instalado = estado.Estado is EstadoPacoteIa.Instalado or EstadoPacoteIa.Parcial;
            instalar.IsEnabled = !_ocupado && estado.Estado != EstadoPacoteIa.Instalado;
            verificar.IsEnabled = !_ocupado && instalado;
            remover.IsEnabled = !_ocupado && instalado;
            botoes.Children.Add(instalar);
            botoes.Children.Add(verificar);
            botoes.Children.Add(remover);
            coluna.Children.Add(botoes);
            cartao.Child = coluna;
            _lista.Children.Add(cartao);
        }
        foreach (EstadoModeloUsuarioIa custom in _modelosUsuario.Listar())
        {
            var card = new Border
            {
                Background = Brush("#1E1E2E"),
                BorderBrush = Brush("#313244"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
            };
            var stack = new StackPanel { Spacing = 4 };
            stack.Children.Add(new TextBlock
            {
                Text = $"{custom.Modelo.Nome} ({(custom.Presente ? "PRESENTE" : "ARQUIVO AUSENTE")})",
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush("#CDD6F4"),
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"Finalidade: {custom.Modelo.Finalidade} · arquivo: {custom.Modelo.ArquivoRelativo} · {FormatarBytes(custom.Modelo.TamanhoBytes)} · origem: {custom.Modelo.Repositorio}",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#A6ADC8"),
                FontSize = 12,
            });
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var ativar = Botao("✔ Ativar para esta etapa", "#1E66F5");
            ativar.IsEnabled = !_ocupado && custom.Presente;
            ativar.Click += async (_, _) => await AtivarModeloCustomizadoAsync(custom.Modelo);
            var remover = Botao("Remover", "#7F1D2D");
            remover.IsEnabled = !_ocupado;
            remover.Click += async (_, _) => await RemoverModeloCustomizadoAsync(custom.Modelo);
            btns.Children.Add(ativar);
            btns.Children.Add(remover);
            stack.Children.Add(btns);
            card.Child = stack;
            _listaCustom.Children.Add(card);
        }

        AtualizarListaPlugaveis();

        int prontos = resumo.Count(r => r.Pronto);
        IReadOnlyList<BackupModuloIaInfo> backups = AtualizarLite.ListarBackupsIa(_ferramentas.Root);
        _restaurarBackup.IsEnabled = !_ocupado && backups.Count > 0;
        _catalogoInfo.Text = $"{prontos}/{resumo.Count} módulos prontos · {_gerenciadorRuntime.Listar().Count} runtimes Vulkan · {_gerenciadorAmbientes.Listar().Count} ambientes/workers · {_gerenciador.Listar().Count} pesos/snapshots · {backups.Count} backup(s) de rollback.";
        return Task.CompletedTask;
    }

    private async Task InstalarAmbienteAsync(PacoteAmbienteIa pacote)
    {
        if (_ocupado) return;
        long? tamanho;
        try
        {
            _ocupado = true;
            _status.Text = $"Consultando {pacote.Nome}…";
            tamanho = await _gerenciadorAmbientes.EstimarTamanhoAsync(pacote.Id);
        }
        catch (Exception ex)
        {
            _ocupado = false;
            _status.Text = $"Não consegui consultar o módulo: {ex.Message}";
            await AtualizarListaAsync();
            return;
        }
        _ocupado = false;
        string tamanhoTexto = tamanho is { } bytes ? FormatarBytes(bytes) : "tamanho variável (pip/git)";
        bool confirmou = await ConfirmarAsync("Instalar ambiente / módulo IA",
            $"Instalar {pacote.Nome}?\n\nHardware: {pacote.Hardware}\nTamanho estimado: {tamanhoTexto}\nLicença: {pacote.Licenca}\nOrigem: {pacote.Repositorio} ({pacote.Revisao})\n\nPastas existentes não são sobrescritas e arquivos do jogo não são tocados.",
            "Instalar");
        if (!confirmou) return;

        _ocupado = true;
        _progresso.IsVisible = true;
        _cancelar.IsVisible = true;
        using var cancelamento = new CancellationTokenSource();
        _cancelarDownload = cancelamento.Cancel;
        _progresso.IsIndeterminate = pacote.Tipo == "venv";
        _progresso.Value = 0;
        _progressoTexto.Text = $"Preparando {pacote.Nome}…";
        await AtualizarListaAsync();
        var progresso = new Progress<ProgressoDownloadIa>(p =>
        {
            _progressoTexto.Text = $"{p.Arquivo}{(p.BytesTotais is { } t and > 0 ? $" — {FormatarBytes(p.BytesRecebidos)} / {FormatarBytes(t)}" : "")}";
            if (p.BytesTotais is > 0)
            {
                _progresso.IsIndeterminate = false;
                _progresso.Value = Math.Clamp(p.BytesRecebidos * 100d / p.BytesTotais.Value, 0, 100);
            }
        });
        try
        {
            await _gerenciadorAmbientes.InstalarAsync(pacote.Id, progresso, cancelamento.Token);
            _status.Text = $"Módulo preparado: {pacote.Nome}.";
        }
        catch (OperationCanceledException) { _status.Text = "Instalação cancelada pelo usuário."; }
        catch (Exception ex) { _status.Text = $"Instalação do módulo interrompida: {ex.Message}"; }
        finally
        {
            _ocupado = false;
            _progresso.IsVisible = false;
            _cancelar.IsVisible = false;
            _progressoTexto.Text = "";
            _cancelarDownload = null;
            await AtualizarListaAsync();
        }
    }

    private async Task VerificarAmbienteAsync(PacoteAmbienteIa pacote)
    {
        if (_ocupado) return;
        _ocupado = true;
        _status.Text = $"Verificando {pacote.Nome}…";
        try
        {
            EstadoPacoteAmbienteIa estado = await _gerenciadorAmbientes.VerificarAsync(pacote.Id);
            _status.Text = estado.Estado switch
            {
                EstadoAmbienteIa.Instalado => $"Módulo gerenciado íntegro: {pacote.Nome}.",
                EstadoAmbienteIa.Externo => $"Instalação externa detectada e preservada: {pacote.Nome}.",
                EstadoAmbienteIa.Invalido => $"Instalação incompleta ou divergente (preservada): {pacote.Nome}.",
                _ => $"Módulo ausente: {pacote.Nome}.",
            };
        }
        catch (Exception ex) { _status.Text = $"Falha ao verificar o módulo: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task RemoverAmbienteAsync(PacoteAmbienteIa pacote)
    {
        if (_ocupado) return;
        bool confirmou = await ConfirmarAsync("Remover módulo",
            $"Remover os arquivos gerenciados deste módulo?\n\n{pacote.Nome}\n\nArquivos externos ou modificados e assets de jogos são preservados.",
            "Remover");
        if (!confirmou) return;
        _ocupado = true;
        try
        {
            if (pacote.Tipo is "workers" or "repo")
            {
                string destinoAmb = pacote.Tipo == "workers"
                    ? _ferramentas.Workers
                    : Path.Combine(_ferramentas.Root, pacote.Diretorio.Replace('/', Path.DirectorySeparatorChar));
                if (Directory.Exists(destinoAmb) && Directory.EnumerateFileSystemEntries(destinoAmb).Any())
                    AtualizarLite.BackupModuloIa(_ferramentas.Root, pacote.Id, destinoAmb);
            }
            IReadOnlyList<string> preservados = await _gerenciadorAmbientes.RemoverAsync(pacote.Id);
            _status.Text = preservados.Count == 0
                ? $"Módulo removido: {pacote.Nome}."
                : $"Módulo removido; itens preservados: {string.Join(", ", preservados)}.";
        }
        catch (Exception ex) { _status.Text = $"Falha ao remover módulo: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task InstalarRuntimeAsync(PacoteRuntimeIa pacote)
    {
        if (_ocupado) return;
        long? tamanho;
        try
        {
            _ocupado = true;
            _status.Text = $"Consultando {pacote.Nome}…";
            tamanho = await _gerenciadorRuntime.EstimarTamanhoAsync(pacote.Id);
        }
        catch (Exception ex)
        {
            _ocupado = false;
            _status.Text = $"Não consegui consultar o runtime: {ex.Message}";
            await AtualizarListaAsync();
            return;
        }
        _ocupado = false;
        string tamanhoTexto = tamanho is { } bytes ? FormatarBytes(bytes) : "não informado pelo servidor";
        string aviso = tamanho is null ? "\n\nConfira o espaço livre antes de continuar." : "";
        bool confirmou = await ConfirmarAsync("Instalar runtime IA",
            $"Baixar e instalar {pacote.Nome}?\n\nTamanho: {tamanhoTexto}\nLicença: {pacote.Licenca}\nOrigem: {pacote.Repositorio} ({pacote.Revisao}){aviso}\n\nO arquivo é verificado por SHA-256; pastas existentes não serão sobrescritas.",
            "Baixar e instalar");
        if (!confirmou) return;

        _ocupado = true;
        _progresso.IsVisible = true;
        _cancelar.IsVisible = true;
        using var cancelamento = new CancellationTokenSource();
        _cancelarDownload = cancelamento.Cancel;
        _progresso.IsIndeterminate = false;
        _progresso.Value = 0;
        _progressoTexto.Text = "Baixando runtime…";
        await AtualizarListaAsync();
        var progresso = new Progress<ProgressoDownloadIa>(p =>
        {
            _progressoTexto.Text = $"{Path.GetFileName(p.Arquivo)} — {FormatarBytes(p.BytesRecebidos)}{(p.BytesTotais is { } total ? " / " + FormatarBytes(total) : "")}";
            if (p.BytesTotais is > 0) _progresso.Value = Math.Clamp(p.BytesRecebidos * 100d / p.BytesTotais.Value, 0, 100);
            else _progresso.IsIndeterminate = true;
        });
        try
        {
            await _gerenciadorRuntime.InstalarAsync(pacote.Id, progresso, cancelamento.Token);
            _status.Text = $"Runtime instalado e verificado: {pacote.Nome}.";
        }
        catch (OperationCanceledException) { _status.Text = "Instalação cancelada; o download parcial foi mantido para retomada."; }
        catch (Exception ex) { _status.Text = $"Instalação do runtime interrompida: {ex.Message}"; }
        finally
        {
            _ocupado = false;
            _progresso.IsVisible = false;
            _cancelar.IsVisible = false;
            _progressoTexto.Text = "";
            _cancelarDownload = null;
            await AtualizarListaAsync();
        }
    }

    private async Task VerificarRuntimeAsync(PacoteRuntimeIa pacote)
    {
        if (_ocupado) return;
        _ocupado = true;
        _status.Text = $"Verificando {pacote.Nome}…";
        try
        {
            EstadoPacoteRuntimeIa estado = await _gerenciadorRuntime.VerificarAsync(pacote.Id);
            _status.Text = estado.Estado switch
            {
                EstadoRuntimeIa.Instalado => $"Runtime e {estado.Arquivos} arquivos verificados por SHA-256: {pacote.Nome}.",
                EstadoRuntimeIa.Externo => $"O executável existe numa instalação externa. Não foi alterada: {pacote.Nome}.",
                EstadoRuntimeIa.Invalido => $"Instalação incompleta ou divergente; arquivos preservados: {pacote.Nome}.",
                _ => $"Runtime ausente: {pacote.Nome}.",
            };
        }
        catch (Exception ex) { _status.Text = $"Falha ao verificar o runtime: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task RemoverRuntimeAsync(PacoteRuntimeIa pacote)
    {
        if (_ocupado) return;
        bool confirmou = await ConfirmarAsync("Remover runtime",
            $"Remover os arquivos deste runtime instalados pelo catálogo e ainda iguais aos originais, incluindo o ZIP verificado do cache?\n\n{pacote.Nome}\n\nArquivos modificados ou adicionados serão preservados.",
            "Remover runtime");
        if (!confirmou) return;
        _ocupado = true;
        try
        {
            string destinoRt = Path.Combine(_ferramentas.Root, pacote.Diretorio.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(destinoRt) && Directory.EnumerateFileSystemEntries(destinoRt).Any())
                AtualizarLite.BackupModuloIa(_ferramentas.Root, pacote.Id, destinoRt);
            IReadOnlyList<string> preservados = await _gerenciadorRuntime.RemoverAsync(pacote.Id);
            _status.Text = preservados.Count == 0
                ? $"Runtime removido: {pacote.Nome}."
                : $"Runtime removido; arquivos diferentes ou adicionais preservados: {string.Join(", ", preservados)}.";
        }
        catch (Exception ex) { _status.Text = $"Falha ao remover runtime: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task RestaurarBackupAsync()
    {
        if (_ocupado) return;
        IReadOnlyList<BackupModuloIaInfo> backups = AtualizarLite.ListarBackupsIa(_ferramentas.Root);
        BackupModuloIaInfo? ultimo = backups.Count > 0 ? backups[0] : null;
        if (ultimo == null)
        {
            _status.Text = "Nenhum backup de módulo de IA disponível para restauração.";
            return;
        }
        bool confirmou = await ConfirmarAsync("Restaurar backup de módulo IA",
            $"Restaurar o backup mais recente do módulo '{ultimo.Id}' ({ultimo.Nome}, {ultimo.QuantidadeArquivos} arquivo(s))?\n\nAssets e arquivos de projetos nunca são alterados.",
            "Restaurar");
        if (!confirmou) return;
        _ocupado = true;
        try
        {
            BackupModuloIaInfo rest = AtualizarLite.RestaurarModuloIa(_ferramentas.Root, ultimo.Id, nomeBackup: ultimo.Nome);
            _status.Text = $"↩ Backup restaurado para '{rest.Id}' ({rest.QuantidadeArquivos} arquivo(s)).";
        }
        catch (Exception ex) { _status.Text = $"Falha ao restaurar backup: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task InstalarAsync(PacoteModeloIa pacote)
    {
        if (_ocupado) return;
        long? tamanho;
        try
        {
            _ocupado = true;
            _status.Text = "Consultando o tamanho no servidor…";
            tamanho = await _gerenciador.EstimarTamanhoAsync(pacote.Id);
        }
        catch (Exception ex)
        {
            _status.Text = $"Não consegui consultar o pacote: {ex.Message}";
            _ocupado = false;
            await AtualizarListaAsync();
            return;
        }
        _ocupado = false;
        string tamanhoTexto = tamanho is { } bytes ? FormatarBytes(bytes) : "não informado pelo servidor";
        string avisoAceite = pacote.RequerAceite
            ? "\n\nConfirme que você já aceitou a licença na página do modelo no Hugging Face."
            : "";
        string avisoTamanho = tamanho is null
            ? "\n\nO servidor não divulgou o tamanho. O progresso real será mostrado durante o download; confira o espaço livre antes de continuar."
            : "";
        bool confirmou = await ConfirmarAsync("Instalar pesos", $"Baixar {pacote.Nome}?\n\nTamanho: {tamanhoTexto}\nLicença: {pacote.Licenca}\nOrigem: {pacote.Repositorio}{avisoAceite}{avisoTamanho}\n\nO download é opcional. Os arquivos do jogo não serão alterados.", "Baixar e instalar");
        if (!confirmou) return;

        _ocupado = true;
        _progresso.IsVisible = true;
        _cancelar.IsVisible = true;
        using var cancelamento = new CancellationTokenSource();
        _cancelarDownload = cancelamento.Cancel;
        _progresso.IsIndeterminate = false;
        _progresso.Value = 0;
        _progressoTexto.Text = "Iniciando download…";
        await AtualizarListaAsync();
        var progresso = new Progress<ProgressoDownloadIa>(p =>
        {
            _progressoTexto.Text = $"{Path.GetFileName(p.Arquivo)} — {FormatarBytes(p.BytesRecebidos)}{(p.BytesTotais is { } total ? " / " + FormatarBytes(total) : "")}";
            if (p.BytesTotais is > 0) _progresso.Value = Math.Clamp(p.BytesRecebidos * 100d / p.BytesTotais.Value, 0, 100);
            else _progresso.IsIndeterminate = true;
        });
        try
        {
            await _gerenciador.InstalarAsync(pacote.Id, aceiteConfirmado: pacote.RequerAceite, progresso, cancelamento.Token);
            _status.Text = $"Instalado e verificado: {pacote.Nome}.";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Download cancelado. O arquivo parcial foi mantido para retomada.";
        }
        catch (Exception ex)
        {
            _status.Text = $"Instalação interrompida: {ex.Message}";
        }
        finally
        {
            _ocupado = false;
            _progresso.IsVisible = false;
            _cancelar.IsVisible = false;
            _progressoTexto.Text = "";
            _cancelarDownload = null;
            await AtualizarListaAsync();
        }
    }

    private async Task VerificarAsync(PacoteModeloIa pacote)
    {
        if (_ocupado) return;
        _ocupado = true;
        _status.Text = $"Conferindo SHA-256 de {pacote.Nome}…";
        try
        {
            EstadoPacoteModeloIa estado = await _gerenciador.VerificarAsync(pacote.Id);
            _status.Text = estado.Estado switch
            {
                EstadoPacoteIa.Instalado => $"SHA-256 correto: {pacote.Nome}.",
                EstadoPacoteIa.Invalido => $"Um ou mais arquivos não correspondem ao catálogo. Foram preservados: {pacote.Nome}.",
                EstadoPacoteIa.Parcial => $"Pacote incompleto: {estado.ArquivosPresentes}/{pacote.Arquivos.Count} arquivo(s).",
                _ => "Nenhum arquivo instalado.",
            };
        }
        catch (Exception ex) { _status.Text = $"Falha ao verificar: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task RemoverAsync(PacoteModeloIa pacote)
    {
        if (_ocupado) return;
        bool confirmou = await ConfirmarAsync("Remover pesos", $"Remover somente os arquivos deste pacote que ainda conferem com o hash do catálogo?\n\n{pacote.Nome}\n\nArquivos modificados serão preservados. Os resultados e assets dos jogos não serão tocados.", "Remover pesos");
        if (!confirmou) return;
        _ocupado = true;
        try
        {
            IReadOnlyList<string> preservados = await _gerenciador.RemoverAsync(pacote.Id);
            _status.Text = preservados.Count == 0
                ? $"Pesos removidos: {pacote.Nome}."
                : $"Pesos correspondentes removidos; arquivos divergentes preservados: {string.Join(", ", preservados)}.";
        }
        catch (Exception ex) { _status.Text = $"Falha ao remover: {ex.Message}"; }
        finally { _ocupado = false; await AtualizarListaAsync(); }
    }

    private async Task<bool> ConfirmarAsync(string titulo, string mensagem, string aceitar)
    {
        var janela = new Window
        {
            Title = titulo,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            MinHeight = 190,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#181825"),
        };
        var caixa = new StackPanel { Margin = new Thickness(18), Spacing = 14 };
        caixa.Children.Add(new TextBlock { Text = mensagem, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#CDD6F4") });
        var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var nao = Botao("Cancelar", "#45475A");
        nao.Click += (_, _) => janela.Close(false);
        var sim = Botao(aceitar, "#1E66F5");
        sim.Click += (_, _) => janela.Close(true);
        botoes.Children.Add(nao);
        botoes.Children.Add(sim);
        caixa.Children.Add(botoes);
        janela.Content = caixa;
        return await janela.ShowDialog<bool>(this);
    }

    private static Button Botao(string texto, string fundo) => new()
    {
        Content = texto,
        Padding = new Thickness(11, 7),
        Background = Brush(fundo),
        Foreground = Brush("#FFFFFF"),
        CornerRadius = new CornerRadius(5),
    };

    private static SolidColorBrush Brush(string cor) => new(Color.Parse(cor));

    private static string FormatarBytes(long bytes)
    {
        string[] unidades = ["B", "KiB", "MiB", "GiB", "TiB"];
        double valor = bytes;
        int i = 0;
        while (valor >= 1024 && i < unidades.Length - 1) { valor /= 1024; i++; }
        return $"{valor:0.##} {unidades[i]}";
    }

    private static bool AmbienteCompativel(PacoteAmbienteIa p, string perfil)
    {
        if (p.Id == "env.python-rocm-312") return perfil == "rocm";
        if (p.Id == "env.python-cuda-312") return perfil == "cuda";
        if (p.Id == "env.python-gpu-cpu-312") return perfil is "cpu" or "vulkan";
        if (p.Id is "repo.sf3d" or "repo.hunyuan3d-2") return perfil is "rocm" or "cuda" or "cpu";
        return true;
    }

    private static bool ModeloCompativel(PacoteModeloIa p, string perfil)
    {
        if (perfil == "cpu")
        {
            if (p.Id is "texto.qwen25-coder-14b" or "texto.qwen3-coder-30b" or "imagem.flux1-schnell-q4")
                return false;
        }
        return true;
    }

    private string FinalidadeSelecionada() => _customFinalidade.SelectedIndex switch
    {
        0 => IaModelosUsuario.FinalidadeTexto,
        2 => IaModelosUsuario.FinalidadeImagem,
        _ => IaModelosUsuario.FinalidadeCodigo,
    };

    private async Task ConsultarHuggingFaceAsync()
    {
        if (_ocupado) return;
        string entrada = _customRepoOuUrl.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(entrada))
        {
            _status.Text = "Informe o repositório Hugging Face (ex.: Qwen/Qwen2.5-Coder-7B-Instruct-GGUF) ou URL HTTPS.";
            return;
        }
        if (entrada.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            (entrada.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !entrada.StartsWith("https://huggingface.co/", StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = "URL direta informada: clique direto em 'Baixar e adicionar modelo'.";
            return;
        }

        _ocupado = true;
        _status.Text = $"Consultando arquivos em '{entrada}' no Hugging Face...";
        try
        {
            _arquivosHfEncontrados = await IaModelosUsuario.ListarArquivosHuggingFaceAsync(entrada);
            if (_arquivosHfEncontrados.Count == 0)
            {
                _customArquivoHf.IsVisible = false;
                _status.Text = $"Nenhum arquivo .gguf ou .safetensors encontrado em '{entrada}'.";
            }
            else
            {
                _customArquivoHf.ItemsSource = _arquivosHfEncontrados
                    .Select(a => $"{a.Caminho} ({FormatarBytes(a.TamanhoBytes)})")
                    .ToArray();
                _customArquivoHf.SelectedIndex = 0;
                _customArquivoHf.IsVisible = true;
                _status.Text = $"{_arquivosHfEncontrados.Count} arquivo(s) encontrado(s). Escolha o arquivo e clique em 'Baixar e adicionar modelo'.";
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        {
            _status.Text = "✖ Falha ao consultar Hugging Face: " + ex.Message;
        }
        finally
        {
            _ocupado = false;
        }
    }

    private async Task BaixarModeloCustomizadoAsync()
    {
        if (_ocupado) return;
        string entrada = _customRepoOuUrl.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(entrada))
        {
            _status.Text = "Informe o repositório Hugging Face (e consulte os arquivos) ou uma URL HTTPS direta.";
            return;
        }

        string url;
        string nomeArquivo;
        string? shaEsperado = null;
        string? repo = null;
        long? tamanho = null;

        if (entrada.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !entrada.StartsWith("https://huggingface.co/", StringComparison.OrdinalIgnoreCase))
        {
            url = entrada;
            nomeArquivo = Path.GetFileName(new Uri(url).AbsolutePath);
        }
        else if (_customArquivoHf.IsVisible && _customArquivoHf.SelectedIndex >= 0 && _customArquivoHf.SelectedIndex < _arquivosHfEncontrados.Count)
        {
            ArquivoRemotoHf esc = _arquivosHfEncontrados[_customArquivoHf.SelectedIndex];
            url = esc.UrlDownload;
            nomeArquivo = Path.GetFileName(esc.Caminho);
            shaEsperado = esc.Sha256;
            repo = entrada;
            tamanho = esc.TamanhoBytes;
        }
        else
        {
            await ConsultarHuggingFaceAsync();
            return;
        }

        string finalidade = FinalidadeSelecionada();
        string nomeAmigavel = string.IsNullOrWhiteSpace(_customNome.Text)
            ? Path.GetFileNameWithoutExtension(nomeArquivo)
            : _customNome.Text.Trim();
        string tamTxt = tamanho is { } b ? FormatarBytes(b) : "não informado pelo servidor";
        bool confirmou = await ConfirmarAsync("Baixar modelo customizado",
            $"Baixar {nomeArquivo}?\n\nFinalidade: {finalidade}\nTamanho: {tamTxt}\nOrigem: {url}\n\nSerá salvo em modelos/custom e nenhum arquivo de projeto será alterado.",
            "Baixar e registrar");
        if (!confirmou) return;

        _ocupado = true;
        _progresso.IsVisible = true;
        _cancelar.IsVisible = true;
        using var cancelamento = new CancellationTokenSource();
        _cancelarDownload = cancelamento.Cancel;
        _progresso.IsIndeterminate = false;
        _progresso.Value = 0;
        _progressoTexto.Text = "Iniciando download do modelo customizado…";
        await AtualizarListaAsync();
        var progresso = new Progress<ProgressoDownloadIa>(p =>
        {
            _progressoTexto.Text = $"{p.Arquivo} — {FormatarBytes(p.BytesRecebidos)}{(p.BytesTotais is { } total ? " / " + FormatarBytes(total) : "")}";
            if (p.BytesTotais is > 0) _progresso.Value = Math.Clamp(p.BytesRecebidos * 100d / p.BytesTotais.Value, 0, 100);
            else _progresso.IsIndeterminate = true;
        });

        try
        {
            ModeloUsuarioIa adicionado = await _modelosUsuario.BaixarERegistrarAsync(
                nomeAmigavel, finalidade, url, nomeArquivo, repo, shaEsperado, progresso, cancelamento.Token);
            _status.Text = $"✔ Modelo '{adicionado.Nome}' baixado e registrado em {adicionado.ArquivoRelativo}.";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Download cancelado; o arquivo parcial foi mantido para retomada.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            _status.Text = "✖ Falha ao baixar modelo customizado: " + ex.Message;
        }
        finally
        {
            _ocupado = false;
            _progresso.IsVisible = false;
            _cancelar.IsVisible = false;
            _progressoTexto.Text = "";
            _cancelarDownload = null;
            await AtualizarListaAsync();
        }
    }

    private async Task AtivarModeloCustomizadoAsync(ModeloUsuarioIa modelo)
    {
        MainWindow.AtualizarConfigIa(c =>
        {
            switch (modelo.Finalidade)
            {
                case IaModelosUsuario.FinalidadeTexto:
                    c.IaModeloTexto = modelo.ArquivoRelativo;
                    break;
                case IaModelosUsuario.FinalidadeCodigo:
                    c.IaModeloCodigo = modelo.ArquivoRelativo;
                    break;
                case IaModelosUsuario.FinalidadeImagem:
                    c.IaModeloImagem = modelo.ArquivoRelativo;
                    break;
            }
        });
        _status.Text = $"✔ Modelo '{modelo.Nome}' definido como ativo para '{modelo.Finalidade}'.";
        await AtualizarListaAsync();
    }

    private async Task RemoverModeloCustomizadoAsync(ModeloUsuarioIa modelo)
    {
        if (_ocupado) return;
        bool confirmou = await ConfirmarAsync("Remover modelo customizado",
            $"Remover '{modelo.Nome}' ({modelo.ArquivoRelativo})?\n\nSe o arquivo foi alterado manualmente, ele será preservado.",
            "Remover");
        if (!confirmou) return;
        _ocupado = true;
        try
        {
            bool apagado = await _modelosUsuario.RemoverAsync(modelo.Id);
            _status.Text = apagado
                ? $"Modelo customizado removido: {modelo.Nome}."
                : $"Registro removido; arquivo divergente preservado no disco: {modelo.ArquivoRelativo}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = "✖ Falha ao remover modelo customizado: " + ex.Message;
        }
        finally
        {
            _ocupado = false;
            await AtualizarListaAsync();
        }
    }

    private async Task ExportarPacoteOfflineAsync()
    {
        if (_ocupado) return;
        IReadOnlyList<IStorageFolder> pastas = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Escolha a pasta do pendrive / destino offline para exportar os modelos de IA",
            AllowMultiple = false,
        });
        if (pastas.Count == 0 || pastas[0].TryGetLocalPath() is not { } destino) return;

        _ocupado = true;
        _progresso.IsVisible = true;
        _progresso.IsIndeterminate = false;
        _progresso.Value = 0;
        _progressoTexto.Text = "Calculando SHA-256 e exportando modelos para mídia offline...";
        using var cts = new CancellationTokenSource();
        _cancelarDownload = cts.Cancel;
        _cancelar.IsVisible = true;
        var prog = new Progress<(int pct, string msg)>(p =>
        {
            _progresso.Value = Math.Clamp(p.pct, 0, 100);
            _progressoTexto.Text = p.msg;
        });

        try
        {
            ResultadoPacoteIaOffline res = await Task.Run(() => IaPacoteOffline.Exportar(_ferramentas.Root, destino, prog, cts.Token));
            _status.Text = res.Sucesso
                ? $"{res.Resumo} Manifesto gravado em {Path.Combine(res.PastaPacote, IaPacoteOffline.NomeManifesto)}."
                : res.Resumo;
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Exportação offline cancelada.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            _status.Text = "✖ Erro ao exportar pacote IA offline: " + ex.Message;
        }
        finally
        {
            _ocupado = false;
            _progresso.IsVisible = false;
            _cancelar.IsVisible = false;
            _progressoTexto.Text = "";
            _cancelarDownload = null;
            await AtualizarListaAsync();
        }
    }

    private async Task ImportarPacoteOfflineAsync()
    {
        if (_ocupado) return;
        IReadOnlyList<IStorageFolder> pastas = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Escolha a pasta que contém vektor-ia-pacote.json e os modelos exportados",
            AllowMultiple = false,
        });
        if (pastas.Count == 0 || pastas[0].TryGetLocalPath() is not { } origem) return;

        _ocupado = true;
        _progresso.IsVisible = true;
        _progresso.IsIndeterminate = false;
        _progresso.Value = 0;
        _progressoTexto.Text = "Verificando SHA-256 e importando modelos offline...";
        using var cts = new CancellationTokenSource();
        _cancelarDownload = cts.Cancel;
        _cancelar.IsVisible = true;
        var prog = new Progress<(int pct, string msg)>(p =>
        {
            _progresso.Value = Math.Clamp(p.pct, 0, 100);
            _progressoTexto.Text = p.msg;
        });

        try
        {
            ResultadoPacoteIaOffline res = await Task.Run(() => IaPacoteOffline.Importar(origem, _ferramentas.Root, prog, cts.Token));
            _status.Text = res.Resumo;
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Importação offline cancelada.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            _status.Text = "✖ Erro ao importar pacote IA offline: " + ex.Message;
        }
        finally
        {
            _ocupado = false;
            _progresso.IsVisible = false;
            _cancelar.IsVisible = false;
            _progressoTexto.Text = "";
            _cancelarDownload = null;
            await AtualizarListaAsync();
        }
    }

    private Border CriarPainelPlugaveis()
    {
        _plugCategoria.ItemsSource = new[]
        {
            "3D (imagem → .glb/.obj/.json)",
            "Voz (texto → .wav)",
            "Áudio / Efeitos (prompt → .wav)",
        };
        _plugCategoria.SelectedIndex = 0;

        _plugModo.ItemsSource = new[]
        {
            "Comando / Python (venv isolado)",
            "API HTTP local / remota",
        };
        _plugModo.SelectedIndex = 0;

        _plugEixos.ItemsSource = IaMotoresPlugaveis.EixosSuportados;
        _plugEixos.SelectedIndex = 0;

        _plugPerfil.ItemsSource = IaHardwareDetector.Perfis.Select(IaHardwareDetector.RotuloPerfil).ToArray();
        _plugPerfil.SelectedIndex = 0;

        void AtualizarVisibilidadeModo()
        {
            bool ehHttp = _plugModo.SelectedIndex == 1;
            _plugExe.IsVisible = !ehHttp;
            _plugArgs.IsVisible = !ehHttp;
            _plugPasta.IsVisible = !ehHttp;
            _plugUrl.IsVisible = ehHttp;
        }
        _plugModo.SelectionChanged += (_, _) => AtualizarVisibilidadeModo();
        _plugCategoria.SelectionChanged += (_, _) =>
        {
            _plugEixos.IsEnabled = _plugCategoria.SelectedIndex == 0;
            _plugEscala.IsEnabled = _plugCategoria.SelectedIndex == 0;
            _plugArgs.Watermark = _plugCategoria.SelectedIndex switch
            {
                0 => "Args (ex.: worker.py --imagem {imagem} --saida {saida} --faces {faces})",
                1 => "Args (ex.: tts.py --texto {texto} --voz {voz} --saida {saida})",
                _ => "Args (ex.: sfx.py --prompt {prompt} --saida {saida})",
            };
        };

        var btnSalvar = Botao("➕ Registrar motor plugável", "#1E66F5");
        btnSalvar.Click += async (_, _) => await SalvarMotorPlugavelAsync(executarDryRun: false);
        var btnDryRun = Botao("🧪 Testar (Dry-run) sem salvar", "#45475A");
        btnDryRun.Click += async (_, _) => await SalvarMotorPlugavelAsync(executarDryRun: true);
        var btnPadrao3d = Botao("↩ Restaurar 3D padrão", "#313244");
        btnPadrao3d.Click += async (_, _) =>
        {
            MainWindow.AtualizarConfigIa(c => c.IaMotor3dCustom = "");
            _status.Text = "✔ Modelagem 3D voltou ao padrão integrado (TripoSR / SF3D / Hunyuan).";
            await AtualizarListaAsync();
        };
        var btnPadraoVoz = Botao("↩ Restaurar Voz padrão", "#313244");
        btnPadraoVoz.Click += async (_, _) =>
        {
            MainWindow.AtualizarConfigIa(c => c.IaMotorVozCustom = "");
            _status.Text = "✔ Voz voltou ao padrão integrado (Kokoro 82M).";
            await AtualizarListaAsync();
        };

        var col = new StackPanel { Spacing = 8 };
        col.Children.Add(new TextBlock
        {
            Text = "Adicione qualquer IA 3D, de voz ou de áudio (ex.: TRELLIS, InstantMesh, Meshy, XTTS) com venv Python isolado ou API HTTP local. Os eixos e a escala são normalizados automaticamente para o PS1/PS2.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#A6ADC8"),
            FontSize = 12,
        });
        col.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                ComMargem(_plugCategoria), ComMargem(_plugModo), ComMargem(_plugPerfil),
            },
        });
        col.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                ComMargem(_plugNome),
                ComMargem(RotuloCampo("Eixos:", _plugEixos)),
                ComMargem(RotuloCampo("Escala:", _plugEscala)),
                ComMargem(RotuloCampo("Timeout (min):", _plugTimeout)),
            },
        });
        col.Children.Add(_plugExe);
        col.Children.Add(_plugArgs);
        col.Children.Add(_plugPasta);
        col.Children.Add(_plugUrl);
        col.Children.Add(_plugRepoHf);
        col.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { ComMargem(btnSalvar), ComMargem(btnDryRun), ComMargem(btnPadrao3d), ComMargem(btnPadraoVoz) },
        });
        AtualizarVisibilidadeModo();

        return new Border
        {
            Background = Brush("#1E1E2E"),
            BorderBrush = Brush("#313244"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(13),
            Child = col,
        };
    }

    private static Control ComMargem(Control c)
    {
        c.Margin = new Thickness(0, 0, 8, 4);
        return c;
    }

    private static StackPanel RotuloCampo(string texto, Control campo) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            new TextBlock { Text = texto, Foreground = Brush("#A6ADC8"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
            campo,
        },
    };

    private MotorPlugavelIa MontarMotorDoFormulario()
    {
        string cat = _plugCategoria.SelectedIndex switch { 1 => IaMotoresPlugaveis.CategoriaVoz, 2 => IaMotoresPlugaveis.CategoriaAudio, _ => IaMotoresPlugaveis.Categoria3d };
        string modo = _plugModo.SelectedIndex == 1 ? IaMotoresPlugaveis.ModoHttp : IaMotoresPlugaveis.ModoComando;
        string eixos = _plugEixos.SelectedItem as string ?? IaMotoresPlugaveis.EixoYCima;
        string perfil = _plugPerfil.SelectedIndex >= 0 && _plugPerfil.SelectedIndex < IaHardwareDetector.Perfis.Count
            ? IaHardwareDetector.Perfis[_plugPerfil.SelectedIndex] : "auto";
        float escala = float.TryParse(_plugEscala.Text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float es) ? es : 1f;
        int timeout = int.TryParse(_plugTimeout.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tm) ? tm : 15;
        string nome = _plugNome.Text?.Trim() ?? "";
        return new MotorPlugavelIa(
            Id: IaMotoresPlugaveis.GerarId(string.IsNullOrWhiteSpace(nome) ? "motor" : nome),
            Nome: nome,
            Categoria: cat,
            Modo: modo,
            Executavel: _plugExe.Text?.Trim() ?? "",
            Argumentos: _plugArgs.Text?.Trim() ?? "",
            UrlEndpoint: _plugUrl.Text?.Trim() ?? "",
            PastaTrabalho: _plugPasta.Text?.Trim() ?? "",
            PerfilHardware: perfil,
            Eixos: eixos,
            Escala: escala,
            TimeoutMinutos: timeout,
            RepositorioHf: _plugRepoHf.Text?.Trim() ?? "",
            CriadoEmUtc: DateTime.UtcNow);
    }

    private async Task SalvarMotorPlugavelAsync(bool executarDryRun)
    {
        if (_ocupado) return;
        MotorPlugavelIa motor = MontarMotorDoFormulario();
        if (executarDryRun)
        {
            _status.Text = "🧪 Executando dry-run…";
            ResultadoDryRunMotorIa dr = await _motoresPlugaveis.DryRunAsync(motor);
            _status.Text = dr.Avisos.Count > 0
                ? dr.Resumo + "\n" + string.Join("\n", dr.Avisos.Select(a => "• " + a))
                : dr.Resumo;
            return;
        }
        try
        {
            MotorPlugavelIa salvo = _motoresPlugaveis.AdicionarOuAtualizar(motor);
            _status.Text = $"✔ Motor plugável '{salvo.Nome}' salvo em {IaMotoresPlugaveis.NomeArquivo} (ID: {salvo.Id}). Use \"Testar (Dry-run)\" ou \"Ativar\" abaixo.";
            await AtualizarListaAsync();
        }
        catch (ArgumentException ex)
        {
            _status.Text = "✖ Dados inválidos: " + ex.Message;
        }
    }

    private void AtualizarListaPlugaveis()
    {
        IReadOnlyList<MotorPlugavelIa> lista = _motoresPlugaveis.Listar();
        if (lista.Count == 0)
        {
            _listaPlugaveis.Children.Add(new TextBlock
            {
                Text = $"Nenhum motor plugável registrado ainda em {_motoresPlugaveis.CaminhoArquivo}.",
                Foreground = Brush("#7F849C"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (MotorPlugavelIa m in lista)
        {
            bool ativo = (m.Categoria == IaMotoresPlugaveis.Categoria3d && string.Equals(_ferramentas.Motor3dCustomId, m.Id, StringComparison.OrdinalIgnoreCase))
                      || (m.Categoria == IaMotoresPlugaveis.CategoriaVoz && string.Equals(_ferramentas.MotorVozCustomId, m.Id, StringComparison.OrdinalIgnoreCase))
                      || (m.Categoria == IaMotoresPlugaveis.CategoriaAudio && string.Equals(_ferramentas.MotorAudioCustomId, m.Id, StringComparison.OrdinalIgnoreCase));
            var card = new Border
            {
                Background = Brush("#1E1E2E"),
                BorderBrush = Brush(ativo ? "#40A02B" : "#313244"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
            };
            var stack = new StackPanel { Spacing = 4 };
            stack.Children.Add(new TextBlock
            {
                Text = $"{(ativo ? "✔ ATIVO — " : "")}{m.Nome} [{m.Categoria.ToUpperInvariant()} · {m.Modo}]",
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush(ativo ? "#A6E3A1" : "#CDD6F4"),
            });
            string detalhe = m.Modo == IaMotoresPlugaveis.ModoHttp
                ? $"URL: {m.UrlEndpoint}"
                : $"Exec: {m.Executavel} {m.Argumentos}";
            stack.Children.Add(new TextBlock
            {
                Text = $"{detalhe}\nEixos: {m.Eixos} · Escala: {m.Escala.ToString("0.###", CultureInfo.InvariantCulture)} · GPU: {m.PerfilHardware} · Timeout: {m.TimeoutMinutos} min",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("#A6ADC8"),
                FontSize = 11,
            });
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var btnDry = Botao("🧪 Dry-run", "#45475A");
            btnDry.Click += async (_, _) =>
            {
                ResultadoDryRunMotorIa dr = await _motoresPlugaveis.DryRunAsync(m.Id);
                _status.Text = dr.Avisos.Count > 0 ? dr.Resumo + "\n" + string.Join("\n", dr.Avisos.Select(a => "• " + a)) : dr.Resumo;
            };
            var btnAtivar = Botao(ativo ? "✔ Já ativo" : "✔ Ativar na engine", ativo ? "#313244" : "#1E66F5");
            btnAtivar.IsEnabled = !ativo;
            btnAtivar.Click += async (_, _) =>
            {
                MainWindow.AtualizarConfigIa(c =>
                {
                    if (m.Categoria == IaMotoresPlugaveis.Categoria3d) c.IaMotor3dCustom = m.Id;
                    else if (m.Categoria == IaMotoresPlugaveis.CategoriaVoz) c.IaMotorVozCustom = m.Id;
                    else c.IaMotorAudioCustom = m.Id;
                });
                _status.Text = $"✔ Motor '{m.Nome}' ativado para '{m.Categoria}'.";
                await AtualizarListaAsync();
            };
            var btnRem = Botao("Remover", "#7F1D2D");
            btnRem.Click += async (_, _) =>
            {
                _motoresPlugaveis.Remover(m.Id);
                if (ativo)
                {
                    MainWindow.AtualizarConfigIa(c =>
                    {
                        if (m.Categoria == IaMotoresPlugaveis.Categoria3d) c.IaMotor3dCustom = "";
                        else if (m.Categoria == IaMotoresPlugaveis.CategoriaVoz) c.IaMotorVozCustom = "";
                        else c.IaMotorAudioCustom = "";
                    });
                }
                _status.Text = $"Motor plugável removido: {m.Nome}.";
                await AtualizarListaAsync();
            };
            btns.Children.Add(btnDry);
            btns.Children.Add(btnAtivar);
            btns.Children.Add(btnRem);
            stack.Children.Add(btns);
            card.Child = stack;
            _listaPlugaveis.Children.Add(card);
        }
    }
}
