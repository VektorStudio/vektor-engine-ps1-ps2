using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Video.Editing;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>O 🎞 Editor de vídeo da janela do PS2 (Ps2EditorVideoPanel) e as regras do PS2 na edição (Ps2VideoRules).</summary>
[Collection("Ps2")]
public sealed class Ps2EditorVideoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2edvideo_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2EditorVideoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // a pasta temporária fica para o sistema limpar
        }
    }

    [Fact]
    public void RegrasDoPs2NaEdicao()
    {
        VideoEdit e = Ps2VideoRules.New("ABC", "ABC");
        e.Tracks[0].Clips.Add(new EditClip { Source = "x.mp4", Duration = 1 });
        Assert.Empty(e.Validate());
        Assert.Equal((640, 448, 30), (e.Width, e.Height, e.Fps));
        e.Width = 720;
        e.Height = 450;
        e.Fps = 60;
        Assert.Equal(3, e.Validate().Count);
        (e.Width, e.Height, e.Fps, e.AudioRate) = (320, 240, 24, 44100); // 44100 / 24 não dá um número inteiro de amostras
        Assert.Single(e.Validate());
        // a mesma edição como PS1 segue as regras do MDEC
        e.Console = "ps1";
        Assert.Contains(e.Validate(), p => p.Contains("XA", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void AdicionaCortaOrdenaESalvaNoFormatoDoPs1()
    {
        File.WriteAllBytes(Path.Combine(_dir, "a.png"), [1]);
        File.WriteAllBytes(Path.Combine(_dir, "b.png"), [2]);
        var painel = new Ps2EditorVideoPanel(_dir);
        var mensagens = new List<string>();
        painel.StatusMudou += mensagens.Add;
        Assert.Equal(-1, painel.AdicionarClipe("nao_existe.mp4"));
        Assert.Contains("não existe", painel.Status, StringComparison.Ordinal);
        Assert.Equal(0, painel.AdicionarClipe("a.png"));
        painel.Editor.Playhead = 3;
        Assert.Equal(1, painel.AdicionarClipe(Path.Combine(_dir, "b.png")));
        List<EditClip> pedacos = painel.Editor.Edit.Tracks.First(t => t.Kind == EditTrackKind.Imagem).Clips;
        Assert.Equal(["a.png", "b.png"], pedacos.Select(c => c.Source)); // dentro do projeto: caminho relativo
        // cortar o b no meio
        painel.Editor.Playhead = 4.5;
        Assert.True(painel.Cortar());
        Assert.Equal(3, pedacos.Count);
        Assert.Equal((3.0, 1.5), (pedacos[1].Start, pedacos[1].Duration));
        Assert.Equal((4.5, 1.5, 1.5), (pedacos[2].Start, pedacos[2].In, pedacos[2].Duration));
        // passar o a para depois do 1º pedaço do b
        painel.Editor.Select(painel.Editor.Edit.Tracks.IndexOf(painel.Editor.Edit.Tracks.First(t => t.Kind == EditTrackKind.Imagem)), 0);
        Assert.True(painel.MoverClipe(1));
        pedacos = painel.Editor.Edit.Tracks.First(t => t.Kind == EditTrackKind.Imagem).Clips;
        Assert.Equal(["b.png", "a.png", "b.png"], pedacos.Select(c => c.Source));
        Assert.Equal((0.0, 1.5), (pedacos[0].Start, pedacos[1].Start));
        Assert.Equal(1, painel.Editor.Clip);
        painel.Editor.Select(painel.Editor.Track, 2);
        Assert.False(painel.MoverClipe(1)); // o último não vai mais para depois
        Assert.Contains("último", painel.Status, StringComparison.Ordinal);
        // salvar: nome que não serve não grava; o que serve grava o JSON do VideoEdit
        painel.Nome = "nome comprido";
        Assert.Null(painel.SalvarEdicao());
        painel.Nome = "abertura";
        string? arquivo = painel.SalvarEdicao();
        Assert.Equal(Path.Combine(_dir, "videos_edicao", "abertura.json"), arquivo);
        VideoEdit lida = VideoEdit.Load(arquivo!);
        Assert.Equal("ABERTURA", lida.Id);
        Assert.Equal("ps2", lida.Console);
        Assert.Equal(3, lida.Tracks.First(t => t.Kind == EditTrackKind.Imagem).Clips.Count);
        // e abre de novo
        painel.Editor.Open(VideoEdit.New("X", "X"));
        Assert.True(painel.AbrirEdicao("abertura"));
        Assert.Equal(3, painel.Editor.Edit.Tracks.First(t => t.Kind == EditTrackKind.Imagem).Clips.Count);
        Assert.NotEmpty(mensagens);
    }

    [AvaloniaFact]
    public async Task GerarComNomeInvalidoOuVazioNaoEscreve()
    {
        var painel = new Ps2EditorVideoPanel(_dir);
        Assert.Null(await painel.Gerar("nome comprido"));
        Assert.Contains("não serve", painel.Status, StringComparison.Ordinal);
        Assert.Null(await painel.Gerar("intro"));
        Assert.Null(await painel.Gerar("vazio"));
        Assert.Contains("vazia", painel.Status, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Ps2Videos.Pasta(_dir)));
    }

    [AvaloniaFact]
    public async Task GeraUmSegundoDeVideoEmAssetsVideos()
    {
        string? ffmpeg = Ffmpeg.Find(Raiz.Repo());
        if (ffmpeg == null) return; // sem o FFmpeg: o gate ps2 roda no checkout com ele
        string origem = Path.Combine(_dir, "origem.mp4");
        Assert.Null(Ffmpeg.Run(ffmpeg,
        [
            "-y", "-v", "error", "-f", "lavfi", "-i", "testsrc=size=320x240:rate=30:duration=1",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=1",
            "-c:v", "mpeg4", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", origem,
        ]));
        var painel = new Ps2EditorVideoPanel(_dir);
        Assert.Equal(0, painel.AdicionarClipe(origem));
        Assert.Equal(1.0, painel.Editor.Selected!.Duration, 1); // a duração veio do ffprobe
        painel.Editor.Change(c => c.Duration = 1);
        string? mp4 = await painel.Gerar("teste1");
        Assert.True(mp4 != null, painel.Status);
        Assert.Equal(Path.Combine(_dir, "assets", "videos", "teste1.mp4"), mp4);
        Assert.True(new FileInfo(mp4).Length > 1000);
        Assert.Contains("TESTE1", painel.Status, StringComparison.Ordinal);
        // a largura, a altura e a duração pelo ffprobe (ao lado do ffmpeg)
        string probe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
        if (File.Exists(probe))
        {
            var psi = new ProcessStartInfo(probe) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height", "-of", "csv=p=0", mp4 }) psi.ArgumentList.Add(a);
            using Process p = Process.Start(psi)!;
            string saida = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            Assert.Equal("640,448", saida);
            double? duracao = Ffmpeg.Duration(ffmpeg, mp4);
            Assert.NotNull(duracao);
            Assert.InRange(duracao!.Value, 0.9, 1.2);
        }
        // e o build converte esse .mp4 para o disco como a intro
        var problemas = new List<string>();
        Dictionary<string, byte[]> disco = Ps2Videos.ParaODisco(_dir, problemas);
        Assert.Empty(problemas);
        Assert.True(Ps2Projeto.EhM2v(disco["VIDEO/TESTE1.M2V"]));
    }
}
