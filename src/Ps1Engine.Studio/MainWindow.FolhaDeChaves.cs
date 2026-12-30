using System.Numerics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — a folha de chaves da linha do tempo (item 6 das ferramentas estilo Blender, 04/11/2026; a conta em
/// <see cref="ClipEditing"/>): mover, apagar, copiar e colar várias chaves, a suavização de cada trecho (linear, suave,
/// entrada, saída, constante), o ciclo espelhado do andar e o fantasma (a pose da chave de antes e da de depois em
/// arame, o "onion skin").
/// </summary>
public partial class MainWindow
{
    /// <summary>Os nomes da suavização, na ordem do <see cref="KeyEase"/>.</summary>
    internal static readonly string[] NomesSuavizacao = ["Linear", "Suave", "Entrada", "Saída", "Constante"];

    private List<CopiedKey>? _chavesCopiadas;
    private bool _folhaLigada;
    private bool _fantasma;
    private bool _syncingEase;

    /// <summary>As chaves copiadas pela folha (null = nada).</summary>
    internal IReadOnlyList<CopiedKey>? ChavesCopiadas => _chavesCopiadas;

    internal bool FantasmaLigado => _fantasma;

    private void InitFolha()
    {
        if (_folhaLigada || VpDopeSheet == null) return;
        _folhaLigada = true;
        VpDopeSheet.FrameRequested += f => SetAnimFrame(f);
        VpDopeSheet.MoveRequested += d => MoverChaves(d);
        VpDopeSheet.DeleteRequested += () => ApagarChaves();
        VpDopeSheet.CopyRequested += () => CopiarChaves();
        VpDopeSheet.PasteRequested += () => ColarChaves();
        VpDopeSheet.SelectionChanged += RefreshEase;
        if (VpEaseCombo != null) VpEaseCombo.ItemsSource = NomesSuavizacao;
    }

    /// <summary>Atualiza a folha e o fantasma (chamado pela linha do tempo).</summary>
    private void RefreshFolha()
    {
        InitFolha();
        if (VpDopeSheet == null) return;
        SceneObject? root = ActiveCharacter;
        List<string> linhas = root == null ? [] : [.. CharacterRig.Parts(Scene, root).Where(p => p != root).Select(p => p.Name).Distinct()];
        VpDopeSheet.Show(root == null ? null : ActiveClip, linhas, (int)_animFrame);
        RefreshEase();
        AtualizarFantasma();
    }

    private void RefreshEase()
    {
        if (VpEaseCombo == null || VpDopeSheet == null) return;
        _syncingEase = true;
        try
        {
            AnimationClip? clip = ActiveClip;
            var eases = clip == null ? [] : VpDopeSheet.Selected
                .Select(r => clip.Tracks.TryGetValue(r.Part, out var k) ? k.FirstOrDefault(x => x.Frame == r.Frame)?.Ease : null)
                .Where(e => e != null).Select(e => e!.Value).Distinct().ToList();
            VpEaseCombo.SelectedIndex = eases.Count == 1 ? (int)eases[0] : -1;
            VpEaseCombo.IsEnabled = VpDopeSheet.Selected.Count > 0;
        }
        finally
        {
            _syncingEase = false;
        }
    }

    /// <summary>Troca o clipe ativo por outro (com desfazer) e mantém a pose do quadro.</summary>
    private bool TrocarClipe(AnimationClip novo, string acao)
    {
        if (ActiveCharacter is not { Clips: { } clips } root || ActiveClip is not { } clip || ReferenceEquals(novo, clip)) return false;
        Scene.SetClips(root.Id, [.. clips.Select(c => c == clip ? novo : c)], acao);
        CharacterRig.ApplyPose(Scene, root, novo, _animFrame);
        RefreshTimeline();
        return true;
    }

    /// <summary>Move as chaves escolhidas na folha. Devolve quantas.</summary>
    internal int MoverChaves(int delta)
    {
        if (VpDopeSheet == null || ActiveClip is not { } clip || VpDopeSheet.Selected.Count == 0) return 0;
        var (novo, movidas) = ClipEditing.Move(clip, VpDopeSheet.Selected, delta);
        if (!TrocarClipe(novo, "Mover chaves")) return 0;
        VpDopeSheet.Select(movidas);
        UpdateStatus($"Chaves movidas {delta:+0;-0} quadro(s): {movidas.Count}.");
        return movidas.Count;
    }

    /// <summary>Apaga as chaves escolhidas. Devolve quantas.</summary>
    internal int ApagarChaves()
    {
        if (VpDopeSheet == null || ActiveClip is not { } clip) return 0;
        int n = ClipEditing.Existing(clip, VpDopeSheet.Selected).Count;
        if (n == 0)
        {
            UpdateStatus("Escolha as chaves na folha (clique; Shift soma; A todas).");
            return 0;
        }
        TrocarClipe(ClipEditing.Delete(clip, VpDopeSheet.Selected), "Apagar chaves");
        VpDopeSheet.Select([]);
        UpdateStatus($"{n} chave(s) apagada(s).");
        return n;
    }

    /// <summary>Copia as chaves escolhidas. Devolve quantas.</summary>
    internal int CopiarChaves()
    {
        if (VpDopeSheet == null || ActiveClip is not { } clip) return 0;
        _chavesCopiadas = ClipEditing.Copy(clip, VpDopeSheet.Selected);
        UpdateStatus(_chavesCopiadas.Count == 0 ? "Nenhuma chave escolhida para copiar." : $"📋 {_chavesCopiadas.Count} chave(s) copiada(s). Ctrl+V cola no quadro atual.");
        return _chavesCopiadas.Count;
    }

    /// <summary>Cola as chaves copiadas a partir do quadro atual (neste clipe ou em outro). Devolve quantas.</summary>
    internal int ColarChaves()
    {
        if (VpDopeSheet == null || ActiveClip is not { } clip || _chavesCopiadas is not { Count: > 0 } copia) return 0;
        var (novo, coladas) = ClipEditing.Paste(clip, copia, (int)_animFrame);
        if (coladas.Count == 0)
        {
            UpdateStatus("As chaves passariam do fim do clipe.");
            return 0;
        }
        TrocarClipe(novo, "Colar chaves");
        VpDopeSheet.Select(coladas);
        UpdateStatus($"📋 {coladas.Count} chave(s) colada(s) a partir do quadro {(int)_animFrame}.");
        return coladas.Count;
    }

    /// <summary>A suavização das chaves escolhidas (do trecho que começa nelas). Devolve quantas mudaram.</summary>
    internal int Suavizar(KeyEase ease)
    {
        if (VpDopeSheet == null || ActiveClip is not { } clip) return 0;
        List<KeyRef> sel = ClipEditing.Existing(clip, VpDopeSheet.Selected);
        if (sel.Count == 0) return 0;
        TrocarClipe(ClipEditing.SetEase(clip, sel, ease), "Suavização");
        VpDopeSheet.Select(sel);
        UpdateStatus($"Suavização '{NomesSuavizacao[(int)ease]}' em {sel.Count} chave(s): vale do quadro delas até a próxima chave.");
        return sel.Count;
    }

    private void OnEaseChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingEase || VpEaseCombo == null || VpEaseCombo.SelectedIndex < 0) return;
        Suavizar((KeyEase)VpEaseCombo.SelectedIndex);
    }

    /// <summary>O ciclo espelhado: a primeira metade do clipe vira a segunda com o lado trocado. Devolve se mudou.</summary>
    internal bool CicloEspelhado()
    {
        if (ActiveClip is not { } clip) return false;
        if (clip.FrameCount % 2 != 0)
        {
            UpdateStatus($"✖ O ciclo espelhado precisa de duração par (o clipe tem {clip.FrameCount} quadros).", "#F38BA8");
            return false;
        }
        bool ok = TrocarClipe(ClipEditing.MirrorCycle(clip), "Ciclo espelhado");
        UpdateStatus($"🪞 Ciclo espelhado: as chaves de 0 a {clip.FrameCount / 2 - 1} foram para {clip.FrameCount / 2} a {clip.FrameCount - 1} com o lado trocado; o clipe ficou em laço.");
        return ok;
    }

    private void OnCicloEspelhadoClick(object? sender, RoutedEventArgs e) => CicloEspelhado();

    private void OnFolhaTodasClick(object? sender, RoutedEventArgs e)
    {
        if (ActiveClip is { } c) VpDopeSheet?.Select(ClipEditing.All(c));
    }

    private void OnFolhaApagarClick(object? sender, RoutedEventArgs e) => ApagarChaves();

    private void OnFolhaCopiarClick(object? sender, RoutedEventArgs e) => CopiarChaves();

    private void OnFolhaColarClick(object? sender, RoutedEventArgs e) => ColarChaves();

    /// <summary>A folha está à mostra (desligada de começo, para não tirar o espaço do Viewport).</summary>
    internal bool FolhaVisivel => VpFolhaScroll?.IsVisible == true;

    /// <summary>Mostra ou esconde a folha de chaves.</summary>
    internal void AlternarFolha()
    {
        if (VpFolhaScroll == null) return;
        VpFolhaScroll.IsVisible = !VpFolhaScroll.IsVisible;
        if (BtnFolha != null)
        {
            BtnFolha.Background = VpFolhaScroll.IsVisible ? MarkOnBack : MarkOffBack;
            BtnFolha.Foreground = VpFolhaScroll.IsVisible ? MarkOnFore : MarkOffFore;
        }
        RefreshFolha();
    }

    private void OnFolhaClick(object? sender, RoutedEventArgs e) => AlternarFolha();

    /// <summary>Liga ou desliga o fantasma (a pose da chave de antes, em vermelho, e da de depois, em verde, em arame).</summary>
    internal void AlternarFantasma()
    {
        _fantasma = !_fantasma;
        if (BtnFantasma != null)
        {
            BtnFantasma.Background = _fantasma ? MarkOnBack : MarkOffBack;
            BtnFantasma.Foreground = _fantasma ? MarkOnFore : MarkOffFore;
        }
        AtualizarFantasma();
        UpdateStatus(_fantasma ? "👻 Fantasma: a pose da chave de antes (vermelho) e da de depois (verde)." : "Fantasma desligado.");
    }

    private void OnFantasmaClick(object? sender, RoutedEventArgs e) => AlternarFantasma();

    /// <summary>Os quadros das chaves de antes e de depois do quadro atual (no laço, dá a volta). Null onde não há.</summary>
    internal static (int? Antes, int? Depois) ChavesVizinhas(AnimationClip clip, int frame)
    {
        IReadOnlyList<int> k = clip.KeyFrames;
        if (k.Count == 0) return (null, null);
        int? antes = k.Where(f => f < frame).Cast<int?>().LastOrDefault(), depois = k.Where(f => f > frame).Cast<int?>().FirstOrDefault();
        if (clip.Loop)
        {
            antes ??= k[^1] != frame ? k[^1] : null;
            depois ??= k[0] != frame ? k[0] : null;
        }
        return (antes, depois);
    }

    /// <summary>Monta as linhas do fantasma no Viewport (vazio quando desligado ou sem personagem).</summary>
    private void AtualizarFantasma()
    {
        if (Viewport3D == null) return;
        int antes = Viewport3D.Fantasmas.Count;
        Viewport3D.Fantasmas.Clear();
        if (_fantasma && ActiveCharacter is { } root && ActiveClip is { } clip)
        {
            Matrix4x4 mundo = Scene.WorldMatrix(root);
            var (a, d) = ChavesVizinhas(clip, (int)_animFrame);
            if (a is { } fa) Arame(root, clip, fa, mundo, Color.FromArgb(150, 243, 139, 168));
            if (d is { } fd) Arame(root, clip, fd, mundo, Color.FromArgb(150, 166, 227, 161));
        }
        if (antes != 0 || Viewport3D.Fantasmas.Count != 0) Viewport3D.InvalidateVisual();
    }

    private void Arame(SceneObject root, AnimationClip clip, int frame, Matrix4x4 mundo, Color cor)
    {
        foreach (var (part, model) in CharacterRig.ModelSpace(Scene.Objects, root, clip, frame))
        {
            Matrix4x4 m = model * mundo;
            IReadOnlyList<Vector3> pos = part.Mesh.Positions;
            var feitas = new HashSet<(int, int)>();
            foreach (MeshTriangle t in part.Mesh.Triangles)
            {
                foreach (var (i, j) in new[] { (t.I0, t.I1), (t.I1, t.I2), (t.I2, t.I0) })
                {
                    if (!feitas.Add((Math.Min(i, j), Math.Max(i, j)))) continue;
                    Viewport3D!.Fantasmas.Add((Vector3.Transform(pos[i], m), Vector3.Transform(pos[j], m), cor));
                }
            }
        }
    }
}
