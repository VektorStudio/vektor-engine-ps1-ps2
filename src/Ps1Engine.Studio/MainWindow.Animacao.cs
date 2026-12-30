using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — personagens e animação (capítulo 5 do Viewport 3D): personagens prontos, linha do tempo (clipe,
/// quadro, tocar, chaves) e gravação em characters/ (de onde o build gera src/characters_data.c para o jogo).
/// Atalhos do Blender (conferidos no keymap dele): I insere chave, Alt+I apaga, Espaço toca/para, ←/→ quadro a
/// quadro, Shift+←/→ início/fim.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _animTimer = new() { Interval = TimeSpan.FromMilliseconds(1000.0 / AnimationClip.Fps) };
    private readonly Stopwatch _animClock = new();
    private float _animFrame;
    private int _animClipIndex;
    private bool _animTimerHooked;
    private bool _syncingAnimUi;

    /// <summary>Personagem do objeto ativo (a raiz com os clipes), ou null.</summary>
    internal SceneObject? ActiveCharacter => Scene.Active is { } a ? CharacterRig.RootOf(Scene, a) : null;

    internal AnimationClip? ActiveClip =>
        ActiveCharacter?.Clips is { Count: > 0 } clips ? clips[Math.Clamp(_animClipIndex, 0, clips.Count - 1)] : null;

    internal int AnimFrame => (int)_animFrame;

    internal bool AnimPlaying => _animTimer.IsEnabled;

    private void InitAnimation()
    {
        if (_animTimerHooked) return;
        _animTimerHooked = true;
        _animTimer.Tick += (_, _) => AnimTick();
        if (Viewport3D != null) Viewport3D.AnimationKeyHandler = AnimationKey;
    }

    // ------------------------------------------------------------------ adicionar / abrir / salvar

    /// <summary>Adiciona um personagem pronto (raiz + peças + clipes) no alvo da vista.</summary>
    internal SceneObject AddCharacter(string preset)
    {
        InitAnimation();
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        at.Y = 0; // em pé no chão
        List<SceneObject> objs = Scene.AddGroup(CharacterPresets.Create(preset, at), $"Adicionar {preset}");
        _animClipIndex = 0;
        _animFrame = 0;
        int tris = objs.Sum(o => o.Mesh.Triangles.Count);
        UpdateStatus($"Personagem '{objs[0].Name}' adicionado: {objs.Count - 1} peças, {tris} triângulos, {objs[0].Clips!.Count} clipes. Linha do tempo embaixo do viewport.");
        RefreshTimeline();
        return objs[0];
    }

    /// <summary>Abre na cena um personagem gravado em characters/ (com ids novos, para poder abrir duas vezes).</summary>
    internal SceneObject? OpenCharacterFile(string path)
    {
        InitAnimation();
        try
        {
            var (root, objs) = CharacterBuilder.Load(path);
            List<SceneObject> parts = CharacterRig.Parts(objs, root);
            var map = parts.ToDictionary(o => o.Id, _ => Guid.NewGuid());
            var fresh = parts.Select(o => new SceneObject
            {
                Id = map[o.Id], Name = o.Name, Mesh = o.Mesh, Position = o.Position, RotationDegrees = o.RotationDegrees, Scale = o.Scale,
                ParentId = o.ParentId is { } p && map.TryGetValue(p, out Guid np) ? np : null, Hidden = o.Hidden, Kind = o.Kind, Clips = o.Clips,
            }).ToList();
            Scene.AddGroup(fresh, $"Abrir {root.Name}");
            _animClipIndex = 0;
            _animFrame = 0;
            AppendLog($"🧍 Personagem aberto: {path}");
            RefreshTimeline();
            return fresh[0];
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Não foi possível abrir o personagem '{Path.GetFileName(path)}': {ex.Message}");
            return null;
        }
    }

    /// <summary>Grava o personagem ativo em characters/ e gera src/characters_data.c. Devolve se deu certo.</summary>
    internal bool SaveActiveCharacter()
    {
        if (ActiveCharacter is not { } root)
        {
            UpdateStatus("Clique numa peça de um personagem primeiro.");
            return false;
        }
        try
        {
            string path = CharacterBuilder.Save(ProjectContext.ProjectDir, Scene.Objects, root);
            AppendLog($"💾 Personagem gravado: {path}");
            return BuildCharacters();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppendLog($"✖ Falha ao gravar o personagem: {ex.Message}");
            return false;
        }
    }

    private bool BuildCharacters()
    {
        CharacterBuildResult r = CharacterBuilder.Build(ProjectContext.ProjectDir);
        foreach (string l in r.Log) AppendLog("   " + l);
        foreach (string p in r.Problems) AppendLog("   ✖ " + p);
        UpdateStatus(r.Ok ? "✔ Personagens prontos para o jogo (src/characters_data.c)." : "✖ Personagens com problema (ver log).", r.Ok ? null : "#F38BA8");
        return r.Ok;
    }

    /// <summary>
    /// F5: personagens da cena que já têm arquivo em characters/ (pelo nome) são gravados de novo antes do build,
    /// para o jogo usar o que está na tela.
    /// </summary>
    private void SaveCharactersWithFiles()
    {
        foreach (SceneObject root in Scene.Objects.Where(o => o.Clips != null).ToList())
        {
            string path = CharacterBuilder.FileFor(ProjectContext.ProjectDir, root.Name);
            if (!File.Exists(path)) continue;
            try
            {
                CharacterBuilder.Save(ProjectContext.ProjectDir, Scene.Objects, root);
                AppendLog($"   Personagem '{root.Name}' regravado em characters/.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppendLog($"   ✖ Personagem '{root.Name}': {ex.Message}");
            }
        }
    }

    private void OnSaveCharacterClick(object? sender, RoutedEventArgs e) => SaveActiveCharacter();

    /// <summary>Converte o objeto ativo (e todos os seus filhos) em um personagem animável do zero, com clipe inicial "parado".</summary>
    internal bool ConvertActiveToCharacter()
    {
        if (Scene.Edit != null)
        {
            UpdateStatus("Saia do Modo Edição (Tab) antes de converter em personagem.", "#F38BA8");
            return false;
        }
        if (Scene.Active is not { } root || root.Kind == ObjectKind.Camera || CharacterRig.RootOf(Scene, root) != null)
        {
            UpdateStatus("Escolha um objeto (não câmera e ainda não personagem) para virar personagem.");
            return false;
        }
        InitAnimation();
        Scene.Checkpoint("Converter em personagem");
        var parts = new List<SceneObject> { root };
        for (int i = 0; i < parts.Count; i++)
        {
            Guid pid = parts[i].Id;
            foreach (SceneObject c in Scene.Objects.Where(o => o.ParentId == pid && !parts.Contains(o)))
                parts.Add(c);
        }
        var tracks = new Dictionary<string, IReadOnlyList<Keyframe>>(StringComparer.Ordinal);
        foreach (SceneObject p in parts)
        {
            p.Kind = ObjectKind.Entity;
            tracks[p.Name] = [new Keyframe(0, p.Position, p.RotationDegrees)];
        }
        root.Clips = [new AnimationClip("parado", 30, true, tracks)];
        root.Profile ??= new CharacterProfile();
        _animClipIndex = 0;
        _animFrame = 0;
        Scene.NotifyChanged();
        UpdateStatus($"✔ '{root.Name}' virou personagem ({parts.Count} peça(s)) com clipe 'parado'. Use a Linha do Tempo para animar!");
        return true;
    }

    private void OnConvertToCharacterClick(object? sender, RoutedEventArgs e) => ConvertActiveToCharacter();

    private void AddCharacterMenuItems(ContextMenu menu)
    {
        var conv = new MenuItem { Header = "🧍 Converter seleção em personagem (do zero)" };
        conv.Click += (_, _) => ConvertActiveToCharacter();
        menu.Items.Add(conv);
        var chars = new MenuItem { Header = "🧍 Personagem pronto" };
        foreach (string p in CharacterPresets.Names)
        {
            var item = new MenuItem { Header = p + (p == "Soldado" ? " (com arma)" : CharacterPresets.EnemyNames.Contains(p) ? " (inimigo)" : string.Empty) };
            item.Click += (_, _) => AddCharacter(p);
            chars.Items.Add(item);
        }
        menu.Items.Add(chars);
        string dir = Path.Combine(ProjectContext.ProjectDir, CharacterBuilder.Folder);
        var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*" + CharacterBuilder.Extension).OrderBy(f => f, StringComparer.Ordinal).ToList() : [];
        var open = new MenuItem { Header = "📂 Personagem do projeto (characters/)", IsEnabled = files.Count > 0 };
        foreach (string f in files)
        {
            var item = new MenuItem { Header = Path.GetFileName(f) };
            item.Click += (_, _) => OpenCharacterFile(f);
            open.Items.Add(item);
        }
        menu.Items.Add(open);
    }

    // ------------------------------------------------------------------ linha do tempo

    /// <summary>Mostra a linha do tempo quando o objeto ativo é de um personagem.</summary>
    private void RefreshTimeline()
    {
        InitAnimation();
        SceneObject? root = ActiveCharacter;
        if (VpTimeline != null) VpTimeline.IsVisible = root != null;
        RefreshPose();
        RefreshFolha();
        if (root?.Clips is not { } clips)
        {
            if (_animTimer.IsEnabled) _animTimer.Stop();
            return;
        }
        _syncingAnimUi = true;
        try
        {
            if (clips.Count == 0)
            {
                _animClipIndex = 0;
            }
            _animClipIndex = Math.Clamp(_animClipIndex, 0, Math.Max(0, clips.Count - 1));
            if (VpClipCombo != null)
            {
                var names = clips.Select(c => c.Name).ToList();
                if (VpClipCombo.ItemsSource is not List<string> old || !old.SequenceEqual(names)) VpClipCombo.ItemsSource = names;
                VpClipCombo.SelectedIndex = clips.Count == 0 ? -1 : _animClipIndex;
            }
            AnimationClip? clip = ActiveClip;
            int frames = clip?.FrameCount ?? 1;
            _animFrame = Math.Clamp(_animFrame, 0, frames - 1);
            if (VpFrameSlider != null)
            {
                VpFrameSlider.Maximum = Math.Max(0, frames - 1);
                VpFrameSlider.Value = (int)_animFrame;
            }
            if (VpClipFrames != null && !VpClipFrames.IsFocused) VpClipFrames.Text = frames.ToString(CultureInfo.InvariantCulture);
            if (VpClipName != null && !VpClipName.IsFocused) VpClipName.Text = clip?.Name ?? string.Empty;
            if (VpClipLoop != null) VpClipLoop.IsChecked = clip?.Loop ?? false;
            if (VpAnimInfo != null)
            {
                string keys = clip == null ? "—" : string.Join(" ", clip.KeyFrames);
                int parts = CharacterRig.Parts(Scene, root).Count(p => p != root && p.Mesh.Triangles.Count > 0);
                int tris = CharacterRig.Parts(Scene, root).Sum(p => p.Mesh.Triangles.Count);
                int poseKb = clips.Sum(c => c.FrameCount) * parts * 32 / 1024;
                string saved = File.Exists(CharacterBuilder.FileFor(ProjectContext.ProjectDir, root.Name)) ? "gravado em characters/" : "ainda não gravado no projeto";
                VpAnimInfo.Text = string.Create(CultureInfo.InvariantCulture,
                    $"'{root.Name}': quadro {(int)_animFrame} de {frames - 1} · chaves: {keys} · {tris} triângulos · poses no jogo ≈ {poseKb} KB · {saved}");
            }
            if (BtnAnimPlay != null) BtnAnimPlay.Content = _animTimer.IsEnabled ? "⏸ Parar (Espaço)" : "▶ Tocar (Espaço)";
        }
        finally
        {
            _syncingAnimUi = false;
        }
    }

    /// <summary>Vai para o quadro e põe o personagem na pose dele.</summary>
    internal void SetAnimFrame(float frame)
    {
        if (ActiveCharacter is not { } root || ActiveClip is not { } clip) return;
        _animFrame = clip.Loop ? ((frame % clip.FrameCount) + clip.FrameCount) % clip.FrameCount : Math.Clamp(frame, 0, clip.FrameCount - 1);
        CharacterRig.ApplyPose(Scene, root, clip, _animFrame);
        RefreshTimeline();
    }

    internal void SelectClip(int index)
    {
        if (ActiveCharacter?.Clips is not { } clips || index < 0 || index >= clips.Count) return;
        _animClipIndex = index;
        SetAnimFrame(0);
    }

    internal void ToggleAnimPlay()
    {
        if (_animTimer.IsEnabled)
        {
            _animTimer.Stop();
            UpdateStatus($"Parado no quadro {(int)_animFrame}.");
        }
        else if (ActiveClip != null)
        {
            _animClock.Restart();
            _animTimer.Start();
        }
        RefreshTimeline();
    }

    private void AnimTick()
    {
        if (ActiveClip is not { } clip || ActiveCharacter == null)
        {
            _animTimer.Stop();
            RefreshTimeline();
            return;
        }
        // pelo relógio, não pelo número de ticks: 30 quadros por segundo de verdade
        float advance = (float)_animClock.Elapsed.TotalSeconds * AnimationClip.Fps;
        _animClock.Restart();
        float next = _animFrame + advance;
        if (!clip.Loop && next >= clip.FrameCount - 1)
        {
            SetAnimFrame(clip.FrameCount - 1);
            _animTimer.Stop();
            RefreshTimeline();
            return;
        }
        SetAnimFrame(next);
    }

    /// <summary>Peças que recebem a chave: as peças escolhidas; se só a raiz está escolhida, todas.</summary>
    private List<SceneObject> KeyParts(SceneObject root)
    {
        var parts = CharacterRig.Parts(Scene, root).Where(p => p != root).ToList();
        var chosen = parts.Where(p => Scene.IsSelected(p.Id)).ToList();
        return chosen.Count > 0 ? chosen : parts;
    }

    /// <summary>I: chave de posição e rotação das peças escolhidas no quadro atual.</summary>
    internal bool InsertKey()
    {
        if (ActiveCharacter is not { Clips: { } clips } root || ActiveClip is not { } clip)
        {
            UpdateStatus("Inserir chave: clique numa peça de um personagem (crie um clipe se ele não tiver).");
            return false;
        }
        int f = (int)_animFrame;
        List<SceneObject> parts = KeyParts(root);
        AnimationClip changed = parts.Aggregate(clip, (c, p) => c.WithKey(p.Name, new Keyframe(f, p.Position, p.RotationDegrees)));
        Scene.SetClips(root.Id, [.. clips.Select(c => c == clip ? changed : c)], "Inserir chave");
        UpdateStatus($"◆ Chave no quadro {f}: {parts.Count} peça(s) ({string.Join(", ", parts.Take(4).Select(p => p.Name))}{(parts.Count > 4 ? "..." : "")}).");
        RefreshTimeline();
        return true;
    }

    /// <summary>Alt+I: tira a chave das peças escolhidas no quadro atual.</summary>
    internal bool DeleteKey()
    {
        if (ActiveCharacter is not { Clips: { } clips } root || ActiveClip is not { } clip) return false;
        int f = (int)_animFrame;
        AnimationClip changed = clip;
        int removed = 0;
        foreach (SceneObject p in KeyParts(root))
        {
            if (changed.WithoutKey(p.Name, f) is { } c)
            {
                changed = c;
                removed++;
            }
        }
        if (removed == 0)
        {
            UpdateStatus($"Nenhuma chave no quadro {f} nas peças escolhidas.");
            return false;
        }
        Scene.SetClips(root.Id, [.. clips.Select(c => c == clip ? changed : c)], "Apagar chave");
        UpdateStatus($"Chave apagada no quadro {f} ({removed} peça(s)).");
        RefreshTimeline();
        return true;
    }

    /// <summary>Clipe novo com a pose atual de todas as peças no quadro 0.</summary>
    internal AnimationClip? NewClip()
    {
        if (ActiveCharacter is not { } root) return null;
        var existing = root.Clips ?? [];
        string name = "clipe " + (existing.Count + 1).ToString(CultureInfo.InvariantCulture);
        while (existing.Any(c => c.Name == name)) name += "+";
        var clip = new AnimationClip(name, AnimationClip.Fps, true);
        foreach (SceneObject p in CharacterRig.Parts(Scene, root).Where(p => p != root))
        {
            clip = clip.WithKey(p.Name, new Keyframe(0, p.Position, p.RotationDegrees));
        }
        Scene.SetClips(root.Id, [.. existing, clip], "Novo clipe");
        _animClipIndex = existing.Count;
        _animFrame = 0;
        RefreshTimeline();
        return clip;
    }

    private void OnNewClipClick(object? sender, RoutedEventArgs e) => NewClip();

    /// <summary>
    /// "↻ Animações do modelo": acrescenta ao personagem ativo os clipes do personagem pronto de que ele veio e que ainda
    /// faltam (ex.: "pular"), com desfazer. Devolve os nomes acrescentados.
    /// </summary>
    internal List<string> UpdatePresetClips()
    {
        if (ActiveCharacter is not { } root)
        {
            UpdateStatus("Selecione um personagem para atualizar as animações.");
            return [];
        }
        if (CharacterPresets.PresetOf(Scene.Objects, root) is not { } preset)
        {
            UpdateStatus($"'{root.Name}' não veio de um personagem pronto (ou as peças mudaram): não há animações do modelo para acrescentar.", "#F9E2AF");
            return [];
        }
        var (clips, added) = CharacterPresets.WithMissingClips(Scene.Objects, root);
        if (added.Count == 0)
        {
            UpdateStatus($"'{root.Name}' já tem todas as animações do modelo '{preset}'.");
            return added;
        }
        Scene.SetClips(root.Id, clips, "Atualizar animações do modelo");
        RefreshTimeline();
        UpdateStatus($"✔ '{root.Name}' ganhou {added.Count} animação(ões) do modelo '{preset}': {string.Join(", ", added)}. Salve o personagem para ir ao jogo.");
        return added;
    }

    private void OnUpdatePresetClipsClick(object? sender, RoutedEventArgs e) => UpdatePresetClips();

    private void OnDeleteClipClick(object? sender, RoutedEventArgs e)
    {
        if (ActiveCharacter is not { Clips: { Count: > 0 } clips } root || ActiveClip is not { } clip) return;
        Scene.SetClips(root.Id, [.. clips.Where(c => c != clip)], "Apagar clipe");
        _animClipIndex = Math.Max(0, _animClipIndex - 1);
        RefreshTimeline();
    }

    /// <summary>Aplica nome, duração e laço digitados no clipe atual.</summary>
    internal bool ApplyClipFields()
    {
        if (_syncingAnimUi || ActiveCharacter is not { Clips: { } clips } root || ActiveClip is not { } clip) return false;
        string name = (VpClipName?.Text ?? clip.Name).Trim();
        if (!int.TryParse(VpClipFrames?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int frames) || frames < 1 || frames > AnimationClip.MaxFrames)
        {
            UpdateStatus($"✖ Duração: de 1 a {AnimationClip.MaxFrames} quadros (30 por segundo).", "#F38BA8");
            RefreshTimeline();
            return false;
        }
        if (name.Length == 0 || clips.Any(c => c != clip && c.Name == name))
        {
            UpdateStatus("✖ Nome do clipe vazio ou repetido.", "#F38BA8");
            RefreshTimeline();
            return false;
        }
        bool loop = VpClipLoop?.IsChecked == true;
        if (name == clip.Name && frames == clip.FrameCount && loop == clip.Loop) return false;
        AnimationClip changed = clip.With(name, frames, loop);
        Scene.SetClips(root.Id, [.. clips.Select(c => c == clip ? changed : c)], "Editar clipe");
        RefreshTimeline();
        return true;
    }

    private void OnClipFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyClipFields();
    }

    private void OnClipFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyClipFields();

    private void OnClipLoopClick(object? sender, RoutedEventArgs e) => ApplyClipFields();

    private void OnClipComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingAnimUi && VpClipCombo != null && VpClipCombo.SelectedIndex >= 0) SelectClip(VpClipCombo.SelectedIndex);
    }

    private void OnFrameSliderChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (!_syncingAnimUi && (int)e.NewValue != (int)_animFrame) SetAnimFrame((float)e.NewValue);
    }

    private void OnAnimPlayClick(object? sender, RoutedEventArgs e) => ToggleAnimPlay();

    private void OnAnimStartClick(object? sender, RoutedEventArgs e) => SetAnimFrame(0);

    private void OnAnimEndClick(object? sender, RoutedEventArgs e) => SetAnimFrame((ActiveClip?.FrameCount ?? 1) - 1);

    private void OnAnimPrevClick(object? sender, RoutedEventArgs e) => SetAnimFrame((int)_animFrame - 1);

    private void OnAnimNextClick(object? sender, RoutedEventArgs e) => SetAnimFrame((int)_animFrame + 1);

    private void OnInsertKeyClick(object? sender, RoutedEventArgs e) => InsertKey();

    private void OnDeleteKeyClick(object? sender, RoutedEventArgs e) => DeleteKey();

    /// <summary>Teclas de animação do Viewport (só quando o ativo é de um personagem).</summary>
    private bool AnimationKey(Key key, KeyModifiers mods)
    {
        if (ActiveCharacter == null) return false;
        bool shift = mods.HasFlag(KeyModifiers.Shift), alt = mods.HasFlag(KeyModifiers.Alt), ctrl = mods.HasFlag(KeyModifiers.Control);
        if (PoseKey(key, ctrl, shift, alt)) return true; // Ctrl+C, Ctrl+V, Ctrl+Shift+V: copiar e colar a pose
        if (ctrl) return false;
        switch (key)
        {
            case Key.I when alt: DeleteKey(); return true;
            case Key.I: InsertKey(); return true;
            case Key.Space: ToggleAnimPlay(); return true;
            case Key.Left when shift: SetAnimFrame(0); return true;
            case Key.Right when shift: SetAnimFrame((ActiveClip?.FrameCount ?? 1) - 1); return true;
            case Key.Left: SetAnimFrame((int)_animFrame - 1); return true;
            case Key.Right: SetAnimFrame((int)_animFrame + 1); return true;
            default: return false;
        }
    }
}
