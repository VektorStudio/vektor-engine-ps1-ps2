using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 🧠 IA: a IA de cada personagem em script (ia/&lt;nome&gt;.ps1ia, linguagem do AiCompiler), com a referência das
/// funções e ações, a compilação ao salvar (erros com a linha) e um simulador: o que o inimigo sente (distância,
/// ângulo, se vê, vida, se a animação acabou) e um quadro de 100 ms por clique, mostrando o estado e a decisão — a
/// mesma VM que o jogo roda (o AIVMTEST confere). No padrão MVVM (T11.2): a tela é Views/AiPanel.axaml e a regra é o
/// AiScriptViewModel; aqui só fica a ligação com a janela.
/// </summary>
public partial class MainWindow
{
    internal AiScriptViewModel? AiVm { get; private set; }

    internal string AiEditorText
    {
        get => AiVm?.Script ?? string.Empty;
        set
        {
            if (AiVm != null) AiVm.Script = value;
        }
    }

    internal string AiStatusText => AiVm?.Status ?? string.Empty;

    internal string AiSimulationText => AiVm?.SimOutput ?? string.Empty;

    internal IReadOnlyList<string> AiCharacters => AiVm?.Characters ?? (IReadOnlyList<string>)[];

    private void InitAiTab()
    {
        if (AiHost == null || AiVm != null) return;
        AiVm = new AiScriptViewModel(() => ProjectContext.ProjectDir);
        AiHost.Child = new AiPanel { DataContext = AiVm };
        if (IaGrafoPs1Host != null)
        {
            var grafo = new Ps1Engine.Studio.Views.IaDialogoGrafoPanel(ProjectContext.ProjectDir, iniciarPs1: true);
            grafo.StatusMudou += s => { if (s.Length > 0) UpdateStatus(s); };
            IaGrafoPs1Host.Child = grafo;
        }
    }

    /// <summary>Compila; sem erro, grava ia/&lt;nome&gt;.ps1ia e o src/ai_data.c. O personagem precisa ser o escolhido.</summary>
    internal bool SaveAiScript(string text) => AiVm?.SaveScript(text) ?? false;

    /// <summary>Um quadro de 100 ms com o que está nos campos. Devolve o texto mostrado.</summary>
    internal string StepAiSimulation() => AiVm?.Step() ?? string.Empty;

    internal void SetAiSense(double distMeters, int angle, bool sees, int health, int healthMax)
    {
        if (AiVm == null) return;
        AiVm.Dist = (decimal)distMeters;
        AiVm.Angle = angle;
        AiVm.Sees = sees;
        AiVm.Health = health;
        AiVm.HealthMax = healthMax;
    }

    internal void SelectAiCharacter(string name)
    {
        if (AiVm != null) AiVm.SelectedCharacter = name;
    }
}
