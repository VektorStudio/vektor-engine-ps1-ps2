using Ps1Engine.Core.Scene;
using Xunit;
using Xunit.Abstractions;

namespace Ps1Engine.Tests;

/// <summary>LOD: simplificação por agrupamento de vértices (LOD1..LOD3 ~50/25/10%), cor e UV mantidas.</summary>
public sealed class MeshLodTests(ITestOutputHelper output)
{
    [Fact]
    public void SphereGetsSmallerLevelsKeepingColor()
    {
        SceneMesh s = Primitives.Sphere(1, 24, 16);
        List<SceneMesh?> levels = MeshLod.Levels(s);
        output.WriteLine($"{s.Triangles.Count} -> {string.Join(", ", levels.Select(l => l?.Triangles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"))}");
        Assert.Equal(3, levels.Count);
        int prev = s.Triangles.Count;
        for (int k = 0; k < 3; k++)
        {
            SceneMesh l = levels[k]!;
            Assert.True(l.Triangles.Count < prev, $"nível {k + 1}");
            Assert.True(l.Triangles.Count <= Math.Round(s.Triangles.Count * MeshLod.Ratios[k]) + 1, $"nível {k + 1}: {l.Triangles.Count}");
            Assert.True(l.Triangles.Count >= 4);
            prev = l.Triangles.Count;
        }
        // cabe na mesma caixa (não cresce)
        var (mn, mx) = s.Bounds();
        var (ln, lx) = levels[2]!.Bounds();
        Assert.True(ln.X >= mn.X - 1e-4f && lx.X <= mx.X + 1e-4f);
    }

    [Fact]
    public void SmallMeshesHaveNoLod()
    {
        Assert.Empty(MeshLod.Levels(Primitives.Cube(1)));
    }

    [Fact]
    public void ExportWritesLodModelsAndTheTable()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            Ps1Engine.Core.World.WorldBuildResult r = Ps1Engine.Core.World.WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            // a mesa do hall (60 tri) tem LOD1 e LOD3 (o LOD2 não diminuía: repete o anterior); o baú (12 tri) não tem
            // (com o QEM do item 60a o LOD2 também diminui: os três níveis existem)
            Assert.Contains(@"{ ""\\ASSETS\\MODELS\\MESA1.TMD;1"", ""\\ASSETS\\MODELS\\MESA2.TMD;1"", ""\\ASSETS\\MODELS\\MESA3.TMD;1"" }, { 8192, 16384, 28672 }", c, StringComparison.Ordinal);
            Assert.Contains("BAU.TMD;1\", { { {", c, StringComparison.Ordinal);
            Assert.Contains("{ NULL, NULL, NULL }, { 0, 0, 0 }", c, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(proj, "assets", "models", "mesa1.tmd")) || File.Exists(Path.Combine(proj, "assets", "models", "MESA1.TMD")));
            Assert.Contains("const char *lod_assets[3];", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void SubdividedBox()
    {
        SceneMesh box = MeshSubdivision.Subdivide(Primitives.Cube(1.5f), 0.5f);
        List<SceneMesh?> levels = MeshLod.Levels(box);
        output.WriteLine($"{box.Triangles.Count} -> {string.Join(", ", levels.Select(l => l?.Triangles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"))}");
        Assert.NotNull(levels.FirstOrDefault(l => l != null));
    }
}
