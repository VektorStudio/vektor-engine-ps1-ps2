using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Core.World;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Os sprites 2D no jogo de PS1 (itens 45a, 45b e 45d): assets/sprites → TIM + src/sprites_data.c.</summary>
public sealed class Ps1SpritesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps1sprites_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private void Png(string atlas, string nome, int w, int h, SKColor cor)
    {
        string d = Path.Combine(_dir, "assets", "sprites", atlas);
        Directory.CreateDirectory(d);
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) bmp.SetPixel(x, y, x == 0 ? SKColors.Transparent : cor);
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(d, nome), png.ToArray());
    }

    [Fact]
    public void EmptyProjectGivesTheSameFileAsTheReferenceGame()
    {
        Directory.CreateDirectory(_dir);
        var problemas = new List<string>();
        Assert.Equal(0, Ps1Sprites.Gerar(_dir, problemas));
        Assert.Empty(problemas);
        string referencia = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "src", "sprites_data.c");
        Assert.Equal(File.ReadAllText(referencia), File.ReadAllText(Path.Combine(_dir, "src", "sprites_data.c")));
    }

    [Fact]
    public void AtlasBecomesAValidTimAndRoomSpritesBecomePlacements()
    {
        Png("zumbi", "q0.png", 8, 16, new SKColor(200, 40, 40));
        Png("zumbi", "q1.png", 8, 16, new SKColor(40, 200, 40));
        File.WriteAllText(Path.Combine(_dir, "assets", "sprites", "zumbi", "sprite.json"), "{ \"altura\": 1.5, \"fps\": 6 }");
        var w = new WorldFile();
        w.Rooms.Add(new WorldRoomDef { Id = 3 });
        w.Rooms[0].Sprites.Add(new WorldSpriteDef { Atlas = "zumbi", Pos = [1.0f, 0.0f, -2.5f], Quadro = 1 });
        w.Rooms[0].Sprites.Add(new WorldSpriteDef { Atlas = "nao_existe" });
        w.Rooms[0].Sprites.Add(new WorldSpriteDef { Atlas = "zumbi", Pos = [0, 0, 0], Frente = -90 }); // a frente vai de 0 a 359
        w.Save(WorldFile.PathIn(_dir));
        // uma TIM gerada antes de um atlas que não existe mais sai
        Directory.CreateDirectory(Path.Combine(_dir, "assets", "textures"));
        File.WriteAllBytes(Path.Combine(_dir, "assets", "textures", "spr_05.tim"), [1]);
        File.WriteAllBytes(Path.Combine(_dir, "assets", "textures", "tex_tijo.tim"), [1]);
        var problemas = new List<string>();
        Assert.Equal(1, Ps1Sprites.Gerar(_dir, problemas));
        string tim = Path.Combine(_dir, "assets", "textures", "spr_00.tim");
        Assert.Empty(AssetValidator.Validate(tim, File.ReadAllBytes(tim)));
        Assert.False(File.Exists(Path.Combine(_dir, "assets", "textures", "spr_05.tim")));
        Assert.True(File.Exists(Path.Combine(_dir, "assets", "textures", "tex_tijo.tim"))); // a do usuário fica
        string c = File.ReadAllText(Path.Combine(_dir, "src", "sprites_data.c"));
        Assert.Contains(@"{ ""zumbi"", ""\\ASSETS\\TEXTURES\\SPR_00.TIM;1"", 2, s_spr0_ret, 1536, 6, SPR1_CILINDRICO, 1 },", c, StringComparison.Ordinal);
        Assert.Contains("s_spr0_ret[8] = {0,0,8,16,9,0,8,16};", c, StringComparison.Ordinal);
        Assert.Contains("{ 3, 0, 1, 1024, 0, -2560, 0, 255, 0 },", c, StringComparison.Ordinal); // o fps do atlas (255) e a frente 0
        Assert.Contains("{ 3, 0, 0, 0, 0, 0, 0, 255, 270 },", c, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_SpritePostosCount = 2;", c, StringComparison.Ordinal);
        Assert.Contains(problemas, p => p.Contains("'nao_existe'", StringComparison.Ordinal));
    }

    [Fact]
    public void BigAtlasGoesIn4BitsWithAWarning()
    {
        // 4 quadros de 120x120: não cabem em 128, vão para 256 (a página de 8 bits só tem 128 texels)
        for (int i = 0; i < 4; i++) Png("grande", $"q{i}.png", 120, 120, SKColors.Blue);
        var problemas = new List<string>();
        Assert.Equal(1, Ps1Sprites.Gerar(_dir, problemas));
        byte[] tim = File.ReadAllBytes(Path.Combine(_dir, "assets", "textures", "spr_00.tim"));
        Assert.Equal(0x08u, BitConverter.ToUInt32(tim, 4)); // 4 bits com paleta
        Assert.Contains(problemas, p => p.Contains("4 bits", StringComparison.Ordinal));
    }
}
