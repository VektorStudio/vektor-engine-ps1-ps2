using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// N1 (11/11/2026): o céu da sala. A validação (as cores, as estrelas, o brilho, a semente), o C gerado (as cores em
/// 0x01RRGGBB no fim da sala, a sala sem céu com zeros) e a gravação do Studio que não apaga o que o grafo não edita
/// (o céu, o terreno, as opções do mundo).
/// </summary>
public class CeuTests
{
    private static readonly int[] TopoTempestade = [2, 3, 6];

    [Fact]
    public void OCeuValidaAsCoresAsEstrelasEOBrilho()
    {
        Assert.Empty(new WorldSkyDef().Validate());
        Assert.Empty(new WorldSkyDef { Topo = [2, 3, 6], Meio = [18, 26, 34], Estrelas = 96, Brilho = 255, Semente = 65535 }.Validate());
        Assert.NotEmpty(new WorldSkyDef { Topo = [2, 3] }.Validate());
        Assert.NotEmpty(new WorldSkyDef { Meio = [0, 0, 256] }.Validate());
        Assert.NotEmpty(new WorldSkyDef { Estrelas = 97 }.Validate());
        Assert.NotEmpty(new WorldSkyDef { Brilho = 0 }.Validate());
        Assert.NotEmpty(new WorldSkyDef { Semente = -1 }.Validate());
        Assert.Equal(0x01020306u, WorldSkyDef.Codigo([2, 3, 6]));
        Assert.Equal(0x01000000u, WorldSkyDef.Codigo([0, 0, 0])); // o preto também é cor
        Assert.Equal(0u, WorldSkyDef.Codigo(null));
    }

    /// <summary>Um morro de 1,6 m no meio de 6 x 6 m (as encostas a 15 graus): passa na regra 19.</summary>
    internal static WorldTerrainDef MorroDeTeste() => new()
    {
        X = [-3, 0, 3],
        Z = [-3, 0, 3],
        Y = [0, -0.8f, 0, -0.8f, -1.6f, -0.8f, 0, -0.8f, 0],
        Diagonal = [0, 0, 0, 0],
    };

    [Fact]
    public void OCeuVaiParaOCDaSalaEOInvalidoERecusado()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            w.Rooms.Single(r => r.Id == 3).Ceu = new WorldSkyDef { Topo = [4, 6, 16], Estrelas = 64, Brilho = 200, Semente = 7 };
            // a regra 19 (12/11): a sala de céu aberto sem relevo é recusada
            w.Save(path);
            WorldBuildResult plana = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(plana.Ok);
            Assert.Contains(plana.Problems, p => p.Contains("Sala 3: sala de céu aberto sem terreno", StringComparison.Ordinal));
            // com o morro de 1,6 m no meio, a 15 graus nas encostas
            w.Rooms.Single(r => r.Id == 3).Terreno = MorroDeTeste();
            w.Save(path);
            Assert.Contains("\"ceu\"", File.ReadAllText(path), StringComparison.Ordinal);
            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            // (17/11, bloco AQ: depois do céu vêm os 8 números do mar, zero nas salas sem mar)
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(c, @"0x01040610u, 0x00000000u, 64, 200, 7, \{0, 0, 0, 0, 0, 0, 0, 0\} \}"));
            Assert.Contains("0x00000000u, 0x00000000u, 0, 0, 0, {0, 0, 0, 0, 0, 0, 0, 0} }", c, StringComparison.Ordinal); // as salas sem céu
            Assert.Contains("uint32_t sky_top, sky_mid;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);

            w.Rooms.Single(r => r.Id == 3).Ceu = new WorldSkyDef { Estrelas = 500 };
            w.Save(path);
            WorldBuildResult bad = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(bad.Ok);
            Assert.Contains(bad.Problems, p => p.Contains("Sala 3: céu", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void AGravacaoDoGrafoGuardaOQueEleNaoEdita()
    {
        var disco = new WorldFile { Title = "Disco", LuzAssada = new() { Ligada = true } };
        disco.Rooms.Add(new WorldRoomDef
        {
            Id = 1, Name = "Antiga", FogNear = 3, FogFar = 7, LuzExtraMax = 0, ArestaTextura = 2.5f,
            Ceu = new WorldSkyDef { Topo = [2, 3, 6] },
            Terreno = new WorldTerrainDef { X = [-1, 1], Z = [-1, 1], Y = [0, 0, 0, 0], Diagonal = [0] },
        });
        var novo = new WorldFile { Title = "Grafo" };
        novo.Rooms.Add(new WorldRoomDef { Id = 1, Name = "Nova", FogNear = 2, FogFar = 9 });
        novo.Rooms.Add(new WorldRoomDef { Id = 2, Name = "So no grafo" });
        WorldFile.PreservarDoDisco(novo, disco, [nameof(WorldFile.Title), nameof(WorldFile.Rooms), nameof(WorldFile.Portals)],
            [nameof(WorldRoomDef.Id), nameof(WorldRoomDef.Name), nameof(WorldRoomDef.FogNear), nameof(WorldRoomDef.FogFar)]);
        WorldRoomDef r = novo.Rooms[0];
        // o que o grafo edita fica com o grafo
        Assert.Equal("Grafo", novo.Title);
        Assert.Equal(("Nova", 2f, 9f), (r.Name, r.FogNear, r.FogFar));
        // o resto vem do disco
        Assert.Equal((0, 2.5f), (r.LuzExtraMax, r.ArestaTextura));
        Assert.Equal(TopoTempestade, r.Ceu!.Topo);
        Assert.NotNull(r.Terreno);
        Assert.True(novo.LuzAssada.Ligada);
        // a sala nova (sem par no disco) fica como veio
        Assert.Null(novo.Rooms[1].Ceu);
        Assert.Equal(-1, novo.Rooms[1].LuzExtraMax);
        // sem o disco, nada muda
        var so = new WorldFile { Title = "Grafo" };
        WorldFile.PreservarDoDisco(so, null, [], []);
        Assert.Equal("Grafo", so.Title);
    }
}
