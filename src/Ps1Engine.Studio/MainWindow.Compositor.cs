using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 🎼 Compositor (22/10): compor a música do jogo no Studio. A tela é Views/CompositorPanel.axaml e a regra é o
/// CompositorViewModel; aqui só fica a ligação com a janela: o tocador do Windows (o mesmo das vozes) e a aba 🎵 Músicas,
/// que guarda o music.json na memória e relê quando o compositor põe uma faixa (senão a próxima mudança dela apagaria a
/// faixa nova).
/// </summary>
public partial class MainWindow
{
    internal CompositorViewModel? CompositorVm { get; private set; }

    private void InitCompositorTab()
    {
        if (CompositorHost == null || CompositorVm != null) return;
        CompositorVm = new CompositorViewModel(() => ProjectContext.ProjectDir);
        CompositorVm.Tocar += wav =>
        {
            if (wav != null)
            {
                PlayWav(wav);
            }
            else
            {
                PararSom();
            }
        };
        CompositorVm.NoJogo += id =>
        {
            _musicProject = null; // relê o music.json
            RefreshMusicTab();
            AppendLog($"🎼 A música composta entrou no jogo (faixa {id} do music.json).");
        };
        CompositorHost.Child = new CompositorPanel { DataContext = CompositorVm };
        if (CompositorTab != null)
        {
            CompositorTab.PropertyChanged += (_, e) =>
            {
                if (e.Property == Avalonia.Controls.TabItem.IsSelectedProperty && CompositorTab.IsSelected) CompositorVm.Ler();
            };
        }
    }
}
