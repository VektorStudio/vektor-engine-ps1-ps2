using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba Vídeos (FMV): os vídeos gravados do jogo (videos.json). Importar um arquivo (MP4, AVI, MKV, MOV...) ou usar o
/// vídeo gerado pelo Studio, escolher tamanho, quadros por segundo e som XA, converter para .STR com o psxavenc e ver
/// quanto ocupa no CD. Escolhe também o vídeo de abertura (depois do logo da BIOS). O build converte o que mudou e o
/// jogo toca com o MDEC (fmv.c); uma cena do editor de cenas pode tocar um vídeo.
/// </summary>
public partial class MainWindow
{
    private VideosFile _videos = new();
    private string? _videosProject;
    private ListBox? _vidList;
    private StackPanel? _vidForm;
    private TextBlock? _vidInfo, _vidTool;
    private ComboBox? _vidIntro;
    private Image? _vidThumb;
    private bool _vidSyncing;
    private readonly Dictionary<string, Control> _vidFields = [];

    private static readonly (int W, int H)[] VideoSizes = [(320, 240), (320, 224), (256, 240), (160, 112)];
    private static readonly int[] VideoFps = [10, 12, 15, 20, 30];
    private static readonly (int Rate, bool Stereo, string Name)[] VideoAudio =
        [(37800, true, "37800 Hz estéreo (CD)"), (37800, false, "37800 Hz mono"), (18900, true, "18900 Hz estéreo"), (18900, false, "18900 Hz mono (mais leve)")];

