using Ps1Engine.Core.World;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 🎭 Sprites (22/10): os sprites 2D do projeto sem a linha de comando. A tela é Views/SpritesPanel.axaml e a regra é
/// o SpritesViewModel; aqui só fica a ligação com a janela: as salas abertas no grafo (pôr o sprite numa sala passa por
/// elas, que regravam o rooms.json) e o reler ao abrir a aba.
/// </summary>
public partial class MainWindow
{
    internal SpritesViewModel? SpritesVm { get; private set; }

    internal SpritesPanel? SpritesPanelView { get; private set; }

    private void InitSpritesTab()
    {
        if (SpritesHost == null || SpritesVm != null) return;
        SpritesVm = new SpritesViewModel(() => ProjectContext.ProjectDir)
        {
            SalasDoJogo = () => _roomNodes.Count == 0 ? [] : [.. _roomNodes.Select(n => (n.Id, n.Name, n.Sprites))],
            SalasMudaram = () =>
            {
                WriteWorldFile();
                AppendLog("🎭 Sprites das salas gravados no rooms.json.");
            },
        };
        SpritesPanelView = new SpritesPanel { DataContext = SpritesVm };
        SpritesHost.Child = SpritesPanelView;
        if (SpritesTab != null)
        {
            SpritesTab.PropertyChanged += (_, e) =>
            {
                if (e.Property == Avalonia.Controls.TabItem.IsSelectedProperty && SpritesTab.IsSelected) AbrirSprites();
            };
        }
    }

    /// <summary>Relê os sprites e as salas (ao abrir a aba).</summary>
    internal void AbrirSprites()
    {
        SpritesVm?.Ler();
        SpritesVm?.LerSalas();
    }
}
