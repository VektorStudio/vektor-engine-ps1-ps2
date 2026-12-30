using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Director;
using Ps1Engine.Core.Hud;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Uma sala na lista "Mapas do projeto".</summary>
public sealed record StructureRoomRow(uint Id, string Title, string Scene, string Doors, string Badges, bool Ok);

/// <summary>Um botão do menu e o destino dele no jogo.</summary>
public sealed record StructureMenuRow(string Label, string Action, string Destination);

/// <summary>Um item da tela de Opções do jogo: aparece ou não.</summary>
public sealed partial class StructureOptionItem : ObservableObject
{
    private readonly Action _changed;

    public StructureOptionItem(string id, string name, bool shown, Action changed, bool enabled = true)
    {
        Id = id;
        Name = name;
        _shown = shown;
        _changed = changed;
        _enabled = enabled;
    }

    public string Id { get; }

    public string Name { get; }

    /// <summary>Dá para mudar (a largura do roteiro, por exemplo, vem sempre marcada).</summary>
    [ObservableProperty] private bool _enabled;

    [ObservableProperty] private bool _shown;

    partial void OnShownChanged(bool value) => _changed();
}

/// <summary>Uma sala para escolher como a inicial.</summary>
public sealed record StructureRoomOption(uint Id, string Name)
{
    public override string ToString() => Id == 0 ? Name : $"{Id} · {Name}";
}

/// <summary>
/// Estrutura do jogo (Game Director, submódulo 3), no padrão MVVM (T11.2): o menu de título e para onde cada botão
/// leva, a sala e a posição do Novo jogo, as salas do projeto com as portas e o que está errado (<see cref="GameStructure"/>).
/// Lê e grava só os arquivos reais do projeto: o mundo (o grafo do Studio, que vai para o rooms.json), o roteiro
/// (game_flow.json, com a validação dele) e o menu gerado pelo submódulo 2 (src/title_menu_data.c).
/// </summary>
public sealed partial class GameStructureViewModel : ObservableObject
{
    private readonly Func<string> _projectDir;
    private readonly Func<WorldFile?> _world;
    private readonly Func<GameFlowDef> _flow;
    private readonly Func<GameFlowDef, string, bool> _saveFlow;
    private readonly Action<uint>? _openRoom;
    private bool _loading;

    public ObservableCollection<StructureMenuRow> Menu { get; } = [];
    public ObservableCollection<StructureRoomRow> Rooms { get; } = [];
    public ObservableCollection<StructureRoomOption> RoomOptions { get; } = [];
    public ObservableCollection<string> Problems { get; } = [];
    public ObservableCollection<string> Warnings { get; } = [];

    [ObservableProperty] private StructureRoomOption? _startRoom;
    [ObservableProperty] private decimal? _startX;
    [ObservableProperty] private decimal? _startY;
    [ObservableProperty] private decimal? _startZ;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _hasProblems;
    [ObservableProperty] private bool _hasWarnings;

    /// <summary>Tela de Opções do jogo: os itens (aparecem ou não) e os valores com que o jogo começa.</summary>
    public ObservableCollection<StructureOptionItem> OptionItems { get; } = [];

    /// <summary>Larguras de tela que o jogador pode escolher nas Opções (a do roteiro sempre; só na altura de 240).</summary>
    public ObservableCollection<StructureOptionItem> WidthItems { get; } = [];
    [ObservableProperty] private string _widthNote = "";
    [ObservableProperty] private decimal? _optBrightness;
    [ObservableProperty] private decimal? _optMusic;
    [ObservableProperty] private decimal? _optSfx;
    [ObservableProperty] private int _optSoundIndex;      // 0 estéreo, 1 mono
    [ObservableProperty] private int _optDifficultyIndex; // 0 fácil, 1 normal, 2 difícil
    [ObservableProperty] private int _optTextSpeedIndex;  // 0 lenta, 1 normal, 2 rápida, 3 na hora
    [ObservableProperty] private bool _optAutoAim;

    /// <summary>Textura perto da câmera (roteiro): 0 desligada, 1 normal (16 px), 2 alta (8 px).</summary>
    [ObservableProperty] private int _textureCorrectionIndex;

