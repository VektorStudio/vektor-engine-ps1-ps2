using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;
using Ps1Engine.Studio;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Editor de vídeo: regras do PS1, operações da linha do tempo, .srt, montagem dos quadros, som, AVI e o build até o .STR.</summary>
public class VideoEditorTests
{
    private static string TempDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "ps1edit_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void RulesFollowThePs1Limits()
    {
        // 37800 Hz estéreo = 18,75 setores de som por segundo; 150 − 18,75 = 131,25 de vídeo; a 15 quadros/s, 8,75 por quadro
        Assert.Equal(18.75, Ps1VideoRules.AudioSectorsPerSecond(37800, true), 6);
        Assert.Equal(8.75, Ps1VideoRules.VideoSectorsPerFrame(15, 37800, true), 6);
        Assert.Equal((150 - 4.6875) / 15, Ps1VideoRules.VideoSectorsPerFrame(15, 18900, false), 6);
        Assert.Equal(150L * 2352 * 10, Ps1VideoRules.CdSize(10));
        var e = VideoEdit.New("A", "a");
        e.Tracks[4].Clips.Add(new EditClip { Duration = 2, Text = "oi" });
        Assert.DoesNotContain(Ps1VideoRules.Check(e), r => r.Blocks);
        e.Width = 300;
        Assert.Contains(Ps1VideoRules.Check(e), r => r.Blocks && r.Text.Contains("16", StringComparison.Ordinal));
        e.Width = 320;
        e.Fps = 25;
        Assert.Contains(Ps1VideoRules.Check(e), r => r.Blocks && r.Text.Contains("quadros", StringComparison.Ordinal));
        e.Fps = 15;
        e.AudioRate = 44100;
        Assert.Contains(Ps1VideoRules.Check(e), r => r.Blocks);
        e.AudioRate = 37800;
        e.Tracks[4].Clips[0].Duration = 3600; // 1 h não cabe no CD
        Assert.Contains(Ps1VideoRules.Check(e), r => r.Blocks && r.Text.Contains("650", StringComparison.Ordinal));
    }

    [Fact]
    public void TimelineOperationsSplitTrimSnapPasteAndUndo()
    {
        var ed = new VideoEditEditor();
        ed.Open(VideoEdit.New("T", "t"));
        // mídia vai para a faixa do tipo, na agulha
        ed.Playhead = 1;
        int i = ed.AddMedia("edits/media/filme.mp4", 4);
        Assert.Equal(0, ed.Track); // Vídeo 1
        Assert.Equal(1, ed.Selected!.Start);
        Assert.Equal(EditTrackKind.Audio, ed.Edit.Tracks[ed.Edit.Tracks.FindIndex(t => t.Clips.Count == 0 && t.Kind == EditTrackKind.Audio)].Kind);
        Assert.Equal(-1, ed.AddMedia("x.txt"));
        // dividir no cursor: a 2ª parte começa no cursor e corta a origem junto
        ed.Select(0, i);
        ed.Playhead = 2.5;
        Assert.True(ed.SplitAtPlayhead());
        List<EditClip> clips = ed.Edit.Tracks[0].Clips;
        Assert.Equal(2, clips.Count);
        Assert.Equal(1.5, clips[0].Duration, 6);
        Assert.Equal(2.5, clips[1].Start, 6);
        Assert.Equal(1.5, clips[1].In, 6);
        Assert.Equal(2.5, clips[1].Duration, 6);
        // desfazer volta a 1 pedaço; refazer, 2
        Assert.True(ed.Undo());
        Assert.Single(ed.Edit.Tracks[0].Clips);
        Assert.True(ed.Redo());
        Assert.Equal(2, ed.Edit.Tracks[0].Clips.Count);
        // aparar o começo do 2º: a origem anda junto e o fim fica
        ed.Select(0, 1);
        ed.BeginDrag();
        ed.DragTrim(left: true, 3.0);
        ed.EndDrag();
        Assert.Equal(3.0, ed.Selected!.Start, 6);
        Assert.Equal(2.0, ed.Selected.In, 6);
        Assert.Equal(5.0, ed.Selected.End, 6);
        // mover com ímã: solto em 2,53 gruda no fim do 1º pedaço (2,5)
        ed.SnapDistance = 0.1;
        ed.BeginDrag();
        ed.DragMove(2.53);
        ed.EndDrag();
        Assert.Equal(2.5, ed.Selected!.Start, 6);
        // um arrasto = uma entrada no desfazer
        Assert.True(ed.Undo());
        Assert.Equal(3.0, ed.Selected!.Start, 6);
        // copiar e colar na agulha
        Assert.True(ed.Copy());
        ed.Playhead = 10;
        Assert.True(ed.Paste());
        Assert.Equal(10, ed.Selected!.Start, 6);
        Assert.Equal(3, ed.Edit.Tracks[0].Clips.Count);
        // texto: legenda e título nas faixas deles
        ed.Playhead = 0;
        ed.AddText(EditTrackKind.Titulo, "CAPÍTULO 1");
        Assert.Equal(EditTrackKind.Titulo, ed.SelectedTrack!.Kind);
        Assert.True(ed.DeleteSelected());
        Assert.Null(ed.Selected);
    }

