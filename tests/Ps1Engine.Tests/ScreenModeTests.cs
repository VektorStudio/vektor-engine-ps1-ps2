using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Resolução da tela (game_flow.json → screen_config.h): as larguras do GPU, o entrelaçado só com 512/640, a VRAM das
/// texturas depois dos framebuffers e o seletor do Studio. O jogo em cada resolução é provado no DuckStation
/// (CasaFechada em 256, 368, 512, 640x480: ROOMDRAW, CULLTEST, INTERLACETEST...).
/// </summary>
[Collection("Studio")]
public sealed class ScreenModeTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ScreenModeTests()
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

    [Fact]
    public void ValidatesTheWidthsAndInterlace()
    {
        foreach (int w in ScreenMode.Widths) Assert.Empty(ScreenMode.Validate(w, 240));
        Assert.Empty(ScreenMode.Validate(512, 480));
        Assert.Empty(ScreenMode.Validate(640, 480));
        Assert.Contains(ScreenMode.Validate(384, 240), p => p.Contains("não existe", StringComparison.Ordinal));
        Assert.Contains(ScreenMode.Validate(320, 480), p => p.Contains("512 ou 640", StringComparison.Ordinal));
        Assert.Contains(ScreenMode.Validate(320, 256), p => p.Contains("240", StringComparison.Ordinal));
        Assert.Contains(new GameFlowDef { ScreenWidth = 300 }.Validate(null), p => p.StartsWith("resolução", StringComparison.Ordinal));
    }

    [Fact]
    public void TexturesStartAfterTheFramebuffers()
    {
        Assert.Equal(320, ScreenMode.TextureAreaX(256)); // o FMV usa 320x240 nos mesmos lugares
        Assert.Equal(320, ScreenMode.TextureAreaX(320));
        Assert.Equal(384, ScreenMode.TextureAreaX(368));
        Assert.Equal(512, ScreenMode.TextureAreaX(512));
        Assert.Equal(640, ScreenMode.TextureAreaX(640));
        Assert.Equal(new VramRect(0, 0, 640, 480), Assert.Single(ScreenMode.Framebuffers(640, 480)));
        Assert.Equal(2, ScreenMode.Framebuffers(368, 240).Length);

        // 12 texturas 4 bits 64x64 (16x64 unidades) com paleta: na tela de 640 todas à direita de x = 640, sem sobrepor
        var px = Enumerable.Range(0, 64 * 64).Select(i => new RgbaColor((byte)(i * 7), (byte)(i * 13), (byte)(i % 16 * 16), 255)).ToArray();
        byte[] tim = TimTextureCompiler.Compile(64, 64, px, TimBppMode.Bpp4);
        var many = Enumerable.Range(0, 12).Select(i => ($"T{i:00}.TIM", tim)).ToList();
        VramLayout wide = VramAllocator.Allocate(many, [], 640, 480);
        Assert.True(wide.Success, string.Join("; ", wide.Errors));
        Assert.All(wide.Placements, p => Assert.True(p.Image.X >= 640));
        Assert.All(wide.Placements, p => Assert.True(p.Clut!.Value.Y >= 480 && p.Clut.Value.X + p.Clut.Value.W <= 640));
        Assert.Empty(VramAllocator.FindOverlaps(wide));
        Assert.Single(wide.Framebuffers);
        // o padrão continua 320x240
        VramLayout normal = VramAllocator.Allocate(many);
        Assert.Contains(normal.Placements, p => p.Image.X < 640);
        Assert.Equal(2, normal.Framebuffers.Length);
    }

    [Fact]
    public void PlayerWidthsMakeTheWidthAVariableAndReserveTheLargest()
    {
        var f = new GameFlowDef { ScreenWidth = 320, PlayerScreenWidths = [640, 512, 320] };
        Assert.Equal([320, 512, 640], ScreenMode.WidthsOf(f)); // a do roteiro primeiro, sem repetir
        Assert.Empty(f.Validate(null));
        string h = ScreenMode.Header(320, 240, ScreenMode.WidthsOf(f));
        Assert.Contains("#define SCREEN_W g_ScreenW\n", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_W_DEFAULT 320\n", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_W_MAX 640\n", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_WIDTHS { 320, 512, 640 }", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_WIDTH_COUNT 1", ScreenMode.Header(320, 240), StringComparison.Ordinal); // sem larguras: número fixo
        Assert.Contains("#define SCREEN_W 320\n", ScreenMode.Header(320, 240), StringComparison.Ordinal);
        // a VRAM das texturas começa depois da maior tela
        string dir = Path.Combine(Path.GetTempPath(), "sm_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            f.Save(dir);
            Assert.Equal((640, 240), ScreenMode.Of(dir));
            Assert.Equal(640, ScreenMode.TextureAreaX(ScreenMode.Of(dir).Width));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
        // 480 linhas não troca no jogo; largura que não existe
        Assert.Contains(new GameFlowDef { ScreenWidth = 640, ScreenHeight = 480, PlayerScreenWidths = [512] }.Validate(null), p => p.Contains("240 linhas", StringComparison.Ordinal));
        Assert.Equal([640], ScreenMode.WidthsOf(new GameFlowDef { ScreenWidth = 640, ScreenHeight = 480, PlayerScreenWidths = [512] }));
        Assert.Contains(new GameFlowDef { PlayerScreenWidths = [300] }.Validate(null), p => p.Contains("300 não existe", StringComparison.Ordinal));
    }

    [Fact]
    public void GeneratesTheHeaderAndTheNarrowFontLimit()
    {
        string h = ScreenMode.Header(640, 480);
        Assert.Contains("#define SCREEN_W 640", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_H 480", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_INTERLACED 1", h, StringComparison.Ordinal);
        Assert.Contains("#define FNT_COLS", h, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", h, StringComparison.Ordinal);
        Assert.Contains("#define SCREEN_INTERLACED 0", ScreenMode.Header(320, 240), StringComparison.Ordinal);
        // o exemplo é 320x240 e o arquivo do projeto é o que o Core gera
        Assert.Equal(ScreenMode.Header(320, 240), File.ReadAllText(Path.Combine(_project, "include", "screen_config.h")));
        // na tela de 256 a fonte da BIOS tem 30 colunas: os textos do roteiro até 28 letras
        var f = new GameFlowDef { ScreenWidth = 256, Title = new string('A', 30) };
        Assert.Contains(f.Validate(null), p => p.Contains("28 letras", StringComparison.Ordinal));
        f.ScreenWidth = 320;
        Assert.DoesNotContain(f.Validate(null), p => p.Contains("letras", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void StudioSelectorSavesTheResolution()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.SetScreenMode(512, 480));
        GameFlowDef saved = GameFlowDef.Load(_project);
        Assert.Equal((512, 480), (saved.ScreenWidth, saved.ScreenHeight));
        Assert.False(w.SetScreenMode(368, 480)); // entrelaçado só com 512/640: não grava
        Assert.Equal((512, 480), (GameFlowDef.Load(_project).ScreenWidth, GameFlowDef.Load(_project).ScreenHeight));
        Assert.True(w.SetScreenMode(320, 240));
        w.Close();
    }
}