    public static IReadOnlyList<string> TextureCorrectionNames { get; } =
        ["Desligada (a textura entorta como no PS1 puro)", "Normal: divide acima de 16 px (+23% CPU na sala)", "Alta: divide acima de 8 px (+55% CPU na sala)"];

    /// <summary>Tremor da câmera por "trauma" (roteiro, item 52d): 0 desligado .. 3 forte.</summary>
    [ObservableProperty] private int _cameraShakeIndex;

    public static IReadOnlyList<string> CameraShakeNames { get; } =
        ["Desligado (a câmera nunca treme)", "Fraco", "Normal (o golpe treme a tela por até 1 s)", "Forte"];

    /// <summary>G2: a troca entre as câmeras fixas da sala: 0 = corte seco, 1 = escurecer rápido.</summary>
    [ObservableProperty] private int _cameraCutIndex;

    public static IReadOnlyList<string> CameraCutNames { get; } =
        ["Corte seco (como Resident Evil)", "Escurecer rápido (some no preto e volta em 1/6 s)"];

    /// <summary>O alvo de quadros por segundo (roteiro, 22/10): 0 = 60, 1 = 30. O robô de QA do gate reprova o que passar.</summary>
    [ObservableProperty] private int _fpsIndex;
    [ObservableProperty] private int _demoIndex;

    /// <summary>O modo demonstração (item 58, 4b): os segundos parado na tela de início; a ordem de <see cref="DemoSecondsOptions"/>.</summary>
    public static IReadOnlyList<string> DemoNames { get; } = ["Desligada", "10 s parado na tela de início", "20 s", "30 s", "60 s"];

    public static readonly int[] DemoSecondsOptions = [0, 10, 20, 30, 60];

    public static IReadOnlyList<string> FpsNames { get; } =
        ["60 quadros/s (o quadro inteiro em 263 linhas)", "30 quadros/s (em 526 linhas: o dobro para desenhar)"];

    /// <summary>O estilo da barra de vida (hud.json, 22/10): o jogo leva só este; a ordem de <see cref="HudStyle"/>.</summary>
    [ObservableProperty] private int _hudStyleIndex;

    /// <summary>O que o estilo escolhido faz (ou o erro do hud.json).</summary>
    [ObservableProperty] private string _hudNote = "";

    /// <summary>A foto do estilo escolhido desenhado no PS1 (o HUDSHOT do gate do emulador).</summary>
    [ObservableProperty] private Bitmap? _hudPreview;

    public static IReadOnlyList<string> HudStyleNames => GameHud.StyleNames;

    private static readonly string[] HudPhotos = ["ecg", "barra", "rosto", "orbe"];

    public static IReadOnlyList<string> SoundNames { get; } = ["Estéreo", "Mono"];
    public static IReadOnlyList<string> DifficultyNames { get; } = ["Fácil (metade do dano)", "Normal", "Difícil (o dobro do dano)"];
    public static IReadOnlyList<string> TextSpeedNames { get; } = ["Lenta (15 letras/s)", "Normal (30 letras/s)", "Rápida (60 letras/s)", "Na hora"];

    /// <summary>O último relatório (para quem quiser ler direto, como os testes).</summary>
    public GameStructureReport? Report { get; private set; }

    /// <param name="projectDir">pasta do projeto ativo</param>
    /// <param name="world">o mundo como está no Studio (null = o projeto não tem mundo)</param>
    /// <param name="flow">o roteiro gravado</param>
    /// <param name="saveFlow">grava um roteiro novo com a validação; false se recusou</param>
    /// <param name="openRoom">abre a sala no Viewport (opcional)</param>
    public GameStructureViewModel(Func<string> projectDir, Func<WorldFile?> world, Func<GameFlowDef> flow,
        Func<GameFlowDef, string, bool> saveFlow, Action<uint>? openRoom = null)
    {
        _projectDir = projectDir ?? throw new ArgumentNullException(nameof(projectDir));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _saveFlow = saveFlow ?? throw new ArgumentNullException(nameof(saveFlow));
        _openRoom = openRoom;
    }

