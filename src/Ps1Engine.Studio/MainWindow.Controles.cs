using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Ps1Engine.Core.Hud;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — aba Controles: o controle do PS1 clicável (simula o jogo), o boneco palito com a animação que o jogo
/// faria e o editor do botão de cada ação, com o analógico (ligar/desligar no projeto, zona morta, função de cada
/// eixo). As escolhas vão para <c>controls.json</c> e viram <c>src/controls_data.c</c> (Salvar e F5).
/// No padrão MVVM desde 10/11 (DT-82, R7): a regra é o <see cref="ControlesViewModel"/> e a tela, o trecho da aba no
/// MainWindow.axaml; aqui ficam só o controle desenhado, o boneco e a geração dos arquivos do jogo.
/// </summary>
public partial class MainWindow
{
    private List<SceneObject> _stickObjects = [];
    private SceneObject? _stickRoot;
    private string _stickClip = "parado";
    private float _stickFrame;
    private DispatcherTimer? _stickTimer;

    /// <summary>O view model da aba (criado na primeira vez que a aba é preenchida).</summary>
    internal ControlesViewModel ControlesVm => _controlesVm ??= CriarControlesVm();

    private ControlesViewModel? _controlesVm;

    internal ControlsFile GameControlsFile => ControlesVm.Controles;

    internal string StickClip => _stickClip;

    internal StickPose? StickPoseNow => CtlFigure?.Pose;

    internal ResolvedInput ControlsResolvedNow => ControlesVm.Resolvido;

    private ControlesViewModel CriarControlesVm()
    {
        var vm = new ControlesViewModel(() => CtlPad?.Snapshot ?? new PadSnapshot(PadButton.None), AppendLog);
        vm.Atualizado += (_, _) => OnControlesAtualizados();
        vm.MostrarPedido += (_, i) => ShowAction(i);
        if (CtlRoot != null) CtlRoot.DataContext = vm;
        return vm;
    }

