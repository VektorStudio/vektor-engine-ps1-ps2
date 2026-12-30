using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — aba Sons: catálogo da biblioteca de sons local (Music 2000) separado por família, tipo, uso no jogo e
/// estilo sugerido; os espaços de som do jogo com o som de cada um (padrão ou escolhido), volume, taxa e duração;
/// ouvir o original e ouvir como no PS1 (o VAG convertido, decodificado de volta); salvar e converter.
/// A biblioteca e os sons convertidos ficam só neste computador (licença); o <c>sounds.json</c> com as escolhas é
/// do projeto.
/// </summary>
public partial class MainWindow
{
    private List<LibrarySample> _library = [];
    private List<LibrarySample> _libraryShown = [];
    private SoundsFile? _sounds;
    private string? _libraryRoot;
    private string? _samplerRoot;
    private bool _syncingSoundUi;
    private readonly Infra.ReprodutorAudio _soundPreviewAudio = new();

    private const string AllFilter = "(todas)";
    private const string SynthCategory = "Sintetizado (sem licença)";

    /// <summary>Pasta da biblioteca: a escolhida no Studio (config.ini) ou a encontrada na documentação do projeto.</summary>
    internal string? SoundLibraryRoot =>
        _engineConfig.SoundLibraryPath is { Length: > 0 } p && Directory.Exists(p) ? p : SoundLibrary.FindDefault(ProjectContext.ProjectDir);

    internal IReadOnlyList<LibrarySample> SoundLibraryItems => _library;

    internal IReadOnlyList<LibrarySample> SoundLibraryShown => _libraryShown;

    internal SoundsFile? GameSoundsFile => _sounds;

    /// <summary>Usa esta pasta como biblioteca de sons (guardada no config.ini deste computador).</summary>
    internal void UseSoundLibrary(string path)
    {
        _engineConfig.SoundLibraryPath = path;
        SaveEngineConfig();
        InitSoundsTab();
    }