    /// <summary>Lê de novo o mundo, o roteiro e o menu e refaz as listas (não grava nada).</summary>
    [RelayCommand]
    public void Reload()
    {
        string dir = _projectDir();
        WorldFile world = _world() ?? new WorldFile();
        GameFlowDef flow = _flow();
        GameStructureReport r = GameStructure.Analyze(dir, world, flow, GameStructure.ReadMenu(dir));
        Report = r;
        _loading = true;
        try
        {
            Menu.Clear();
            foreach (StructureMenuItem m in r.Menu) Menu.Add(new StructureMenuRow(m.Label, ActionName(m.Action), m.Destination));
            Rooms.Clear();
            foreach (StructureRoom s in r.Rooms)
            {
                var badges = new List<string>();
                if (s.IsStart) badges.Add("▶ inicial");
                if (s.IsEnding) badges.Add("🏁 final");
                if (!s.SceneExists) badges.Add("✖ sem cena");
                if (!s.Reachable) badges.Add("⚠ sem caminho");
                string doors = s.DoorsTo.Count == 0 ? "sem portas" : "portas para " + string.Join(", ", s.DoorsTo);
                Rooms.Add(new StructureRoomRow(s.Id, $"{s.Id} · {s.Name}", s.Scene, doors, string.Join("  ", badges), s.SceneExists && s.Reachable));
            }
            // a lista da caixa só é refeita quando as salas mudam: refazer durante a escolha deixava a caixa em branco
            var options = new List<StructureRoomOption> { new(0, "a primeira da lista") };
            options.AddRange(world.Rooms.Select(room => new StructureRoomOption(room.Id, room.Name)));
            if (!options.SequenceEqual(RoomOptions))
            {
                RoomOptions.Clear();
                foreach (StructureRoomOption o in options) RoomOptions.Add(o);
            }
            StartRoom = RoomOptions.FirstOrDefault(o => o.Id == flow.StartRoom) ?? RoomOptions[0];
            GameOptionsDef opt = flow.OptionsScreen ?? new GameOptionsDef();
            if (OptionItems.Count == 0)
            {
                foreach ((string id, string name) in GameOptionsDef.Items) OptionItems.Add(new StructureOptionItem(id, name, opt.Show.Contains(id), OnOptionItemChanged));
            }
            else
            {
                foreach (StructureOptionItem it in OptionItems) it.Shown = opt.Show.Contains(it.Id);
            }
            var player = flow.PlayerScreenWidths ?? [];
            bool tall = ScreenMode.IsInterlaced(flow.ScreenHeight);
            if (WidthItems.Count == 0)
            {
                foreach (int w in ScreenMode.Widths) WidthItems.Add(new StructureOptionItem(w.ToString(CultureInfo.InvariantCulture), $"{w}x240", false, OnWidthItemChanged));
            }
            foreach (StructureOptionItem it in WidthItems)
            {
                int w = int.Parse(it.Id, CultureInfo.InvariantCulture);
                it.Shown = w == flow.ScreenWidth || (!tall && player.Contains(w));
                it.Enabled = !tall && w != flow.ScreenWidth;
            }
            WidthNote = tall
                ? "A tela do roteiro tem 480 linhas (entrelaçada): a largura não troca no jogo."
                : $"A {flow.ScreenWidth}x240 é a do roteiro (6. Roteiro). Marque outras para o jogador escolher em Opções → Resolução; a VRAM fica reservada para a maior.";
            OptBrightness = opt.Brightness;
            OptMusic = opt.Music;
            OptSfx = opt.Sfx;
            OptSoundIndex = opt.Mono ? 1 : 0;
            OptDifficultyIndex = opt.Difficulty;
            OptTextSpeedIndex = opt.TextSpeed;
            OptAutoAim = opt.AutoAim;
            TextureCorrectionIndex = Math.Clamp(flow.TextureCorrection, 0, 2);
            CameraShakeIndex = Math.Clamp(flow.CameraShake, 0, 3);
            CameraCutIndex = Math.Clamp(flow.CameraCut, 0, 1);
            FpsIndex = flow.FramesPerSecond == 30 ? 1 : 0;
            DemoIndex = Math.Max(0, Array.IndexOf(DemoSecondsOptions, flow.DemoSeconds));
            try
            {
                HudStyleIndex = (int)HudFile.LoadOrDefaults(dir).Style;
                ShowHud();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                HudStyleIndex = 0;
                HudNote = "✖ hud.json com erro (" + ex.Message + "): escolha um estilo para gravar de novo.";
                HudPreview = Photo(0);
            }
            float[] p = flow.StartPosition is { Length: 3 } sp ? sp : [0, 0, 8];
            StartX = (decimal)p[0];
            StartY = (decimal)p[1];
            StartZ = (decimal)p[2];
            Problems.Clear();
            foreach (string s in r.Problems) Problems.Add("✖ " + s);
            Warnings.Clear();
            foreach (string s in r.Warnings) Warnings.Add("⚠ " + s);
            HasProblems = Problems.Count > 0;
            HasWarnings = Warnings.Count > 0;
            Summary = string.Create(CultureInfo.InvariantCulture,
                $"{r.Rooms.Count} sala(s), {world.Portals.Count} porta(s), {r.Menu.Count} botão(ões) no menu — {(r.Problems.Count == 0 ? "sem problemas" : $"{r.Problems.Count} problema(s)")}{(r.Warnings.Count > 0 ? $", {r.Warnings.Count} aviso(s)" : "")}");
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Grava a sala e a posição do Novo jogo no roteiro. False se o roteiro recusou (os campos voltam ao gravado).</summary>
    public bool ApplyStart()
    {
        GameFlowDef next = _flow().Clone();
        next.StartRoom = StartRoom?.Id ?? 0;
        next.StartPosition = [(float)(StartX ?? 0), (float)(StartY ?? 0), (float)(StartZ ?? 8)];
        bool ok = _saveFlow(next, next.StartRoom == 0 ? "Novo jogo na primeira sala" : $"Novo jogo na sala {next.StartRoom}");
        Reload();
        return ok;
    }

    private void OnOptionItemChanged()
    {
        if (!_loading) ApplyOptions();
    }

    private void OnWidthItemChanged()
    {
        if (!_loading) ApplyWidths();
    }

    /// <summary>Grava as larguras que o jogador pode escolher. False se o roteiro recusou.</summary>
    public bool ApplyWidths()
    {
        GameFlowDef next = _flow().Clone();
        next.PlayerScreenWidths = WidthItems.Where(i => i.Shown && i.Enabled).Select(i => int.Parse(i.Id, CultureInfo.InvariantCulture)).ToList();
        bool ok = _saveFlow(next, next.PlayerScreenWidths.Count == 0 ? "resolução só a do roteiro" : "resolução: o jogador escolhe " + string.Join("/", ScreenMode.WidthsOf(next)));
        Reload();
        return ok;
    }

    /// <summary>Grava a tela de Opções (itens e valores iniciais) no roteiro. False se o roteiro recusou.</summary>
    public bool ApplyOptions()
    {
        GameFlowDef next = _flow().Clone();
        next.OptionsScreen = new GameOptionsDef
        {
            Show = OptionItems.Where(i => i.Shown).Select(i => i.Id).ToList(),
            Brightness = (int)(OptBrightness ?? 0),
            Music = (int)(OptMusic ?? 10),
            Sfx = (int)(OptSfx ?? 10),
            Mono = OptSoundIndex == 1,
            Difficulty = OptDifficultyIndex,
            TextSpeed = OptTextSpeedIndex,
            AutoAim = OptAutoAim,
        };
        bool ok = _saveFlow(next, "tela de Opções");
        Reload();
        return ok;
    }

    /// <summary>Grava a textura perto da câmera no roteiro. False se recusou.</summary>
    public bool ApplyTextureCorrection()
    {
        GameFlowDef next = _flow().Clone();
        next.TextureCorrection = TextureCorrectionIndex;
        bool ok = _saveFlow(next, "textura perto da câmera: " + TextureCorrectionNames[Math.Clamp(TextureCorrectionIndex, 0, 2)]);
        Reload();
        return ok;
    }

    /// <summary>G2: grava a troca entre as câmeras da sala no roteiro. False se recusou.</summary>
    public bool ApplyCameraCut()
    {
        GameFlowDef next = _flow().Clone();
        next.CameraCut = CameraCutIndex;
        bool ok = _saveFlow(next, "troca de câmera: " + CameraCutNames[Math.Clamp(CameraCutIndex, 0, 1)]);
        Reload();
        return ok;
    }

    /// <summary>Grava o tremor da câmera no roteiro. False se recusou.</summary>
    public bool ApplyCameraShake()
    {
        GameFlowDef next = _flow().Clone();
        next.CameraShake = CameraShakeIndex;
        bool ok = _saveFlow(next, "tremor da câmera: " + CameraShakeNames[Math.Clamp(CameraShakeIndex, 0, 3)]);
        Reload();
        return ok;
    }

    /// <summary>Grava o alvo de quadros por segundo no roteiro. False se recusou.</summary>
    public bool ApplyDemo()
    {
        GameFlowDef next = _flow().Clone();
        next.DemoSeconds = DemoSecondsOptions[Math.Clamp(DemoIndex, 0, DemoSecondsOptions.Length - 1)];
        bool ok = _saveFlow(next, next.DemoSeconds > 0 ? $"demonstração: {next.DemoSeconds} s parado na tela de início" : "demonstração desligada");
        Reload();
        return ok;
    }

    public bool ApplyFps()
    {
        GameFlowDef next = _flow().Clone();
        next.FramesPerSecond = FpsIndex == 1 ? 30 : 60;
        bool ok = _saveFlow(next, "quadros por segundo: " + next.FramesPerSecond);
        Reload();
        return ok;
    }

    /// <summary>
    /// Grava o estilo da barra de vida no hud.json (o próximo build leva só ele; o retrato do Rosto só vai para o disco
    /// com o Rosto). False se o projeto não tem Makefile (não é um jogo).
    /// </summary>
    public bool ApplyHudStyle()
    {
        string dir = _projectDir();
        if (!File.Exists(Path.Combine(dir, "Makefile"))) return false;
        var f = new HudFile { Style = (HudStyle)Math.Clamp(HudStyleIndex, 0, HudPhotos.Length - 1) };
        f.Save(dir);
        ShowHud();
        return true;
    }

    private void ShowHud()
    {
        int i = Math.Clamp(HudStyleIndex, 0, HudPhotos.Length - 1);
        HudNote = GameHud.StyleHelp[i] + (i == (int)HudStyle.Rosto
            ? " O retrato vai para o disco (" + GameHud.PortraitAsset + "; sem ele, um provisório)."
            : " Só este estilo vai para o jogo; o retrato do Rosto fica fora do disco.");
        HudPreview = Photo(i);
    }

    /// <summary>A foto do estilo (null nos testes sem o Avalonia, ou se o recurso faltar).</summary>
    private static Bitmap? Photo(int i)
    {
        try
        {
            using Stream s = AssetLoader.Open(new Uri($"avares://Ps1Engine.Studio/Assets/hud/{HudPhotos[i]}.png"));
            return new Bitmap(s);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException or IOException)
        {
            return null;
        }
    }

    /// <summary>Abre a sala no Viewport 3D.</summary>
    [RelayCommand]
    public void OpenRoom(uint id) => _openRoom?.Invoke(id);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading) return;
        if (e.PropertyName is nameof(StartRoom) or nameof(StartX) or nameof(StartY) or nameof(StartZ)) ApplyStart();
        else if (e.PropertyName == nameof(TextureCorrectionIndex)) ApplyTextureCorrection();
        else if (e.PropertyName == nameof(CameraShakeIndex)) ApplyCameraShake();
        else if (e.PropertyName == nameof(CameraCutIndex)) ApplyCameraCut();
        else if (e.PropertyName == nameof(FpsIndex)) ApplyFps();
        else if (e.PropertyName == nameof(DemoIndex)) ApplyDemo();
        else if (e.PropertyName == nameof(HudStyleIndex)) ApplyHudStyle();
        else if (e.PropertyName is nameof(OptBrightness) or nameof(OptMusic) or nameof(OptSfx) or nameof(OptSoundIndex)
                 or nameof(OptDifficultyIndex) or nameof(OptTextSpeedIndex) or nameof(OptAutoAim)) ApplyOptions();
    }

    private static string ActionName(TitleMenuActionKind a) => a switch
    {
        TitleMenuActionKind.NewGame => "Novo jogo",
        TitleMenuActionKind.LoadGame => "Continuar",
        TitleMenuActionKind.Options => "Opções",
        TitleMenuActionKind.Credits => "Créditos",
        TitleMenuActionKind.Exit => "Sair",
        TitleMenuActionKind.SoundTest => "Sala de som",
        _ => a.ToString(),
    };
}