    /// <summary>Carrega controls.json do projeto, o personagem do boneco e preenche a aba.</summary>
    internal void InitControlsTab()
    {
        ControlsFile controles;
        try
        {
            controles = ControlsFile.LoadOrDefaults(ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            AppendLog($"✖ controls.json inválido ({ex.Message}); usando os controles padrão.");
            controles = ControlsFile.Defaults();
        }
        LoadStickCharacter();
        ControlesVm.Carregar(controles);
        if (CtlPad != null)
        {
            CtlPad.Changed -= OnCtlPadChanged;
            CtlPad.Changed += OnCtlPadChanged;
            CtlPad.ButtonClicked -= OnCtlPadButtonClicked;
            CtlPad.ButtonClicked += OnCtlPadButtonClicked;
        }
        if (_stickTimer == null)
        {
            _stickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / AnimationClip.Fps) };
            _stickTimer.Tick += (_, _) =>
            {
                if (CtlTab?.IsSelected == true) AdvanceStick(1);
            };
            _stickTimer.Start();
        }
    }

    /// <summary>O jogador do projeto (characters/), para o boneco ter as mesmas animações do jogo; senão o Soldado pronto.</summary>
    private void LoadStickCharacter()
    {
        _stickObjects = [];
        _stickRoot = null;
        string dir = Path.Combine(ProjectContext.ProjectDir, CharacterBuilder.Folder);
        if (Directory.Exists(dir))
        {
            foreach (string f in Directory.GetFiles(dir, "*" + CharacterBuilder.Extension).OrderBy(f => f, StringComparer.Ordinal))
            {
                try
                {
                    var (root, objs) = CharacterBuilder.Load(f);
                    if (root.Profile is { Role: CharacterRole.Inimigo }) continue;
                    _stickRoot = root;
                    _stickObjects = objs;
                    break;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    AppendLog($"⚠️ Personagem '{Path.GetFileName(f)}' não abriu para o boneco: {ex.Message}");
                }
            }
        }
        if (_stickRoot == null)
        {
            _stickObjects = CharacterPresets.Create("Soldado", Vector3.Zero);
            _stickRoot = _stickObjects[0];
        }
    }

    /// <summary>Troca os botões de uma ação (ids do controls.json; null = sem). Usado pelos testes.</summary>
    internal void SetControlBinding(string actionId, string? first, string? second) => ControlesVm.TrocarBotoes(actionId, first, second);

    /// <summary>
    /// F5 e Salvar: gera src/hud_data.c do hud.json (o estilo escolhido na 🗺️ Estrutura do jogo, que já grava o
    /// arquivo) e o retrato provisório do Rosto, se faltar.
    /// </summary>
    private bool BuildGameHud()
    {
        HudBuildResult r = GameHud.Build(ProjectContext.ProjectDir);
        foreach (string l in r.Log) AppendLog("❤ " + l);
        foreach (string p in r.Problems) AppendLog("✖ Barra de vida: " + p);
        return r.Ok;
    }

    private void OnCtlDeadzoneKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyDeadzoneField();
    }

    private void OnCtlDeadzoneCommit(object? sender, RoutedEventArgs e) => ApplyDeadzoneField();

    /// <summary>Lê a zona morta digitada (5..60%). Fora disso, recusa e volta ao valor anterior.</summary>
    internal bool ApplyDeadzoneField() => ControlesVm.AplicarZonaMorta();

    private void OnCtlReleaseAllClick(object? sender, RoutedEventArgs e) => CtlPad?.ReleaseAll();

    private void OnCtlAnalogModeClick(object? sender, RoutedEventArgs e)
    {
        if (CtlPad != null) CtlPad.AnalogMode = !CtlPad.AnalogMode;
    }

    private void OnCtlSaveClick(object? sender, RoutedEventArgs e) => SaveControls();

    /// <summary>Grava controls.json e gera controls_data.c. Com erro no mapa, não grava.</summary>
    internal bool SaveControls() => ControlesVm.Gravar(ProjectContext.ProjectDir) && BuildGameHud() && BuildGameControls();

    /// <summary>F5 e Salvar: grava as escolhas da aba (se válidas) e gera src/controls_data.c.</summary>
    private bool BuildGameControls()
    {
        ControlsFile controles = ControlesVm.Controles;
        if (GameControls.Check(controles).Errors.Count == 0 && File.Exists(Path.Combine(ProjectContext.ProjectDir, "Makefile")))
        {
            controles.Save(ProjectContext.ProjectDir);
        }
        ControlsBuildResult r = GameControls.Build(ProjectContext.ProjectDir);
        foreach (string w in r.Warnings) AppendLog("⚠️ Controles: " + w);
        foreach (string p in r.Problems) AppendLog("✖ Controles: " + p);
        if (r.Ok) AppendLog(r.DataWritten ? "🎮 Controles: src/controls_data.c gerado." : "🎮 Controles: src/controls_data.c já estava em dia.");
        return r.Ok;
    }

    /// <summary>Aperta no controle os botões da ação (e o que ela precisa: andar para correr, mirar para atirar).</summary>
    internal void ShowAction(int index)
    {
        if (CtlPad == null) return;
        PadButton m = ControlesVm.BotoesParaMostrar(index);
        CtlPad.ReleaseAll();
        CtlPad.Pressed = m;
    }

    private void OnCtlPadButtonClicked(object? sender, PadButton b) => ControlesVm.BotaoClicado(b);

    private void OnCtlPadChanged(object? sender, EventArgs e) => ControlesVm.Atualizar();

    /// <summary>O view model refez o estado: a animação do boneco recomeça se o clipe mudou, e o destaque do controle.</summary>
    private void OnControlesAtualizados()
    {
        string clip = ControlesVm.Resolvido.Clip;
        if (clip != _stickClip)
        {
            _stickClip = clip;
            _stickFrame = 0;
        }
        if (CtlPad != null) CtlPad.Highlight = ControlesVm.Destaque;
        AdvanceStick(0);
    }

    /// <summary>Avança a animação do boneco (atirar recomeça ao acabar, como no jogo) e redesenha.</summary>
    internal void AdvanceStick(int frames)
    {
        if (_stickRoot == null || CtlFigure == null) return;
        AnimationClip? clip = _stickRoot.Clips?.FirstOrDefault(c => c.Name == _stickClip) ?? (_stickRoot.Clips is { Count: > 0 } all ? all[0] : null);
        if (clip != null)
        {
            _stickFrame += frames;
            if (_stickFrame >= clip.FrameCount) _stickFrame = clip.Loop || clip.Name == "atirar" ? 0 : clip.FrameCount - 1;
        }
        CtlFigure.Pose = StickFigure.Evaluate(_stickObjects, _stickRoot, clip, _stickFrame);
        ResolvedInput r = ControlesVm.Resolvido;
        var held = GameControls.Actions.Where((_, i) => (r.Held & (1u << i)) != 0).Select(a => a.Label).ToList();
        string action = held.Count > 0 ? string.Join(" + ", held) + " · " : string.Empty;
        CtlFigure.Caption = $"{action}animação: {_stickClip} (quadro {(int)_stickFrame})";
        CtlFigure.InvalidateVisual();
    }
}
