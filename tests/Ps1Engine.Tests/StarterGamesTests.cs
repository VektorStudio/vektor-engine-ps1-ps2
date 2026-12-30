using System.Numerics;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Modelo "Casa fechada" do Novo projeto: nasce consistente (salas, portais, roteiro, créditos, inimigo), exporta para o
/// jogo e cabe no PS1 pela regra de peso. O jogo inteiro roda no emulador com <c>verify.py emulator --project</c>.
/// </summary>
public class StarterGamesTests
{
    private static bool Inside(float[] p, float[] min, float[] max) => Enumerable.Range(0, 3).All(i => p[i] >= min[i] && p[i] <= max[i]);

    [Fact]
    public void HouseIsAConsistentGameThatExports()
    {
        string reference = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(reference, "..", ".."));
        try
        {
            string house = ProjectTemplate.Create(root, "CasaTeste", ProjectStarter.CasaFechada);
            WorldFile world = WorldFile.Load(WorldFile.PathIn(house));
            Assert.Equal(2, world.Rooms.Count);
            Assert.Equal(["sala_1.ps1scene.json", "sala_2.ps1scene.json"], Directory.GetFiles(Path.Combine(house, "scenes")).Select(Path.GetFileName).Order());

            // o roteiro: começa dentro da sala 1, o final fica dentro da sala 2
            GameFlowDef flow = GameFlowDef.Load(house);
            Assert.Empty(flow.Validate(world));
            WorldRoomDef r1 = world.Rooms[0], r2 = world.Rooms[1];
            Assert.True(Inside(flow.StartPosition, r1.BoundsMin, r1.BoundsMax));
            Assert.Equal(r2.Id, flow.EndingRoom);
            Assert.True(Inside(flow.EndingMin, r2.BoundsMin, [r2.BoundsMax[0], 0, r2.BoundsMax[2]]) && Inside(flow.EndingMax, r2.BoundsMin, r2.BoundsMax));

            // os portais ligam as duas salas, e quem chega não cai de volta no portal
            foreach (WorldPortalDef p in world.Portals)
            {
                WorldRoomDef to = world.Rooms.Single(r => r.Id == p.To);
                Assert.True(Inside(p.Spawn, to.BoundsMin, to.BoundsMax), $"chegada {p.From}->{p.To}");
                WorldPortalDef? back = world.Portals.FirstOrDefault(b => b.From == p.To);
                if (back != null) Assert.False(Inside(p.Spawn, back.TriggerMin, back.TriggerMax), $"chegada {p.From}->{p.To} dentro do portal de volta");
            }

            // a sala de estar é fechada: paredes nos 4 lados, piso e teto; o corredor tem o inimigo
            List<SceneObject> living = SceneFile.Load(Path.Combine(house, r1.Scene));
            Assert.Equal(6, living.Count(o => o.Name.StartsWith("Parede", StringComparison.Ordinal)));
            Assert.Contains(living, o => o.Name == "Teto");
            Assert.Contains(living, o => o.Kind == ObjectKind.Camera);
            // o quebra-cabeça: a chave (entidade) na mesa é o item 1, e a porta do corredor só abre com ela
            WorldInteractionDef key = r1.Interactions.Single(i => i.Kind == InteractionKind.Item);
            Assert.Equal(1, key.ItemId);
            Assert.Contains(living, o => o.Name == key.ItemObject && o.Kind == ObjectKind.Entity);
            WorldPortalDef door = world.Portals.Single(p => p.From == 1 && p.To == 2);
            Assert.Equal(key.ItemId, door.RequiresItem);
            Assert.Contains(r1.Interactions, i => i.Kind == InteractionKind.Mensagem);
            List<SceneObject> corridor = SceneFile.Load(Path.Combine(house, r2.Scene));
            Assert.Contains(corridor, o => o.Profile is { Role: CharacterRole.Inimigo } && o.Clips != null);

            // créditos próprios e o build do mundo passa
            Assert.Contains("CASA FECHADA", File.ReadAllText(Path.Combine(house, "src", "credits_data.c")), StringComparison.Ordinal);
            Assert.Contains("\"cdrom:\\\\AUDIO\\\\CREDITS.DA;1\"", File.ReadAllText(Path.Combine(house, "src", "credits_data.c")), StringComparison.Ordinal);
            WorldBuildResult r = WorldBuilder.BuildIfPresent(house)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.Contains("\"CASA FECHADA\"", File.ReadAllText(Path.Combine(house, "src", "game_flow_data.c")), StringComparison.Ordinal);

            // cabe no PS1: a regra de peso da sala 1 (com o jogador) não passa do quadro
            var doc = new SceneDocument();
            doc.ReplaceAll(living);
            BudgetInput input = Ps1Budget.FromScene(doc, 256, 204, Ps1Engine.Core.Textures.TexturePlan.Build(house));
            BudgetRule cpu = Ps1Budget.Evaluate(input).Single(x => x.Name.StartsWith("Processador", StringComparison.Ordinal));
            Assert.NotEqual(BudgetLevel.Excesso, cpu.Level);

            // um segundo projeto com o mesmo nome não sobrescreve
            Assert.Throws<IOException>(() => ProjectTemplate.Create(root, "CasaTeste", ProjectStarter.CasaFechada));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(reference);
        }
    }
}