    /// <summary>Carrega (ou recarrega) a biblioteca e as escolhas do projeto e preenche a aba.</summary>
    internal void InitSoundsTab()
    {
        _libraryRoot = SoundLibraryRoot;
        // os sons sintetizados pelo Studio (sem licença) vêm sempre primeiro, com ou sem a biblioteca
        _library = [.. SoundSynth.Presets.Select(p => new LibrarySample(SoundSynth.Prefix + p.Id, string.Empty, p.Name, SynthCategory, p.Description,
            SoundLibrary.UsageEffect, "Sintetizado", p.Seconds, 1, SoundSynth.Rate, 16, (long)(p.Seconds * SoundSynth.Rate) * 2)),
            .. (_libraryRoot != null ? SoundLibrary.Scan(_libraryRoot) : []),
            // samplers clássicos organizados em biblioteca/samplers (ps1cli samplers organizar)
            .. ((_samplerRoot = SamplerLibrary.FindDefault(ProjectContext.ProjectDir)) != null
                ? SamplerLibrary.Scan(_samplerRoot).Select(SamplerLibrary.ToLibrarySample) : []),
            // os efeitos gerados pela IA (Stable Audio Open), guardados no próprio projeto em sons_ia/
            .. IaEfeitosDaLista(ProjectContext.ProjectDir)];
        try
        {
            _sounds = SoundsFile.LoadOrDefaults(ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            AppendLog($"✖ sounds.json inválido ({ex.Message}); usando os sons padrão.");
            _sounds = SoundsFile.Defaults();
        }
        _syncingSoundUi = true;
        try
        {
            if (SndLibPath != null) SndLibPath.Text = _libraryRoot ?? string.Empty;
            void Fill(ComboBox? c, IEnumerable<string> values)
            {
                if (c == null) return;
                c.ItemsSource = new[] { AllFilter }.Concat(values.Distinct().OrderBy(v => v, StringComparer.Ordinal)).ToList();
                c.SelectedIndex = 0;
            }
            Fill(SndCategory, _library.Select(s => s.Category));
            Fill(SndUsage, _library.Select(s => s.Usage));
            Fill(SndStyle, _library.Select(s => s.Style));
            if (SndSlots != null) SndSlots.SelectedIndex = SndSlots.SelectedIndex < 0 ? 0 : SndSlots.SelectedIndex;
            if (SndSlotRate != null) SndSlotRate.ItemsSource ??= GameSounds.Rates.Select(r => r.ToString(CultureInfo.InvariantCulture) + " Hz").ToList();
        }
        finally
        {
            _syncingSoundUi = false;
        }
        if (SndLibInfo != null)
        {
            SndLibInfo.Text = _libraryRoot == null
                ? "Biblioteca de sons não encontrada. Escolha a pasta \"Sample library\" do Music 2000 (Procurar...). Sem ela, o jogo usa os sons já convertidos."
                : string.Create(CultureInfo.InvariantCulture,
                    $"{_library.Count} amostras · {_library.Select(s => s.Category).Distinct().Count()} famílias · {_library.Sum(s => s.Seconds) / 60:0} min de áudio. Gênero: o Music 2000 só marca gênero nos riffs (que não estão nesta cópia); o estilo aqui é sugerido pelo instrumento.")
                    + (_samplerRoot != null ? $" Samplers (biblioteca/samplers): {_library.Count(x => x.RelativePath.StartsWith(SamplerLibrary.Prefix, StringComparison.Ordinal))} amostras, estilo pela época do sampler." : string.Empty);
        }
        ApplySoundFilter();
        RefreshSlots();
    }

    /// <summary>Aplica os filtros e a busca na lista da biblioteca.</summary>
    internal void ApplySoundFilter()
    {
        string F(ComboBox? c) => c?.SelectedItem as string ?? AllFilter;
        string cat = F(SndCategory), usage = F(SndUsage), style = F(SndStyle);
        string q = (SndSearch?.Text ?? string.Empty).Trim();
        _libraryShown = [.. _library.Where(s =>
            (cat == AllFilter || s.Category == cat) && (usage == AllFilter || s.Usage == usage) && (style == AllFilter || s.Style == style) &&
            (q.Length == 0 || s.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Subcategory.Contains(q, StringComparison.OrdinalIgnoreCase)))];
        if (SndList != null)
        {
            SndList.ItemsSource = _libraryShown.Select(s => string.Create(CultureInfo.InvariantCulture,
                $"{s.Name}  ·  {s.Category} / {s.Subcategory}  ·  {s.Seconds:0.00} s  ·  {s.Usage}  ·  {s.Style}")).ToList();
        }
        if (SndCount != null) SndCount.Text = $"{_libraryShown.Count} de {_library.Count} amostras";
    }

    private void OnSoundFilterChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingSoundUi) ApplySoundFilter();
    }

    private void OnSoundSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_syncingSoundUi) ApplySoundFilter();
    }

    private LibrarySample? SelectedLibrarySample =>
        SndList?.SelectedIndex is int i and >= 0 && i < _libraryShown.Count ? _libraryShown[i] : null;

    private SoundSlot? SelectedSlot =>
        SndSlots?.SelectedIndex is int i and >= 0 && i < GameSounds.Slots.Length ? GameSounds.Slots[i] : null;

    /// <summary>Lista dos espaços de som e campos do escolhido.</summary>
    private void RefreshSlots()
    {
        if (_sounds == null) return;
        _syncingSoundUi = true;
        try
        {
            int keep = SndSlots?.SelectedIndex ?? 0;
            if (SndSlots != null)
            {
                SndSlots.ItemsSource = GameSounds.Slots.Select(s =>
                {
                    SoundChoice c = _sounds.Slots[s.Id];
                    string what = c.Sample.Length == 0 ? "(sem som)" : c.Sample + (c.Sample == s.DefaultSample ? "  [padrão]" : string.Empty);
                    return string.Create(CultureInfo.InvariantCulture, $"{s.Name}: {what}  ·  {c.Volume}%  ·  {c.Rate} Hz  ·  até {c.MaxSeconds:0.##} s");
                }).ToList();
                SndSlots.SelectedIndex = Math.Clamp(keep < 0 ? 0 : keep, 0, GameSounds.Slots.Length - 1);
            }
            if (SelectedSlot is { } slot)
            {
                SoundChoice c = _sounds.Slots[slot.Id];
                if (SndSlotInfo != null) SndSlotInfo.Text = $"Toca quando: {slot.When}. No jogo: \\ASSETS\\AUDIO\\M_{slot.Id}.VAG";
                if (SndSlotVolume != null && !SndSlotVolume.IsFocused) SndSlotVolume.Text = c.Volume.ToString(CultureInfo.InvariantCulture);
                if (SndSlotSeconds != null && !SndSlotSeconds.IsFocused) SndSlotSeconds.Text = c.MaxSeconds.ToString("0.##", CultureInfo.InvariantCulture);
                if (SndSlotRate != null) SndSlotRate.SelectedIndex = Array.IndexOf(GameSounds.Rates, c.Rate);
                if (SndSlotPitch != null && !SndSlotPitch.IsFocused) SndSlotPitch.Text = c.Pitch.ToString(CultureInfo.InvariantCulture);
                if (SndSlotVariation != null && !SndSlotVariation.IsFocused) SndSlotVariation.Text = c.Variation.ToString(CultureInfo.InvariantCulture);
                if (SndSlotAbafar != null) SndSlotAbafar.IsChecked = c.Abafar;
            }
            if (SndBudget != null)
            {
                int bytes = GameSounds.Slots.Sum(s =>
                {
                    SoundChoice c = _sounds.Slots[s.Id];
                    LibrarySample? src = _library.FirstOrDefault(l => l.RelativePath == c.Sample);
                    if (c.Sample.Length == 0 || src == null) return 0;
                    double seconds = Math.Min(src.Seconds, c.MaxSeconds);
                    return GameSounds.SpuSize((int)Math.Ceiling(seconds * c.Rate / 28.0) * 16 + 16) * (c.Abafar ? 2 : 1); // a cópia abafada (DT-181)
                });
                SndBudget.Text = string.Create(CultureInfo.InvariantCulture,
                    $"Memória de som do PS1 usada pelos efeitos: ~{bytes / 1024.0:0.0} KB de {(GameSounds.TetoDoProjeto(ProjectContext.ProjectDir) - GameSounds.SpuStart) / 1024} KB.");
            }
        }
        finally
        {
            _syncingSoundUi = false;
        }
    }

    private void OnSoundSlotChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingSoundUi) RefreshSlots();
    }

    /// <summary>Põe a amostra escolhida na lista no espaço de som escolhido.</summary>
    internal bool UseSelectedSampleForSlot()
    {
        if (_sounds == null || SelectedSlot is not { } slot || SelectedLibrarySample is not { } s)
        {
            UpdateStatus("Escolha um espaço de som (à direita) e uma amostra da biblioteca (à esquerda).");
            return false;
        }
        _sounds.Slots[slot.Id].Sample = s.RelativePath;
        RefreshSlots();
        UpdateStatus($"'{slot.Name}' agora usa {s.RelativePath}. Clique em Salvar e converter para o jogo usar.");
        return true;
    }

    private void OnUseSampleClick(object? sender, RoutedEventArgs e) => UseSelectedSampleForSlot();

    private void OnSlotNoSoundClick(object? sender, RoutedEventArgs e)
    {
        if (_sounds == null || SelectedSlot is not { } slot) return;
        _sounds.Slots[slot.Id].Sample = string.Empty;
        RefreshSlots();
    }

    private void OnSlotDefaultClick(object? sender, RoutedEventArgs e)
    {
        if (_sounds == null || SelectedSlot is not { } slot) return;
        SoundChoice d = SoundsFile.Defaults().Slots[slot.Id];
        _sounds.Slots[slot.Id] = d;
        RefreshSlots();
    }

    /// <summary>Aplica volume, taxa e duração digitados no espaço escolhido.</summary>
    internal bool ApplySlotFields()
    {
        if (_syncingSoundUi || _sounds == null || SelectedSlot is not { } slot) return false;
        if (!int.TryParse(SndSlotVolume?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int vol) || vol is < 0 or > 100 ||
            !float.TryParse((SndSlotSeconds?.Text ?? string.Empty).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float sec) ||
            sec <= 0 || sec > 8 || SndSlotRate?.SelectedIndex is not (>= 0 and < 3) ||
            !int.TryParse(string.IsNullOrWhiteSpace(SndSlotPitch?.Text) ? "0" : SndSlotPitch!.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pitch) || pitch is < -12 or > 12 ||
            !int.TryParse(string.IsNullOrWhiteSpace(SndSlotVariation?.Text) ? "0" : SndSlotVariation!.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int variation) || variation is < 0 or > 300)
        {
            UpdateStatus("✖ Som: volume de 0 a 100, duração até 8 s, tom de −12 a +12 semitons, variação de 0 a 300.", "#F38BA8");
            RefreshSlots();
            return false;
        }
        SoundChoice c = _sounds.Slots[slot.Id];
        c.Volume = vol;
        c.MaxSeconds = sec;
        c.Rate = GameSounds.Rates[SndSlotRate!.SelectedIndex];
        c.Pitch = pitch;
        c.Variation = variation;
        RefreshSlots();
        return true;
    }

    private void OnSlotFieldKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key != Avalonia.Input.Key.Enter) return;
        e.Handled = true;
        ApplySlotFields();
    }

    private void OnSlotFieldLostFocus(object? sender, RoutedEventArgs e) => ApplySlotFields();

    /// <summary>Liga ou desliga a cópia abafada do espaço escolhido (DT-181).</summary>
    internal bool SetSlotAbafar(bool on)
    {
        if (_syncingSoundUi || _sounds == null || SelectedSlot is not { } slot) return false;
        _sounds.Slots[slot.Id].Abafar = on;
        RefreshSlots();
        return true;
    }

    private void OnSlotAbafarChanged(object? sender, RoutedEventArgs e) => SetSlotAbafar(SndSlotAbafar?.IsChecked == true);

    private void OnSlotRateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingSoundUi) ApplySlotFields();
    }

    /// <summary>Grava o sounds.json e converte os sons para o jogo. Devolve se deu certo.</summary>
    internal bool SaveAndBuildSounds()
    {
        if (_sounds == null) InitSoundsTab();
        try
        {
            _sounds!.Save(ProjectContext.ProjectDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao gravar sounds.json: {ex.Message}");
            return false;
        }
        return BuildGameSounds();
    }

    /// <summary>F5 e "Salvar e converter": GameSounds.Build com a biblioteca deste computador.</summary>
    private bool BuildGameSounds()
    {
        SoundBuildResult r = GameSounds.Build(ProjectContext.ProjectDir, SoundLibraryRoot);
        foreach (string l in r.Log) AppendLog("   " + l);
        foreach (string p in r.Problems) AppendLog("   ✖ " + p);
        if (SndBudget != null && r.Ok)
        {
            SndBudget.Text = string.Create(CultureInfo.InvariantCulture,
                $"✔ {r.Sounds} de {GameSounds.Slots.Length} sons prontos para o jogo · {r.SpuBytes / 1024.0:0.0} KB de {(GameSounds.TetoDoProjeto(ProjectContext.ProjectDir) - GameSounds.SpuStart) / 1024} KB da memória de som.");
        }
        UpdateStatus(r.Ok ? $"✔ Sons do jogo: {r.Sounds} prontos." : "✖ Sons com problema (ver log).", r.Ok ? null : "#F38BA8");
        return r.Ok;
    }

    private void OnSaveSoundsClick(object? sender, RoutedEventArgs e) => SaveAndBuildSounds();

    // ------------------------------------------------------------------ ouvir

    private void PlayWav(byte[] wav, string what)
    {
        if (_soundPreviewAudio.Tocar(wav, out string? erroAudio))
        {
            UpdateStatus("▶ " + what);
        }
        else
        {
            AppendLog($"✖ Não foi possível tocar: {erroAudio}");
            UpdateStatus("✖ " + (erroAudio ?? "Não foi possível tocar."));
        }
    }

    /// <summary>WAV PCM 16 bits mono na memória (para ouvir).</summary>
    internal static byte[] MakeWav(short[] pcm, int rate)
    {
        var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            w.Write("RIFF"u8);
            w.Write(36 + pcm.Length * 2);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(pcm.Length * 2);
            foreach (short s in pcm) w.Write(s);
        }
        return ms.ToArray();
    }

    /// <summary>Os efeitos da IA do projeto como amostras da lista (a família "IA").</summary>
    private static IEnumerable<LibrarySample> IaEfeitosDaLista(string projectDir)
    {
        foreach (string amostra in Core.Producao.IaEfeitos.Listar(projectDir))
        {
            string wav = Core.Producao.IaEfeitos.Resolver(amostra, projectDir)!;
            double seg = 0;
            int taxa = 44100;
            try
            {
                var (pcm, r) = WavReader.Read(wav);
                taxa = (int)r;
                seg = pcm.Length / (double)Math.Max(1u, r);
            }
            catch (IOException)
            {
                // o WAV ilegível aparece com 0 s; o build avisa
            }
            catch (InvalidDataException)
            {
                // o WAV estragado aparece com 0 s; o build avisa
            }
            // a pasta guarda os efeitos da IA e os sons do 🎙 editor de som (22/10)
            yield return new LibrarySample(amostra, Core.Producao.IaEfeitos.PastaPs1, Path.GetFileNameWithoutExtension(wav), "Sons do projeto (IA e editor de som)",
                "feito no projeto", SoundLibrary.UsageEffect, "Projeto", seg, 1, taxa, 16, new FileInfo(wav).Length);
        }
    }

    /// <summary>Sorteia uma semente nova para gerar variações de um efeito sonoro na IA.</summary>
    private void OnSndIaSeedRandomClick(object? sender, RoutedEventArgs e)
    {
        if (SndIaSemente == null) return;
        SndIaSemente.Text = Random.Shared.Next(1, 999999).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Abre a amostra selecionada (ou do espaço escolhido) diretamente no Editor de Som.</summary>
    private void OnEditSelectedSoundClick(object? sender, RoutedEventArgs e)
    {
        string? rel = SelectedLibrarySample?.RelativePath ?? (SelectedSlot is { } s && _sounds != null ? _sounds.Slots[s.Id].Sample : null);
        Views.EditorSomWindow win = AbrirEditorSom();
        if (win.DataContext is ViewModels.EditorSomViewModel vm && rel is { Length: > 0 })
        {
            if (SamplePath(rel) is { } path && File.Exists(path))
            {
                vm.Abrir(path);
                vm.Nome = Path.GetFileNameWithoutExtension(path);
            }
            else if (SoundSynth.Find(rel) is { } preset && !string.IsNullOrEmpty(ProjectContext.ProjectDir))
            {
                string dir = Path.Combine(ProjectContext.ProjectDir, Core.Producao.IaEfeitos.PastaPs1);
                Directory.CreateDirectory(dir);
                string wav = Path.Combine(dir, preset.Id + ".wav");
                File.WriteAllBytes(wav, MakeWav(SoundSynth.Generate(preset.Id), SoundSynth.Rate));
                vm.Ler();
                vm.Abrir(wav);
                vm.Nome = preset.Id;
            }
        }
        win.Show(this);
    }

    /// <summary>Gera um efeito pela IA (Stable Audio Open) e põe na lista como ia:nome.wav.</summary>
    private async void OnGerarEfeitoIaClick(object? sender, RoutedEventArgs e)
    {
        string dir = ProjectContext.ProjectDir;
        if (string.IsNullOrEmpty(dir) || SndIaNome == null || SndIaDescricao == null || SndIaInfo == null || SndIaGerar == null) return;
        Core.Producao.IaFerramentas iaTools = IaTools();
        Core.Producao.IaModuloDisponibilidade mod = Core.Producao.IaModulosStatus.Obter(iaTools, Core.Producao.IaModuloRecurso.EfeitosStableAudio);
        if (!mod.Pronto)
        {
            string aviso = $"Falta instalar o módulo de efeitos IA: {string.Join("; ", mod.Faltando)}. Abra Ferramentas → Módulos e modelos de IA...";
            SndIaInfo.Text = "✖ " + aviso;
            UpdateStatus(aviso, "#F9E2AF");
            return;
        }
        if (!double.TryParse((SndIaSegundos?.Text ?? "2").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double seg)) seg = 2;
        if (!int.TryParse(SndIaSemente?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int semente)) semente = 1;
        if (!int.TryParse(SndIaPassos?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int passos)) passos = 100;
        passos = Math.Clamp(passos, 10, 200);
        string nome = (SndIaNome.Text ?? "").Trim().ToLowerInvariant();
        SndIaGerar.IsEnabled = false;
        SndIaInfo.Text = "gerando efeito pela IA...";
        try
        {
            var gerador = new Core.Producao.IaEfeitos(iaTools, IaExecutor);
            Core.Producao.EfeitoGerado r = await gerador.GerarAsync(dir, nome, new Core.Producao.PedidoEfeito(SndIaDescricao.Text ?? "", seg, semente, passos));
            SndIaInfo.Text = r.Mensagem;
            AppendLog((r.Ok ? "" : "✖ ") + "Efeito por IA: " + r.Mensagem);
            if (r.Ok) InitSoundsTab();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            SndIaInfo.Text = "✖ " + ex.Message;
        }
        finally
        {
            SndIaGerar.IsEnabled = true;
        }
    }

    private string? SamplePath(string relative) =>
        Core.Producao.IaEfeitos.Resolver(relative, ProjectContext.ProjectDir) is { } ia ? ia
        : relative.StartsWith(SamplerLibrary.Prefix, StringComparison.Ordinal) ? SamplerLibrary.Resolve(relative, _samplerRoot)
        : _libraryRoot == null ? null : Path.Combine(_libraryRoot, relative.Replace('/', Path.DirectorySeparatorChar));

    private void OnPlayOriginalClick(object? sender, RoutedEventArgs e)
    {
        string? rel = SelectedLibrarySample?.RelativePath ?? (SelectedSlot is { } s && _sounds != null ? _sounds.Slots[s.Id].Sample : null);
        if (rel is { Length: > 0 } && SoundSynth.Find(rel) is { } preset)
        {
            PlayWav(MakeWav(SoundSynth.Generate(preset.Id), SoundSynth.Rate), $"sintetizado: {preset.Name}");
            return;
        }
        if (rel is not { Length: > 0 } || SamplePath(rel) is not { } path || !File.Exists(path)) return;
        PlayWav(File.ReadAllBytes(path), $"original: {rel}");
    }

    /// <summary>
    /// Ouvir como no PS1: o som do espaço escolhido passa pela mesma conversão do jogo (corte, taxa, VAG) e o VAG é
    /// decodificado de volta (a mesma conta da SPU).
    /// </summary>
    internal byte[]? Ps1PreviewWav()
    {
        if (_sounds == null || SelectedSlot is not { } slot) return null;
        SoundChoice c = _sounds.Slots[slot.Id];
        string? rel = SelectedLibrarySample?.RelativePath ?? c.Sample;
        short[] pcm;
        uint rate;
        if (rel is { Length: > 0 } && SoundSynth.Find(rel) is { } preset)
        {
            (pcm, rate) = (SoundSynth.Generate(preset.Id), (uint)SoundSynth.Rate);
        }
        else
        {
            if (rel is not { Length: > 0 } || SamplePath(rel) is not { } path || !File.Exists(path)) return null;
            (pcm, rate) = WavReader.Read(path);
        }
        byte[] vag = VagAdpcmEncoder.Encode(GameSounds.Prepare(pcm, rate, c), (uint)c.Rate, "PREVIA");
        var (back, backRate) = VagDecoder.Decode(vag);
        return MakeWav(back, (int)backRate);
    }

    private void OnPlayPs1Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Ps1PreviewWav() is { } wav) PlayWav(wav, "como no PS1 (" + (SelectedSlot?.Name ?? "") + ")");
        }
        catch (InvalidDataException ex)
        {
            AppendLog($"✖ Prévia: {ex.Message}");
        }
    }

    private async void OnBrowseSoundLibraryClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var dirs = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Pasta da biblioteca de sons (Sample library)", AllowMultiple = false });
            if (dirs.Count == 0 || dirs[0].TryGetLocalPath() is not { } p) return;
            UseSoundLibrary(p);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao escolher a pasta: {ex.Message}");
        }
    }
}
