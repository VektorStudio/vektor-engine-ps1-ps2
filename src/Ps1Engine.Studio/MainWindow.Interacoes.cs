using System.Globalization;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Interações da sala (painel "Sala do jogo"): mensagens e itens que o jogador lê ou pega com "Interagir" (QUADRADO no
/// mapa padrão). Área pelo objeto ativo, texto de até 3 linhas, número do item e o objeto da cena (uma entidade) que
/// some quando o item é pego. As portas trancadas ficam no portal ("precisa do item").
/// </summary>
public partial class MainWindow
{
    private int SelectedInteractionIndex => VpInterCombo?.SelectedIndex ?? -1;

    private WorldInteractionDef? SelectedInteraction() =>
        ViewportRoom is { } room && SelectedInteractionIndex >= 0 && SelectedInteractionIndex < room.Interactions.Count ? room.Interactions[SelectedInteractionIndex] : null;

    private static string InteractionLabel(WorldInteractionDef it, int i) => it.Kind switch
    {
        InteractionKind.Item => $"{i + 1}. Item {it.ItemId}: {it.Lines.FirstOrDefault() ?? string.Empty}",
        InteractionKind.Esconder => $"{i + 1}. Esconderijo: {it.Lines.FirstOrDefault() ?? string.Empty}",
        InteractionKind.Alvo => $"{i + 1}. Alvo (tiro): {it.Lines.FirstOrDefault() ?? string.Empty}",
        _ => $"{i + 1}. Mensagem: {it.Lines.FirstOrDefault() ?? string.Empty}",
    };

    /// <summary>Lista e campos das interações (dentro do RefreshRoomPanel).</summary>
    private void RefreshInteractionPanel(RoomGraphNode room)
    {
        if (VpInterCombo == null) return;
        int keep = VpInterCombo.SelectedIndex;
        VpInterCombo.ItemsSource = room.Interactions.Select(InteractionLabel).ToList();
        VpInterCombo.SelectedIndex = room.Interactions.Count == 0 ? -1 : Math.Clamp(keep < 0 ? 0 : keep, 0, room.Interactions.Count - 1);
        WorldInteractionDef? it = SelectedInteraction();
        void Set(TextBox? b, string s)
        {
            if (b != null && !b.IsFocused) b.Text = s;
        }
        Set(VpInterMin, it != null ? V3(it.Min) : string.Empty);
        Set(VpInterMax, it != null ? V3(it.Max) : string.Empty);
        Set(VpInterText, it != null ? string.Join('\n', it.Lines) : string.Empty);
        Set(VpInterItem, it is { Kind: InteractionKind.Item } ? it.ItemId.ToString(CultureInfo.InvariantCulture) : string.Empty);
        Set(VpInterObject, it?.ItemObject ?? string.Empty);
        if (VpInterFields != null) VpInterFields.IsEnabled = it != null;
        if (VpInterItemRow != null) VpInterItemRow.IsVisible = it is { Kind: InteractionKind.Item };
    }

    /// <summary>Caixas das interações no Viewport (azul: mensagem; amarelo: item).</summary>
    private void AddInteractionOverlays(RoomGraphNode room)
    {
        if (Viewport3D == null) return;
        for (int i = 0; i < room.Interactions.Count; i++)
        {
            WorldInteractionDef it = room.Interactions[i];
            if (it.Min is not { Length: 3 } || it.Max is not { Length: 3 }) continue;
            bool sel = i == SelectedInteractionIndex;
            Color c = it.Kind switch
            {
                InteractionKind.Item => Color.Parse(sel ? "#F9E2AF" : "#E5C890"),
                InteractionKind.Esconder => Color.Parse(sel ? "#CBA6F7" : "#9C7FD0"),
                InteractionKind.Alvo => Color.Parse(sel ? "#F38BA8" : "#C86A82"),
                _ => Color.Parse(sel ? "#89DCEB" : "#74C7EC"),
            };
            Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(it.Min[0], it.Min[1], it.Min[2]), new Vector3(it.Max[0], it.Max[1], it.Max[2]), c, InteractionLabel(it, i)));
        }
    }

    /// <summary>Nova interação na caixa do objeto ativo (ou 1 x 1 m no centro da vista), com os pés no chão.</summary>
    internal WorldInteractionDef? AddInteraction(InteractionKind kind)
    {
        if (ViewportRoom is not { } room) return null;
        if (room.Interactions.Count >= WorldInteractionDef.MaxPerRoom)
        {
            UpdateStatus($"✖ No máximo {WorldInteractionDef.MaxPerRoom} interações por sala.", "#F38BA8");
            return null;
        }
        var it = new WorldInteractionDef { Kind = kind };
        if (Scene.Active is { } a && BoundsOf([a]) is { } b)
        {
            it.Min = [b.Min.X - 0.3f, -2, b.Min.Z - 0.3f];
            it.Max = [b.Max.X + 0.3f, 0, b.Max.Z + 0.3f];
            if (kind == InteractionKind.Item && a.Kind == ObjectKind.Entity) it.ItemObject = a.Name;
        }
        else
        {
            Vector3 t = Viewport3D?.Camera.Target ?? Vector3.Zero;
            it.Min = [t.X - 0.5f, -2, t.Z - 0.5f];
            it.Max = [t.X + 0.5f, 0, t.Z + 0.5f];
        }
        if (kind == InteractionKind.Item)
        {
            var used = _roomNodes.SelectMany(n => n.Interactions).Where(x => x.Kind == InteractionKind.Item).Select(x => x.ItemId).ToHashSet();
            it.ItemId = (byte)Enumerable.Range(1, WorldInteractionDef.MaxItemId).FirstOrDefault(n => !used.Contains((byte)n));
            if (it.ItemId == 0)
            {
                UpdateStatus($"✖ O jogo já tem {WorldInteractionDef.MaxItemId} itens (o máximo).", "#F38BA8");
                return null;
            }
            it.Lines = ["CHAVE"];
        }
        else if (kind == InteractionKind.Esconder) it.Lines = ["ARMARIO"];
        else if (kind == InteractionKind.Alvo) it.Lines = ["VALVULA"];
        else
        {
            it.Lines = ["NADA DE ESPECIAL AQUI."];
        }
        room.Interactions.Add(it);
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        if (VpInterCombo != null) VpInterCombo.SelectedIndex = room.Interactions.Count - 1;
        RefreshRoomPanel();
        UpdateStatus(kind switch
        {
            InteractionKind.Item => $"✔ Item {it.ItemId} na sala {room.Id}{(it.ItemObject.Length > 0 ? $" ('{it.ItemObject}' some quando o jogador pegar)" : string.Empty)}: escreva o nome dele no texto.",
            InteractionKind.Esconder => $"✔ Esconderijo na sala {room.Id}: o jogador entra e sai com Interagir (ponha a caixa na frente do armário).",
            InteractionKind.Alvo => $"✔ Alvo {room.Interactions.Count} na sala {room.Id}: o tiro dispara \"quando interagir {room.Id} {room.Interactions.Count}\" nos scripts.",
            _ => $"✔ Mensagem na sala {room.Id}: escreva o texto (até 3 linhas).",
        });
        return it;
    }

    internal bool DeleteInteraction(int index)
    {
        if (ViewportRoom is not { } room || index < 0 || index >= room.Interactions.Count) return false;
        room.Interactions.RemoveAt(index);
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"Interação {index + 1} apagada da sala {room.Id}.");
        return true;
    }

    /// <summary>Aplica os campos da interação escolhida (inválido: recusa e mostra o motivo, sem apagar o que foi digitado).</summary>
    internal bool ApplyInteractionFields()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || SelectedInteraction() is not { } cur) return false;
        if (!TryV3(VpInterMin, out float[] min) || !TryV3(VpInterMax, out float[] max))
        {
            UpdateStatus("✖ Interação: área é 'x y z' em metros no mínimo e no máximo.", "#F38BA8");
            return false;
        }
        WorldInteractionDef next = cur.Clone();
        next.Min = min;
        next.Max = max;
        next.Lines = (VpInterText?.Text ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n').Select(l => l.TrimEnd()).ToList();
        while (next.Lines.Count > 1 && next.Lines[^1].Length == 0) next.Lines.RemoveAt(next.Lines.Count - 1);
        if (next.Kind == InteractionKind.Item)
        {
            if (!byte.TryParse(VpInterItem?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte id))
            {
                UpdateStatus($"✖ Item: o número é de 1 a {WorldInteractionDef.MaxItemId}.", "#F38BA8");
                return false;
            }
            next.ItemId = id;
            next.ItemObject = (VpInterObject?.Text ?? string.Empty).Trim();
        }
        List<string> problems = next.Validate();
        // as interações de verdade do grafo (o WorldFromGraph clona, e a própria interação contaria como repetida)
        if (next.Kind == InteractionKind.Item && _roomNodes.SelectMany(n => n.Interactions)
                .Any(x => !ReferenceEquals(x, cur) && x.Kind == InteractionKind.Item && x.ItemId == next.ItemId))
        {
            problems.Add($"o item {next.ItemId} já existe (cada item tem um número só seu)");
        }
        if (next.ItemObject.Length > 0 && !Scene.Objects.Any(o => o.Kind == ObjectKind.Entity && o.Name == next.ItemObject))
        {
            problems.Add($"'{next.ItemObject}' não é uma entidade desta sala (o cenário não some)");
        }
        if (problems.Count > 0)
        {
            UpdateStatus("✖ Interação: " + string.Join("; ", problems) + ".", "#F38BA8");
            return false;
        }
        room.Interactions[SelectedInteractionIndex] = next;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"✔ Interação {SelectedInteractionIndex + 1} da sala {room.Id} atualizada (rooms.json).");
        return true;
    }

    /// <summary>A área da interação escolhida = a caixa do objeto ativo (com folga de 30 cm para o jogador alcançar).</summary>
    internal bool InteractionAreaFromObject()
    {
        if (ViewportRoom is not { } room || SelectedInteraction() is not { } cur || Scene.Active is not { } a || BoundsOf([a]) is not { } b)
        {
            UpdateStatus("Escolha uma interação e clique num objeto da cena.");
            return false;
        }
        cur.Min = [b.Min.X - 0.3f, -2, b.Min.Z - 0.3f];
        cur.Max = [b.Max.X + 0.3f, 0, b.Max.Z + 0.3f];
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"✔ Área da interação {SelectedInteractionIndex + 1} = caixa de '{a.Name}'.");
        return true;
    }

    /// <summary>O objeto que some quando o item é pego = o objeto ativo (precisa ser uma entidade).</summary>
    internal bool InteractionObjectFromActive()
    {
        if (SelectedInteraction() is not { Kind: InteractionKind.Item } cur || Scene.Active is not { } a) return false;
        if (a.Kind != ObjectKind.Entity)
        {
            UpdateStatus($"✖ '{a.Name}' é cenário: mude o papel para Entidade para ele poder sumir.", "#F38BA8");
            return false;
        }
        cur.ItemObject = a.Name;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"✔ '{a.Name}' some quando o jogador pegar o item {cur.ItemId}.");
        return true;
    }

    private void OnInterSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingRoomUi) RefreshRoomPanel();
    }

    private void OnAddMessageClick(object? sender, RoutedEventArgs e) => AddInteraction(InteractionKind.Mensagem);

    private void OnAddItemClick(object? sender, RoutedEventArgs e) => AddInteraction(InteractionKind.Item);

    private void OnAddHideClick(object? sender, RoutedEventArgs e) => AddInteraction(InteractionKind.Esconder);

    private void OnAddTargetClick(object? sender, RoutedEventArgs e) => AddInteraction(InteractionKind.Alvo);

    private void OnDeleteInteractionClick(object? sender, RoutedEventArgs e) => DeleteInteraction(SelectedInteractionIndex);

    private void OnInterApplyClick(object? sender, RoutedEventArgs e) => ApplyInteractionFields();

    private void OnInterFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender != VpInterText) ApplyInteractionFields();
    }

    private void OnInterAreaFromObjectClick(object? sender, RoutedEventArgs e) => InteractionAreaFromObject();

    private void OnInterObjectFromActiveClick(object? sender, RoutedEventArgs e) => InteractionObjectFromActive();
}
