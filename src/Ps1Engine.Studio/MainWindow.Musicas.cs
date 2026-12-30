using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba Músicas (music.json): a biblioteca do usuário separada por título, ordem, pacote, gênero, estilo, tipo, modo no
/// jogo e onde aplicar (MusicLibrary, pelo nome e pela duração: ouça e corrija); as músicas do jogo; onde cada uma toca
/// (início, menu, final, créditos, fim de jogo, abertura, perseguição); a música e o ambiente de cada sala; e os sustos
/// (sons curtos sem inimigo, com relâmpago). O build converte para faixas do CD (FFmpeg) e o jogo toca.
/// </summary>
public partial class MainWindow
{
    private MusicFile _music = new();
    private string? _musicProject;
    private List<MusicEntry> _lib = [];
    private string? _libRoot;
    private ListBox? _libList, _mTrackList, _mScareList;
    private ComboBox? _libKind, _libMode, _libPack, _libRoom;
    private TextBox? _libSearch;
    private TextBlock? _libInfo, _libDetail, _mStatus, _mSummary;
    private StackPanel? _mTrackForm, _mUses, _mRooms, _mScareForm;
    private bool _mSync;
    private List<MusicEntry> _libShown = [];
    private static readonly string[] AllKinds = ["Todos os tipos"], AllModes = ["Todos os modos"], AllPacks = ["Todos os pacotes"];
    private static readonly string[] FormatNames = ["CD-DA (faixas de áudio, 44,1 kHz)", "XA (37,8 kHz, 4x menor, troca na hora)"];
    private static readonly string[] ScareWhen = ["Aleatório na sala", "Ao pisar na área", "Um tempo depois de entrar", "Ao examinar (Interagir na área)"];

    /// <summary>Alcance do braço do Interagir no jogo (INTERACT_REACH = 563 unidades = 0,55 m).</summary>
    private const float InteractReachMeters = 563f / 1024f;

