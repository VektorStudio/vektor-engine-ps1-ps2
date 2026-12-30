using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Core.World;

/// <summary>Uma sala vista da estrutura do jogo: a cena dela, para onde as portas levam e se dá para chegar nela.</summary>
public sealed record StructureRoom(uint Id, string Name, string Scene, bool SceneExists, IReadOnlyList<uint> DoorsTo, bool Reachable, bool IsStart, bool IsEnding);

/// <summary>Um botão do menu de título e para onde ele leva no jogo.</summary>
public sealed record StructureMenuItem(string Label, TitleMenuActionKind Action, string Destination);

/// <summary>Resultado da <see cref="GameStructure.Analyze"/>: salas, menu, a sala do Novo jogo, problemas e avisos.</summary>
public sealed record GameStructureReport(
    IReadOnlyList<StructureRoom> Rooms,
    IReadOnlyList<StructureMenuItem> Menu,
    uint StartRoom,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Estrutura do jogo (Game Director, submódulo 3): junta o menu de título (<c>src/title_menu_data.c</c>), o roteiro
/// (<c>game_flow.json</c>) e o mundo (<c>rooms.json</c>) e diz o que cada botão do menu faz no jogo, onde o Novo jogo
/// começa, quais salas existem, para onde as portas levam e o que está errado. Os destinos descrevem o que o
/// <c>main.c</c> do jogo faz (ProcessTitleMenuAction); o gate "estrutura" confere no emulador.
/// </summary>
public static class GameStructure
{
    public const string MenuSource = "src/title_menu_data.c";

    private static readonly string[] s_cActions =
        ["TITLE_MENU_ACTION_NEW_GAME", "TITLE_MENU_ACTION_LOAD_GAME", "TITLE_MENU_ACTION_OPTIONS", "TITLE_MENU_ACTION_CREDITS", "TITLE_MENU_ACTION_EXIT", "TITLE_MENU_ACTION_SOUND_TEST"];

    private static readonly Regex s_button = new(
        "\\{\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*,\\s*(TITLE_MENU_ACTION_[A-Z_]+)\\s*,\\s*(-?\\d+)\\s*,\\s*(-?\\d+)\\s*,\\s*(-?\\d+)\\s*\\}",
        RegexOptions.CultureInvariant);

    /// <summary>Os botões do <c>title_menu_data.c</c> (o que o jogo compila). Lista vazia se o arquivo não existe.</summary>
    public static List<TitleMenuButton> ReadMenu(string projectDir)
    {
        string p = Path.Combine(projectDir, "src", "title_menu_data.c");
        return File.Exists(p) ? ParseMenu(File.ReadAllText(p)) : [];
    }

    public static List<TitleMenuButton> ParseMenu(string cSource)
    {
        var list = new List<TitleMenuButton>();
        foreach (Match m in s_button.Matches(cSource ?? string.Empty))
        {
            int a = Array.IndexOf(s_cActions, m.Groups[2].Value);
            if (a < 0) continue;
            list.Add(new TitleMenuButton(m.Groups[1].Value.Replace("\\\"", "\"", StringComparison.Ordinal), (TitleMenuActionKind)a,
                int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture)));
        }
        return list;
    }

    /// <summary>A sala do Novo jogo como o jogo escolhe (StartRoomId no main.c): a do roteiro se existir, senão a primeira.</summary>
    public static uint EffectiveStartRoom(WorldFile world, GameFlowDef flow)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(flow);
        if (flow.StartRoom != 0 && world.Rooms.Any(r => r.Id == flow.StartRoom)) return flow.StartRoom;
        return world.Rooms.Count > 0 ? world.Rooms[0].Id : 0;
    }

    /// <summary>O que a tela de Opções mostra (os itens ligados no roteiro, na ordem).</summary>
    public static string OptionsDestination(GameOptionsDef o)
    {
        ArgumentNullException.ThrowIfNull(o);
        List<string> names = GameOptionsDef.Items.Where(i => o.Show.Contains(i.Id)).Select(i => i.Name.ToLowerInvariant()).ToList();
        return names.Count == 0 ? "a tela de Opções, só com \"Voltar\" (nenhum item ligado)" : "a tela de Opções: " + string.Join(", ", names);
    }

    public static GameStructureReport Analyze(string projectDir, WorldFile world, GameFlowDef flow, IReadOnlyList<TitleMenuButton> menu)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(menu);
        var problems = new List<string>();
        var warnings = new List<string>();
        var ids = world.Rooms.Select(r => r.Id).ToHashSet();
        uint start = EffectiveStartRoom(world, flow);

        if (world.Rooms.Count == 0) problems.Add("o projeto não tem salas (rooms.json): o Novo jogo não tem onde começar");
        if (flow.StartRoom != 0 && !ids.Contains(flow.StartRoom)) problems.Add($"a sala inicial do roteiro ({flow.StartRoom}) não existe no rooms.json");
        if (flow.EndingRoom != 0 && !ids.Contains(flow.EndingRoom)) problems.Add($"a sala do final ({flow.EndingRoom}) não existe no rooms.json");
        foreach (WorldPortalDef p in world.Portals)
        {
            if (!ids.Contains(p.From)) problems.Add($"porta da sala {p.From} (que não existe) para a sala {p.To}");
            else if (!ids.Contains(p.To)) problems.Add($"porta da sala {p.From} para a sala {p.To}, que não existe");
        }

        // salas que dá para alcançar andando pelas portas a partir da inicial
        var reach = new HashSet<uint>();
        if (start != 0)
        {
            var queue = new Queue<uint>([start]);
            reach.Add(start);
            while (queue.Count > 0)
            {
                uint at = queue.Dequeue();
                foreach (WorldPortalDef p in world.Portals.Where(p => p.From == at && ids.Contains(p.To)))
                {
                    if (reach.Add(p.To)) queue.Enqueue(p.To);
                }
            }
        }

        var rooms = new List<StructureRoom>();
        foreach (WorldRoomDef r in world.Rooms)
        {
            string scene = string.IsNullOrEmpty(r.Scene) ? WorldRoomDef.DefaultScenePath(r.Id) : r.Scene;
            bool exists = File.Exists(Path.Combine(projectDir, scene));
            if (!exists) problems.Add($"sala {r.Id} \"{r.Name}\": a cena {scene} não existe (abra a sala no Viewport e monte a geometria)");
            bool reachable = reach.Contains(r.Id);
            if (!reachable && start != 0) warnings.Add($"sala {r.Id} \"{r.Name}\": nenhuma porta leva até ela a partir da sala inicial ({start})");
            List<uint> doors = world.Portals.Where(p => p.From == r.Id).Select(p => p.To).Distinct().ToList();
            rooms.Add(new StructureRoom(r.Id, r.Name, scene, exists, doors, reachable, r.Id == start, flow.EndingRoom != 0 && r.Id == flow.EndingRoom));
        }
        if (flow.EndingRoom != 0 && ids.Contains(flow.EndingRoom) && !reach.Contains(flow.EndingRoom))
        {
            warnings.Add($"o final fica na sala {flow.EndingRoom}, que não dá para alcançar a partir da sala inicial: o jogo não termina");
        }

        var items = new List<StructureMenuItem>();
        if (menu.Count == 0) problems.Add($"o menu de título ainda não foi gerado ({MenuSource}): use o submódulo 2 (Menu Título)");
        else if (menu.All(b => b.Action != TitleMenuActionKind.NewGame)) problems.Add("o menu não tem \"Novo jogo\": não dá para começar o jogo");
        string startName = world.Rooms.FirstOrDefault(r => r.Id == start)?.Name ?? "?";
        float[] pos = flow.StartPosition is { Length: 3 } sp ? sp : [0, 0, 8];
        foreach (TitleMenuButton b in menu)
        {
            string dest = b.Action switch
            {
                TitleMenuActionKind.NewGame => string.Create(CultureInfo.InvariantCulture,
                    $"começa na sala {start} \"{startName}\", na posição ({pos[0]:0.##}; {pos[1]:0.##}; {pos[2]:0.##}) m{(flow.StartRoom == 0 ? " (a primeira da lista: nenhuma sala inicial escolhida)" : "")}"),
                TitleMenuActionKind.LoadGame => "o save do cartão (porta 1): a sala, a posição, a vida e os itens salvos. Sem save, o botão fica apagado e não faz nada",
                TitleMenuActionKind.Options => OptionsDestination(flow.OptionsScreen ?? new GameOptionsDef()),
                TitleMenuActionKind.Credits => "os créditos (submódulo 4) e depois volta ao menu",
                TitleMenuActionKind.Exit => "volta à tela de início (o jogo não desliga o PS1)",
                TitleMenuActionKind.SoundTest => "a sala de som: ouvir as músicas do music.json",
                _ => "?",
            };
            items.Add(new StructureMenuItem(b.Label, b.Action, dest));
        }
        return new GameStructureReport(rooms, items, start, problems, warnings);
    }
}
