using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 📣 Vitrine (item 9, 23/10): o vídeo vitrine do jogo sem a linha de comando. A tela é Views/VitrinePanel.axaml e a
/// regra é o VitrineViewModel; aqui só a ligação com a janela e o reler ao abrir a aba.
/// </summary>
public partial class MainWindow
{
    internal VitrineViewModel? VitrineVm { get; private set; }

    internal VitrinePanel? VitrinePanelView { get; private set; }

    private void InitVitrineTab()
    {
        if (VitrineHost == null || VitrineVm != null) return;
        VitrineVm = new VitrineViewModel(() => ProjectContext.ProjectDir);
        VitrinePanelView = new VitrinePanel { DataContext = VitrineVm };
        VitrineHost.Child = VitrinePanelView;
        if (VitrineTab != null)
        {
            VitrineTab.PropertyChanged += (_, e) =>
            {
                if (e.Property == Avalonia.Controls.TabItem.IsSelectedProperty && VitrineTab.IsSelected) VitrineVm.Ler();
            };
        }
    }
}
