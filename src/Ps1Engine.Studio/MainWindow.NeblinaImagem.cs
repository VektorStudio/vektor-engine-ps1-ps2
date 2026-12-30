using System.Globalization;
using Avalonia.Controls;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Neblina em imagem da sala (painel da sala no Viewport, abaixo da neblina): liga a camada de textura animada, a
/// mistura com a cena, a cor e o vento. Grava no grafo de salas (rooms.json no F5). A textura é gerada pelo build.
/// No padrão MVVM (T11.2): a tela é Views/FogImagePanel.axaml e a regra é o FogImageViewModel; aqui só fica a ligação
/// com a janela (a sala aberta no Viewport e a gravação no grafo).
/// </summary>
public partial class MainWindow
{
    internal FogImageViewModel? FogImageVm { get; private set; }

    private void InitFogImagePanel()
    {
        if (VpRoomFog?.Parent is not Grid g || g.Parent is not Panel host || FogImageVm != null) return;
        FogImageVm = new FogImageViewModel(() => ViewportRoom is { } r ? r.FogImage ?? new WorldFogImageDef() : null, SaveFogImage);
        host.Children.Insert(host.Children.IndexOf(g) + 1, new FogImagePanel { DataContext = FogImageVm });
    }

    private void RefreshFogImagePanel() => FogImageVm?.Load();

    /// <summary>Valida e grava na sala do Viewport (o grafo e o painel da sala). False se recusou.</summary>
    private bool SaveFogImage(WorldFogImageDef f)
    {
        if (ViewportRoom is not { } room) return false;
        List<string> problems = f.Validate();
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8");
            return false;
        }
        room.FogImage = f;
        SaveRoomGraphsCache();
        RefreshRoomPanel();
        UpdateStatus(f.Enabled
            ? string.Create(CultureInfo.InvariantCulture, $"Neblina em imagem na sala {room.Id}: {FogImageViewModel.BlendNames[(int)f.Blend]}, vento {f.SpeedU:0.#}/{f.SpeedV:0.#} texel/s (o F5 gera a textura e leva para o jogo).")
            : $"Sala {room.Id}: sem neblina em imagem.");
        return true;
    }

    /// <summary>Grava o painel na sala do Viewport. Devolve false se recusou (valor inválido) ou não há sala.</summary>
    internal bool ApplyFogImage() => FogImageVm?.Apply() ?? false;

    internal void SetFogImagePanel(bool on, int blend, double su, double sv) => FogImageVm?.Set(on, blend, su, sv);
}
