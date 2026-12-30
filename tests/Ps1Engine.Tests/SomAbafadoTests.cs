using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O som abafado atrás da parede no PS1 (DT-181): a SPU não tem filtro por voz, então o build grava uma cópia do som
/// com o passa-baixa ("abafar" no sounds.json / music.json) e o banco a leva como "&lt;ID&gt;~". O teste no console
/// (emulador) é o ABAFADOTEST; o som longo com o volume refeito a cada quadro (DT-182), o SOMLONGOTEST.
/// </summary>
public class SomAbafadoTests
{
    private static double Rms(short[] s, int from, int to)
    {
        double acc = 0;
        for (int i = from; i < to; i++) acc += (double)s[i] * s[i];
        return Math.Sqrt(acc / Math.Max(1, to - from));
    }

    [Fact]
    public void OPassaBaixaTiraOsAgudosEDeixaOsGraves()
    {
        short[] grave = GameSoundsTests.Tone(150, 0.5, 22050);
        short[] agudo = GameSoundsTests.Tone(6000, 0.5, 22050);
        double g = Rms(GameSounds.Abafar(grave, 22050), 500, grave.Length - 500) / Rms(grave, 500, grave.Length - 500);
        double a = Rms(GameSounds.Abafar(agudo, 22050), 500, agudo.Length - 500) / Rms(agudo, 500, agudo.Length - 500);
        Assert.True(g > 0.95, $"o grave de 150 Hz fica ({g:0.000})");
        Assert.True(a < 0.1, $"o agudo de 6 kHz quase some ({a:0.000})");
        // no corte (1 kHz), ida e volta: dois polos de -3 dB = metade da potência (~0,5 da amplitude)
        short[] corte = GameSoundsTests.Tone(GameSounds.AbafadoCorteHz, 0.5, 22050);
        double c = Rms(GameSounds.Abafar(corte, 22050), 500, corte.Length - 500) / Rms(corte, 500, corte.Length - 500);
        Assert.InRange(c, 0.4, 0.6);
        Assert.Empty(GameSounds.Abafar([], 22050));
    }

    [Fact]
    public void OBuildGravaACopiaAbafadaENoBancoComOMesmoGrupo()
    {
        string root = GameSoundsTests.FakeLibrary();
        string proj = Path.Combine(Path.GetTempPath(), "proj_abafado_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(proj, "src"));
        try
        {
            SoundsFile f = SoundsFile.LoadOrDefaults(proj);
            f.Slots["IMORTE"].Abafar = true;
            f.Save(proj);
            Assert.Contains("\"abafar\": true", File.ReadAllText(SoundsFile.PathIn(proj)), StringComparison.Ordinal);
            Assert.DoesNotContain("\"abafar\": false", File.ReadAllText(SoundsFile.PathIn(proj)), StringComparison.Ordinal); // os outros nem escrevem
            SoundBuildResult r = GameSounds.Build(proj, root);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            Assert.Equal(GameSounds.Slots.Length + 1, r.Sounds);
            string a = GameSounds.AbafadoVagPath(proj, "IMORTE");
            Assert.True(File.Exists(a));
            var (orig, rate) = VagDecoder.Decode(File.ReadAllBytes(GameSounds.VagPath(proj, "IMORTE")));
            var (muf, mrate) = VagDecoder.Decode(File.ReadAllBytes(a));
            Assert.Equal(rate, mrate);
            Assert.Equal(orig.Length, muf.Length);
            // a cópia tem menos "aspereza" (a diferença entre amostras vizinhas mede os agudos); o som da biblioteca de
            // teste é um tom puro perto do corte (~900 Hz), então a queda é pequena: o filtro em si é medido no teste acima
            double Aspereza(short[] s)
            {
                double acc = 0;
                for (int i = 1; i < s.Length; i++) acc += Math.Abs(s[i] - s[i - 1]);
                return acc;
            }
            Assert.True(Aspereza(muf) < Aspereza(orig) * 0.85, $"agudos {Aspereza(muf):0} contra {Aspereza(orig):0}");
            string data = File.ReadAllText(Path.Combine(proj, "src", "sound_bank_data.c"));
            int grupoInimigos = GameSounds.GroupEnemies;
            Assert.Contains($"{{ \"IMORTE~\", \"\\\\ASSETS\\\\AUDIO\\\\A_IMORTE.VAG;1\",", data);
            string linha = data.Split('\n').Single(l => l.Contains("\"IMORTE~\"", StringComparison.Ordinal));
            Assert.EndsWith($", {grupoInimigos} }},", linha.TrimEnd());
            // desligado: a cópia sai do projeto e do banco
            f.Slots["IMORTE"].Abafar = false;
            f.Save(proj);
            SoundBuildResult r2 = GameSounds.Build(proj, root);
            Assert.True(r2.Ok);
            Assert.Equal(GameSounds.Slots.Length, r2.Sounds);
            Assert.False(File.Exists(a));
            Assert.DoesNotContain("IMORTE~", File.ReadAllText(Path.Combine(proj, "src", "sound_bank_data.c")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, true);
            Directory.Delete(proj, true);
        }
    }

    [Fact]
    public void OJogoDeExemploAbafaOSomDaMorteDoInimigo()
    {
        string proj = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1");
        Assert.True(SoundsFile.LoadOrDefaults(proj).Slots["IMORTE"].Abafar);
        // o PS1 procura a cópia pelo id com o sufixo (sound_bank.c, SoundBank_Muffled)
        string c = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "src", "sound_bank.c"));
        Assert.Contains($"name[n++] = '{GameSounds.AbafadoSufixo}';", c, StringComparison.Ordinal);
    }
}
