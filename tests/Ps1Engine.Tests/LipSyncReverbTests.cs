using System.Numerics;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O item 52b no PS1: a tabela do lip-sync de uma fala de teste conferida contra o envelope calculado à parte, o giro da
/// mandíbula igual ao do lipsync.c, as falas da Produção IA no banco de sons com a tabela, e o reverb automático pelo
/// volume da sala (a sala grande pega o preset de sala grande; a escolha à mão fica). A prova no console é o LIPSYNCTEST
/// e o OCLUSAOTEST do emulador.
/// </summary>
public sealed class LipSyncReverbTests
{
    [Fact]
    public void ATabelaDaFalaDeTesteConfereComOEnvelopeCalculadoAParte()
    {
        short[] pcm = FalaDeTeste.Pcm();
        byte[] t = LipSync.Tabela(pcm, FalaDeTeste.Taxa);
        int porJanela = FalaDeTeste.Taxa / 15;
        Assert.Equal((pcm.Length + porJanela - 1) / porJanela, t.Length);
        // o envelope à parte: o RMS de cada janela de 735 amostras, e o maior
        var rms = new double[t.Length];
        for (int k = 0; k < t.Length; k++)
        {
            double soma = 0;
            int n = 0;
            for (int i = k * porJanela; i < Math.Min(pcm.Length, (k + 1) * porJanela); i++, n++) soma += pcm[i] * (double)pcm[i];
            rms[k] = Math.Sqrt(soma / n);
        }
        double pico = rms.Max();
        int janela = 0;
        foreach (var (hz, _, janelas) in FalaDeTeste.Trechos)
        {
            Visema esperado = hz == 0 ? Visema.Fechada : hz < 450 ? Visema.Redonda : hz < 1100 ? Visema.Aberta : Visema.Estreita;
            for (int j = 0; j < janelas; j++, janela++)
            {
                int ab = rms[janela] / pico < LipSync.LimiarFechada ? 0 : (int)Math.Round(rms[janela] / pico * 63, MidpointRounding.AwayFromZero);
                Assert.Equal(esperado, LipSync.VisemaDe(t[janela]));
                Assert.Equal(ab, LipSync.AberturaDe(t[janela]));
            }
        }
        // o "a" (o mais forte) abre tudo; o "i" baixinho abre pouco (3000/10000 do pico: 19 de 63)
        Assert.Equal(LipSync.Passo(Visema.Aberta, 63), t[3]);
        Assert.Equal(LipSync.Passo(Visema.Estreita, 19), t[21]);
        // a mesma tabela pelo .wav (o arquivo do Kokoro) e pelo .vag (o que o SPU toca: 4 bits, perto)
        string dir = Directory.CreateTempSubdirectory("lip_").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "f.wav"), FalaDeTeste.Wav(pcm));
            File.WriteAllBytes(Path.Combine(dir, "f.vag"), VagAdpcmEncoder.Encode(pcm, FalaDeTeste.Taxa, "F"));
            Assert.Equal(t, LipSync.TabelaDoArquivo(Path.Combine(dir, "f.wav")));
            byte[] tv = LipSync.TabelaDoArquivo(Path.Combine(dir, "f.vag"));
            Assert.True(tv.Length >= t.Length);
            for (int k = 0; k < t.Length; k++)
            {
                Assert.Equal(LipSync.VisemaDe(t[k]), LipSync.VisemaDe(tv[k]));
                Assert.InRange(LipSync.AberturaDe(tv[k]), LipSync.AberturaDe(t[k]) - 2, LipSync.AberturaDe(t[k]) + 2);
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void OGiroDaMandibulaEOMesmoDoLipsyncC()
    {
        // as contas inteiras do LipSync_JawQ12 (lipsync.c) e do LIPSYNCTEST: 63 = 204, 31 = 100 (Q12: 4096 = uma volta)
        Assert.Equal(204, LipSync.GiroQ12(0x7F));
        Assert.Equal(100, LipSync.GiroQ12(0x9F));
        Assert.Equal(0, LipSync.GiroQ12(0x40)); // aberta com abertura 0
        string c = File.ReadAllText(Path.Combine(Ps1Root(), "engines", "ps1", "include", "lipsync.h"));
        Assert.Contains($"#define LIPSYNC_JAW_GRAUS {LipSync.MandibulaGraus}", c, StringComparison.Ordinal);
        Assert.Contains($"#define LIPSYNC_HZ {LipSync.Hz}", c, StringComparison.Ordinal);
    }

    [Fact]
    public void AsFalasDaProducaoIaEntramNoBancoComATabela()
    {
        string root = GameSoundsTests.FakeLibrary();
        string proj = Path.Combine(Path.GetTempPath(), "proj_fala_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(proj, "src"));
        try
        {
            string dir = Path.Combine(proj, "assets", "ia", "robo");
            Directory.CreateDirectory(dir);
            short[] pcm = FalaDeTeste.Pcm();
            File.WriteAllBytes(Path.Combine(dir, "fala1.wav"), FalaDeTeste.Wav(pcm));
            File.WriteAllBytes(Path.Combine(dir, "fala1.vag"), VagAdpcmEncoder.Encode(pcm, FalaDeTeste.Taxa, "FALA1"));
            new IaObjeto { Nome = "Robo", Pasta = "robo", Falas = [new IaFala { Id = "fala1", Texto = "Ola", Vag = "fala1.vag", Wav = "fala1.wav" }] }.Save(dir);

            SoundBuildResult r = GameSounds.Build(proj, root);
            Assert.True(r.Ok, string.Join("\n", r.Problems));
            Assert.Equal(GameSounds.Slots.Length + 1, r.Sounds);
            Assert.True(File.Exists(GameSounds.FalaVagPath(proj, "FAL01")), "o VAG da fala vai para assets/audio (o CD)");
            string data = File.ReadAllText(Path.Combine(proj, "src", "sound_bank_data.c"));
            Assert.Contains("{ \"FAL01\", \"\\\\ASSETS\\\\AUDIO\\\\F_FAL01.VAG;1\", 11025, 100,", data, StringComparison.Ordinal);
            Assert.Contains($", 0, {GameSounds.GroupScene} }},", data, StringComparison.Ordinal); // as vozes da cena (22-23)
            byte[] t = LipSync.TabelaDoArquivo(Path.Combine(dir, "fala1.wav"));
            Assert.Contains("#include \"lipsync.h\"", data, StringComparison.Ordinal);
            Assert.Contains(LipSync.ComoC(t), data, StringComparison.Ordinal);
            Assert.Contains($"{{ \"FAL01\", \"Robo\", {t.Length}, s_lip0 }},", data, StringComparison.Ordinal);
            Assert.Contains("const uint32_t g_LipSyncCount = 1;", data, StringComparison.Ordinal);
            Assert.StartsWith("/*", data, StringComparison.Ordinal);
            Assert.Contains("#define _PSXGTE_NO_INLINE_NORMALCLIP 1", data, StringComparison.Ordinal);
            Assert.Contains(r.Log, l => l.Contains("fala FAL01 = Robo/fala1", StringComparison.Ordinal));

            // a fala apagada: o VAG sai do CD e a tabela some
            Directory.Delete(dir, true);
            SoundBuildResult r2 = GameSounds.Build(proj, root);
            Assert.True(r2.Ok, string.Join("\n", r2.Problems));
            Assert.False(File.Exists(GameSounds.FalaVagPath(proj, "FAL01")));
            Assert.DoesNotContain("g_LipSync", File.ReadAllText(Path.Combine(proj, "src", "sound_bank_data.c")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(proj, true);
            Directory.Delete(Path.GetDirectoryName(root)!, true);
        }
    }

    [Theory]
    [InlineData(27, 2)]      // 3 x 3 x 3 m: Studio Small
    [InlineData(100, 1)]     // Room
    [InlineData(192, 3)]     // 8 x 8 x 3 m: Studio Medium
    [InlineData(1000, 4)]    // Studio Large
    [InlineData(3200, 5)]    // 20 x 20 x 8 m: Hall
    [InlineData(72000, 6)]   // 60 x 60 x 20 m: Space Echo
    [InlineData(0, 1)]       // sem medida: o Room de sempre
    public void AoReverbAutomaticoOTamanhoDaSalaEscolheOPreset(double m3, int modo)
    {
        Assert.Equal(modo, SpuReverbPresets.ModoPeloVolume(m3));
    }

    [Fact]
    public void OsModosAutomaticosVemNaOrdemDaAreaDeTrabalhoOficial()
    {
        // cada faixa maior pega um modo com a área de trabalho (o atraso) maior: a ordem da tabela oficial da Sony
        int[] modos = [.. SpuReverbPresets.FaixasAuto.Select(f => f.Modo)];
        for (int i = 1; i < modos.Length; i++)
        {
            Assert.True(SpuReverbPresets.WorkAreaBytes[modos[i]] > SpuReverbPresets.WorkAreaBytes[modos[i - 1]],
                $"{SpuReverbPresets.Names[modos[i]]} depois de {SpuReverbPresets.Names[modos[i - 1]]}");
        }
    }

    [Fact]
    public void OVolumeDaSalaVemDaCaixaDoCenario()
    {
        var m = new SceneMesh();
        m.Positions.AddRange([new Vector3(-4, 0, -4), new Vector3(4, -3, 4), new Vector3(0, -1, 0)]);
        var r = new WorldRoomDef { BoundsMin = [-1, -1, -1], BoundsMax = [1, 1, 1] };
        Assert.Equal(192, WorldBuilder.RoomVolumeM3([m], r), 3);
        Assert.Equal(8, WorldBuilder.RoomVolumeM3([], r), 3); // sem cenário: os limites da sala
        // a escolha à mão: as salas antigas (sem o campo) com outro modo que não o Room ficam como estão
        Assert.True(new WorldRoomDef { ReverbMode = 5 }.ReverbIsManual);
        Assert.False(new WorldRoomDef { ReverbMode = 1 }.ReverbIsManual);
        Assert.False(new WorldRoomDef { ReverbMode = 5, ReverbManual = false }.ReverbIsManual);
        Assert.True(new WorldRoomDef { ReverbMode = 1, ReverbManual = true }.ReverbIsManual);
    }

    [Fact]
    public void OBuildDoMundoEscolheOReverbPeloTamanhoEGuardaOEscolhidoAMao()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            WorldFile w = WorldFile.Load(WorldFile.PathIn(proj));
            Assert.True(w.Rooms.Count >= 2, "o jogo de exemplo tem pelo menos 2 salas");
            w.Rooms[0].ReverbManual = false;
            w.Rooms[1].ReverbManual = true;
            w.Rooms[1].ReverbMode = 7; // eco, à mão
            w.Save(WorldFile.PathIn(proj));
            WorldBuildResult r = WorldBuilder.BuildIfPresent(proj)!;
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string auto = Assert.Single(r.Log, l => l.StartsWith($"Sala {w.Rooms[0].Id} (", StringComparison.Ordinal) && l.Contains("reverb automático", StringComparison.Ordinal));
            Match lido = Regex.Match(auto, @"reverb automático (.+) \((\d+) m³\)");
            Assert.True(lido.Success, auto);
            int modo = SpuReverbPresets.ModoPeloVolume(double.Parse(lido.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(SpuReverbPresets.Names[modo], lido.Groups[1].Value);
            Assert.DoesNotContain(r.Log, l => l.StartsWith($"Sala {w.Rooms[1].Id} (", StringComparison.Ordinal) && l.Contains("reverb automático", StringComparison.Ordinal));
            // no world_rooms_data.c: a sala 0 com o modo automático e a sala 1 com o eco
            string c = File.ReadAllText(Path.Combine(proj, "src", "world_rooms_data.c"));
            MatchCollection salas = Regex.Matches(c, @"s_Room(\d+)_AABBs, \d+, [^,]+, \d+, \d+, \d+, (\d+), ");
            Assert.True(salas.Count >= 2, "as salas no world_rooms_data.c");
            Assert.Equal(modo, int.Parse(salas[0].Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(7, int.Parse(salas[1].Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    private static string Ps1Root()
    {
        string d = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(d, "GATES.md"))) d = Path.GetDirectoryName(d)!;
        return d;
    }
}
