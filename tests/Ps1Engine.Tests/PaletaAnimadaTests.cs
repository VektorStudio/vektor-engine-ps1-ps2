using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 58, 1c: a paleta animada da sala (faixas de cores da paleta de uma textura que giram no jogo): o texto do
/// painel, os limites e o que o build escreve no world_rooms_data.c (a paleta na VRAM pelo plano das texturas).
/// </summary>
public class PaletaAnimadaTests
{
    [Fact]
    public void ThePanelTextGoesAndComesBack()
    {
        List<WorldPaletteCycleDef>? c = WorldPaletteCycleDef.Parse(" ladr 1 8 4 ; conc 0 2 60", out List<string> p);
        Assert.Empty(p);
        Assert.Equal("ladr 1 8 4; conc 0 2 60", WorldPaletteCycleDef.Format(c));
        Assert.Null(WorldPaletteCycleDef.Parse("  ", out p));
        Assert.Empty(p);
        WorldPaletteCycleDef.Parse("ladr 1 8", out p);
        Assert.Contains(p, x => x.Contains("textura 1ª_cor cores quadros", StringComparison.Ordinal));
        WorldPaletteCycleDef.Parse("ladr 1 7 4", out p);   // ímpar
        Assert.Contains(p, x => x.Contains("número par", StringComparison.Ordinal));
        WorldPaletteCycleDef.Parse("ladr 1 8 61", out p);  // passo longo demais
        Assert.Contains(p, x => x.Contains("1 a 60 quadros", StringComparison.Ordinal));
        WorldPaletteCycleDef.Parse(string.Join(";", Enumerable.Repeat("a 0 2 1", 9)), out p);
        Assert.Contains(p, x => x.Contains("no máximo 8", StringComparison.Ordinal));
        // numa textura de 4 bits (16 cores) a faixa tem de caber
        Assert.NotEmpty(new WorldPaletteCycleDef { Texture = "x", First = 10, Count = 8, Frames = 2 }.Validate(16));
        Assert.Empty(new WorldPaletteCycleDef { Texture = "x", First = 8, Count = 8, Frames = 2 }.Validate(16));
    }

    [Fact]
    public void TheBuildExportsTheClutOfTheRoomTexture()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            WorldRoomDef sala1 = w.Rooms.Single(r => r.Id == 1);
            sala1.PaletteCycles = [new WorldPaletteCycleDef { Texture = "ladr", First = 2, Count = 4, Frames = 5 }];
            w.Save(path);
            Assert.Contains("\"paletteCycles\"", File.ReadAllText(path), StringComparison.Ordinal);
            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            // a paleta da tex_ladr pelo plano (o mesmo CBA que o TMD da sala usa), o índice dela na sala (0: a 1ª em ordem)
            Ps1Engine.Core.Textures.PlannedTexture t = Ps1Engine.Core.Textures.TexturePlan.Build(proj).Find("ladr")!;
            Assert.Contains($"static const RoomPalCycle s_Room0_PalCycles[1] __attribute__((aligned(4))) = {{\n    {{ {(t.Cba & 0x3F) * 16}, {t.Cba >> 6}, 0, 2, 4, 5 }},", c.Replace("\r\n", "\n"), StringComparison.Ordinal);
            Assert.Contains(", 1, 0, s_Room0_PalCycles, ", c, StringComparison.Ordinal);
            Assert.Contains("const struct RoomPalCycle *pal_cycles;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);

            // uma textura que a sala não usa e uma faixa que não cabe nos 16 da paleta de 4 bits
            sala1.PaletteCycles = [new WorldPaletteCycleDef { Texture = "conc", First = 0, Count = 2, Frames = 1 },
                                   new WorldPaletteCycleDef { Texture = "ladr", First = 12, Count = 8, Frames = 1 }];
            w.Save(path);
            WorldBuildResult bad = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(bad.Ok);
            Assert.Contains(bad.Problems, p => p.Contains("'conc', que esta sala não usa", StringComparison.Ordinal));
            Assert.Contains(bad.Problems, p => p.Contains("não cabem na paleta de 16 cores", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Item 58, 1a: a "textura até" da sala (metros), validada e exportada em unidades, com a cor média de cada textura pela paleta.</summary>
public class TexturaAteTests
{
    [Fact]
    public void TheBuildExportsTheDistanceAndTheMeanColors()
    {
        Assert.Empty(WorldRoomDef.ValidateTexFar(0));
        Assert.Empty(WorldRoomDef.ValidateTexFar(8));
        Assert.NotEmpty(WorldRoomDef.ValidateTexFar(1));
        Assert.NotEmpty(WorldRoomDef.ValidateTexFar(61));
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string path = WorldFile.PathIn(proj);
            WorldFile w = WorldFile.Load(path);
            w.Rooms.Single(r => r.Id == 1).TexFar = 6;
            w.Save(path);
            WorldBuildResult ok = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c")).Replace("\r\n", "\n");
            // 6 m = 6144 unidades, e a tabela das cores médias da sala 1 (as 4 texturas dela)
            Assert.Contains(", 6144, 4, 0, s_Room0_TexMeans, ", c, StringComparison.Ordinal); // depois: o reflexo e o clima (60e, 61)
            var plan = Ps1Engine.Core.Textures.TexturePlan.Build(proj);
            Ps1Engine.Core.Textures.PlannedTexture t = plan.Find("ladr")!;
            System.Numerics.Vector3 m = Ps1Engine.Core.Textures.TexturePlan.MeanColor(t.Entry.Argb)!.Value;
            Assert.Contains($"    {{ {t.Cba}, {(int)MathF.Round(m.X * 255)}, {(int)MathF.Round(m.Y * 255)}, {(int)MathF.Round(m.Z * 255)}, 0 }},", c, StringComparison.Ordinal);
            w.Rooms.Single(r => r.Id == 1).TexFar = 1;
            w.Save(path);
            WorldBuildResult bad = WorldBuilder.BuildIfPresent(proj)!;
            Assert.False(bad.Ok);
            Assert.Contains(bad.Problems, p => p.Contains("Sala 1: textura até", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
