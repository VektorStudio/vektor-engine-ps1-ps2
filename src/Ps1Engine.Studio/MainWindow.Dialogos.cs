using Avalonia.Controls;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

public partial class MainWindow
{
    private DialogoTreePanel? _dialogoPanel;

    private void InitDialogosTab()
    {
        if (DialogosHost == null || _dialogoPanel != null) return;
        _dialogoPanel = new DialogoTreePanel();
        _dialogoPanel.AoSalvarESincronizar = arq =>
        {
            string proj = ProjectContext.ProjectDir;
            if (string.IsNullOrWhiteSpace(proj) || !Directory.Exists(proj)) return;
            arq.Save(proj);
            ArvoreDialogo.SincronizarNoEventosPs1s(proj, arq);
            _dialogoPanel.MostrarStatus("✔ dialogos.json salvo e sincronizado em eventos.ps1s!");
            AppendLog($"💬 Diálogos: {arq.Nos.Count} nó(s) salvos e compilados para eventos.ps1s.");
        };
        if (Directory.Exists(ProjectContext.ProjectDir))
            _dialogoPanel.Carregar(DialogoArquivo.LoadOrDefaults(ProjectContext.ProjectDir));
        DialogosHost.Child = _dialogoPanel;
    }
}
