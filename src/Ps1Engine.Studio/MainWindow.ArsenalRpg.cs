using Avalonia.Controls;
using Ps1Engine.Core.Gameplay;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

public partial class MainWindow
{
    private ArsenalRpgPanel? _arsenalPanel;

    private void InitArsenalRpgTab()
    {
        if (ArsenalRpgHost == null || _arsenalPanel != null) return;
        _arsenalPanel = new ArsenalRpgPanel();
        _arsenalPanel.AoSalvar = dados =>
        {
            string proj = ProjectContext.ProjectDir;
            if (string.IsNullOrWhiteSpace(proj) || !Directory.Exists(proj)) return;
            dados.Save(proj);
            ArsenalBuildResult r = ArsenalCodegen.BuildIfPresent(proj);
            _arsenalPanel.MostrarStatus(r.Ok ? "✔ Salvo e gerado src/arsenal_data.c!" : "✖ " + string.Join("; ", r.Problems));
            foreach (string l in r.Log) AppendLog("⚔ " + l);
        };
        if (Directory.Exists(ProjectContext.ProjectDir))
            _arsenalPanel.Carregar(ArsenalFile.LoadOrDefaults(ProjectContext.ProjectDir));
        ArsenalRpgHost.Child = _arsenalPanel;
    }
}
