using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 🤖 Produção IA: a esteira de assets por IA (Views/IaProducaoPanel + IaProducaoViewModel, MVVM; a regra é o
/// IaOrquestrador do Core). Aqui só fica a ligação com a janela: as IAs de <c>tools/ia</c> do repositório, o projeto
/// aberto, o "pôr na cena" e o "pôr na mão" do Viewport, o som das falas (o tocador do Windows) e o relógio que anda
/// o cronômetro e a animação da prévia. Ver docs/PRODUCAO_IA.md.
/// </summary>
public partial class MainWindow
{
    private void OnOpenIaModulesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => new Views.IaModulosWindow().Show(this);

    private void OnOpenPortPcClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        string dir = ProjectContext.ProjectDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            AppendLog("✖ Abra um projeto antes de exportar o Port para PC Nativo.");
            return;
        }
        new Views.PortPcWindow(dir).Show(this);
    }

    internal IaProducaoViewModel? IaVm { get; private set; }
    private DispatcherTimer? _iaTimer;

    /// <summary>O executor das IAs (os testes trocam por um falso antes de abrir a aba).</summary>
    internal static IIaExecutor IaExecutor { get; set; } = new IaExecutorProcesso();

    /// <summary>Onde ficam os tempos desta máquina (os testes trocam por uma pasta temporária).</summary>
    internal static string? IaTemposPath { get; set; }

    /// <summary>O último WAV tocado (os testes conferem sem alto-falante).</summary>
    internal static string? IaUltimoSom { get; private set; }

    /// <summary>Testes: registra o som sem tocar.</summary>
    internal static bool IaSilencio { get; set; }

    /// <summary>O editor de capa e de manual (itens 40a e 40b) do projeto aberto, com a arte pela IA de imagem do Studio.</summary>
    private void OnCapaClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        string dir = ProjectContext.ProjectDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            AppendLog("✖ Abra um projeto antes de editar a capa.");
            return;
        }
        new Views.CapaWindow(dir, () => new IaOrquestrador(dir, IaTools(), IaExecutor)).Show(this);
    }

    /// <summary>O gerenciador de saves dos cartões do emulador (itens 40e e 40f).</summary>
    private void OnSavesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => new Views.SavesWindow().Show(this);

    /// <summary>
    /// O motor de modelagem escolhido na aba ("triposr", "sf3d", "hunyuan" ou null = o automático). Vem do config.ini na
    /// primeira leitura e é gravado lá a cada troca (DT-121).
    /// </summary>
    internal static string? IaMotorModelagem
    {
        get
        {
            if (!_iaMotorLido)
            {
                _iaMotorLido = true;
                string m = EngineConfig.Load(IaConfigPath).IaMotorModelagem;
                _iaMotorModelagem = IaFerramentas.MotorModelagemValido(m) ? m : null;
            }
            return _iaMotorModelagem;
        }
        set
        {
            _iaMotorLido = true;
            _iaMotorModelagem = value;
        }
    }

    private static string? _iaMotorModelagem;
    private static bool _iaMotorLido;

    /// <summary>Testes: o config.ini usado pela escolha do motor (null = o padrão da pasta atual).</summary>
    internal static string? IaConfigPath { get; set; }

    /// <summary>Guarda a escolha do motor no config.ini, sem mexer nas outras preferências.</summary>
    internal static void GuardarMotorModelagem(string? motor)
    {
        IaMotorModelagem = motor;
        EngineConfig c = EngineConfig.Load(IaConfigPath);
        c.IaMotorModelagem = motor ?? "";
        try
        {
            c.Save(IaConfigPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a escolha continua valendo nesta sessão; só não fica gravada
            System.Diagnostics.Debug.WriteLine("config.ini não gravado: " + ex.Message);
        }
    }

    /// <summary>O índice da lista de motores da aba (0 = automático, 1 = TripoSR, 2 = Stable Fast 3D, 3 = Hunyuan3D-2mini).</summary>
    internal static int IndiceMotorModelagem => IaMotorModelagem switch { "triposr" => 1, "sf3d" => 2, "hunyuan" => 3, _ => 0 };

    /// <summary>Atualiza preferências de IA no config.ini preservando as demais configurações.</summary>
    internal static void AtualizarConfigIa(Action<EngineConfig> atualizar)
    {
        EngineConfig c = EngineConfig.Load(IaConfigPath);
        atualizar(c);
        IaMotorModelagem = IaFerramentas.MotorModelagemValido(c.IaMotorModelagem) ? c.IaMotorModelagem : null;
        try
        {
            c.Save(IaConfigPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine("config.ini não gravado: " + ex.Message);
        }
    }

    internal static IaFerramentas IaTools()
    {
        IaFerramentas f = IaFerramentas.DoAmbienteOuRepositorio(RepoRootForTools());
        EngineConfig c = EngineConfig.Load(IaConfigPath);
        f.MotorModelagemForcado = IaMotorModelagem;
        f.PerfilHardware = IaHardwareDetector.PerfilValido(c.IaPerfilHardware) ? c.IaPerfilHardware : "auto";
        f.ModeloTextoForcado = string.IsNullOrWhiteSpace(c.IaModeloTexto) ? null : c.IaModeloTexto;
        f.ModeloCodigoForcado = string.IsNullOrWhiteSpace(c.IaModeloCodigo) ? null : c.IaModeloCodigo;
        f.ModeloImagemForcado = string.IsNullOrWhiteSpace(c.IaModeloImagem) ? null : c.IaModeloImagem;
        f.Motor3dCustomId = string.IsNullOrWhiteSpace(c.IaMotor3dCustom) ? null : c.IaMotor3dCustom;
        f.MotorVozCustomId = string.IsNullOrWhiteSpace(c.IaMotorVozCustom) ? null : c.IaMotorVozCustom;
        f.MotorAudioCustomId = string.IsNullOrWhiteSpace(c.IaMotorAudioCustom) ? null : c.IaMotorAudioCustom;
        return f;
    }

    /// <summary>O editor de personagem (item 53): grava o personagem de peças rígidas do PS1.</summary>
    public EditorPersonagemViewModel? EditorVm { get; private set; }

    /// <summary>A aba 🎬 Filme 3D (item 54c): o painel lê o filme3d.json do projeto aberto toda vez que a aba aparece.</summary>
    internal Views.Filme3dPanel? Filme3dView { get; private set; }

    /// <summary>(05/11/2026) O app do celular no alto da aba 🎬 Filme 3D do PS1: o mesmo quadro da tela inicial e da aba
    /// 📱 Captura do PS2 (gerar o APK, instalar pelo cabo, abrir a pasta).</summary>
    internal Views.AppCelularPainel? AppCelularPs1 { get; private set; }

    private void InitFilme3dTab()
    {
        if (Filme3dHost == null || Filme3dView != null) return;
        Filme3dView = new Views.Filme3dPanel(() => ProjectContext.ProjectDir);
        AppCelularPs1 = new Views.AppCelularPainel { Margin = new Avalonia.Thickness(0, 0, 0, 8) };
        AppCelularPs1.Iniciar(ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory());
        var dock = new Avalonia.Controls.DockPanel();
        Avalonia.Controls.DockPanel.SetDock(AppCelularPs1, Avalonia.Controls.Dock.Top);
        dock.Children.Add(AppCelularPs1);
        dock.Children.Add(Filme3dView);
        Filme3dHost.Content = dock;
        if (Filme3dTab != null)
            Filme3dTab.PropertyChanged += (_, e) =>
            {
                if (e.Property == Avalonia.Controls.TabItem.IsSelectedProperty && Filme3dTab.IsSelected) Filme3dView.Recarregar();
            };
    }

    private void InitEditorPersonagemTab()
    {
        if (EditorPersonagemView == null || EditorVm != null) return;
        EditorVm = new EditorPersonagemViewModel(new EditorPersonagemActions
        {
            Projeto = () => ProjectContext.ProjectDir,
            Ps2 = false,
            Conversa = () => new Ps1Engine.Core.Producao.Editor.ConversaEditor(IaTools(), IaExecutor),
        });
        EditorPersonagemView.DataContext = EditorVm;
    }

    private void InitIaTab()
    {
        if (IaPanelView == null || IaVm != null) return;
        IaVm = new IaProducaoViewModel(new IaProducaoActions
        {
            Orquestrador = () => new IaOrquestrador(ProjectContext.ProjectDir, IaTools(), IaExecutor),
            Status = () => IaTools().Status(),
            Tempos = () => new IaTempos(IaTemposPath ?? Path.Combine(IaTools().Root, "tempos.json")),
            AdicionarNaCena = objs => AddIaObjectToScene(objs),
            PorNaMao = PutWeaponInHand,
            Tocar = PlayWav,
            MotorInicial = IndiceMotorModelagem,
            EscolherMotorModelagem = GuardarMotorModelagem,
            EscolherFoto = async () =>
            {
                var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
                {
                    Title = "A sua foto do objeto (de frente, fundo liso)",
                    AllowMultiple = false,
                    FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Imagem") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.PNG", "*.JPG", "*.JPEG", "*.BMP"] }],
                });
                return files.Count > 0 ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]) : null;
            },
            AbrirPasta = path =>
            {
                try
                {
                    Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(path);
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    AppendLog("✖ Não deu para abrir " + path + ": " + ex.Message);
                }
            },
        });
        IaPanelView.DataContext = IaVm;
        var last = Stopwatch.StartNew();
        _iaTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
        {
            double dt = last.Elapsed.TotalSeconds;
            last.Restart();
            IaVm?.AvancarAnimacao(dt);
            if (IaVm?.Busy == true) IaVm.Tick();
        });
        _iaTimer.Start();
    }

    /// <summary>
    /// Os objetos montados entram na cena aberta, no chão embaixo do alvo da câmera: um objeto (com a textura) ou um
    /// personagem inteiro (a raiz com as animações e as peças). O primeiro fica selecionado.
    /// </summary>
    internal List<SceneObject> AddIaObjectToScene(List<SceneObject> made)
    {
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        if (made.Count > 1)
        {
            made[0].Position = new Vector3(at.X, 0, at.Z);
            Scene.AddGroup(made, "Personagem da Produção IA");
            UpdateStatus($"🤖 '{made[0].Name}' entrou na cena ({made.Count - 1} peças, {made[0].Clips?.Count ?? 0} animações). Salve a cena (ou o personagem) para ir ao jogo.");
            return made;
        }
        SceneObject one = made[0];
        SceneObject o = Scene.Add(one.Mesh, one.Name, new Vector3(at.X, 0, at.Z), ObjectKind.Scenery);
        if (one.Texture != null) Scene.SetTexture([o.Id], one.Texture, "Textura da Produção IA");
        Scene.SelectOnly(o.Id);
        UpdateStatus($"🤖 '{o.Name}' entrou na cena ({o.Mesh.Triangles.Count} faces{(one.Texture != null ? ", textura tex_" + one.Texture.Name : "")}). Salve a cena para ir ao jogo.");
        return [o];
    }

    /// <summary>
    /// A arma vai para a mão do personagem selecionado: se ele tem a peça "Arma" (o Soldado), a malha dela é trocada;
    /// senão, a arma vira uma peça nova presa no antebraço direito (na mão). A arma fica de pé ao longo do antebraço.
    /// </summary>
    internal string PutWeaponInHand(SceneObject weapon)
    {
        SceneObject? root = Scene.Active is { } a ? CharacterRig.RootOf(Scene, a) : null;
        if (root == null) return "✖ Selecione um personagem no Viewport (clique nele) para pôr a arma na mão.";
        List<SceneObject> parts = CharacterRig.Parts(Scene, root);
        SceneMesh mesh = IaPersonagem.ArmaNaMao(weapon.Mesh);
        mesh.Name = weapon.Name;
        if (parts.FirstOrDefault(p => p.Name == "Arma") is { } arma)
        {
            Scene.SetMesh(arma.Id, mesh);
            if (weapon.Texture != null) Scene.SetTexture([arma.Id], weapon.Texture, "Textura da arma");
            return $"✔ A arma de '{root.Name}' agora é '{weapon.Name}' ({mesh.Triangles.Count} faces). Salve o personagem para ir ao jogo.";
        }
        if (parts.FirstOrDefault(p => p.Name is "AntebraçoD" or "MãoD") is not { } hand)
        {
            return $"✖ '{root.Name}' não tem mão direita (peça \"AntebraçoD\"): a arma só vai para personagens humanos.";
        }
        var piece = new SceneObject
        {
            Name = "Arma", Mesh = mesh, Kind = ObjectKind.Entity, ParentId = hand.Id, Position = new Vector3(0, 0.27f * HandScale(hand), 0), Texture = weapon.Texture,
        };
        Scene.AddGroup([piece], "Arma na mão");
        Scene.SelectOnly(root.Id);
        return $"✔ '{weapon.Name}' foi para a mão de '{root.Name}' ({mesh.Triangles.Count} faces). Salve o personagem para ir ao jogo.";
    }

    /// <summary>A escala do antebraço (personagem da Produção IA pode ter outra altura): o tamanho da malha dele / o do pronto.</summary>
    private static float HandScale(SceneObject forearm)
    {
        var (min, max) = forearm.Mesh.Bounds();
        float h = max.Y - min.Y;
        return h > 0 ? h / 0.32f : 1f; // o antebraço do Humano pronto mede 0,32 m (0 a 0,31 + a mão)
    }

    private static readonly Infra.ReprodutorAudio IaAudio = new();

    /// <summary>Toca o WAV pelo tocador do Windows (sem esperar acabar); em outro sistema, só registra.</summary>
    internal void PlayWav(string path)
    {
        if (TocarWav(path) is { } msg) UpdateStatus(msg);
    }

    /// <summary>Para o som que o tocador do Windows estiver tocando.</summary>
    internal static void PararSom()
    {
        if (!IaSilencio) IaAudio.Parar();
    }

    /// <summary>O tocador do Windows (o Studio do PS1 e a janela de PS2). Devolve a mensagem (null nos testes).</summary>
    internal static string? TocarWav(string path)
    {
        IaUltimoSom = path;
        if (IaSilencio) return null;
        bool ok = IaAudio.TocarArquivo(path, out string? erroAudio);
        return ok ? "🔊 Tocando " + Path.GetFileName(path) : "✖ Não tocou " + Path.GetFileName(path) + ": " + erroAudio;
    }
}
