using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// H1 (11/11/2026): o simulador sem emulador. Uma campanha de mentira de 5 salas e 3 chaves (os itens pegos nas
/// interações): na boa, a chave de cada porta está antes dela; na ruim, a chave da porta 4→5 fica atrás da própria porta
/// e o final não é alcançável. E o robô com a colisão do jogo: um armário em cima da chave deixa a interação sem lugar
/// para ficar (a prova da lógica não vê isso); o detector acusa o salto por cima da parede fina e não acusa o andar.
/// </summary>
public sealed class SimuladorSemEmuladorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("simular_").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static WorldInteractionDef Chave(byte n) => new()
    {
        Kind = InteractionKind.Item, ItemId = n, Lines = [$"CHAVE {n}", "", ""], Min = [-0.5f, -2f, -0.5f], Max = [0.5f, 0f, 0.5f],
    };

    /// <summary>1 → 2 → 3 → 4 → 5 (e as voltas); as portas 2→3, 3→4 e 4→5 pedem as chaves 1, 2 e 3; o final é a sala 5.</summary>
    private void Campanha(uint salaDaChave3)
    {
        var w = new WorldFile();
        for (uint i = 1; i <= 5; i++) w.Rooms.Add(new WorldRoomDef { Id = i, Name = $"Sala {i}", BoundsMin = [-4, -3, -4], BoundsMax = [4, 0, 4] });
        w.Rooms[0].Interactions.Add(Chave(1));
        w.Rooms[1].Interactions.Add(Chave(2));
        w.Rooms[(int)salaDaChave3 - 1].Interactions.Add(Chave(3));
        for (uint i = 1; i < 5; i++)
        {
            w.Portals.Add(new WorldPortalDef { From = i, To = i + 1, RequiresItem = i >= 2 ? (byte)(i - 1) : (byte)0, TriggerMin = [3f, -2f, -0.5f], TriggerMax = [4f, 0f, 0.5f] });
            w.Portals.Add(new WorldPortalDef { From = i + 1, To = i, TriggerMin = [-4f, -2f, -0.5f], TriggerMax = [-3f, 0f, 0.5f] });
        }
        w.Save(WorldFile.PathIn(_dir));
        new GameFlowDef { StartRoom = 1, EndingRoom = 5 }.Save(_dir);
    }

    [Fact]
    public void CampanhaBoaPassaEAChaveAtrasDaPortaEAchada()
    {
        Campanha(3);
        SimResultado bom = SimuladorSemEmulador.Simular(_dir);
        Assert.True(bom.Ok, string.Join("\n", SimuladorSemEmulador.Linhas(bom)));
        Assert.Equal(5, bom.Salas);
        Assert.Equal(8, bom.Portas);
        Assert.Equal(3, bom.Interacoes);
        Assert.True(bom.Pontos > 5 * 100); // a grade de 0,5 m em salas de 8 x 8 m
        Assert.True(bom.Segundos < 30);

        Campanha(5); // a chave 3 dentro da sala 5, atrás da porta 4→5 que pede ela
        SimResultado ruim = SimuladorSemEmulador.Simular(_dir);
        Assert.False(ruim.Ok);
        Assert.False(ruim.Prova.Termina);
        Assert.Contains(SimuladorSemEmulador.Linhas(ruim), l => l.Contains("NENHUM final", StringComparison.Ordinal));
    }

    [Fact]
    public void ArmarioEmCimaDaChaveEAcusado()
    {
        Campanha(3);
        WorldFile w = WorldFile.Load(WorldFile.PathIn(_dir));
        w.Rooms[0].Scene = "scenes/sala_1.ps1scene.json";
        w.Save(WorldFile.PathIn(_dir));
        Directory.CreateDirectory(Path.Combine(_dir, "scenes"));
        // um armário de 2,6 x 2,6 m (de 1,5 m de altura) no meio da sala 1, em cima da área da chave 1 (de -0,5 a 0,5 m)
        // (as áreas das portas ficam livres de colisão pelo build, então o teste é na interação)
        var armario = new SceneObject { Name = "Armario", Kind = ObjectKind.Scenery, Mesh = Primitives.Cube(1), Position = new Vector3(0, -0.75f, 0), Scale = new Vector3(2.6f, 1.5f, 2.6f) };
        SceneFile.SaveObjects([armario], Path.Combine(_dir, "scenes", "sala_1.ps1scene.json"));
        SimResultado r = SimuladorSemEmulador.Simular(_dir);
        Assert.False(r.Ok);
        Assert.True(r.Pulados > 0); // os pontos da grade dentro do armário
        Assert.True(r.Prova.Ok); // a lógica continua boa: só o robô vê o armário
        Assert.Contains(r.Falhas, f => f.Sala == 1 && f.Motivo.Contains("CHAVE 1", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Falhas, f => f.Motivo.Contains("atravessou", StringComparison.Ordinal) || f.Motivo.Contains("saiu_da_sala", StringComparison.Ordinal));
    }

    [Fact]
    public void ODetectorVeOSaltoENaoAcusaOAndar()
    {
        Assert.True(SimuladorSemEmulador.Detector());
        RoomColliderExport[] parede = [new(1024, -1024, 1126, 1024, -1843, 0, 0)];
        Assert.Equal(0, SimuladorSemEmulador.Andar(parede, 0, 0, 0, SimuladorSemEmulador.Passo, 0, 40, null));
        Assert.True(SimuladorSemEmulador.Atravessou(parede, 1000, 0, 1200, 0, 0));
        // a sala de 1 m segura o jogador (o KeepInRoom): andar 2 m contra a borda não é "saiu da sala"
        var lim = new SimuladorSemEmulador.Limites(-512, -512, 512, 512);
        Assert.Equal(0, SimuladorSemEmulador.Andar([], 0, 0, 0, SimuladorSemEmulador.Passo, 0, 30, lim)); // a sala segura (KeepInRoom)
    }
}
