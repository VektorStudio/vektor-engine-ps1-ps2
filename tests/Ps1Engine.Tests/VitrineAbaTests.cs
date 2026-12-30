using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A aba 📣 Vitrine (item 9, 23/10): os vídeos postos no roteiro do projeto (vitrine/vitrine.json), a música, os textos, a
/// conferência e o MP4 montado pelo FFmpeg do projeto, como o ps1cli vitrine.
/// </summary>
public sealed class VitrineAbaTests : IDisposable
{
    private readonly string _proj = Directory.CreateTempSubdirectory("vitrine_aba_").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_proj, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public async Task TheTabBuildsTheShowcaseOfTheProject()
    {
        string? ff = Ffmpeg.Find(WorldRoomsCodegenTests.RepoRoot());
        Assert.NotNull(ff);
        string fora = Path.Combine(_proj, "fora");
        Directory.CreateDirectory(fora);
        var (_, cod) = Vitrine.Codificador(ff!);
        foreach (var (nome, src) in new[] { ("a.mp4", "testsrc2=size=320x240:rate=30"), ("b.mp4", "smptebars=size=640x480:rate=30") })
        {
            Assert.Null(Ffmpeg.Run(ff!, ["-y", "-v", "error", "-f", "lavfi", "-i", src, "-t", "4", .. cod, "-pix_fmt", "yuv420p", Path.Combine(fora, nome)]));
        }
        Assert.Null(Ffmpeg.Run(ff!, ["-y", "-v", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=8", Path.Combine(fora, "m.wav")]));

        var vm = new VitrineViewModel(() => _proj);
        vm.Ler();
        Assert.Empty(vm.Trechos);
        // gravar pede o título da janela: a tela inteira só se a pessoa escrever "tela" (pega tudo o que está aberto)
        Assert.Equal("", vm.Janela);
        Assert.False(await vm.GravarAsync());
        Assert.Contains("título da janela", vm.Status, StringComparison.Ordinal);
        Assert.Contains(Path.GetFileName(_proj), vm.Creditos, StringComparison.Ordinal); // os créditos começam com o nome do projeto
        VitrineTrechoRow a = vm.AdicionarVideo(Path.Combine(fora, "a.mp4"))!;
        VitrineTrechoRow b = vm.AdicionarVideo(Path.Combine(fora, "b.mp4"))!;
        Assert.Equal(4m, a.Fim, 1);                                        // o trecho inteiro (a duração lida pelo ffprobe)
        Assert.True(File.Exists(Path.Combine(vm.Pasta, "a.mp4")));         // copiado para a pasta da vitrine
        a.Inicio = 1;
        a.Fim = 3.5m;
        a.Titulo = "Explore";
        b.Fim = 2.5m;
        vm.EscolherMusica(Path.Combine(fora, "m.wav"));
        vm.Marca = "Teste";
        vm.Escolhido = b;
        vm.SubirCommand.Execute(null);
        Assert.Same(b, vm.Trechos[0]);                                     // a ordem muda
        Assert.True(vm.Conferir(), string.Join("; ", vm.Problemas));
        Assert.True(await vm.MontarAsync(), vm.Status);
        Assert.Equal(Path.Combine(vm.Pasta, "vitrine.mp4"), vm.Saida);
        Assert.Equal(2.5 + 2.5 - 0.5, Ffmpeg.Duration(ff!, vm.Saida)!.Value, 1); // os dois cortes menos a fusão

        // o roteiro ficou no projeto e volta igual
        var vm2 = new VitrineViewModel(() => _proj);
        vm2.Ler();
        Assert.Equal(["b.mp4", "a.mp4"], vm2.Trechos.Select(t => t.Arquivo));
        Assert.Equal("Explore", vm2.Trechos[1].Titulo);
        Assert.Equal("m.wav", vm2.Musica);
        Assert.Equal(vm.Saida, vm2.Saida);

        // um corte que passa do vídeo é recusado antes de montar
        vm2.Trechos[0].Fim = 9;
        Assert.False(vm2.Conferir());
        Assert.NotEmpty(vm2.Problemas);
        Assert.False(await vm2.MontarAsync());
    }
}
