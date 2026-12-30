using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Aba 🧠 IA no padrão MVVM (T11.2): a IA de cada personagem em script (ia/&lt;nome&gt;.ps1ia, linguagem do AiCompiler),
/// a compilação ao salvar (erros com a linha) e o simulador — o que o inimigo sente e um quadro de 100 ms por clique,
/// com a mesma VM que o jogo roda (o AIVMTEST confere). Lê e grava só o projeto; a tela é Views/AiPanel.axaml.
/// </summary>
public sealed partial class AiScriptViewModel : ObservableObject
{
    // lidos na hora (não num campo estático): o pincel do tema é o da thread de quem usa (Tema.Pincel)
    private static IBrush Normal => Tema.Pincel("#A6ADC8");
    private static IBrush Good => Tema.Pincel("#A6E3A1");
    private static IBrush Bad => Tema.Pincel("#F38BA8");

    private readonly Func<string> _projectDir;
    private AiProgram? _prog;
    private AiMemory _mem = new();
    private int _stateMs;

    public const string Help =
        "personagem \"Nome\"   var x = 0   estado nome   se cond / senao / fim   ir estado   x = expressão\n" +
        "LER: distancia  angulo (-180..180)  ve (0/1)  vida  vida_max  vida_jogador  tempo (ms no estado)  alcance  visao\n" +
        "     animacao_acabou  aleatorio(n)  abs(x)  min(a,b)  max(a,b)   números: 8m  50cm  2s  300ms  90°\n" +
        "     + - * / %   < <= > >= == !=   e  ou  nao\n" +
        "FAZER: parar  andar_para_jogador [correndo]  fugir_do_jogador [correndo]  andar_frente [correndo]\n" +
        "       olhar_para_jogador  girar graus_por_s  atacar  animar \"clipe\"  som ID  emitir N (quando sinal N)";

    public ObservableCollection<string> Characters { get; } = [];

    [ObservableProperty] private string? _selectedCharacter;
    [ObservableProperty] private string _script = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private IBrush _statusBrush = Normal;
    [ObservableProperty] private string _simOutput = "";

    // o que o inimigo sente no simulador
    [ObservableProperty] private decimal? _dist = 10;
    [ObservableProperty] private decimal? _angle = 0;
    [ObservableProperty] private decimal? _health = 50;
    [ObservableProperty] private decimal? _healthMax = 50;
    [ObservableProperty] private decimal? _range = 1.2m;
    [ObservableProperty] private decimal? _sight = 12;
    [ObservableProperty] private bool _sees = true;
    [ObservableProperty] private bool _animDone;

    public AiScriptViewModel(Func<string> projectDir)
    {
        _projectDir = projectDir ?? throw new ArgumentNullException(nameof(projectDir));
        RefreshCharacters();
    }

    private string Name => SelectedCharacter ?? "Inimigo";

    /// <summary>Os personagens do projeto; escolhe o primeiro.</summary>
    public void RefreshCharacters()
    {
        Characters.Clear();
        foreach (string n in AiCompiler.CharacterNames(_projectDir())) Characters.Add(n);
        SelectedCharacter = Characters.Count > 0 ? Characters[0] : null;
        if (Characters.Count == 0) SetStatus("Nenhum personagem no projeto: crie um no Viewport 3D (Adicionar → Personagem).", Normal);
    }

    partial void OnSelectedCharacterChanged(string? value) => LoadScript();

    private void SetStatus(string text, IBrush brush)
    {
        Status = text;
        StatusBrush = brush;
    }

    private void LoadScript()
    {
        if (SelectedCharacter is not { } name) return;
        string path = AiCompiler.PathFor(_projectDir(), name);
        bool has = File.Exists(path);
        Script = has ? File.ReadAllText(path) : string.Empty;
        SetStatus(has ? $"ia/{Path.GetFileName(path)}" : $"{name} ainda não tem script: usa a IA de sempre. \"Modelo\" escreve um ponto de partida.", Normal);
        _prog = has ? AiCompiler.Compile(Script, Path.GetFileName(path)) : null;
        ResetSimulation();
    }

    /// <summary>"📄 Modelo": a IA de sempre, como ponto de partida.</summary>
    [RelayCommand]
    private void UseTemplate() => Script = AiCompiler.Template(Name);

    [RelayCommand]
    private void Save() => SaveScript(Script);

