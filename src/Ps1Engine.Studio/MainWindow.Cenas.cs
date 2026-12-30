using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Editor de cenas (cutscenes) embaixo do Viewport 3D, como a linha do tempo de um editor de vídeo: lista de cenas,
/// transporte (tocar, pausar, parar, quadro a quadro, repetir, velocidade, código de tempo), zoom e encaixe, cinco
/// trilhas (câmera, jogador, legendas, sons, fades), editar (mover, aparar, cortar na agulha, duplicar, copiar, colar,
/// apagar, desfazer/refazer) e o inspetor do item escolhido. Com a "Prévia no Viewport" ligada, o Viewport olha pela
/// câmera da cena no instante da agulha e mostra a tela do PS1 (faixas, legenda, fade) e o jogador. Grava em
/// cutscenes.json; o build gera o C (CutsceneCodegen) e o jogo toca (cutscene.c).
/// </summary>
public partial class MainWindow
{
    private CutsceneEditor? _cut;
    private string? _cutProject;
    private CutsceneTimelineControl? _cutTimeline;
    private ComboBox? _cutList;
    private TextBlock? _cutTimecode;
    private StackPanel? _cutInspector;
    private CheckBox? _cutPreviewCheck, _cutLoopCheck, _cutSnapCheck;
    private ComboBox? _cutSpeedCombo;
    private Button? _cutPlayButton;
    private DispatcherTimer? _cutTimer;
    private readonly Stopwatch _cutClock = new();
    private bool _cutSyncing;
    private readonly Dictionary<string, Control> _cutFields = [];

    private static readonly float[] CutSpeeds = [0.25f, 0.5f, 1f, 2f];

    /// <summary>O editor das cenas do projeto aberto (lido do cutscenes.json uma vez por projeto).</summary>
    internal CutsceneEditor CutEditor
    {
        get
        {
            string? dir = ProjectContext.ProjectDir;
            if (_cut == null || !SameDir(dir, _cutProject))
            {
                _cutProject = dir;
                CutscenesFile file;
                try
                {
                    file = dir != null ? CutscenesFile.Load(dir) : new CutscenesFile();
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                {
                    AppendLog($"✖ cutscenes.json ilegível: {ex.Message} (começando sem cenas).");
                    file = new CutscenesFile();
                }
                if (_cut == null)
                {
                    _cut = new CutsceneEditor(file);
                    _cut.Changed += OnCutEditorChanged;
                }
                _cut.Reset(file);
                if (_cutTimeline != null) _cutTimeline.Editor = _cut;
            }
            return _cut;
        }
    }

    private static bool SameDir(string? a, string? b) =>
        a == null || b == null ? a == b
            : string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>A prévia está ligada (o Viewport olha pela câmera da cena).</summary>
    internal bool CutPreviewOn => _cutPreviewCheck?.IsChecked == true;

    internal bool CutPlaying => _cutTimer?.IsEnabled == true;

    internal IReadOnlyDictionary<string, Control> CutFields => _cutFields;

    internal CutsceneTimelineControl? CutTimeline => _cutTimeline;

    // ------------------------------------------------------------------ montar o painel

    private void OnToggleCutsceneDockClick(object? sender, RoutedEventArgs e) => ShowCutsceneDock(VpCutsceneDock?.IsVisible != true);

    /// <summary>Mostra/esconde o editor de cenas embaixo do Viewport.</summary>
    internal void ShowCutsceneDock(bool show)
    {
        if (VpCutsceneDock == null) return;
        if (show && VpCutsceneDock.Child == null) BuildCutsceneDock();
        VpCutsceneDock.IsVisible = show;
        if (!show)
        {
            StopCutscene();
            if (_cutPreviewCheck != null) _cutPreviewCheck.IsChecked = false;
            ClearCutPreview();
        }
        else
        {
            _ = CutEditor;
            if (CutEditor.Current == null && CutEditor.File.Cutscenes.Count > 0) CutEditor.Open(0);
            RefreshCutsceneDock();
            Dispatcher.UIThread.Post(() => _cutTimeline?.ZoomToFit());
        }
        if (BtnVpCutscenes != null) BtnVpCutscenes.Background = Tema.Pincel(show ? "#89B4FA" : "#313244");
        if (BtnVpCutscenes != null) BtnVpCutscenes.Foreground = Tema.Pincel(show ? "#11111B" : "#CDD6F4");
    }

    private static Button CutButton(string text, string tip, Action click, string? bg = null)
    {
        var b = new Button
        {
            Content = text, FontSize = 11, Padding = new Thickness(7, 3), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 2, 2),
            Background = Tema.Pincel(bg ?? "#313244"), Foreground = Tema.Pincel(bg != null ? "#11111B" : "#CDD6F4"),
        };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private static Border CutSep() => new() { Width = 1, Background = Tema.Pincel("#45475A"), Margin = new Thickness(5, 2) };

    private static TextBlock CutLabel(string s, string color = "#A6ADC8") => new()
    {
        Text = s, Foreground = Tema.Pincel(color), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0),
    };

