using Ps1Engine.Core.Producao;

namespace Ps1Engine.Studio.Views;

/// <summary>CT1 a CT3 (28/11/2026): a sub-aba 📦 Conteúdo do ⚙ Projeto (<see cref="ConteudoPanel"/>) na janela do PS2.</summary>
public partial class Ps2Window
{
    public ConteudoPanel? ConteudoPainel { get; private set; }

    private void IniciarConteudo(string pasta)
    {
        ConteudoPainel = new ConteudoPanel(() => pasta, IrParaIa, modoLite: false);
        ConteudoHost.Content = ConteudoPainel;
        AbaConteudo.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Controls.TabItem.IsSelectedProperty && AbaConteudo.IsSelected) ConteudoPainel.Ler();
        };
    }

    /// <summary>"Gerar pela IA": a esteira com o pedido escrito, ou a aba do som (o pedido fica na área de transferência).</summary>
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
            Abas.SelectedItem = AbaModelos;
            AbasModelos.SelectedItem = AbaCriarIa;
        }
        else if (rota is RotaIa.Efeito or RotaIa.Musica) Abas.SelectedItem = AbaSom;
    }
}
