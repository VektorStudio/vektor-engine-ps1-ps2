using Avalonia.Interactivity;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

/// <summary>
/// O 🎙 editor de som (22/10), aberto pelo File e pela aba 🔊 Sons. A janela é Views/EditorSomWindow.axaml e a regra é o
/// EditorSomViewModel; aqui só fica a ligação: ao salvar, a aba 🔊 Sons relê a lista (o som aparece como ia:nome.wav).
/// </summary>
public partial class MainWindow
{
    private void OnEditorSomClick(object? sender, RoutedEventArgs e) => AbrirEditorSom().Show(this);

    internal EditorSomWindow AbrirEditorSom()
    {
        var vm = new EditorSomViewModel(ProjectContext.ProjectDir, amostra =>
        {
            InitSoundsTab();
            AppendLog($"🎙 Som salvo pelo editor de som: {amostra} (escolha-o para um espaço de som na aba 🔊 Sons).");
        });
        return new EditorSomWindow(vm);
    }
}
