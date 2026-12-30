using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Sons sintetizados pelo Studio (sem licença) e os passos no ritmo dos pés (quadros de contato da animação).</summary>
public class SoundSynthTests
{
    private static readonly int[] WalkSteps = [0, 16], RunSteps = [8, 18];

    public static TheoryData<string> PresetIds()
    {
        var d = new TheoryData<string>();
        foreach (SoundSynth.Preset p in SoundSynth.Presets) d.Add(p.Id);
        return d;
    }

    [Theory]
    [MemberData(nameof(PresetIds))]
    public void PresetIsShortLoudEnoughAndRepeatable(string id)
    {
        short[] a = SoundSynth.Generate(id), b = SoundSynth.Generate(id);
        SoundSynth.Preset p = SoundSynth.Presets.Single(x => x.Id == id);
        Assert.Equal((int)(p.Seconds * SoundSynth.Rate), a.Length);
        Assert.Equal(a, b); // mesma semente: o mesmo som em qualquer computador
        Assert.InRange(a.Max(s => Math.Abs((int)s)), 29000, 29300); // pico em −1 dBFS
        Assert.Equal(0, a[^1]); // fim suave (sem estalo)
        // o VAG sai e volta (a mesma conversão dos outros sons)
        byte[] vag = VagAdpcmEncoder.Encode(GameSounds.Prepare(a, SoundSynth.Rate, new SoundChoice { Rate = 22050, MaxSeconds = 1 }), 22050, "T");
        Assert.True(VagDecoder.Decode(vag).Samples.Length > 0);
    }

    [Fact]
    public void FootstepIsLowAndShotIsLong()
    {
        // o passo é curto e grave (pouca energia nas altas); o tiro é mais longo que o passo
        Assert.True(SoundSynth.Presets.Single(p => p.Id == "tiro").Seconds > SoundSynth.Presets.Single(p => p.Id == "passo").Seconds * 2);
        short[] step = SoundSynth.Generate("passo");
        double low = 0, high = 0;
        for (int i = 1; i < step.Length; i++)
        {
            low += Math.Abs(step[i] + step[i - 1]);
            high += Math.Abs(step[i] - step[i - 1]);
        }
        Assert.True(low > high * 2, $"grave {low} x agudo {high}");
    }

    [Fact]
    public void SlotIdsFitTheCdNamesAndHaveASynthFallback()
    {
        foreach (SoundSlot s in GameSounds.Slots)
        {
            Assert.True(("M_" + s.Id).Length <= 8, $"{s.Id}: o nome no CD (8.3) passa de 8 letras");
            // o laço de ambiente (a chuva, item 61c) é gerado pelo Studio: não precisa da biblioteca nem de reserva
            Assert.True(s.Synth.Length > 0 && SoundSynth.Presets.Any(p => p.Id == s.Synth) || SoundSynth.IsSynth(s.DefaultSample) ||
                        s.DefaultSample.StartsWith(GameSounds.AmbientePrefix, StringComparison.Ordinal) ||
                        s.DefaultSample.StartsWith(PhonemeVoice.Prefix, StringComparison.Ordinal), $"{s.Id} sem som de reserva"); // Bloco 3: os fonemas, feitos no build
        }
        Assert.Contains(GameSounds.Slots, s => s.Id == "CORRER" && s.DefaultSample == "sintese:corrida");
        Assert.Contains(GameSounds.Slots, s => s.Id == "ITEM");
    }

    [Fact]
    public void WithoutTheLibraryEverySlotStillGetsASound()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            foreach (string f in Directory.GetFiles(Path.Combine(proj, "assets", "audio"), "m_*.vag")) File.Delete(f);
            string noLibrary = Path.Combine(proj, "nao_existe");
            SoundBuildResult r = GameSounds.Build(proj, noLibrary);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            // os 33 espaços (sintetizados) + os sustos do music.json do exemplo (vêm do projeto, não da biblioteca) + as falas
            // da Produção IA que o projeto tiver (item 52b; a cópia do exemplo leva as de assets/ia da pasta de trabalho)
            // e as cópias abafadas (DT-181: "abafar" no sounds.json e no music.json; o exemplo abafa a morte do inimigo)
            int abafados = SoundsFile.LoadOrDefaults(proj).Slots.Values.Count(c => c.Abafar && c.Sample.Length > 0) + MusicFile.Load(proj).Scares.Count(s => s.Abafar);
            Assert.Equal(GameSounds.Slots.Length + MusicFile.Load(proj).Scares.Count + GameSounds.FalasIa(proj).Count + abafados, r.Sounds);
            Assert.All(GameSounds.Slots, s => Assert.True(File.Exists(GameSounds.VagPath(proj, s.Id)), s.Id));
            Assert.Contains(r.Log, l => l.Contains("sem a biblioteca, uso o som sintetizado", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void FootContactFramesComeFromTheAnimation()
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        var (root, objs) = CharacterBuilder.Load(Path.Combine(proj, "characters", "jogador.ps1char.json"));
        AnimationClip walk = root.Clips!.Single(c => c.Name == "andar"), run = root.Clips!.Single(c => c.Name == "correr");
        Assert.Equal(WalkSteps, CharacterBuilder.ContactFrames(objs, root, walk));
        Assert.Equal(RunSteps, CharacterBuilder.ContactFrames(objs, root, run));
        Assert.Empty(CharacterBuilder.ContactFrames(objs, root, root.Clips!.Single(c => c.Name == "parado")));
        // e vão para o C, no clipe
        BakedCharacter baked = CharacterBuilder.Bake(objs, root, []);
        // (a corrida é rápida demais para 15 poses/s: fica com as 30 e os contatos continuam 8 e 18)
        Assert.Contains("{ \"correr\", 20, 1, 30, 2, { 8, 18, 0, 0 },", CharacterBuilder.Generate([baked]), StringComparison.Ordinal);
    }
}
