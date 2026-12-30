using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// 🧭 Navegação: a grade dos inimigos (NavLevels, a mesma conta do nav.c do jogo) sobre a sala aberta: as células onde
/// ninguém fica em pé em vermelho, e os lugares em pé acima do chão por andar (degraus e 1º nível em azul, 2º em verde,
/// 3º em amarelo), na altura deles. O seletor escolhe o andar. Muda junto com os objetos (as caixas de colisão).
/// </summary>
public partial class MainWindow
{
    private bool _showNav;
    private const string NavTag = "🧭";

    internal static readonly string[] NavLevelNames = ["Todos os andares", "Térreo (e degraus)", "1º piso de cima", "2º piso de cima"];

    private static readonly string[] NavLevelColors = ["#89B4FA", "#A6E3A1", "#F9E2AF"];

    internal NavLevels? LastNavGrid { get; private set; }

    private void OnToggleNavClick(object? sender, RoutedEventArgs e) => SetShowNav(!_showNav);

    private void OnNavLevelChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_showNav) RefreshNavOverlays();
    }

    internal void SetShowNav(bool on)
    {
        _showNav = on;
        if (BtnVpNav != null)
        {
            BtnVpNav.Background = Tema.Pincel(on ? "#F38BA8" : "#313244");
            BtnVpNav.Foreground = Tema.Pincel(on ? "#11111B" : "#CDD6F4");
        }
        if (VpNavLevel != null)
        {
            VpNavLevel.ItemsSource ??= NavLevelNames;
            if (VpNavLevel.SelectedIndex < 0) VpNavLevel.SelectedIndex = 0;
            VpNavLevel.IsVisible = on;
        }
        RefreshNavOverlays();
        if (on && LastNavGrid is { } g)
        {
            string levels = g.UsedLevels == 1 ? "sala sem pisos: só o chão"
                : $"lugares em pé por nível: {g.NodesAtLevel(0)} / {g.NodesAtLevel(1)} / {g.NodesAtLevel(2)}";
            UpdateStatus($"🧭 Navegação: grade {g.Width}x{g.Height} de {g.CellSize / 1024.0:0.##} m, {g.BlockedCount} célula(s) bloqueada(s) (vermelho); {levels}. " +
                         "Os inimigos contornam e sobem as escadas até o jogador.");
        }
    }

    internal void RefreshNavOverlays()
    {
        if (Viewport3D == null) return;
        Viewport3D.Overlays.RemoveAll(o => o.Label.StartsWith(NavTag, StringComparison.Ordinal));
        LastNavGrid = null;
        WorldRoomDef? def = ViewportRoom is { } room ? WorldFromGraph().Rooms.FirstOrDefault(r => r.Id == room.Id) : null;
        if (!_showNav || def?.BoundsMin is not { Length: 3 } mn || def.BoundsMax is not { Length: 3 } mx)
        {
            Viewport3D.InvalidateVisual();
            return;
        }
        // as mesmas caixas, em unidades, que o build exporta (com o bit de piso)
        List<RoomColliderExport> boxes = [.. CurrentColliders().Select(b => WorldBuilder.ExportBox(b))];
        NavLevels g = NavLevels.Build(WorldBuilder.ToUnits(mn[0]), WorldBuilder.ToUnits(mn[2]), WorldBuilder.ToUnits(mx[0]), WorldBuilder.ToUnits(mx[2]), boxes);
        LastNavGrid = g;
        int pick = VpNavLevel?.SelectedIndex ?? 0; // 0 = todos; 1..3 = o nível 0..2
        foreach (var (a, b) in g.BlockedRects()) Viewport3D.Overlays.Add(new ViewportOverlay(a, b, Color.Parse("#F38BA8"), NavTag));
        for (int level = 0; level < NavLevels.Levels; level++)
        {
            if (pick > 0 && pick - 1 != level) continue;
            foreach (var (a, b) in g.LevelRects(level)) Viewport3D.Overlays.Add(new ViewportOverlay(a, b, Color.Parse(NavLevelColors[level]), NavTag + " andar"));
        }
        Viewport3D.InvalidateVisual();
    }
}
