using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Sons do jogo: catálogo da biblioteca local (classificação pelo nome da pasta, só cabeçalhos), conversão
/// (taxa com filtro, corte, fim suavizado, pico, VAG) e o banco do jogo (sound_bank_data.c). Usa uma biblioteca
/// sintética com a mesma organização do Music 2000 (a de verdade fica fora do git); o teste com os sons de verdade
/// é o SOUNDTEST do emulador.
/// </summary>
public class GameSoundsTests
{
    internal static short[] Tone(double hz, double seconds, int rate = 44100, double amp = 12000)
    {
        var s = new short[(int)(seconds * rate)];
        for (int i = 0; i < s.Length; i++) s[i] = (short)(amp * Math.Sin(2 * Math.PI * hz * i / rate));
        return s;
    }

    internal static void WriteWav(string path, short[] pcm, int rate = 44100)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Ps1Engine.Studio.MainWindow.MakeWav(pcm, rate));
    }

    /// <summary>Biblioteca falsa com todos os sons padrão (tons de 300 a 1700 Hz, 1,5 s) e algumas pastas extras.</summary>
    /// <summary>Espaços cujo som padrão vem da biblioteca (os outros são sintetizados pelo Studio).</summary>
    internal static int LibraryDefaults => GameSounds.Slots.Count(s => !SoundSynth.IsSynth(s.DefaultSample) &&
                                                                      !s.DefaultSample.StartsWith(GameSounds.AmbientePrefix, StringComparison.Ordinal) &&
                                                                      !s.DefaultSample.StartsWith(PhonemeVoice.Prefix, StringComparison.Ordinal));

    internal static string FakeLibrary()
    {
        string root = Path.Combine(Path.GetTempPath(), "biblioteca_" + Guid.NewGuid().ToString("N"), "Sample library");
        int k = 0;
        // os padrões que são da biblioteca (os sintetizados não têm arquivo)
        foreach (SoundSlot s in GameSounds.Slots.Where(s => !SoundSynth.IsSynth(s.DefaultSample))) WriteWav(Path.Combine(root, s.DefaultSample), Tone(300 + 100 * k++, 1.5));
        WriteWav(Path.Combine(root, "bass_synth", "acidic.wav"), Tone(110, 2));
        WriteWav(Path.Combine(root, "guitar_distorted riffs", "riff 1.wav"), Tone(220, 3.5));
        WriteWav(Path.Combine(root, "singing_spoken_ted", "hello.wav"), Tone(180, 1));
        WriteWav(Path.Combine(root, "sound effect_animal", "garden 1.wav"), Tone(900, 4));
        return root;
    }

    private static double Rms(short[] s, int from = 0, int to = -1)
    {
        if (to < 0) to = s.Length;
        double sum = 0;
        for (int i = from; i < to; i++) sum += (double)s[i] * s[i];
        return Math.Sqrt(sum / Math.Max(1, to - from));
    }

    [Theory]
    [InlineData("percussion_strange", 0.3, "Percussão", "estranha", SoundLibrary.UsageEffect, "Terror / suspense / industrial")]
    [InlineData("bass_synth", 1.0, "Baixo", "sintetizado", SoundLibrary.UsageInstrument, "Eletrônica (techno, trance, house)")]
    [InlineData("guitar_distorted riffs", 3.0, "Guitarra", "distorcido (riffs)", SoundLibrary.UsageLoop, "Rock pesado / metal")]
    [InlineData("rapping_danny", 1.0, "Voz: rap", "Danny", SoundLibrary.UsageVoice, "Hip hop")]
    [InlineData("singing_spoken_ted", 1.0, "Voz: falada", "Ted", SoundLibrary.UsageVoice, "Pop / dance (vocal)")]
    [InlineData("sound effect_animal", 4.0, "Efeito sonoro", "animais", SoundLibrary.UsageAmbience, "Natureza / ambiente")]
    [InlineData("vinyl_stops", 0.5, "Vinil", "paradas", SoundLibrary.UsageEffect, "Hip hop")]
    public void FoldersAreClassified(string folder, double seconds, string cat, string sub, string usage, string style)
    {
        Assert.Equal((cat, sub, usage, style), SoundLibrary.Classify(folder, seconds));
    }

    /// <summary>
    /// H1: o teto do banco pelo eco das salas: Studio Small (8.000 bytes, 8 KB em blocos de 2 KB) deixa até 0x7D000 (o
    /// eco em 0x7E000 e os 4 KB da área de sala no meio); Echo (98.368 bytes = 0x18800) fica em 0x66800; sem salas, o
    /// fixo de sempre.
    /// </summary>
    [Fact]
    public void TetoDoBancoSegueOEcoDasSalas()
    {
        Assert.Equal(0x7D000, GameSounds.TetoDoBanco([2]));
        Assert.Equal(0x7D000, GameSounds.TetoDoBanco([2, 2, 0]));
        Assert.Equal(0x7A000, GameSounds.TetoDoBanco([2, 3])); // Studio Medium: 18.496 bytes = 10 blocos de 2 KB
        Assert.Equal(0x66800, GameSounds.TetoDoBanco([7]));
        Assert.Equal(GameSounds.SpuEnd, GameSounds.TetoDoBanco([]));
        foreach (int m in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 })
            Assert.True(GameSounds.TetoDoBanco([m]) + GameSounds.ReservaSala <= SpuReverbPresets.WorkAreaStart(m));
    }

    /// <summary>H1: o id do espaço vira o nome no CD (M_&lt;ID&gt;.VAG, 8 letras no ISO 9660): até 6 letras.</summary>
    [Fact]
    public void IdsDosEspacosCabemNoNomeDoCd()
    {
        Assert.All(GameSounds.Slots, s => Assert.InRange(s.Id.Length, 1, 6));
        Assert.Equal(GameSounds.Slots.Length, GameSounds.Slots.Select(s => s.Id).Distinct().Count());
        Assert.NotEmpty(SoundSynth.Generate("coracao"));
        Assert.NotEmpty(SoundSynth.Generate("armario"));
    }

    [Fact]
    public void ScanReadsHeadersAndReportGroups()
    {
        string root = FakeLibrary();
        try
        {
            List<LibrarySample> all = SoundLibrary.Scan(root);
            Assert.Equal(LibraryDefaults + 4, all.Count);
            LibrarySample riff = all.Single(s => s.Name == "riff 1");
            Assert.Equal(("guitar_distorted riffs/riff 1.wav", 1, 44100, 16), (riff.RelativePath, riff.Channels, riff.Rate, riff.Bits));
            Assert.Equal(3.5, riff.Seconds, 2);
            string report = SoundLibrary.Report(all, "Biblioteca");
            Assert.Contains("| Guitarra | distorcido (riffs) | 1 |", report);
            Assert.Contains("16 bits 44100 Hz mono", report);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, true);
        }
    }

    [Fact]
    public void ResampleKeepsTheToneAndRemovesWhatWouldAlias()
    {
        short[] low = GameSounds.Resample(Tone(1000, 1), 44100, 22050);
        Assert.Equal(22050, low.Length);
        Assert.InRange(Rms(low, 100, low.Length - 100), 12000 / Math.Sqrt(2) * 0.95, 12000 / Math.Sqrt(2) * 1.05);
        // 1 kHz: 2000 passagens por zero em 1 s
        int crossings = 0;
        for (int i = 1; i < low.Length; i++) if ((low[i - 1] < 0) != (low[i] < 0)) crossings++;
        Assert.InRange(crossings, 1995, 2005);
        // 15 kHz não cabe em 11025 Hz (limite 5,5 kHz): sem filtro viraria um tom falso; com filtro quase some
        short[] alias = GameSounds.Resample(Tone(15000, 1), 44100, 11025);
        Assert.True(Rms(alias, 100, alias.Length - 100) < 12000 * 0.05, "o filtro tira o que dobraria");
        Assert.InRange(GameSounds.Resample(Tone(100, 0.1), 44100, 16000).Length, 1595, 1605); // taxa qualquer: seno janelado fracionário
    }

    [Fact]
    public void PrepareCutsFadesAndNormalizes()
    {
        var c = new SoundChoice { MaxSeconds = 0.5f, Rate = 22050 };
        short[] p = GameSounds.Prepare(Tone(440, 2, amp: 3000), 44100, c);
        Assert.Equal(11025, p.Length);
        // D2: o tom contínuo vai para o volume ouvido da régua (−16 dB de RMS), não para o pico de −1 dBFS
        Assert.InRange(GameSounds.VolumeOuvidoDb(p, 22050), GameSounds.ReguaAlvoDb - 0.3, GameSounds.ReguaAlvoDb + 0.3);
        Assert.True(p.Max(s => Math.Abs((int)s)) < 29300);
        Assert.True(Math.Abs((int)p[^1]) < 300, "o fim é suavizado (sem estalo)");
    }

    [Fact]
    public void TheCommonRulerEvensTheLoudAndTheShortSoundsWithThePeakCapped()
    {
        // D2: um rugido contínuo alto e um estalo curto e baixo no silêncio: os dois chegam ao mesmo volume ouvido (o
        // rugido desce, o estalo sobe; o silêncio em volta do estalo não conta, pelo portão)
        short[] rugido = Tone(120, 1.0, rate: 22050, amp: 30000);
        var g1 = GameSounds.AplicarRegua(rugido, 22050);
        Assert.True(g1.GanhoDb < 0, "o rugido desce");
        Assert.InRange(GameSounds.VolumeOuvidoDb(rugido, 22050), GameSounds.ReguaAlvoDb - 0.3, GameSounds.ReguaAlvoDb + 0.3);
        var estalo = new short[22050];
        for (int i = 0; i < 220; i++) estalo[11000 + i] = (short)(i % 2 == 0 ? 2000 : -2000);
        var g2 = GameSounds.AplicarRegua(estalo, 22050);
        Assert.True(g2.GanhoDb > 0, "o estalo sobe");
        Assert.InRange(GameSounds.VolumeOuvidoDb(estalo, 22050), GameSounds.ReguaAlvoDb - 0.5, GameSounds.ReguaAlvoDb + 0.5);
        // pulsos finos (o pico muito acima do RMS): o ganho para o alvo estouraria; para no teto do pico (−1 dBFS)
        var pulsos = new short[22050];
        for (int i = 0; i < pulsos.Length; i += 441) pulsos[i] = 1000;
        GameSounds.AplicarRegua(pulsos, 22050);
        Assert.InRange(pulsos.Max(s => Math.Abs((int)s)), 29000, 29300);
        Assert.True(GameSounds.VolumeOuvidoDb(pulsos, 22050) < GameSounds.ReguaAlvoDb, "ficou abaixo do alvo, sem estourar");
        // o silêncio fica mudo (sem ganho infinito)
        var mudo = new short[1000];
        Assert.Equal(0, GameSounds.AplicarRegua(mudo, 22050).GanhoDb);
        Assert.Contains("mudo", GameSounds.ReguaTexto("x", GameSounds.AplicarRegua(mudo, 22050)), StringComparison.Ordinal);
    }

    [Fact]
    public void BuildConvertsDefaultsWritesTheBankAndDecodesBack()
    {
        string root = FakeLibrary();
        string proj = Path.Combine(Path.GetTempPath(), "proj_som_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(proj, "src"));
        try
        {
            SoundBuildResult r = GameSounds.Build(proj, root);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            Assert.Equal(GameSounds.Slots.Length, r.Sounds);
            Assert.InRange(r.SpuBytes, 1, GameSounds.SpuEnd - GameSounds.SpuStart);
            string data = File.ReadAllText(Path.Combine(proj, "src", "sound_bank_data.c"));
            Assert.Contains("{ \"TIRO\", \"\\\\ASSETS\\\\AUDIO\\\\M_TIRO.VAG;1\", 22050, 90,", data);
            Assert.Contains("{ \"PASSO\", \"\\\\ASSETS\\\\AUDIO\\\\M_PASSO.VAG;1\", 22050, 55,", data); // sintetizado (sem licença)
            Assert.Contains($"g_SoundBankCount = {GameSounds.Slots.Length};", data);
            // o VAG decodificado de volta é parecido com o som preparado (ADPCM de 4 bits: relação sinal/ruído > 20 dB)
            SoundSlot porta = GameSounds.Slots.Single(s => s.Id == "PORTA");
            var (pcm, rate) = WavReader.Read(Path.Combine(root, porta.DefaultSample));
            short[] prepared = GameSounds.Prepare(pcm, rate, SoundsFile.Defaults().Slots["PORTA"]);
            var (back, backRate) = VagDecoder.Decode(File.ReadAllBytes(GameSounds.VagPath(proj, "PORTA")));
            Assert.Equal(22050u, backRate);
            double err = 0, sig = 0;
            for (int i = 0; i < prepared.Length; i++)
            {
                err += Math.Pow(prepared[i] - back[i], 2);
                sig += Math.Pow(prepared[i], 2);
            }
            Assert.True(10 * Math.Log10(sig / err) > 20, $"SNR {10 * Math.Log10(sig / err):0.0} dB");

            // sem a biblioteca: os VAG já convertidos continuam valendo
            Assert.True(GameSounds.Build(proj, Path.Combine(root, "nao_existe")).Ok);
            Assert.True(File.Exists(GameSounds.VagPath(proj, "TIRO")));
            // "sem som" num espaço: o VAG sai e o banco fica com um a menos
            SoundsFile f = SoundsFile.LoadOrDefaults(proj);
            f.Slots["MENUMV"].Sample = string.Empty;
            f.Save(proj);
            SoundBuildResult r2 = GameSounds.Build(proj, root);
            Assert.Equal(GameSounds.Slots.Length - 1, r2.Sounds);
            Assert.False(File.Exists(GameSounds.VagPath(proj, "MENUMV")));
            // som que não existe na biblioteca é problema (o build para)
            f.Slots["TIRO"].Sample = "percussion_strange/nao existe.wav";
            f.Save(proj);
            Assert.Contains(GameSounds.Build(proj, root).Problems, p => p.Contains("não existe", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, true);
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void SoundsJsonIsValidated()
    {
        string proj = Path.Combine(Path.GetTempPath(), "proj_json_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            Assert.Equal(GameSounds.Slots.Length, SoundsFile.LoadOrDefaults(proj).Slots.Count); // sem arquivo: padrões
            File.WriteAllText(SoundsFile.PathIn(proj), "{ \"version\": 1, \"slots\": { \"TIRO\": { \"sample\": \"x.wav\", \"volume\": 80, \"rate\": 16000, \"maxSeconds\": 1 } } }");
            Assert.Throws<InvalidDataException>(() => SoundsFile.LoadOrDefaults(proj));
            File.WriteAllText(SoundsFile.PathIn(proj), "{ \"version\": 1, \"slots\": { \"TIRO\": { \"sample\": \"x.wav\", \"volume\": 50, \"rate\": 11025, \"maxSeconds\": 1 } } }");
            SoundsFile f = SoundsFile.LoadOrDefaults(proj);
            Assert.Equal(("x.wav", 50), (f.Slots["TIRO"].Sample, f.Slots["TIRO"].Volume));
            Assert.Equal(GameSounds.Slots.Single(s => s.Id == "PORTA").DefaultSample, f.Slots["PORTA"].Sample); // o resto fica padrão
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }
}
