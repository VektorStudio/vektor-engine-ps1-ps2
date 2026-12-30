using Avalonia.Interactivity;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — a tela em 4 vistas do Viewport 3D do PS1 (Ctrl+Alt+Q ou ▦ 4 vistas; a lógica em <see cref="QuatroVistas"/>).</summary>
public partial class MainWindow
{
    private QuatroVistas? _quatro;

    /// <summary>A tela está em 4 vistas.</summary>
    internal bool QuatroVistasLigada => _quatro?.Ligada == true;

    /// <summary>As três vistas fixas (Topo, Frente, Direita), na ordem; vazio fora da tela em 4 vistas.</summary>
    internal IReadOnlyList<Viewport3DControl> VistasFixas => _quatro?.Fixas ?? [];

    private void InitQuatroVistas()
    {
        if (Viewport3D == null) return;
        _quatro = new QuatroVistas(Viewport3D)
        {
            Preparar = v =>
            {
                v.StatusMessage += s => UpdateStatus(s);
                v.AddMenuRequested += p => ShowAddMenu(v, p);
                v.RenameRequested += () => VpObjName?.Focus();
                v.CameraChanged += UpdateViewportButtons;
            },
        };
        _quatro.Status += s => UpdateStatus(s);
        _quatro.Mudou += UpdateViewportButtons;
    }

    private void OnQuatroVistasClick(object? sender, RoutedEventArgs e) => _quatro?.Alternar();

    internal void AlternarQuatroVistas() => _quatro?.Alternar();
}
