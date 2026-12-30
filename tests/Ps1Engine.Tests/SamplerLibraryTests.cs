using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Biblioteca de samplers (E-mu, Fairlight, Roland em formato Akai S5000): leitura dos programas AKP, classificação,
/// organização por categoria (o programa vai junto com os WAV dele), desfazer, catálogo, e o som de sampler indo para
/// o jogo (reamostragem de taxa qualquer e VAG no build). Usa uma biblioteca pequena gerada no teste (as reais são de
/// terceiros e ficam só no computador do usuário).
/// </summary>
[Collection("Studio")]
public sealed class SamplerLibraryTests : IDisposable
{
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), $"samplers_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tmp)) Directory.Delete(_tmp, recursive: true);
    }

    private static void Wav(string path, int rate, double seconds, double hz = 440)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        int n = (int)(rate * seconds);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8);
        w.Write(36 + n * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * hz * i / rate) * 12000));
    }

    /// <summary>Um AKP mínimo: RIFF/APRG com um "zone" por amostra (byte 1 = tamanho do nome, depois o nome).</summary>
    private static byte[] Akp(params string[] samples)
    {
        var body = new MemoryStream();
        body.Write("APRG"u8);
        body.Write("prg \u0006\0\0\0\0\0\0\0\0\0"u8);
        foreach (string s in samples)
        {
            body.Write("zone"u8);
            var z = new byte[48];
            z[1] = (byte)s.Length;
            Encoding.ASCII.GetBytes(s).CopyTo(z, 2);
            body.Write(BitConverter.GetBytes(48));
            body.Write(z);
        }
        var all = new MemoryStream();
        all.Write("RIFF"u8);
        all.Write(BitConverter.GetBytes((int)body.Length));
        body.Position = 0;
        body.CopyTo(all);
        return all.ToArray();
    }

    [Fact]
    public void ReadsAkpAndClassifies()
    {
        Assert.Equal(["Kick 1", "Snare 2"], SamplerLibrary.AkpSampleNames(Akp("Kick 1", "Snare 2")));
        Assert.Empty(SamplerLibrary.AkpSampleNames("RIFF\0\0\0\0WAVE"u8));
        Assert.Equal(["bras", "ens", "c", "3"], SamplerLibrary.Tokens("BrasEnsC3"));
        Assert.Equal(SamplerLibrary.Brass, SamplerLibrary.ClassifyText("BrasEnsC3"));
        Assert.Equal(SamplerLibrary.Bass, SamplerLibrary.ClassifyText("Fairlight BowdBass4 C2"));
        Assert.Equal(SamplerLibrary.Drums, SamplerLibrary.ClassifyText("Tom 2 low"));
        Assert.Equal(SamplerLibrary.Other, SamplerLibrary.ClassifyText("Custom Bottom"));       // "tom" só como palavra
        Assert.Equal(SamplerLibrary.Effects, SamplerLibrary.ClassifyText("Long Thunder"));
        Assert.Equal(SamplerLibrary.Synth, SamplerLibrary.Classify("Vintage Synths", ["SYNTHS"], ["Choir Vox"])); // a pasta vence a amostra
        Assert.Equal(SamplerLibrary.Ethnic, SamplerLibrary.Classify("Grupo 7", ["EMULATOR 2", "ETHNIC"]));
        Assert.Equal("E-mu Emulator II", SamplerLibrary.SamplerOf("E-MU Emulator II/x/akai s5000/EMULATOR 2/SFX"));
        Assert.Equal("Roland S-550", SamplerLibrary.SamplerOf("Roland S 50.550.770/akai s5000/ROLAND S 550"));
        Assert.Equal("Terror / suspense", SamplerLibrary.StyleOf("E-mu Emax", "MALE_CHOIR", SamplerLibrary.Voices));
        Assert.Equal(SoundLibrary.UsageAmbience, SamplerLibrary.UsageOf(SamplerLibrary.Effects, 5));
        Assert.Equal(SoundLibrary.UsageEffect, SamplerLibrary.UsageOf(SamplerLibrary.Drums, 0.3));
    }

    [Fact]
    public void OrganizesByCategoryKeepsProgramsTogetherAndUndoes()
    {
        string src = Path.Combine(_tmp, "samples"), dest = Path.Combine(_tmp, "biblioteca", "samplers");
        string eii = Path.Combine(src, "E-MU Emulator II", "E-MU Emulator II", "akai s5000", "EMULATOR 2");
        Wav(Path.Combine(eii, "SFX", "Long Thunder", "Thunder-L.wav"), 27778, 0.5);
        File.WriteAllBytes(Path.Combine(eii, "SFX", "Long Thunder", "Long Thunder.akp"), Akp("Thunder-L"));
        string s50 = Path.Combine(src, "Roland S 50.550.770", "Roland S 50.550.770", "akai s5000", "ROLAND S 50");
        Wav(Path.Combine(s50, "Kick 1.wav"), 30000, 0.2);
        Wav(Path.Combine(s50, "28-2.wav"), 30000, 0.2);
        File.WriteAllBytes(Path.Combine(s50, "S50_808 Perc.akp"), Akp("Kick 1"));
        Wav(Path.Combine(src, "E-MU Emax", "E-MU Emax", "akai s5000", "FAIRLIGHT_1", "SAMPLE 1.wav"), 27778, 0.2);

        var plan = SamplerLibrary.Plan(src).ToDictionary(p => Path.GetFileName(p.From), p => p.ToRelative);
        Assert.Equal("Efeitos sonoros/E-mu Emulator II/Long Thunder/Thunder-L.wav", plan["Thunder-L.wav"]);
        Assert.Equal("Efeitos sonoros/E-mu Emulator II/Long Thunder/Long Thunder.akp", plan["Long Thunder.akp"]);
        Assert.Equal("Bateria e percussão/Roland S-50/S50_808 Perc.akp", plan["S50_808 Perc.akp"]);
        Assert.Equal("Bateria e percussão/Roland S-50/Kick 1.wav", plan["Kick 1.wav"]);   // vai com o programa
        Assert.Equal("Outros/Roland S-50/28-2.wav", plan["28-2.wav"]);                    // solto, sem palavra
        Assert.Equal("Outros/E-mu Emax/FAIRLIGHT_1/SAMPLE 1.wav", plan["SAMPLE 1.wav"]); // programa do Emax, não o sampler

        SamplerOrganizeResult r = SamplerLibrary.Organize(src, dest);
        Assert.Equal(6, r.Moved);
        Assert.Equal(4, r.Catalog.Count);
        Assert.Empty(Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories));
        SamplerSample thunder = r.Catalog.Single(s => s.RelativePath.EndsWith("Thunder-L.wav", StringComparison.Ordinal));
        Assert.Equal((SamplerLibrary.Effects, "E-mu Emulator II", "Long Thunder", 27778), (thunder.Category, thunder.Sampler, thunder.Program, thunder.Rate));
        Assert.Equal("Terror / suspense", thunder.Style);
        Assert.Equal(4, SamplerLibrary.Scan(dest).Count);                                 // pelo catalogo.json
        LibrarySample ls = SamplerLibrary.ToLibrarySample(thunder);
        Assert.StartsWith(SamplerLibrary.Prefix, ls.RelativePath, StringComparison.Ordinal);
        Assert.True(File.Exists(SamplerLibrary.Resolve(ls.RelativePath, dest)));

        Assert.Equal(6, SamplerLibrary.Undo(dest));
        Assert.True(File.Exists(Path.Combine(eii, "SFX", "Long Thunder", "Thunder-L.wav")));
        Assert.True(File.Exists(Path.Combine(s50, "S50_808 Perc.akp")));
        Assert.Empty(Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void ResamplesAnyRateWithoutChangingTheIntegerPath()
    {
        // 27778 → 22050: a duração e o tom se mantêm (440 Hz: cruzamentos por zero ≈ 2 × 440 por segundo)
        int n = 27778;
        var tone = new short[n];
        for (int i = 0; i < n; i++) tone[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / 27778.0) * 12000);
        short[] r = GameSounds.Resample(tone, 27778, 22050);
        Assert.InRange(r.Length, 22040, 22060);
        int crossings = 0;
        for (int i = 1; i < r.Length; i++) if ((r[i - 1] < 0) != (r[i] < 0)) crossings++;
        Assert.InRange(crossings, 870, 890);
        Assert.InRange(r.Skip(100).Take(r.Length - 200).Max(s => (int)s), 11000, 13000); // sem perder volume
        // 44100 → 22050 continua pela decimação inteira de antes (mesmo resultado)
        var ramp = Enumerable.Range(0, 1000).Select(i => (short)(i * 10)).ToArray();
        Assert.Equal(500, GameSounds.Resample(ramp, 44100, 22050).Length);
        Assert.Throws<ArgumentException>(() => GameSounds.Resample(ramp, 44100, 0));
    }

    [Fact]
    public void SamplerSoundGoesToTheGame()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        string dest = Path.Combine(_tmp, "lib");
        string? old = Environment.GetEnvironmentVariable("PS1_SAMPLER_LIBRARY");
        try
        {
            Wav(Path.Combine(dest, "Efeitos sonoros", "E-mu Emulator II", "House Goes Crazy", "Creak 2 -0S.wav"), 44100, 0.9, 300);
            Environment.SetEnvironmentVariable("PS1_SAMPLER_LIBRARY", dest);
            SoundsFile f = SoundsFile.LoadOrDefaults(proj);
            f.Slots["PORTA"].Sample = SamplerLibrary.Prefix + "Efeitos sonoros/E-mu Emulator II/House Goes Crazy/Creak 2 -0S.wav";
            f.Save(proj);
            string vag = GameSounds.VagPath(proj, "PORTA");
            if (File.Exists(vag)) File.Delete(vag);
            SoundBuildResult r = GameSounds.Build(proj);
            Assert.DoesNotContain(r.Problems, p => p.Contains("Porta", StringComparison.Ordinal));
            Assert.True(File.Exists(vag));
            byte[] v = File.ReadAllBytes(vag);
            Assert.Equal("VAGp"u8.ToArray(), v[..4]);
            Assert.Equal(22050u, BinaryPrimitives.ReadUInt32BigEndian(v.AsSpan(16)));

            // sem a biblioteca de samplers: o VAG já convertido continua valendo
            Environment.SetEnvironmentVariable("PS1_SAMPLER_LIBRARY", Path.Combine(_tmp, "nao_existe"));
            Directory.Move(dest, dest + "_fora");
            SoundBuildResult r2 = GameSounds.Build(proj);
            Assert.DoesNotContain(r2.Problems, p => p.Contains("Porta", StringComparison.Ordinal));
            Assert.Equal(v, File.ReadAllBytes(vag));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS1_SAMPLER_LIBRARY", old);
            CliContractsTests.DeleteTempProject(proj);
        }
    }
}
