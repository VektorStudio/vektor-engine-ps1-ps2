using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O vídeo vitrine do jogo (item 56e): o roteiro, o grafo do FFmpeg e a montagem de verdade.</summary>
public class VitrineTests
{
    private static VitrineRoteiro Roteiro(string a, string b) => new()
    {
        Trechos =
        [
            new VitrineTrecho { Arquivo = a, Inicio = 0.5, Fim = 3.5, Titulo = "Explore a ilha" },
            new VitrineTrecho { Arquivo = b, Inicio = 0, Fim = 2, Titulo = "Ação & fúria" },
        ],
        Creditos = "O Farol\nFeito com a engine",
        Marca = "PS1/PS2",
        Largura = 640,
        Altura = 360,
    };

    [Fact]
    public void DurationAndCrossfadeOffsetsFollowTheCuts()
    {
        VitrineRoteiro r = Roteiro("a.mp4", "b.mp4");
        Assert.Equal(4.5, Vitrine.Duracao(r), 3); // 3 + 2 - 0,5 da fusão
        string g = Vitrine.Grafo(r);
        Assert.Contains("[v0][v1]xfade=transition=fade:duration=0.5:offset=2.5[x1]", g, StringComparison.Ordinal);
        Assert.Contains("textfile=titulo_0.txt", g, StringComparison.Ordinal);
        Assert.Contains("textfile=titulo_1.txt", g, StringComparison.Ordinal);
        Assert.Contains("enable='gte(t,1.5)'", g, StringComparison.Ordinal); // os créditos nos 3 últimos segundos
        Assert.DoesNotContain(":\\", g, StringComparison.Ordinal); // nenhum caminho do Windows dentro do grafo
        Assert.DoesNotContain("[aout]", g, StringComparison.Ordinal);
        r.Musica = "m.ogg";
        Assert.Contains("[2:a]atrim=0:4.5", Vitrine.Grafo(r), StringComparison.Ordinal);
        r.Transicao = 0;
        Assert.Contains("concat=n=2:v=1:a=0", Vitrine.Grafo(r), StringComparison.Ordinal);
    }

    [Fact]
    public void CheckRefusesMissingFilesBadCutsAndShortClips()
    {
        string dir = Path.Combine(Path.GetTempPath(), "vitrine_t_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.mp4"), "x");
            VitrineRoteiro r = Roteiro("a.mp4", "falta.mp4");
            r.Trechos[0].Fim = 0.7; // 0,2 s: menor que a fusão
            r.Largura = 641;
            List<string> p = Vitrine.Conferir(r, dir);
            Assert.Contains(p, s => s.Contains("falta.mp4 não existe", StringComparison.Ordinal));
            Assert.Contains(p, s => s.Contains("menor que a transição", StringComparison.Ordinal));
            Assert.Contains(p, s => s.Contains("641x360", StringComparison.Ordinal));
            Assert.NotEmpty(Vitrine.Conferir(new VitrineRoteiro(), dir));
            // o roteiro vai e volta pelo JSON
            r.Gravar(Path.Combine(dir, "vitrine.json"));
            VitrineRoteiro lido = VitrineRoteiro.Ler(Path.Combine(dir, "vitrine.json"));
            Assert.Equal("Ação & fúria", lido.Trechos[1].Titulo);
            Assert.Equal(641, lido.Largura);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>A montagem de verdade com o FFmpeg do projeto: dois vídeos sintéticos viram um MP4 do tamanho e da duração do roteiro.</summary>
    [Fact]
    public void MontageWithTheProjectFfmpegProducesTheExpectedMp4()
    {
        string? ff = Ffmpeg.Find(WorldRoomsCodegenTests.RepoRoot());
        Assert.NotNull(ff); // tools/ffmpeg no PC; no container Linux, o do Ubuntu ligado lá pela entrada
        string dir = Path.Combine(Path.GetTempPath(), "vitrine_m_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var (_, cod) = Vitrine.Codificador(ff!);
            foreach (var (nome, src) in new[] { ("a.mp4", "testsrc2=size=320x240:rate=30"), ("b.mp4", "smptebars=size=640x480:rate=30") })
                Assert.Null(Ffmpeg.Run(ff!, ["-y", "-v", "error", "-f", "lavfi", "-i", src, "-t", "4", .. cod, "-pix_fmt", "yuv420p", Path.Combine(dir, nome)]));
            Assert.Null(Ffmpeg.Run(ff!, ["-y", "-v", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=6", Path.Combine(dir, "m.wav")]));
            VitrineRoteiro r = Roteiro("a.mp4", "b.mp4");
            r.Musica = "m.wav";
            r.Fonte = Vitrine.FontePadrao(WorldRoomsCodegenTests.RepoRoot());
            r.Gravar(Path.Combine(dir, "vitrine.json"));
            string saida = Path.Combine(dir, "saida.mp4");
            Assert.Null(Vitrine.Montar(ff!, Path.Combine(dir, "vitrine.json"), saida));
            Assert.Equal(4.5, Ffmpeg.Duration(ff!, saida)!.Value, 1);
            // o primeiro quadro lido de volta tem o tamanho do roteiro
            string png = Path.Combine(dir, "q.png");
            Assert.Null(Ffmpeg.Run(ff!, ["-y", "-v", "error", "-i", saida, "-frames:v", "1", png]));
            var q = Ps1Engine.Core.Sprites.ImagemRgba.Abrir(png);
            Assert.Equal((640, 360), (q.Largura, q.Altura));
            // o trecho que passa do fim do vídeo é recusado antes de rodar
            r.Trechos[1].Fim = 9;
            r.Gravar(Path.Combine(dir, "vitrine.json"));
            Assert.Contains("passa do vídeo", Vitrine.Montar(ff!, Path.Combine(dir, "vitrine.json"), saida), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