    private void BuildCutsceneDock()
    {
        _cutList = new ComboBox { MinWidth = 190, FontSize = 11, Margin = new Thickness(0, 0, 4, 0) };
        _cutList.SelectionChanged += (_, _) =>
        {
            if (_cutSyncing || _cutList.SelectedIndex < 0 || _cutList.SelectedIndex == CutEditor.CurrentIndex) return; // a mesma cena (ex.: a lista montada no 1º desenho)
            StopCutscene();
            CutEditor.Open(_cutList.SelectedIndex);
            _cutTimeline?.ZoomToFit();
            if (CutPreviewOn) EnsureCutRoomOpen();
        };
        _cutPlayButton = CutButton("▶ Tocar", "Tocar / pausar (Espaço)", ToggleCutscenePlay, "#A6E3A1");
        _cutLoopCheck = new CheckBox { Content = "🔁 Repetir", FontSize = 11, Foreground = Tema.Pincel("#CDD6F4"), Margin = new Thickness(4, 0) };
        _cutSnapCheck = new CheckBox { Content = "🧲 Encaixe", FontSize = 11, IsChecked = true, Foreground = Tema.Pincel("#CDD6F4"), Margin = new Thickness(4, 0) };
        ToolTip.SetTip(_cutSnapCheck, "Ao arrastar, os itens grudam na agulha, nas bordas dos outros e nos quadros de 1/60 s");
        _cutSnapCheck.IsCheckedChanged += (_, _) => CutEditor.SnapEnabled = _cutSnapCheck.IsChecked == true;
        _cutSpeedCombo = new ComboBox { FontSize = 11, ItemsSource = CutSpeeds.Select(s => s.ToString("0.##", CultureInfo.InvariantCulture) + "x").ToList(), SelectedIndex = 2, Margin = new Thickness(0, 0, 4, 0) };
        ToolTip.SetTip(_cutSpeedCombo, "Velocidade da prévia (o jogo toca em 1x)");
        _cutTimecode = new TextBlock { FontFamily = Tema.FonteMono, FontSize = 12, Foreground = Tema.Pincel("#F9E2AF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
        _cutPreviewCheck = new CheckBox { Content = "🎬 Prévia no Viewport", FontSize = 11, Foreground = Tema.Pincel("#F38BA8"), Margin = new Thickness(4, 0) };
        ToolTip.SetTip(_cutPreviewCheck, "O Viewport olha pela câmera da cena na agulha, com a tela do PS1 (faixas, legenda, fade) e o jogador");
        _cutPreviewCheck.IsCheckedChanged += (_, _) =>
        {
            if (CutPreviewOn)
            {
                EnsureCutRoomOpen();
                UpdateCutPreview();
            }
            else
            {
                ClearCutPreview();
            }
        };

        var bar1 = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        bar1.Children.Add(CutLabel("🎞 Cena:", "#F9E2AF"));
        bar1.Children.Add(_cutList);
        bar1.Children.Add(CutButton("➕ Nova cena", "Nova cena nesta sala, com a câmera na vista atual do Viewport", NewCutsceneFromView));
        bar1.Children.Add(CutButton("⧉", "Duplicar a cena", () => CutReport(CutEditor.DuplicateCutscene() == null ? "abra uma cena" : null, "cena duplicada")));
        bar1.Children.Add(CutButton("🗑", "Apagar a cena", () => CutReport(CutEditor.DeleteCutscene() ? null : "abra uma cena", "cena apagada")));
        bar1.Children.Add(CutSep());
        bar1.Children.Add(CutButton("⏮", "Começo (Home)", () => SeekCut(0)));
        bar1.Children.Add(CutButton("◀|", "Ponto-chave anterior (Shift+←)", () => CutEditor.JumpToEdge(-1)));
        bar1.Children.Add(CutButton("◀", "Um quadro para trás (←)", () => CutEditor.StepFrames(-1)));
        bar1.Children.Add(_cutPlayButton);
        bar1.Children.Add(CutButton("⏹", "Parar e voltar ao começo", () =>
        {
            StopCutscene();
            SeekCut(0);
        }));
        bar1.Children.Add(CutButton("▶", "Um quadro para a frente (→)", () => CutEditor.StepFrames(1)));
        bar1.Children.Add(CutButton("|▶", "Próximo ponto-chave (Shift+→)", () => CutEditor.JumpToEdge(1)));
        bar1.Children.Add(CutButton("⏭", "Fim (End)", () => SeekCut(CutEditor.Current?.Duration ?? 0)));
        bar1.Children.Add(_cutLoopCheck);
        bar1.Children.Add(_cutSpeedCombo);
        bar1.Children.Add(_cutTimecode);
        bar1.Children.Add(CutSep());
        bar1.Children.Add(CutButton("🔍−", "Afastar (Ctrl+rodinha)", () => _cutTimeline?.ZoomBy(0.8)));
        bar1.Children.Add(CutButton("🔍+", "Aproximar (Ctrl+rodinha)", () => _cutTimeline?.ZoomBy(1.25)));
        bar1.Children.Add(CutButton("↔", "A cena inteira na largura", () => _cutTimeline?.ZoomToFit()));
        bar1.Children.Add(_cutSnapCheck);
        bar1.Children.Add(CutSep());
        bar1.Children.Add(CutButton("↶", "Desfazer (Ctrl+Z)", () => CutReport(CutEditor.Undo() ? null : "nada para desfazer", "desfeito")));
        bar1.Children.Add(CutButton("↷", "Refazer (Ctrl+Y)", () => CutReport(CutEditor.Redo() ? null : "nada para refazer", "refeito")));
        bar1.Children.Add(CutButton("💾 Salvar cenas", "Grava cutscenes.json (o build gera o C)", () => SaveCutscenes(), "#89B4FA"));
        bar1.Children.Add(_cutPreviewCheck);

        var bar2 = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        bar2.Children.Add(CutLabel("Acrescentar na agulha:"));
        bar2.Children.Add(CutButton("🎥 Câmera = vista atual (K)", "Ponto-chave da câmera na agulha com a vista do Viewport (gire/ande na vista e aperte de novo)", () => CutAddCameraFromView()));
        bar2.Children.Add(CutButton("🚶 Jogador aqui", "Ponto-chave do jogador na agulha, no chão no centro da vista (ajuste no inspetor)", () => CutAddActorHere()));
        bar2.Children.Add(CutButton("💬 Legenda", "Legenda de 2 s na agulha", () => CutReport(CutEditor.AddText("...") == null ? $"no máximo {CutsceneDef.MaxTexts} legendas" : null, "legenda acrescentada")));
        bar2.Children.Add(CutButton("🎙 Dublar + Lip-Sync", "Aplica preset EfeitosVoz ao WAV selecionado, gera VAG + Lip-Sync + legenda na agulha", DublarClipNaAgulha, "#CBA6F7"));
        bar2.Children.Add(CutButton("🔊 Som", "Som na agulha (escolha no inspetor)", () => CutReport(CutEditor.AddSound("PORTA") == null ? $"no máximo {CutsceneDef.MaxSounds} sons" : null, "som acrescentado")));
        bar2.Children.Add(CutButton("📳 Tremor", "Tremor da câmera na agulha (um trovão, uma explosão; a força no inspetor)", () => CutReport(CutEditor.AddShake() == null ? $"no máximo {CutsceneDef.MaxShakes} tremores" : null, "tremor acrescentado")));
        bar2.Children.Add(CutButton("🔉 Música", "O volume da música na agulha (baixe para uma fala e ponha 100 % depois; o jogo volta ao normal no fim da cena)", () => CutReport(CutEditor.AddMusic() == null ? $"no máximo {CutsceneDef.MaxMusic} mudanças no volume da música" : null, "volume da música acrescentado")));
        bar2.Children.Add(CutButton("🌓 Fade", "Fade de 1 s na agulha (do preto, para o preto, do branco, para o branco)", () => CutReport(CutEditor.AddFade(CutEditor.Playhead < 0.5f ? FadeKind.DoPreto : FadeKind.ParaPreto) == null ? $"no máximo {CutsceneDef.MaxFades} fades" : null, "fade acrescentado")));
        bar2.Children.Add(CutSep());
        bar2.Children.Add(CutLabel("Editar:"));
        bar2.Children.Add(CutButton("✂ Cortar na agulha (S)", "Legenda: vira duas na agulha. Trilha de câmera/jogador: ponto-chave com a pose daquele instante", () => CutReport(CutEditor.SplitAtPlayhead(), "cortado na agulha")));
        bar2.Children.Add(CutButton("⧉ Duplicar (Ctrl+D)", "Duplica a seleção logo depois dela", () => CutReport(CutEditor.DuplicateSelection(), "duplicado")));
        bar2.Children.Add(CutButton("Copiar (Ctrl+C)", "Copia a seleção", () => CutReport(CutEditor.CopySelection() ? null : "selecione algo", "copiado")));
        bar2.Children.Add(CutButton("Recortar (Ctrl+X)", "Copia e apaga a seleção", () => CutReport(CutEditor.CutSelection(), "recortado")));
        bar2.Children.Add(CutButton("Colar (Ctrl+V)", "Cola na agulha", () => CutReport(CutEditor.Paste(), "colado")));
        bar2.Children.Add(CutButton("🗑 Apagar (Del)", "Apaga a seleção", () => CutReport(CutEditor.DeleteSelection() ? null : "selecione algo", "apagado")));

        _cutTimeline = new CutsceneTimelineControl { Editor = CutEditor, Height = CutsceneTimelineControl.RulerHeight + CutsceneTimelineControl.TrackHeight * CutsceneTimelineControl.TrackCount + 8 };
        _cutTimeline.AddRequested += OnCutAddRequested;
        _cutTimeline.KeyHandler = CutKey;
        _cutInspector = new StackPanel { Spacing = 3 };
        var inspector = new Border
        {
            Width = 330, Margin = new Thickness(6, 0, 0, 0), Background = Tema.Pincel("#11111B"), CornerRadius = new CornerRadius(4), Padding = new Thickness(6),
            Child = new ScrollViewer { Content = _cutInspector, MaxHeight = 200 },
        };
        var body = new DockPanel();
        DockPanel.SetDock(inspector, Dock.Right);
        body.Children.Add(inspector);
        body.Children.Add(new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), Child = _cutTimeline });

        var root = new DockPanel();
        DockPanel.SetDock(bar1, Dock.Top);
        DockPanel.SetDock(bar2, Dock.Top);
        root.Children.Add(bar1);
        root.Children.Add(bar2);
        root.Children.Add(body);
        VpCutsceneDock!.Child = root;

        // (o construtor com o callback já liga o relógio; este só liga no Tocar)
        _cutTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _cutTimer.Tick += (_, _) => CutTick();
    }

