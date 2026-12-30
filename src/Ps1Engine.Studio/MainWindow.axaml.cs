using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Studio;

public sealed class ProjectTreeItem
{
    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public string Glyph { get; set; } = "📄";
    public int Priority { get; set; }
    public ObservableCollection<ProjectTreeItem> Children { get; } = new();
}

internal readonly struct Q12Vec3
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;

    public Q12Vec3(int x, int y, int z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public override string ToString() => $"({X}, {Y}, {Z})";
}

internal readonly struct Q12AABB
{
    public readonly Q12Vec3 Min;
    public readonly Q12Vec3 Max;

    public Q12AABB(Q12Vec3 min, Q12Vec3 max)
    {
        Min = min;
        Max = max;
    }
}

public sealed class RoomGraphNode
{
    public uint Id { get; set; }
    public string Name { get; set; } = "Sala 1";
    public string TmdAsset { get; set; } = "assets/models/room1.tmd";
    public string TimAsset { get; set; } = "assets/textures/room1.tim";
    public double CanvasX { get; set; } = 60;
    public double CanvasY { get; set; } = 80;
    public double Width { get; set; } = 180;
    public double Height { get; set; } = 90;
    public uint EstimatedRamBytes { get; set; } = 65536;
    public int MinX { get; set; } = -2048;
    public int MinY { get; set; } = -1024;
    public int MinZ { get; set; } = -2048;
    public int MaxX { get; set; } = 2048;
    public int MaxY { get; set; } = 1024;
    public int MaxZ { get; set; } = 2048;
    public uint AmbientSfxId { get; set; }
    public byte CddaTrack { get; set; } = 2;
    public byte ReverbMode { get; set; } = 1;
    /// <summary>O reverb escolhido à mão (item 52b); null = salas antigas (à mão se não for Room); false = pelo tamanho no build.</summary>
    public bool? ReverbManual { get; set; }
    /// <summary>Preset de atmosfera da sala (Ps1AtmospherePresets / atmosphere.c do jogo); 0 = limpo.</summary>
    public byte Atmosphere { get; set; }

    /// <summary>A câmera de seguir (DT-191): distância e altura em metros; null = a câmera fixa da sala.</summary>
    public float[]? CameraSeguir { get; set; }

    /// <summary>Neblina em metros (início e fim); 0 e 0 = a da atmosfera.</summary>
    public float FogNear { get; set; }

    public float FogFar { get; set; }

    /// <summary>A cor livre da neblina [r, g, b] (23/10); null = a da atmosfera.</summary>
    public int[]? FogColor { get; set; }

    /// <summary>Textura até (item 58, 1a), em metros; 0 = sempre com textura.</summary>
    public float TexFar { get; set; }

    /// <summary>O clima da sala (item 61); null = sem clima.</summary>
    public Ps1Engine.Core.World.WorldWeatherDef? Clima { get; set; }

    /// <summary>As poças da sala (item 61e), em metros [x0, z0, x1, z1]; null = nenhuma.</summary>
    public List<float[]>? Pocas { get; set; }

    /// <summary>A paleta animada (item 58, 1c); null = nenhuma.</summary>
    public List<Ps1Engine.Core.World.WorldPaletteCycleDef>? PaletteCycles { get; set; }

    /// <summary>Neblina em imagem (camada de textura com vento).</summary>
    public Ps1Engine.Core.World.WorldFogImageDef FogImage { get; set; } = new();

    /// <summary>Carregamento por distância em metros (0 = a sala inteira).</summary>
    public float LoadRadius { get; set; }

    /// <summary>Multi-CD: o disco da sala (0 ou 1 = o disco 1; até 4).</summary>
    public byte Disco { get; set; }

    /// <summary>Terreno do piso onde nenhum objeto diz outro (som dos passos).</summary>
    public Ps1Engine.Core.World.SurfaceKind Surface { get; set; }

