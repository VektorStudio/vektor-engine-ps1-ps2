using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Input;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Interações (mensagens e itens), portas trancadas e a ação "Interagir": validação, C gerado e o painel.</summary>
public class InteractionsTests
{
    private static readonly string[] Square = ["QUADRADO"];

    [Fact]
    public void InteractActionIsSquareAndFree()
    {
        GameActionDef a = GameControls.Actions.Single(x => x.Id == "INTERAGIR");
        Assert.Equal(Square, a.DefaultButtons);
        // o mapa padrão continua sem erro (nenhum comando nos mesmos botões de outro)
        Assert.Empty(GameControls.Check(ControlsFile.Defaults()).Errors);
    }

    [Fact]
    public void InteractionValidation()
    {
        Assert.Empty(new WorldInteractionDef { Lines = ["OLA"] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Lines = [] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Lines = ["A", "B", "C", "D"] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Lines = [new string('X', 40)] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 0, Lines = ["CHAVE"] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 17, Lines = ["CHAVE"] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 1, Lines = [""] }.Validate());
        Assert.NotEmpty(new WorldInteractionDef { Min = [1, 0, 1], Max = [0, 0, 0] }.Validate());
    }

    [Fact]
    public void EndingMustBeReachable()
    {
        WorldFile World(byte doorItem, uint keyRoom) => new()
        {
            Rooms =
            [
                new WorldRoomDef { Id = 1, Interactions = keyRoom == 1 ? [new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 1, Lines = ["CHAVE"] }] : [] },
                new WorldRoomDef { Id = 2, Interactions = keyRoom == 2 ? [new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 1, Lines = ["CHAVE"] }] : [] },
            ],
            Portals = [new WorldPortalDef { From = 1, To = 2, RequiresItem = doorItem }],
        };
        var flow = new GameFlowDef { EndingRoom = 2 };
        Assert.Null(WorldBuilder.EndingUnreachable(World(0, 0), flow));  // porta aberta
        Assert.Null(WorldBuilder.EndingUnreachable(World(1, 1), flow));  // a chave está antes da porta
        string? why = WorldBuilder.EndingUnreachable(World(1, 2), flow); // a chave está atrás da porta que ela abre
        Assert.Contains("1->2 (item 1)", why!, StringComparison.Ordinal);
        Assert.Contains("nenhum portal", WorldBuilder.EndingUnreachable(new WorldFile { Rooms = [new WorldRoomDef { Id = 1 }, new WorldRoomDef { Id = 2 }] }, flow)!, StringComparison.Ordinal);
        // 25/10: o item que o script dá conta: em qualquer evento, ou só depois de alcançar a sala do "entrar_sala"
        var dados = Ps1Engine.Core.Scripting.ScriptCompiler.ItensDados("quando interagir 1\n  dar_item 1 12\nquando entrar_sala 2\n  dar_item 3\n");
        Assert.Equal(new List<(uint, byte)> { (0u, 1), (2u, 3) }, dados);
        Assert.Null(WorldBuilder.EndingUnreachable(World(1, 0), flow, dados));
        Assert.NotNull(WorldBuilder.EndingUnreachable(World(1, 0), flow, new List<(uint, byte)> { (2u, 1) })); // o script dá na sala de lá
    }

    [Fact]
    public void ExportWritesInteractionsLocksAndTheItemEntity()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            // o baú da sala 1 vira o item 2 (a mensagem do exemplo continua), e o portal 1 -> 2 pede o item 2
            w.Rooms.Single(r => r.Id == 1).Interactions.Add(new WorldInteractionDef
            {
                Kind = InteractionKind.Item, ItemId = 2, Lines = ["MOEDA DE OURO"], ItemObject = "Bau", Min = [1, -2, 4], Max = [3, 0, 6],
            });
            WorldPortalDef door = w.Portals.Single(p => p.From == 1 && p.To == 2);
            door.RequiresItem = 2;
            door.LockedText = "Está trancada!";
            w.Save(path);
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains("{ \"UM BAU VELHO.\", \"ESTA FECHADO.\", NULL }, 0, 0, 0, 0, 0, 0 },", c, StringComparison.Ordinal);
            Assert.Contains(", 1, 2, 1, 0, { \"MOEDA DE OURO\", NULL, NULL }, 0, 0, 0, 0, 0, 0 },", c, StringComparison.Ordinal);
            Assert.Contains("2, \"Est\\303\\241 trancada!\", {", c, StringComparison.Ordinal); // depois: a abertura da porta sem tela (59a) // UTF-8 (o jogo tira o acento para a BIOS)
            Assert.Matches(@"BAU\.TMD;1"", \{ \{.*\}, 2, \{ NULL", c); // a entidade do baú some com o item 2 (12 tri: sem LOD)
            Assert.Contains("const struct RoomInteraction *interactions;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);

            // porta que pede um item que não existe: o jogo ficaria trancado
            door.RequiresItem = 9;
            w.Save(path);
            Assert.Contains(WorldBuilder.BuildIfPresent(proj)!.Problems, p => p.Contains("precisa do item 9", StringComparison.Ordinal));
            // item com número repetido e objeto que não é entidade
            door.RequiresItem = 0;
            w.Rooms.Single(r => r.Id == 2).Interactions.Add(new WorldInteractionDef { Kind = InteractionKind.Item, ItemId = 2, Lines = ["OUTRA"] });
            w.Rooms.Single(r => r.Id == 1).Interactions[1].ItemObject = "Piso";
            w.Save(path);
            List<string> problems = WorldBuilder.BuildIfPresent(proj)!.Problems;
            Assert.Contains(problems, p => p.Contains("Item 2 repetido", StringComparison.Ordinal));
            Assert.Contains(problems, p => p.Contains("'Piso' do item 2 precisa ser uma entidade", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Painel das interações e a tranca do portal no Studio.</summary>
[Collection("Studio")]
public sealed class InteractionsUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public InteractionsUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void PanelAddsItemsMessagesAndLocksTheDoor()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var list = w.FindControl<ComboBox>("VpInterCombo")!;
        Assert.Equal("1. Mensagem: UM BAU VELHO.", list.SelectedItem as string);
        Assert.Contains(v.Overlays, o => o.Label == "1. Mensagem: UM BAU VELHO.");

        // item no baú (entidade): pega o número livre e o baú some quando pegar
        SceneObject chest = v.Scene.Objects.Single(o => o.Name == "Bau");
        v.Scene.SelectOnly(chest.Id);
        WorldInteractionDef item = w.AddInteraction(InteractionKind.Item)!;
        Assert.Equal(1, item.ItemId);
        Assert.Equal("Bau", item.ItemObject);
        w.FindControl<TextBox>("VpInterText")!.Text = "MOEDA DE OURO";
        w.FindControl<TextBox>("VpInterObject")!.Text = "Piso";
        Assert.False(w.ApplyInteractionFields()); // o piso é cenário: não some
        w.FindControl<TextBox>("VpInterObject")!.Text = "Bau";
        Assert.True(w.ApplyInteractionFields());
        Assert.Equal(["MOEDA DE OURO"], w.WorldFromGraph().Rooms.Single(r => r.Id == 1).Interactions[1].Lines);

        // a porta para a sala 2 trancada com o item 1
        w.FindControl<TextBox>("VpPortalItem")!.Text = "1";
        w.FindControl<TextBox>("VpPortalLocked")!.Text = "TRANCADA COM CADEADO.";
        w.FindControl<TextBox>("VpPortalItem")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Input.InputElement.LostFocusEvent));
        WorldPortalDef door = w.WorldFromGraph().Portals.Single(p => p.From == 1 && p.To == 2);
        Assert.Equal(1, door.RequiresItem);
        Assert.Equal("TRANCADA COM CADEADO.", door.LockedText);

        // o mundo com o item e a porta exporta para o jogo
        WorldBuildResult r = WorldBuilder.Build(_project, w.WorldFromGraph());
        Assert.True(r.Ok, string.Join("; ", r.Problems));

        // apagar
        Assert.True(w.DeleteInteraction(1));
        Assert.Single(w.WorldFromGraph().Rooms.Single(x => x.Id == 1).Interactions);
        w.Close();
    }
}