    private async void DublarClipNaAgulha()
    {
        if (CutEditor.Current == null || !Directory.Exists(ProjectContext.ProjectDir))
        {
            CutReport("abra uma cena primeiro", "");
            return;
        }
        var dlg = new Avalonia.Controls.Window
        {
            Title = "🎙 Dublar + Lip-Sync + Legenda (1 clique)",
            Width = 460, Height = 300,
            Background = Tema.Pincel("#1E1E2E"),
        };
        var tbWav = new Avalonia.Controls.TextBox { Watermark = "Caminho .wav (vazio = voz sintética de teste)" };
        var tbFalante = new Avalonia.Controls.TextBox { Text = "Personagem" };
        var cbPreset = new Avalonia.Controls.ComboBox
        {
            ItemsSource = Ps1Engine.Core.Audio.EfeitosVoz.Presets.Select(p => $"{p.Id} — {p.Rotulo}").ToList(),
            SelectedIndex = 0,
        };
        var tbLeg = new Avalonia.Controls.TextBox { Text = "Fala dublada com sincronia labial!" };
        var btnOk = new Avalonia.Controls.Button
        {
            Content = "🎙 Gerar VAG + Lip-Sync + Inserir na Cutscene",
            Background = Tema.Pincel("#A6E3A1"), Foreground = Tema.Pincel("#11111B"),
            FontWeight = Avalonia.Media.FontWeight.Bold,
        };
        btnOk.Click += (_, _) =>
        {
            short[] pcm;
            int taxa;
            if (!string.IsNullOrWhiteSpace(tbWav.Text) && File.Exists(tbWav.Text))
            {
                var (sp, sr) = Ps1Engine.Core.Assets.Audio.WavReader.Read(tbWav.Text);
                pcm = sp; taxa = (int)sr;
            }
            else
            {
                taxa = 22050;
                pcm = new short[taxa];
                for (int i = 0; i < pcm.Length; i++)
                    pcm[i] = (short)(Math.Sin(2 * Math.PI * 145 * i / taxa) * 14000);
            }
            string rawPreset = (cbPreset.SelectedItem as string ?? "limpo").Split(' ')[0];
            var res = Ps1Engine.Core.Audio.DublagemCutscene.Processar(
                ProjectContext.ProjectDir, pcm, taxa, rawPreset,
                tbFalante.Text ?? "Personagem", tbLeg.Text ?? "...",
                CutEditor.Playhead, CutEditor.Current);
            AppendLog($"🎙 Cutscene dublada: {res.SoundId} ({res.LipSyncTabela.Length} visemas) + legenda adicionada.");
            SaveCutscenes();
            RefreshCutsceneDock();
            dlg.Close();
        };
        dlg.Content = new Avalonia.Controls.StackPanel
        {
            Margin = new Avalonia.Thickness(14), Spacing = 8,
            Children =
            {
                new Avalonia.Controls.TextBlock { Text = "Arquivo WAV (opcional):", Foreground = Tema.Pincel("#CDD6F4"), FontSize = 11 }, tbWav,
                new Avalonia.Controls.TextBlock { Text = "Personagem (falante do lip-sync):", Foreground = Tema.Pincel("#CDD6F4"), FontSize = 11 }, tbFalante,
                new Avalonia.Controls.TextBlock { Text = "Preset de voz DSP (EfeitosVoz):", Foreground = Tema.Pincel("#CDD6F4"), FontSize = 11 }, cbPreset,
                new Avalonia.Controls.TextBlock { Text = "Legenda na cutscene:", Foreground = Tema.Pincel("#CDD6F4"), FontSize = 11 }, tbLeg,
                btnOk,
            },
        };
        await dlg.ShowDialog(this);
    }

    private void OnCutAddRequested(CutTrack track, float t)
    {
        CutEditor.SetPlayhead(t);
        switch (track)
        {
            case CutTrack.Camera: CutAddCameraFromView(); break;
            case CutTrack.Actor: CutAddActorHere(); break;
            case CutTrack.Text: CutEditor.AddText("..."); break;
            case CutTrack.Sound: CutEditor.AddSound("PORTA"); break;
            case CutTrack.Shake: CutEditor.AddShake(); break;
            case CutTrack.Music: CutEditor.AddMusic(); break;
            default: CutEditor.AddFade(FadeKind.ParaPreto); break;
        }
    }