    /// <summary>Compila; sem erro, grava ia/&lt;nome&gt;.ps1ia e o src/ai_data.c. O personagem precisa ser o escolhido.</summary>
    public bool SaveScript(string text)
    {
        AiProgram p = AiCompiler.Compile(text);
        if (p.Ok && p.Character != Name) p.Errors.Add($"o script diz personagem \"{p.Character}\", mas o escolhido é \"{Name}\"");
        if (!p.Ok)
        {
            SetStatus("✖ " + string.Join("  ·  ", p.Errors.Take(6)), Bad);
            return false;
        }
        string path = AiCompiler.PathFor(_projectDir(), Name);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            List<string> errs = AiCompiler.BuildProject(_projectDir());
            if (errs.Count > 0) throw new InvalidDataException(string.Join("; ", errs));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            SetStatus("✖ " + ex.Message, Bad);
            return false;
        }
        Script = text;
        _prog = p;
        ResetSimulation();
        SetStatus(string.Create(CultureInfo.InvariantCulture,
            $"✔ {Name}: {p.States.Count} estado(s) ({string.Join(", ", p.States)}), {p.Vars.Count} variável(is), {p.Code.Length} bytes. Salvo em ia/{Path.GetFileName(path)} (o F5 leva para o jogo)."), Good);
        return true;
    }

    /// <summary>"🗑 Sem script": o personagem volta para a IA de sempre.</summary>
    [RelayCommand]
    private void Remove()
    {
        string path = AiCompiler.PathFor(_projectDir(), Name);
        if (!File.Exists(path)) return;
        File.Delete(path);
        AiCompiler.BuildProject(_projectDir());
        LoadScript();
    }

    [RelayCommand]
    public void ResetSimulation()
    {
        _mem = new AiMemory();
        for (int v = 0; _prog != null && v < _prog.VarInit.Count; v++) _mem.Vars[v] = _prog.VarInit[v];
        _stateMs = 0;
        SimOutput = _prog is { Ok: true } p && p.States.Count > 0 ? $"estado: {p.States[0]} (início)" : "(salve um script válido para simular)";
    }

    /// <summary>"▶ 1 quadro (100 ms)".</summary>
    [RelayCommand]
    private void StepFrame() => Step();

    /// <summary>Um quadro de 100 ms com o que está nos campos. Devolve o texto mostrado.</summary>
    public string Step()
    {
        if (_prog is not { Ok: true } p || p.States.Count == 0) return SimOutput;
        static int I(decimal? n, decimal scale) => (int)Math.Round((n ?? 0) * scale);
        var s = new AiSense
        {
            Dist = I(Dist, 1024), Angle = I(Angle, 1), Visible = Sees ? 1 : 0, Health = I(Health, 1), HealthMax = I(HealthMax, 1),
            PlayerHealth = 100, StateMs = _stateMs, AnimDone = AnimDone ? 1 : 0, AttackRange = I(Range, 1024), SightRange = I(Sight, 1024),
        };
        string before = p.States[_mem.State];
        int ops = AiCompiler.Tick(p, _mem, s, out AiIntent it);
        _stateMs = _mem.Changed ? 0 : _stateMs + 100;
        string move = it.Move switch { 1 => "anda para o jogador", 2 => "foge do jogador", 3 => "anda para a frente", _ => "parado" };
        var lines = new List<string>
        {
            _mem.Changed ? $"estado: {before} → {p.States[_mem.State]}" : $"estado: {before} ({_stateMs} ms)",
            $"movimento: {move}{(it.Move != 0 && it.Run != 0 ? ", correndo" : "")}",
        };
        if (it.Attack != 0) lines.Add("ATACA (se estiver no alcance e sem recarga)");
        if (it.Look != 0) lines.Add("vira para o jogador");
        if (it.Turn != 0) lines.Add($"gira {it.Turn}°/s");
        if (it.Anim >= 0) lines.Add($"clipe: {p.Strings[it.Anim]}");
        if (it.Sound >= 0) lines.Add($"som: {p.Strings[it.Sound]}");
        if (it.Signal != 0) lines.Add($"emite o sinal {it.Signal}");
        if (it.Overrun != 0) lines.Add("⚠ passou de 256 instruções: o estado foi cortado");
        lines.Add($"variáveis: {string.Join(", ", p.Vars.Select((v, i) => $"{v}={_mem.Vars[i]}"))}");
        lines.Add($"{ops} instruções");
        SimOutput = string.Join("\n", lines);
        return SimOutput;
    }
}