    /// <summary>Interações da sala (mensagens e itens).</summary>
    public List<Ps1Engine.Core.World.WorldInteractionDef> Interactions { get; set; } = [];
    /// <summary>Cena do Viewport 3D com a geometria da sala (vazio = scenes/sala_&lt;id&gt;.ps1scene.json).</summary>
    public string Scene { get; set; } = string.Empty;
    /// <summary>Zonas de perigo da sala (metros).</summary>
    public List<Ps1Engine.Core.World.WorldHazardDef> Hazards { get; set; } = new();

    /// <summary>Os sprites 2D postos na sala (rooms.json "sprites"; antes o grafo não os guardava e o salvar os apagava).</summary>
    public List<Ps1Engine.Core.World.WorldSpriteDef> Sprites { get; set; } = [];

    /// <summary>Luz da sala (direção, cor e ambiente).</summary>
    public Ps1Engine.Core.World.WorldLightDef Light { get; set; } = new();

    /// <summary>Espaço fechado (interior) ou aberto (exterior com céu/horizonte).</summary>
    public Ps1Engine.Core.World.TipoEspacoSala Espaco { get; set; }

    /// <summary>Pulo por sala (null = segue o global; false = bloqueia pulo nesta sala).</summary>
    public bool? PermitirPulo { get; set; }

    /// <summary>Impede queda acidental por bordas com desnível maior que um degrau.</summary>
    public bool ImpedirQuedaBorda { get; set; }

    /// <summary>Altura mínima de queda (metros) para aplicar dano; 0 = sem dano por queda.</summary>
    public float AlturaDanoQueda { get; set; }

    /// <summary>Céu da sala (usado automaticamente ao escolher Espaço aberto).</summary>
    public Ps1Engine.Core.World.WorldSkyDef? Ceu { get; set; }

    /// <summary>Preset visual por sala (Item 13/15): padrao | noir | quente | frio | terror.</summary>
    public string? VisualPreset { get; set; }
    /// <summary>Dither de hardware GP0(E1h) bit 9 nesta sala.</summary>
    public bool? DitheringAtivo { get; set; }
    /// <summary>Transição de entrada na sala (Item 14/15): fade | wipe_h | wipe_v | iris | dissolve.</summary>
    public string? TransicaoEntrada { get; set; }
    /// <summary>Orçamento máximo de VFX por sala (Item 15/15).</summary>
    public int? OrcamentoVfx { get; set; }
    /// <summary>Câmera livre twin-stick nesta sala (Item 12/15).</summary>
    public bool? CameraLivre { get; set; }
}

public sealed class RoomGraphConnection
{
    public uint FromRoomId { get; set; }
    public uint ToRoomId { get; set; }
    public uint TransitionType { get; set; } = 1; // 0=Instant, 1=DoorAnim, 2=Streaming
    /// <summary>Área do portal na sala de origem (metros, eixos do PS1): o jogador dentro dela muda de sala.</summary>
    public float[] TriggerMin { get; set; } = [-0.5f, -1f, -0.5f];
    public float[] TriggerMax { get; set; } = [0.5f, 1f, 0.5f];
    /// <summary>Onde o jogador aparece na sala de destino (metros).</summary>
    public float[] Spawn { get; set; } = [0, 0, 0];

    /// <summary>Porta trancada: precisa deste item (0 = aberta) e a mensagem sem ele.</summary>
    public byte RequiresItem { get; set; }

    public string LockedText { get; set; } = "ESTA TRANCADA.";

    /// <summary>A entidade que gira quando a porta abre (o nome; vazio = sem modelo) e os graus.</summary>
    public string PortaObjeto { get; set; } = string.Empty;

    public int PortaGraus { get; set; } = 90;

    /// <summary>Direção em graus (0..359) ao chegar na sala destino; null = mantém a atual.</summary>
    public int? SpawnYaw { get; set; }

    /// <summary>Câmera fixa de chegada (-1 = escolhe automaticamente pela zona).</summary>
    public int TargetCameraZone { get; set; } = -1;

    /// <summary>Rótulo amigável da passagem (ex.: "Porta do Templo", "Estrada para o Campo").</summary>
    public string Rotulo { get; set; } = string.Empty;
}