    private bool CutKey(Key key, KeyModifiers mods)
    {
        bool ctrl = mods.HasFlag(KeyModifiers.Control), shift = mods.HasFlag(KeyModifiers.Shift);
        switch (key)
        {
            case Key.Space: ToggleCutscenePlay(); return true;
            case Key.Left when shift: CutEditor.JumpToEdge(-1); return true;
            case Key.Right when shift: CutEditor.JumpToEdge(1); return true;
            case Key.Left when ctrl: CutEditor.Nudge(-CutsceneEditor.Frame); return true;
            case Key.Right when ctrl: CutEditor.Nudge(CutsceneEditor.Frame); return true;
            case Key.Left: CutEditor.StepFrames(-1); return true;
            case Key.Right: CutEditor.StepFrames(1); return true;
            case Key.Home: SeekCut(0); return true;
            case Key.End: SeekCut(CutEditor.Current?.Duration ?? 0); return true;
            case Key.Delete or Key.Back: CutEditor.DeleteSelection(); return true;
            case Key.Z when ctrl && shift: CutEditor.Redo(); return true;
            case Key.Z when ctrl: CutEditor.Undo(); return true;
            case Key.Y when ctrl: CutEditor.Redo(); return true;
            case Key.C when ctrl: CutEditor.CopySelection(); return true;
            case Key.X when ctrl: CutReport(CutEditor.CutSelection(), "recortado"); return true;
            case Key.V when ctrl: CutReport(CutEditor.Paste(), "colado"); return true;
            case Key.D when ctrl: CutReport(CutEditor.DuplicateSelection(), "duplicado"); return true;
            case Key.A when ctrl: CutEditor.SelectAll(); return true;
            case Key.S when ctrl: SaveCutscenes(); return true;
            case Key.S: CutReport(CutEditor.SplitAtPlayhead(), "cortado na agulha"); return true;
            case Key.K: CutAddCameraFromView(); return true;
            case Key.Escape: CutEditor.Select(null); return true;
            default: return false;
        }
    }

    private void CutReport(string? problem, string ok)
    {
        if (problem != null) UpdateStatus("✖ Cenas: " + problem + ".", "#F38BA8");
        else UpdateStatus("✔ Cenas: " + ok + " (Salvar cenas grava o cutscenes.json).");
    }

    // ------------------------------------------------------------------ atualizar a tela

    private void OnCutEditorChanged()
    {
        RefreshCutsceneDock();
        if (CutPreviewOn) UpdateCutPreview();
    }

    private void RefreshCutsceneDock()
    {
        if (_cut == null || _cutList == null) return;
        _cutSyncing = true;
        try
        {
            var names = _cut.File.Cutscenes.Select(c => $"{c.Id}: {c.Name} (sala {c.Room}, {TriggerName(c.Trigger)})").ToList();
            if (_cutList.ItemsSource is not List<string> old || !old.SequenceEqual(names)) _cutList.ItemsSource = names;
            _cutList.SelectedIndex = _cut.CurrentIndex;
        }
        finally
        {
            _cutSyncing = false;
        }
        if (_cutTimecode != null)
        {
            float d = _cut.Current?.Duration ?? 0;
            _cutTimecode.Text = $"{CutsceneTimelineControl.Timecode(_cut.Playhead)} / {CutsceneTimelineControl.Timecode(d)}  quadro {(int)MathF.Round(_cut.Playhead * 60)}{(_cut.Dirty ? "  •não salvo" : string.Empty)}";
        }
        if (_cutPlayButton != null) _cutPlayButton.Content = CutPlaying ? "⏸ Pausar" : "▶ Tocar";
        if (_cutSnapCheck != null) _cutSnapCheck.IsChecked = _cut.SnapEnabled;
        BuildCutInspector();
    }

    private static string TriggerName(CutsceneTrigger t) => t switch
    {
        CutsceneTrigger.Area => "por área",
        CutsceneTrigger.InicioDoJogo => "início do jogo",
        _ => "antes do final",
    };

    // ------------------------------------------------------------------ inspetor

    private object? _inspected;
    private int _inspectedCut = -2;

