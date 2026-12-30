using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O editor de som do PS1 (22/10): as ferramentas no trecho (e no som inteiro sem trecho), o desfazer, o tom, o "como no
/// PS1" (o VAG na taxa do espaço) e o salvar em sons_ia/; a gravação de verdade pelo microfone do Windows; e a janela.
/// </summary>
[Collection("Studio")]
public sealed class EditorSomTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "editorsom_" + Guid.NewGuid().ToString("N")[..8]);

    public EditorSomTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>Um seno de <paramref name="hz"/> Hz, 1 s a 22050 Hz, na metade do volume.</summary>
    private static short[] Seno(double hz, int taxa = 22050, double seg = 1) =>
        [.. Enumerable.Range(0, (int)(taxa * seg)).Select(i => (short)(16000 * Math.Sin(2 * Math.PI * hz * i / taxa)))];

    private static int CruzamentosPorSegundo(short[] pcm, int taxa)
    {
        int n = 0;
        for (int i = 1; i < pcm.Length; i++) if (pcm[i - 1] < 0 && pcm[i] >= 0) n++;
        return (int)Math.Round(n / ((double)pcm.Length / taxa));
    }

    [Fact]
    public void TheToolsWorkOnTheSelectionAndUndo()
    {
        var s = new SomEditavel(Seno(440), 22050);
        Assert.Equal(1.0, s.Segundos, 3);
        // o volume só no trecho de 0,25 s a 0,5 s; o resto igual
        s.Volume(5512, 11025, 0.5);
        Assert.InRange(s.Pcm[5512..11025].Max(x => Math.Abs((int)x)), 7900, 8100);
        Assert.InRange(s.Pcm[11025..].Max(x => Math.Abs((int)x)), 15900, 16000);
        // normalizar o som inteiro (sem trecho): o pico a 95%
        s.Normalizar(0, 0);
        Assert.InRange(s.Pcm.Max(x => Math.Abs((int)x)), 31100, 31200);
        // silêncio, entrada suave, ao contrário
        s.Silenciar(0, 2205);
        Assert.All(s.Pcm[..2205], x => Assert.Equal(0, x));
        s.Suave(2205, 4410, entrada: true);
        Assert.True(Math.Abs((int)s.Pcm[2206]) < 100);
        short ultimo = s.Pcm[^1];
        s.Inverter(0, 0);
        Assert.Equal(ultimo, s.Pcm[0]);
        // cortar (fica o trecho) e apagar (tira o trecho)
        s.Cortar(0, 11025);
        Assert.Equal(11025, s.Pcm.Length);
        s.Apagar(0, 1025);
        Assert.Equal(10000, s.Pcm.Length);
        // desfazer tudo volta ao começo; refazer de novo
        for (int i = 0; i < 7; i++) Assert.True(s.Desfazer());
        Assert.False(s.Desfazer());
        Assert.Equal(Seno(440), s.Pcm);
        Assert.True(s.Refazer());
        Assert.InRange(s.Pcm[5512..11025].Max(x => Math.Abs((int)x)), 7900, 8100);
    }

    [Fact]
    public void ThePitchTheJoinAndThePs1Preview()
    {
        var s = new SomEditavel(Seno(440), 22050);
        s.Tom(12);                                                         // uma oitava acima: o dobro da frequência, metade da duração
        Assert.InRange(s.Segundos, 0.49, 0.51);
        Assert.InRange(CruzamentosPorSegundo(s.Pcm, 22050), 870, 890);
        s.Tom(-12);
        Assert.InRange(CruzamentosPorSegundo(s.Pcm, 22050), 435, 445);
        s.Juntar(Seno(440, 44100, 0.5), 44100);                           // 0,5 s gravado a 44100 Hz entra a 22050
        Assert.InRange(s.Segundos, 1.49, 1.51);
        // como no PS1 a 11025 Hz: o mesmo tom, a taxa do espaço e o VAG (16 bytes por 28 amostras)
        var (pcm, taxa, bytes) = s.ComoNoPs1(11025);
        Assert.Equal(11025, taxa);
        Assert.InRange(CruzamentosPorSegundo(pcm, taxa), 430, 450);
        Assert.InRange(bytes, (int)(s.Segundos * 11025 / 28 * 16), (int)(s.Segundos * 11025 / 28 * 16) + 200);
        // salvar em sons_ia/ e ler de volta
        Assert.Throws<ArgumentException>(() => s.Salvar(_dir, "Grito!"));
        Assert.Equal("ia:grito.wav", s.Salvar(_dir, "grito"));
        var (lido, taxaLida) = WavReader.Read(Path.Combine(_dir, "sons_ia", "grito.wav"));
        Assert.Equal(s.Pcm, lido);
        Assert.Equal(22050u, taxaLida);
        Assert.Equal(new SomEditavel(lido, 22050).Picos(10), s.Picos(10));
    }

    [Fact]
    public void VZ3TheSpectrumTheSuggestedRateAndTheAdpcmLoop()
    {
        // um seno de 1 kHz a 44100 Hz: o espectrograma acende só a faixa do 1 kHz; a taxa sugerida é a menor (8 kHz)
        var grave = new SomEditavel(Seno(1000, 44100), 44100);
        byte[] e = grave.Espectrograma(10, 64);
        int faixa = (int)(1000.0 / 22050 * 64);
        Assert.True(e[5 * 64 + faixa] > 200 || e[5 * 64 + faixa + 1] > 200, "o 1 kHz aceso");
        Assert.True(e[5 * 64 + 60] < 60, "o agudo apagado");
        Assert.InRange(grave.Frequencia99(), 900, 1200);
        Assert.Equal(8000, grave.TaxaSugerida());
        // um seno de 9 kHz: precisa de 22050 (o Nyquist de 16000 é 8000, abaixo)
        Assert.Equal(22050, new SomEditavel(Seno(9000, 44100), 44100).TaxaSugerida());
        // o laço no PS2: os pontos no bloco de 28 amostras e a prévia com o laço 3 vezes
        var s = new SomEditavel(Seno(440), 22050);
        var (pcm, taxa, bytes, li, lf) = s.ComoNoConsole(22050, ps2: true, 1000, 5000);
        Assert.Equal((1008, 5012), (li, lf));
        Assert.Equal(22050, taxa);
        Assert.Equal(lf + 2 * (lf - li), pcm.Length);
        Assert.True(bytes < 22050 * 16 / 28 + 200);
        // sem laço, o PS2 só troca a taxa
        var (p2, t2, _, _, _) = s.ComoNoConsole(11025, ps2: true);
        Assert.Equal(11025, t2);
        Assert.InRange(p2.Length, 11000, 11060);
    }

    [AvaloniaFact]
    public void VZ3TheChainIsNonDestructiveReopensAndRunsInBatch()
    {
        var vm = new EditorSomViewModel(_dir);
        string wav = Path.Combine(_dir, "bruta.wav");
        File.WriteAllBytes(wav, SomEditavel.Wav(Seno(440), 22050));
        vm.Abrir(wav);
        vm.SelIni = 0;
        vm.SelFim = 11025;
        vm.CortarCommand.Execute(null);                  // trecho: a cadeia não serve para o lote
        vm.Ganho = 0.5;
        vm.MudarVolumeCommand.Execute(null);
        Assert.Equal(2, vm.Cadeia.Passos.Count);
        Assert.False(vm.AplicarEmLote(_dir));
        vm.DesfazerCommand.Execute(null);                // o desfazer tira o passo da cadeia
        Assert.Single(vm.Cadeia.Passos);
        vm.RefazerCommand.Execute(null);
        Assert.Equal(2, vm.Cadeia.Passos.Count);
        vm.Nome = "corte";
        Assert.True(vm.Salvar());
        string pasta = Path.Combine(_dir, "sons_ia");
        Assert.Equal(22050, SomEditavel.Abrir(Path.Combine(pasta, "bruto", "corte.wav")).Pcm.Length); // a bruta inteira
        Assert.Equal(11025, SomEditavel.Abrir(Path.Combine(pasta, "corte.wav")).Pcm.Length);           // a pronta cortada
        // reabrir: refeito da bruta pela cadeia, com os passos de volta
        var vm2 = new EditorSomViewModel(_dir);
        vm2.Abrir(Path.Combine(pasta, "corte.wav"));
        Assert.Equal(2, vm2.Cadeia.Passos.Count);
        Assert.Equal(11025, vm2.Som.Pcm.Length);
        Assert.InRange(vm2.Som.Pcm.Max(x => Math.Abs((int)x)), 7900, 8100);
        // o lote com passos do som inteiro: o volume em 2 WAV, os originais iguais
        var vm3 = new EditorSomViewModel(_dir);
        vm3.Abrir(wav);
        vm3.Ganho = 0.25;
        vm3.MudarVolumeCommand.Execute(null);
        string lote = Path.Combine(_dir, "lote");
        Directory.CreateDirectory(lote);
        File.WriteAllBytes(Path.Combine(lote, "a.wav"), SomEditavel.Wav(Seno(440), 22050));
        File.WriteAllBytes(Path.Combine(lote, "b.wav"), SomEditavel.Wav(Seno(880, 11025), 11025));
        Assert.True(vm3.AplicarEmLote(lote));
        Assert.InRange(SomEditavel.Abrir(Path.Combine(lote, "com_cadeia", "b.wav")).Pcm.Max(x => Math.Abs((int)x)), 3900, 4100);
        Assert.InRange(SomEditavel.Abrir(Path.Combine(lote, "b.wav")).Pcm.Max(x => Math.Abs((int)x)), 15900, 16000);
    }

    [Fact]
    public void TheMicrophoneRecordsOnThisComputer()
    {
        Assert.True(GravadorMicrofone.Microfones() > 0, "este teste precisa de um microfone no Windows (o PC do projeto tem o áudio USB)");
        using var g = new GravadorMicrofone();
        Assert.Null(g.Iniciar(22050));
        Thread.Sleep(700);
        Assert.True(g.Gravando);
        short[] pcm = g.Parar();
        Assert.False(g.Gravando);
        // ~0,7 s a 22050 Hz (os buffers de 100 ms; a abertura do Windows pode comer um pedaço do começo)
        Assert.InRange(pcm.Length, (int)(0.4 * 22050), (int)(1.2 * 22050));
        Assert.Equal(22050, g.Taxa);
        Assert.Empty(g.Parar());                                           // parar de novo não quebra
    }

    [AvaloniaFact]
    public void TheWindowEditsAndSaves()
    {
        MainWindow.IaSilencio = true;
        try
        {
            var salvos = new List<string>();
            var vm = new EditorSomViewModel(_dir, salvos.Add);
            var w = new EditorSomWindow(vm) { Width = 1100, Height = 560 };
            w.Show();
            string wav = Path.Combine(_dir, "seno.wav");
            File.WriteAllBytes(wav, SomEditavel.Wav(Seno(330), 22050));
            vm.Abrir(wav);
            Assert.Equal(22050, vm.Som.Pcm.Length);
            vm.SelIni = 0;
            vm.SelFim = 11025;
            vm.CortarCommand.Execute(null);
            Assert.Equal(11025, vm.Som.Pcm.Length);
            Assert.Equal((0, 0), (vm.SelIni, vm.SelFim));                  // depois de cortar, sem trecho
            vm.SaidaCommand.Execute(null);
            Assert.True(Math.Abs((int)vm.Som.Pcm[^1]) < 50);
            vm.TaxaPs1 = 11025;
            vm.OuvirPs1Command.Execute(null);
            Assert.True(File.Exists(vm.UltimoTocado));
            Assert.Equal(11025u, WavReader.Read(vm.UltimoTocado!).SampleRate);
            vm.DesfazerCommand.Execute(null);
            Assert.True(Math.Abs((int)vm.Som.Pcm[^1]) > 1000 || Math.Abs((int)vm.Som.Pcm[^100]) > 1000);
            vm.Nome = "porta";
            Assert.True(vm.Salvar());
            Assert.Equal(["ia:porta.wav"], salvos);
            Assert.Contains("porta", vm.Sons);
            Assert.True(File.Exists(Path.Combine(_dir, "sons_ia", "porta.wav")));
            vm.SelIni = 3000;
            vm.SelFim = 6000;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps1_editor_som.png"));
            w.Close();
        }
        finally
        {
            MainWindow.IaSilencio = false;
        }
    }
}
