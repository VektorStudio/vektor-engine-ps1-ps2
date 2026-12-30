using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Vídeo gravado (FMV): leitura do .STR, vídeo gerado, conversão pelo psxavenc, C gerado, cenas de vídeo e a aba.</summary>
public class VideosTests
{
    private static string ReferenceStr() =>
        Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "assets", "video", "abertura.str");

    [Fact]
    public void ReadsTheReferenceStr()
    {
        StrInfo info = StrFile.Read(File.ReadAllBytes(ReferenceStr()));
        Assert.True(info.Ok, string.Join("; ", info.Problems));
        Assert.Equal(320, info.Width);
        Assert.Equal(240, info.Height);
        Assert.InRange(info.Frames, 55, 60);            // 4 s a 15 quadros/s
        Assert.Equal(37800, info.AudioRate);
        Assert.True(info.Stereo);
        Assert.True(info.VideoSectors + info.AudioSectors <= info.Sectors); // o resto é enchimento no fim dos quadros
        Assert.InRange(info.AudioSectors, info.Sectors / 8 - 1, info.Sectors / 8 + 1); // 1 setor de som em cada 8 (37800 Hz estéreo, velocidade dupla)
        Assert.InRange(info.Seconds, 3.8, 4.1);
        Assert.Empty(AssetValidator.Validate("x.str", File.ReadAllBytes(ReferenceStr())));
    }

    [Fact]
    public void RejectsBrokenStr()
    {
        byte[] good = File.ReadAllBytes(ReferenceStr());
        Assert.False(StrFile.Read(good[..^1]).Ok);                    // tamanho errado
        byte[] sub = (byte[])good.Clone();
        sub[2336 * 3 + 6] ^= 0x20;                                     // subcabeçalho com cópias diferentes
        Assert.Contains(StrFile.Read(sub).Problems, p => p.Contains("subcabeçalho", StringComparison.Ordinal));
        // um pedaço de quadro some: o quadro fica incompleto
        int firstVideo = Enumerable.Range(0, good.Length / 2336).First(i => BitConverter.ToUInt16(good, i * 2336 + 8) == 0x0160);
        byte[] missing = [.. good[..(firstVideo * 2336)], .. good[((firstVideo + 1) * 2336)..]];
        Assert.False(StrFile.Read(missing).Ok);
    }

    [Fact]
    public void GeneratedVideoHasFixedCornersAndAValidAvi()
    {
        RgbFrame first = VideoGenerator.Frame("cartela", 0), last = VideoGenerator.Frame("cartela", VideoGenerator.FrameCount("cartela") - 1);
        foreach (var (x, y) in VideoGenerator.CheckPoints) Assert.Equal(first.Average(x, y), last.Average(x, y)); // os cantos não mudam
        Assert.Equal(((byte)220, (byte)40, (byte)40), last.Average(40, 40));
        string avi = Path.Combine(Path.GetTempPath(), $"t_{Guid.NewGuid():N}.avi");
        try
        {
            VideoGenerator.WriteAvi("cartela", avi);
            byte[] d = File.ReadAllBytes(avi);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(d, 0, 4));
            Assert.Equal(d.Length - 8, BitConverter.ToInt32(d, 4));
            Assert.Equal("AVI ", System.Text.Encoding.ASCII.GetString(d, 8, 4));
            // 60 quadros de 320x240x3 + o som
            Assert.True(d.Length > 60 * 320 * 240 * 3);
        }
        finally
        {
            File.Delete(avi);
        }
    }

    [Fact]
    public void ValidationAndArguments()
    {
        Assert.Empty(new VideoDef { Id = "INTRO", Source = "videos/a.mp4" }.Validate());
        Assert.NotEmpty(new VideoDef { Id = "NOME_LONGO_DEMAIS", Source = "a.mp4" }.Validate());
        Assert.NotEmpty(new VideoDef { Id = "A", Source = "" }.Validate());
        Assert.NotEmpty(new VideoDef { Id = "A", Source = "a.mp4", Width = 330 }.Validate());
        Assert.NotEmpty(new VideoDef { Id = "A", Source = "a.mp4", Width = 300 }.Validate()); // não é múltiplo de 16
        Assert.NotEmpty(new VideoDef { Id = "A", Source = "a.mp4", AudioRate = 44100 }.Validate());
        Assert.NotEmpty(new VideoDef { Id = "A", Source = "gerado:nada" }.Validate());
        var f = new VideosFile { Videos = [new VideoDef { Id = "A", Source = "x" }, new VideoDef { Id = "A", Source = "y" }] };
        Assert.Contains(f.Validate(), p => p.Contains("dois vídeos", StringComparison.Ordinal));
        List<string> args = VideoEncoder.Arguments(new VideoDef { Fps = 10, AudioRate = 18900, Stereo = false, Width = 256, Height = 240 }, "in.mp4", "out.str");
        Assert.Equal(["-q", "-t", "str", "-f", "18900", "-c", "1", "-b", "4", "-v", "v2", "-s", "256x240", "-r", "10", "-x", "2", "in.mp4", "out.str"], args);
    }

    [Fact]
    public void CodegenListsVideosIntroAndTheColorCheck()
    {
        StrInfo info = StrFile.Read(File.ReadAllBytes(ReferenceStr()));
        var v = new VideoDef { Id = "ABERTURA", Source = "gerado:cartela" };
        var other = new VideoDef { Id = "FILME", Source = "videos/f.mp4", Skippable = false };
        string c = VideoCodegen.Source([(other, info), (v, info)], "ABERTURA");
        Assert.Contains($"{{ \"FILME\", \"\\\\ASSETS\\\\VIDEO\\\\FILME.STR;1\", {info.Frames}, 320, 240, 0, 0 }},", c, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_VideoCount = 2;", c, StringComparison.Ordinal);
        Assert.Contains("const int32_t g_IntroVideo = 1;", c, StringComparison.Ordinal);
        // conferência só do vídeo gerado (o Studio sabe cada quadro dele): o índice 1 e as cores dos cantos
        Assert.Contains("const FmvCheck g_VideoCheck = { 1, { 40, 280, 40, 280 }, { 40, 40, 200, 200 }, { { 220, 40, 40 },", c, StringComparison.Ordinal);
        Assert.Contains("g_VideoCheck = { -1,", VideoCodegen.Source([(other, info)], null), StringComparison.Ordinal);
        Assert.Contains("g_IntroVideo = -1;", VideoCodegen.Source([], null), StringComparison.Ordinal);
    }

    [Fact]
    public void CutsceneCanPlayAVideo()
    {
        var c = new CutsceneDef { Id = "FILME", Room = 1, Video = "ABERTURA", Duration = 4 };
        Assert.Empty(c.Validate(new WorldFile { Rooms = [new WorldRoomDef { Id = 1 }] })); // sem câmera: é de vídeo
        Assert.NotEmpty(new CutsceneDef { Id = "X", Room = 1 }.Validate(null));             // sem câmera nem vídeo
        string src = CutsceneCodegen.Source(new CutscenesFile { Cutscenes = [c] }, ["OUTRO", "ABERTURA"]);
        Assert.Contains(", 0, 0, 0, 0, 0, 1, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL, 0, 0, NULL },", src, StringComparison.Ordinal); // vídeo índice 1 (e sem tremor nem volume da música, DT-192 e DT-333)
        Assert.Contains("const int32_t g_CutsceneCheckIndex = -1;", src, StringComparison.Ordinal);       // nenhuma cena do motor
    }

    [Fact]
    public void BuildConvertsWithThePsxavencOrUsesTheExistingStr()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            string str = VideosFile.StrPath(proj, "ABERTURA");
            Assert.True(File.Exists(str));
            if (VideoEncoder.FindTool() is not null)
            {
                // com o psxavenc: mudar as opções converte de novo (e o .str muda de tamanho)
                VideosFile f = VideosFile.Load(proj);
                f.Videos[0].Fps = 10;
                f.Save(proj);
                long before = new FileInfo(str).Length;
                VideoBuildResult r = GameVideos.Build(proj);
                Assert.True(r.Ok, string.Join("; ", r.Problems));
                Assert.Contains(r.Log, l => l.Contains("convertendo", StringComparison.Ordinal));
                StrInfo info = StrFile.Read(File.ReadAllBytes(str));
                Assert.InRange(info.Frames, 36, 41); // 4 s a 10 quadros/s
                Assert.NotEqual(before, new FileInfo(str).Length);
                // sem mudança: não converte de novo
                Assert.DoesNotContain(GameVideos.Build(proj).Log, l => l.Contains("convertendo", StringComparison.Ordinal));
            }
            // o build gera o C dos vídeos com a abertura do roteiro
            VideoBuildResult ok = GameVideos.Build(proj);
            Assert.True(ok.Ok, string.Join("; ", ok.Problems));
            string c = File.ReadAllText(Path.Combine(proj, "src", "video_data.c"));
            Assert.True(c.Contains("const int32_t g_IntroVideo = 0;", StringComparison.Ordinal), c + " | flow: " + File.ReadAllText(Path.Combine(proj, "game_flow.json")));
            // vídeo de abertura que não existe: recusado
            GameFlowDef flow = GameFlowDef.Load(proj);
            flow.IntroVideo = "NADA";
            flow.Save(proj);
            Assert.Contains(GameVideos.Build(proj).Problems, p => p.Contains("NADA", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Aba Vídeos pela interface: vídeo gerado, campos, abertura e o vídeo numa cena.</summary>
[Collection("Studio")]
public sealed class VideosUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public VideosUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        CliContractsTests.UseExampleVideos(_project); // o projeto de exemplo, não o trabalho em andamento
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
    public void TabAddsGeneratedVideoAppliesFieldsAndSetsIntro()
    {
        var w = new MainWindow { Width = 1600, Height = 1000 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Single(w.VideosData.Videos);
        Assert.Equal("ABERTURA", w.VideosData.Videos[0].Id);

        // vídeo gerado de novo: nome curto livre
        Assert.True(w.AddGeneratedVideo());
        Assert.Equal("ABERTUR2", w.VideosData.Videos[1].Id);
        // campos: nome curto, 10 quadros/s, som mono
        ((TextBox)w.VideoFields["id"]).Text = "LOGO";
        ((ComboBox)w.VideoFields["fps"]).SelectedIndex = 0;   // 10
        ((ComboBox)w.VideoFields["audio"]).SelectedIndex = 3; // 18900 mono
        Assert.True(w.ApplyVideoFields());
        VideosFile saved = VideosFile.Load(_project);
        Assert.Equal("LOGO", saved.Videos[1].Id);
        Assert.Equal(10, saved.Videos[1].Fps);
        Assert.Equal(18900, saved.Videos[1].AudioRate);
        Assert.False(saved.Videos[1].Stereo);
        // nome inválido: recusado
        ((TextBox)w.VideoFields["id"]).Text = "logo com espaco";
        Assert.False(w.ApplyVideoFields());

        // um vídeo importado vai para a pasta videos
        string src = Path.Combine(Path.GetTempPath(), $"meu filme {Guid.NewGuid():N}.mp4");
        File.WriteAllBytes(src, [1, 2, 3]);
        try
        {
            Assert.True(w.AddVideoFile(src));
            Assert.StartsWith("videos/meu filme", VideosFile.Load(_project).Videos[2].Source, StringComparison.Ordinal);
            Assert.Equal("MEU_FILM", VideosFile.Load(_project).Videos[2].Id);
        }
        finally
        {
            File.Delete(src);
        }

        // a cena pode tocar o vídeo (inspetor da cena) e o vídeo usado por uma cena não sai
        w.ShowCutsceneDock(true);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.CutEditor.Select(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        ((ComboBox)w.CutFields["video"]).SelectedIndex = 2; // LOGO
        Assert.True(w.ApplyCutInspector());
        Assert.Equal("LOGO", w.CutEditor.Current!.Video);
        w.VideoList!.SelectedIndex = 1;
        Assert.False(w.DeleteSelectedVideo());
        w.Close();
    }
}