    internal VideosFile VideosData
    {
        get
        {
            string? dir = ProjectContext.ProjectDir;
            if (!SameDir(dir, _videosProject))
            {
                _videosProject = dir;
                try
                {
                    _videos = dir != null ? VideosFile.Load(dir) : new VideosFile();
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                {
                    AppendLog($"✖ videos.json ilegível: {ex.Message}");
                    _videos = new VideosFile();
                }
            }
            return _videos;
        }
    }

    internal IReadOnlyDictionary<string, Control> VideoFields => _vidFields;

    internal ListBox? VideoList => _vidList;

    private void InitVideosTab()
    {
        if (VideoTabHost == null) return;
        _vidList = new ListBox { MinWidth = 260, MaxHeight = 420, FontSize = 12 };
        _vidList.SelectionChanged += (_, _) =>
        {
            if (!_vidSyncing) BuildVideoForm();
        };
        _vidIntro = new ComboBox { MinWidth = 220, FontSize = 11 };
        _vidIntro.SelectionChanged += (_, _) =>
        {
            // só quando a pessoa troca de verdade (o 1º desenho da lista também avisa "mudou", com o mesmo valor)
            if (_vidSyncing || _vidIntro.SelectedIndex < 0) return;
            string id = _vidIntro.SelectedIndex == 0 || _vidIntro.SelectedIndex > VideosData.Videos.Count ? string.Empty : VideosData.Videos[_vidIntro.SelectedIndex - 1].Id;
            if (id != GameFlow.IntroVideo) SetIntroVideo(id);
        };
        _vidTool = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4) };
        _vidInfo = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel("#F9E2AF"), Margin = new Thickness(0, 6) };
        _vidForm = new StackPanel { Spacing = 3, Width = 420 };
        _vidThumb = new Image { Width = 320, Height = 240, Stretch = Stretch.Uniform };

        var left = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock { Text = "🎬 Vídeos do jogo (FMV)", FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#89B4FA"), FontSize = 14 });
        left.Children.Add(_vidList);
        var buttons = new WrapPanel();
        buttons.Children.Add(CutButton("📂 Importar vídeo...", "MP4, AVI, MKV, MOV, WEBM, MPG... (copiado para a pasta videos do projeto)", () => _ = ImportVideoAsync(), "#89B4FA"));
        buttons.Children.Add(CutButton("📼 Vídeo gerado", "A abertura da Vektor Engine (4 s, feita pelo Studio, sem direitos de terceiros)", () => AddGeneratedVideo()));
        buttons.Children.Add(CutButton("🗑 Apagar", "Tira o vídeo do jogo (o arquivo de origem fica)", () => DeleteSelectedVideo()));
        left.Children.Add(buttons);
        left.Children.Add(new TextBlock { Text = "Vídeo de abertura (depois do logo da BIOS):", FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), Margin = new Thickness(0, 8, 0, 0) });
        left.Children.Add(_vidIntro);
        left.Children.Add(_vidTool);
        left.Children.Add(CutButton("🎞 Converter tudo agora", "Converte os vídeos que mudaram (o build também faz isso)", () => _ = ConvertVideosAsync()));

        var right = new StackPanel { Spacing = 4 };
        right.Children.Add(_vidForm);
        right.Children.Add(_vidInfo);
        right.Children.Add(new Border { BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), Width = 322, HorizontalAlignment = HorizontalAlignment.Left, Child = _vidThumb });
        right.Children.Add(new TextBlock
        {
            FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, Foreground = Tema.Pincel("#A6ADC8"),
            Text = "Como o PS1 toca: o CD lê em velocidade dupla (150 setores/s, 300 KB/s); a cada 8 setores, 1 é de som XA (que o drive toca sozinho) " +
                   "e 7 são de vídeo, comprimido no formato do MDEC. A 15 quadros/s cada quadro tem ~8,75 setores (~17 KB). O jogo usa a memória das salas " +
                   "durante o vídeo e carrega a sala de novo depois. Uma cena do editor de cenas pode tocar um vídeo (campo \"Vídeo\" no inspetor).",
        });

        var root = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
        root.Children.Add(left);
        root.Children.Add(right);
        VideoTabHost.Child = new ScrollViewer { Content = root };
        RefreshVideosTab();
    }

    internal void RefreshVideosTab()
    {
        if (_vidList == null) return;
        VideosFile f = VideosData;
        _vidSyncing = true;
        try
        {
            int sel = _vidList.SelectedIndex;
            _vidList.ItemsSource = f.Videos.Select(v => $"{v.Id}: {v.Name}").ToList();
            _vidList.SelectedIndex = f.Videos.Count == 0 ? -1 : Math.Clamp(sel < 0 ? 0 : sel, 0, f.Videos.Count - 1);
            var intro = new List<string> { "(nenhum)" };
            intro.AddRange(f.Videos.Select(v => v.Id));
            _vidIntro!.ItemsSource = intro;
            _vidIntro.SelectedIndex = f.Videos.FindIndex(v => v.Id == GameFlow.IntroVideo) + 1;
        }
        finally
        {
            _vidSyncing = false;
        }
        string? tool = VideoEncoder.FindTool(ProjectContext.ProjectDir);
        _vidTool!.Text = tool != null ? $"✔ psxavenc: {tool}" : "⚠ psxavenc não encontrado (tools/psxavenc/bin): só dá para usar os .str já convertidos.";
        _vidTool.Foreground = Tema.Pincel(tool != null ? "#A6E3A1" : "#F9E2AF");
        BuildVideoForm();
    }

    private VideoDef? SelectedVideo => _vidList?.SelectedIndex is int i && i >= 0 && i < VideosData.Videos.Count ? VideosData.Videos[i] : null;

    private void BuildVideoForm()
    {
        if (_vidForm == null) return;
        _vidForm.Children.Clear();
        _vidFields.Clear();
        VideoDef? v = SelectedVideo;
        if (v == null)
        {
            _vidForm.Children.Add(CutLabel("Nenhum vídeo. Importe um arquivo ou use o vídeo gerado."));
            _vidInfo!.Text = string.Empty;
            _vidThumb!.Source = null;
            return;
        }
        void Box(string key, string label, string value)
        {
            var b = new TextBox { Text = value, FontSize = 11 };
            _vidFields[key] = b;
            _vidForm.Children.Add(CutRow(label, b));
        }
        void Pick(string key, string label, List<string> items, int sel)
        {
            var c = new ComboBox { ItemsSource = items, SelectedIndex = sel, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
            _vidFields[key] = c;
            _vidForm.Children.Add(CutRow(label, c));
        }
        Box("id", "Nome curto (até 8)", v.Id);
        Box("name", "Nome", v.Name);
        _vidForm.Children.Add(CutRow("Origem", new TextBlock { Text = v.Source, FontSize = 11, Foreground = Tema.Pincel("#CDD6F4"), TextWrapping = TextWrapping.Wrap }));
        Pick("size", "Tamanho", VideoSizes.Select(s => $"{s.W}x{s.H}").ToList(), Array.FindIndex(VideoSizes, s => s.W == v.Width && s.H == v.Height));
        Pick("fps", "Quadros por segundo", VideoFps.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToList(), Array.IndexOf(VideoFps, v.Fps));
        Pick("audio", "Som (XA)", VideoAudio.Select(a => a.Name).ToList(), Array.FindIndex(VideoAudio, a => a.Rate == v.AudioRate && a.Stereo == v.Stereo));
        var skip = new CheckBox { Content = "START pula o vídeo", IsChecked = v.Skippable, FontSize = 11, Foreground = Tema.Pincel("#CDD6F4") };
        _vidFields["skip"] = skip;
        _vidForm.Children.Add(skip);
        var row = new WrapPanel();
        row.Children.Add(CutButton("✔ Aplicar", "Grava no videos.json", () => ApplyVideoFields(), "#A6E3A1"));
        if (Ps1Engine.Core.Video.Editing.VideoEdit.IsEdit(v.Source))
        {
            // vídeo feito no editor: o tamanho, os quadros e o som vêm da edição
            row.Children.Add(CutButton("🎞 Abrir no editor", "Abre a edição na aba Editor de vídeo", () =>
            {
                if (OpenEdit(Ps1Engine.Core.Video.Editing.EditBuild.IdOf(v.Source))) AbrirAba(EditorTab);
            }, "#89B4FA"));
        }
        else if (!VideoGenerator.IsGenerated(v.Source))
        {
            row.Children.Add(CutButton("▶ Abrir o original", "Abre o arquivo de origem no programa do computador", () => OpenVideoSource(v)));
        }
        _vidForm.Children.Add(row);
        UpdateVideoInfo(v);
    }

    private void UpdateVideoInfo(VideoDef v)
    {
        if (ProjectContext.ProjectDir is not { } dir) return;
        string str = VideosFile.StrPath(dir, v.Id);
        if (File.Exists(str))
        {
            StrInfo info = StrFile.Read(File.ReadAllBytes(str));
            _vidInfo!.Text = info.Ok
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Convertido: {info.Frames} quadros {info.Width}x{info.Height}, {info.Seconds:0.0} s, {info.VideoSectors} setores de vídeo + {info.AudioSectors} de som ({(info.AudioSectors > 0 ? $"{info.AudioRate} Hz {(info.Stereo ? "estéreo" : "mono")}" : "sem som")}), {info.CdBytes / 1024} KB no CD.")
                : "✖ .str com problema: " + string.Join("; ", info.Problems);
        }
        else
        {
            _vidInfo!.Text = "Ainda não convertido (Converter tudo agora, ou o build converte).";
        }
        // miniatura: o vídeo gerado mostra o último quadro (o Studio sabe desenhar); os de fora, nada
        _vidThumb!.Source = VideoGenerator.IsGenerated(v.Source) ? FrameBitmap(VideoGenerator.Frame(v.Source[VideoGenerator.Prefix.Length..], VideoGenerator.FrameCount(v.Source[VideoGenerator.Prefix.Length..]) - 1)) : null;
    }

    private static WriteableBitmap FrameBitmap(RgbFrame f)
    {
        var bmp = new WriteableBitmap(new PixelSize(f.Width, f.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using ILockedFramebuffer fb = bmp.Lock();
        var row = new byte[f.Width * 4];
        for (int y = 0; y < f.Height; y++)
        {
            for (int x = 0; x < f.Width; x++)
            {
                int s = (y * f.Width + x) * 3;
                row[x * 4] = f.Pixels[s + 2];
                row[x * 4 + 1] = f.Pixels[s + 1];
                row[x * 4 + 2] = f.Pixels[s];
                row[x * 4 + 3] = 255;
            }
            System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, row.Length);
        }
        return bmp;
    }

    private bool SaveVideos(VideosFile next, string ok)
    {
        List<string> p = next.Validate();
        if (p.Count > 0)
        {
            UpdateStatus("✖ Vídeos: " + string.Join("; ", p) + ".", "#F38BA8");
            return false;
        }
        if (ProjectContext.ProjectDir is not { } dir) return false;
        next.Save(dir);
        _videos = next;
        _videosProject = dir;
        RefreshVideosTab();
        UpdateStatus("✔ Vídeos: " + ok + " (videos.json; o build converte e põe no CD).");
        return true;
    }

    private static VideosFile CloneVideos(VideosFile f) => new() { Version = f.Version, Videos = [.. f.Videos.Select(v => v.Clone())] };

    internal bool ApplyVideoFields()
    {
        int i = _vidList?.SelectedIndex ?? -1;
        if (i < 0 || i >= VideosData.Videos.Count) return false;
        VideosFile next = CloneVideos(VideosData);
        VideoDef v = next.Videos[i];
        string oldId = v.Id;
        v.Id = ((_vidFields["id"] as TextBox)?.Text ?? v.Id).Trim().ToUpperInvariant();
        v.Name = (_vidFields["name"] as TextBox)?.Text ?? v.Name;
        if ((_vidFields["size"] as ComboBox)?.SelectedIndex is int si and >= 0) (v.Width, v.Height) = VideoSizes[si];
        if ((_vidFields["fps"] as ComboBox)?.SelectedIndex is int fi and >= 0) v.Fps = VideoFps[fi];
        if ((_vidFields["audio"] as ComboBox)?.SelectedIndex is int ai and >= 0) (v.AudioRate, v.Stereo) = (VideoAudio[ai].Rate, VideoAudio[ai].Stereo);
        v.Skippable = (_vidFields["skip"] as CheckBox)?.IsChecked == true;
        if (!SaveVideos(next, $"'{v.Id}' gravado")) return false;
        if (oldId != v.Id && GameFlow.IntroVideo == oldId) SetIntroVideo(v.Id); // a abertura acompanha o nome novo
        return true;
    }

    /// <summary>O vídeo gerado pelo Studio (a abertura da Vektor Studios), com um nome curto livre.</summary>
    internal bool AddGeneratedVideo()
    {
        VideosFile next = CloneVideos(VideosData);
        string id = FreeVideoId(next, "ABERTURA");
        next.Videos.Add(new VideoDef { Id = id, Name = "Abertura da Vektor Engine", Source = VideoGenerator.Prefix + "cartela" });
        bool ok = SaveVideos(next, $"vídeo gerado '{id}' acrescentado");
        if (ok && _vidList != null) _vidList.SelectedIndex = next.Videos.Count - 1;
        return ok;
    }

    /// <summary>Copia o arquivo para a pasta videos do projeto e acrescenta o vídeo.</summary>
    internal bool AddVideoFile(string path)
    {
        if (ProjectContext.ProjectDir is not { } dir || !File.Exists(path)) return false;
        string folder = Path.Combine(dir, "videos");
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, Path.GetFileName(path));
        if (!string.Equals(Path.GetFullPath(target), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) File.Copy(path, target, overwrite: true);
        VideosFile next = CloneVideos(VideosData);
        string id = FreeVideoId(next, Ps1Engine.Core.Assets.AssetCdStager.ToIsoBase(Path.GetFileNameWithoutExtension(path)));
        next.Videos.Add(new VideoDef { Id = id, Name = Path.GetFileNameWithoutExtension(path), Source = "videos/" + Path.GetFileName(path) });
        bool ok = SaveVideos(next, $"'{Path.GetFileName(path)}' importado como {id}");
        if (ok && _vidList != null) _vidList.SelectedIndex = next.Videos.Count - 1;
        return ok;
    }

    private static string FreeVideoId(VideosFile f, string wanted)
    {
        string baseId = wanted.Length > 0 ? wanted : "VIDEO";
        if (f.Videos.All(v => v.Id != baseId)) return baseId;
        for (int n = 2; ; n++)
        {
            string suffix = n.ToString(CultureInfo.InvariantCulture);
            string id = baseId[..Math.Min(baseId.Length, 8 - suffix.Length)] + suffix;
            if (f.Videos.All(v => v.Id != id)) return id;
        }
    }

    private async Task ImportVideoAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Vídeo para o jogo (FMV)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Vídeo") { Patterns = ["*.mp4", "*.avi", "*.mkv", "*.mov", "*.webm", "*.mpg", "*.mpeg", "*.m4v", "*.wmv"] }],
        });
        string? src = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (src != null) AddVideoFile(src);
    }

    internal bool DeleteSelectedVideo()
    {
        int i = _vidList?.SelectedIndex ?? -1;
        if (i < 0 || i >= VideosData.Videos.Count) return false;
        VideosFile next = CloneVideos(VideosData);
        string id = next.Videos[i].Id;
        if (CutEditor.File.Cutscenes.Any(c => c.Video == id))
        {
            UpdateStatus($"✖ Vídeos: a cena '{CutEditor.File.Cutscenes.First(c => c.Video == id).Id}' toca '{id}'; tire o vídeo da cena antes.", "#F38BA8");
            return false;
        }
        next.Videos.RemoveAt(i);
        if (GameFlow.IntroVideo == id) SetIntroVideo(string.Empty);
        return SaveVideos(next, $"'{id}' tirado do jogo");
    }

    private void SetIntroVideo(string id)
    {
        GameFlowDef next = GameFlow.Clone();
        next.IntroVideo = id;
        SaveGameFlow(next, id.Length > 0 ? $"vídeo de abertura = {id}" : "sem vídeo de abertura");
    }

    private void OpenVideoSource(VideoDef v)
    {
        if (ProjectContext.ProjectDir is not { } dir) return;
        string p = Path.Combine(dir, v.Source);
        if (!File.Exists(p))
        {
            UpdateStatus($"✖ O arquivo {v.Source} não existe.", "#F38BA8");
            return;
        }
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(p);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppendLog($"✖ Não foi possível abrir {p}: {ex.Message}");
        }
    }

    /// <summary>Converte os vídeos que mudaram (GameVideos.Build) fora da linha da interface.</summary>
    internal async Task<bool> ConvertVideosAsync()
    {
        if (ProjectContext.ProjectDir is not { } dir) return false;
        UpdateStatus("🎞 Convertendo vídeos com o psxavenc...");
        VideoBuildResult r = await Task.Run(() => GameVideos.Build(dir));
        foreach (string l in r.Log) AppendLog("   " + l);
        foreach (string p in r.Problems) AppendLog("✖ " + p);
        Dispatcher.UIThread.Post(() =>
        {
            RefreshVideosTab();
            UpdateStatus(r.Ok ? $"✔ Vídeos prontos: {r.Videos.Count}." : "✖ " + string.Join(" ", r.Problems), r.Ok ? null : "#F38BA8");
        });
        return r.Ok;
    }
}
