using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Girar os selecionados por graus (painel de propriedades do Viewport): eixo X/Y/Z, uma caixa de 0 a 360° que põe
/// todos os selecionados no ângulo digitado e botões −1°/+1° (e −90°/+90°) que somam a cada clique. Paredes, garrafas,
/// móveis, personagens: tudo o que estiver selecionado gira em volta do próprio centro, com desfazer
/// (SceneDocument.RotateSelected). No padrão MVVM (T11.2): a tela é Views/RotatePanel.axaml e a regra é o
/// RotateViewModel; aqui só fica a ligação com a cena da janela.
/// </summary>
public partial class MainWindow
{
    internal RotateViewModel? RotateVm { get; private set; }

    internal int RotateAxis
    {
        get => RotateVm?.AxisIndex ?? 1;
        set
        {
            if (RotateVm != null) RotateVm.AxisIndex = Math.Clamp(value, 0, 2);
        }
    }

    internal decimal RotateBoxValue => RotateVm?.Angle ?? 0;

    private void InitRotateBox()
    {
        if (VpRotateHost == null || RotateVm != null) return;
        RotateVm = new RotateViewModel(
            (axis, deg, absolute) => Scene.RotateSelected(axis, deg, absolute),
            () =>
            {
                var sel = Scene.SelectedObjects.ToList();
                var shown = Scene.Active is { } a && Scene.IsSelected(a.Id) ? a : sel.FirstOrDefault();
                return (sel.Count, shown?.RotationDegrees);
            },
            msg => UpdateStatus(msg, "#A6E3A1"));
        VpRotateHost.Child = new RotatePanel { DataContext = RotateVm };
    }

    /// <summary>Gira os selecionados (absoluto: todos no ângulo; senão soma). Devolve quantos giraram.</summary>
    internal int RotateSelection(float degrees, bool absolute) => RotateVm?.Rotate(degrees, absolute) ?? 0;

    private void RefreshRotateBox() => RotateVm?.Refresh();
}
