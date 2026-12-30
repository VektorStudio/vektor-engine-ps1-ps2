using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A telemetria ao vivo (22/10): as linhas que o <c>PrintPerf</c> do <c>main.c</c> manda pelo TTY (o formato copiado do
/// log do DuckStation de uma rodada do gate) viram os números dos painéis; o FPS medido é a conta dos quadros entre dois
/// PERF pelo relógio.
/// </summary>
public class TelemetriaAoVivoTests
{
    private const string Perf240 = "I/TTY: PS1ENGINE:PERF quadro=240 cpu=375 linhas gpu=0 linhas (de 263) sala=1 tri desenhados=812 de 1490";
    private const string Perf300 = "I/TTY: PS1ENGINE:PERF quadro=300 cpu=240 linhas gpu=0 linhas (de 263) sala=2 tri desenhados=500 de 900";

    [Fact]
    public void ThePerfLinesOfTheGameBecomeTheNumbers()
    {
        var t = new TelemetriaAoVivo();
        Assert.False(t.TemDados);
        Assert.Contains("esperando", t.TextoCpu(), StringComparison.Ordinal);
        Assert.False(t.Ler("I/TTY: PS1ENGINE:COLLISIONTEST OK sala=1", TimeSpan.Zero));
        Assert.True(t.Ler(Perf240, TimeSpan.FromSeconds(10)));
        Assert.Equal((240u, 375u, 0u, 1u, 812u, 1490u), (t.Quadro, t.CpuLinhas, t.GpuLinhas, t.Sala, t.TriDesenhados, t.TriCarregados));
        Assert.Null(t.FpsMedido);                                          // um PERF só não dá FPS
        Assert.Equal("375 de 263 linhas (143%)", t.TextoCpu());
        Assert.Contains("812 de 1490 tri", t.TextoGpu(), StringComparison.Ordinal);
        Assert.Contains("GPU folgada", t.TextoGpu(), StringComparison.Ordinal); // a GPU acabou antes da CPU
        Assert.Contains("medindo", t.TextoFps(), StringComparison.Ordinal);
        Assert.Contains("o quadro dá 30", t.TextoFps(), StringComparison.Ordinal);

        // 60 quadros em 2 s: 30 quadros por segundo
        Assert.True(t.Ler(Perf300, TimeSpan.FromSeconds(12)));
        Assert.Equal(30.0, t.FpsMedido!.Value, 3);
        Assert.Contains("30,0 medidos", t.TextoFps(), StringComparison.Ordinal);
        Assert.Contains("o quadro dá 60", t.TextoFps(), StringComparison.Ordinal);
        Assert.Equal([375u, 240u], t.HistoricoCpu);

        Assert.True(t.Ler("I/TTY: PS1ENGINE:STACK quadro=300 usada=5120 livre=11264 bytes", TimeSpan.FromSeconds(12)));
        Assert.Equal("pilha 5120 B usada, 11264 B livre", t.TextoPilha());
        Assert.True(t.Ler("I/TTY: PS1ENGINE:PERFPARTS quadro=300 sala=114 linhas/812 tri jogador=39 linhas/300 tri inimigos=79 linhas/200 tri barra=6 linhas estilo=terror fora da camera: pedacos=3 entidades=1 inimigos=0 dormindo=0", TimeSpan.FromSeconds(12)));
        Assert.Equal("sala 114 · jogador 39 · inimigos 79 · barra 6", t.TextoPartes());
    }

    [Fact]
    public void LinesReadTogetherOrARestartDoNotMakeUpAnFps()
    {
        var t = new TelemetriaAoVivo();
        t.Ler(Perf240, TimeSpan.FromSeconds(1));
        t.Ler(Perf300, TimeSpan.FromSeconds(1.1));                         // lidos de uma vez do log: sem FPS
        Assert.Null(t.FpsMedido);
        // o jogo reiniciou (o quadro voltou): a conta recomeça, sem FPS negativo
        t.Ler(Perf240.Replace("quadro=240", "quadro=60", StringComparison.Ordinal), TimeSpan.FromSeconds(3));
        Assert.Null(t.FpsMedido);
        t.Ler(Perf240.Replace("quadro=240", "quadro=120", StringComparison.Ordinal), TimeSpan.FromSeconds(4));
        Assert.Equal(60.0, t.FpsMedido!.Value, 3);
    }

    [Theory]
    [InlineData(100u, 60)]
    [InlineData(263u, 60)]
    [InlineData(264u, 30)]
    [InlineData(526u, 30)]
    [InlineData(527u, 20)]
    public void TheCpuCostGivesTheVsyncRate(uint linhas, int fps) => Assert.Equal(fps, TelemetriaAoVivo.FpsPelaCpu(linhas));
}