    internal MusicFile MusicData
    {
        get
        {
            string? dir = ProjectContext.ProjectDir;
            if (!SameDir(dir, _musicProject))
            {
                _musicProject = dir;
                try
                {
                    _music = dir != null ? MusicFile.Load(dir) : new MusicFile();
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                {
                    AppendLog($"✖ music.json ilegível: {ex.Message}");
                    _music = new MusicFile();
                }
            }
            return _music;
        }
    }

    internal IReadOnlyList<MusicEntry> MusicLibraryShown => _libShown;
    internal ListBox? MusicLibraryList => _libList;
    internal ListBox? MusicTrackList => _mTrackList;
    internal ListBox? MusicScareList => _mScareList;
    internal StackPanel? MusicTrackForm => _mTrackForm;
    internal StackPanel? MusicScareForm => _mScareForm;
    internal StackPanel? MusicUsesPanel => _mUses;
    internal StackPanel? MusicRoomsPanel => _mRooms;

    private static TextBlock Mono(string s, string color = "#CDD6F4") => new() { Text = s, FontFamily = Tema.FonteMono, FontSize = 11, Foreground = Brush(color) };

    private void InitMusicTab()
    {
        if (MusicTabHost == null) return;
        // ---------------- biblioteca
        _libList = new ListBox { Height = 380, Width = 860 };
        _libList.SelectionChanged += (_, _) => ShowLibDetail();
        _libList.DoubleTapped += (_, _) => AddFromLibrary();
        _libKind = new ComboBox { ItemsSource = AllKinds.Concat(MusicLibrary.KindNames).ToList(), SelectedIndex = 0, FontSize = 11 };
        _libMode = new ComboBox { ItemsSource = AllModes.Concat(MusicLibrary.ModeNames).ToList(), SelectedIndex = 0, FontSize = 11 };
        _libPack = new ComboBox { ItemsSource = new List<string> { "Todos os pacotes" }, SelectedIndex = 0, FontSize = 11, MinWidth = 160 };
        _libSearch = new TextBox { Watermark = "buscar no título...", FontSize = 11, Width = 170 };
        foreach (ComboBox c in new[] { _libKind, _libMode, _libPack }) c.SelectionChanged += (_, _) => FilterLibrary();
        _libSearch.TextChanged += (_, _) => FilterLibrary();
        _libRoom = new ComboBox { FontSize = 11, MinWidth = 150 };
        _libInfo = new TextBlock { FontSize = 11, Foreground = Brush("#A6ADC8"), TextWrapping = TextWrapping.Wrap, MaxWidth = 860 };
        _libDetail = new TextBlock { FontSize = 12, Foreground = Brush("#F9E2AF"), TextWrapping = TextWrapping.Wrap, MaxWidth = 860, MinHeight = 36 };

        var left = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock { Text = "📚 Biblioteca de músicas e sons", FontWeight = FontWeight.Bold, Foreground = Brush("#89B4FA"), FontSize = 14 });
        left.Children.Add(_libInfo);
        var filters = new WrapPanel();
        foreach (Control c in new Control[] { _libKind, _libMode, _libPack, _libSearch })
        {
            c.Margin = new Thickness(0, 0, 4, 2);
            filters.Children.Add(c);
        }
        left.Children.Add(filters);
        TextBlock header = Mono("ORD TÍTULO                             GÊNERO          ESTILO                    TIPO        MODO          TEMPO", "#6C7086");
        header.Margin = new Thickness(12, 0, 0, 0); // alinha com o texto dos itens da lista (margem do item)
        left.Children.Add(header);
        left.Children.Add(_libList);
        left.Children.Add(_libDetail);
        var lb = new WrapPanel();
        lb.Children.Add(CutButton("▶ Ouvir", "Toca os primeiros 45 s (o Studio não ouve: confira você)", () => _ = PreviewLibraryAsync(), "#A6E3A1"));
        lb.Children.Add(CutButton("⏹ Parar", "Para o som", () => StopMusicPreview()));
        lb.Children.Add(CutSep());
        lb.Children.Add(CutButton("➕ Música do jogo", "Copia para audio/musicas e põe na lista do jogo (duplo clique faz o mesmo)", () => AddFromLibrary(), "#89B4FA"));
        lb.Children.Add(CutLabel("Sala:"));
        lb.Children.Add(_libRoom);
        lb.Children.Add(CutButton("➕ Ambiente da sala", "Copia para audio/ambientes e mistura em loop na faixa da sala escolhida", () => AddLibraryAmbience(), "#94E2D5"));
        lb.Children.Add(CutButton("➕ Susto", "Corta o começo, copia para audio/sustos e cria um susto na sala escolhida", () => AddLibraryScare(), "#F38BA8"));
        lb.Children.Add(CutButton("🔄 Ler de novo", "Lê a pasta da biblioteca outra vez", () => _ = LoadLibraryAsync(force: true)));
        left.Children.Add(lb);

        // ---------------- o que vai no jogo
        _mTrackList = new ListBox { Height = 220, Width = 520, FontSize = 12 };
        _mTrackList.SelectionChanged += (_, _) =>
        {
            if (!_mSync) BuildTrackForm();
        };
        _mTrackForm = new StackPanel { Spacing = 3, Width = 520 };
        var tracksTab = new StackPanel { Spacing = 4 };
        tracksTab.Children.Add(_mTrackList);
        var tb = new WrapPanel();
        tb.Children.Add(CutButton("▶ Ouvir", "Toca a música escolhida (do projeto)", () => _ = PreviewProjectFileAsync(SelectedTrack?.Source)));
        tb.Children.Add(CutButton("⬆", "Antes na ordem", () => MoveTrack(-1)));
        tb.Children.Add(CutButton("⬇", "Depois na ordem", () => MoveTrack(1)));
        tb.Children.Add(CutButton("🗑 Tirar", "Tira a música do jogo (o arquivo em audio/ fica)", () => RemoveTrack()));
        tracksTab.Children.Add(tb);
        tracksTab.Children.Add(_mTrackForm);

        _mUses = new StackPanel { Spacing = 3, Width = 520 };
        _mRooms = new StackPanel { Spacing = 6, Width = 520 };
        _mScareList = new ListBox { Height = 160, Width = 520, FontSize = 12 };
        _mScareList.SelectionChanged += (_, _) =>
        {
            if (!_mSync) BuildScareForm();
        };
        _mScareForm = new StackPanel { Spacing = 3, Width = 520 };
        var scaresTab = new StackPanel { Spacing = 4 };
        scaresTab.Children.Add(new TextBlock
        {
            Text = "Sons curtos que tocam sem inimigo nenhum: em tempos aleatórios na sala, ao pisar numa área ou um tempo depois de entrar. Só suspense. Relâmpago: a tela pisca de branco junto.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brush("#A6ADC8"), MaxWidth = 520,
        });
        scaresTab.Children.Add(_mScareList);
        var sb = new WrapPanel();
        sb.Children.Add(CutButton("▶ Ouvir", "Toca o susto (o trecho cortado do projeto)", () => _ = PreviewProjectFileAsync(SelectedScare?.Source)));
        sb.Children.Add(CutButton("🗑 Tirar", "Tira o susto do jogo", () => RemoveScare()));
        scaresTab.Children.Add(sb);
        scaresTab.Children.Add(_mScareForm);

        var inner = new TabControl { Width = 540 };
        inner.Items.Add(new TabItem { Header = "🎼 Músicas do jogo", FontSize = 12, Content = new ScrollViewer { Content = tracksTab, MaxHeight = 700 } });
        inner.Items.Add(new TabItem { Header = "📍 Onde toca", FontSize = 12, Content = new ScrollViewer { Content = _mUses, MaxHeight = 700 } });
        inner.Items.Add(new TabItem { Header = "🏠 Salas", FontSize = 12, Content = new ScrollViewer { Content = _mRooms, MaxHeight = 700 } });
        inner.Items.Add(new TabItem { Header = "😱 Sustos", FontSize = 12, Content = new ScrollViewer { Content = scaresTab, MaxHeight = 700 } });

        var right = new StackPanel { Spacing = 4 };
        right.Children.Add(new TextBlock { Text = "🎮 No jogo (music.json)", FontWeight = FontWeight.Bold, Foreground = Brush("#CBA6F7"), FontSize = 14 });
        right.Children.Add(inner);

        _mStatus = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 1300 };
        _mSummary = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 1300, Foreground = Brush("#F9E2AF") };
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(left);
        top.Children.Add(right);
        var root = new StackPanel { Margin = new Thickness(10), Spacing = 4 };
        root.Children.Add(top);
        var bottom = new WrapPanel();
        bottom.Children.Add(CutButton("🎵 Converter agora", "Converte as faixas do CD e os sustos (o build também faz)", () => _ = ConvertMusicAsync(), "#F9E2AF"));
        root.Children.Add(bottom);
        root.Children.Add(_mSummary);
        root.Children.Add(_mStatus);
        root.Children.Add(new TextBlock
        {
            FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 1300, Foreground = Brush("#A6ADC8"),
            Text = "Como o PS1 toca: as músicas são faixas de áudio do CD (CD-DA, 44,1 kHz estéreo): o leitor toca sozinho, sem gastar a memória de som. " +
                   "Cada minuto ocupa ~10 MB do CD. O ambiente da sala é misturado na faixa dela (loop). Enquanto o jogo lê o CD (troca de sala, vídeo), a " +
                   "música para e volta na sala nova. Os sustos são sons curtos na memória de som (SPU, 378 KB para todos os sons). A separação por gênero, " +
                   "estilo e modo vem do nome dos arquivos e da duração: ouça e troque o que não combinar.",
        });
        MusicTabHost.Child = new ScrollViewer { Content = root, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        RefreshMusicTab();
        _ = LoadLibraryAsync();
    }

    internal void RefreshMusicTab()
    {
        if (_mTrackList == null) return;
        _mSync = true;
        try
        {
            MusicFile m = MusicData;
            int ts = _mTrackList.SelectedIndex, ss = _mScareList!.SelectedIndex;
            _mTrackList.ItemsSource = m.Tracks.Select(t => $"{t.Id}: {t.Title}  [{MusicLibrary.ModeNames[(int)t.Mode]}]").ToList();
            _mTrackList.SelectedIndex = m.Tracks.Count == 0 ? -1 : Math.Clamp(ts < 0 ? 0 : ts, 0, m.Tracks.Count - 1);
            _mScareList.ItemsSource = m.Scares.Select(s => $"{s.Id}: {s.Name}  [{RoomName(s.Room)}, {ScareKindName(s.Kind)}]").ToList();
            _mScareList.SelectedIndex = m.Scares.Count == 0 ? -1 : Math.Clamp(ss < 0 ? 0 : ss, 0, m.Scares.Count - 1);
            var rooms = RoomChoices();
            int rs = _libRoom!.SelectedIndex;
            _libRoom.ItemsSource = rooms.Select(r => r.Name).ToList();
            _libRoom.SelectedIndex = rooms.Count == 0 ? -1 : Math.Clamp(rs < 0 ? 0 : rs, 0, rooms.Count - 1);
        }
        finally
        {
            _mSync = false;
        }
        BuildTrackForm();
        BuildUsesPanel2();
        BuildRoomsPanel();
        BuildScareForm();
        UpdateMusicSummary();
    }

    private static string ScareKindName(ScareKind k) => k switch
    {
        ScareKind.Area => "ao pisar na área",
        ScareKind.AoEntrar => "ao entrar",
        ScareKind.AoExaminar => "ao examinar",
        _ => "aleatório",
    };

    /// <summary>As salas do mundo (id, nome); a 1ª opção "todas" só nos sustos.</summary>
    private List<(int Id, string Name)> RoomChoices()
    {
        try
        {
            return [.. WorldFromGraph().Rooms.Select(r => ((int)r.Id, $"{r.Id}: {r.Name}"))];
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException)
        {
            return [];
        }
    }

    private string RoomName(int id) => id == 0 ? "todas as salas" : RoomChoices().FirstOrDefault(r => r.Id == id).Name ?? $"sala {id}";

    internal bool ChangeMusic(Action<MusicFile> change, string what, bool rebuild = false)
    {
        if (ProjectContext.ProjectDir is not { } dir) return false;
        MusicFile next = MusicData.Clone();
        change(next);
        _music = next;
        _musicProject = dir;
        List<string> p = next.Validate();
        bool ok = p.Count == 0;
        if (ok) next.Save(dir);
        if (_mStatus != null)
        {
            _mStatus.Text = ok ? $"✔ {what} (music.json gravado; o build converte para o CD)." : "⚠ Ainda não gravado: " + string.Join("; ", p) + ".";
            _mStatus.Foreground = Brush(ok ? "#A6E3A1" : "#F9E2AF");
        }
        if (rebuild) RefreshMusicTab();
        else UpdateMusicSummary();
        return ok;
    }

    private void UpdateMusicSummary()
    {
        if (_mSummary == null) return;
        MusicFile m = MusicData;
        List<CdMusicItem> plan = MusicBuilder.Plan(m);
        string dir = ProjectContext.ProjectDir;
        double secs = plan.Sum(TrackSeconds);
        double scareKb = m.Scares.Sum(s => s.Clip * s.Rate * 16 / 28 / 1024.0);
        // XA: grupos de 8 do tamanho da mais longa, 150 setores de 2336 bytes por segundo
        double xaMb = plan.Select((it, i) => (i / XaMusic.ChannelsPerFile, Secs: TrackSeconds(it))).GroupBy(x => x.Item1).Sum(g => g.Max(x => x.Secs)) * XaMusic.SectorsPerSecond * XaMusic.Sector / 1024 / 1024;
        string fmt = m.Format == MusicFormat.Xa
            ? string.Create(CultureInfo.InvariantCulture, $"XA: {plan.Count} música(s) em {(plan.Count + 7) / 8} arquivo(s), ~{xaMb:0} MB (em CD-DA seriam ~{secs * 176400 / 1024 / 1024:0} MB)")
            : string.Create(CultureInfo.InvariantCulture, $"CD-DA: {plan.Count} faixa(s), ~{secs / 60:0.0} min, ~{secs * 176400 / 1024 / 1024:0} MB (em XA seriam ~{xaMb:0} MB)");
        _mSummary.Text = string.Create(CultureInfo.InvariantCulture,
            $"{fmt}, de 650 MB. Sustos: {m.Scares.Count}, ~{scareKb:0} KB na memória de som (os 33 sons do jogo usam ~130 KB de 378 KB).");
    }

    /// <summary>Duração estimada da faixa (o corte, a biblioteca ou o arquivo).</summary>
    private double TrackSeconds(CdMusicItem it)
    {
        MusicTrackDef? t = it.TrackId == null ? null : MusicData.Tracks.Find(x => x.Id == it.TrackId);
        if (t != null && t.Length > 0) return t.Length;
        MusicEntry? e = t == null ? null : _lib.FirstOrDefault(x => x.Title == t.Title);
        double? d = e?.Seconds ?? (t != null ? MusicLibrary.WavSeconds(Path.Combine(ProjectContext.ProjectDir, t.Source)) : 30);
        return Math.Max(4, d ?? 60);
    }

    // ---------------------------------------------------------------- biblioteca

    private async Task LoadLibraryAsync(bool force = false)
    {
        _libRoot = MusicLibrary.FindDefault(ProjectContext.ProjectDir);
        if (_libRoot == null)
        {
            if (_libInfo != null) _libInfo.Text = "⚠ Biblioteca não encontrada (DocumentaçãoExterna/sounds/Agrupados ou a variável PS1_MUSIC_LIBRARY).";
            return;
        }
        if (_lib.Count > 0 && !force) return;
        if (_libInfo != null) _libInfo.Text = "⏳ Lendo a biblioteca (a 1ª vez mede a duração de cada arquivo)...";
        string root = _libRoot;
        string? ff = Ffmpeg.Find(ProjectContext.ProjectDir);
        _lib = await Task.Run(() => MusicLibrary.Scan(root, ff == null ? null : f => Ffmpeg.Duration(ff, f)));
        Dispatcher.UIThread.Post(() =>
        {
            if (_libPack != null)
            {
                _libPack.ItemsSource = AllPacks.Concat(_lib.Select(e => e.Pack).Distinct()).ToList();
                _libPack.SelectedIndex = 0;
            }
            if (_libInfo != null)
            {
                _libInfo.Text = string.Create(CultureInfo.InvariantCulture,
                    $"{_lib.Count} arquivos em {root}: {string.Join(", ", _lib.GroupBy(e => e.Kind).Select(g => $"{g.Count()} {MusicLibrary.KindNames[(int)g.Key].ToLowerInvariant()}"))}. Separados pelo nome e pela duração (ouça e corrija).");
            }
            FilterLibrary();
            UpdateMusicSummary();
        });
    }

    /// <summary>Lê a biblioteca sem tarefa de fundo (para os testes: esperar uma tarefa na linha da interface trava).</summary>
    internal int LoadLibraryNow()
    {
        _libRoot = MusicLibrary.FindDefault(ProjectContext.ProjectDir);
        if (_libRoot == null) return 0;
        string? ff = Ffmpeg.Find(ProjectContext.ProjectDir);
        _lib = MusicLibrary.Scan(_libRoot, ff == null ? null : f => Ffmpeg.Duration(ff, f));
        if (_libPack != null)
        {
            _libPack.ItemsSource = AllPacks.Concat(_lib.Select(e => e.Pack).Distinct()).ToList();
            _libPack.SelectedIndex = 0;
        }
        FilterLibrary();
        return _lib.Count;
    }

    private void FilterLibrary()
    {
        if (_libList == null) return;
        int kind = (_libKind?.SelectedIndex ?? 0) - 1, mode = (_libMode?.SelectedIndex ?? 0) - 1;
        string pack = _libPack?.SelectedIndex > 0 ? _libPack.SelectedItem as string ?? string.Empty : string.Empty;
        string q = _libSearch?.Text?.Trim() ?? string.Empty;
        _libShown = [.. _lib.OrderBy(e => e.Kind).ThenBy(e => e.Pack, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Order).Where(e => (kind < 0 || (int)e.Kind == kind) && (mode < 0 || (int)e.Mode == mode) && (pack.Length == 0 || e.Pack == pack) &&
                                       (q.Length == 0 || e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Style.Contains(q, StringComparison.OrdinalIgnoreCase)))];
        static string Fit(string s, int n) => s.Length > n ? s[..(n - 1)] + "…" : s.PadRight(n);
        // cada linha um texto de largura fixa (as colunas batem com o cabeçalho); música primeiro
        _libList.ItemsSource = _libShown.Select(e => Mono(string.Create(CultureInfo.InvariantCulture,
            $"{e.Order,3} {Fit(e.Title, 34)} {Fit(e.Genre, 15)} {Fit(e.Style, 25)} {Fit(MusicLibrary.KindNames[(int)e.Kind], 11)} {Fit(MusicLibrary.ModeNames[(int)e.Mode], 13)} {(int)e.Seconds / 60}:{(int)e.Seconds % 60:00}"),
            e.Kind switch { MusicKind.Musica => "#CDD6F4", MusicKind.Ambiente => "#94E2D5", MusicKind.Efeito => "#F38BA8", _ => "#A6ADC8" })).ToList();
    }

    private MusicEntry? SelectedLib => _libList?.SelectedIndex is int i && i >= 0 && i < _libShown.Count ? _libShown[i] : null;

    private void ShowLibDetail()
    {
        if (_libDetail == null) return;
        MusicEntry? e = SelectedLib;
        _libDetail.Text = e == null ? string.Empty
            : $"{e.Title} — {e.Pack}, nº {e.Order}. Gênero: {e.Genre}. Estilo: {e.Style}. Tipo: {MusicLibrary.KindNames[(int)e.Kind]}. Modo: {MusicLibrary.ModeNames[(int)e.Mode]}.{(e.Loop ? " Repete (loop)." : string.Empty)}\nOnde aplicar: {e.Where}";
    }

    private int SelectedRoomForLib()
    {
        var rooms = RoomChoices();
        int i = _libRoom?.SelectedIndex ?? -1;
        return i >= 0 && i < rooms.Count ? rooms[i].Id : rooms.Count > 0 ? rooms[0].Id : 1;
    }

    internal bool AddFromLibrary(MusicEntry? e = null)
    {
        e ??= SelectedLib;
        if (e == null || _libRoot == null || ProjectContext.ProjectDir is not { } dir) return false;
        if (e.Kind is MusicKind.Efeito)
        {
            return AddLibraryScare(e);
        }
        try
        {
            MusicTrackDef t = MusicAssets.AddTrack(dir, _libRoot, e, MusicData.Tracks.Select(x => x.Id));
            bool ok = ChangeMusic(m => m.Tracks.Add(t), $"música '{t.Title}' no jogo como {t.Id}", rebuild: true);
            if (_mTrackList != null) _mTrackList.SelectedIndex = MusicData.Tracks.Count - 1;
            return ok;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            MusicStatus("✖ " + ex.Message, "#F38BA8");
            return false;
        }
    }

    internal bool AddLibraryAmbience(MusicEntry? e = null, int room = -1)
    {
        e ??= SelectedLib;
        if (e == null || _libRoot == null || ProjectContext.ProjectDir is not { } dir) return false;
        if (room < 0) room = SelectedRoomForLib();
        try
        {
            string src = MusicAssets.Import(dir, Path.Combine(_libRoot, e.RelPath), MusicAssets.AmbienceDir);
            return ChangeMusic(m =>
            {
                if (!m.Rooms.TryGetValue(room, out RoomMusicDef? r)) m.Rooms[room] = r = new RoomMusicDef();
                r.Ambience = src;
            }, $"ambiente '{e.Title}' na sala {room}", rebuild: true);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            MusicStatus("✖ " + ex.Message, "#F38BA8");
            return false;
        }
    }

    internal bool AddLibraryScare(MusicEntry? e = null, int room = -1)
    {
        e ??= SelectedLib;
        if (e == null || _libRoot == null || ProjectContext.ProjectDir is not { } dir) return false;
        if (room < 0) room = SelectedRoomForLib();
        try
        {
            ScareDef s = MusicAssets.AddScare(dir, _libRoot, e, MusicData.Scares.Select(x => x.Id), room);
            bool ok = ChangeMusic(m => m.Scares.Add(s), $"susto '{s.Name}' na sala {room} como {s.Id}", rebuild: true);
            if (_mScareList != null) _mScareList.SelectedIndex = MusicData.Scares.Count - 1;
            return ok;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            MusicStatus("✖ " + ex.Message, "#F38BA8");
            return false;
        }
    }

    private void MusicStatus(string text, string color = "#A6E3A1")
    {
        if (_mStatus == null) return;
        _mStatus.Text = text;
        _mStatus.Foreground = Brush(color);
    }

    // ---------------------------------------------------------------- ouvir

    private async Task PreviewLibraryAsync()
    {
        if (SelectedLib is { } e && _libRoot != null) await PreviewFileAsync(Path.Combine(_libRoot, e.RelPath), e.Title);
    }

    private async Task PreviewProjectFileAsync(string? rel)
    {
        if (rel != null && ProjectContext.ProjectDir is { } dir) await PreviewFileAsync(Path.Combine(dir, rel), Path.GetFileName(rel));
    }

    /// <summary>Os primeiros 45 s do arquivo (FFmpeg → WAV na memória), no tocador do Windows.</summary>
    private async Task PreviewFileAsync(string file, string what)
    {
        string? ff = Ffmpeg.Find(ProjectContext.ProjectDir);
        if (ff == null || !File.Exists(file))
        {
            MusicStatus("✖ Para ouvir é preciso o FFmpeg (tools/ffmpeg) e o arquivo.", "#F38BA8");
            return;
        }
        string tmp = Path.Combine(Path.GetTempPath(), $"ps1ouvir_{Guid.NewGuid():N}.wav");
        string? why = await Task.Run(() => Ffmpeg.Run(ff, ["-v", "error", "-y", "-t", "45", "-i", file, "-ac", "2", "-ar", "44100", "-c:a", "pcm_s16le", tmp]));
        if (why != null || !File.Exists(tmp))
        {
            MusicStatus("✖ " + (why ?? "não deu para ler o arquivo"), "#F38BA8");
            return;
        }
        byte[] wav = await File.ReadAllBytesAsync(tmp);
        File.Delete(tmp);
        PlayWav(wav, what + " (primeiros 45 s)");
    }

    private void StopMusicPreview()
    {
        try
        {
            _soundPreviewAudio.Parar();
        }
        catch (InvalidOperationException)
        {
            // nada tocando
        }
    }

    // ---------------------------------------------------------------- músicas do jogo

    private MusicTrackDef? SelectedTrack => _mTrackList?.SelectedIndex is int i && i >= 0 && i < MusicData.Tracks.Count ? MusicData.Tracks[i] : null;

    private static NumericUpDown Dec(double value, double min, double max, double step, string fmt, Action<double> set)
    {
        var n = new NumericUpDown { Value = (decimal)value, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step, FormatString = fmt, FontSize = 11, MinWidth = 120 };
        decimal last = (decimal)value;
        n.ValueChanged += (_, e) =>
        {
            if (e.NewValue is not decimal d || d == last) return; // o 1º desenho também avisa, com o mesmo valor
            last = d;
            set((double)d);
        };
        return n;
    }

    private static TextBox Text(string value, Action<string> set)
    {
        var t = new TextBox { Text = value, FontSize = 11 };
        t.LostFocus += (_, _) =>
        {
            if ((t.Text ?? string.Empty) != value)
            {
                value = t.Text ?? string.Empty;
                set(value);
            }
        };
        return t;
    }

    private static ComboBox Pick(IList<string> items, int sel, Action<int> set)
    {
        var c = new ComboBox { ItemsSource = items, SelectedIndex = sel, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
        int last = sel;
        c.SelectionChanged += (_, _) =>
        {
            if (c.SelectedIndex < 0 || c.SelectedIndex == last) return;
            last = c.SelectedIndex;
            set(last);
        };
        return c;
    }

    private void BuildTrackForm()
    {
        if (_mTrackForm == null) return;
        _mTrackForm.Children.Clear();
        if (SelectedTrack is not { } t)
        {
            _mTrackForm.Children.Add(CutLabel("Nenhuma música. Escolha na biblioteca e clique em \"➕ Música do jogo\" (ou duplo clique)."));
            return;
        }
        int i = _mTrackList!.SelectedIndex;
        void Set(Action<MusicTrackDef> a, string what, bool rebuild = false) => ChangeMusic(m => a(m.Tracks[i]), what, rebuild);
        _mTrackForm.Children.Add(CutRow("Nome curto (até 8)", Text(t.Id, v =>
        {
            string nid = v.Trim().ToUpperInvariant(), old = MusicData.Tracks[i].Id;
            ChangeMusic(m =>
            {
                m.Tracks[i].Id = nid;
                foreach (MusicUse u in m.Uses.Where(kv => kv.Value == old).Select(kv => kv.Key).ToList()) m.Uses[u] = nid;
                foreach (RoomMusicDef r in m.Rooms.Values.Where(r => r.Music == old)) r.Music = nid;
            }, $"música {old} → {nid}", rebuild: true);
        })));
        _mTrackForm.Children.Add(CutRow("Título", Text(t.Title, v => Set(x => x.Title = v, "título", rebuild: true))));
        _mTrackForm.Children.Add(CutRow("Gênero", Text(t.Genre, v => Set(x => x.Genre = v, "gênero"))));
        _mTrackForm.Children.Add(CutRow("Estilo musical", Text(t.Style, v => Set(x => x.Style = v, "estilo"))));
        _mTrackForm.Children.Add(CutRow("Modo no jogo", Pick(MusicLibrary.ModeNames, (int)t.Mode, v => Set(x => x.Mode = (MusicMode)v, "modo", rebuild: true))));
        _mTrackForm.Children.Add(CutRow("Ordem", Dec(t.Order, 0, 999, 1, "0", v => Set(x => x.Order = (int)v, "ordem"))));
        _mTrackForm.Children.Add(CutRow("Repete (loop)", Check("Ao acabar, começa de novo", t.Loop, v => Set(x => x.Loop = v, "loop"))));
        _mTrackForm.Children.Add(CutRow("Volume (%)", Dec(t.Volume, 0, 200, 5, "0", v => Set(x => x.Volume = (int)v, "volume"))));
        _mTrackForm.Children.Add(CutRow("Começa em (s)", Dec(t.Start, 0, 3600, 1, "0.0", v => Set(x => x.Start = v, "começo"))));
        _mTrackForm.Children.Add(CutRow("Duração (s, 0 = tudo)", Dec(t.Length, 0, 3600, 1, "0.0", v => Set(x => x.Length = v, "duração"))));
        _mTrackForm.Children.Add(CutRow("Entrada suave (s)", Dec(t.FadeIn, 0, 30, 0.5, "0.0", v => Set(x => x.FadeIn = v, "entrada suave"))));
        _mTrackForm.Children.Add(CutRow("Saída suave (s)", Dec(t.FadeOut, 0, 30, 0.5, "0.0", v => Set(x => x.FadeOut = v, "saída suave"))));
        _mTrackForm.Children.Add(CutRow("Sala de som", Check("Aparece na sala de som do jogo", t.SoundTest, v => Set(x => x.SoundTest = v, "sala de som"))));
        _mTrackForm.Children.Add(CutLabel($"Arquivo: {t.Source}", "#6C7086"));
        // capa da sala de som: a imagem escolhida ou a gerada (cor do modo, número da faixa e título)
        var cover = new Image { Width = 96, Height = 96, Stretch = Stretch.None };
        RenderOptions.SetBitmapInterpolationMode(cover, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        cover.Source = FrameBitmap(CoverPreview(t));
        var coverRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        coverRow.Children.Add(new Border { BorderBrush = Brush("#45475A"), BorderThickness = new Thickness(1), Child = cover });
        var cb = new StackPanel { Spacing = 2 };
        cb.Children.Add(CutLabel(t.Cover.Length > 0 ? "Imagem: " + t.Cover : "Capa gerada (cor do modo, número e título)"));
        cb.Children.Add(CutButton("🖼 Escolher imagem...", "PNG, JPG, BMP... (cortada no quadrado de 96x96, copiada para audio/capas)", () => _ = PickCoverAsync(), "#89B4FA"));
        if (t.Cover.Length > 0) cb.Children.Add(CutButton("↺ Usar a capa gerada", "Tira a imagem escolhida", () => SetTrackCover(string.Empty)));
        coverRow.Children.Add(cb);
        _mTrackForm.Children.Add(CutRow("Capa (sala de som)", coverRow));
    }

    private Ps1Engine.Core.Video.RgbFrame CoverPreview(MusicTrackDef t)
    {
        string dir = ProjectContext.ProjectDir;
        int track = MusicBuilder.CdTrackOf(MusicBuilder.Plan(MusicData), t.Id);
        if (track == 0) track = MusicData.Tracks.IndexOf(t) + 2;
        try
        {
            return t.Cover.Length > 0 ? MusicCovers.FromImage(Path.Combine(dir, t.Cover)) : MusicCovers.Generate(dir, track, t.Title, t.Mode, t.Genre);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            return new Ps1Engine.Core.Video.RgbFrame(MusicCovers.Size, MusicCovers.Size);
        }
    }

    /// <summary>Copia a imagem para audio/capas e põe como capa da música escolhida ("" = a gerada).</summary>
    internal bool SetTrackCover(string imageOrEmpty)
    {
        if (SelectedTrack is null || ProjectContext.ProjectDir is not { } dir) return false;
        int i = _mTrackList!.SelectedIndex;
        string rel = imageOrEmpty.Length == 0 ? string.Empty : MusicAssets.Import(dir, imageOrEmpty, "audio/capas");
        return ChangeMusic(m => m.Tracks[i].Cover = rel, rel.Length == 0 ? "capa gerada" : $"capa {rel}", rebuild: true);
    }

    private async Task PickCoverAsync()
    {
        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Capa da música (sala de som)",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Imagem") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"] }],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } p) SetTrackCover(p);
    }

    private void MoveTrack(int delta)
    {
        int i = _mTrackList?.SelectedIndex ?? -1, j = i + delta;
        if (i < 0 || j < 0 || j >= MusicData.Tracks.Count) return;
        ChangeMusic(m => (m.Tracks[i], m.Tracks[j]) = (m.Tracks[j], m.Tracks[i]), "ordem da lista", rebuild: true);
        if (_mTrackList != null) _mTrackList.SelectedIndex = j;
    }

    internal bool RemoveTrack()
    {
        if (SelectedTrack is not { } t) return false;
        int i = _mTrackList!.SelectedIndex;
        return ChangeMusic(m =>
        {
            m.Tracks.RemoveAt(i);
            foreach (MusicUse u in m.Uses.Where(kv => kv.Value == t.Id).Select(kv => kv.Key).ToList()) m.Uses.Remove(u);
            foreach (RoomMusicDef r in m.Rooms.Values.Where(r => r.Music == t.Id)) r.Music = string.Empty;
        }, $"música {t.Id} tirada (as telas e salas dela ficaram sem música)", rebuild: true);
    }

    // ---------------------------------------------------------------- onde toca e salas

    private void BuildUsesPanel2()
    {
        if (_mUses == null) return;
        _mUses.Children.Clear();
        var options = new List<string> { "(nenhuma)" };
        options.AddRange(MusicData.Tracks.Select(t => $"{t.Id}: {t.Title}"));
        foreach (MusicUse use in Enum.GetValues<MusicUse>())
        {
            int sel = MusicData.Uses.TryGetValue(use, out string? id) ? MusicData.Tracks.FindIndex(t => t.Id == id) + 1 : 0;
            MusicUse u = use;
            _mUses.Children.Add(CutRow(MusicFile.UseNames[(int)use], Pick(options, Math.Max(0, sel), v => ChangeMusic(m =>
            {
                if (v == 0) m.Uses.Remove(u);
                else m.Uses[u] = m.Tracks[v - 1].Id;
            }, $"{MusicFile.UseNames[(int)u]} = {(v == 0 ? "nenhuma" : MusicData.Tracks[v - 1].Id)}"))));
        }
        _mUses.Children.Add(CutRow("Formato no CD", Pick(FormatNames, (int)MusicData.Format,
            v => ChangeMusic(m => m.Format = (MusicFormat)v, v == 1 ? "músicas em XA" : "músicas em CD-DA", rebuild: true))));
        _mUses.Children.Add(new TextBlock
        {
            Text = "CD-DA: qualidade de CD, ~10 MB por minuto de cada música. XA: ~2,5 MB por minuto, até 8 músicas intercaladas num arquivo; o jogo troca entre elas na hora (a perseguição entra no mesmo ponto do tempo, sem procurar no disco). Nos dois, uma leitura do CD (troca de sala) para a música e ela volta do ponto onde estaria.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brush("#A6ADC8"), MaxWidth = 500,
        });
        _mUses.Children.Add(CutRow("Volta ao calmo depois de (s)", Dec(MusicData.ChaseCalmSeconds, 1, 60, 1, "0", v => ChangeMusic(m => m.ChaseCalmSeconds = v, "tempo da perseguição"))));
        _mUses.Children.Add(new TextBlock
        {
            Text = "Perseguição (música dinâmica): quando um inimigo vê o jogador e vai atrás dele, esta música entra com fade cruzado; depois do tempo acima sem perseguição, volta a da sala. Créditos sem música: continua a do final. Menu sem música: continua a de início.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brush("#A6ADC8"), MaxWidth = 500,
        });
    }

    private void BuildRoomsPanel()
    {
        if (_mRooms == null) return;
        _mRooms.Children.Clear();
        var tracks = new List<string> { "(sem música)" };
        tracks.AddRange(MusicData.Tracks.Select(t => $"{t.Id}: {t.Title}"));
        string dir = Path.Combine(ProjectContext.ProjectDir, "audio", "ambientes");
        var ambFiles = Directory.Exists(dir) ? Directory.GetFiles(dir).Where(f => MusicLibrary.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Select(f => MusicAssets.AmbienceDir + "/" + Path.GetFileName(f)).Order().ToList() : [];
        var ambs = new List<string> { "(sem ambiente)" };
        ambs.AddRange(ambFiles.Select(Path.GetFileNameWithoutExtension)!);
        foreach (var (id, name) in RoomChoices())
        {
            RoomMusicDef r = MusicData.Rooms.TryGetValue(id, out RoomMusicDef? rr) ? rr : new RoomMusicDef();
            int room = id;
            var box = new StackPanel { Spacing = 2 };
            box.Children.Add(CutLabel("🏠 " + name, "#94E2D5"));
            box.Children.Add(CutRow("Música", Pick(tracks, Math.Max(0, MusicData.Tracks.FindIndex(t => t.Id == r.Music) + 1), v => ChangeMusic(m =>
            {
                if (!m.Rooms.TryGetValue(room, out RoomMusicDef? x)) m.Rooms[room] = x = new RoomMusicDef();
                x.Music = v == 0 ? string.Empty : m.Tracks[v - 1].Id;
            }, $"música da sala {room}"))));
            var tense = Pick(tracks, Math.Max(0, MusicData.Tracks.FindIndex(t => t.Id == r.TenseMusic) + 1), v => ChangeMusic(m =>
            {
                if (!m.Rooms.TryGetValue(room, out RoomMusicDef? x)) m.Rooms[room] = x = new RoomMusicDef();
                x.TenseMusic = v == 0 ? string.Empty : m.Tracks[v - 1].Id;
            }, $"variante tensa da sala {room}"));
            ToolTip.SetTip(tense, "G1: com o inimigo perto, o jogo troca para esta música e, calmo de novo, volta. No formato XA a troca é na hora, no mesmo ponto do tempo: componha as duas com o mesmo tamanho e andamento.");
            box.Children.Add(CutRow("Variante tensa", tense));
            box.Children.Add(CutRow("Ambiente (loop)", Pick(ambs, Math.Max(0, ambFiles.IndexOf(r.Ambience) + 1), v => ChangeMusic(m =>
            {
                if (!m.Rooms.TryGetValue(room, out RoomMusicDef? x)) m.Rooms[room] = x = new RoomMusicDef();
                x.Ambience = v == 0 ? string.Empty : ambFiles[v - 1];
            }, $"ambiente da sala {room}"))));
            box.Children.Add(CutRow("Volume do ambiente (%)", Dec(r.AmbienceVolume, 0, 200, 5, "0", v => ChangeMusic(m =>
            {
                if (!m.Rooms.TryGetValue(room, out RoomMusicDef? x)) m.Rooms[room] = x = new RoomMusicDef();
                x.AmbienceVolume = (int)v;
            }, $"volume do ambiente da sala {room}"))));
            var vol = Dec(r.Volume, 0, 200, 5, "0", v => ChangeMusic(m =>
            {
                if (!m.Rooms.TryGetValue(room, out RoomMusicDef? x)) m.Rooms[room] = x = new RoomMusicDef();
                x.Volume = (int)v;
            }, $"volume da música na sala {room}"));
            ToolTip.SetTip(vol, "Mais baixo em salas pequenas, mais alto em salas grandes. O jogo muda o volume do CD na hora: a mesma faixa serve salas com volumes diferentes.");
            box.Children.Add(CutRow("Volume da música aqui (%)", vol));
            _mRooms.Children.Add(box);
        }
        if (_mRooms.Children.Count == 0) _mRooms.Children.Add(CutLabel("O projeto não tem salas (aba Grafo de Salas)."));
        _mRooms.Children.Add(new TextBlock
        {
            Text = "O ambiente é misturado em loop dentro da faixa da sala (uma faixa do CD por combinação de música + ambiente). Para pôr outro ambiente aqui, escolha um na biblioteca e clique em \"➕ Ambiente da sala\".",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brush("#A6ADC8"), MaxWidth = 500,
        });
    }

    // ---------------------------------------------------------------- sustos

    private ScareDef? SelectedScare => _mScareList?.SelectedIndex is int i && i >= 0 && i < MusicData.Scares.Count ? MusicData.Scares[i] : null;

    private void BuildScareForm()
    {
        if (_mScareForm == null) return;
        _mScareForm.Children.Clear();
        if (SelectedScare is not { } s)
        {
            _mScareForm.Children.Add(CutLabel("Nenhum susto. Escolha um efeito curto na biblioteca (trovão, sino, passos) e clique em \"➕ Susto\"."));
            return;
        }
        int i = _mScareList!.SelectedIndex;
        void Set(Action<ScareDef> a, string what, bool rebuild = false) => ChangeMusic(m => a(m.Scares[i]), what, rebuild);
        _mScareForm.Children.Add(CutRow("Nome curto (até 6)", Text(s.Id, v => Set(x => x.Id = v.Trim().ToUpperInvariant(), "nome curto", rebuild: true))));
        _mScareForm.Children.Add(CutRow("Nome", Text(s.Name, v => Set(x => x.Name = v, "nome", rebuild: true))));
        var rooms = RoomChoices();
        var roomNames = new List<string> { "Todas as salas" };
        roomNames.AddRange(rooms.Select(r => r.Name));
        _mScareForm.Children.Add(CutRow("Sala", Pick(roomNames, Math.Max(0, rooms.FindIndex(r => r.Id == s.Room) + 1), v => Set(x => x.Room = v == 0 ? 0 : rooms[v - 1].Id, "sala", rebuild: true))));
        _mScareForm.Children.Add(CutRow("Quando toca", Pick(ScareWhen, (int)s.Kind, v => Set(x => x.Kind = (ScareKind)v, "quando toca", rebuild: true))));
        if (s.Kind is ScareKind.Area or ScareKind.AoExaminar)
        {
            // a área de uma interação da sala (o baú, a cama...), com o alcance do braço em volta
            var its = InteractionsOf(s.Room);
            if (its.Count > 0)
            {
                var names = new List<string> { "(escolha para copiar a área)" };
                names.AddRange(its.Select(x => x.Name));
                var from = new ComboBox { ItemsSource = names, SelectedIndex = 0, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
                from.SelectionChanged += (_, _) =>
                {
                    if (from.SelectedIndex <= 0) return;
                    var (_, min, max) = its[from.SelectedIndex - 1];
                    float r = InteractReachMeters;
                    Set(x =>
                    {
                        x.Min = [min[0] - r, min[1], min[2] - r];
                        x.Max = [max[0] + r, max[1], max[2] + r];
                    }, "área da interação (com o alcance do braço)", rebuild: true);
                };
                _mScareForm.Children.Add(CutRow("Usar a área de", from));
            }
            var area = new WrapPanel();
            string[] axis = ["x", "y", "z"];
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                area.Children.Add(CutLabel("mín " + axis[k]));
                area.Children.Add(Dec(s.Min[k], -100, 100, 0.25, "0.00", v => Set(x => x.Min[kk] = (float)v, "área")));
            }
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                area.Children.Add(CutLabel("máx " + axis[k]));
                area.Children.Add(Dec(s.Max[k], -100, 100, 0.25, "0.00", v => Set(x => x.Max[kk] = (float)v, "área")));
            }
            _mScareForm.Children.Add(CutRow("Área (m, como no Viewport)", area));
        }
        else
        {
            string lbl = s.Kind == ScareKind.Aleatorio ? "Entre um e outro (s)" : "Espera depois de entrar (s)";
            var times = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            times.Children.Add(CutLabel("de"));
            times.Children.Add(Dec(s.MinSeconds, 0, 600, 1, "0", v => Set(x => x.MinSeconds = v, "tempo mínimo")));
            times.Children.Add(CutLabel("a"));
            times.Children.Add(Dec(s.MaxSeconds, 0, 600, 1, "0", v => Set(x => x.MaxSeconds = v, "tempo máximo")));
            _mScareForm.Children.Add(CutRow(lbl, times));
        }
        _mScareForm.Children.Add(CutRow("Chance (%, 0 = só pelo roteiro)", Dec(s.Chance, 0, 100, 5, "0", v => Set(x => x.Chance = (int)v, "chance"))));
        _mScareForm.Children.Add(CutRow("Uma vez só", Check("Toca no máximo uma vez por jogo", s.Once, v => Set(x => x.Once = v, "uma vez só"))));
        _mScareForm.Children.Add(CutRow("Relâmpago", Check("A tela pisca de branco junto", s.Flash, v => Set(x => x.Flash = v, "relâmpago"))));
        _mScareForm.Children.Add(CutRow("Volume (0 a 100)", Dec(s.Volume, 0, 100, 5, "0", v => Set(x => x.Volume = (int)v, "volume"))));
        _mScareForm.Children.Add(CutRow("Corte (s)", Dec(s.Clip, 0.2, 8, 0.1, "0.0", v => Set(x => x.Clip = v, "corte"))));
        int[] rates = [11025, 22050, 44100];
        _mScareForm.Children.Add(CutRow("Taxa na memória de som", Pick(rates.Select(r => r + " Hz").ToList(), Math.Max(0, Array.IndexOf(rates, s.Rate)), v => Set(x => x.Rate = rates[v], "taxa"))));
        _mScareForm.Children.Add(CutLabel(string.Create(CultureInfo.InvariantCulture, $"Arquivo: {s.Source} (~{s.Clip * s.Rate * 16 / 28 / 1024:0} KB na memória de som)"), "#6C7086"));
    }

    /// <summary>As interações (objetos examináveis) da sala: nome (a 1ª linha da mensagem) e a área em metros.</summary>
    private List<(string Name, float[] Min, float[] Max)> InteractionsOf(int room)
    {
        try
        {
            var r = WorldFromGraph().Rooms.FirstOrDefault(x => x.Id == room);
            return r == null ? [] : [.. r.Interactions.Select((it, k) => ($"{k + 1}: {(it.Lines.Count > 0 ? it.Lines[0] : "interação")}", it.Min, it.Max))];
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException)
        {
            return [];
        }
    }

    internal bool RemoveScare()
    {
        if (SelectedScare is not { } s) return false;
        int i = _mScareList!.SelectedIndex;
        return ChangeMusic(m => m.Scares.RemoveAt(i), $"susto {s.Id} tirado", rebuild: true);
    }

    // ---------------------------------------------------------------- converter

    internal async Task<bool> ConvertMusicAsync()
    {
        if (ProjectContext.ProjectDir is not { } dir) return false;
        MusicStatus("⏳ Convertendo as músicas para faixas do CD e os sustos para a memória de som...", "#F9E2AF");
        var (music, sounds) = await Task.Run(() => (MusicBuilder.Build(dir), GameSounds.Build(dir)));
        foreach (string l in music.Log.Concat(sounds.Log)) AppendLog("   " + l);
        var problems = music.Problems.Concat(sounds.Problems).ToList();
        foreach (string p in problems) AppendLog("✖ " + p);
        Dispatcher.UIThread.Post(() => MusicStatus(problems.Count == 0
            ? string.Create(CultureInfo.InvariantCulture, $"✔ {music.Tracks.Count} faixa(s) no CD ({music.Tracks.Sum(t => t.Sectors) * 2352L / 1024 / 1024} MB) e {sounds.Sounds} sons na memória de som ({sounds.SpuBytes / 1024} KB).")
            : "✖ " + string.Join(" ", problems), problems.Count == 0 ? "#A6E3A1" : "#F38BA8"));
        return problems.Count == 0;
    }
}