    private void BuildCutInspector()
    {
        if (_cutInspector == null || _cut == null) return;
        object? item = _cut.Selection.Count == 1 ? _cut.Selection[0] : null;
        // não refaz os campos enquanto a pessoa digita no mesmo item (só quando muda o que está sendo visto)
        if (ReferenceEquals(item, _inspected) && _inspectedCut == _cut.CurrentIndex && _cutInspector.Children.Count > 0 && !_inspectorStale) return;
        _inspected = item;
        _inspectedCut = _cut.CurrentIndex;
        _inspectorStale = false;
        _cutInspector.Children.Clear();
        _cutFields.Clear();
        CutsceneDef? c = _cut.Current;
        if (c == null)
        {
            _cutInspector.Children.Add(CutLabel("Sem cena. \"➕ Nova cena\" cria uma na sala aberta, com a câmera na vista atual."));
            return;
        }
        if (_cut.Selection.Count > 1)
        {
            _cutInspector.Children.Add(CutLabel($"{_cut.Selection.Count} itens selecionados: arraste para mover juntos; Ctrl+←/→ anda 1 quadro.", "#F9E2AF"));
            return;
        }
        switch (item)
        {
            case null:
                InspectorTitle("🎞 Cena");
                CutField("id", "Nome curto (id)", c.Id);
                CutField("name", "Nome", c.Name);
                CutCombo("room", "Sala", _roomNodes.Select(n => $"Sala {n.Id}: {n.Name}").ToList(), _roomNodes.FindIndex(n => n.Id == c.Room));
                CutCombo("trigger", "Começa", ["Jogador entra na área", "Início do jogo (1ª sala)", "Antes do final (sala do final)"], (int)c.Trigger);
                CutField("areaMin", "Área mín. (x y z m)", V3(c.AreaMin));
                CutField("areaMax", "Área máx. (x y z m)", V3(c.AreaMax));
                _cutInspector.Children.Add(CutButton("📦 Área = objeto ativo", "A área da cena vira a caixa do objeto ativo do Viewport", () => CutAreaFromActiveObject()));
                CutCheck("once", "Toca uma vez só (fica no save)", c.Once);
                CutCheck("skippable", "START pula", c.Skippable);
                CutCheck("letterbox", "Faixas de cinema", c.Letterbox);
                CutField("speakers", "Cor de cada personagem, todas as cenas (OTIS=#C04040; CLAIRE=#E0E0A0)",
                    string.Join("; ", _cut.File.SpeakerColors.Select(kv => kv.Key + "=" + kv.Value)));
                CutField("duration", "Duração (s)", CutF(c.Duration));
                {
                    var vids = new List<string> { "(nenhum: cena do motor)" };
                    vids.AddRange(VideosData.Videos.Select(v => $"{v.Id}: {v.Name}"));
                    CutCombo("video", "Vídeo (FMV) no lugar das trilhas", vids, VideosData.Videos.FindIndex(v => v.Id == c.Video) + 1);
                }
                break;
            case CameraKey k:
                InspectorTitle("🎥 Ponto-chave da câmera");
                CutField("time", "Tempo (s)", CutF(k.Time));
                CutField("pos", "Posição (x y z m)", V3(k.Position));
                CutField("yaw", "Giro (graus)", CutF(k.Yaw));
                CutField("pitch", "Inclinação (graus, − olha p/ baixo)", CutF(k.Pitch));
                CutCheck("ease", "Suave até o próximo", k.Ease == CutsceneEase.Suave);
                CutCheck("curva", "Curva pelos vizinhos (passa pelas chaves sem tranco)", k.Ease == CutsceneEase.Curva);
                _cutInspector.Children.Add(CutButton("🎥 Usar a vista atual", "Este ponto-chave passa a ter a posição/direção do Viewport", () => CutKeyFromView(k)));
                break;
            case ActorKey a:
                InspectorTitle("🚶 Ponto-chave do jogador");
                CutField("time", "Tempo (s)", CutF(a.Time));
                CutField("pos", "Posição dos pés (x y z m)", V3(a.Position));
                CutField("yaw", "Giro (graus, 0 = olha p/ +Z)", CutF(a.Yaw));
                CutCombo("clip", "Animação até o próximo", [.. CutsceneDef.Clips], Array.IndexOf(CutsceneDef.Clips, a.Clip));
                CutCheck("ease", "Suave até o próximo", a.Ease == CutsceneEase.Suave);
                break;
            case TextClip t:
                InspectorTitle("💬 Legenda");
                CutField("start", "Começa (s)", CutF(t.Start));
                CutField("end", "Termina (s)", CutF(t.End));
                CutField("speaker", "Quem fala (opcional)", t.Speaker);
                CutField("line1", "Linha 1 (até 34 letras)", t.Lines.Count > 0 ? t.Lines[0] : string.Empty);
                CutField("line2", "Linha 2 (opcional)", t.Lines.Count > 1 ? t.Lines[1] : string.Empty);
                CutField("color", "Cor (#RRGGBB; vazio = a de quem fala)", t.Color);
                CutCheck("shake", "Texto treme (grito, medo)", t.Shake);
                break;
            case SoundCue s:
                InspectorTitle("🔊 Som");
                CutField("time", "Tempo (s)", CutF(s.Time));
                CutCombo("sound", "Som (aba Sons)", GameSounds.Slots.Select(x => $"{x.Id}: {x.Name}").ToList(), Array.FindIndex(GameSounds.Slots, x => x.Id == s.Sound));
                _cutInspector.Children.Add(CutButton("▶ Ouvir", "Toca o som como no PS1 (o VAG do projeto)", () => PlayCutSound(s.Sound)));
                break;
            case ShakeCue sk:
                InspectorTitle("📳 Tremor da câmera");
                CutField("time", "Tempo (s)", CutF(sk.Time));
                CutField("amount", "Força (% do trauma, 1 a 100)", CutF(MathF.Round(sk.Amount * 100)));
                break;
            case MusicCue mc:
                InspectorTitle("🔉 Volume da música");
                CutField("time", "Tempo (s)", CutF(mc.Time));
                CutField("volume", "Volume (% do de agora, 0 a 100; 100 = normal)", mc.Volume.ToString(CultureInfo.InvariantCulture));
                break;
            case FadeClip f:
                InspectorTitle("🌓 Fade");
                CutField("start", "Começa (s)", CutF(f.Start));
                CutField("end", "Termina (s)", CutF(f.End));
                CutCombo("kind", "Tipo", ["Do preto (aparece)", "Para o preto (escurece)", "Do branco", "Para o branco"], (int)f.Kind);
                break;
        }
        _cutInspector.Children.Add(CutButton("✔ Aplicar (Enter)", "Grava os campos acima (desfaz com Ctrl+Z)", () => ApplyCutInspector(), "#A6E3A1"));
    }

    private bool _inspectorStale;

