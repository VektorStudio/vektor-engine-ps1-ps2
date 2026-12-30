using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Abertura do estúdio (Game Director, submódulo 1): a TIM de 16 bits, o roteiro, o C e o painel.</summary>
public class SplashTests
{
    [Fact]
    public void Tim16HasTheRightLayoutAndCenterColor()
    {
        var rgb = new byte[16 * 10 * 3];
        for (int i = 0; i < 16 * 10; i++)
        {
            rgb[i * 3] = 200;
            rgb[i * 3 + 1] = 100;
            rgb[i * 3 + 2] = 0; // azul 0 + vermelho/verde: nunca vira o preto transparente
        }
        byte[] tim = SplashImage.Tim16(16, 10, rgb);
        Assert.Equal(0x10, BitConverter.ToInt32(tim, 0));
        Assert.Equal(2, BitConverter.ToInt32(tim, 4));                 // 16 bits, sem paleta
        Assert.Equal(12 + 16 * 10 * 2, BitConverter.ToInt32(tim, 8));
        Assert.Equal(16, BitConverter.ToInt16(tim, 16));
        Assert.Equal(10, BitConverter.ToInt16(tim, 18));
        Assert.Equal(20 + 320, tim.Length);
        Assert.Equal(((byte)205, (byte)98, (byte)0), SplashImage.CenterColor(tim)); // 5 bits por cor (200 >> 3 = 25 → 205)
        // preto puro leva o bit STP (não some como transparente)
        Assert.Equal(0x8000, BitConverter.ToUInt16(SplashImage.Tim16(1, 1, [0, 0, 0]), 20));
        Assert.Throws<ArgumentOutOfRangeException>(() => SplashImage.Tim16(321, 10, new byte[321 * 10 * 3]));
        Assert.Null(SplashImage.CenterColor([1, 2, 3]));
        Assert.Equal("\\ASSETS\\SPLASH\\LOGO.TIM;1", SplashImage.CdPath("assets/splash/logo.tim"));
    }

    [Fact]
    public void FlowValidationAndCode()
    {
        var world = new WorldFile { Rooms = [new WorldRoomDef { Id = 1 }] };
        Assert.Empty(new GameFlowDef { SplashLines = ["A", "B"] }.Validate(world));
        Assert.NotEmpty(new GameFlowDef { SplashLines = ["1", "2", "3", "4", "5"] }.Validate(world));
        Assert.NotEmpty(new GameFlowDef { SplashHold = 0 }.Validate(world));
        Assert.NotEmpty(new GameFlowDef { SplashFadeIn = 500 }.Validate(world));
        Assert.NotEmpty(new GameFlowDef { SplashTrack = 1 }.Validate(world));
        Assert.NotEmpty(new GameFlowDef { SplashSound = "NADA" }.Validate(world));
        string c = GameFlowCodegen.Source(new GameFlowDef
        {
            SplashImage = "assets/splash/logo.tim", SplashLines = ["FEITO COM AMOR"], SplashFadeIn = 10, SplashHold = 90, SplashFadeOut = 20,
            SplashSkippable = false, SplashSound = "MENUOK", SplashTrack = 2,
        }, (1, 2, 3));
        Assert.Contains("static const char *const s_SplashLines[1] = {\n    \"FEITO COM AMOR\",\n};", c, StringComparison.Ordinal);
        Assert.Contains("    \"\\\\ASSETS\\\\SPLASH\\\\LOGO.TIM;1\",\n    1,\n    s_SplashLines,\n    10, 90, 20,\n    0,\n    2,\n    \"MENUOK\",\n    { 1, 2, 3 },\n    0,\n    NULL,\n    \"CARREGANDO\",\n    20,\n    0, 1,", c, StringComparison.Ordinal); // depois: sem fases, e a lanterna (desligada)
        // sem abertura: imagem NULL e 0 linhas
        string none = GameFlowCodegen.Source(new GameFlowDef());
        Assert.Contains("    NULL,\n    0,\n    s_SplashLines,", none, StringComparison.Ordinal);
        Assert.False(new GameFlowDef().HasSplash);
    }

