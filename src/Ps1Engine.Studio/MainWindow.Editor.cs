using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba Editor de vídeo: edições (edits/&lt;id&gt;.edit.json) com faixas de vídeo, imagem/GIF, som, legenda e título numa
/// linha do tempo; prévia quadro a quadro igual ao vídeo final (EditRenderer: o FFmpeg só lê as origens, o Studio
/// monta), som da mistura, regras do vídeo do PS1 (tamanho, quadros, som XA, espaço no CD) e "Gerar vídeo do jogo"
/// (entra no videos.json como "edicao:&lt;id&gt;" e o build converte com o psxavenc).
/// </summary>
public partial class MainWindow
{
    private readonly VideoEditEditor _ed = new();
    private EditTimelineControl? _edTimeline;
    private Image? _edPreview;
    private ListBox? _edList, _edMediaList;
    private StackPanel? _edInspector, _edSettings, _edRules;
    private TextBlock? _edTime, _edStatus;
    private Button? _edPlayBtn;
    private DispatcherTimer? _edTimer, _edSaveTimer;
    private readonly Stopwatch _edClock = new();
    private double _edPlayFrom;
    private bool _edPlaying, _edSync, _edFromInspector, _edPreparing, _edSaveDue;
    private MediaCache? _edMedia;
    private string? _edMediaProject;
    private readonly Infra.ReprodutorAudio _edAudio = new();

    private static readonly (int W, int H)[] EditSizes = [(320, 240), (320, 224), (256, 240), (320, 176), (160, 112)];
    private static readonly (int Rate, bool Stereo, string Name)[] EditAudio =
        [(37800, true, "37800 Hz estéreo (CD)"), (37800, false, "37800 Hz mono"), (18900, true, "18900 Hz estéreo"), (18900, false, "18900 Hz mono")];

    internal VideoEditEditor EditEditor => _ed;
    internal EditTimelineControl? EditTimeline => _edTimeline;
    internal StackPanel? EditInspectorPanel => _edInspector;
    internal Image? EditPreviewImage => _edPreview;

    private MediaCache EditMedia
    {
        get
        {
            string dir = ProjectContext.ProjectDir;
            if (_edMedia == null || !SameDir(dir, _edMediaProject))
            {
                _edMediaProject = dir;
                _edMedia = new MediaCache(dir, Ffmpeg.Find(dir), EditBuild.CacheDir(dir));
            }
            return _edMedia;
        }
    }