    private static string CutF(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private void InspectorTitle(string s) => _cutInspector!.Children.Add(CutLabel(s, "#89B4FA"));

    private void CutField(string key, string label, string value)
    {
        var box = new TextBox { Text = value, FontSize = 11, MinHeight = 22, Padding = new Thickness(4, 2) };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyCutInspector();
                e.Handled = true;
            }
        };
        _cutFields[key] = box;
        _cutInspector!.Children.Add(CutRow(label, box));
    }

    private void CutCombo(string key, string label, List<string> items, int selected)
    {
        var combo = new ComboBox { ItemsSource = items, SelectedIndex = selected, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
        _cutFields[key] = combo;
        _cutInspector!.Children.Add(CutRow(label, combo));
    }

    private void CutCheck(string key, string label, bool value)
    {
        var box = new CheckBox { Content = label, IsChecked = value, FontSize = 11, Foreground = Tema.Pincel("#CDD6F4") };
        _cutFields[key] = box;
        _cutInspector!.Children.Add(box);
    }

    private static Grid CutRow(string label, Control field)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("130,*") };
        TextBlock l = CutLabel(label);
        l.TextWrapping = TextWrapping.Wrap;
        g.Children.Add(l);
        Grid.SetColumn(field, 1);
        g.Children.Add(field);
        return g;
    }

    private string CutText(string key) => (_cutFields.GetValueOrDefault(key) as TextBox)?.Text ?? string.Empty;

    private int CutIndex(string key) => (_cutFields.GetValueOrDefault(key) as ComboBox)?.SelectedIndex ?? -1;

    private bool CutChecked(string key) => (_cutFields.GetValueOrDefault(key) as CheckBox)?.IsChecked == true;

    private static bool CutNum(string s, out float v) => float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v);

    private static float[]? CutVec(string s)
    {
        string[] p = s.Replace(',', '.').Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) return null;
        var v = new float[3];
        for (int i = 0; i < 3; i++) if (!CutNum(p[i], out v[i])) return null;
        return v;
    }

    /// <summary>Grava os campos do inspetor (a cena ou o item escolhido) numa ação de desfazer; inválido: recusa e explica.</summary>
    internal bool ApplyCutInspector()
    {
        if (_cut?.Current is not { } c) return false;
        object? item = _cut.Selection.Count == 1 ? _cut.Selection[0] : null;
        string? problem;
        switch (item)
        {
            case null:
            {
                float[]? mn = CutVec(CutText("areaMin")), mx = CutVec(CutText("areaMax"));
                if (mn == null || mx == null) return CutFail("a área é 'x y z' em metros");
                if (!CutNum(CutText("duration"), out float d)) return CutFail("a duração é um número em segundos");
                string id = CutText("id").Trim().ToUpperInvariant();
                int ri = CutIndex("room");
                uint room = ri >= 0 && ri < _roomNodes.Count ? _roomNodes[ri].Id : c.Room;
                int vi = CutIndex("video");
                string video = vi >= 1 && vi <= VideosData.Videos.Count ? VideosData.Videos[vi - 1].Id : string.Empty;
                var cores = new Dictionary<string, string>();
                foreach (string par in CutText("speakers").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    string[] kv = par.Split('=', 2, StringSplitOptions.TrimEntries);
                    if (kv.Length != 2 || kv[0].Length == 0 || TextClip.ParseColor(kv[1]) == null) return CutFail($"cor de personagem '{par}': use NOME=#RRGGBB, separados por ;");
                    cores[kv[0]] = "#" + kv[1].TrimStart('#').ToUpperInvariant();
                }
                problem = _cut.Change(() =>
                {
                    _cut.File.SpeakerColors = cores;
                    c.Video = video;
                    c.Id = id;
                    c.Name = CutText("name");
                    c.Room = room;
                    c.Trigger = (CutsceneTrigger)Math.Clamp(CutIndex("trigger"), 0, 2);
                    c.AreaMin = mn;
                    c.AreaMax = mx;
                    c.Once = CutChecked("once");
                    c.Skippable = CutChecked("skippable");
                    c.Letterbox = CutChecked("letterbox");
                }, () => CutProblems(c));
                if (problem == null && MathF.Abs(d - c.Duration) > 1e-4f) problem = _cut.SetDuration(d);
                break;
            }
            case CameraKey k:
            {
                float[]? pos = CutVec(CutText("pos"));
                if (pos == null || !CutNum(CutText("time"), out float t) || !CutNum(CutText("yaw"), out float yaw) || !CutNum(CutText("pitch"), out float pitch)) return CutFail("tempo, giro e inclinação são números; posição é 'x y z'");
                problem = _cut.Change(() =>
                {
                    k.Time = t;
                    k.Position = pos;
                    k.Yaw = yaw;
                    k.Pitch = Math.Clamp(pitch, -89, 89);
                    // P37: a curva vale mais que o suave (as duas marcadas: a curva)
                    k.Ease = CutChecked("curva") ? CutsceneEase.Curva : CutChecked("ease") ? CutsceneEase.Suave : CutsceneEase.Linear;
                }, () => CutProblems(c));
                break;
            }
            case ActorKey a:
            {
                float[]? pos = CutVec(CutText("pos"));
                if (pos == null || !CutNum(CutText("time"), out float t) || !CutNum(CutText("yaw"), out float yaw)) return CutFail("tempo e giro são números; posição é 'x y z'");
                int ci = CutIndex("clip");
                problem = _cut.Change(() =>
                {
                    a.Time = t;
                    a.Position = pos;
                    a.Yaw = yaw;
                    a.Clip = ci >= 0 ? CutsceneDef.Clips[ci] : "parado";
                    a.Ease = CutChecked("ease") ? CutsceneEase.Suave : CutsceneEase.Linear;
                }, () => CutProblems(c));
                break;
            }
            case TextClip tx:
            {
                if (!CutNum(CutText("start"), out float s) || !CutNum(CutText("end"), out float e)) return CutFail("começo e fim são números em segundos");
                string cor = CutText("color").Trim();
                if (cor.Length > 0 && TextClip.ParseColor(cor) == null) return CutFail("a cor é #RRGGBB (por exemplo #E04040), ou vazia");
                bool treme = CutChecked("shake");
                var lines = new List<string> { CutText("line1") };
                if (CutText("line2").Length > 0) lines.Add(CutText("line2"));
                problem = _cut.Change(() =>
                {
                    tx.Start = s;
                    tx.End = e;
                    tx.Speaker = CutText("speaker");
                    tx.Lines = lines;
                    tx.Color = cor;
                    tx.Shake = treme;
                }, () => CutProblems(c));
                break;
            }
            case SoundCue sc:
            {
                if (!CutNum(CutText("time"), out float t)) return CutFail("o tempo é um número em segundos");
                int si = CutIndex("sound");
                problem = _cut.Change(() =>
                {
                    sc.Time = t;
                    if (si >= 0) sc.Sound = GameSounds.Slots[si].Id;
                }, () => CutProblems(c));
                break;
            }
            case MusicCue mc:
            {
                if (!CutNum(CutText("time"), out float t)) return CutFail("o tempo é um número em segundos");
                if (!CutNum(CutText("volume"), out float vol) || vol < 0 || vol > 100) return CutFail("o volume da música vai de 0 a 100");
                problem = _cut.Change(() =>
                {
                    mc.Time = t;
                    mc.Volume = (int)MathF.Round(vol);
                }, () => CutProblems(c));
                break;
            }
            case ShakeCue sk:
            {
                if (!CutNum(CutText("time"), out float t)) return CutFail("o tempo é um número em segundos");
                if (!CutNum(CutText("amount"), out float pct) || pct < 1 || pct > 100) return CutFail("a força do tremor vai de 1 a 100");
                problem = _cut.Change(() =>
                {
                    sk.Time = t;
                    sk.Amount = pct / 100f;
                }, () => CutProblems(c));
                break;
            }
            case FadeClip f:
            {
                if (!CutNum(CutText("start"), out float s) || !CutNum(CutText("end"), out float e)) return CutFail("começo e fim são números em segundos");
                int fi = CutIndex("kind");
                problem = _cut.Change(() =>
                {
                    f.Start = s;
                    f.End = e;
                    f.Kind = (FadeKind)Math.Clamp(fi, 0, 3);
                }, () => CutProblems(c));
                break;
            }
            default:
                return false;
        }
        _inspectorStale = true;
        if (problem != null) return CutFail(problem);
        BuildCutInspector();
        CutReport(null, "aplicado");
        return true;
    }

    private bool CutFail(string why)
    {
        UpdateStatus("✖ Cenas: " + why + ".", "#F38BA8");
        return false;
    }

    /// <summary>O que está errado na cena (ou null): as regras do cutscenes.json e o id único.</summary>
    private string? CutProblems(CutsceneDef c)
    {
        List<string> p = c.Validate(WorldFromGraph());
        if (_cut!.File.Cutscenes.Count(x => x.Id == c.Id) > 1) p.Add($"já existe outra cena '{c.Id}'");
        return p.Count > 0 ? string.Join("; ", p) : null;
    }

    // ------------------------------------------------------------------ câmera e jogador pela vista

    /// <summary>Posição, giro e inclinação da câmera da cena a partir da vista do Viewport (a mesma convenção do objeto Câmera).</summary>
    internal (Vector3 Pos, float Yaw, float Pitch) CutViewCamera()
    {
        OrbitCamera cam = Viewport3D!.Camera;
        var (f, _, _) = cam.Basis();
        float yaw = MathF.Atan2(f.X, f.Z) * 180f / MathF.PI;
        float pitch = -MathF.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI;
        return (cam.Eye, yaw, pitch);
    }

    internal bool CutAddCameraFromView()
    {
        if (Viewport3D == null || CutEditor.Current == null) return CutFail("abra uma cena");
        var (pos, yaw, pitch) = CutViewCamera();
        if (MathF.Abs(pos.X) > 31 || MathF.Abs(pos.Y) > 31 || MathF.Abs(pos.Z) > 31) return CutFail("a vista está a mais de 31 m do centro da sala");
        if (CutEditor.SetCameraKey(pos, yaw, pitch) == null) return CutFail($"no máximo {CutsceneDef.MaxKeys} pontos-chave");
        CutReport(null, string.Create(CultureInfo.InvariantCulture, $"câmera em {CutsceneTimelineControl.Timecode(CutEditor.Playhead)} = vista atual"));
        return true;
    }

    private void CutKeyFromView(CameraKey k)
    {
        var (pos, yaw, pitch) = CutViewCamera();
        string? p = CutEditor.Change(() =>
        {
            k.Position = [MathF.Round(pos.X, 3), MathF.Round(pos.Y, 3), MathF.Round(pos.Z, 3)];
            k.Yaw = MathF.Round(yaw, 1);
            k.Pitch = MathF.Round(pitch, 1);
        }, () => CutProblems(CutEditor.Current!));
        _inspectorStale = true;
        CutReport(p, "ponto-chave = vista atual");
    }

    internal bool CutAddActorHere()
    {
        if (Viewport3D == null || CutEditor.Current is not { } c) return CutFail("abra uma cena");
        Vector3 t = Viewport3D.Camera.Target;
        var at = CutsceneMath.ActorAt(c, CutEditor.Playhead);
        if (CutEditor.SetActorKey(new Vector3(t.X, 0, t.Z), at?.Yaw ?? 0, at?.Clip ?? "parado") == null) return CutFail($"no máximo {CutsceneDef.MaxKeys} pontos-chave");
        CutReport(null, "jogador no centro da vista (ajuste no inspetor)");
        return true;
    }

    internal void NewCutsceneFromView()
    {
        uint room = ViewportRoom?.Id ?? _roomNodes.FirstOrDefault()?.Id ?? 1;
        var (pos, yaw, pitch) = Viewport3D != null ? CutViewCamera() : (new Vector3(0, -1.6f, -3), 0f, -10f);
        pos = Vector3.Clamp(pos, new Vector3(-31), new Vector3(31));
        if (CutEditor.File.Cutscenes.Count >= CutsceneDef.MaxCutscenes)
        {
            CutFail($"no máximo {CutsceneDef.MaxCutscenes} cenas");
            return;
        }
        CutEditor.NewCutscene(room, pos, yaw, pitch);
        _cutTimeline?.ZoomToFit();
        CutReport(null, $"nova cena na sala {room}");
    }

    private void CutAreaFromActiveObject()
    {
        if (CutEditor.Current is not { } c) return;
        if (Scene.Active is not { } a || BoundsOf([a]) is not { } b)
        {
            CutFail("clique num objeto do Viewport (ex.: um cubo onde a cena começa)");
            return;
        }
        float[] mn = [MathF.Round(b.Min.X, 2), MathF.Round(b.Min.Y, 2), MathF.Round(b.Min.Z, 2)];
        float[] mx = [MathF.Round(b.Max.X, 2), MathF.Round(b.Max.Y, 2), MathF.Round(b.Max.Z, 2)];
        if (mx[1] < 0) mx[1] = 0;      // os pés do jogador ficam no chão (Y = 0)
        if (mn[1] > -0.5f) mn[1] = -2; // e a área sobe do chão
        uint room = ViewportRoom?.Id ?? c.Room;
        string? p = CutEditor.Change(() =>
        {
            c.Trigger = CutsceneTrigger.Area;
            c.AreaMin = mn;
            c.AreaMax = mx;
            c.Room = room;
        }, () => CutProblems(c));
        _inspectorStale = true;
        CutReport(p, $"área da cena = caixa de '{a.Name}'");
    }

    // ------------------------------------------------------------------ tocar

    private float _cutPlayFrom;
    private double _cutClockBase;

    internal void ToggleCutscenePlay()
    {
        if (CutPlaying)
        {
            StopCutscene();
            return;
        }
        if (CutEditor.Current is not { } c) return;
        if (CutEditor.Playhead >= c.Duration - 1e-3f) CutEditor.SetPlayhead(0);
        _cutPlayFrom = CutEditor.Playhead;
        _cutClockBase = 0;
        _cutClock.Restart();
        _cutTimer?.Start();
        RefreshCutsceneDock();
    }

    internal void StopCutscene()
    {
        _cutTimer?.Stop();
        _cutClock.Stop();
        RefreshCutsceneDock();
    }

    private void SeekCut(float t) => CutEditor.SetPlayhead(t);

    private void CutTick() => CutAdvance(_cutClock.Elapsed.TotalSeconds - _cutClockBase);

    /// <summary>Anda a prévia (segundos de relógio desde o "Tocar"), toca os sons que a agulha passou e para/repete no fim.</summary>
    internal void CutAdvance(double elapsed)
    {
        if (CutEditor.Current is not { } c) return;
        float speed = CutSpeeds[Math.Clamp(_cutSpeedCombo?.SelectedIndex ?? 2, 0, CutSpeeds.Length - 1)];
        float before = CutEditor.Playhead;
        float t = _cutPlayFrom + (float)(elapsed * speed);
        bool end = t >= c.Duration;
        if (end) t = c.Duration;
        foreach (SoundCue s in c.Sounds.Where(s => s.Time > before + 1e-4f && s.Time <= t + 1e-4f || before == 0 && s.Time == 0 && t > 0)) PlayCutSound(s.Sound, quiet: true);
        CutEditor.SetPlayhead(t);
        _cutTimeline?.FollowPlayhead();
        if (!end) return;
        if (_cutLoopCheck?.IsChecked == true)
        {
            _cutPlayFrom = 0;
            _cutClockBase = _cutClock.Elapsed.TotalSeconds;
            CutEditor.SetPlayhead(0);
        }
        else
        {
            StopCutscene();
        }
    }

    internal int CutSoundsPlayed { get; private set; }

    private void PlayCutSound(string id, bool quiet = false)
    {
        CutSoundsPlayed++;
        if (ProjectContext.ProjectDir is not { } dir) return;
        try
        {
            string vag = GameSounds.VagPath(dir, id);
            byte[]? wav = null;
            if (File.Exists(vag))
            {
                var (pcm, rate) = VagDecoder.Decode(File.ReadAllBytes(vag));
                wav = MakeWav(pcm, (int)rate);
            }
            else if (GameSounds.Slots.FirstOrDefault(s => s.Id == id) is { Synth.Length: > 0 } slot)
            {
                wav = MakeWav(SoundSynth.Generate(slot.Synth), SoundSynth.Rate);
            }
            if (wav != null && !IsHeadless) PlayWav(wav, "som da cena: " + id);
            else if (wav == null && !quiet) UpdateStatus($"O som {id} ainda não foi convertido (aba Sons → Salvar e converter).");
        }
        catch (InvalidDataException ex)
        {
            AppendLog($"✖ Som da cena {id}: {ex.Message}");
        }
    }

    private static bool IsHeadless => Avalonia.Application.Current?.ApplicationLifetime == null;

    // ------------------------------------------------------------------ prévia no Viewport

    private void EnsureCutRoomOpen()
    {
        if (CutEditor.Current is { } c && ViewportRoom?.Id != c.Room && _roomNodes.Any(n => n.Id == c.Room))
        {
            SwitchViewportRoom(c.Room); // grava a cena da sala anterior antes
        }
    }

    /// <summary>O tremor aplicado na última prévia (metros; os testes olham).</summary>
    internal (float Dx, float Dy) LastCutShake { get; private set; }

    /// <summary>O Viewport olha pela câmera da cena na agulha e mostra a tela do PS1 e o jogador.</summary>
    internal void UpdateCutPreview()
    {
        if (Viewport3D == null || CutEditor.Current is not { } c) return;
        float t = CutEditor.Playhead;
        var (pos, yaw, pitch) = CutsceneMath.CameraAt(c, t);
        Matrix4x4 world = CutsceneMath.CameraWorld(pos, yaw, pitch);
        Vector3 f = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, world));
        OrbitCamera cam = Viewport3D.Camera;
        const float d = 5f;
        cam.Orthographic = false;
        cam.Distance = d;
        cam.Target = pos + f * d;
        cam.Pitch = MathF.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI;
        cam.Yaw = MathF.Atan2(f.X, f.Z) * 180f / MathF.PI;
        // DT-360: o tremor da trilha 📳 na agulha, pela mesma conta do jogo e o nível do roteiro (a vista anda para o lado
        // e para cima; o giro em volta do eixo da vista o Viewport não tem: vai só no jogo)
        var (sdx, sdy, _) = CutsceneMath.ShakeAt(c, t, StructureVm?.CameraShakeIndex ?? 2);
        if (sdx != 0 || sdy != 0)
        {
            var (_, right, up) = cam.Basis();
            // no jogo o tremor soma (dx, dy) na translação da vista: a imagem anda para a direita e para baixo; aqui a
            // câmera anda ao contrário (Y da GTE para baixo)
            cam.Target += -right * sdx + up * sdy;
        }
        LastCutShake = (sdx, sdy);
        int h = Viewport3D.Atmosphere is { } atmo ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH;
        cam.FovYDegrees = 2f * MathF.Atan(120f / h) * 180f / MathF.PI;
        Viewport3D.Ps1Preview = true;
        TextClip? text = CutsceneMath.TextAt(c, t);
        var (fade, white) = CutsceneMath.FadeAt(c, t);
        Viewport3D.Cinema = new CinemaOverlay(c.Letterbox, text?.Speaker is { Length: > 0 } sp ? GameFlowDef.ForBiosFont(sp) : null,
            text?.Lines.Select(GameFlowDef.ForBiosFont).ToList() ?? [], fade, white,
            $"{c.Id}  {CutsceneTimelineControl.Timecode(t)}" + (ViewportRoom?.Id != c.Room ? $"  (a cena é da sala {c.Room})" : string.Empty));
        RefreshCutOverlays();
        Viewport3D.InvalidateVisual();
    }

    private void ClearCutPreview()
    {
        if (Viewport3D == null) return;
        Viewport3D.Cinema = null;
        RefreshCutOverlays();
        Viewport3D.InvalidateVisual();
    }

    private const string CutOverlayTag = "🎞 ";

    /// <summary>A área da cena (gatilho por área) e o jogador da cena na agulha, nesta sala.</summary>
    private void RefreshCutOverlays()
    {
        if (Viewport3D == null) return;
        Viewport3D.Overlays.RemoveAll(o => o.Label.StartsWith(CutOverlayTag, StringComparison.Ordinal));
        if (VpCutsceneDock?.IsVisible != true || _cut?.Current is not { } c || ViewportRoom?.Id != c.Room) return;
        if (c.Trigger == CutsceneTrigger.Area && c.AreaMin is { Length: 3 } && c.AreaMax is { Length: 3 })
        {
            Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(c.AreaMin[0], c.AreaMin[1], c.AreaMin[2]), new Vector3(c.AreaMax[0], c.AreaMax[1], c.AreaMax[2]),
                Color.Parse("#F9E2AF"), CutOverlayTag + $"Cena {c.Id} (área)"));
        }
        if (CutsceneMath.ActorAt(c, _cut.Playhead) is { } a)
        {
            Vector3 p = a.Position;
            Viewport3D.Overlays.Add(new ViewportOverlay(p - new Vector3(0.25f, 1.7f, 0.25f), p + new Vector3(0.25f, 0, 0.25f), Color.Parse("#A6E3A1"),
                CutOverlayTag + $"Jogador ({a.Clip})", p));
        }
    }

    // ------------------------------------------------------------------ gravar

    /// <summary>Valida e grava cutscenes.json. Inválido: não grava e diz o motivo.</summary>
    internal bool SaveCutscenes(bool quiet = false)
    {
        if (ProjectContext.ProjectDir is not { } dir) return false;
        List<string> problems = CutEditor.File.Validate(WorldFromGraph());
        GameFlowDef flow = GameFlow;
        uint first = _roomNodes.FirstOrDefault()?.Id ?? 0;
        foreach (CutsceneDef c in CutEditor.File.Cutscenes)
        {
            if (c.Trigger == CutsceneTrigger.InicioDoJogo && first != 0 && c.Room != first) problems.Add($"cena '{c.Id}': a de início do jogo tem de ser na 1ª sala ({first})");
            if (c.Trigger == CutsceneTrigger.AntesDoFinal && c.Room != flow.EndingRoom) problems.Add($"cena '{c.Id}': a de antes do final tem de ser na sala do final ({flow.EndingRoom})");
        }
        if (problems.Count > 0)
        {
            UpdateStatus("✖ Cenas não gravadas: " + string.Join("; ", problems) + ".", "#F38BA8");
            return false;
        }
        CutEditor.File.Save(dir);
        CutEditor.Dirty = false;
        RefreshCutsceneDock();
        if (!quiet) UpdateStatus($"✔ {CutEditor.File.Cutscenes.Count} cena(s) gravada(s) em cutscenes.json (o build gera o C).");
        return true;
    }

    /// <summary>Antes do build: grava as cenas mudadas (se estiverem certas).</summary>
    private void SaveCutscenesIfDirty()
    {
        if (_cut is { Dirty: true } && SameDir(_cutProject, ProjectContext.ProjectDir) && !SaveCutscenes(quiet: true))
        {
            AppendLog("⚠ As cenas têm problemas e não foram gravadas antes do build (veja a barra de status / editor de cenas).");
        }
    }
}
