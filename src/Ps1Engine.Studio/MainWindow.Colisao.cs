using System.Numerics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Colisão automática e terreno no Viewport: o botão "🧱 Colisão" mostra as caixas que o jogo vai usar (as mesmas do
/// build: RoomCollision), cada objeto escolhe se bloqueia (automático, sólido, atravessável) e o terreno do piso (som
/// dos passos), e a sala tem o terreno padrão do piso.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] CollisionNames =
    [
        "Automática (na altura do corpo)",
        "Sólido (a caixa inteira)",
        "Atravessável (não bloqueia)",
        "Piso (sobe em cima: degrau, rampa, andar)",
        "Só chão (invisível: o chão andável do terreno)",
        "Só área (invisível: o som dos passos)",
        "Impedimento invisível (parede/barreira sem TMD)",
        "Escada / Rampa invisível (sobre fundo pré-renderizado)",
        "Zona de queda / Abismo invisível (queda livre)",
        "Oclusor 3D Pré-Render (esconde personagens atrás do fundo)",
    ];

    private static readonly string[] SurfaceNames =
        ["Automático (pela textura)", "Madeira", "Pedra / concreto", "Terra / lama", "Chão molhado", "Grama", "Metal", "Carpete", "Água rasa"];

    private bool _showColliders;

    internal bool ShowColliders => _showColliders;

    internal int LastColliderCount { get; private set; }

    private void OnToggleCollidersClick(object? sender, RoutedEventArgs e) => SetShowColliders(!_showColliders);

    /// <summary>Liga/desliga as caixas de colisão no Viewport.</summary>
    internal void SetShowColliders(bool on)
    {
        _showColliders = on;
        if (BtnVpColliders != null)
        {
            BtnVpColliders.Background = Tema.Pincel(on ? "#FAB387" : "#313244");
            BtnVpColliders.Foreground = Tema.Pincel(on ? "#11111B" : "#CDD6F4");
        }
        RefreshColliderOverlays();
        if (on)
        {
            UpdateStatus($"🧱 Colisão: {LastColliderCount} caixa(s) nesta sala (laranja = bloqueia; amarelo = some quando o item é pego; verde = piso onde se sobe). " +
                         "Objetos na altura do corpo bloqueiam; piso, degrau baixo e teto não. As áreas das portas ficam livres.");
        }
    }

    /// <summary>As caixas que o build vai gerar para a sala aberta (mesma conta e mesmas áreas livres).</summary>
    internal List<ColliderBox> CurrentColliders()
    {
        if (ViewportRoom is not { } room) return [];
        var open = _roomConnections.Where(c => c.FromRoomId == room.Id && c.TriggerMin is { Length: 3 } && c.TriggerMax is { Length: 3 })
            .Select(c => (new Vector3(c.TriggerMin[0], c.TriggerMin[1], c.TriggerMin[2]), new Vector3(c.TriggerMax[0], c.TriggerMax[1], c.TriggerMax[2]))).ToList();
        GameFlowDef f = GameFlow;
        if (f.EndingRoom == room.Id && f.EndingMin is { Length: 3 } a && f.EndingMax is { Length: 3 } b)
        {
            open.Add((new Vector3(a[0], a[1], a[2]), new Vector3(b[0], b[1], b[2])));
        }
        var parts = new HashSet<Guid>();
        foreach (SceneObject ch in Scene.Objects.Where(o => o.Clips != null))
        {
            foreach (SceneObject p in CharacterRig.Parts(Scene, ch)) parts.Add(p.Id);
        }
        byte ItemOf(SceneObject o) => o.Kind != ObjectKind.Entity ? (byte)0 : room.Interactions.FirstOrDefault(it => it.Kind == InteractionKind.Item &&
            it.ItemObject.Length > 0 && string.Equals(it.ItemObject, o.Name, StringComparison.Ordinal))?.ItemId ?? (byte)0;
        return RoomCollision.AllColliders(Scene.Objects, Scene.WorldMatrix, open, ItemOf, parts);
    }

    private const string ColliderTag = "🧱";

    private void RefreshColliderOverlays()
    {
        if (Viewport3D == null) return;
        RefreshRoboMapa(); /* o mapa de calor do robô de QA (item 52a) segue a sala aberta, como as caixas */
        RefreshNpcOverlays();
        Viewport3D.Overlays.RemoveAll(o => o.Label.StartsWith(ColliderTag, StringComparison.Ordinal));
        if (!_showColliders)
        {
            Viewport3D.InvalidateVisual();
            return;
        }
        List<ColliderBox> boxes = CurrentColliders();
        LastColliderCount = boxes.Count;
        foreach (ColliderBox b in boxes)
        {
            // a caixa no chão, na altura que ela bloqueia (rótulo só nas maiores, para não poluir)
            bool big = (b.Max.X - b.Min.X) * (b.Max.Z - b.Min.Z) > 0.5f;
            string corHex = b.ItemId == RoomCollision.ColliderQueda ? "#F38BA8"
                : b.Rampa != 0 ? "#F5C2E7"
                : b.Walk ? "#A6E3A1"
                : b.ItemId != 0 ? "#F9E2AF"
                : "#FAB387";
            Viewport3D.Overlays.Add(new ViewportOverlay(b.Min, b.Max, Color.Parse(corHex),
                ColliderTag + (big ? " " + b.Name : string.Empty)));
        }
        // Wireframe OBB rotacionado (ciano) para os objetos selecionados com giro em Y
        foreach (SceneObject sel in Scene.Objects.Where(o => Scene.Selected.Contains(o.Id)))
        {
            if (sel.Kind == ObjectKind.Camera || sel.Mesh.Positions.Count == 0) continue;
            if (MathF.Abs(sel.RotationDegrees.Y) <= 0.5f) continue;
            Vector3 mn = sel.Mesh.Positions[0], mx = sel.Mesh.Positions[0];
            foreach (Vector3 pt in sel.Mesh.Positions)
            {
                mn = Vector3.Min(mn, pt);
                mx = Vector3.Max(mx, pt);
            }
            Vector3 localCenter = (mn + mx) * 0.5f;
            Vector3 localHalf = Vector3.Max((mx - mn) * 0.5f, new Vector3(0.05f));
            Matrix4x4 world = Scene.WorldMatrix(sel);
            Vector3 wc = Vector3.Transform(localCenter, world);
            var ws = new Vector3(
                MathF.Max(0.01f, new Vector3(world.M11, world.M12, world.M13).Length()),
                MathF.Max(0.01f, new Vector3(world.M21, world.M22, world.M23).Length()),
                MathF.Max(0.01f, new Vector3(world.M31, world.M32, world.M33).Length()));
            Vector3 wh = localHalf * ws;
            Viewport3D.Overlays.Add(new ViewportOverlay(wc - wh, wc + wh, Color.Parse("#89DCEB"),
                $"{ColliderTag} OBB {sel.Name} ({sel.RotationDegrees.Y:0}°)", YawDegrees: sel.RotationDegrees.Y));
        }
        Viewport3D.InvalidateVisual();
    }

    private const string NpcTag = "🗣";

    /// <summary>Bloco 5 (29/10): a zona de cada NPC da cena (a caixa onde anda; parado, um quadrado de 60 cm) com o nome e a voz.</summary>
    private void RefreshNpcOverlays()
    {
        if (Viewport3D == null) return;
        Viewport3D.Overlays.RemoveAll(o => o.Label.StartsWith(NpcTag, StringComparison.Ordinal));
        foreach (SceneObject ch in Scene.Objects.Where(o => o.Clips != null && o.Profile is { Role: CharacterRole.Neutro, Npc: true } && !o.Hidden))
        {
            CharacterProfile p = ch.Profile!;
            Vector3 c = Vector3.Transform(Vector3.Zero, Scene.WorldMatrix(ch));
            float hw = MathF.Max(0.3f, p.NpcZonaLargura / 2), hd = MathF.Max(0.3f, p.NpcZonaFundo / 2);
            string voz = CharacterProfile.NpcTimbres[Math.Clamp(p.NpcTimbre, 0, CharacterProfile.NpcTimbres.Length - 1)];
            Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(c.X - hw, c.Y - 0.05f, c.Z - hd), new Vector3(c.X + hw, c.Y, c.Z + hd),
                Color.Parse("#94E2D5"), $"{NpcTag} NPC {ch.Name} ({voz})", c));
        }
    }

    private void RefreshObjectCollision()
    {
        if (VpObjCollision == null || VpObjSurface == null) return;
        _syncingRoomUi = true;
        try
        {
            VpObjCollision.ItemsSource ??= CollisionNames;
            VpObjSurface.ItemsSource ??= SurfaceNames;
            SceneObject? a = Scene.Active;
            VpObjCollision.IsEnabled = VpObjSurface.IsEnabled = a != null && a.Kind != ObjectKind.Camera;
            VpObjCollision.SelectedIndex = a != null ? (int)a.Collision : -1;
            VpObjSurface.SelectedIndex = a != null ? (int)a.Surface : -1;
            if (VpObjMistura != null)
            {
                VpObjMistura.ItemsSource ??= SceneObject.MisturaNomes;
                VpObjMistura.IsEnabled = a != null && a.Kind != ObjectKind.Camera;
                VpObjMistura.SelectedIndex = a != null ? a.Mistura : -1;
            }
            if (VpObjDecalque != null)
            {
                VpObjDecalque.ItemsSource ??= SceneObject.DecalqueNomes;
                VpObjDecalque.IsEnabled = a is { Kind: ObjectKind.Scenery };
                VpObjDecalque.SelectedIndex = a != null ? a.Decalque : -1;
            }
            if (VpObjVariante != null)
            {
                // B3: as variantes da textura do objeto ativo (assets/textures/variantes.json); 0 = a original
                var nomes = new List<string> { "Original" };
                if (a?.Texture is { } tx)
                {
                    try
                    {
                        if (Ps1Engine.Core.Textures.VariantesDePaleta.Ler(ProjectContext.ProjectDir).TryGetValue(tx.Name, out var vs))
                            nomes.AddRange(vs.Select((v, i) => $"{i + 1}: {v}"));
                    }
                    catch (IOException)
                    {
                        // sem variantes legíveis: só a original
                    }
                    catch (System.Text.Json.JsonException)
                    {
                        // o mesmo caso acima
                    }
                }
                VpObjVariante.ItemsSource = nomes;
                VpObjVariante.IsEnabled = a?.Texture != null && nomes.Count > 1;
                VpObjVariante.SelectedIndex = a?.Texture is { } t2 ? Math.Min(t2.Variante, nomes.Count - 1) : -1;
            }
            if (VpObjFaixa != null)
            {
                // B4: as faixas da textura do objeto ativo (assets/textures/faixas.json); 0 = a textura inteira
                var nomes = new List<string> { "A textura inteira" };
                if (a?.Texture is { } tf)
                {
                    try
                    {
                        if (Ps1Engine.Core.Textures.FaixasDeAcabamento.Ler(ProjectContext.ProjectDir).TryGetValue(tf.Name, out var fs))
                            nomes.AddRange(fs.Select((f, i) => $"{i + 1}: {f.Nome}"));
                    }
                    catch (IOException)
                    {
                        // sem faixas legíveis: a textura inteira
                    }
                    catch (System.Text.Json.JsonException)
                    {
                        // o mesmo caso acima
                    }
                }
                VpObjFaixa.ItemsSource = nomes;
                VpObjFaixa.IsEnabled = a?.Texture != null && nomes.Count > 1;
                VpObjFaixa.SelectedIndex = a?.Texture is { } t3 ? Math.Min(t3.Faixa, nomes.Count - 1) : -1;
            }
            if (VpObjReflexo != null && VpObjReflexoText != null)
            {
                VpObjReflexo.IsEnabled = a is { Kind: ObjectKind.Entity };
                VpObjReflexo.Value = a != null ? Math.Round(a.Reflexo * 100) : 0;
                VpObjReflexoText.Text = ReflexoTexto(a);
            }
            AtualizarObbPs1Code(a);
            if (_showColliders) RefreshColliderOverlays();
        }
        finally
        {
            _syncingRoomUi = false;
        }
    }

    private void OnObjectCollisionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjCollision == null || VpObjCollision.SelectedIndex < 0 || Scene.Selected.Count == 0) return;
        SetSelectedCollision((CollisionMode)VpObjCollision.SelectedIndex);
    }

    private void OnObjectSurfaceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjSurface == null || VpObjSurface.SelectedIndex < 0 || Scene.Selected.Count == 0) return;
        SetSelectedSurface((SurfaceKind)VpObjSurface.SelectedIndex);
    }

    private static string ReflexoTexto(SceneObject? a) => a switch
    {
        null => "Reflexo de metal no jogo: nenhum",
        { Kind: not ObjectKind.Entity } => "Reflexo de metal no jogo: só nas entidades (mude o papel para Entidade)",
        { Reflexo: <= 0 } => "Reflexo de metal no jogo: nenhum",
        _ => $"Reflexo de metal no jogo: {Math.Round(a.Reflexo * 100)}% (+{a.Mesh.Triangles.Count} triângulos)",
    };

    private void OnObjectMisturaChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjMistura == null || VpObjMistura.SelectedIndex < 0 || Scene.Selected.Count == 0) return;
        SetSelectedMistura((byte)VpObjMistura.SelectedIndex);
    }

    private void OnObjectDecalqueChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjDecalque == null || VpObjDecalque.SelectedIndex < 0 || Scene.Selected.Count == 0) return;
        if (Scene.SetDecalque(Scene.Selected, (byte)VpObjDecalque.SelectedIndex))
            UpdateStatus($"Decalque: {SceneObject.DecalqueNomes[VpObjDecalque.SelectedIndex]} em {Scene.Selected.Count} objeto(s).");
    }

    private void OnObjectVarianteChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjVariante == null || VpObjVariante.SelectedIndex < 0 || Scene.Selected.Count == 0) return;
        if (Scene.SetVariante(Scene.Selected, VpObjVariante.SelectedIndex))
            UpdateStatus($"Variante de paleta {VpObjVariante.SelectedIndex} em {Scene.Selected.Count} objeto(s).");
    }

    private void OnObjectFaixaChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjFaixa == null || VpObjFaixa.SelectedIndex < 0 || Scene.Selected.Count == 0) return;
        if (Scene.SetFaixa(Scene.Selected, VpObjFaixa.SelectedIndex))
            UpdateStatus($"Faixa de acabamento {VpObjFaixa.SelectedIndex} em {Scene.Selected.Count} objeto(s).");
    }

    /// <summary>DT-421: a mistura dos objetos selecionados no jogo (com desfazer).</summary>
    internal bool SetSelectedMistura(byte mistura)
    {
        if (!Scene.SetMistura(Scene.Selected, mistura)) return false;
        UpdateStatus($"Mistura no jogo: {SceneObject.MisturaNomes[mistura]} em {Scene.Selected.Count} objeto(s).");
        return true;
    }

    private void OnObjectReflexoChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncingRoomUi || VpObjReflexo == null || Scene.Selected.Count == 0) return;
        if (Scene.SetReflexo(Scene.Selected, (float)(VpObjReflexo.Value / 100)))
            UpdateStatus($"Reflexo de metal: {VpObjReflexo.Value:0}% em {Scene.Selected.Count} objeto(s) (só as entidades usam no jogo).");
        if (VpObjReflexoText != null) VpObjReflexoText.Text = ReflexoTexto(Scene.Active);
    }

    /// <summary>Colisão dos objetos selecionados (com desfazer).</summary>
    internal bool SetSelectedCollision(CollisionMode mode)
    {
        if (!Scene.SetCollision(Scene.Selected, mode)) return false;
        RefreshColliderOverlays();
        UpdateStatus($"Colisão: {CollisionNames[(int)mode]} em {Scene.Selected.Count} objeto(s).");
        return true;
    }

    /// <summary>Terreno dos objetos selecionados (com desfazer).</summary>
    internal bool SetSelectedSurface(SurfaceKind kind)
    {
        if (!Scene.SetSurface(Scene.Selected, kind)) return false;
        UpdateStatus($"Terreno: {SurfaceNames[(int)kind]} em {Scene.Selected.Count} objeto(s) (som dos passos de quem pisa nele).");
        return true;
    }

    private void OnRoomSurfaceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingRoomUi || VpRoomSurface == null || ViewportRoom is not { } room || VpRoomSurface.SelectedIndex < 0) return;
        var kind = (SurfaceKind)VpRoomSurface.SelectedIndex;
        if (room.Surface == kind) return;
        room.Surface = kind;
        SaveRoomGraphsCache();
        UpdateStatus($"Sala {room.Id}: piso padrão = {SurfaceNames[(int)kind]} (onde nenhum objeto diz outro terreno).");
    }

    private void RefreshRoomSurface(RoomGraphNode room)
    {
        if (VpRoomSurface == null) return;
        VpRoomSurface.ItemsSource ??= SurfaceNames;
        VpRoomSurface.SelectedIndex = (int)room.Surface;
    }

    private void AtualizarObbPs1Code(SceneObject? a)
    {
        if (VpObbPs1Code == null) return;
        if (a == null || a.Kind == ObjectKind.Camera || a.Mesh.Positions.Count == 0)
        {
            VpObbPs1Code.Text = "/* Selecione um objeto 3D para gerar Ps1Obb_FromYaw (Q12 inteiro). */";
            return;
        }
        Vector3 min = a.Mesh.Positions[0], max = a.Mesh.Positions[0];
        foreach (Vector3 pt in a.Mesh.Positions)
        {
            min = Vector3.Min(min, pt);
            max = Vector3.Max(max, pt);
        }
        Vector3 localCenter = (min + max) * 0.5f;
        Vector3 localHalf = Vector3.Max((max - min) * 0.5f, new Vector3(0.05f));
        Matrix4x4 world = Scene.WorldMatrix(a);
        Vector3 wc = Vector3.Transform(localCenter, world);
        float sx = new Vector3(world.M11, world.M12, world.M13).Length();
        float sy = new Vector3(world.M21, world.M22, world.M23).Length();
        float sz = new Vector3(world.M31, world.M32, world.M33).Length();
        int cx = (int)MathF.Round(wc.X * 1024f);
        int cy = (int)MathF.Round(wc.Y * 1024f);
        int cz = (int)MathF.Round(wc.Z * 1024f);
        int hx = Math.Max(32, (int)MathF.Round(localHalf.X * MathF.Max(0.01f, sx) * 1024f));
        int hy = Math.Max(32, (int)MathF.Round(localHalf.Y * MathF.Max(0.01f, sy) * 1024f));
        int hz = Math.Max(32, (int)MathF.Round(localHalf.Z * MathF.Max(0.01f, sz) * 1024f));
        int yaw4096 = ((int)MathF.Round(a.RotationDegrees.Y * 4096f / 360f)) & 4095;
        VpObbPs1Code.Text =
            $"#include \"obb_ps1.h\"\n" +
            $"Ps1Obb obb;\n" +
            $"Ps1Obb_FromYaw(&obb, {cx}, {cy}, {cz}, {hx}, {hy}, {hz}, {yaw4096});";
    }

    private void OnAtualizarObbPs1Click(object? sender, RoutedEventArgs e)
    {
        AtualizarObbPs1Code(Scene.Active);
        UpdateStatus("📦 Código C99 OBB (Q12 inteiro) atualizado para o objeto selecionado.");
    }

    private async void OnCopiarObbPs1Click(object? sender, RoutedEventArgs e)
    {
        if (VpObbPs1Code == null) return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(VpObbPs1Code.Text ?? string.Empty);
            UpdateStatus("📋 Código C99 OBB (Q12 inteiro, obb_ps1.h) copiado.");
        }
    }
}
