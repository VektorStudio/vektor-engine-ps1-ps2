using EngineTests.Comum;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 52b no PS2 (só o lado do Studio; a prova no console é o BOCATEST, o OCLUSAOSOM e o REVERBAUTO do gate ps2): o
/// src/boca_ia.c com a tabela de cada fala da Produção IA (o nome do som no jogo) e de cada voz da pasta disco/ (o caminho
/// do ps2.voz), a tabela igual à do LipSync conferida contra o envelope calculado à parte, e o boca.h da engine com as
/// mesmas constantes do Studio.
/// </summary>
public sealed class Ps2BocaTests
{
    [Fact]
    public void OBuildGravaATabelaDeCadaFalaEDeCadaVozDoDisco()
    {
        string proj = Directory.CreateTempSubdirectory("ps2boca_").FullName;
        try
        {
            short[] pcm = FalaDeTeste.Pcm();
            string dir = Path.Combine(proj, "assets", "ia", "faroleiro");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "fala1.wav"), FalaDeTeste.Wav(pcm));
            File.WriteAllBytes(Path.Combine(dir, "fala1.vag"), VagAdpcmEncoder.Encode(pcm, FalaDeTeste.Taxa, "FALA1"));
            new IaObjeto { Nome = "faroleiro", Pasta = "faroleiro", Falas = [new IaFala { Id = "fala1", Texto = "Oi", Vag = "fala1.vag", Wav = "fala1.wav" }] }.Save(dir);
            Directory.CreateDirectory(Path.Combine(proj, "disco", "VOZ"));
            File.WriteAllBytes(Path.Combine(proj, "disco", "VOZ", "farol1.vag"), VagAdpcmEncoder.Encode(pcm, FalaDeTeste.Taxa, "FAROL1"));
            File.WriteAllText(Path.Combine(proj, "disco", "LEIAME.TXT"), "não é voz");

            var problemas = new List<string>();
            Assert.Equal(2, Ps2Projeto.GerarBoca(proj, problemas));
            Assert.Empty(problemas);
            string c = File.ReadAllText(Path.Combine(proj, "src", "boca_ia.c"));
            byte[] tw = LipSync.TabelaDoArquivo(Path.Combine(dir, "fala1.wav"));
            byte[] tv = LipSync.TabelaDoArquivo(Path.Combine(proj, "disco", "VOZ", "farol1.vag"));
            Assert.Contains($"{{ \"faroleiro/fala1\", {tw.Length}, s_boca0 }},", c, StringComparison.Ordinal);
            Assert.Contains($"{{ \"VOZ/FAROL1.VAG\", {tv.Length}, s_boca1 }},", c, StringComparison.Ordinal);
            Assert.Contains(LipSync.ComoC(tw), c, StringComparison.Ordinal);
            Assert.Contains(LipSync.ComoC(tv), c, StringComparison.Ordinal);
            Assert.Contains("const int g_BocaIaCount = 2;", c, StringComparison.Ordinal);

            // a tabela da fala conferida à parte: o "a" (janelas 3 a 8) toda aberta, o silêncio fechado, o "u" redondo
            // pela metade do caminho (6000/10000 do pico: 38 de 63) e o "i" estreito (19 de 63)
            Assert.Equal(LipSync.Passo(Visema.Fechada, 0), tw[0]);
            Assert.Equal(LipSync.Passo(Visema.Aberta, 63), tw[5]);
            Assert.Equal(LipSync.Passo(Visema.Redonda, 38), tw[14]);
            Assert.Equal(LipSync.Passo(Visema.Estreita, 19), tw[20]);

            // sem falas: a tabela vazia (o jogo compila igual)
            Directory.Delete(Path.Combine(proj, "assets"), true);
            Directory.Delete(Path.Combine(proj, "disco"), true);
            Assert.Equal(0, Ps2Projeto.GerarBoca(proj, problemas));
            Assert.Contains("const int g_BocaIaCount = 0;", File.ReadAllText(Path.Combine(proj, "src", "boca_ia.c")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void ABocaDaEngineTemAsMesmasContasDoStudio()
    {
        string d = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(d, "GATES.md"))) d = Path.GetDirectoryName(d)!;
        string h = File.ReadAllText(Path.Combine(d, "engines", "ps2", "modelo3d", "src", "boca.h"));
        Assert.Contains($"#define BOCA_HZ {LipSync.Hz}", h, StringComparison.Ordinal);
        Assert.Contains($"#define BOCA_GRAUS {LipSync.MandibulaGraus}", h, StringComparison.Ordinal);
        Assert.Contains($"#define BOCA_ABERTURA_MAX {LipSync.AberturaMax}", h, StringComparison.Ordinal);
    }
}
