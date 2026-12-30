using System.Numerics;
using Ps1Engine.Core.Filme3d;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// 31/10 (item A da captura): a análise do movimento pelo andar sintético do <see cref="Filme3dExemplo.AndarSkel32"/>,
/// cujos números são conhecidos de antemão: 1 passada por segundo (2 passos por segundo = 120 por minuto), a coxa
/// balançando ±0,4 rad (±22,9°: a ida e volta do quadril é 45,8°), o joelho dobrando até 0,5 rad (28,6°) e os braços
/// esticados (o cotovelo em 0°).
/// </summary>
public sealed class AnaliseMovimentoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "anal_" + Guid.NewGuid().ToString("N"));

    public AnaliseMovimentoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // o antivírus segurando um arquivo: a pasta temporária fica
        }
    }

    private Filme3dAssado Andar(double segundos, bool suave = true)
    {
        string sk = Path.Combine(_dir, "andar.skel32");
        Filme3dExemplo.GravarSkel32(sk, segundos);
        var f = new Filme3dDef { Nome = "andar", Tomada = "andar.skel32", Camera = CameraFilme.Jogo, Rosto = false, Maos = false, Audio = false, Suavizar = suave };
        return Filme3dAssar.Assar(Psmov3d.Ler(sk), f, ModoVideo.Ntsc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OAndarSinteticoDaOsNumerosQueOMovimentoTem(bool suave)
    {
        var (q, r) = AnaliseMovimento.Analisar(Andar(4, suave));
        Assert.Equal(q.Count, r.Quadros);
        Assert.InRange(r.PassosPorMinuto, 105, 125);
        // sem o filtro, a geometria exata (28,6° e 45,8°); o filtro 1€ (o que vai ao console) mexe até ~2° nos ângulos:
        // filtra cada ponto com o corte da velocidade dele, e as juntas que andam mais rápido ficam com outro atraso
        float folga = suave ? 3f : 0.6f;
        foreach (int l in (int[])[0, 1])
        {
            Assert.InRange(r.JoelhoMax[l], 28.65f - folga, 28.65f + folga);
            Assert.InRange(r.QuadrilAmplitude[l], 45.84f - 2 * folga, 45.84f + 2 * folga);
            Assert.InRange(r.CotoveloMax[l], 0f, folga);
            Assert.InRange(r.ApoioPct[l], 5, 95); // cada pé fica no chão uma parte do tempo, não o tempo todo
        }
        Assert.InRange(r.AssimetriaJoelho, 0f, 1.5f);
        Assert.Equal(0, r.SemCorpoPct);
        // as pernas em contrafase: quando a esquerda está na frente, a direita está atrás
        int frente = q.FindIndex(x => x.Quadril[0] > 15);
        Assert.True(frente >= 0 && q[frente].Quadril[1] < -10, "as duas coxas não estão em contrafase");
        Assert.Contains("passos", r.Texto(), StringComparison.Ordinal);
    }

    [Fact]
    public void OsAngulosSaoOsDaGeometria()
    {
        // a perna esticada: 0°; a canela num ângulo reto: 90°
        Assert.Equal(0f, AnaliseMovimento.Dobra(new(0, 1, 0), Vector3.Zero, new(0, -1, 0)), 3);
        Assert.Equal(90f, AnaliseMovimento.Dobra(new(0, 1, 0), Vector3.Zero, new(0, 0, 1)), 3);
        // o quadril: a coxa 30° para a frente (+Z) dá +30; para trás, −30 (com o sinal trocado, a conta reprovaria)
        Vector3 pelve = Vector3.Zero, pescoco = new(0, 0.5f, 0), quadril = new(0.1f, 0, 0);
        float s = MathF.Sin(MathF.PI / 6), c = MathF.Cos(MathF.PI / 6);
        Assert.Equal(30f, AnaliseMovimento.DobraQuadril(pelve, pescoco, quadril, quadril + new Vector3(0, -c, s)), 2);
        Assert.Equal(-30f, AnaliseMovimento.DobraQuadril(pelve, pescoco, quadril, quadril + new Vector3(0, -c, -s)), 2);
    }

    [Fact]
    public void OPeQueSobeNaoContaComoApoio()
    {
        var (q, _) = AnaliseMovimento.Analisar(Andar(2));
        // no quadro em que o pé esquerdo está mais alto (no meio do balanço), ele não está no chão; o mais baixo, sim
        int alto = q.Select((x, i) => (x.Pe[0].Y, i)).MaxBy(t => t.Y).i;
        Assert.False(q[alto].Apoio[0]);
        int baixo = q.Select((x, i) => (x.Pe[0].Y, i)).MinBy(t => t.Y).i;
        Assert.True(q[baixo].Pe[0].Y <= AnaliseMovimento.AlturaApoio);
    }

    [AvaloniaFact]
    public void ODesenhoMostraOEsqueletoOsPesEOsGraficos()
    {
        Filme3dAssado a = Andar(2);
        var (q, _) = AnaliseMovimento.Analisar(a);
        var v = new AnaliseMovimentoView { Width = 960, Height = 260 };
        var w = new Window { Width = 960, Height = 260, Content = v };
        w.Show();
        v.Mostrar(a, q, 15);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        using var img = w.CaptureRenderedFrame();
        Assert.NotNull(img);
        string png = Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? _dir, "analise_movimento.png");
        img.Save(png);
        // o azul da esquerda e o vermelho da direita aparecem (o esqueleto, o caminho dos pés e as linhas dos gráficos)
        using var bmp = SkiaSharp.SKBitmap.Decode(png);
        int azul = 0, vermelho = 0;
        for (int y = 0; y < bmp.Height; y += 2)
            for (int x = 0; x < bmp.Width; x += 2)
            {
                SkiaSharp.SKColor c = bmp.GetPixel(x, y);
                if (c.Blue > 200 && c.Red < 160 && c.Green > 150) azul++;
                if (c.Red > 200 && c.Blue > 130 && c.Green < 160) vermelho++;
            }
        Assert.True(azul > 200 && vermelho > 200, $"azul {azul}, vermelho {vermelho}");
        w.Close();
    }
}
