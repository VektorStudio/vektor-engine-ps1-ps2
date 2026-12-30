using System.Globalization;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Luzes pontuais da sala (postes, lâmpadas, tochas), no painel "Sala do jogo": adicionar no alvo da câmera com um
/// tipo pronto, escolher uma, ajustar posição/alcance/cor, remover. Até <see cref="WorldLightDef.MaxPoints"/> por sala.
/// Cada luz aparece no Viewport como uma caixinha amarela; a Prévia PS1 mostra a luz como no jogo.
/// </summary>
public partial class MainWindow
{
    private int SelectedPointIndex => VpPointList?.SelectedIndex ?? -1;

    private static string PointName(PointLightDef p)
    {
        int i = Array.FindIndex(PointLightDef.Presets, x => x.Light.Color.SequenceEqual(p.Color) && Math.Abs(x.Light.Radius - p.Radius) < 1e-3f);
        return i >= 0 ? PointLightDef.Presets[i].Name : "personalizada";
    }

    /// <summary>Preenche a lista e os campos das luzes pontuais (chamado dentro do RefreshRoomPanel).</summary>
    private void RefreshPointLightPanel(RoomGraphNode room)
    {
        if (VpPointList == null) return;
        int keep = VpPointList.SelectedIndex;
        List<PointLightDef> pts = room.Light.Points;
        VpPointList.ItemsSource = pts.Select((p, i) => string.Create(CultureInfo.InvariantCulture,
            $"{i + 1}: {PointName(p)} em {p.Position[0]:0.##} {p.Position[1]:0.##} {p.Position[2]:0.##}")).ToList();
        VpPointList.SelectedIndex = pts.Count == 0 ? -1 : Math.Clamp(keep, 0, pts.Count - 1);
        if (VpPointPreset != null && VpPointPreset.ItemsSource == null) VpPointPreset.ItemsSource = PointLightDef.Presets.Select(p => p.Name).ToList();
        PointLightDef? sel = SelectedPointIndex >= 0 ? pts[SelectedPointIndex] : null;
        void Set(TextBox? b, string s)
        {
            if (b != null && !b.IsFocused) b.Text = s;
        }
        Set(VpPointPos, sel != null ? string.Join(' ', sel.Position.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))) : string.Empty);
        Set(VpPointRadius, sel != null ? sel.Radius.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty);
        Set(VpPointColor, sel != null ? string.Join(' ', sel.Color) : string.Empty);
        if (VpPointLigavel != null) VpPointLigavel.IsChecked = sel?.Ligavel == true;
        if (VpPointFields != null) VpPointFields.IsEnabled = sel != null;
        if (VpPointAdd != null) VpPointAdd.IsEnabled = pts.Count < WorldLightDef.MaxPoints;
    }

    /// <summary>Caixinhas das luzes pontuais no Viewport (a escolhida mais forte).</summary>
    private void AddPointLightOverlays(RoomGraphNode room)
    {
        if (Viewport3D == null) return;
        for (int i = 0; i < room.Light.Points.Count; i++)
        {
            PointLightDef p = room.Light.Points[i];
            var c = new Vector3(p.Position[0], p.Position[1], p.Position[2]);
            Viewport3D.Overlays.Add(new ViewportOverlay(c - new Vector3(0.12f), c + new Vector3(0.12f),
                i == SelectedPointIndex ? Color.Parse("#F9E2AF") : Color.Parse("#DFAF3F"),
                string.Create(CultureInfo.InvariantCulture, $"Luz {i + 1}: {PointName(p)}, {p.Radius:0.#} m")));
        }
    }

    /// <summary>Adiciona uma luz pontual do tipo pronto <paramref name="preset"/>, 2 m acima do alvo da câmera.</summary>
    internal PointLightDef? AddPointLight(string preset)
    {
        if (ViewportRoom is not { } room) return null;
        if (room.Light.Points.Count >= WorldLightDef.MaxPoints)
        {
            UpdateStatus($"✖ No máximo {WorldLightDef.MaxPoints} luzes pontuais por sala (o processador do PS1 faz a conta em cada triângulo perto delas).", "#F38BA8");
            return null;
        }
        int pi = Array.FindIndex(PointLightDef.Presets, p => p.Name == preset);
        if (pi < 0) return null;
        PointLightDef light = PointLightDef.Presets[pi].Light.Clone();
        Vector3 t = Viewport3D?.Camera.Target ?? Vector3.Zero;
        light.Position = [MathF.Round(t.X, 2), MathF.Round(t.Y - 2, 2), MathF.Round(t.Z, 2)];
        WorldLightDef next = room.Light.Clone();
        next.Points.Add(light);
        if (next.Validate() is { Count: > 0 } problems)
        {
            UpdateStatus("✖ Luz pontual: " + string.Join("; ", problems) + ".", "#F38BA8");
            return null;
        }
        room.Light = next;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        if (VpPointList != null) VpPointList.SelectedIndex = next.Points.Count - 1;
        RefreshRoomPanel();
        UpdateStatus($"Luz pontual {next.Points.Count} ({preset}) na sala {room.Id}: ajuste a posição e o alcance; ligue a Prévia PS1 para ver.");
        return room.Light.Points[^1];
    }

    internal bool RemovePointLight(int index)
    {
        if (ViewportRoom is not { } room || index < 0 || index >= room.Light.Points.Count) return false;
        WorldLightDef next = room.Light.Clone();
        next.Points.RemoveAt(index);
        room.Light = next;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"Luz pontual {index + 1} removida da sala {room.Id}.");
        return true;
    }

    /// <summary>Aplica os campos da luz escolhida (posição em metros, alcance em metros, cor R G B em %). Inválido: recusa.</summary>
    internal bool ApplyPointFields()
    {
        if (_syncingRoomUi || ViewportRoom is not { } room || SelectedPointIndex < 0 || SelectedPointIndex >= room.Light.Points.Count) return false;
        static float[]? Nums(TextBox? b, int n)
        {
            string[] parts = (b?.Text ?? string.Empty).Replace(',', '.').Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != n) return null;
            var v = new float[n];
            for (int i = 0; i < n; i++) if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            return v;
        }
        float[]? pos = Nums(VpPointPos, 3), rad = Nums(VpPointRadius, 1), col = Nums(VpPointColor, 3);
        var p = new PointLightDef
        {
            Position = pos ?? [],
            Radius = rad?[0] ?? float.NaN,
            Color = col?.Select(x => (int)MathF.Round(x)).ToArray() ?? [],
            // DS12 (20/11/2026): a lâmpada que o script apaga; antes mudar a posição, o alcance ou a cor a voltava a fixa
            Ligavel = VpPointLigavel?.IsChecked == true,
        };
        if (p.Validate() is { Count: > 0 } problems)
        {
            UpdateStatus($"✖ Luz pontual {SelectedPointIndex + 1}: " + string.Join("; ", problems) + ".", "#F38BA8");
            RefreshRoomPanel();
            return false;
        }
        PointLightDef old = room.Light.Points[SelectedPointIndex];
        if (old.Position.SequenceEqual(p.Position) && Math.Abs(old.Radius - p.Radius) < 1e-4f && old.Color.SequenceEqual(p.Color) && old.Ligavel == p.Ligavel) return true;
        SetPoint(room, SelectedPointIndex, p);
        return true;
    }

    private void SetPoint(RoomGraphNode room, int index, PointLightDef p)
    {
        WorldLightDef next = room.Light.Clone();
        next.Points[index] = p;
        room.Light = next;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus($"Luz pontual {index + 1} da sala {room.Id}: {PointName(p)} (a Prévia PS1 mostra como no jogo).");
    }

    private void OnPointSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_syncingRoomUi) RefreshRoomPanel();
    }

    private void OnPointAddClick(object? sender, RoutedEventArgs e) =>
        AddPointLight(VpPointPreset is { SelectedIndex: >= 0 } c ? PointLightDef.Presets[c.SelectedIndex].Name : PointLightDef.Presets[0].Name);

    private void OnPointRemoveClick(object? sender, RoutedEventArgs e) => RemovePointLight(SelectedPointIndex);

    private void OnPointFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyPointFields();
    }

    private void OnPointFieldLostFocus(object? sender, RoutedEventArgs e) => ApplyPointFields();

    private void OnPointLigavelClick(object? sender, RoutedEventArgs e) => ApplyPointFields();
}
