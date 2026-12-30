using Ps1Engine.Core.World;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio;

/// <summary>
/// Game Director, submódulo 3: Estrutura do jogo. O menu de título e para onde cada botão leva, a sala e a posição do
/// Novo jogo e as salas do projeto com as portas (Views/GameStructurePanel + ViewModels/GameStructureViewModel, MVVM).
/// Aqui só fica a ligação com a janela. Antes este submódulo era "Cenários & Triggers": salas inventadas e gatilhos
/// globais que o jogo carregava em qualquer sala; saiu em 2026-10 (ver docs/ESTRUTURA_DO_JOGO.md).
/// </summary>
public partial class MainWindow
{
    internal GameStructureViewModel? StructureVm { get; private set; }

    private void InitGameDirectorWorld()
    {
        if (StructurePanel == null || StructureVm != null) return;
        StructureVm = new GameStructureViewModel(() => ProjectContext.ProjectDir, CurrentWorldForStructure, () => GameFlow, SaveGameFlow, OpenRoomFromStructure);
        StructurePanel.DataContext = StructureVm;
    }

    /// <summary>O mundo como está no Studio (o grafo, que vai para o rooms.json), ou o rooms.json se o grafo ainda não abriu.</summary>
    private WorldFile? CurrentWorldForStructure() => _roomNodes.Count > 0 ? WorldFromGraph() : WorldFile.TryLoad(ProjectContext.ProjectDir);

    private void OpenRoomFromStructure(uint id)
    {
        SwitchViewportRoom(id);
        AbrirAba(ViewportTab);
        AppendLog($"🗺️ [ESTRUTURA] sala {id} aberta no Viewport 3D.");
    }
}
