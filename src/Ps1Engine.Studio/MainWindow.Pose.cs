using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — as ferramentas de pose da linha do tempo (item 5 das ferramentas estilo Blender, 04/11/2026; a conta em
/// <see cref="CharacterPose"/>): o 🦾 IK (arrastar o membro leva a mão ou o pé ao mouse), os grupos de peças (as coleções
/// de ossos do Blender), copiar e colar a pose (espelhada também, Ctrl+Shift+V como no Blender) e o personagem aberto de
/// qualquer pasta e gravado de volta na origem (um jogo que gera o characters/ a partir de outro arquivo, como o Hollow
/// Creek, continua lendo dele).
/// </summary>
public partial class MainWindow
{
    private Dictionary<string, (Vector3 Position, Vector3 RotationDegrees)>? _poseCopiada;
    private readonly Dictionary<Guid, string> _origemPersonagem = [];
    private bool _syncingGrupo;

    /// <summary>A pose guardada pelo Copiar (null = nada guardado).</summary>
    internal IReadOnlyDictionary<string, (Vector3 Position, Vector3 RotationDegrees)>? PoseCopiada => _poseCopiada;

    /// <summary>O arquivo de onde o personagem ativo foi aberto pelo 📂 Abrir personagem (null = não veio de um arquivo).</summary>
    internal string? OrigemDoPersonagem => ActiveCharacter is { } r && _origemPersonagem.TryGetValue(r.Id, out string? f) ? f : null;

    /// <summary>Liga ou desliga o IK do Viewport.</summary>
    internal void AlternarIk()
    {
        if (Viewport3D == null) return;
        Viewport3D.IkLigado = !Viewport3D.IkLigado;
        UpdateStatus(Viewport3D.IkLigado
            ? "🦾 IK ligado: arraste o braço, o antebraço, a coxa ou a canela e a mão (ou o pé) segue o mouse. I grava a chave."
            : "IK desligado: arrastar volta a mover a peça inteira.");
        RefreshPose();
    }

    private void OnPoseIkClick(object? sender, RoutedEventArgs e) => AlternarIk();

    /// <summary>Atualiza o botão do IK, a lista de grupos e o botão de gravar na origem (chamado pela linha do tempo).</summary>
    private void RefreshPose()
    {
        if (BtnPoseIk != null && Viewport3D != null)
        {
            BtnPoseIk.Background = Viewport3D.IkLigado ? MarkOnBack : MarkOffBack;
            BtnPoseIk.Foreground = Viewport3D.IkLigado ? MarkOnFore : MarkOffFore;
        }
        if (BtnGravarOrigem != null) BtnGravarOrigem.IsEnabled = OrigemDoPersonagem != null;
        if (VpGrupoCombo == null) return;
        _syncingGrupo = true;
        try
        {
            List<string> nomes = ActiveCharacter is { } root ? [.. CharacterPose.Groups(Scene, root).Select(g => g.Name)] : [];
            if (VpGrupoCombo.ItemsSource is not List<string> old || !old.SequenceEqual(nomes)) VpGrupoCombo.ItemsSource = nomes;
            VpGrupoCombo.SelectedIndex = -1;
        }
        finally
        {
            _syncingGrupo = false;
        }
    }

    /// <summary>Escolhe as peças do grupo (pelo nome: "Braço esquerdo", "Perna direita"...). Devolve quantas.</summary>
    internal int EscolherGrupo(string nome)
    {
        if (ActiveCharacter is not { } root || CharacterPose.Groups(Scene, root).FirstOrDefault(g => g.Name == nome) is not { } g) return 0;
        Guid? manterAtivo = g.Parts.Count > 0 ? g.Parts[^1].Id : null;
        Scene.SelectOnly(g.Parts[0].Id, notify: false);
        foreach (SceneObject p in g.Parts.Skip(1)) Scene.ToggleSelect(p.Id);
        if (manterAtivo is { } a && !Scene.IsSelected(a)) Scene.ToggleSelect(a);
        Scene.NotifyChanged();
        UpdateStatus($"Grupo '{nome}': {g.Parts.Count} peça(s) escolhida(s).");
        return g.Parts.Count;
    }

    private void OnPoseGrupoChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingGrupo || VpGrupoCombo?.SelectedItem is not string nome) return;
        EscolherGrupo(nome);
    }

    /// <summary>Guarda a pose das peças escolhidas do personagem ativo (só a raiz escolhida = todas). Devolve quantas.</summary>
    internal int CopiarPose()
    {
        if (ActiveCharacter is not { } root) return 0;
        List<SceneObject> pecas = [.. CharacterRig.Parts(Scene, root).Where(p => p != root && Scene.IsSelected(p.Id))];
        if (pecas.Count == 0) pecas = [.. CharacterRig.Parts(Scene, root).Where(p => p != root)];
        _poseCopiada = CharacterPose.CopyPose(pecas);
        UpdateStatus($"📋 Pose de {pecas.Count} peça(s) guardada. Ctrl+V cola; Ctrl+Shift+V cola espelhada.");
        return pecas.Count;
    }

    /// <summary>Cola a pose guardada no personagem ativo (espelhada: do outro lado). Um passo do desfazer. Devolve quantas peças mudaram.</summary>
    internal int ColarPose(bool espelhada)
    {
        if (ActiveCharacter is not { } root) return 0;
        if (_poseCopiada == null)
        {
            UpdateStatus("Nada para colar: copie uma pose antes (Ctrl+C).");
            return 0;
        }
        Scene.Checkpoint(espelhada ? "Colar pose espelhada" : "Colar pose");
        int n = CharacterPose.PastePose(Scene, root, _poseCopiada, espelhada);
        UpdateStatus(n == 0 ? "As peças da pose guardada não estão neste personagem."
            : espelhada ? $"🪞 Pose espelhada em {n} peça(s). I grava a chave." : $"📋 Pose colada em {n} peça(s). I grava a chave.");
        return n;
    }

    private void OnPoseCopiarClick(object? sender, RoutedEventArgs e) => CopiarPose();

    private void OnPoseColarClick(object? sender, RoutedEventArgs e) => ColarPose(false);

    private void OnPoseColarEspelhadoClick(object? sender, RoutedEventArgs e) => ColarPose(true);

    /// <summary>Ctrl+C, Ctrl+V e Ctrl+Shift+V no Viewport com um personagem ativo (os atalhos de pose do Blender).</summary>
    private bool PoseKey(Key key, bool ctrl, bool shift, bool alt)
    {
        if (!ctrl || alt || ActiveCharacter == null) return false;
        switch (key)
        {
            case Key.C when !shift: CopiarPose(); return true;
            case Key.V: ColarPose(shift); return true;
            default: return false;
        }
    }

    /// <summary>
    /// Abre um personagem de qualquer arquivo .ps1char.json com tudo o que ele tem (a textura, o perfil, a colisão) e
    /// lembra de onde veio, para o 💾 Gravar na origem.
    /// </summary>
    internal SceneObject? AbrirPersonagemDe(string path)
    {
        InitAnimation();
        try
        {
            var (root, objs) = CharacterBuilder.Load(path);
            List<SceneObject> parts = CharacterRig.Parts(objs, root);
            var map = parts.ToDictionary(o => o.Id, _ => Guid.NewGuid());
            List<SceneObject> fresh = [.. parts.Select(o =>
            {
                SceneObject c = o.CloneWithId(map[o.Id]);
                c.ParentId = o.ParentId is { } p && map.TryGetValue(p, out Guid np) ? np : null;
                return c;
            })];
            Scene.AddGroup(fresh, $"Abrir {root.Name}");
            _origemPersonagem[fresh[0].Id] = Path.GetFullPath(path);
            _animClipIndex = 0;
            _animFrame = 0;
            AppendLog($"🧍 Personagem aberto de {path} (💾 Gravar na origem grava de volta nele).");
            RefreshTimeline();
            return fresh[0];
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Não foi possível abrir o personagem '{Path.GetFileName(path)}': {ex.Message}");
            return null;
        }
    }

    /// <summary>Grava o personagem ativo de volta no arquivo de onde ele foi aberto. Devolve o caminho, ou null.</summary>
    internal string? GravarNaOrigem()
    {
        if (ActiveCharacter is not { } root || OrigemDoPersonagem is not { } path)
        {
            UpdateStatus("Este personagem não veio de um arquivo: use 📂 Abrir personagem ou 💾 Salvar personagem no projeto.");
            return null;
        }
        try
        {
            SceneFile.SaveObjects(CharacterRig.Parts(Scene.Objects, root), path);
            AppendLog($"💾 Personagem '{root.Name}' gravado na origem: {path}");
            UpdateStatus($"💾 Gravado em {Path.GetFileName(path)}.");
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao gravar '{path}': {ex.Message}");
            return null;
        }
    }

    private async void OnAbrirPersonagemClick(object? sender, RoutedEventArgs e)
    {
        var r = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir personagem (.ps1char.json)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Personagem do Studio") { Patterns = ["*" + CharacterBuilder.Extension] }],
        });
        if (r.Count > 0 && r[0].TryGetLocalPath() is { } f) AbrirPersonagemDe(f);
    }

    private void OnGravarOrigemClick(object? sender, RoutedEventArgs e) => GravarNaOrigem();
}