public sealed class RoomGraphDocument
{
    public string Title { get; set; } = "Grafo de Salas";
    public double BoundsX { get; set; } = 40;
    public double BoundsY { get; set; } = 40;
    public double BoundsWidth { get; set; } = 640;
    public double BoundsHeight { get; set; } = 420;
    public List<RoomGraphNode> Nodes { get; set; } = new();
    public List<RoomGraphConnection> Connections { get; set; } = new();
}

internal readonly struct Q12SphereCollider
{
    public readonly Q12Vec3 Center;
    public readonly int RadiusQ12;

    public Q12SphereCollider(Q12Vec3 center, int radiusQ12)
    {
        Center = center;
        RadiusQ12 = radiusQ12;
    }
}

internal struct Q12HitResult
{
    public bool Hit;
    public int Distance;
    public Q12Vec3 Normal;
    public Q12Vec3 Point;
    public Q12Vec3 Penetration;
}

public partial class MainWindow : Window, IDisposable
{
    // DSU1 (16/11/2026): saiu a pilha de "snapshots" da entidade em Q16.16 (o painel Propriedades), que não mexia em nada
    // do jogo; o Desfazer é o do Viewport e o do Editor C/C++
    private bool _hasUnsavedChanges;

    // Estado da Malha Ativa e Árvore de Projeto (Capítulos 1, 2 e 3)
    private bool _hasLoadedMesh;
    private string _loadedMeshPath = string.Empty;
    private string _loadedMeshName = string.Empty;
    public ObservableCollection<ProjectTreeItem> ProjectTreeItems { get; } = new();


    // Timer de animação do visualizador de assets e do mini-monitor (a telemetria mostra só dados do último build)
    private DispatcherTimer? _telemetryTimer;

    // Visualizador de Ativos Retro TMD/TOD/VAG (Capítulo 5)
    private bool _isTmdWireframe;
    private bool _isTodPlaying = true;
    private int _todFrame;
    private bool _isVagPlaying;
    private double _vagProgress;

    // Órbita 3D (Scroll / MMB estilo Blender), Zoom da Roda e Pan Interativo de Malhas TMD
    private Point _tmdPanOffset = new Point(0, 0);
    private bool _isDraggingTmd;
    private Point _tmdDragStart;
    private Point _tmdDragStartOffset;
    private double _tmdRotYaw = 45.0;
    private double _tmdRotPitch = 25.0;
    private double _tmdZoomScale = 1.0;
    private bool _isOrbitingTmd;
    private Point _tmdOrbitStartPos;

    // Órbita 3D (Scroll / MMB estilo Blender), Zoom da Roda e Pan Interativo de Animações TOD
    private Point _todPanOffset = new Point(0, 0);
    private bool _isDraggingTod;
    private Point _todDragStart;
    private Point _todDragStartOffset;
    private double _todRotYaw = 30.0;
    private double _todRotPitch = 15.0;
    private double _todZoomScale = 1.0;
    private bool _isOrbitingTod;
    private Point _todOrbitStartPos;

    // Módulo Áudio SPU (.VAG) - Parâmetros Dinâmicos, Osciloscópio e Síntese Audível no Windows
    private int _vagSampleIndex;
    private int _vagPitchQ12 = 4096;
    private int _vagVolumeHw = 16383;
    private double _vagTime;
    private readonly double[] _vagSpectrumBars = new double[16];
    private readonly Infra.ReprodutorAudio _vagAudio = new();
    private MemoryStream? _vagSoundStream;
    private readonly Dictionary<int, short[]> _customPcmBuffers = new();
    private readonly Dictionary<int, int> _customSampleRates = new();

    // Módulo Grafo de Salas (Room Graph Editor - Compilador C de Mundo)
    private readonly List<RoomGraphNode> _roomNodes = [];
    private readonly List<RoomGraphConnection> _roomConnections = [];
    private RoomGraphNode? _selectedRoomNode;
    private RoomGraphNode? _connectionSourceNode;
    private bool _isConnectingNodes;
    private string _roomGraphTitle = "Mansão Principal";

