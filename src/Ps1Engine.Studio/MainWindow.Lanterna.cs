using Avalonia.Controls;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Lanterna do jogador (Roteiro do jogo): ligar no jogo, começar acesa, alcance, abertura do cone e cor. Grava no
/// game_flow.json com a validação do roteiro. No jogo, a ação "Lanterna" (L2 por padrão, aba Controles) acende e apaga.
/// Primeira parte do Studio no padrão MVVM (T11.2): a tela é Views/FlashlightPanel.axaml e a regra é o
/// FlashlightViewModel; aqui só fica a ligação com a janela.
/// </summary>
public partial class MainWindow
{
    internal FlashlightViewModel? FlashVm { get; private set; }

    /// <summary>FR3 (20/11/2026): a sub-aba 🧰 Ferramentas do jogo (montada no construtor da janela).</summary>
    internal Views.Ps1FerramentasPanel? FerramentasPanel { get; private set; }

    private void InitFlashPanel()
    {
        if (FlowEndingLinesBox?.Parent is not Panel host || FlashVm != null) return;
        FlashVm = new FlashlightViewModel(() => GameFlow, SaveGameFlow);
        host.Children.Add(new FlashlightPanel { DataContext = FlashVm });
    }

    private void RefreshFlashPanel() => FlashVm?.Load();

    /// <summary>Grava o que está no painel (com a validação do roteiro). Devolve false se recusou.</summary>
    internal bool ApplyFlashPanel() => FlashVm?.Apply() ?? false;

    internal void SetFlashPanel(bool enabled, double range, int angle) => FlashVm?.Set(enabled, range, angle);
}
