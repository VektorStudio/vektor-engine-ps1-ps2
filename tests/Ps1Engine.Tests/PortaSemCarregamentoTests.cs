using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 59a: a porta sem tela de carregamento. O build acha onde fica a origem da sala de destino (as caixas da porta e
/// da porta de volta no mesmo lugar) e a abertura (de pé no meio do lado mais fino da caixa), e recusa sem a porta de
/// volta ou com sala em células.
/// </summary>
public class PortaSemCarregamentoTests
{
    private static WorldFile Mundo(uint volta = WorldPortalDef.TransitionSeamless, float carregar = 0)
    {
        var w = new WorldFile();
        w.Rooms.Add(new WorldRoomDef { Id = 1, Name = "A", BoundsMin = [-5, -3, -5], BoundsMax = [5, 0, 5] });
        w.Rooms.Add(new WorldRoomDef { Id = 2, Name = "B", BoundsMin = [-5, -3, -5], BoundsMax = [5, 0, 5], LoadRadius = carregar });
        // a porta de A no lado +X dela (fina em X), a de B no lado -X dela
        w.Portals.Add(new WorldPortalDef { From = 1, To = 2, Transition = WorldPortalDef.TransitionSeamless, TriggerMin = [4.75f, -2, -0.5f], TriggerMax = [5.25f, 0, 0.5f] });
        w.Portals.Add(new WorldPortalDef { From = 2, To = 1, Transition = volta, TriggerMin = [-5.25f, -2, -0.5f], TriggerMax = [-4.75f, 0, 0.5f] });
        return w;
    }

    [Fact]
    public void TheOffsetPutsTheBackDoorOnTopOfTheDoorAndTheOpeningStandsInTheMiddle()
    {
        WorldFile w = Mundo();
        var problems = new List<string>();
        (int[] off, int[] open) = WorldBuilder.SeamlessLink(w, w.Portals[0], problems);
        Assert.Empty(problems);
        Assert.Equal(new[] { 10 * 1024, 0, 0 }, off); // a sala B começa 10 m adiante em X
        // a abertura no plano x = 5 m, de z -0,5 a 0,5 m, do chão (y 0) a 2 m de altura (y -2 m, Y para baixo)
        Assert.Equal(new[] { 5120, 0, -512, 5120, 0, 512, 5120, -2048, 512, 5120, -2048, -512 }, open);
        // a porta comum fica com zeros
        w.Portals[0].Transition = 1;
        (off, open) = WorldBuilder.SeamlessLink(w, w.Portals[0], problems);
        Assert.Equal(new int[3], off);
        Assert.Equal(new int[12], open);
    }

    [Fact]
    public void ItNeedsTheBackDoorAndWholeRooms()
    {
        var problems = new List<string>();
        WorldFile w = Mundo(volta: 1);
        WorldBuilder.SeamlessLink(w, w.Portals[0], problems);
        Assert.Contains(problems, p => p.Contains("porta de volta", StringComparison.Ordinal));
        problems.Clear();
        w = Mundo(carregar: 8);
        WorldBuilder.SeamlessLink(w, w.Portals[0], problems);
        Assert.Contains(problems, p => p.Contains("inteiras", StringComparison.Ordinal));
    }

    [Fact]
    public void TheGameGetsTheOffsetAndTheOpening()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            WorldPortalDef ida = w.Portals.First(), volta = w.Portals.FirstOrDefault(p => p.From == ida.To && p.To == ida.From) ?? new WorldPortalDef { From = ida.To, To = ida.From };
            if (!w.Portals.Contains(volta)) w.Portals.Add(volta);
            ida.Transition = volta.Transition = WorldPortalDef.TransitionSeamless;
            foreach (WorldRoomDef r in w.Rooms.Where(r => r.Id == ida.From || r.Id == ida.To)) r.LoadRadius = 0;
            w.Save(path);
            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains($"    {{ {ida.To}, 3, ", c, StringComparison.Ordinal);
            Assert.Contains("SVECTOR opening[4];", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Item 59d: as contas do Studio para a porta sem tela de carregamento (a abertura em metros e o medidor).</summary>
public class SeamlessMeterTests
{
    [Fact]
    public void TheOpeningAndTheMeter()
    {
        // a caixa fina em X: a abertura de pé em x = 5 m
        var (min, max) = SeamlessMeter.Opening([4.75f, -2, -0.5f], [5.25f, 0, 0.5f]);
        Assert.Equal(new System.Numerics.Vector3(5, -2, -0.5f), min);
        Assert.Equal(new System.Numerics.Vector3(5, 0, 0.5f), max);
        // fina em Z
        (min, max) = SeamlessMeter.Opening([-1, -2, 2.9f], [1, 0, 3.1f]);
        Assert.Equal(3f, min.Z, 3);
        Assert.Equal(3f, max.Z, 3);
        // ler: a procura medida + os bytes no drive 2x (300 KB/s)
        Assert.Equal(1.6, SeamlessMeter.ReadSeconds(30 * 1024), 3);
        Assert.Equal(2.5, SeamlessMeter.ReadSeconds(300 * 1024), 6);
        // correr: a chegada mais perto, a 4 m/s
        double? walk = SeamlessMeter.WalkSeconds([[0, 0, 0], [3, 0, 0]], [4.75f, -2, -0.5f], [5.25f, 0, 0.5f]);
        Assert.Equal(0.5, walk!.Value, 3);
        Assert.Null(SeamlessMeter.WalkSeconds([], [0, 0, 0], [1, 1, 1]));
        Assert.Contains("⚠", SeamlessMeter.Describe(14336, walk), StringComparison.Ordinal);
        Assert.Contains("✔", SeamlessMeter.Describe(14336, 8), StringComparison.Ordinal);
    }
}