    [Fact]
    public void BuildWritesTheGeneratedLogoAndRefusesBadImages()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string tim = Path.Combine(proj, "assets", "splash", "logo.tim");
            if (File.Exists(tim)) File.Delete(tim);
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.True(File.Exists(tim)); // "gerado:logo" vira a TIM
            Assert.Contains("\"\\\\ASSETS\\\\SPLASH\\\\LOGO.TIM;1\"", File.ReadAllText(Path.Combine(proj, "src", "game_flow_data.c")), StringComparison.Ordinal);
            // a imagem não é TIM de 16 bits: recusada
            GameFlowDef f = GameFlowDef.Load(proj);
            File.WriteAllBytes(Path.Combine(proj, "assets", "splash", "ruim.tim"), [1, 2, 3, 4]);
            f.SplashImage = "assets/splash/ruim.tim";
            f.Save(proj);
            Assert.Contains(WorldBuilder.BuildIfPresent(proj)!.Problems, p => p.Contains("16 bits", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Painel da introdução (submódulo 1) grava no roteiro.</summary>
[Collection("Studio")]
public sealed class SplashUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public SplashUiTests()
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

    [AvaloniaFact]
    public void IntroPanelSavesImageTextSoundAndVideo()
    {
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        // uma imagem PNG de 640x480 vira TIM de 320x240 em assets/splash
        string png = Path.Combine(Path.GetTempPath(), $"meu logo {Guid.NewGuid():N}.png");
        using (var bmp = new SkiaSharp.SKBitmap(640, 480))
        {
            bmp.Erase(new SkiaSharp.SKColor(250, 10, 10));
            using var data = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, data.ToArray());
        }
        try
        {
            w.FindControl<ComboBox>("DirectorIntroAssetTypeBox")!.SelectedIndex = 1;
            w.FindControl<TextBox>("DirectorIntroAssetPathBox")!.Text = png;
            w.FindControl<TextBox>("DirectorIntroLegalTextBox")!.Text = "UM ESTUDIO | APRESENTA";
            w.FindControl<ComboBox>("DirectorIntroAudioTypeBox")!.SelectedIndex = 2;
            w.FindControl<TextBox>("DirectorIntroAudioPathBox")!.Text = "2";
            w.FindControl<TextBox>("DirectorIntroHoldBox")!.Text = "90";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            // a prévia (24/10): o monitor mostra a imagem escolhida no lugar do cartão
            Assert.True(w.FindControl<Image>("DirectorCrtImage")!.IsVisible);
            Assert.NotNull(w.FindControl<Image>("DirectorCrtImage")!.Source);
            Assert.False(w.FindControl<Border>("DirectorCrtAssetCard")!.IsVisible);
            Assert.True(w.SaveIntroToFlow());
            GameFlowDef f = GameFlowDef.Load(_project);
            Assert.StartsWith("assets/splash/meu_logo", f.SplashImage, StringComparison.Ordinal);
            byte[] tim = File.ReadAllBytes(Path.Combine(_project, f.SplashImage));
            Assert.Equal(320, BitConverter.ToInt16(tim, 16));
            Assert.Equal(240, BitConverter.ToInt16(tim, 18));
            Assert.Equal(((byte)255, (byte)8, (byte)8), SplashImage.CenterColor(tim));
            Assert.Equal(["UM ESTUDIO", "APRESENTA"], f.SplashLines);
            Assert.Equal(2, f.SplashTrack);
            Assert.Equal(90, f.SplashHold);

            // vídeo que não existe: recusado; o que existe vira a abertura
            w.FindControl<ComboBox>("DirectorIntroAssetTypeBox")!.SelectedIndex = 0;
            w.FindControl<TextBox>("DirectorIntroAssetPathBox")!.Text = "NADA";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            // o monitor avisa que não é um vídeo da aba Vídeos (e volta o cartão)
            Assert.Contains("não é um vídeo da aba Vídeos", w.FindControl<TextBlock>("DirectorCrtAssetLabel")!.Text, StringComparison.Ordinal);
            Assert.True(w.FindControl<Border>("DirectorCrtAssetCard")!.IsVisible);
            Assert.False(w.SaveIntroToFlow());
            w.FindControl<TextBox>("DirectorIntroAssetPathBox")!.Text = "abertura";
            Assert.True(w.SaveIntroToFlow());
            Assert.Equal("ABERTURA", GameFlowDef.Load(_project).IntroVideo);
            // faixa que não é número: recusada
            w.FindControl<TextBox>("DirectorIntroAudioPathBox")!.Text = "dois";
            Assert.False(w.SaveIntroToFlow());
        }
        finally
        {
            File.Delete(png);
            w.Close();
        }
    }
}