    // Sistema Multi-Grafo (Até 300 Grafos), Visão Unificada na Mesma Tela e Redimensionamento por Bordas
    private const int MAX_PROJECT_GRAPHS = 300;
    private readonly List<RoomGraphDocument> _projectGraphs = new();
    private int _currentGraphIndex;
    private bool _showAllGraphsOnSameScreen;
    private bool _isResizingRoomNode;
    private RoomGraphNode? _resizingRoomNode;
    private int _activeResizeBorderZone; // 0=None, 1=Right, 2=Bottom, 3=BottomRight, 4=Left, 5=Top
    private Point _nodeResizeStartPointerPos;
    private double _nodeResizeStartWidth;
    private double _nodeResizeStartHeight;
    private double _nodeResizeStartCanvasX;
    private double _nodeResizeStartCanvasY;

    private bool _isResizingGraphFrame;
    private RoomGraphDocument? _resizingGraphDoc;
    private int _activeGraphResizeBorderZone; // 1=Right, 2=Bottom, 3=BottomRight
    private Point _graphResizeStartPointerPos;
    private double _graphResizeStartWidth;
    private double _graphResizeStartHeight;

    // Arrasto Livre de Nós e Navegação Espacial Pan / Zoom do Grafo
    private RoomGraphNode? _draggingRoomNode;
    private Point _nodeDragStartPointerPos;
    private double _nodeDragStartNodeX;
    private double _nodeDragStartNodeY;
    private bool _isDraggingRoomNode;

    private bool _isPanningGraph;
    private Point _canvasPanStartPointerPos;
    private double _canvasPanStartPanX;
    private double _canvasPanStartPanY;
    private double _roomGraphPanX;
    private double _roomGraphPanY;
    private double _roomGraphZoom = 1.0;

    private readonly Dictionary<string, Border> _roomNodeVisualsKeyed = new();
    private readonly Dictionary<uint, Border> _roomNodeVisuals = new();
    private readonly Dictionary<RoomGraphConnection, Avalonia.Controls.Shapes.Path> _roomConnectionVisuals = new();

    // Sistema de Log em Disco Persistente e Console em Tempo Real (Capítulo 3)
    private StreamWriter? _logWriter;
    private string? _currentLogPath;
    private readonly List<string> _allConsoleLogs = new();
    private int _currentFilterMode; // 0=All, 1=VRAM, 2=Hardware, 3=Parser
    private bool _filterErrorsOnly;

    // Editor de Código C/C++ Dinâmico - Sistema de Histórico Undo/Redo (Capítulo 1 & 4)
    private const int MaxEditorUndoSteps = 100;
    private readonly Dictionary<string, List<string>> _editorUndoHistory = new();
    private readonly Dictionary<string, List<string>> _editorRedoHistory = new();
    private readonly Dictionary<string, string> _editorCommittedText = new();
    private bool _isApplyingEditorUndoRedo;
    private DispatcherTimer? _editorTypingTimer;
    private readonly Dictionary<string, string> _editorFileBuffers = new();
    private string _activeEditorKey = "src/main.c";


    // Build Temporário (.tmp) em Formato BIN/CUE e Auto-Limpeza de Disco (Capítulo 2)
    private string? _activeTempDir;
    private string? _activeTempCuePath;
    private string? _activeTempBinPath;
    private bool _autoCleanupTempOnEmulatorExit = true;

    // Cache e Persistência de Configurações da Engine (Capítulo 3)
    private EngineConfig _engineConfig = new();

    private static readonly string[] ExePatterns = ["*.exe"];
    private static readonly string[] AllFilesPatterns = ["*.*"];
    private static readonly string[] BiosPatterns = ["*.bin", "*.rom", "*.BIN", "*.ROM"];

    private void OnAparenciaClick(object? sender, RoutedEventArgs e) => JanelaViva.AbrirAparencia(this);

    private void OnRegrasDoJogoClick(object? sender, RoutedEventArgs e) => new Views.RegrasDoJogoWindow(ProjectContext.ProjectDir).Show(this);

    private void OnBuscarClick(object? sender, RoutedEventArgs e) => JanelaViva.AbrirBusca(this);

