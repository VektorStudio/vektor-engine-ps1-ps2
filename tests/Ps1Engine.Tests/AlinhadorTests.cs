using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O alinhador (10/11/2026): o objeto que flutua acima do chão desce até ele, o sprite com o pé dentro da caixa (o corvo
/// dentro da placa) pousa no topo, e o objeto apoiado não é tocado; a segunda passada não acha mais nada.
/// </summary>
[Collection("Studio")]
public class AlinhadorTests
{
    private static SceneObject Caixa(string nome, Vector3 pos, Vector3 meia)
    {
        var o = new SceneObject { Name = nome, Position = pos, Scale = meia };
        foreach (int x in new[] { -1, 1 })
            foreach (int y in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    o.Mesh.Positions.Add(new Vector3(x, y, z));
        return o;
    }

    [Fact]
    public void FloatingAndBuriedThingsAreFoundAndFixed()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            WorldRoomDef sala = world.Rooms[0];
            string cena = Path.Combine(proj, sala.Scene);
            // a sala só com os 3 objetos do teste, num chão plano (y = 0; Y para baixo, como o PS1)
            var objs = new List<SceneObject>
            {
                Caixa("Flutuando", new Vector3(5, -0.5f - 0.2f, 5), new Vector3(0.5f, 0.5f, 0.5f)), // base 20 cm acima do chão
                Caixa("Placa", new Vector3(-5, -0.9f, -5), new Vector3(0.05f, 0.9f, 0.8f)),        // a base no chão, o topo a 1,8 m
                Caixa("Apoiado", new Vector3(0, -0.3f, 8), new Vector3(0.3f, 0.3f, 0.3f)),          // base no chão
            };
            SceneFile.SaveObjects(objs, cena);
            sala.Terreno = null;
            sala.Sprites = [new WorldSpriteDef { Atlas = "corvo", Pos = [-5, -1.69f, -5] }]; // o pé 11 cm dentro da placa
            world.Save(Path.Combine(proj, "rooms.json"));

            List<Alinhador.Achado> achados = Alinhador.Conferir(proj, aplicar: false);
            Assert.Contains(achados, a => a.Nome == "Flutuando" && a.Tipo == "flutua" && MathF.Abs(a.Distancia - 0.2f) < 0.01f);
            Assert.Contains(achados, a => a.Nome == "sprite corvo" && a.Tipo == "enterrado" && MathF.Abs(a.Distancia - 0.11f) < 0.01f);
            Assert.DoesNotContain(achados, a => a.Nome is "Apoiado" or "Placa");

            Alinhador.Conferir(proj, aplicar: true);
            Assert.Empty(Alinhador.Conferir(proj, aplicar: false));
            SceneObject f = SceneFile.Load(cena).First(o => o.Name == "Flutuando");
            Assert.Equal(-0.5f, f.Position.Y, 3);
            Assert.Equal(-1.8f, WorldFile.TryLoad(proj)!.Rooms[0].Sprites[0].Pos[1], 3);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
