using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os itens B e D da depuração pela rede (18/11/2026): o que o jogo grava no host: (a pasta build do PC) vira os gráficos
/// e a foto do 📡 Console. As linhas são as do relatorio.c e do main.c, escritas como a engine escreve.
/// </summary>
public sealed class Ps2ConsoleAoVivoTests
{
    private static readonly string[] Linhas =
    [
        "PS2ENGINE:FRAME 300",
        "RELAT:SALA posto no quadro 1",
        "RELAT:FPS sala posto (a cada 30 s, quadro 1800): 1800 quadros, media 59.8 fps, pior quadro 17.2 ms, 0 lentos (acima de 20 ms); heap 812 KB",
        "PS2ENGINE:CONTADORES no quadro 300: 418875 ciclos do EE na logica do quadro (antes do desenho) (1419 us), 0 perdas de cache (o evento 6; 0 no emulador)",
        "RELAT:FPS sala rua (trocou de sala, quadro 2400): 600 quadros, media 52.3 fps, pior quadro 31.0 ms, 12 lentos (acima de 20 ms); heap 830 KB",
        "RELAT:FOTO FOTO_001.PPM na sala rua, quadro 2410 (L1+R1+L2+R2)",
    ];

    [Fact]
    public void AsLinhasDaEngineViramNumeros()
    {
        List<Ps2ResumoFps> r = Ps2ConsoleAoVivo.Resumos(Linhas);
        Assert.Equal(2, r.Count);
        Assert.Equal(new Ps2ResumoFps("posto", "a cada 30 s", 1800, 1800, 59.8, 17.2, 0, 812), r[0]);
        Assert.Equal("rua", r[1].Sala);
        Assert.Equal(31.0, r[1].PiorMs);
        Assert.Equal(12, r[1].Lentos);
        Assert.Equal([(300, 1419)], Ps2ConsoleAoVivo.LogicaEe(Linhas));
        Ps2FotoConsole f = Assert.Single(Ps2ConsoleAoVivo.Fotos(Linhas));
        Assert.Equal(("FOTO_001.PPM", "rua", 2410, "L1+R1+L2+R2"), (f.Arquivo, f.Sala, f.Quadro, f.Porque));
    }

    [AvaloniaFact]
    public void OsTemposDoQuadroMostramOGargalo()
    {
        // as linhas como o relatorio.c escreve (RELAT:TEMPOS a cada 30 quadros, em microssegundos)
        string[] l = ["RELAT:TEMPOS q=30 sala=posto ee=4100 dma=900 vu1=6200 gs=3000", "RELAT:TEMPOS q=60 sala=rua ee=21000 dma=800 vu1=7000 gs=5000"];
        List<Ps2TemposQuadro> t = Ps2ConsoleAoVivo.Tempos(l);
        Assert.Equal(new Ps2TemposQuadro(30, "posto", 4100, 900, 6200, 3000), t[0]);
        Assert.Equal(("VU1", 6200), t[0].Gargalo);
        Assert.Equal(("EE", 21000), t[1].Gargalo);
        var p = new Ps2ConsoleAoVivoPanel(() => "");
        p.Mostrar(l);
        Assert.Equal([6200.0, 21000.0], p.Orcamento.Grafico.Valores);
        Assert.Equal(EstadoOrcamento.Passou, p.Orcamento.Grafico.Estado); // 21 ms passa do quadro de 16,7
        Assert.Contains("o gargalo é o EE", p.Orcamento.Texto, StringComparison.Ordinal);
        p.Mostrar([]);
        Assert.Equal(EstadoOrcamento.SemDados, p.Orcamento.Grafico.Estado);
    }

    [Fact]
    public void OPpmDaEngineVoltaComoImagem()
    {
        byte[] ppm = Ppm(4, 2);
        (int w, int h, byte[] rgb) = Ps2ConsoleAoVivo.LerPpm(ppm);
        Assert.Equal((4, 2), (w, h));
        Assert.Equal([255, 0, 0], rgb[..3]); // o primeiro pixel vermelho
        Assert.Throws<InvalidDataException>(() => Ps2ConsoleAoVivo.LerPpm(ppm[..20])); // incompleto: ainda gravando
        Assert.Throws<InvalidDataException>(() => Ps2ConsoleAoVivo.LerPpm("P3\n1 1\n255\n0 0 0\n"u8.ToArray()));
    }

    [AvaloniaFact]
    public void OPainelMostraOConsoleDeVerdadePelaPastaBuild()
    {
        string projeto = Path.Combine(Path.GetTempPath(), "ps2aovivo_" + Guid.NewGuid().ToString("N"));
        string build = Path.Combine(projeto, "build");
        Directory.CreateDirectory(Path.Combine(build, Ps2ConsoleAoVivo.PastaRelatorio));
        try
        {
            var p = new Ps2ConsoleAoVivoPanel(() => projeto);
            var w = new Window { Content = p, Width = 900, Height = 700 };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            // antes do jogo: os gráficos dizem que não têm medida
            Assert.Equal(EstadoOrcamento.SemDados, p.Graficos.Fps.Estado);

            File.WriteAllLines(Path.Combine(build, "ps2engine.log"), Linhas[..4]);
            File.WriteAllLines(Path.Combine(build, Ps2ConsoleAoVivo.PastaRelatorio, "REGISTRO.TXT"), Linhas[3..]);
            File.WriteAllBytes(Path.Combine(build, Ps2ConsoleAoVivo.PastaRelatorio, "FOTO_001.PPM"), Ppm(640, 448));
            p.Atualizar();
            Dispatcher.UIThread.RunJobs();

            // o FPS dos dois resumos (as duas fontes juntas, sem repetir a linha comum), contra os 58 da regra 5
            Assert.Equal([59.8, 52.3], p.Graficos.Fps.Valores);
            Assert.Equal(EstadoOrcamento.Passou, p.Graficos.Fps.Estado); // a rua caiu para 52,3
            Assert.Equal(EstadoOrcamento.Passou, p.Graficos.Pior.Estado); // 31 ms > 20 ms
            Assert.Equal(EstadoOrcamento.Dentro, p.Graficos.Ee.Estado);   // 1,4 ms de 16,7
            Assert.EndsWith("FOTO_001.PPM", p.FotoMostrada, StringComparison.Ordinal);
            if (Environment.GetEnvironmentVariable("TEMAS_SAIDA") is { } saida)
            {
                Directory.CreateDirectory(saida);
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "ps2_console_aovivo.png"));
            }
            w.Close();
        }
        finally
        {
            try
            {
                Directory.Delete(projeto, true);
            }
            catch (IOException)
            {
                // pasta temporária
            }
        }
    }

    /// <summary>Um PPM P6 como o da engine: faixas de vermelho, verde e azul.</summary>
    private static byte[] Ppm(int w, int h)
    {
        var ms = new MemoryStream();
        byte[] cab = System.Text.Encoding.ASCII.GetBytes($"P6\n{w} {h}\n255\n");
        ms.Write(cab);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int faixa = x * 3 / Math.Max(1, w);
                ms.Write(faixa == 0 ? [255, 0, 0] : faixa == 1 ? [0, 255, 0] : [0, 0, 255]);
            }
        }
        return ms.ToArray();
    }
}