    private void UpdateStatus(string message, string? hexColor = null)
    {
        // o erro fica até ser fechado e leva ao registro inteiro (DSU3, 17/11)
        JanelaViva.Avisar(this, message, () => AbrirAba(RegistroTab));
        if (GlobalStatusText != null)
        {
            GlobalStatusText.Text = message;
            if (!string.IsNullOrEmpty(hexColor))
            {
                GlobalStatusText.Foreground = Tema.Pincel(hexColor);
            }
        }
    }

    public MainWindow()
    {
        InitializeComponent();
        if (Program.ModoLite)
        {
            // EditorPersonagemTab é C# puro (não depende de IA) e permanece disponível no PS1 Lite.
            CriacaoAutonomaMenuItem.IsVisible = false;
        }
        JanelaViva.Ligar(this, MainTabControl, etapasDeLado: true);
        // DS12 (20/11/2026): o céu, o mar e a luz da sala; relê o rooms.json do projeto aberto ao abrir a sub-aba
        var salaAvancada = new Views.Ps1SalaAvancadaPanel(() => ProjectContext.ProjectDir);
        salaAvancada.StatusMudou += s => UpdateStatus(s, s.StartsWith('✕') ? "#F38BA8" : null);
        SalaAvancadaHost.Content = salaAvancada;
        SalaAvancadaTab.PropertyChanged += (_, e) =>
        {
            if (e.Property == TabItem.IsSelectedProperty && SalaAvancadaTab.IsSelected) salaAvancada.Ler();
        };
        // FR3 (20/11/2026): as ferramentas do ps1cli com botão; a que grava arquivos reabre o projeto (se nada ficou sem salvar)
        FerramentasPanel = new Views.Ps1FerramentasPanel(() => ProjectContext.ProjectDir,
            () => ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory());
        FerramentasPanel.StatusMudou += s => UpdateStatus(s, s.StartsWith('✕') ? "#F38BA8" : null);
        FerramentasPanel.ProjetoMudou += f =>
        {
            if (_hasUnsavedChanges)
                UpdateStatus($"⚠ {f.Rotulo} gravou arquivos do projeto e há mudanças sem salvar aqui: salve ou descarte e reabra o projeto para ver o resultado.", "#F9E2AF");
            else if (!string.IsNullOrEmpty(ProjectContext.ProjectDir)) OpenProjectFromDirectory(ProjectContext.ProjectDir);
        };
        FerramentasHost.Content = FerramentasPanel;
        LigarMenusDaCena();
        InitDiskLogger();
        InitCodeEditorFiles();
        _hasUnsavedChanges = false;
        UpdateStateUi();
        UpdateEditorUndoRedoUi();
        InitViewport3D();
        InitTelemetry();
        InitAssetViewerUi();
        InitRoomGraph();
        LoadDuckStationConfigIni();
        InitSoundsTab();
        InitControlsTab();
        MontarDepois(ScriptsTab, InitScriptsTab);
        MontarDepois(SpritesTab, InitSpritesTab);
        MontarDepois(CompositorTab, InitCompositorTab);
        InitRotateBox();
        MontarDepois(AiTab, InitAiTab);
        MontarDepois(NosTab, InitNosTab);
        MontarDepois(DialogosTab, InitDialogosTab);
        MontarDepois(ArsenalRpgTab, InitArsenalRpgTab);
        MontarDepois(HudEditorTab, InitHudEditorTab);
        InitPortaNaParede();
        InitPlayTab();
        InitDepuradorTab();
        InitIaTab();
        InitConteudoTab(); // CT1 a CT3 (28/11): a lista do conteúdo e a caixa de entrada
        InitEditorPersonagemTab();
        InitFilme3dTab();
        InitFlashPanel();
        InitFogImagePanel();
        InitLive();
        MontarDepois(VideoTab, InitVideosTab);
        InitVitrineTab();
        MontarDepois(FontTab, InitFontsTab);
        MontarDepois(EditorTab, InitEditorTab);
        MontarDepois(MusicTab, InitMusicTab);
        _projetoDasAbas = ProjectContext.ProjectDir;
        RestoreLastActiveProject();

        AppendLog($"[INICIALIZAÇÃO]: Vektor Engine 3.0.0-dev. Projeto ativo: {ProjectContext.ProjectDir}");
        AppendLog("Compilar/F5 executa o build real (make all iso). Com o jogo aberto, os painéis de baixo mostram a telemetria do jogo.");
        InitGameDirectorIntro();
        InitGameDirectorMenu();
        InitGameDirectorWorld();
        InitGameDirectorCredits();
        InitGameDirectorSaveMc();
        // a conferência do editor de código que ficou pendente roda quando a aba dele é aberta; a aba ainda não montada
        // é montada quando aberta (DT-416)
        // DSU8: a troca vem da etapa ou da sub-aba dela (o SelectionChanged sobe de dentro; só as listas de abas contam)
        if (MainTabControl != null) MainTabControl.SelectionChanged += (_, e) =>
        {
            if (e.Source is not TabControl || AbaAtual is not { } t) return;
            if (ReferenceEquals(t, CodeTab)) RunEditorCheck();
            // a revisão de 17/11: o mapa da VRAM já aparece ao abrir a aba (antes ficava vazio até o clique)
            if (ReferenceEquals(t, VramTab)) OnRefreshVramLayoutClick(null, new RoutedEventArgs());
            MontarAba(t);
        };
        // DT-416 (23/10): as abas montadas por código ficam para depois de a janela aparecer (em segundo plano)
        Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(MontarTodasAsAbas, Avalonia.Threading.DispatcherPriority.Background);
        KeyDown += OnMainWindowKeyDown;
        Closing += OnMainWindowClosing;
    }

