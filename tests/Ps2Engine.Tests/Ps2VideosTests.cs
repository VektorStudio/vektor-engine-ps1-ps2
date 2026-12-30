using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Video.Editing;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os vídeos de assets/videos/ (Ps2Videos): o nome no disco, a lista, a conversão pelo mesmo caminho da intro e os
/// arquivos que o Ps2Iso põe em VIDEO/.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2VideosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2videos_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2VideosTests() => Directory.CreateDirectory(Path.Combine(_dir, "assets", "videos"));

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

    private string Videos => Path.Combine(_dir, "assets", "videos");

    [Theory]
    [InlineData("abertura.mp4", "ABERTURA")]
    [InlineData("fim_1.mkv", "FIM_1")]
    [InlineData("C:/qualquer/pasta/Cena2.ogv", "CENA2")]
    [InlineData("  porta  ", "PORTA")]
    public void NomeNoDiscoViraMaiusculasSemExtensao(string arquivo, string esperado) =>
        Assert.Equal(esperado, Ps2Videos.NomeNoDisco(arquivo));

    [Theory]
    [InlineData("nomecomprido.mp4")]
    [InlineData("ação.mp4")]
    [InlineData("com espaco.mp4")]
    [InlineData("a-b.mp4")]
    [InlineData(".mp4")]
    [InlineData("")]
    public void NomeQueNaoServeNoDiscoDaNulo(string arquivo) => Assert.Null(Ps2Videos.NomeNoDisco(arquivo));

    [Fact]
    public void ListaSoOsVideosEmOrdem()
    {
        foreach (string f in new[] { "b.mp4", "a.mkv", "c.ogv", "nota.txt", "som.ogg", "imagem.png" })
            File.WriteAllBytes(Path.Combine(Videos, f), [1, 2, 3]);
        Assert.Equal(["a.mkv", "b.mp4", "c.ogv"], Ps2Videos.Listar(_dir).Select(Path.GetFileName));
        Assert.Empty(Ps2Videos.Listar(Path.Combine(_dir, "nao_existe")));
    }

    [Fact]
    public void NomeInvalidoViraProblemaSemDerrubarOsOutros()
    {
        // um .m2v pronto vai como está (sem FFmpeg): só o cabeçalho de sequência do MPEG
        byte[] m2v = [0, 0, 1, 0xB3, 0x14, 0x00, 0xF0, 0x13, 0xFF, 0xFF, 0xE0, 0x18, 0, 0, 1, 0xB7];
        File.WriteAllBytes(Path.Combine(Videos, "porta.m2v"), m2v);
        File.WriteAllBytes(Path.Combine(Videos, "nomecomprido.m2v"), m2v);
        File.WriteAllBytes(Path.Combine(Videos, "intro.m2v"), m2v);
        File.WriteAllBytes(Path.Combine(Videos, "torto.ogv"), [1, 2, 3]); // não é Theora
        var problemas = new List<string>();
        Dictionary<string, byte[]> disco = Ps2Videos.ParaODisco(_dir, problemas);
        Assert.Equal(["VIDEO/PORTA.M2V"], disco.Keys);
        Assert.Equal(m2v, disco["VIDEO/PORTA.M2V"]);
        Assert.Equal(3, problemas.Count);
        Assert.Contains(problemas, p => p.Contains("nomecomprido.m2v", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("intro.m2v", StringComparison.Ordinal) && p.Contains("INTRO", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("torto.ogv", StringComparison.Ordinal));
    }

    [Fact]
    public void DoisArquivosComOMesmoNomeNoDiscoViramProblema()
    {
        byte[] m2v = [0, 0, 1, 0xB3, 0x14, 0x00, 0xF0, 0x13, 0xFF, 0xFF, 0xE0, 0x18];
        File.WriteAllBytes(Path.Combine(Videos, "fim.m2v"), m2v);
        File.WriteAllBytes(Path.Combine(Videos, "FIM.mpg"), [9, 9, 9]);
        var problemas = new List<string>();
        List<Ps2Videos.VideoNoDisco> prontos = Ps2Videos.Converter(_dir, problemas);
        Assert.Single(prontos);
        Assert.Equal("FIM", prontos[0].Nome);
        Assert.Single(problemas);
        Assert.Contains("mesmo nome", problemas[0], StringComparison.Ordinal);
    }

    /// <summary>1 s de testsrc com um lá de 440 Hz, feito pelo FFmpeg do projeto (nulo se ele não está na máquina).</summary>
    private static string? ClipeDeTeste(string destino)
    {
        string? ffmpeg = Ffmpeg.Find(Raiz.Repo());
        if (ffmpeg == null) return null;
        string? erro = Ffmpeg.Run(ffmpeg,
        [
            "-y", "-v", "error", "-f", "lavfi", "-i", "testsrc=size=320x240:rate=30:duration=1",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=1",
            "-c:v", "mpeg4", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", destino,
        ]);
        Assert.Null(erro);
        return destino;
    }

    [Fact]
    public void ConverteUmSegundoDeVideoNoFormatoDoProjetoEVaiParaODisco()
    {
        if (ClipeDeTeste(Path.Combine(Videos, "teste1.mp4")) == null) return; // sem o FFmpeg: o gate ps2 roda no checkout com ele
        // MPEG (o padrão): o .m2v e o som num .ogg à parte
        var problemas = new List<string>();
        Dictionary<string, byte[]> mpeg = Ps2Videos.ParaODisco(_dir, problemas);
        Assert.Empty(problemas);
        Assert.Equal(["VIDEO/TESTE1.M2V", "VIDEO/TESTE1.OGG"], mpeg.Keys.Order(StringComparer.Ordinal));
        Assert.True(Ps2Projeto.EhM2v(mpeg["VIDEO/TESTE1.M2V"]));
        Assert.True(Ps2Projeto.EhOggVorbis(mpeg["VIDEO/TESTE1.OGG"]));
        // o Ps2Iso leva os mesmos arquivos, ao lado dos outros do jogo
        Dictionary<string, byte[]> jogo = Ps2Iso.ArquivosDoJogo(_dir);
        Assert.Equal(mpeg["VIDEO/TESTE1.M2V"], jogo["VIDEO/TESTE1.M2V"]);
        Assert.Equal(mpeg["VIDEO/TESTE1.OGG"], jogo["VIDEO/TESTE1.OGG"]);
        // Theora: um .ogv só, com o som dentro
        Ps2Projeto.Salvar(_dir, new Ps2ProjetoInfo { Video = "theora" });
        Dictionary<string, byte[]> theora = Ps2Videos.ParaODisco(_dir, problemas);
        Assert.Empty(problemas);
        Assert.Equal(["VIDEO/TESTE1.OGV"], theora.Keys);
        Assert.True(Ps2Projeto.EhOgvTheora(theora["VIDEO/TESTE1.OGV"]));
    }
}