    [Fact]
    public void SrtBecomesSubtitlesInOneUndoStep()
    {
        const string srt = "1\r\n00:00:01,000 --> 00:00:03,500\r\nOlá, <i>mundo</i>!\r\nSegunda linha\r\n\r\n2\r\n00:00:04.25 --> 00:00:05,000\r\nFim\r\n";
        List<EditClip> subs = VideoEditEditor.ParseSrt(srt);
        Assert.Equal(2, subs.Count);
        Assert.Equal(1.0, subs[0].Start, 6);
        Assert.Equal(2.5, subs[0].Duration, 6);
        Assert.Equal("Olá, mundo!\nSegunda linha", subs[0].Text);
        Assert.Equal(4.25, subs[1].Start, 6);
        var ed = new VideoEditEditor();
        ed.Open(VideoEdit.New("T", "t"));
        int tracks = ed.Edit.Tracks.Count;
        Assert.Equal(2, ed.ImportSrt(srt));
        Assert.Equal(tracks + 1, ed.Edit.Tracks.Count);
        Assert.Equal(2, ed.Edit.Tracks[^1].Clips.Count);
        Assert.True(ed.Undo());
        Assert.Equal(tracks, ed.Edit.Tracks.Count); // faixa e legendas saem juntas
    }

    private static FontsFile SampleFonts() => new()
    {
        Fonts = [new GameFontDef { Id = "PIXEL", Source = "pacote:pressstart2p/PressStart2P-Regular.ttf", Size = 16, Outline = 1 }],
        Styles = [new TextStyleDef { Id = "BRANCO", Font = "PIXEL", Color = [255, 255, 255], Align = TextAlign.Centro, Speed = 0 }],
    };