    private void InitEditorTab()
    {
        if (EditorTabHost == null) return;
        _edList = new ListBox { MinWidth = 200, MaxHeight = 150, FontSize = 12 };
        _edList.SelectionChanged += (_, _) =>
        {
            if (!_edSync && _edList.SelectedItem is string s) OpenEdit(s.Split(':')[0]);
        };
        _edMediaList = new ListBox { MinWidth = 200, MaxHeight = 170, FontSize = 11 };
        _edMediaList.DoubleTapped += (_, _) =>
        {
            if (_edMediaList.SelectedItem is string f) AddEditMedia("edits/media/" + f);
        };
        ToolTip.SetTip(_edMediaList, "Duplo clique: põe na linha do tempo, na agulha");
        _edSettings = new StackPanel { Spacing = 3, Width = 250 };
        _edRules = new StackPanel { Spacing = 2, Width = 250 };
        _edInspector = new StackPanel { Spacing = 3, Width = 300 };
        _edPreview = new Image { Width = 640, Height = 480, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapInterpolationMode(_edPreview, BitmapInterpolationMode.None);
        _edTime = new TextBlock { FontSize = 13, FontFamily = Tema.FonteMono, Foreground = Brush("#F9E2AF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
        _edStatus = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 900 };
        _edTimeline = new EditTimelineControl { Editor = _ed, Margin = new Thickness(0, 4, 0, 0) };
        _edTimeline.PlayheadMoved += () => RenderEditPreview();
        _edTimeline.AddRequested += (track, t) =>
        {
            EditTrackKind k = _ed.Edit.Tracks[track].Kind;
            _ed.Playhead = t;
            if (k is EditTrackKind.Legenda or EditTrackKind.Titulo)
            {
                _ed.Select(track, -1);
                _ed.AddText(k, k == EditTrackKind.Legenda ? "Nova legenda" : "Título");
            }
            else
            {
                _ = ImportEditMediaAsync();
            }
        };
        _edTimeline.KeyHandler = EditorKey;
        _ed.Changed += OnEditChanged;

        // coluna esquerda: edições, ajustes, regras do PS1, mídia
        var left = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 10, 0) };
        left.Children.Add(new TextBlock { Text = "🎞 Edições", FontWeight = FontWeight.Bold, Foreground = Brush("#89B4FA"), FontSize = 14 });
        left.Children.Add(_edList);
        var eb = new WrapPanel();
        eb.Children.Add(CutButton("➕ Nova", "Uma edição nova com as faixas de sempre", () => NewEdit(), "#89B4FA"));
        eb.Children.Add(CutButton("🗑 Apagar", "Apaga a edição (os arquivos de mídia ficam)", () => DeleteEdit()));
        left.Children.Add(eb);
        left.Children.Add(_edSettings);
        left.Children.Add(new TextBlock { Text = "📏 Regras do vídeo no PS1", FontWeight = FontWeight.Bold, Foreground = Brush("#A6E3A1"), FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
        left.Children.Add(_edRules);
        left.Children.Add(new TextBlock { Text = "📁 Mídia do projeto (edits/media)", FontWeight = FontWeight.Bold, Foreground = Brush("#94E2D5"), FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
        left.Children.Add(_edMediaList);
        left.Children.Add(CutButton("📂 Importar mídia...", "Vídeo, imagem, GIF ou som (copiados para edits/media)", () => _ = ImportEditMediaAsync(), "#94E2D5"));

        // centro: prévia e transporte
        var center = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 10, 0) };
        center.Children.Add(new TextBlock { Text = "📺 Prévia (o quadro do vídeo final, ampliado 2x)", FontWeight = FontWeight.Bold, Foreground = Brush("#F9E2AF"), FontSize = 14 });
        center.Children.Add(new Border { Background = Brush("#000000"), BorderBrush = Brush("#313244"), BorderThickness = new Thickness(1), Width = 642, Height = 482, HorizontalAlignment = HorizontalAlignment.Left, Child = _edPreview });
        var transport = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        transport.Children.Add(CutButton("⏮", "Começo", () => SeekEdit(0)));
        transport.Children.Add(CutButton("◀|", "Um quadro para trás (←)", () => SeekEdit(_ed.Playhead - 1.0 / _ed.Edit.Fps)));
        _edPlayBtn = CutButton("▶ Tocar", "Tocar / parar (Espaço)", () => ToggleEditPlay(), "#A6E3A1");
        transport.Children.Add(_edPlayBtn);
        transport.Children.Add(CutButton("|▶", "Um quadro para a frente (→)", () => SeekEdit(_ed.Playhead + 1.0 / _ed.Edit.Fps)));
        transport.Children.Add(CutButton("⏭", "Fim", () => SeekEdit(_ed.Edit.Duration)));
        transport.Children.Add(_edTime);
        center.Children.Add(transport);
        center.Children.Add(CutButton("🎬 Gerar vídeo do jogo", "Põe a edição no videos.json (aba Vídeos) e converte para .STR com o psxavenc", () => _ = ExportEditAsync(), "#F9E2AF"));
        center.Children.Add(_edStatus);

        // direita: inspetor
        var right = new StackPanel { Spacing = 4 };
        right.Children.Add(new TextBlock { Text = "🔧 Pedaço selecionado", FontWeight = FontWeight.Bold, Foreground = Brush("#CBA6F7"), FontSize = 14 });
        right.Children.Add(_edInspector);

        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(left);
        top.Children.Add(center);
        top.Children.Add(right);

        // barra da linha do tempo
        var bar = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        bar.Children.Add(CutButton("💬 Legenda", "Uma legenda na agulha (texto com estilo do fonts.json)", () => _ed.AddText(EditTrackKind.Legenda, "Nova legenda"), "#F9E2AF"));
        bar.Children.Add(CutButton("🔤 Título", "Um título na agulha (posição livre)", () => _ed.AddText(EditTrackKind.Titulo, "Título"), "#FAB387"));
        bar.Children.Add(CutButton("📄 Legendas .srt...", "Importa um arquivo de legendas SubRip numa faixa nova", () => _ = ImportSrtAsync()));
        bar.Children.Add(CutSep());
        bar.Children.Add(CutButton("✂ Dividir", "Divide o pedaço na agulha (S)", () => _ed.SplitAtPlayhead()));
        bar.Children.Add(CutButton("⧉ Duplicar", "Cópia logo depois (Ctrl+D)", () => _ed.Duplicate()));
        bar.Children.Add(CutButton("📋 Copiar", "Ctrl+C", () => _ed.Copy()));
        bar.Children.Add(CutButton("📌 Colar", "Na agulha (Ctrl+V)", () => _ed.Paste()));
        bar.Children.Add(CutButton("🗑 Apagar", "Delete", () => _ed.DeleteSelected()));
        bar.Children.Add(CutButton("↶", "Desfazer (Ctrl+Z)", () => _ed.Undo()));
        bar.Children.Add(CutButton("↷", "Refazer (Ctrl+Y)", () => _ed.Redo()));
        bar.Children.Add(CutSep());
        var kind = new ComboBox { ItemsSource = new[] { "Vídeo", "Imagem/GIF", "Som", "Legenda", "Título" }, SelectedIndex = 0, FontSize = 11 };
        bar.Children.Add(kind);
        bar.Children.Add(CutButton("➕ Faixa", "Acrescenta uma faixa do tipo escolhido", () => _ed.AddTrack((EditTrackKind)Math.Max(0, kind.SelectedIndex))));
        bar.Children.Add(CutButton("⬆", "Faixa para cima (fica mais atrás na imagem)", () => _ed.MoveTrack(_ed.Track, -1)));
        bar.Children.Add(CutButton("⬇", "Faixa para baixo (fica mais na frente)", () => _ed.MoveTrack(_ed.Track, 1)));
        bar.Children.Add(CutButton("🔇", "Liga/desliga a faixa selecionada", () =>
        {
            if (_ed.SelectedTrack is { } t) _ed.SetMuted(_ed.Track, !t.Muted);
        }));
        bar.Children.Add(CutButton("✖ Faixa", "Tira a faixa selecionada", () => _ed.RemoveTrack(_ed.Track)));
        bar.Children.Add(CutSep());
        bar.Children.Add(CutButton("🔍+", "Zoom (Ctrl+rodinha)", () => _edTimeline.ZoomBy(1.5)));
        bar.Children.Add(CutButton("🔍−", "Zoom", () => _edTimeline.ZoomBy(1 / 1.5)));
        bar.Children.Add(CutButton("↔ Tudo", "A edição inteira na largura", () => _edTimeline.ZoomToFit()));

        var root = new StackPanel { Margin = new Thickness(10) };
        root.Children.Add(top);
        root.Children.Add(bar);
        root.Children.Add(_edTimeline);
        root.Children.Add(new TextBlock
        {
            FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 1200, Foreground = Brush("#A6ADC8"), Margin = new Thickness(0, 6, 0, 0),
            Text = "Como funciona: o FFmpeg (tools/ffmpeg) lê cada arquivo uma vez, já no tamanho e na velocidade do vídeo, e o Studio monta cada quadro " +
                   "(faixas de baixo para cima na imagem: a 1ª da lista fica atrás), com entrada/saída suaves, legendas e títulos desenhados com as fontes " +
                   "do jogo (aba Fontes e títulos). A prévia é o mesmo quadro que vai para o vídeo. \"Gerar vídeo do jogo\" põe a edição no videos.json e o " +
                   "psxavenc converte para .STR (MDEC + som XA), como os outros vídeos; o build converte de novo quando algo muda. Texto pequeno pode borrar " +
                   "um pouco na compressão do MDEC: prefira letras de 12 px ou mais nos vídeos.",
        });
        EditorTabHost.Child = new ScrollViewer { Content = root, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };

        _edTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _edTimer.Tick += (_, _) => EditPlayTick();
        _edSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _edSaveTimer.Tick += (_, _) =>
        {
            if (_edSaveDue) SaveCurrentEdit();
        };
        _edSaveTimer.Start();
        RefreshEditorTab();
    }

    internal void RefreshEditorTab()
    {
        if (_edList == null) return;
        string dir = ProjectContext.ProjectDir;
        List<string> ids = VideoEdit.ListIds(dir);
        _edSync = true;
        try
        {
            _edList.ItemsSource = ids.Select(id => VideoEdit.PathIn(dir, id) is var p && File.Exists(p) ? $"{id}: {SafeName(p)}" : id).ToList();
            int sel = ids.IndexOf(_ed.Edit.Id);
            _edList.SelectedIndex = sel;
        }
        finally
        {
            _edSync = false;
        }
        if (ids.Count > 0 && !ids.Contains(_ed.Edit.Id)) OpenEdit(ids[0]);
        else if (ids.Count == 0) _ed.Open(VideoEdit.New("EDICAO", "Nova edição")); // ainda não gravada (grava ao mexer)
        RefreshEditMedia();
        BuildEditSettings();
        RenderEditPreview();
    }

    private static string SafeName(string path)
    {
        try
        {
            return VideoEdit.Load(path).Name;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            return "(ilegível)";
        }
    }

    private void RefreshEditMedia()
    {
        if (_edMediaList == null) return;
        string dir = Path.Combine(ProjectContext.ProjectDir, "edits", "media");
        _edMediaList.ItemsSource = Directory.Exists(dir)
            ? Directory.GetFiles(dir).Where(f => VideoEdit.KindOf(f) != null).Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase).ToList()
            : new List<string?>();
    }

    internal bool OpenEdit(string id)
    {
        string p = VideoEdit.PathIn(ProjectContext.ProjectDir, id);
        if (!File.Exists(p)) return false;
        try
        {
            StopEditPlay();
            _ed.Open(VideoEdit.Load(p));
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            EditStatus($"✖ A edição {id} não abre: {ex.Message}", "#F38BA8");
            return false;
        }
        BuildEditSettings();
        _edTimeline?.ZoomToFit();
        return true;
    }

    internal bool NewEdit()
    {
        string dir = ProjectContext.ProjectDir;
        var used = VideoEdit.ListIds(dir).Concat(VideosData.Videos.Select(v => v.Id)).ToHashSet(StringComparer.Ordinal);
        string id = "EDICAO";
        for (int n = 2; used.Contains(id); n++) id = "EDICAO" + n.ToString(CultureInfo.InvariantCulture);
        VideoEdit e = VideoEdit.New(id, "Nova edição");
        e.Save(dir);
        _ed.Open(e);
        RefreshEditorTab();
        EditStatus($"✔ Edição {id} criada (edits/{id.ToLowerInvariant()}.edit.json).");
        return true;
    }

    internal bool DeleteEdit()
    {
        string dir = ProjectContext.ProjectDir;
        string id = _ed.Edit.Id;
        if (VideosData.Videos.FirstOrDefault(v => v.Source == VideoEdit.Prefix + id) is { } used)
        {
            EditStatus($"✖ O vídeo '{used.Id}' do jogo usa esta edição; apague-o na aba Vídeos antes.", "#F38BA8");
            return false;
        }
        string p = VideoEdit.PathIn(dir, id);
        if (File.Exists(p)) File.Delete(p);
        _ed.Open(VideoEdit.New("EDICAO", "Nova edição"));
        RefreshEditorTab();
        EditStatus($"✔ Edição {id} apagada.");
        return true;
    }

    private void SaveCurrentEdit()
    {
        _edSaveDue = false;
        string dir = ProjectContext.ProjectDir;
        if (!_ed.Dirty || string.IsNullOrEmpty(dir)) return;
        VideoEdit e = _ed.Edit;
        if (string.IsNullOrEmpty(e.Id) || e.Id.Length > 8 || !e.Id.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) return;
        e.Save(dir);
        _ed.MarkSaved();
        if (_edList?.ItemsSource is List<string> items && !items.Any(i => i.Split(':')[0] == e.Id)) RefreshEditorTab();
    }

    /// <summary>Grava agora (os testes e o "Gerar vídeo" não esperam o temporizador).</summary>
    internal void FlushEdit()
    {
        _edSaveDue = true;
        SaveCurrentEdit();
    }

    private void OnEditChanged()
    {
        _edSaveDue = true;
        // o inspetor é refeito, menos quando a mudança veio dele (senão o campo perde o foco no meio da digitação)
        if (!_edFromInspector) BuildEditInspector();
        UpdateEditRules();
        RenderEditPreview();
    }

    private void EditStatus(string text, string? color = null)
    {
        if (_edStatus == null) return;
        _edStatus.Text = text;
        _edStatus.Foreground = Brush(color ?? "#A6E3A1");
    }

    // ------------------------------------------------------------------ ajustes da edição e regras

    private void BuildEditSettings()
    {
        if (_edSettings == null) return;
        _edSettings.Children.Clear();
        VideoEdit e = _ed.Edit;
        var id = new TextBox { Text = e.Id, FontSize = 11 };
        id.LostFocus += (_, _) => RenameEdit((id.Text ?? string.Empty).Trim().ToUpperInvariant());
        _edSettings.Children.Add(CutRow("Nome curto (até 8)", id));
        var name = new TextBox { Text = e.Name, FontSize = 11 };
        name.LostFocus += (_, _) =>
        {
            if (name.Text != _ed.Edit.Name) _ed.ChangeEdit(x => x.Name = name.Text ?? string.Empty);
        };
        _edSettings.Children.Add(CutRow("Nome", name));
        var size = new ComboBox { ItemsSource = EditSizes.Select(s => $"{s.W}x{s.H}").ToList(), SelectedIndex = Array.FindIndex(EditSizes, s => s.W == e.Width && s.H == e.Height), FontSize = 11 };
        size.SelectionChanged += (_, _) =>
        {
            if (size.SelectedIndex >= 0 && (EditSizes[size.SelectedIndex].W != _ed.Edit.Width || EditSizes[size.SelectedIndex].H != _ed.Edit.Height))
                _ed.ChangeEdit(x => (x.Width, x.Height) = EditSizes[size.SelectedIndex]);
        };
        _edSettings.Children.Add(CutRow("Tamanho", size));
        var fps = new ComboBox { ItemsSource = Ps1VideoRules.AllowedFps.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToList(), SelectedIndex = Array.IndexOf(Ps1VideoRules.AllowedFps, e.Fps), FontSize = 11 };
        fps.SelectionChanged += (_, _) =>
        {
            if (fps.SelectedIndex >= 0 && Ps1VideoRules.AllowedFps[fps.SelectedIndex] != _ed.Edit.Fps) _ed.ChangeEdit(x => x.Fps = Ps1VideoRules.AllowedFps[fps.SelectedIndex]);
        };
        _edSettings.Children.Add(CutRow("Quadros por segundo", fps));
        var audio = new ComboBox { ItemsSource = EditAudio.Select(a => a.Name).ToList(), SelectedIndex = Array.FindIndex(EditAudio, a => a.Rate == e.AudioRate && a.Stereo == e.Stereo), FontSize = 11 };
        audio.SelectionChanged += (_, _) =>
        {
            if (audio.SelectedIndex < 0) return;
            var (rate, stereo, _) = EditAudio[audio.SelectedIndex];
            if (rate != _ed.Edit.AudioRate || stereo != _ed.Edit.Stereo) _ed.ChangeEdit(x => (x.AudioRate, x.Stereo) = (rate, stereo));
        };
        _edSettings.Children.Add(CutRow("Som (XA)", audio));
        _edSettings.Children.Add(CutRow("Fundo", ColorField(e.Background, c => _ed.ChangeEdit(x => x.Background = c))));
        UpdateEditRules();
    }

    private void RenameEdit(string nid)
    {
        VideoEdit e = _ed.Edit;
        if (nid == e.Id) return;
        if (nid.Length == 0 || nid.Length > 8 || !nid.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
        {
            EditStatus("✖ Nome curto: A-Z, 0-9 e _, até 8.", "#F38BA8");
            return;
        }
        string dir = ProjectContext.ProjectDir;
        if (File.Exists(VideoEdit.PathIn(dir, nid)))
        {
            EditStatus($"✖ Já existe uma edição {nid}.", "#F38BA8");
            return;
        }
        string old = e.Id, oldPath = VideoEdit.PathIn(dir, old);
        _ed.ChangeEdit(x => x.Id = nid);
        FlushEdit();
        if (File.Exists(oldPath)) File.Delete(oldPath);
        // o vídeo do jogo feito desta edição acompanha
        if (VideosData.Videos.Any(v => v.Source == VideoEdit.Prefix + old))
        {
            VideosFile next = CloneVideos(VideosData);
            foreach (VideoDef v in next.Videos.Where(v => v.Source == VideoEdit.Prefix + old)) v.Source = VideoEdit.Prefix + nid;
            SaveVideos(next, $"o vídeo agora usa a edição {nid}");
        }
        RefreshEditorTab();
    }

    private void UpdateEditRules()
    {
        if (_edRules == null) return;
        _edRules.Children.Clear();
        foreach (Ps1VideoRule r in Ps1VideoRules.Check(_ed.Edit))
        {
            _edRules.Children.Add(new TextBlock
            {
                Text = (r.Blocks ? "✖ " : "• ") + r.Text, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brush(r.Blocks ? "#F38BA8" : "#BAC2DE"),
            });
        }
        if (!EditMedia.HasFfmpeg)
        {
            _edRules.Children.Add(new TextBlock { Text = "⚠ FFmpeg não encontrado (tools/ffmpeg): vídeos, imagens e sons não aparecem; legendas e títulos sim.", FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#F9E2AF") });
        }
    }

    // ------------------------------------------------------------------ inspetor do pedaço

    private static NumericUpDown Secs(double value, Action<double> set, double min = 0, double max = 36000)
    {
        var n = new NumericUpDown { Value = (decimal)Math.Round(value, 3), Minimum = (decimal)min, Maximum = (decimal)max, Increment = 0.1m, FormatString = "0.000", FontSize = 11, MinWidth = 120 };
        decimal last = (decimal)Math.Round(value, 3);
        n.ValueChanged += (_, ev) =>
        {
            // só quando muda de verdade (o 1º desenho também avisa, com o mesmo valor)
            if (ev.NewValue is not decimal d || d == last) return;
            last = d;
            set((double)d);
        };
        return n;
    }

    private void InspectorChange(Action<EditClip> a)
    {
        _edFromInspector = true;
        try
        {
            _ed.Change(a);
        }
        finally
        {
            _edFromInspector = false;
        }
    }

    private void BuildEditInspector()
    {
        if (_edInspector == null) return;
        _edInspector.Children.Clear();
        if (_ed.Selected is not { } c || _ed.SelectedTrack is not { } t)
        {
            _edInspector.Children.Add(CutLabel(_ed.SelectedTrack is { } st
                ? $"Faixa \"{st.Name}\" selecionada. Clique num pedaço para editar."
                : "Clique num pedaço da linha do tempo. Para pôr mídia: importe ou dê duplo clique num arquivo da lista \"Mídia do projeto\"."));
            if (_ed.SelectedTrack is { } tr)
            {
                var tn = new TextBox { Text = tr.Name, FontSize = 11 };
                tn.LostFocus += (_, _) =>
                {
                    if (tn.Text != tr.Name && _ed.SelectedTrack is { } t2) _ed.ChangeEdit(_ => t2.Name = tn.Text ?? string.Empty);
                };
                _edInspector.Children.Add(CutRow("Nome da faixa", tn));
            }
            return;
        }
        _edInspector.Children.Add(CutLabel($"{t.Name}: {(c.Source.Length > 0 ? Path.GetFileName(c.Source) : "texto")}", "#CDD6F4"));
        _edInspector.Children.Add(CutRow("Começa em (s)", Secs(c.Start, v => InspectorChange(x => x.Start = v))));
        _edInspector.Children.Add(CutRow("Duração (s)", Secs(c.Duration, v => InspectorChange(x => x.Duration = v), 1.0 / _ed.Edit.Fps)));
        if (t.Kind is EditTrackKind.Video or EditTrackKind.Audio or EditTrackKind.Imagem)
            _edInspector.Children.Add(CutRow("Corte do começo (s)", Secs(c.In, v => InspectorChange(x => x.In = v))));
        if (t.Kind is EditTrackKind.Video or EditTrackKind.Imagem)
        {
            var fit = new ComboBox { ItemsSource = new[] { "Encaixar (faixas pretas)", "Preencher (corta)", "Esticar" }, SelectedIndex = (int)c.Fit, FontSize = 11 };
            fit.SelectionChanged += (_, _) =>
            {
                if (fit.SelectedIndex >= 0 && (EditFit)fit.SelectedIndex != _ed.Selected?.Fit) InspectorChange(x => x.Fit = (EditFit)fit.SelectedIndex);
            };
            _edInspector.Children.Add(CutRow("Na tela", fit));
        }
        if (t.Kind is EditTrackKind.Video or EditTrackKind.Audio)
        {
            var vol = new NumericUpDown { Value = c.Volume, Minimum = 0, Maximum = 200, Increment = 5, FormatString = "0", FontSize = 11, MinWidth = 120 };
            vol.ValueChanged += (_, ev) =>
            {
                if (ev.NewValue is decimal d && (int)d != _ed.Selected?.Volume) InspectorChange(x => x.Volume = (int)d);
            };
            _edInspector.Children.Add(CutRow("Volume (%)", vol));
        }
        _edInspector.Children.Add(CutRow("Entrada suave (s)", Secs(c.FadeIn, v => InspectorChange(x => x.FadeIn = v))));
        _edInspector.Children.Add(CutRow("Saída suave (s)", Secs(c.FadeOut, v => InspectorChange(x => x.FadeOut = v))));
        if (t.Kind is EditTrackKind.Legenda or EditTrackKind.Titulo)
        {
            var text = new TextBox { Text = c.Text, FontSize = 12, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 54 };
            text.TextChanged += (_, _) =>
            {
                if (text.Text != _ed.Selected?.Text) InspectorChange(x => x.Text = text.Text ?? string.Empty);
            };
            _edInspector.Children.Add(CutRow("Texto (Enter = linha)", text));
            var styles = new List<string> { "(padrão: o 1º estilo com fonte)" };
            styles.AddRange(FontsData.Styles.Where(s => s.Font != "BIOS").Select(s => s.Id));
            var style = new ComboBox { ItemsSource = styles, SelectedIndex = Math.Max(0, styles.IndexOf(c.Style)), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
            style.SelectionChanged += (_, _) =>
            {
                if (style.SelectedIndex < 0) return;
                string v = style.SelectedIndex == 0 ? string.Empty : styles[style.SelectedIndex];
                if (v != _ed.Selected?.Style) InspectorChange(x => x.Style = v);
            };
            _edInspector.Children.Add(CutRow("Estilo (aba Fontes)", style));
            if (FontsData.Styles.All(s => s.Font == "BIOS"))
                _edInspector.Children.Add(CutLabel("⚠ Nenhum estilo com fonte: crie um na aba 🔤 Fontes e títulos.", "#F9E2AF"));
            if (t.Kind == EditTrackKind.Titulo)
            {
                var x = new NumericUpDown { Value = c.X, Minimum = -320, Maximum = 640, Increment = 4, FormatString = "0", FontSize = 11, MinWidth = 120 };
                x.ValueChanged += (_, ev) =>
                {
                    if (ev.NewValue is decimal d && (int)d != _ed.Selected?.X) InspectorChange(k => k.X = (int)d);
                };
                var y = new NumericUpDown { Value = c.Y, Minimum = -240, Maximum = 480, Increment = 4, FormatString = "0", FontSize = 11, MinWidth = 120 };
                y.ValueChanged += (_, ev) =>
                {
                    if (ev.NewValue is decimal d && (int)d != _ed.Selected?.Y) InspectorChange(k => k.Y = (int)d);
                };
                _edInspector.Children.Add(CutRow("X (pelo alinhamento)", x));
                _edInspector.Children.Add(CutRow("Y (topo)", y));
            }
        }
        if (c.Source.Length > 0 && EditMedia.Error(c, _ed.Edit) is { } err) _edInspector.Children.Add(CutLabel("✖ " + err, "#F38BA8"));
    }

    // ------------------------------------------------------------------ prévia, tocar

    private int EditFrameIndex => (int)Math.Floor(_ed.Playhead * _ed.Edit.Fps + 1e-6);

    internal void RenderEditPreview()
    {
        if (_edPreview == null) return;
        var r = new EditRenderer(_ed.Edit, FontsData, EditMedia);
        RgbFrame f = r.Frame(EditFrameIndex);
        _edPreview.Source = FrameBitmap(f);
        if (_edTime != null)
        {
            _edTime.Text = $"{CutsceneTimelineControl.Timecode(_ed.Playhead)} / {CutsceneTimelineControl.Timecode(_ed.Edit.Duration)}  quadro {EditFrameIndex}";
        }
        _edTimeline?.InvalidateVisual();
        PrepareEditMedia(r);
    }

    /// <summary>Lê (FFmpeg, fora da linha da interface) os pedaços que a prévia ainda não tem.</summary>
    private void PrepareEditMedia(EditRenderer r)
    {
        if (_edPreparing || !EditMedia.HasFfmpeg) return;
        VideoEdit e = _ed.Edit;
        var todo = r.VisualClips().Where(c => EditMedia.VideoFrame(c, e, 0) == null && EditMedia.Error(c, e) == null).Select(c => c.Clone()).ToList();
        if (todo.Count == 0) return;
        _edPreparing = true;
        EditStatus($"⏳ Lendo {todo.Count} arquivo(s) com o FFmpeg...", "#F9E2AF");
        MediaCache media = EditMedia;
        VideoEdit snapshot = e.Clone();
        _ = Task.Run(() =>
        {
            var errors = new List<string>();
            foreach (EditClip c in todo)
            {
                if (media.PrepareVideo(c, snapshot) is { } why) errors.Add($"{Path.GetFileName(c.Source)}: {why}");
            }
            Dispatcher.UIThread.Post(() =>
            {
                _edPreparing = false;
                EditStatus(errors.Count == 0 ? "✔ Mídia pronta." : "✖ " + string.Join("; ", errors), errors.Count == 0 ? null : "#F38BA8");
                RenderEditPreview();
                if (errors.Count > 0) BuildEditInspector();
            });
        });
    }

    internal void SeekEdit(double t)
    {
        _ed.Playhead = Math.Clamp(t, 0, Math.Max(0, _ed.Edit.Duration));
        if (_edPlaying) StartEditPlay();
        _edTimeline?.FollowPlayhead();
        RenderEditPreview();
    }

    private void ToggleEditPlay()
    {
        if (_edPlaying) StopEditPlay();
        else StartEditPlay();
    }

    private void StartEditPlay()
    {
        if (_ed.Playhead >= _ed.Edit.Duration - 1e-6) _ed.Playhead = 0;
        _edPlaying = true;
        _edPlayFrom = _ed.Playhead;
        if (_edPlayBtn != null) _edPlayBtn.Content = "⏸ Parar";
        StartEditSound();
        _edClock.Restart();
        _edTimer?.Start();
    }

    private void StopEditPlay()
    {
        _edPlaying = false;
        _edTimer?.Stop();
        _edClock.Stop();
        try
        {
            _edAudio.Parar();
        }
        catch (InvalidOperationException)
        {
            // sem saída de som
        }
        if (_edPlayBtn != null) _edPlayBtn.Content = "▶ Tocar";
    }

    private void EditPlayTick()
    {
        if (!_edPlaying) return;
        double t = _edPlayFrom + _edClock.Elapsed.TotalSeconds;
        if (t >= _ed.Edit.Duration)
        {
            StopEditPlay();
            t = _ed.Edit.Duration;
        }
        _ed.Playhead = t;
        _edTimeline?.FollowPlayhead();
        RenderEditPreview();
    }

    /// <summary>A mistura do som a partir da agulha, tocada pelo Windows (WAV na memória).</summary>
    private void StartEditSound()
    {
        try
        {
            _edAudio.Parar();
            var r = new EditRenderer(_ed.Edit, FontsData, EditMedia);
            short[] pcm = r.MixAudio(EditFrameIndex);
            if (pcm.Length == 0 || pcm.All(s => s == 0)) return;
            if (!_edAudio.Tocar(Wav(pcm, _ed.Edit.AudioRate, _ed.Edit.Stereo ? 2 : 1), out string? erroAudio))
                EditStatus("⚠ Som da prévia indisponível: " + erroAudio, "#F9E2AF");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            EditStatus("⚠ Som da prévia indisponível: " + ex.Message, "#F9E2AF");
        }
    }

    internal static byte[] Wav(short[] pcm, int rate, int channels)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms, Encoding.ASCII);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + pcm.Length * 2);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * channels * 2);
        w.Write((short)(channels * 2));
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(pcm.Length * 2);
        foreach (short s in pcm) w.Write(s);
        return ms.ToArray();
    }

    private bool EditorKey(Key key, KeyModifiers mods)
    {
        bool ctrl = mods.HasFlag(KeyModifiers.Control);
        switch (key)
        {
            case Key.Space:
                ToggleEditPlay();
                return true;
            case Key.Left:
                SeekEdit(_ed.Playhead - 1.0 / _ed.Edit.Fps);
                return true;
            case Key.Right:
                SeekEdit(_ed.Playhead + 1.0 / _ed.Edit.Fps);
                return true;
            case Key.S when !ctrl:
                return _ed.SplitAtPlayhead();
            case Key.Delete:
                return _ed.DeleteSelected();
            case Key.C when ctrl:
                return _ed.Copy();
            case Key.X when ctrl:
                return _ed.Cut();
            case Key.V when ctrl:
                return _ed.Paste();
            case Key.D when ctrl:
                return _ed.Duplicate();
            case Key.Z when ctrl:
                return _ed.Undo();
            case Key.Y when ctrl:
                return _ed.Redo();
        }
        return false;
    }

    // ------------------------------------------------------------------ mídia, legendas, gerar

    /// <summary>Um arquivo (do projeto, ou copiado para edits/media) na linha do tempo, na agulha, com a duração do arquivo.</summary>
    internal int AddEditMedia(string path)
    {
        string dir = ProjectContext.ProjectDir;
        if (string.IsNullOrEmpty(dir) || VideoEdit.KindOf(path) is not { } kind) return -1;
        string full = Path.IsPathRooted(path) ? path : Path.Combine(dir, path);
        if (!File.Exists(full)) return -1;
        string rel = Path.GetRelativePath(dir, full);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
        {
            string media = Path.Combine(dir, "edits", "media");
            Directory.CreateDirectory(media);
            string target = Path.Combine(media, Path.GetFileName(full));
            File.Copy(full, target, overwrite: true);
            rel = Path.GetRelativePath(dir, target);
        }
        rel = rel.Replace('\\', '/');
        double? dur = kind == EditTrackKind.Imagem && !rel.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) ? null
            : Ffmpeg.Find(dir) is { } ff ? Ffmpeg.Duration(ff, full) : null;
        int i = _ed.AddMedia(rel, dur);
        RefreshEditMedia();
        FlushEdit();
        return i;
    }