    /// <summary>As abas montadas por código que ainda não foram montadas (DT-416), na ordem em que eram montadas antes.</summary>
    private readonly List<(TabItem Aba, Action Montar)> _abasPendentes = [];

    /// <summary>Monta a aba depois: quando ela for aberta ou logo depois de a janela aparecer (sem a aba, já).</summary>
    private void MontarDepois(TabItem? aba, Action montar)
    {
        if (aba == null) montar();
        else _abasPendentes.Add((aba, montar));
    }

    /// <summary>Monta a aba agora, se ela ainda espera.</summary>
    internal void MontarAba(TabItem aba)
    {
        int i = _abasPendentes.FindIndex(p => p.Aba == aba);
        if (i < 0) return;
        Action montar = _abasPendentes[i].Montar;
        _abasPendentes.RemoveAt(i);
        montar();
        if (aba == SpritesTab && aba.IsSelected) AbrirSprites(); // o reler da aba é ligado na própria montagem
    }

    /// <summary>Monta as abas que ainda esperam (depois de a janela aparecer; os testes também chamam).</summary>
    internal void MontarTodasAsAbas()
    {
        while (_abasPendentes.Count > 0) MontarAba(_abasPendentes[0].Aba);
    }

    /// <summary>Quantas abas ainda esperam para ser montadas (os testes olham).</summary>
    internal int AbasPendentes => _abasPendentes.Count;

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Dispose();
    }

    public void Dispose()
    {
        // DSU2 (16/11/2026): a janela fechada para todos os relógios. Antes só um parava; os outros (alguns a cada 16 ou
        // 50 ms) seguiam mexendo em controles da janela já fechada. Não aparecia porque o fechar sempre perguntava.
        foreach (DispatcherTimer? t in new[] { _animTimer, _cutTimer, _stickTimer, _directorCreditsTimer, _directorIntroTimer, _timelinePlayTimer,
                     _directorMenuBlinkTimer, _edTimer, _edSaveTimer, _editorTypingTimer, _editorCheckTimer, _fntTimer, _playTimer, _climaTimer,
                     _iaTimer, _telemetryTimer, _telemetriaTimer })
        {
            t?.Stop();
        }
        _saveMcAnimTimer?.Stop();
        _saveMcAnimTimer = null;
        CleanupTemporaryFiles();
        _logWriter?.Dispose();
        _logWriter = null;
        GC.SuppressFinalize(this);
    }
}
