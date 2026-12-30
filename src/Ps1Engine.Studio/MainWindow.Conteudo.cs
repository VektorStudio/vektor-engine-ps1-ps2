using Avalonia.Controls;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Studio;

/// <summary>CT1 a CT3 (28/11/2026): a sub-aba 📦 Conteúdo do ⚙ Projeto (<see cref="Views.ConteudoPanel"/>) no Studio do PS1.</summary>
public partial class MainWindow
{
    public Views.ConteudoPanel? ConteudoPainel { get; private set; }
    public Views.CockpitConsolePanel? CockpitPainel { get; private set; }

    private void InitConteudoTab()
    {
        ConteudoPainel = new Views.ConteudoPanel(() => ProjectContext.ProjectDir, IrParaIa, modoLite: false);
        ConteudoHost.Content = ConteudoPainel;
        ConteudoTab.PropertyChanged += (_, e) =>
        {
            if (e.Property == TabItem.IsSelectedProperty && ConteudoTab.IsSelected) ConteudoPainel.Ler();
        };

        CockpitPainel = new Views.CockpitConsolePanel(
            Ps1Engine.Core.Common.PlataformaConsole.Ps1,
            () => ProjectContext.ProjectDir,
            () => ProjectContext.WorkspaceRoot,
            NavegarDoCockpitPs1,
            () => UpdateStatus("✔ Perfil de silício PS1 aplicado ao projeto."));
        CockpitPs1Host.Content = CockpitPainel;
        CockpitPs1Tab.PropertyChanged += (_, e) =>
        {
            if (e.Property == TabItem.IsSelectedProperty && CockpitPs1Tab.IsSelected) CockpitPainel.Atualizar();
        };
    }

    private void OnOpenCockpitPs1Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        MainTabControl.SelectedItem = EtapaProjeto;
        EtapaProjetoSubTabs.SelectedItem = CockpitPs1Tab;
        CockpitPainel?.Atualizar();
    }

    private void NavegarDoCockpitPs1(string destino)
    {
        switch (destino)
        {
            case "vram":
                EtapaTestar.IsSelected = true;
                VramTab.IsSelected = true;
                break;
            case "sons":
                EtapaSom.IsSelected = true;
                break;
            case "mundo":
                EtapaMundo.IsSelected = true;
                break;
            case "jogar":
            case "build":
                EtapaTestar.IsSelected = true;
                PlayTab.IsSelected = true;
                break;
            case "diagnostico":
                new Views.LiteDiagnosticoWindow(
                    false,
                    Ps1Engine.Core.Build.AtualizarEngine.LiteHomePs1(),
                    ProjectContext.WorkspaceRoot ?? AppContext.BaseDirectory).Show(this);
                break;
            case "preferencias":
                OnPreferencesClick(this, new Avalonia.Interactivity.RoutedEventArgs());
                break;
            default:
                EtapaProjeto.IsSelected = true;
                break;
        }
    }

    /// <summary>"Gerar pela IA": a esteira com o pedido escrito, ou a etapa do som (o pedido fica na área de transferência).</summary>
    private void IrParaIa(RotaIa rota, ItemConteudo item, string pedido)
    {
        if (rota == RotaIa.Esteira && IaVm != null)
        {
            IaVm.Pedido = pedido;
            IaVm.Nome = item.Nome;
            IaVm.TipoIndex = (int)(item.Tipo switch
            {
                TipoConteudo.Personagem => IaTipo.Personagem,
                TipoConteudo.Item => IaTipo.Item,
                _ => IaTipo.Objeto,
            });
            EtapaModelos.IsSelected = true;
            IaTab.IsSelected = true;
        }
        else if (rota is RotaIa.Efeito or RotaIa.Musica) EtapaSom.IsSelected = true;
    }
}
