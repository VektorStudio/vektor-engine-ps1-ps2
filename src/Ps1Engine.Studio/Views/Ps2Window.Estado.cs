using Avalonia.Controls;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS10 (20/11/2026): o estado do projeto na janela do PS2. A conta do Core (<see cref="Ps2Prontidao"/>) roda fora da
/// interface ao abrir a janela, ao trocar de etapa e ao gravar; o resultado vai para três lugares: o sinal ao lado de
/// cada etapa na coluna (pelo Tag e pela classe da aba, sem mudar o nome dela), a sub-aba 🧭 Estado do projeto e a barra
/// de baixo (o último teste).
/// </summary>
public partial class Ps2Window
{
    /// <summary>A sub-aba 🧭 Estado do projeto.</summary>
    public Ps2EstadoPanel? EstadoPanel { get; private set; }

    /// <summary>A sub-aba 🚀 Cockpit &amp; Realismo (Manual + IA, GI Raytracing PRT, VTPK DMA, Materiais GS e Arenas 32 MB).</summary>
    public CockpitConsolePanel? CockpitPanel { get; private set; }

    /// <summary>A última conta feita (os testes esperam por <see cref="EstadoConferido"/>).</summary>
    public Ps2EstadoProjeto? Estado { get; private set; }

    /// <summary>A conta em andamento.</summary>
    public Task EstadoConferido { get; private set; } = Task.CompletedTask;

    private bool _conferindo;

    private void IniciarEstado(string pasta)
    {
        EstadoPanel = new Ps2EstadoPanel(IrParaAba, () => ConferirEstado(pasta));
        EstadoHost.Content = EstadoPanel;
        CockpitPanel = new CockpitConsolePanel(
            Ps1Engine.Core.Common.PlataformaConsole.Ps2,
            () => pasta,
            () => ProjectContext.WorkspaceRoot,
            IrParaAba,
            () =>
            {
                if (Ps2Projeto.Info(pasta) is { } novoInfo && Vm != null)
                {
                    Vm.TelaIndex = string.Equals(novoInfo.Tela, "16", StringComparison.Ordinal) ? 1 : 0;
                    Vm.Status = "✔ Perfil de silício PS2 aplicado ao projeto.";
                }
                ConferirEstado(pasta);
            });
        CockpitPs2Host.Content = CockpitPanel;
        AbaCockpitPs2.PropertyChanged += (_, ev) =>
        {
            if (ev.Property == TabItem.IsSelectedProperty && AbaCockpitPs2.IsSelected) CockpitPanel.Atualizar();
        };
        Opened += (_, _) => ConferirEstado(pasta);
        Abas.SelectionChanged += (s, e) =>
        {
            if (ReferenceEquals(e.Source, Abas)) ConferirEstado(pasta);
        };
        // ao terminar um trabalho (gravar, compilar, gerar a ISO, mandar ao console) a conta é refeita
        if (Vm != null)
            Vm.PropertyChanged += (_, ev) =>
            {
                if (ev.PropertyName == nameof(ViewModels.Ps2ProjetoViewModel.Ocupado) && !Vm.Ocupado) ConferirEstado(pasta);
            };
    }

    /// <summary>Refaz a conta fora da interface e mostra quando ela termina.</summary>
    public void ConferirEstado(string pasta)
    {
        if (_conferindo) return;
        _conferindo = true;
        EstadoConferido = Task.Run(() =>
        {
            try
            {
                return Ps2Prontidao.Calcular(pasta);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {
                return new Ps2EstadoProjeto(new Dictionary<string, Ps2Sinal>(), [new Ps2Pendencia("AbaProjeto", Ps2Sinal.Erro, "A conferência do projeto falhou: " + e.Message)], null);
            }
        }).ContinueWith(t => Dispatcher.UIThread.InvokeAsync(() =>
        {
            _conferindo = false;
            if (t.IsCompletedSuccessfully) MostrarEstado(t.Result);
        }).GetTask()).Unwrap();
    }

    private void MostrarEstado(Ps2EstadoProjeto e)
    {
        Estado = e;
        EstadoPanel?.Mostrar(e);
        foreach (TabItem aba in Abas.Items.OfType<TabItem>())
        {
            bool tem = aba.Name != null && e.Etapas.ContainsKey(aba.Name);
            Ps2Sinal s = tem ? e.Etapas[aba.Name!] : Ps2Sinal.Opcional;
            aba.Tag = tem && s != Ps2Sinal.Opcional ? Ps2Prontidao.Simbolo(s) : null;
            aba.Classes.Set("sinal-feito", tem && s == Ps2Sinal.Feito);
            aba.Classes.Set("sinal-falta", tem && s == Ps2Sinal.Falta);
            aba.Classes.Set("sinal-erro", tem && s == Ps2Sinal.Erro);
        }
        UltimoTesteText.Text = "📡 " + Ps2EstadoPanel.TextoDoTeste(e.UltimoTeste);
    }

    /// <summary>Abre a etapa pelo nome da aba (o "Ir →" de cada linha).</summary>
    private void IrParaAba(string nome)
    {
        if (nome == "AbaHardware")
        {
            Abas.SelectedItem = AbaTestar;
            AbasTestar.SelectedItem = AbaHardware;
            return;
        }
        if (this.FindControl<TabItem>(nome) is { } aba) Abas.SelectedItem = aba;
    }

    private void OnCockpitTopoClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Abas.SelectedItem = AbaProjeto;
        AbaCockpitPs2.IsSelected = true;
        CockpitPanel?.Atualizar();
    }
}
