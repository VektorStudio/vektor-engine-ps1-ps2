using Avalonia.Controls;
using Ps1Engine.Core.Hud;
using Ps1Engine.Studio.Views;

namespace Ps1Engine.Studio;

public partial class MainWindow
{
    private HudEditorPanel? _hudEditorPanel;

    private void InitHudEditorTab()
    {
        if (HudEditorHost == null || _hudEditorPanel != null) return;
        _hudEditorPanel = new HudEditorPanel();
        _hudEditorPanel.AoSalvar = hud =>
        {
            string proj = ProjectContext.ProjectDir;
            if (string.IsNullOrWhiteSpace(proj) || !Directory.Exists(proj)) return;
            hud.Save(proj);
            HudBuildResult r = GameHud.Build(proj);
            _hudEditorPanel.MostrarStatus(r.Ok ? "✔ hud.json salvo e gerado src/hud_data.c!" : "✖ " + string.Join("; ", r.Problems));
            foreach (string l in r.Log) AppendLog("🎛 " + l);
        };
        if (Directory.Exists(ProjectContext.ProjectDir))
            _hudEditorPanel.Carregar(HudFile.LoadOrDefaults(ProjectContext.ProjectDir));
        HudEditorHost.Child = _hudEditorPanel;
    }
}