    private async Task ImportEditMediaAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Mídia para a edição (vídeo, imagem, GIF, som)",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Vídeo, imagem, GIF ou som") { Patterns = [.. VideoEdit.VideoExtensions.Concat(VideoEdit.ImageExtensions).Concat(VideoEdit.AudioExtensions).Select(x => "*" + x)] },
            ],
        });
        foreach (IStorageFile f in files)
        {
            if (f.TryGetLocalPath() is { } p) AddEditMedia(p);
        }
    }

    internal int ImportSrtText(string text)
    {
        int n = _ed.ImportSrt(text);
        EditStatus(n > 0 ? $"✔ {n} legendas importadas numa faixa nova." : "✖ Nenhuma legenda no arquivo (.srt: número, \"00:00:01,000 --> 00:00:03,000\", texto).", n > 0 ? null : "#F38BA8");
        return n;
    }

    private async Task ImportSrtAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Legendas (SubRip .srt)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Legendas SubRip") { Patterns = ["*.srt"] }],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } p) ImportSrtText(File.ReadAllText(p));
    }

    /// <summary>Põe a edição no videos.json (vídeo com o mesmo nome curto) e converte. Devolve false se não deu.</summary>
    internal async Task<bool> ExportEditAsync()
    {
        FlushEdit();
        VideoEdit e = _ed.Edit;
        List<string> p = e.Validate();
        if (p.Count > 0)
        {
            EditStatus("✖ " + string.Join("; ", p) + ".", "#F38BA8");
            return false;
        }
        if (!File.Exists(VideoEdit.PathIn(ProjectContext.ProjectDir, e.Id)))
        {
            EditStatus("✖ A edição ainda não foi gravada.", "#F38BA8");
            return false;
        }
        VideosFile next = CloneVideos(VideosData);
        VideoDef? v = next.Videos.FirstOrDefault(x => x.Source == VideoEdit.Prefix + e.Id);
        if (v == null)
        {
            if (next.Videos.Any(x => x.Id == e.Id))
            {
                EditStatus($"✖ Já existe um vídeo '{e.Id}' que não é desta edição: mude o nome curto da edição.", "#F38BA8");
                return false;
            }
            v = new VideoDef { Id = e.Id, Name = e.Name, Source = VideoEdit.Prefix + e.Id };
            next.Videos.Add(v);
        }
        (v.Width, v.Height, v.Fps, v.AudioRate, v.Stereo, v.Name) = (e.Width, e.Height, e.Fps, e.AudioRate, e.Stereo, e.Name);
        if (!SaveVideos(next, $"edição {e.Id} no jogo")) return false;
        EditStatus($"⏳ Montando {e.FrameCount} quadros e convertendo com o psxavenc...", "#F9E2AF");
        bool ok = await ConvertVideosAsync();
        string str = VideosFile.StrPath(ProjectContext.ProjectDir, e.Id);
        if (ok && File.Exists(str))
        {
            StrInfo info = StrFile.Read(File.ReadAllBytes(str));
            EditStatus(string.Create(CultureInfo.InvariantCulture,
                $"✔ Vídeo do jogo '{e.Id}': {info.Frames} quadros {info.Width}x{info.Height}, {info.Seconds:0.0} s, {info.CdBytes / 1024} KB no CD. Escolha onde ele toca na aba Vídeos (abertura) ou numa cena."));
        }
        else
        {
            EditStatus("✖ A conversão falhou: veja o log (aba Logs).", "#F38BA8");
        }
        return ok;
    }
}