    [Fact]
    public void TextTracksRenderAtTheirTimesAndTheAviIsValid()
    {
        string proj = TempDir();
        try
        {
            VideoEdit e = VideoEdit.New("TXT", "texto");
            e.Tracks[5].Clips.Add(new EditClip { Start = 0.5, Duration = 1, Text = "OI", X = 160, Y = 100 });
            e.Tracks[4].Clips.Add(new EditClip { Start = 0, Duration = 2, Text = "legenda", FadeIn = 1 });
            var media = new MediaCache(proj, null, Path.Combine(proj, "cache"));
            var r = new EditRenderer(e, SampleFonts(), media);
            int Lit(RgbFrame f, int y0, int y1) => Enumerable.Range(y0 * 320, (y1 - y0) * 320).Count(i => f.Pixels[i * 3] > 200);
            // título só entre 0,5 e 1,5 s, em volta de y = 100
            Assert.Equal(0, Lit(r.Frame(0), 90, 130));
            Assert.True(Lit(r.Frame(15), 90, 130) > 30); // 1 s
            Assert.Equal(0, Lit(r.Frame(25), 90, 130)); // 1,67 s
            // legenda embaixo; com entrada suave de 1 s, em 0 s some e em 1 s está inteira
            Assert.Equal(0, Lit(r.Frame(0), 180, 240));
            Assert.True(Lit(r.Frame(15), 180, 240) > 30);
            Assert.Equal(30, e.FrameCount);
            // AVI: tamanho exato pelas contas do cabeçalho, 30 quadros, som 37800 estéreo
            string avi = Path.Combine(proj, "x.avi");
            r.WriteAvi(avi);
            byte[] b = File.ReadAllBytes(avi);
            Assert.Equal("RIFF", Encoding.ASCII.GetString(b, 0, 4));
            Assert.Equal(b.Length - 8, BitConverter.ToInt32(b, 4));
            Assert.Equal("AVI ", Encoding.ASCII.GetString(b, 8, 4));
            int avih = Encoding.ASCII.GetString(b).IndexOf("avih", StringComparison.Ordinal);
            Assert.Equal(30, BitConverter.ToInt32(b, avih + 8 + 16)); // dwTotalFrames
            int n00 = Encoding.ASCII.GetString(b).Split("00db").Length - 1, n01 = Encoding.ASCII.GetString(b).Split("01wb").Length - 1;
            Assert.True(n00 >= 30 && n01 >= 30);
            if (Ffmpeg.Find() is { } ff) Assert.InRange(Ffmpeg.Duration(ff, avi) ?? 0, 1.95, 2.05); // o FFmpeg lê o AVI
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }

    [Fact]
    public void FfmpegMediaComesBackExactlyAndMixes()
    {
        if (Ffmpeg.Find() is not { } ff) return; // sem o FFmpeg (tools/ffmpeg) este computador não lê mídia
        string proj = TempDir();
        try
        {
            Directory.CreateDirectory(Path.Combine(proj, "edits", "media"));
            // vídeo: o gerado do Studio (AVI sem compressão) volta igual, quadro a quadro
            VideoGenerator.WriteAvi("cartela", Path.Combine(proj, "edits", "media", "cartela.avi"));
            // imagem com transparência: um quadrado vermelho no meio de um PNG transparente
            using (var bmp = new SKBitmap(new SKImageInfo(320, 240, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bmp.Erase(SKColors.Transparent);
                for (int y = 100; y < 140; y++)
                {
                    for (int x = 140; x < 180; x++) bmp.SetPixel(x, y, new SKColor(255, 0, 0, 255));
                }
                using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(proj, "edits", "media", "quadrado.png"), data.ToArray());
            }
            VideoEdit e = VideoEdit.New("MIX", "mistura");
            var video = new EditClip { Source = "edits/media/cartela.avi", Start = 0, Duration = 2, In = 1 };
            var image = new EditClip { Source = "edits/media/quadrado.png", Start = 1, Duration = 1 };
            e.Tracks[0].Clips.Add(video);
            e.Tracks[1].Clips.Add(image);
            e.Tracks[2].Clips.Add(new EditClip { Source = "edits/media/cartela.avi", Start = 0, Duration = 2, Volume = 0 }); // mudo
            var media = new MediaCache(proj, ff, Path.Combine(proj, "cache"));
            var r = new EditRenderer(e, new FontsFile(), media);
            Assert.Empty(r.PrepareAll());
            // quadro 5 da edição = quadro 15 + 5 da cartela (corte de 1 s); sem a imagem ainda
            RgbFrame got = r.Frame(5), want = VideoGenerator.Frame("cartela", 20);
            Assert.Equal(want.Pixels, got.Pixels);
            // em 1,5 s a imagem cobre o meio de vermelho e deixa o resto do vídeo
            RgbFrame mid = r.Frame(22), under = VideoGenerator.Frame("cartela", 37);
            int c = (120 * 320 + 160) * 3, edge = (10 * 320 + 10) * 3;
            Assert.Equal([255, 0, 0], mid.Pixels[c..(c + 3)]);
            Assert.Equal(under.Pixels[edge..(edge + 3)], mid.Pixels[edge..(edge + 3)]);
            // som: o do vídeo (100%) entra; a faixa de som a 0% não soma; 2 s x 37800 x 2 canais
            short[] mix = r.MixAudio();
            Assert.Equal(30 * 2520 * 2, mix.Length);
            Assert.Contains(mix, s => Math.Abs((int)s) > 1000);
            // volume 50%: metade
            video.Volume = 50;
            short[] half = new EditRenderer(e, new FontsFile(), media).MixAudio();
            int k = Array.IndexOf(mix, mix.MaxBy(s => Math.Abs((int)s))); // a amostra mais forte
            Assert.InRange(half[k], mix[k] / 2 - 2, mix[k] / 2 + 2);
            // GIF curto repete até o fim do pedaço
            Assert.Null(Ffmpeg.Run(ff, ["-v", "error", "-y", "-f", "lavfi", "-i", "testsrc=size=64x48:rate=10", "-t", "1", Path.Combine(proj, "edits", "media", "anim.gif")]));
            var gif = new EditClip { Source = "edits/media/anim.gif", Duration = 3 };
            Assert.Null(media.PrepareVideo(gif, e));
            Assert.NotNull(media.VideoFrame(gif, e, 44)); // 3 s x 15 = 45 quadros
            Assert.NotEqual(media.VideoFrame(gif, e, 0), media.VideoFrame(gif, e, 5)); // anima
            // arquivo que não existe: erro claro
            Assert.Contains("não existe", media.PrepareVideo(new EditClip { Source = "nada.mp4", Duration = 1 }, e), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }

    [Fact]
    public void BuildTurnsTheEditIntoAStrForTheGame()
    {
        if (Ffmpeg.Find() is null || VideoEncoder.FindTool() is null) return; // precisa do FFmpeg e do psxavenc
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            Directory.CreateDirectory(Path.Combine(proj, "edits", "media"));
            VideoGenerator.WriteAvi("cartela", Path.Combine(proj, "edits", "media", "cartela.avi"));
            VideoEdit e = VideoEdit.New("CENA1", "cena");
            e.Tracks[0].Clips.Add(new EditClip { Source = "edits/media/cartela.avi", Duration = 2 });
            e.Tracks[5].Clips.Add(new EditClip { Start = 0.5, Duration = 1.5, Text = "CENA 1", X = 160, Y = 40 });
            e.Save(proj);
            VideosFile vf = VideosFile.Load(proj);
            vf.Videos.Add(new VideoDef { Id = "CENA1", Name = "cena", Source = "edicao:CENA1", Width = 160, Height = 112 }); // o tamanho vem da edição
            vf.Save(proj);
            VideoBuildResult res = GameVideos.Build(proj);
            Assert.True(res.Ok, string.Join("; ", res.Problems));
            StrInfo info = res.Videos.Single(v => v.Video.Id == "CENA1").Info;
            Assert.InRange(info.Frames, 28, 30); // o psxavenc pode deixar o(s) último(s) quadro(s) de fora (a cartela de 60 vira 58)
            Assert.Equal((320, 240), (info.Width, info.Height));
            Assert.True(info.AudioSectors > 0);
            // de novo sem mudar nada: não converte (a impressão digital bate)
            DateTime t = File.GetLastWriteTimeUtc(VideosFile.StrPath(proj, "CENA1"));
            Assert.True(GameVideos.Build(proj).Ok);
            Assert.Equal(t, File.GetLastWriteTimeUtc(VideosFile.StrPath(proj, "CENA1")));
            // mudar o texto muda a impressão digital
            string before = EditBuild.Fingerprint(proj, "edicao:CENA1");
            e.Tracks[5].Clips[0].Text = "CENA 2";
            e.Save(proj);
            Assert.NotEqual(before, EditBuild.Fingerprint(proj, "edicao:CENA1"));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}

/// <summary>Aba Editor de vídeo pela interface: nova edição, texto pelo inspetor, legendas .srt, mídia e a foto.</summary>
[Collection("Studio")]
public sealed class VideoEditorUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public VideoEditorUiTests()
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
    public void TabCreatesEditsTextSubtitlesAndMedia()
    {
        var w = new MainWindow { Width = 1700, Height = 1100 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.FlushEdit();
        Assert.False(Directory.Exists(Path.Combine(_project, "edits"))); // abrir a aba não cria edição nenhuma
        Assert.True(w.NewEdit());
        Assert.True(File.Exists(VideoEdit.PathIn(_project, "EDICAO")));
        // título pelo botão e o texto pelo inspetor
        w.EditEditor.Playhead = 0;
        w.EditEditor.AddText(EditTrackKind.Titulo, "Título");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        TextBox text = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(w.EditInspectorPanel!).OfType<TextBox>().Single(t => t.AcceptsReturn);
        text.Text = "A CASA\nCAPÍTULO 1";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.FlushEdit();
        VideoEdit saved = VideoEdit.Load(VideoEdit.PathIn(_project, "EDICAO"));
        Assert.Equal("A CASA\nCAPÍTULO 1", saved.Tracks.Single(t => t.Kind == EditTrackKind.Titulo).Clips.Single().Text);
        // legendas .srt
        Assert.Equal(1, w.ImportSrtText("1\n00:00:00,500 --> 00:00:02,000\nOlá\n"));
        // imagem: copiada para edits/media e posta na faixa de imagem
        string png = Path.Combine(Path.GetTempPath(), $"img_{Guid.NewGuid():N}.png");
        using (var bmp = new SKBitmap(64, 64))
        {
            bmp.Erase(SKColors.Blue);
            using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, data.ToArray());
        }
        try
        {
            Assert.True(w.AddEditMedia(png) >= 0);
            Assert.True(File.Exists(Path.Combine(_project, "edits", "media", Path.GetFileName(png))));
            Assert.Equal(EditTrackKind.Imagem, w.EditEditor.SelectedTrack!.Kind);
        }
        finally
        {
            File.Delete(png);
        }
        // a prévia desenha o quadro (o título no meio do tempo)
        w.SeekEdit(1);
        Assert.NotNull(w.EditPreviewImage!.Source);
        MainWindow.AbrirAba(w.FindControl<TabItem>("EditorTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        if (Ffmpeg.Find() != null)
        {
            // espera o FFmpeg ler a imagem (fora da linha da interface) e redesenha
            for (int i = 0; i < 100 && w.EditEditor.Edit.Tracks.SelectMany(t => t.Clips).Any(c => c.Source.Length > 0) && System.Threading.Thread.CurrentThread.IsAlive; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(50);
            }
            w.RenderEditPreview();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "editor_video.png"));
        w.Close();
    }
}
