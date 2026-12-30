using Avalonia.Controls;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O compositor do PS1 (22/10): o sintetizador de SoundFont no PC (a conta do musica.c do PS2 em C#) toca a nota na
/// altura certa e na hora certa, o laço emenda, a partitura vai e volta pelo arquivo e pelo MIDI, a ideia pronta do
/// compositor vira partitura e o "pôr no jogo" grava o WAV de CD e a faixa do music.json.
/// </summary>
public sealed class CompositorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "compositor_" + Guid.NewGuid().ToString("N")[..8]);

    public CompositorTests() => Directory.CreateDirectory(_dir);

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

    private static string Sf2()
    {
        string? sf2 = Ps2Musica.SoundFontPadrao(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")));
        Assert.True(sf2 != null, "falta o FluidR3_GM (python tools/ps2_setup/soundfont.py)");
        return sf2!;
    }

    /// <summary>A frequência do trecho (canal esquerdo) pela autocorrelação, entre 50 e 2000 Hz.</summary>
    private static double Frequencia(short[] estereo, int taxa, double de, double ate)
    {
        int a = (int)(de * taxa), b = (int)(ate * taxa);
        var x = new double[b - a];
        for (int i = 0; i < x.Length; i++) x[i] = estereo[2 * (a + i)];
        int melhor = 0;
        double melhorV = double.MinValue;
        for (int lag = taxa / 2000; lag <= taxa / 50; lag++)
        {
            double s = 0;
            for (int i = 0; i + lag < x.Length; i++) s += x[i] * x[i + lag];
            s /= x.Length - lag;
            if (s > melhorV)
            {
                melhorV = s;
                melhor = lag;
            }
        }
        // o refino entre os vizinhos (parábola)
        double R(int l)
        {
            double s = 0;
            for (int i = 0; i + l < x.Length; i++) s += x[i] * x[i + l];
            return s / (x.Length - l);
        }
        double y0 = R(melhor - 1), y1 = R(melhor), y2 = R(melhor + 1), d = (y0 - y2) / (2 * (y0 - 2 * y1 + y2));
        return taxa / (melhor + (double.IsFinite(d) ? d : 0));
    }

    private static double Rms(short[] estereo, int taxa, double de, double ate)
    {
        int a = (int)(de * taxa), b = (int)(ate * taxa);
        double s = 0;
        for (int i = a; i < b; i++) s += (double)estereo[2 * i] * estereo[2 * i] + (double)estereo[2 * i + 1] * estereo[2 * i + 1];
        return Math.Sqrt(s / Math.Max(1, 2 * (b - a)));
    }

    /// <summary>Uma nota de flauta (programa 73) segurada.</summary>
    private static Partitura UmaNota(int nota, int inicio, int duracao, bool laco = false) => new()
    {
        Bpm = 120,
        Compassos = 2,
        Laco = laco,
        Faixas = [new PartituraFaixa { Nome = "Flauta", Programa = 73, Notas = [new PartituraNota { Nota = nota, Inicio = inicio, Duracao = duracao }] }],
    };

    [Fact]
    public void TheNoteSoundsAtTheRightPitchAndTime()
    {
        string sf2 = Sf2();
        // 120 BPM: o passo (semicolcheia) dura 0,125 s; a nota começa no passo 4 (0,5 s) e dura 12 passos (1,5 s)
        var (la, avisos, notas) = UmaNota(69, 4, 12).Renderizar(sf2);
        Assert.Empty(avisos);
        Assert.InRange(notas, 1, 2);                                                         // a flauta do FluidR3 tem 2 amostras por nota (esquerda e direita)
        Assert.Equal(2 * (int)Math.Ceiling((2 * 16 * 0.125 + 3) * 44100), la.Length);   // 4 s + o rabo de 3 s, estéreo
        Assert.True(Rms(la, 44100, 0.0, 0.48) < 1, "antes da nota, silêncio");
        Assert.True(Rms(la, 44100, 0.6, 1.8) > 300, "a nota soa");
        double f = Frequencia(la, 44100, 0.8, 1.6);
        Assert.InRange(f, 440 * 0.99, 440 * 1.01);                                         // o lá 4
        double f2 = Frequencia(UmaNota(81, 4, 12).Renderizar(sf2).Pcm, 44100, 0.8, 1.6);
        Assert.InRange(f2 / f, 1.98, 2.02);                                                // uma oitava acima: o dobro
        // o começo da nota cai no bloco dela (1024 amostras = 23 ms a 44100 Hz)
        int onset = Enumerable.Range(0, la.Length / 2).First(i => Math.Abs((int)la[2 * i]) > 30);
        Assert.InRange(onset / 44100.0, 0.5 - 0.024, 0.5 + 0.03);
        // a mesma partitura dá o mesmo som
        Assert.Equal(la, UmaNota(69, 4, 12).Renderizar(sf2).Pcm);
    }

    [Fact]
    public void TheLoopCarriesTheTailIntoTheStart()
    {
        string sf2 = Sf2();
        // uma nota só no último compasso: sem laço o começo é silêncio; com laço, o rabo dela soa no começo (o jogo repete)
        Partitura semLaco = UmaNota(64, 24, 8), comLaco = UmaNota(64, 24, 8, laco: true);
        short[] a = semLaco.Renderizar(sf2).Pcm, b = comLaco.Renderizar(sf2).Pcm;
        Assert.Equal(2 * (int)Math.Ceiling(4.0 * 44100), b.Length);                       // o laço tem a duração exata da música
        Assert.True(Rms(a, 44100, 0.0, 0.05) < 1);
        Assert.True(Rms(b, 44100, 0.0, 0.05) > 20, "o rabo da nota do fim emenda no começo");
        // a última amostra e a primeira são vizinhas no som (sem estalo na volta)
        Assert.True(Math.Abs(b[^2] - b[0]) < 2000 && Math.Abs(b[^1] - b[1]) < 2000);
    }

    [Fact]
    public void TheScoreGoesAndComesBackThroughTheFileAndMidi()
    {
        var p = new Partitura
        {
            Titulo = "Tema do porão",
            Bpm = 90,
            Compassos = 4,
            Faixas =
            [
                new PartituraFaixa { Nome = "Baixo", Programa = 32, Volume = 90, Pan = 40, Notas = [new() { Nota = 40, Inicio = 0, Duracao = 8 }, new() { Nota = 43, Inicio = 8, Duracao = 8 }] },
                new PartituraFaixa { Nome = "Bateria", Programa = 128, Notas = [new() { Nota = 36, Inicio = 0, Duracao = 1 }, new() { Nota = 38, Inicio = 4, Duracao = 1, Vel = 80 }] },
                new PartituraFaixa { Nome = "Melodia", Programa = 73, Notas = [new() { Nota = 72, Inicio = 16, Duracao = 6, Vel = 110 }] },
            ],
        };
        int[] canais = p.Canais();
        Assert.Equal((0, 9, 1), (canais[0], canais[1], canais[2]));                        // a bateria no canal 10
        p.Salvar(_dir, "porao");
        Assert.Equal(["porao"], Partitura.Lista(_dir));
        Partitura lida = Partitura.Abrir(_dir, "porao");
        Assert.Equal(("Tema do porão", 90, 4, 3), (lida.Titulo, lida.Bpm, lida.Compassos, lida.Faixas.Count));
        Assert.Equal(p.Faixas[1].Notas.Select(n => (n.Nota, n.Inicio, n.Duracao, n.Vel)), lida.Faixas[1].Notas.Select(n => (n.Nota, n.Inicio, n.Duracao, n.Vel)));
        Assert.Throws<ArgumentException>(() => p.Salvar(_dir, "Porão"));
        // o MIDI: as mesmas notas, instrumentos, volume e pan voltam
        Partitura m = Partitura.DeMidi(p.Midi(), 90, "de volta");
        Assert.Equal(4, m.Compassos);
        foreach (PartituraFaixa f in p.Faixas)
        {
            PartituraFaixa g = m.Faixas.Single(x => x.Programa == f.Programa);
            Assert.Equal(f.Notas.Select(n => (n.Nota, n.Inicio, n.Duracao, n.Vel)), g.Notas.Select(n => (n.Nota, n.Inicio, n.Duracao, n.Vel)));
            if (!f.Bateria) Assert.Equal((f.Volume, f.Pan), (g.Volume, g.Pan));
        }
        // fora da faixa volta para dentro
        var ruim = new Partitura { Bpm = 999, Compassos = 0, Faixas = [new() { Programa = 300, Notas = [new() { Nota = 200, Inicio = 99, Duracao = 4 }, new() { Nota = 60, Inicio = 15, Duracao = 50 }] }] };
        Partitura.Normalizar(ruim);
        Assert.Equal((Partitura.BpmMax, 1, 128), (ruim.Bpm, ruim.Compassos, ruim.Faixas[0].Programa));
        Assert.Equal((60, 15, 1), (ruim.Faixas[0].Notas.Single().Nota, ruim.Faixas[0].Notas[0].Inicio, ruim.Faixas[0].Notas[0].Duracao));
    }

    [Fact]
    public void AnIdeaFromTheComposerBecomesAScoreAndGoesToTheGame()
    {
        string sf2 = Sf2();
        Assert.Contains(Partitura.Instrumentos(sf2), i => i.Programa == 0);              // o piano
        Assert.Contains(Partitura.Instrumentos(sf2), i => i.Programa == 128);            // a bateria
        MusicaComposta ideia = Ps2Compositor.Compor(new PedidoMusica { Estilo = "terror", Compassos = 4, Semente = 7 });
        Partitura p = Partitura.DeMidi(ideia.Midi, ideia.Bpm, "Terror");
        Assert.Equal(ideia.Bpm, p.Bpm);
        Assert.Equal(4, p.Compassos);
        Assert.True(p.Faixas.Count >= 2);
        Assert.Equal(ideia.Notas, p.Faixas.Sum(f => f.Notas.Count));
        // pôr no jogo: o WAV de CD (44100 Hz, 16 bits, estéreo) e a faixa no music.json; de novo, atualiza (não duplica)
        var avisos = new List<string>();
        string id = p.PorNoJogo(_dir, "tema_terror", sf2, avisos);
        Assert.Equal("TEMA_TER", id);
        byte[] wav = File.ReadAllBytes(Path.Combine(_dir, "audio", "musicas", "tema_terror.wav"));
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal((1, 2, 44100, 16), (BitConverter.ToInt16(wav, 20), BitConverter.ToInt16(wav, 22), BitConverter.ToInt32(wav, 24), BitConverter.ToInt16(wav, 34)));
        Assert.Equal((int)Math.Ceiling(p.Segundos * 44100) * 4, BitConverter.ToInt32(wav, 40));
        MusicFile mf = MusicFile.Load(_dir);
        MusicTrackDef t = Assert.Single(mf.Tracks);
        Assert.Equal(("TEMA_TER", "audio/musicas/tema_terror.wav", true, "Terror"), (t.Id, t.Source, t.Loop, t.Title));
        p.Titulo = "Terror 2";
        p.PorNoJogo(_dir, "tema_terror", sf2, avisos);
        Assert.Equal("Terror 2", Assert.Single(MusicFile.Load(_dir).Tracks).Title);
        // o build do PS1 faz a faixa de CD-DA com ela (o FFmpeg do projeto)
        Assert.True(Ps1Engine.Core.Video.Editing.Ffmpeg.Find() != null, "falta o FFmpeg em tools/ffmpeg");
        MusicBuildResult r = MusicBuilder.Build(_dir);
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        string cd = Assert.Single(Directory.GetFiles(Path.Combine(_dir, "music"), "*.wav"));
        Assert.Contains("TEMA_TER", Path.GetFileName(cd), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(44100, BitConverter.ToInt32(File.ReadAllBytes(cd), 24));
    }
}

/// <summary>A aba 🎼 Compositor na janela do PS1: a ideia pronta, o clique no piano-roll, ouvir, salvar e pôr no jogo.</summary>
[Collection("Studio")]
public sealed class CompositorJanelaTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public CompositorJanelaTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        Ps1Engine.Studio.ProjectContext.SetProject(_project);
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

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task TheTabComposesAndPutsTheSongInTheGame()
    {
        Ps1Engine.Studio.MainWindow.IaSilencio = true;
        try
        {
            var w = new Ps1Engine.Studio.MainWindow { Width = 1600, Height = 900 };
            w.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            w.FindControl<Avalonia.Controls.TabItem>("CompositorTab")!.IsSelected = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Ps1Engine.Studio.ViewModels.CompositorViewModel vm = w.CompositorVm!;
            Assert.True(vm.Instrumentos.Count > 100, vm.Status);                       // os instrumentos do FluidR3_GM
            Assert.Equal(3, vm.Faixas.Count);                                          // a música nova: melodia, baixo, bateria
            // a ideia pronta de 4 compassos
            vm.Estilo = "calmo";
            vm.Compassos = 4;
            vm.IdeiaCommand.Execute(null);
            Assert.Equal(4, vm.Musica.Compassos);
            int antes = vm.Musica.Faixas.Sum(f => f.Notas.Count);
            Assert.True(antes > 10);
            // o piano-roll: põe uma nota de 1/4 (4 passos) na 1ª faixa e tira com o segundo clique
            vm.FaixaIndex = 0;
            vm.DuracaoIndex = 2;
            int livre = Enumerable.Range(0, vm.Musica.Passos).First(p => !vm.Faixa!.Notas.Any(n => n.Nota == 100 && p >= n.Inicio && p < n.Inicio + n.Duracao));
            vm.Clicar(livre, 100, direito: false);
            Assert.Contains(vm.Faixa!.Notas, n => n.Nota == 100 && n.Inicio == livre);
            Assert.Equal(antes + 1, vm.Musica.Faixas.Sum(f => f.Notas.Count));
            vm.Clicar(livre, 100, direito: false);
            Assert.Equal(antes, vm.Musica.Faixas.Sum(f => f.Notas.Count));
            vm.Clicar(livre, 100, direito: false);
            // o instrumento da faixa
            vm.InstrumentoIndex = vm.Instrumentos.IndexOf(vm.Instrumentos.First(i => i.StartsWith("001", StringComparison.Ordinal))); // o piano
            Assert.Equal(0, vm.Faixa!.Programa);
            // ouvir (sem som no teste: o WAV fica gravado) e pôr no jogo
            await vm.OuvirCommand.ExecuteAsync(null);
            Assert.True(File.Exists(vm.UltimaPrevia), vm.Status);
            vm.Nome = "tema_calmo";
            vm.Titulo = "Tema calmo";
            await vm.PorNoJogoCommand.ExecuteAsync(null);
            Assert.True(File.Exists(Partitura.Caminho(_project, "tema_calmo")), vm.Status);
            Assert.True(File.Exists(Path.Combine(_project, Partitura.Pasta, "tema_calmo.mid")));
            Assert.True(File.Exists(Path.Combine(_project, "audio", "musicas", "tema_calmo.wav")));
            // a aba 🎵 Músicas relê: a faixa nova está no que ela guarda (e não some na próxima gravação dela)
            Assert.Contains(w.MusicData.Tracks, t => t.Id == "TEMA_CAL" && t.Title == "Tema calmo");
            Assert.True(w.ChangeMusic(_ => { }, "teste"));
            Assert.Contains(MusicFile.Load(_project).Tracks, t => t.Id == "TEMA_CAL");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps1_aba_compositor.png"));
            w.Close();
        }
        finally
        {
            Ps1Engine.Studio.MainWindow.IaSilencio = false;
        }
    }
}
