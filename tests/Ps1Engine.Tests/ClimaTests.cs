using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Item 61a: o clima da sala. A validação e as contas (as partículas do pool pela intensidade, o vento em unidades por
/// quadro Q4), o comando "clima" do script e a exportação: a sala com chuva leva o tipo, as partículas e o vento.
/// </summary>
[Collection("Studio")]
public class ClimaTests
{
    [Fact]
    public void TheNumbersComeFromTheIntensityAndTheWind()
    {
        Assert.Equal(WorldWeatherDef.MaxParticles, new WorldWeatherDef { Intensidade = 100 }.Particulas);
        Assert.Equal(48, new WorldWeatherDef { Intensidade = 50 }.Particulas);
        Assert.Equal(0, new WorldWeatherDef { Tipo = WeatherKind.Nenhum, Intensidade = 80 }.Particulas);
        // 3 m/s = 3 x 1024 / 60 = 51,2 unidades por quadro = 819 em Q4
        Assert.Equal(819, WorldWeatherDef.VentoQ4(3));
        Assert.Equal(-819, WorldWeatherDef.VentoQ4(-3));
        Assert.Empty(new WorldWeatherDef().Validate());
        Assert.NotEmpty(new WorldWeatherDef { Intensidade = 101 }.Validate());
        Assert.NotEmpty(new WorldWeatherDef { VentoX = 25 }.Validate());
    }

    [Fact]
    public void TheScriptCommandChangesTheWeather()
    {
        Assert.Equal(new byte[] { 25, 1, 80, 25, 2, 255, 25, 0, 255, 0 },
            ScriptCompiler.Compile("quando inicio\n  clima chuva 80\n  clima neve\n  clima nenhum\n").Code);
        Assert.NotEmpty(ScriptCompiler.Compile("quando inicio\n  clima granizo\n").Errors);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  clima chuva 120\n").Errors, e => e.Contains("intensidade", StringComparison.Ordinal));
        Assert.Contains("clima nenhum|chuva|neve|folhas [intensidade]", ScriptCompiler.CommandNames);
    }

    [Fact]
    public void TheBoltCommandCarriesTheDistanceAndTheStrength()
    {
        // raio 1000 200: u8 26, u16 1000 (E8 03), u8 200; sem números: 800 m (20 03) e força 220
        Assert.Equal(new byte[] { 26, 0xE8, 0x03, 200, 26, 0x20, 0x03, 220, 0 },
            ScriptCompiler.Compile("quando inicio\n  raio 1000 200\n  raio\n").Code);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  raio 5000\n").Errors, e => e.Contains("metros", StringComparison.Ordinal));
        Assert.Contains("raio [metros] [força]", ScriptCompiler.CommandNames);
    }

    [Fact]
    public void TheThunderAndTheRainLoopGoToTheSoundBank()
    {
        // o trovão do sintetizador: o estalo no começo e o ronco que cai até o fim
        short[] t = Ps1Engine.Core.Audio.SoundSynth.Generate("trovao");
        int n = t.Length;
        double Rms(int a, int b) => Math.Sqrt(t[a..b].Average(s => (double)s * s));
        Assert.True(Rms(0, n / 10) > Rms(n * 9 / 10, n) * 2, "o trovão some no fim");
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            Ps1Engine.Core.Audio.SoundBuildResult r = Ps1Engine.Core.Audio.GameSounds.Build(proj);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            byte[] chuva = File.ReadAllBytes(Ps1Engine.Core.Audio.GameSounds.VagPath(proj, "CHUVA"));
            byte[] trovao = File.ReadAllBytes(Ps1Engine.Core.Audio.GameSounds.VagPath(proj, "TROVAO"));
            // o laço: o 1º bloco de dados (depois do cabeçalho de 48 bytes) com o início (0x04) e um com o fim que volta
            // (0x03); o bloco terminador (0x07, o último) não conta
            static IEnumerable<int> Flags(byte[] v) => Enumerable.Range(0, (v.Length - 48) / 16 - 1).Select(b => (int)v[48 + b * 16 + 1]);
            Assert.Equal(0x04, chuva[48 + 1] & 0x04);
            Assert.Contains(0x03, Flags(chuva));
            // o trovão não repete: o último bloco de dados só termina (0x01) e nenhum volta
            Assert.DoesNotContain(0x03, Flags(trovao));
            Assert.Contains(0x01, Flags(trovao));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void TheFogImageGetsUpToTwoMoreLayers()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            world.Rooms[0].FogImage = new WorldFogImageDef
            {
                Enabled = true,
                Camadas = [new WorldFogLayerDef(), new WorldFogLayerDef { Blend = FogImageBlend.Soma, Color = [200, 180, 160], SpeedU = -6, SpeedV = 0 }],
            };
            WorldBuildResult r = WorldBuilder.Build(proj, world);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            // 2 camadas: Quarto (3) e Soma (1); as cores; o vento em texels Q12 por quadro (4 x 4096 / 60 = 273; -6 -> -410)
            Assert.Contains(", 2, {3, 1}, 0, {{100, 100, 110}, {200, 180, 160}}, {273, -410}, {68, 0}, 0, ", c, StringComparison.Ordinal);
            world.Rooms[0].FogImage.Camadas = [new(), new(), new()];
            Assert.Contains(WorldBuilder.Build(proj, world).Problems, p => p.Contains("até 2 camadas", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void EachFogLayerAddsAScreenToTheGpuBudget()
    {
        static int Gpu(int layers)
        {
            BudgetRule r = Ps1Budget.Evaluate(new BudgetInput { FogImage = true, FogLayers = layers }).Single(x => x.Name == "Placa de vídeo (GPU)");
            return int.Parse(r.Value[1..r.Value.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
        }
        int g1 = Gpu(1), g2 = Gpu(2), g3 = Gpu(3);
        Assert.True(g2 > g1 && g3 > g2, $"{g1} {g2} {g3}");
        Assert.InRange(g3 - g2, g2 - g1 - 1, g2 - g1 + 1);
    }

    [Fact]
    public void TheRoomExportsItsWeather()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile world = WorldFile.TryLoad(proj)!;
            world.Rooms[0].Clima = new WorldWeatherDef { Tipo = WeatherKind.Chuva, Intensidade = 50, VentoX = 3 };
            WorldBuildResult r = WorldBuilder.Build(proj, world);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            Assert.Contains(", 1, 48, 819, 0, 0, ", c, StringComparison.Ordinal); // depois: as camadas da neblina e as poças
            Assert.Contains("uint8_t weather_kind, weather_count;", File.ReadAllText(Path.Combine(proj, "include", "world_rooms.h")), StringComparison.Ordinal);
            // as poças (item 61e): em unidades, com os cantos em ordem
            world.Rooms[0].Pocas = [[1, 4, -1, 2]];
            r = WorldBuilder.Build(proj, world);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.Contains(", 1, {0, 0, 0}, {{-1024, 2048, 1024, 4096}, {0, 0, 0, 0}, {0, 0, 0, 0}, {0, 0, 0, 0}}, NULL, 0, 0, 0, 0, 0, 0, 0, NULL, NULL, NULL, NULL, NULL, 0, 0, {0, 0}, 0x00000000u, 0x00000000u, 0, 0, 0, {0, 0, 0, 0, 0, 0, 0, 0} },", // depois das poças, as sondas (A4: sem luz assada), os NPCs (Bloco 3: nenhum), o terreno (10/11: nenhum), o céu (N1: nenhum) e o mar (AQ: nenhum)
                File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c")), StringComparison.Ordinal);
            world.Rooms[0].Pocas = [[0, 0, 0.05f, 1]];
            Assert.Contains(WorldBuilder.Build(proj, world).Problems, p => p.Contains("poças", StringComparison.Ordinal));
            world.Rooms[0].Pocas = null;
            world.Rooms[0].Clima = new WorldWeatherDef { Intensidade = 300 };
            Assert.Contains(WorldBuilder.Build(proj, world).Problems, p => p.Contains("intensidade", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
