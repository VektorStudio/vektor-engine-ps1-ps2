using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba 📜 Scripts: o eventos.ps1s do projeto (a linguagem de eventos da VM do PS1) num editor de texto, com a
/// referência dos comandos e a compilação na hora de salvar (erros com o número da linha; com erro não grava).
/// No padrão MVVM (DT-82): a tela é Views/ScriptsPanel.axaml e a regra é o ScriptsViewModel; aqui só fica a ligação
/// com a janela.
/// </summary>
public partial class MainWindow
{
    internal ScriptsViewModel? ScriptsVm { get; private set; }

    internal string ScriptEditorText => ScriptsVm?.Texto ?? string.Empty;

    internal string ScriptStatusText => ScriptsVm?.Status ?? string.Empty;

    private void InitScriptsTab()
    {
        if (ScriptsHost == null || ScriptsVm != null) return;
        ScriptsVm = new ScriptsViewModel(() => ProjectContext.ProjectDir);
        ScriptsHost.Child = new ScriptsPanel { DataContext = ScriptsVm };
    }

    private void LoadScripts() => ScriptsVm?.Load();

    /// <summary>Compila; sem erro, grava o eventos.ps1s e o src/scripts_data.c. Devolve false (e mostra os erros) se não compila.</summary>
    internal bool SaveScripts(string text) => ScriptsVm?.Save(text) ?? false;
}
